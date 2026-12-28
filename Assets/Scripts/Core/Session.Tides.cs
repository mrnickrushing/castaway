using System;
using System.Collections.Generic;
using System.Linq;

namespace LastTide.Core
{
    public enum Sky { Fair, Rain, Storm }

    /// <summary>The widget's snapshot (JSON keys are these field names; the Swift side reads the same ones).</summary>
    [Serializable]
    public sealed class ShoreReport
    {
        public const int Hours = 24;
        public bool settled;
        public long hour0, bottleAt, offersEnd, energyFullAt;
        public int[] sky = new int[Hours];
        public string tide = "";
    }

    /// <summary>A feat: shown in the journal with its prize, and posted to Game Center / Play Games under the same id.</summary>
    public sealed class FeatDef { public string Id, Name, How; public int Coins; public Func<Session, bool> Earned; }

    /// <summary>What the bottle on the beach held.</summary>
    public sealed class BottleFind { public string Note; public List<ItemCount> Items = new List<ItemCount>(); }

    /// <summary>A tide that rules a week once Red Jack is gone: harder, and worth more.</summary>
    public sealed class TideDef { public string Id, Name, Blurb; public float Xp = 1, Finds = 1, Aggro = 1; public int Bag; }

    /// <summary>One line of a journal page: what it is and whether it's done.</summary>
    public struct JournalLine { public string Text; public bool Done; }

    public static partial class Content
    {
        static void ExtendTides()
        {
            // The day's bottle on the home beach (the session decides when it stands) and the pools that only shine at night.
            Node("bottle", "Message in a Bottle", ToolUse.None, 1.2f, 1, -1f, new ItemCount[0], null);
            Node("moonpool", "Moonlit Pool", ToolUse.None, 2.0f, 1, 600f, new[] { I("pearl", 1) }, new[] { I("doubloon", 4) });
        }
    }

    public static class Tides
    {
        public static readonly List<FeatDef> Feats = new List<FeatDef>
        {
            new FeatDef { Id = "first_shelter", How = "Build a shelter", Name = "A Roof of Sorts", Coins = 10, Earned = s => s.Built("shelter") },
            new FeatDef { Id = "level_5", How = "Reach level 5", Name = "Finding Your Feet", Coins = 10, Earned = s => s.State.level >= 5 },
            new FeatDef { Id = "level_10", How = "Reach level 10", Name = "Islander", Coins = 15, Earned = s => s.State.level >= 10 },
            new FeatDef { Id = "level_20", How = "Reach level 20", Name = "Old Hand", Coins = 25, Earned = s => s.State.level >= 20 },
            new FeatDef { Id = "level_30", How = "Reach level 30", Name = "Master of the Cove", Coins = 40, Earned = s => s.State.level >= 30 },
            new FeatDef { Id = "pirates_10", How = "Defeat 10 raiders", Name = "Jack's Men Know You", Coins = 15, Earned = s => s.State.pirates >= 10 },
            new FeatDef { Id = "pirates_50", How = "Defeat 50 raiders", Name = "Scourge of the Camp", Coins = 25, Earned = s => s.State.pirates >= 50 },
            new FeatDef { Id = "pirates_200", How = "Defeat 200 raiders", Name = "The Raiders' Bane", Coins = 40, Earned = s => s.State.pirates >= 200 },
            new FeatDef { Id = "first_voyage", How = "Land on another island", Name = "Off the Beach", Coins = 10, Earned = s => s.IslesReached >= 1 },
            new FeatDef { Id = "three_isles", How = "Land on three islands", Name = "Island Hopper", Coins = 15, Earned = s => s.IslesReached >= 3 },
            new FeatDef { Id = "every_isle", How = "Land on every island", Name = "The Whole Chart", Coins = 30, Earned = s => Content.Islands.Count > 0 && Content.Islands.All(i => s.Flag("visited_" + i.Location)) },
            new FeatDef { Id = "companion", How = "Have two companions", Name = "Good Company", Coins = 20, Earned = s => s.OwnedPets.Count >= 2 },
            new FeatDef { Id = "ten_builds", How = "Build ten things at camp", Name = "A Proper Camp", Coins = 20, Earned = s => s.State.builds.Count(b => b.done) + s.State.pieces.Count >= 10 },
            new FeatDef { Id = "hundred_foes", How = "Win 100 fights", Name = "A Hundred Fights", Coins = 25, Earned = s => s.State.kills >= 100 },
        };

