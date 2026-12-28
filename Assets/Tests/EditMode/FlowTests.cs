using System.Collections.Generic;
using System.Linq;
using LastTide.Core;
using NUnit.Framework;

namespace LastTide.Tests
{
    /// <summary>The flow of a new game: what waits, what the guide says between the story's steps, and the next morning.</summary>
    public class FlowTests
    {
        static Session Fresh() { var g = TestGame.New(); g.State.pace = 2; return g; }
        static int Step(string id) { return Quests.All.FindIndex(q => q.Id == id); }

        [Test]
        public void ANewGameKeepsTheExtrasUntilTomasIsSaved()
        {
            Assert.AreEqual(2, GameState.New().pace);
            Assert.AreEqual(0, new GameState().pace, "a save from before has no such field and keeps its rule");
            var g = Fresh();
            g.State.level = 4;
            Assert.IsFalse(g.Settled);
            var said = new List<string>(); g.Toast += said.Add;
            g.AddSeasonPoints(500);
            Assert.IsFalse(said.Any(t => t.Contains("Season")), "nothing about a season nobody has seen");
            g.SetFlag("done_keeper");
            Assert.IsTrue(g.Settled);
        }

        [Test]
        public void TheFirstMorningIsLonger()
        {
            var g = Fresh();
            g.State.time = 7 * 60;
            Assert.IsFalse(g.IsNight);
            g.State.time = 13.5 * 60;
            Assert.IsTrue(g.IsNight);
            Assert.AreEqual(1, g.Day);
        }

        [Test]
        public void TheGuideNeverLeavesTheRadioOut()
        {
            var g = Fresh();
            g.State.quest = Step("pier"); g.State.level = 5;
            Assert.AreEqual(6, g.LevelGate);
            StringAssert.Contains("Level 5 of 6", g.Aside().Text);
            g.State.level = 6; g.State.bottleDay = g.Today;
            Assert.IsTrue(g.CallWaiting);
            Assert.AreEqual("radio", g.Aside().Kind);
            g.Tune(World.Signal("fisher"));
            Assert.IsNull(g.Aside(), "then the step itself");
        }

        [Test]
        public void SomethingToDoAtEveryLevelInBetween()
        {
            var g = Fresh();
            g.State.quest = Step("captive"); g.State.level = 7; g.State.bottleDay = g.Today;
            var seen = new HashSet<string>();
            for (int i = 0; i < 40; i++)
            {
                var a = g.Aside();
                Assert.IsNotNull(a);
                seen.Add(a.Text.Split('\n')[0]);
                var plan = Content.Islands.FirstOrDefault(x => g.Unlocked(World.Location(x.Location)) && !g.HasPlan(x));
                if (plan != null) { g.SetFlag("plan_" + plan.Location); continue; }
                var perk = Content.Islands.FirstOrDefault(x => g.Unlocked(World.Location(x.Location)) && !g.HasPerk(x.Perk));
                if (perk != null) { if (g.Count(perk.Ingredient) < 4) g.Give(perk.Ingredient, 4); else g.SetFlag(perk.Perk); continue; }
                break;
            }
            Assert.GreaterOrEqual(seen.Count, 9, string.Join(" | ", seen));
        }

        [Test]
        public void ExploringPaysOnce()
        {
            var g = Fresh();
            int Total() { int t = g.State.xp; for (int l = 1; l < g.State.level; l++) t += Session.XpToNext(l); return t; }
            var grove = World.Location("grove"); var home = World.Location(World.HomeId);
            void Go(LocationDef to) { Assert.IsTrue(g.Travel(to, false), g.TravelBlocked(to, false)); TestGame.Now += g.WalkSeconds(to) + 1; Assert.IsNotNull(g.Arrive()); }
            Go(grove); Assert.AreEqual(40, Total());
            Go(home); Go(grove); Assert.AreEqual(40, Total(), "the first landing only");
            Assert.IsTrue(g.FindPlan("grove")); Assert.AreEqual(90, Total());
        }

