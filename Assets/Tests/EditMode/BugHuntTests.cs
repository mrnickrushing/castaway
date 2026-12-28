using System.Linq;
using LastTide.Core;
using NUnit.Framework;

namespace LastTide.Tests
{
    /// <summary>What the December 2026 bug hunt found in the rules, so it stays fixed.</summary>
    public class BugHuntTests
    {
        const string Pouch = "lasttide.doubloons.small";
        static StoreReceipt R(string tx, double at, string p = Pouch) { return new StoreReceipt(p, tx, at); }

        // ---------------------------------------------------------------- payments

        [Test]
        public void ACancelledRetryKeepsWatchingTheFirstTry()
        {
            var g = TestGame.New();
            g.BeginPurchase(Pouch);                         // charged, but the answer never came
            double paid = TestGame.Now + 5;
            TestGame.Now += 600;
            g.BeginPurchase(Pouch); g.EndPurchase(Pouch);   // tried again, cancelled
            int coins = g.State.coins;
            Assert.AreEqual(1, g.ReconcilePurchases(new[] { R("a", paid) }).Count);
            Assert.AreEqual(coins + 120, g.State.coins);
        }

        [Test]
        public void TwoPaymentsAreBothDelivered_OnePaymentUnderTwoIdsOnce()
        {
            var g = TestGame.New();
            int coins = g.State.coins;
            g.BeginPurchase(Pouch);
            double first = TestGame.Now + 5;
            TestGame.Now += 600;
            var second = g.BeginPurchase(Pouch);
            Assert.IsTrue(g.GrantPurchase(Pouch, "store-b", second));
            var list = new[] { R("list-a", first), R("list-b", TestGame.Now) };
            g.ReconcilePurchases(list); g.ReconcilePurchases(list);
            Assert.AreEqual(coins + 240, g.State.coins);
            Assert.IsFalse(g.HasPendingPurchases);

            var m = g.BeginPurchase(Pouch);
            Assert.AreEqual(1, g.ReconcilePurchases(new[] { R("list-c", TestGame.Now + 1) }).Count, "the listener hears first");
            Assert.IsTrue(g.GrantPurchase(Pouch, "store-c", m), "the buyer's answer is a thank-you");
            Assert.AreEqual(coins + 360, g.State.coins, "and pays nothing more");
        }

        [Test]
        public void APaymentIsStillFoundDaysLater()
        {
            var g = TestGame.New();
            g.BeginPurchase(Pouch);
            double paid = TestGame.Now + 5;
            TestGame.Now += 5 * 86400;
            Assert.IsEmpty(g.ReconcilePurchases(null), "no answer from the store: nothing lapses");
            Assert.AreEqual(1, g.ReconcilePurchases(new[] { R("a", paid) }).Count);
        }

        [Test]
        public void ASecondSeasonPassIsRefused_AndPaysDoubloonsIfItArrives()
        {
            var g = TestGame.New();
            Assert.IsNull(g.BuyRefused(Season.PremiumProduct));
            g.GrantPurchase(Season.PremiumProduct, "p1");
            Assert.IsNotNull(g.BuyRefused(Season.PremiumProduct));
            int coins = g.State.coins;
            Assert.IsTrue(g.GrantPurchase(Season.PremiumProduct, "p2"));
            Assert.AreEqual(coins + Session.SeasonPassCoins, g.State.coins);
        }

        [Test]
        public void WhatWasPaidForFollowsToTheIslandThatReplacesThisOne()
        {
            var old = TestGame.New();
            old.State.coins = 0;
            old.GrantPurchase(Pouch, "tx1"); old.GrantPurchase("lasttide.bigpack", "tx2"); old.GrantPurchase(Season.PremiumProduct, "tx3");
            old.BeginPurchase("lasttide.doubloons.medium");

            var cloud = TestGame.New();
            int coins = cloud.State.coins;
            cloud.CarryPurchases(old.State, false);
            Assert.AreEqual(coins + 120, cloud.State.coins);
            Assert.IsTrue(cloud.Owns("lasttide.bigpack")); Assert.IsTrue(cloud.SeasonPremium); Assert.IsTrue(cloud.HasPendingPurchases);
            Assert.AreEqual(cloud.BackpackSize, cloud.State.backpack.Count);
            cloud.CarryPurchases(old.State, false);
            Assert.AreEqual(coins + 120, cloud.State.coins, "once");

            old.State.coins = 50;       // seventy of them spent
            var fresh = new Session(GameState.New()) { RealNow = () => TestGame.Now };
            fresh.CarryPurchases(old.State, true);
            Assert.AreEqual(50, fresh.State.coins);
            Assert.IsTrue(fresh.Owns("lasttide.bigpack")); Assert.IsTrue(fresh.SeasonPremium);
        }