        public static readonly TideDef[] Weeks =
        {
            new TideDef { Id = "red", Name = "Red Tide", Blurb = "Everything on the islands is keener and bolder this week. Every fight teaches twice as much.", Xp = 2f, Aggro = 1.25f },
            new TideDef { Id = "spring", Name = "Spring Tide", Blurb = "The sea is throwing things ashore: twice the lucky finds, and fuller sailors' bags. The dens are restless.", Finds = 2f, Bag = 1, Aggro = 1.15f },
            new TideDef { Id = "wreckers", Name = "Wreckers' Moon", Blurb = "Long bright nights. Half as much again from all you learn, more finds, and things that see you from further off.", Xp = 1.5f, Finds = 1.5f, Aggro = 1.2f },
        };

        public static readonly string[] Notes =
        {
            "\"Day forty. The water cask is green. If you read this, boil everything.\"",
            "\"To whoever finds this: the reef took the Marigold. Tell Port Hale we tried.\"",
            "\"Three lights on the ridge mean a ship. One light means me. Look for one light.\"",
            "\"Jack buries nothing. He keeps it all by his fire where he can count it.\"",
            "\"Mara, the weir is set at the creek mouth. Don't wait supper.\"",
            "\"The bees don't mind the smoke. It's the boars you watch for.\"",
            "\"If the tide brings you this, it brought me somewhere too. Good luck to us both.\"",
            "\"Salt it, dry it, hang it high. That's all I know about staying alive.\"",
        };

        /// <summary>What a bottle can hold besides its note (the last is the rare one).</summary>
        public static readonly ItemCount[] BottleGifts =
        {
            Content.I("doubloon", 8), Content.I("bandage", 1), Content.I("rope", 2), Content.I("doubloon", 12), Content.I("coconut", 3),
            Content.I("nails", 4), Content.I("rum", 1), Content.I("pearl", 1), Content.I("doubloon", 6), Content.I("supply_crate", 1),
        };

        /// <summary>The trading post's wider stock: the three packs it always had, and what else turns up.</summary>
        public static readonly List<OfferDef> Stock = new List<OfferDef>
        {
            new OfferDef { Id = "medic", Name = "Ship's Surgeon's Roll", Blurb = "Clean linen, a bottle for the pain and something to eat while it mends.", Art = "offer_starter", Price = 30,
                Items = new[] { Content.I("bandage", 5), Content.I("rum", 1), Content.I("meat", 2) } },
            new OfferDef { Id = "rigger", Name = "Rigger's Bundle", Blurb = "Rope, sailcloth and nails: what holds a camp together.", Art = "offer_builder", Price = 30,
                Items = new[] { Content.I("rope", 8), Content.I("cloth", 6), Content.I("nails", 8) } },
            new OfferDef { Id = "galley", Name = "Galley Stores", Blurb = "A cook's share of the stores, and the energy of a full belly.", Art = "offer_fisher", Price = 28,
                Items = new[] { Content.I("fish_cooked", 4), Content.I("meat", 4), Content.I("water", 6), Content.I("coconut", 4) }, Energy = 30 },
            new OfferDef { Id = "smith", Name = "Smith's Sack", Blurb = "Ore and scrap for the forge.", Art = "offer_builder", Price = 40,
                Items = new[] { Content.I("iron_ore", 10), Content.I("scrap", 12), Content.I("stone", 12) } },
            new OfferDef { Id = "powder", Name = "Powder Keg", Blurb = "Dry powder and a tot of rum. Somebody will miss this.", Art = "offer_builder", Price = 45,
                Items = new[] { Content.I("gunpowder", 4), Content.I("rum", 2) } },
            new OfferDef { Id = "second_wind", Name = "Second Wind", Blurb = "A long drink, a hot meal and a fair breeze.", Art = "offer_fisher", Price = 22,
                Items = new[] { Content.I("water", 4), Content.I("fish_cooked", 2) }, Energy = 60 },
        };