        [Test]
        public void AFullBackpackAtHomeGoesOnIntoTheChest()
        {
            var g = Fresh();
            g.State.builds.Add(new BuildState { id = "chest", done = true });
            foreach (var x in g.State.backpack) { x.id = "wood"; x.n = Content.Item("wood").Stack; }
            var said = new List<string>(); g.Toast += said.Add;
            Assert.IsNull(g.Blocked("stones"));
            g.Give("stone", 5); g.Give("stone", 5);
            Assert.AreEqual(10, g.CountAll("stone"));
            Assert.AreEqual(1, said.Count, "said once");
            Assert.AreEqual("Backpack full: the rest goes into the sea chest", said[0]);
            g.State.location = "grove";
            Assert.AreEqual("Backpack full", g.Blocked("stones"));
        }

        [Test]
        public void CraftingAndBuildingPayFromTheChestToo()
        {
            var g = Fresh();
            g.State.builds.Add(new BuildState { id = "chest", done = true });
            Inventory.Add(g.State.chest, "fiber", 4);
            Assert.IsTrue(g.Craft("rope", 1), g.CraftBlocked("rope", 1));
            Assert.AreEqual(0, g.CountAll("fiber"));
            Inventory.Add(g.State.chest, "wood", 6); Inventory.Add(g.State.chest, "stone", 5);
            while (g.CanDeliver("campfire")) Assert.Greater(g.Deliver("campfire", 2), 0);
            Assert.IsTrue(g.Built("campfire"));
            Assert.AreEqual(0, g.CountAll("wood") + g.CountAll("stone"));
        }

        [Test]
        public void ABlueprintPaidForUnderAnOlderPriceGetsBuilt()
        {
            var g = Fresh();
            var b = new BuildState { id = "radio" };
            b.delivered.AddRange(new[] { Content.I("scrap", 7), Content.I("rope", 2), Content.I("cloth", 2) });
            g.State.builds.Add(b);
            Assert.IsTrue(g.CanDeliver("radio"));
            g.Deliver("radio", 1);
            Assert.IsTrue(g.Built("radio"));
            Assert.IsFalse(g.CanDeliver("radio"));
        }

        [Test]
        public void TheCampChangesOvernight()
        {
            var g = Fresh();
            g.State.builds.Add(new BuildState { id = "raincatcher", done = true });
            g.Tick(1);
            g.State.nodes.Add(new NodeState { key = "palm#1", hitsUsed = 4, respawnAt = g.Now + 100 });
            g.State.nodes.Add(new NodeState { key = "grove:palm#1", hitsUsed = 4, respawnAt = g.Now + 100 });
            int back = 0; g.CameBack += () => back++;
            float food = g.State.hunger;
            TestGame.Now += 3600; g.Tick(0.1f);
            Assert.AreEqual(0, back);
            TestGame.Now += 9 * 3600; g.Tick(0.1f); g.Tick(0.1f);
            Assert.AreEqual(1, back);
            Assert.IsTrue(g.Standing("palm#1", "palm"));
            Assert.IsFalse(g.Standing("grove:palm#1", "palm"), "the islands keep their own time");
            Assert.AreEqual(Content.RainCap, g.Build("raincatcher").stored);
            Assert.AreEqual(food, g.State.hunger, 0.1f);
            // A clock that was ahead: no morning until four real hours after it was put right.
            TestGame.Now += 30 * 86400; g.Tick(0.1f); TestGame.Now -= 30 * 86400; g.Tick(0.1f);
            Assert.AreEqual(2, back);
            TestGame.Now += 5 * 3600; g.Tick(0.1f);
            Assert.AreEqual(3, back);
        }

        [Test]
        public void NedsPowderIsOneVisitsWork()
        {
            Assert.GreaterOrEqual(World.Location("cave").Enemies.First(e => e.Item1 == "skeleton").Item2 * Enemies.All["skeleton"].Drops.First(d => d.id == "gunpowder").n, 6);
        }
    }
}
