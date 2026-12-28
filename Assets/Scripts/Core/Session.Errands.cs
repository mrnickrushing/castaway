using System;
using System.Linq;

namespace LastTide.Core
{
    /// <summary>What the guide card says instead of the story's step, and the kind of ring the arrow leads to.</summary>
    public sealed class Errand { public string Text, Kind; }

    /// <summary>
    /// The guide between the story's steps: the bottle on the beach, a call to tune in to, and something worth doing
    /// while the next step waits for a level (it used to say only "level 10", for the longest stretch of the game).
    /// </summary>
    public sealed partial class Session
    {
        /// <summary>The level the story's next step waits for, or 0 when nothing is in the way.</summary>
        public int LevelGate
        {
            get
            {
                var q = CurrentQuest;
                int need = q.Signal != null ? World.Signal(q.Signal).Level : q.Id == "redjack" ? World.Location("pirates").Level : 0;
                return State.level < need ? need : 0;
            }
        }

        /// <summary>The step's call hasn't been heard yet although the radio could pick it up now.</summary>
        public bool CallWaiting { get { var q = CurrentQuest; return q.Signal != null && LevelGate == 0 && !Heard(World.Signal(q.Signal)); } }

        /// <summary>What comes before the story's step right now, or null when the step itself is next.</summary>
        public Errand Aside()
        {
            if (BottleWaiting && AtHome) return new Errand { Text = "A bottle has washed up on the beach", Kind = "bottle" };
            if (CallWaiting) return new Errand { Text = AtHome ? "Someone is calling: tune in at the radio" : "Someone is calling: sail home to the radio", Kind = AtHome ? "radio" : "exit" };
            int gate = LevelGate;
            if (gate == 0) return null;
            var e = Meanwhile();
            e.Text += "\n<size=26><color=#FFFFFFB0>Level " + State.level + " of " + gate + "  \u00B7  " + State.xp + "/" + XpToNext(State.level) + " XP</color></size>";
            return e;
        }

        /// <summary>The best thing to do for experience: an island's plan, the improvement it teaches, a better workshop.</summary>
        Errand Meanwhile()
        {
            var open = Content.Islands.Where(i => Unlocked(World.Location(i.Location))).ToList();
            var plan = open.FirstOrDefault(i => !HasPlan(i) && i.Location == State.location) ?? open.FirstOrDefault(i => !HasPlan(i));
            if (plan != null)
            {
                bool here = plan.Location == State.location;
                return new Errand { Text = here ? "Find what was left on this island" : "Explore " + World.Location(plan.Location).Name, Kind = here ? "plan" : "exit" };
            }
            var perk = open.FirstOrDefault(i => !HasPerk(i.Perk));
            if (perk != null)
            {
                // The island's own material first (from the island itself), then the workbench.
                bool enough = CountAll(perk.Ingredient) >= Content.Recipes[perk.Perk].Inputs.First(c => c.id == perk.Ingredient).n;
                if (enough) return new Errand { Text = "Build the " + Content.NameOf(perk.Perk) + " at the workbench", Kind = AtHome ? "workbench" : "exit" };
                return new Errand { Text = "Gather " + Content.NameOf(perk.Ingredient) + " on " + World.Location(perk.Location).Name, Kind = perk.Location == State.location ? perk.Node : "exit" };
            }
            if (Level("furnace") == 0 && State.level >= Content.Pieces["furnace"].Level) return new Errand { Text = "Build a furnace at camp (BUILD)" };
            return new Errand { Text = "Sail out, fight and gather for experience" };
        }

        // ------------------------------------------------------------------ while you were away

        /// <summary>Real seconds away after which the camp has had a night to itself.</summary>
        public const double NightAway = 4 * 3600;

        /// <summary>The player is back after hours away and the camp has changed (the HUD says so).</summary>
        public event Action CameBack;

        /// <summary>Palms, ferns and crates at home grow back on playing time only, so the camp looked the same every
        /// morning. Hours away bring it all back and fill the rain catcher; hunger, thirst and enemies are left alone.</summary>
        void WhileAway()
        {
            double now = RealNow();
            bool night = State.seenAt > 0 && now - State.seenAt >= NightAway;
            State.seenAt = now;
            if (!night) return;
            foreach (var n in State.nodes) if (n.respawnAt > 0 && n.key.IndexOf(':') < 0) { n.respawnAt = 0; n.hitsUsed = 0; }
            var rain = Build("raincatcher");
            if (rain != null && rain.done) { rain.stored = Content.RainCap; rain.stamp = Now; }
            CameBack?.Invoke();
            Changed?.Invoke();
        }
    }
}