        /// <summary>The rare one: at most one of these in a rotation.</summary>
        public static readonly List<OfferDef> Rare = new List<OfferDef>
        {
            new OfferDef { Id = "rare_chest", Name = "A Captain's Chest", Blurb = "Locked, heavy, and nobody's asking where it came from.", Price = 120, Items = new[] { Content.I("gold_chest", 1) } },
            new OfferDef { Id = "rare_pearls", Name = "A Diver's Pouch", Blurb = "Pearls from somewhere deep. He won't say where.", Price = 60, Items = new[] { Content.I("pearl", 4) } },
            new OfferDef { Id = "rare_crates", Name = "Wrecker's Haul", Blurb = "Three crates off a ship that never made port.", Price = 70, Items = new[] { Content.I("supply_crate", 3) } },
        };

        internal static uint Mix(long n)
        {
            ulong z = (ulong)n + 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL; z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return (uint)((z ^ (z >> 31)) >> 16);
        }
    }

    /// <summary>
    /// Reasons to come back and things to finish: the day's bottle on the beach, a trading post whose stock turns over,
    /// weather off the real clock, pools that only shine at night, a job for each companion, the journal (island pages
    /// and feats that pay), a grade for every trip, and the hard weeks after Red Jack.
    /// </summary>
    public sealed partial class Session
    {
        // ------------------------------------------------------------------ the bottle

        public event Action<BottleFind> BottleOpened;

        /// <summary>Today's bottle is still on the beach (one each local day, once the camp is settled).</summary>
        public bool BottleWaiting { get { return Settled && State.bottleDay < Today; } }

        /// <summary>Opens the day's bottle: a note and a small gift, the same for the whole day. Null if there's no room.</summary>
        public BottleFind OpenBottle()
        {
            if (!BottleWaiting) return null;
            uint h = Tides.Mix(Today * 7919L);
            var gift = Tides.BottleGifts[h % 100 < 5 ? Tides.BottleGifts.Length - 1 : (int)(h / 100 % (uint)(Tides.BottleGifts.Length - 1))];
            var find = new BottleFind { Note = Tides.Notes[(int)(h / 1000 % (uint)Tides.Notes.Length)] };
            find.Items.Add(gift);
            if (!Fits(find.Items)) { NoRoom(); return null; }
            State.bottleDay = Today;
            Give(gift.id, gift.n);
            AddXp(5);
            BottleOpened?.Invoke(find);
            Changed?.Invoke();
            return find;
        }

        /// <summary>Things that stand only some of the time: the bottle until it's opened, the moonlit pools after dark.</summary>
        bool Out(string kind) { return kind == "bottle" ? !BottleWaiting : kind == "moonpool" && !IsNight; }

        // ------------------------------------------------------------------ weather

        /// <summary>Tests and screenshots hold a sky (-1: the real one).</summary>
        public int ForcedSky = -1;

        /// <summary>The sky over the whole archipelago, turning each real hour: mostly fair, rain often, a storm now and
        /// then. Fair until level 5: the first impression of the islands is a sunny one.</summary>
        public Sky Sky
        {
            get
            {
                if (ForcedSky >= 0) return (Sky)ForcedSky;
                return SkyTurns ? SkyAt(RealNow()) : Sky.Fair;
            }
        }

        public bool SkyTurns { get { return Settled && State.level >= 5; } }

        /// <summary>The sky at a real time (seconds), now or ahead: the forecast is fixed, so the widget can show it.</summary>
        public static Sky SkyAt(double t)
        {
            uint r = Tides.Mix((long)Math.Floor(t / 3600) * 31 + 5) % 100;
            return r < 62 ? Sky.Fair : r < 88 ? Sky.Rain : Sky.Storm;
        }

        /// <summary>What the home-screen widget shows (Platform/Shorewatch): the sky for the next day hour by hour and
        /// when the bottle, the trading post and the castaway's energy come round. Times are real seconds; 0 = now.</summary>
        public ShoreReport Shore()
        {
            double now = RealNow();
            var r = new ShoreReport { settled = Settled, hour0 = (long)Math.Floor(now / 3600) * 3600, tide = Tide != null ? Tide.Name : "" };
            for (int h = 0; h < ShoreReport.Hours; h++) r.sky[h] = SkyTurns ? (int)SkyAt(r.hour0 + h * 3600.0) : 0;
            r.bottleAt = BottleWaiting ? 0 : (long)(Today + 1) * 86400 - UtcOffsetSeconds;
            r.offersEnd = (long)(now + OffersLeft);
            r.energyFullAt = State.energy >= World.EnergyMax ? 0 : (long)(now + NextEnergyIn + (World.EnergyMax - Math.Floor(State.energy) - 1) * World.EnergyEvery);
            return r;
        }

