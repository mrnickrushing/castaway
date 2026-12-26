using System.Linq;
using NUnit.Framework;
using LastTide.Core;

namespace LastTide.Tests
{
    /// <summary>The day's bottle, the trading post's stock, weather, night pools, companions' jobs, the journal, feats,
    /// trip grades and the week's tide.</summary>
    public class TidesTests
    {
        static Session Settled() { var g = TestGame.New(); g.State.level = 5; return g; }

        [Test]
        public void TheBottleComesOnceADay()
        {
            var g = TestGame.New();
            Assert.IsFalse(g.BottleWaiting, "not on the first day");
            g = Settled();
            Assert.IsTrue(g.BottleWaiting);
            Assert.IsTrue(g.Standing("bottle#0", "bottle"));
            int xp = g.State.xp;
            Assert.IsTrue(g.Harvest("bottle#0", "bottle"));
            Assert.IsFalse(g.BottleWaiting);
            Assert.IsFalse(g.Standing("bottle#0", "bottle"), "gone until tomorrow");
            Assert.IsFalse(g.Harvest("bottle#0", "bottle"));
            Assert.Greater(g.State.xp, xp);
            TestGame.Now += 86400;
            Assert.IsTrue(g.BottleWaiting, "another on the next tide");
            foreach (var gift in Tides.BottleGifts) Assert.NotNull(gift.id == "doubloon" ? "ok" : Content.Item(gift.id)?.Id, gift.id);
        }

        [Test]
        public void TheTradingPostTurnsItsStockOver()
        {
            var g = Settled();
            var now = g.OffersNow;
            Assert.AreEqual(5, now.Count, "four packs and a rare one before any island is reached");
            Assert.AreEqual(now.Count, now.Select(o => o.Id).Distinct().Count());
            CollectionAssert.AreEqual(now.Select(o => o.Id), g.OffersNow.Select(o => o.Id), "the same all rotation");
            g.SetFlag("visited_grove");
            var with = g.OffersNow;
            Assert.AreEqual("mat_honey", with.Last().Id, "an island's own material, from one already reached");
            g.State.coins = 100;
            Assert.IsTrue(g.Buy(with.Last()));
            Assert.AreEqual("Sold out", g.BuyBlocked(with.Last()));
            bool changed = false;
            for (int i = 0; i < 6 && !changed; i++) { TestGame.Now += 31 * 3600; changed = !g.OffersNow.Select(o => o.Id).SequenceEqual(with.Select(o => o.Id)); }
            Assert.IsTrue(changed, "a later rotation brings other things");
            foreach (var o in Tides.Stock.Concat(Tides.Rare)) foreach (var it in o.Items) Assert.NotNull(Content.Item(it.id), o.Id + ": " + it.id);
        }

        [Test]
        public void WeatherAndCompanionsChangeTheOdds()
        {
            var g = Settled();
            float fair = g.AggroScale(false);
            g.ForcedSky = (int)Sky.Storm; Assert.Greater(g.AggroScale(false), fair, "a storm has everything on edge");
            g.ForcedSky = (int)Sky.Rain; Assert.Less(g.AggroScale(false), fair, "rain hides you a little");
            g.ForcedSky = 0;
            g.SetFlag("pet_wolf"); g.State.pet = "wolf";
            Assert.Less(g.AggroScale(false), fair, "Grey keeps watch");
            g.ForcedSky = -1;
            var seen = new System.Collections.Generic.HashSet<Sky>();
            for (int i = 0; i < 200; i++) { TestGame.Now += 3600; seen.Add(g.Sky); }
            Assert.AreEqual(3, seen.Count, "all three skies turn up");
            Assert.AreEqual(Sky.Fair, TestGame.New().Sky, "never a storm before the camp is settled");
        }

        [Test]
        public void TheWidgetsReportMatchesTheGame()
        {
            var g = Settled(); g.ForcedSky = -1;
            var r = g.Shore();
            Assert.IsTrue(r.settled);
            Assert.AreEqual(0, r.bottleAt, "a bottle is waiting now");
            Assert.AreEqual((int)g.Sky, r.sky[0]);
            TestGame.Now += 3 * 3600; Assert.AreEqual((int)g.Sky, r.sky[3], "the forecast comes true");
            g.Harvest("bottle#0", "bottle");
            r = g.Shore();
            Assert.Greater(r.bottleAt, (long)TestGame.Now); Assert.LessOrEqual(r.bottleAt, (long)TestGame.Now + 86400);
            TestGame.Now = r.bottleAt; Assert.IsTrue(g.BottleWaiting, "there at the time the widget says");
            Assert.Greater(r.offersEnd, r.hour0);
            Assert.IsFalse(TestGame.New().Shore().settled);
        }

        [Test]
        public void MoonlitPoolsStandOnlyAtNight()
        {
            var g = Settled();
            g.State.time = 0; Assert.IsFalse(g.IsNight); Assert.IsFalse(g.Standing("grove:moonpool#0", "moonpool"));
            g.State.time = Session.DayLength * 0.8; Assert.IsTrue(g.IsNight); Assert.IsTrue(g.Standing("grove:moonpool#0", "moonpool"));
        }

        [Test]
        public void FeatsAndJournalPagesPayOnce()
        {
            var g = Settled();
            var feat = Tides.Feats.First(f => f.Id == "level_5");
            int coins = g.State.coins;
            Assert.AreEqual(1, g.FeatsWaiting);
            Assert.IsTrue(g.ClaimFeat(feat)); Assert.IsFalse(g.ClaimFeat(feat));
            Assert.AreEqual(coins + feat.Coins, g.State.coins);
            Assert.IsFalse(g.ClaimFeat(Tides.Feats.First(f => f.Id == "level_30")), "not earned");
            Assert.AreEqual(14, Tides.Feats.Count, "one for every Game Center feat");

            Assert.IsFalse(g.PageDone("grove"));
            g.SetFlag("visited_grove"); g.Give("honey", 1); g.SetFlag("plan_grove"); g.SetFlag("perk_larder");
            Assert.IsTrue(g.Page("grove").All(l => l.Done));
            coins = g.State.coins;
            Assert.IsTrue(g.ClaimPage("grove")); Assert.IsFalse(g.ClaimPage("grove"));
            Assert.AreEqual(coins + Session.PageCoins, g.State.coins);
            Assert.AreEqual(Content.Islands.Count + 1, Session.Pages.Count());
        }

        [Test]
        public void ATripIsGradedAndTheWeeksTideWaitsForRedJack()
        {
            var poor = new TripLog(); poor.gained.Add(Content.I("wood", 6));
            var rich = new TripLog { coins = 40 }; rich.gained.Add(Content.I("wood", 50)); rich.kills.Add(Content.I("boar", 5)); rich.plans.Add("grove");
            Assert.AreEqual("C", Session.TripGrade(poor));
            Assert.AreEqual("S", Session.TripGrade(rich));
            rich.falls = 3; Assert.AreNotEqual("S", Session.TripGrade(rich), "a fall costs");

            var g = Settled();
            Assert.IsNull(g.Tide);
            int before = g.State.xp + g.State.level * 100000;
            g.SetFlag("redjack_dead");
            Assert.NotNull(g.Tide);
            Assert.That(g.TideDaysLeft, Is.InRange(1, 7));
            Assert.That(Tides.Weeks.All(w => w.Aggro > 1 && (w.Xp > 1 || w.Finds > 1)), "every tide is harder and pays for it");
        }
    }
}