        [Test]
        public void AnOldPassPaysNothingAgain_AndCoinsBoughtBeforePaymentsWereNotedAreKept()
        {
            var old = TestGame.New();
            old.GrantPurchase(Season.PremiumProduct, "p1");
            double real = TestGame.Now;
            TestGame.Now += Season.Days * 2 * 86400.0;
            var cloud = new Session(GameState.New()) { RealNow = () => TestGame.Now };
            int coins = cloud.State.coins;
            cloud.CarryPurchases(old.State, false);
            Assert.IsFalse(cloud.SeasonPremium); Assert.AreEqual(coins, cloud.State.coins);
            TestGame.Now = real;

            var legacy = GameState.New(); legacy.coins = 700; legacy.grantedTx.Add("before");
            var fresh = new Session(GameState.New()) { RealNow = () => TestGame.Now };
            fresh.CarryPurchases(legacy, true);
            Assert.AreEqual(700, fresh.State.coins);
        }

        // ---------------------------------------------------------------- the cloud copy

        [Test]
        public void TwoDevicesPlayingOfflineNeverOverwriteEachOther()
        {
            var ipad = new CloudMeta { SavedAt = 500, Level = 9, Device = "ipad", Seq = 40 };
            string mine = new CloudMeta { SavedAt = 900, Level = 12, Device = "phone", Seq = 70 }.ToString();
            Assert.AreEqual(CloudStep.Offer, CloudRules.Decide(true, ipad, "phone", 900, false, 70, mine), "a smaller counter was never seen here");
            Assert.AreEqual(CloudStep.Upload, CloudRules.Decide(true, ipad, "phone", 900, false, 70, mine, ipad.ToString()), "kept over: may be replaced");
            Assert.AreEqual(CloudStep.Upload, CloudRules.Decide(true, CloudMeta.Parse(mine), "phone", 900, false, 70, mine));
            var before = new CloudMeta { SavedAt = 400, Level = 30, Device = "phone", Seq = 200 };
            Assert.AreEqual(CloudStep.Offer, CloudRules.Decide(true, before, "phone", 900, false, 3, mine), "this phone's island from before a reinstall");
        }

        // ---------------------------------------------------------------- the clock

        [Test]
        public void AClockSetBackNeverStrandsTheRaftOrTheEnergy()
        {
            var g = TestGame.New();
            g.State.level = 20;
            double real = TestGame.Now;
            TestGame.Now = real + 3 * 86400;
            g.State.energy = 50; g.UpdateEnergy();
            Assert.IsTrue(g.Travel(World.Location("grove"), false));
            double left = g.State.travel.arriveAt - TestGame.Now;
            TestGame.Now = real;
            g.UpdateEnergy();
            Assert.AreEqual(left, g.State.travel.arriveAt - TestGame.Now, 1, "as far to go as before");
            float e = g.State.energy;
            TestGame.Now += World.EnergyEvery * 5;
            g.UpdateEnergy();
            Assert.Greater(g.State.energy, e);
            g.State.bottleDay = g.State.takesDay = g.State.adDay = g.Today + 30;
            g.UpdateEnergy();
            Assert.AreEqual(g.Today, g.State.bottleDay); Assert.AreEqual(g.Today, g.State.takesDay); Assert.AreEqual(g.Today, g.State.adDay);
            TestGame.Now = real;
        }

        // ---------------------------------------------------------------- rewards

        [Test]
        public void EveryFeatCanBeEarned()
        {
            var g = TestGame.New();
            var camp = Tides.Feats.First(f => f.Id == "ten_builds");
            foreach (var b in Content.Builds.Keys) g.State.builds.Add(new BuildState { id = b, done = true });
            Assert.IsFalse(camp.Earned(g));
            for (int i = 0; i < 6; i++) g.State.pieces.Add(new PieceState { id = Content.Pieces.Keys.First() });
            Assert.IsTrue(camp.Earned(g));
        }

