using System.Linq;
using LastTide.Core;
using NUnit.Framework;

namespace LastTide.Tests
{
    /// <summary>The fixes from the December 2026 audit: crates, season rollover, daily caps, purchases, cloud order.</summary>
    public class AuditFixTests
    {
        static Session Full(out int crateSlot)
        {
            var g = TestGame.New();
            var pack = g.State.backpack;
            // Every slot full of single, unstackable-looking things except two crate stacks.
            for (int i = 0; i < pack.Count; i++) { pack[i].id = "stone"; pack[i].n = 20; }
            crateSlot = 6;
            pack[crateSlot].id = "supply_crate"; pack[crateSlot].n = 1;
            pack[pack.Count - 1].id = "supply_crate"; pack[pack.Count - 1].n = 3;
            return g;
        }

        [Test]
        public void ACrateOpenedFromItsSlotNeverLosesWhatItHeld()
        {
            for (int seed = 1; seed <= 60; seed++)
            {
                var g = Full(out int slot);
                TestGame.Seed(g, seed);
                int before = g.State.backpack.Sum(s => s.Empty ? 0 : s.n) + g.State.coins;
                var got = g.OpenCrate(slot);
                if (got == null || got.Count == 0) continue;   // stayed shut: fine, nothing was taken
                int coins = got.Where(i => i.id == "doubloon").Sum(i => i.n);
                int items = got.Where(i => i.id != "doubloon").Sum(i => i.n);
                int after = g.State.backpack.Sum(s => s.Empty ? 0 : s.n) + g.State.coins;
                Assert.AreEqual(before - 1 + coins + items, after, "seed " + seed + ": every item rolled went into the pack");
            }
        }

        [Test]
        public void ASeasonIsNotWipedWhenTheClockGoesBack()
        {
            var g = TestGame.New();
            g.AddSeasonPoints(2000);
            int season = g.SeasonNumber, pts = g.SeasonPoints;
            Assert.Greater(pts, 0);
            TestGame.Now -= Season.Days * 86400.0;            // the phone's clock (or zone) goes back a season
            Assert.AreEqual(pts, g.SeasonPoints, "points kept");
            TestGame.Now += Season.Days * 86400.0;            // and forward again
            Assert.AreEqual(pts, g.SeasonPoints, "still kept: same season as before");
            Assert.AreEqual(season, g.SeasonNumber);
        }

        [Test]
        public void UnclaimedSeasonRewardsAreDeliveredAtTheEnd()
        {
            var g = TestGame.New();
            g.AddSeasonPoints(Season.PointsPerLevel * 2 + 5);   // level 3, nothing claimed
            int coins = g.State.coins, items = g.State.backpack.Sum(s => s.Empty ? 0 : s.n) + g.State.waiting.Sum(w => w.n);
            TestGame.Now += Season.Days * 86400.0;
            Assert.AreEqual(0, g.SeasonPoints, "a new season starts from zero");
            int gotCoins = g.State.coins - coins;
            int gotItems = g.State.backpack.Sum(s => s.Empty ? 0 : s.n) + g.State.waiting.Sum(w => w.n) - items;
            Assert.Greater(gotCoins + gotItems, 0, "levels 1-3's free rewards were delivered");
        }

        [Test]
        public void SettingTheClockBackDoesNotRefillTheAdverts()
        {
            var g = TestGame.New();
            for (int i = 0; i < Session.AdsPerDay; i++) { g.State.energy = 10; g.State.energyStamp = TestGame.Now; Assert.IsTrue(g.GrantAd(AdReward.Energy)); }
            Assert.AreEqual(0, g.AdsLeft);
            TestGame.Now -= 86400;
            Assert.AreEqual(0, g.AdsLeft, "yesterday by the clock: still today's count");
            TestGame.Now += 2 * 86400;
            Assert.Greater(g.AdsLeft, 0, "a real new day refills them");
        }

        [Test]
        public void AReceiptAlreadyGivenKeepsThePendingMarker()
        {
            var g = TestGame.New();
            g.BeginPurchase("lasttide.doubloons.small");
            Assert.IsTrue(g.GrantPurchase("lasttide.doubloons.small", "tx-1"));
            g.BeginPurchase("lasttide.doubloons.small");
            Assert.IsFalse(g.GrantPurchase("lasttide.doubloons.small", "tx-1"), "the old receipt gives nothing");
            Assert.IsTrue(g.HasPendingPurchases, "so the real one can still be found");
            var got = g.ReconcilePurchases(new[] { new StoreReceipt("lasttide.doubloons.small", "tx-2", TestGame.Now) });
            Assert.AreEqual(1, got.Count);
            Assert.IsFalse(g.HasPendingPurchases);
        }

        [Test]
        public void AStalePendingMarkerIsDropped()
        {
            var g = TestGame.New();
            g.BeginPurchase("lasttide.doubloons.small");
            TestGame.Now += Session.PendingFor + 60;
            var got = g.ReconcilePurchases(new[] { new StoreReceipt("lasttide.doubloons.small", "tx-elsewhere", TestGame.Now) });
            Assert.AreEqual(0, got.Count, "a purchase made days later (on another device) isn't given here");
            Assert.IsFalse(g.HasPendingPurchases);
        }

        [Test]
        public void UploadCountersDoNotTrustClocks()
        {
            // The other phone's clock runs an hour slow: its newer save carries an older time, but a higher counter.
            var cloud = new CloudMeta { SavedAt = 1000, Level = 9, Device = "ipad", Seq = 8 };
            Assert.AreEqual(CloudStep.Offer, CloudRules.Decide(true, cloud, "phone", 4600, false, 5));
            Assert.AreEqual(CloudStep.Upload, CloudRules.Decide(true, cloud, "phone", 4600, false, 8), "already seen");
            Assert.AreEqual(9, CloudRules.NextSeq(cloud, 5));
            Assert.AreEqual(8, CloudMeta.Parse(cloud.ToString()).Seq);
            Assert.AreEqual(0, CloudMeta.Parse("1799999999.25|7|phone-a").Seq, "metas from before the counter still read");
        }

        [Test]
        public void SortKeepsTheToolInHand()
        {
            var g = TestGame.New();
            var pack = g.State.backpack;
            int axe = Content.PocketSlots + 3, spear = Content.PocketSlots + 1;
            pack[axe].id = "hatchet"; pack[axe].n = 1;
            pack[spear].id = "spear"; pack[spear].n = 1;
            g.State.equipped = axe;
            g.Sort();
            Assert.AreEqual("hatchet", pack[g.State.equipped].id);
        }
    }
}