        /// <summary>Seconds until the sky turns.</summary>
        public double SkyLeft { get { return 3600 - RealNow() % 3600; } }

        public static string SkySays(Sky s)
        {
            return s == Sky.Rain ? "Rain: the fish bite, and enemies see a little less far" : s == Sky.Storm ? "Storm: the sea throws up twice the finds, and everything is on edge" : "Fair weather";
        }

        // ------------------------------------------------------------------ the week's tide (after Red Jack)

        /// <summary>The tide ruling this week, once the story is done; null before.</summary>
        public TideDef Tide { get { return Flag("redjack_dead") ? Tides.Weeks[(int)(Tides.Mix(Today / 7) % (uint)Tides.Weeks.Length)] : null; } }
        public int TideDaysLeft { get { return 7 - (int)(((long)Today % 7 + 7) % 7); } }

        // ------------------------------------------------------------------ companions' jobs

        public static string PetJob(string id)
        {
            switch (id)
            {
                case "husky": return "Carries: two more things in every sailor's bag.";
                case "fox": return "Sniffs things out: half as many lucky finds again.";
                case "wolf": return "Keeps watch: enemies notice you from less far.";
            }
            return "Fights at your side.";
        }

        bool PetIs(string id) { var p = ActivePet; return p != null && p.Id == id; }

        // What the weather, the week and the companion change, read where each rule lives.
        float XpScale { get { var t = Tide; return t != null ? t.Xp : 1; } }
        double FindChance { get { var t = Tide; return Math.Min(0.6, 0.14 * (Sky == Sky.Storm ? 2 : 1) * (t != null ? t.Finds : 1) * (PetIs("fox") ? 1.5 : 1)); } }
        int BagExtra { get { var t = Tide; return (PetIs("husky") ? 2 : 0) + (t != null ? t.Bag : 0); } }
        float AggroMood { get { var t = Tide; var k = Sky; return (k == Sky.Storm ? 1.15f : k == Sky.Rain ? 0.92f : 1f) * (t != null ? t.Aggro : 1) * (PetIs("wolf") ? 0.85f : 1f); } }

        // ------------------------------------------------------------------ the trading post's stock

        /// <summary>What the post sells this rotation: four packs picked from its stock, one rare thing, and one island's own
        /// material from an island already reached (at a price: it saves a trip, it doesn't replace the plan).</summary>
        public List<OfferDef> OffersNow
        {
            get
            {
                double left = OffersLeft;       // starts a rotation if none is running
                long seed = (long)State.offerStart;
                var pool = World.Offers.Concat(Tides.Stock).ToList();
                var list = new List<OfferDef>();
                for (int i = 0; i < 4 && pool.Count > 0; i++) { int k = (int)(Tides.Mix(seed + i * 101) % (uint)pool.Count); list.Add(pool[k]); pool.RemoveAt(k); }
                list.Add(Tides.Rare[(int)(Tides.Mix(seed + 977) % (uint)Tides.Rare.Count)]);
                var reached = Content.Islands.Where(i => Flag("visited_" + i.Location)).ToList();
                if (reached.Count > 0)
                {
                    // Picked once a rotation: a new island reached meanwhile must not swap the offer (or sell a second pair).
                    var isl = reached.FirstOrDefault(i => i.Ingredient == State.postMat);
                    if (isl == null) { isl = reached[(int)(Tides.Mix(seed + 31337) % (uint)reached.Count)]; State.postMat = isl.Ingredient; }
                    list.Add(new OfferDef { Id = "mat_" + isl.Ingredient, Name = Content.NameOf(isl.Ingredient), Price = 40, Items = new[] { Content.I(isl.Ingredient, 2) },
                        Blurb = "From " + World.Location(isl.Location).Name + ", by a trader who made the trip for you. Two, no more." });
                }
                return list;
            }
        }