        [Test]
        public void RedJacksCoatWaitsForRoom()
        {
            var g = TestGame.New();
            foreach (var s in g.State.backpack) { s.id = "wood"; s.n = Content.Item("wood").Stack; }
            g.Killed("redjack");
            foreach (var d in Enemies.All["redjack"].Drops.Where(d => d.id != "doubloon"))
                Assert.IsTrue(g.State.waiting.Any(w => w.id == d.id), d.id);
        }

        [Test]
        public void ACompanionAlreadyHerePaysAChestInstead()
        {
            var g = TestGame.New();
            g.GrantPurchase(Season.PremiumProduct, "p");
            g.State.seasonPts = Season.PointsPerLevel * 9;
            g.State.flags.Add("pet_husky");
            g.State.flags.Add("pet"); g.State.pet = "biscuit";
            g.ClaimSeason(9, true);
            Assert.AreEqual(1, g.Count("gold_chest"));
            Assert.AreEqual("biscuit", g.State.pet, "and the one at heel stays");
        }

        [Test]
        public void EventRewardsNeverTakenAreDeliveredInTheEnd()
        {
            var g = TestGame.New();
            var run = g.ActiveEvents.First();
            g.Tally(run.Def.Stat, run.Def.Targets.Last());
            Assert.AreEqual(run.Def.Targets.Length, g.EventWaiting(run));
            int before = g.State.coins + g.State.backpack.Sum(s => s.Empty ? 0 : s.n);
            double real = TestGame.Now;
            TestGame.Now += (Season.CycleDays + run.Def.Days + 1) * 86400.0;
            int _ = g.SeasonPoints;
            Assert.IsNotNull(g.Progress(run), "a clock that jumps ahead once settles nothing");
            g = new Session(g.State) { RealNow = () => TestGame.Now };
            TestGame.Now += 86400; _ = g.SeasonPoints;
            Assert.Greater(g.State.coins + g.State.backpack.Sum(s => s.Empty ? 0 : s.n) + g.State.waiting.Sum(w => w.n), before);
            Assert.IsNull(g.Progress(run), "and the entry is gone");
            TestGame.Now = real;
        }

        [Test]
        public void TheTradersIslandMaterialIsOnePickPerRotation()
        {
            var g = TestGame.New();
            var ids = new System.Collections.Generic.HashSet<string>();
            foreach (var isl in Content.Islands)
            {
                g.State.flags.Add("visited_" + isl.Location);
                ids.Add(g.OffersNow.Last().Id);
            }
            Assert.AreEqual(1, ids.Count);
        }

        [Test]
        public void TheStarterPackComesAlong_AndAWrongClockLosesNoPayment()
        {
            var phone = TestGame.New();
            phone.GrantPurchase("lasttide.starter", "s1");
            var cloud = new Session(GameState.New()) { RealNow = () => TestGame.Now };
            int coins = cloud.State.coins;
            cloud.CarryPurchases(phone.State, false);
            Assert.AreEqual(coins + 300, cloud.State.coins);
            Assert.AreEqual(1, cloud.Count("spear"));

            double real = TestGame.Now;
            var g = TestGame.New();
            coins = g.State.coins;
            TestGame.Now = real + 3 * 86400;                             // the clock is three days fast
            g.BeginPurchase(Pouch, new[] { "earlier" });
            TestGame.Now = real + 3600; g.UpdateEnergy();                // set right; the app had died after paying
            var list = new[] { R("earlier", real - 50000), R("mine", real + 30) };
            Assert.AreEqual(1, g.ReconcilePurchases(list).Count);
            Assert.IsEmpty(g.ReconcilePurchases(list));
            Assert.AreEqual(coins + 120, g.State.coins);
            TestGame.Now = real;
        }

        [Test]
        public void APaymentDeliveredBeforeTheListKnewItIsNotGivenAgain()
        {
            var g = TestGame.New();
            int coins = g.State.coins;
            g.GrantPurchase(Pouch, "store-id", g.BeginPurchase(Pouch));  // the list was behind
            TestGame.Now += 60;
            g.BeginPurchase(Pouch);                                       // tried again, failed
            var cloud = new Session(GameState.New()) { RealNow = () => TestGame.Now };
            cloud.CarryPurchases(g.State, false);                         // the cloud's copy from before the list caught up
            int there = cloud.State.coins;
            Assert.IsEmpty(g.ReconcilePurchases(new[] { R("list-id", TestGame.Now - 60) }));
            Assert.AreEqual(coins + 120, g.State.coins);
            cloud.CarryPurchases(g.State, false);
            Assert.AreEqual(there, cloud.State.coins, "known by the tap, whatever its id");
        }

        [Test]
        public void ASeasonPassSurvivesAClockThatRanAhead()
        {
            var g = TestGame.New();
            g.GrantPurchase(Season.PremiumProduct, "p");
            double real = TestGame.Now;
            TestGame.Now += 300 * 86400.0; int _ = g.SeasonPoints;
            TestGame.Now = real; g.UpdateEnergy();
            Assert.IsTrue(g.SeasonPremium);
        }

        [Test]
        public void AFinishedCraftWithNoRoomSaysSo()
        {
            var g = TestGame.New();
            foreach (var x in g.State.backpack) { x.id = "wood"; x.n = Content.Item("wood").Stack; }
            g.State.backpack[0].id = "fiber"; g.State.backpack[0].n = 40;
            var said = new System.Collections.Generic.List<string>();
            g.Toast += said.Add;
            Assert.IsTrue(g.Craft("rope", 1));
            for (int i = 0; i < 60; i++) g.Tick(1);
            Assert.AreEqual(1, said.Count(m => m.Contains("ready: make room")), "told once");
            StringAssert.Contains("make room", g.CraftBlocked("rope", 1));
            g.State.backpack[5].Clear();
            g.Tick(1);
            Assert.AreEqual(1, g.Count("rope") > 0 ? 1 : 0);
        }

        [Test]
        public void TheLastStepsRewardCanBeTaken()
        {
            var g = TestGame.New();
            g.State.quest = Quests.All.Count - 1;
            g.ClaimAll();
            Assert.IsTrue(g.Claimed(Quests.All.Last()));
            Assert.AreEqual(0, g.Claimable);
        }

        [Test]
        public void SortingKeepsTheVerySpearInHand()
        {
            var g = TestGame.New();
            g.State.backpack[0].id = "spear"; g.State.backpack[0].n = 1; g.State.backpack[0].wear = 40;   // a worn one in a pocket
            int at = Content.PocketSlots + 4;
            g.State.backpack[at].id = "spear"; g.State.backpack[at].n = 1; g.State.backpack[at].wear = 1;
            g.State.backpack[Content.PocketSlots].id = "wood"; g.State.backpack[Content.PocketSlots].n = 3;
            g.State.equipped = at;
            g.Sort();
            Assert.AreEqual(1, g.State.backpack[g.State.equipped].wear);
        }

        [Test]
        public void LootGrowsBackFromTheMomentOfSailing()
        {
            var g = TestGame.New();
            double real = TestGame.Now;
            g.State.level = 20;
            g.Travel(World.Location("grove"), true); TestGame.Now += 600; g.Arrive();
            g.State.nodes.Add(new NodeState { key = "grove:palm#1", hitsUsed = 9, respawnAt = 1e9 });
            g.State.energy = World.EnergyMax;
            g.Travel(World.Location("home"), true);
            TestGame.Now += World.Location("grove").Refresh + 60;      // the app was closed at sea
            g.Arrive();
            g.State.energy = World.EnergyMax;
            g.Travel(World.Location("grove"), true); TestGame.Now += 30; g.Arrive();
            Assert.IsFalse(g.State.nodes.Any(n => n.key == "grove:palm#1"));
            TestGame.Now = real;
        }

        [Test]
        public void ASaveFromANewerVersionStillOpens()
        {
            var g = TestGame.New();
            g.State.jobs.Add(new JobState { station = "workbench", recipe = "from_the_future", doneAt = 1, count = 1 });
            g.State.pieces.Add(new PieceState { id = "future_wall" });
            var s = new Session(g.State) { RealNow = () => TestGame.Now };
            Assert.DoesNotThrow(() => s.Tick(1));
        }
    }
}