        // ------------------------------------------------------------------ feats

        public int IslesReached { get { return State.flags.Count(f => f.StartsWith("visited_") && f != "visited_" + World.HomeId); } }
        public bool FeatClaimed(FeatDef f) { return Flag("feat_" + f.Id); }
        public int FeatsWaiting { get { return Tides.Feats.Count(f => !FeatClaimed(f) && f.Earned(this)); } }

        public bool ClaimFeat(FeatDef f)
        {
            if (FeatClaimed(f) || !f.Earned(this)) return false;
            SetFlag("feat_" + f.Id);
            Give("doubloon", f.Coins);
            Changed?.Invoke();
            return true;
        }

        // ------------------------------------------------------------------ the journal

        public const int PageCoins = 20, CompanyCoins = 30;
        public const string CompanyPage = "company";

        // Saves from before the journal have no flag: the material in the backpack or the camp chest counts too.
        bool FoundMaterial(IslandDef i) { return Flag("found_" + i.Ingredient) || HasPerk(i.Perk) || Count(i.Ingredient) > 0 || Inventory.Count(State.chest, i.Ingredient) > 0; }

        /// <summary>A journal page: an island's four lines, or (id <see cref="CompanyPage"/>) the people and animals met.</summary>
        public List<JournalLine> Page(string id)
        {
            var lines = new List<JournalLine>();
            if (id == CompanyPage)
            {
                foreach (var sig in World.Signals) lines.Add(new JournalLine { Text = Rescued(sig) ? sig.Npc + ", rescued" : "A voice on the radio", Done = Rescued(sig) });
                lines.Add(new JournalLine { Text = FoundBiscuit ? "Biscuit, the bosun's dog" : "A dog, somewhere", Done = FoundBiscuit });
                return lines;
            }
            var i = Content.IslandOf(id); if (i == null || i.Location != id) return lines;
            bool been = Flag("visited_" + id), mat = FoundMaterial(i), plan = HasPlan(i), built = HasPerk(i.Perk);
            lines.Add(new JournalLine { Text = been ? "Landed on " + World.Location(id).Name : "An island not yet reached", Done = been });
            lines.Add(new JournalLine { Text = mat ? Content.NameOf(i.Ingredient) + ", found here" : "Something only this island has", Done = mat });
            lines.Add(new JournalLine { Text = plan ? i.PlanTitle : "Something left behind at the landmark", Done = plan });
            lines.Add(new JournalLine { Text = built ? Content.NameOf(i.Perk) + ": " + i.Effect : "A camp improvement, not yet built", Done = built });
            return lines;
        }

        public static IEnumerable<string> Pages { get { return Content.Islands.Select(i => i.Location).Concat(new[] { CompanyPage }); } }
        public bool PageDone(string id) { var p = Page(id); return p.Count > 0 && p.All(l => l.Done); }
        public bool PageClaimed(string id) { return Flag("page_" + id); }
        public int PagesWaiting { get { return Pages.Count(p => PageDone(p) && !PageClaimed(p)); } }
        public int JournalWaiting { get { return PagesWaiting + FeatsWaiting; } }

        public bool ClaimPage(string id)
        {
            if (PageClaimed(id) || !PageDone(id)) return false;
            SetFlag("page_" + id);
            Give("doubloon", id == CompanyPage ? CompanyCoins : PageCoins);
            Changed?.Invoke();
            return true;
        }

        // ------------------------------------------------------------------ trip grades

        /// <summary>How a trip went, in points: what was carried home, fights won, doubloons, and above all the things
        /// that happen once (a plan, a rescue, something learned). A fall costs.</summary>
        public static int TripScore(TripLog t)
        {
            if (t == null) return 0;
            int items = Math.Min(60, t.gained.Sum(g => g.n)), kills = t.kills.Sum(k => k.n);
            return Math.Max(0, items + kills * 8 + t.coins / 2 + t.plans.Count * 30 + t.rescued.Count * 30 + t.learned.Count * 15 + t.perks.Count * 15 - t.falls * 25);
        }

        public static string TripGrade(TripLog t) { int s = TripScore(t); return s >= 130 ? "S" : s >= 80 ? "A" : s >= 40 ? "B" : "C"; }
    }
}
