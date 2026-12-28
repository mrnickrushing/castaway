using System;
using System.Collections.Generic;
using System.Linq;

namespace LastTide.Core
{
    /// <summary>A real-money product (App Store in-app purchase).</summary>
    public sealed class ProductDef
    {
        public string Id, Name, Blurb, FallbackPrice, Art;
        public int Coins, Energy;
        public ItemCount[] Items = new ItemCount[0];
        public bool Consumable = true;      // doubloon packs; one-time products are restored on a new device
        public string Perk;                 // a lasting upgrade ("bigpack": +BigPackSlots backpack slots)
        public bool Best;                   // shown with a "best value" ribbon
    }

    /// <summary>One App Store transaction, as the store reports it.</summary>
    public struct StoreReceipt
    {
        public string ProductId, TransactionId;
        public double PurchasedAt;
        public StoreReceipt(string p, string t, double at) { ProductId = p; TransactionId = t; PurchasedAt = at; }
    }

    [Serializable]
    public sealed class PendingPurchase
    {
        public string productId;
        public double startedAt;
        /// <summary>Payments for this product made since then that have been delivered.</summary>
        public int settled;
        /// <summary>The store's payments for this product that were already on its list when BUY was tapped: whatever is new
        /// after that is this one, however wrong the phone's clock is. (false: no list had been heard yet, the times decide.)</summary>
        public bool listed;
        public List<string> known = new List<string>();
    }

    /// <summary>A delivered payment, so an island that takes this one's place can be given what was paid for here.</summary>
    [Serializable]
    public sealed class PaidItem
    {
        public string productId, transactionId;
        public double startedAt;
        /// <summary>The season a pass was for, and the doubloons it paid (a pack's, or a second pass's).</summary>
        public int season, coins;
    }

    public static class Catalog
    {
        public static readonly List<ProductDef> Products = new List<ProductDef>
        {
            new ProductDef { Id = "lasttide.doubloons.small", Name = "Pouch of Doubloons", Blurb = "120 doubloons", FallbackPrice = "$0.99", Coins = 120, Art = "doubloon" },
            new ProductDef { Id = "lasttide.doubloons.medium", Name = "Purse of Doubloons", Blurb = "650 doubloons", FallbackPrice = "$4.99", Coins = 650, Art = "doubloon" },
            new ProductDef { Id = "lasttide.doubloons.large", Name = "Chest of Doubloons", Blurb = "1,400 doubloons", FallbackPrice = "$9.99", Coins = 1400, Art = "doubloon" },
            new ProductDef { Id = "lasttide.starter", Name = "Castaway Starter Pack", Blurb = "300 doubloons, a full meal, medicine, rope and a wooden spear. Once only.", FallbackPrice = "$1.99",
                Coins = 300, Energy = 100, Consumable = false, Art = "offer_starter",
                Items = new[] { Content.I("spear", 1), Content.I("bandage", 5), Content.I("meat", 6), Content.I("water", 6), Content.I("rope", 6) } },
            new ProductDef { Id = "lasttide.bigpack", Name = "Sailor's Big Backpack", Blurb = "10 more backpack slots, for good.", FallbackPrice = "$2.99", Consumable = false, Perk = "bigpack", Art = "offer_bigpack" },
            new ProductDef { Id = "lasttide.ultra", Name = "Survivor's Path: Ultra", Blurb = "Unlocks the golden Ultra rewards on every step of the Survivor's Path, past and future.", FallbackPrice = "$4.99",
                Consumable = false, Perk = "ultra", Art = "keyart" },
            new ProductDef { Id = Season.PremiumProduct, Name = "Season Pass: Premium", Blurb = "Unlocks the premium reward on every level of this season, including the companions.", FallbackPrice = "$4.99",
                Perk = "season", Art = "pirates" },
            new ProductDef { Id = "lasttide.captain", Name = "Captain's Chest", Blurb = "3,500 doubloons, a pirate cutlass and an iron harpoon.", FallbackPrice = "$19.99", Best = true,
                Coins = 3500, Energy = 200, Art = "offer_builder", Items = new[] { Content.I("cutlass", 1), Content.I("harpoon", 1) } },
        };

        public static ProductDef Product(string id) { return Products.FirstOrDefault(p => p.Id == id); }
    }

    /// <summary>Real-money purchases (granted exactly once per transaction, even across a crash) and doubloon shortcuts.</summary>
    public sealed partial class Session
    {
        public const int RefillEnergyCost = 40, RushCraftCost = 5, RecoverBagCost = 15;
        public const int BigPackSlots = 10;

        public bool Owns(string productId) { return Flag("owned_" + productId); }
        public bool HasPendingPurchases { get { return State.pendingPurchases.Count > 0; } }
        /// <summary>How long after BUY a payment can still belong to that tap (seconds): Ask to Buy, slow cards.</summary>
        public const double PendingFor = 3 * 86400;
        /// <summary>How far this phone's clock may be ahead of the store's.</summary>
        public const double PurchaseClockSlack = 900;
        /// <summary>What a second Season Pass pays instead: the doubloons the same money buys.</summary>
        public const int SeasonPassCoins = 650;
        public bool AlreadyGranted(string transactionId) { return !string.IsNullOrEmpty(transactionId) && State.grantedTx.Contains(transactionId); }

        /// <summary>Why the shop must not take money for this now, or null.</summary>
        public string BuyRefused(string productId)
        {
            var p = Catalog.Product(productId);
            if (p == null) return "That isn't for sale right now.";
            if (!p.Consumable && Owns(productId)) return "You already own this.";
            if (p.Perk == "season" && SeasonPremium) return "This season's premium is already yours.";
            return null;
        }

        /// <summary>Records that BUY was tapped; save before the store opens. An earlier try that was never answered keeps
        /// its own marker: it may still have been charged.</summary>
        /// <param name="known">ids of this product's payments on the store's list now, or null when it hasn't been heard.</param>
        public PendingPurchase BeginPurchase(string productId, IEnumerable<string> known = null)
        {
            var m = new PendingPurchase { productId = productId, startedAt = RealNow(), listed = known != null };
            if (known != null) m.known.AddRange(known);
            State.pendingPurchases.Add(m);
            return m;
        }

        /// <summary>The newest try at this product was cancelled: nothing was charged for it.</summary>
        public void EndPurchase(string productId)
        {
            int i = State.pendingPurchases.FindLastIndex(p => p.productId == productId);
            if (i >= 0) State.pendingPurchases.RemoveAt(i);
        }

        /// <summary>Gives what a paid product contains. A transaction id already granted gives nothing again.</summary>
        /// <param name="marker">what <see cref="BeginPurchase"/> gave for it; without it, the newest one of the product.</param>
        public bool GrantPurchase(string productId, string transactionId, PendingPurchase marker = null)
        {
            // The store's list can report a payment before the buyer's own answer comes, under another id: delivered then.
            if (marker != null && marker.settled > 0) return true;
            return Grant(productId, transactionId, marker ?? State.pendingPurchases.LastOrDefault(m => m.productId == productId), RealNow());
        }

        bool Grant(string productId, string transactionId, PendingPurchase marker, double paidAt)
        {
            var p = Catalog.Product(productId);
            if (p == null) { State.pendingPurchases.Remove(marker); return false; }
            // Already given: the marker stays, so the payment that really belongs to it is still found.
            if (AlreadyGranted(transactionId)) return false;
            if (!string.IsNullOrEmpty(transactionId)) State.grantedTx.Add(transactionId);
            State.pendingPurchases.Remove(marker);
            if (marker != null) marker.settled++;
            foreach (var m in State.pendingPurchases) if (m.productId == productId && Since(m, transactionId, paidAt)) m.settled++;
            if (!p.Consumable)
            {
                if (Owns(productId)) return false;
                SetFlag("owned_" + productId);
            }
            State.paid.Add(new PaidItem
            {
                productId = productId, transactionId = transactionId, startedAt = marker != null ? marker.startedAt : paidAt,
                season = p.Perk == "season" && !SeasonPremium ? Math.Max(SeasonNumber, State.seasonNo) : 0,
                coins = p.Perk == "season" && SeasonPremium ? SeasonPassCoins : p.Coins,
            });
            Pay(p);
            Toast?.Invoke(p.Name + " is yours!");
            Changed?.Invoke();
            return true;
        }

        /// <summary>Could this payment have been made after the marker was set?</summary>
        static bool Since(PendingPurchase m, string id, double paidAt)
        {
            return m.listed ? !m.known.Contains(id) : paidAt >= m.startedAt - PurchaseClockSlack;
        }

        /// <summary>Delivers a payment; a pass this season already has (paid twice, on two devices or late) pays doubloons.</summary>
        void Pay(ProductDef p)
        {
            if (p.Perk == "season" && SeasonPremium) State.coins += SeasonPassCoins; else Deliver(p);
        }

        void Deliver(ProductDef p)
        {
            State.coins += p.Coins;
            if (p.Energy > 0) State.energy = Math.Min(World.EnergyMax, State.energy + p.Energy);
            if (p.Perk == "bigpack") State.Repair(BackpackSize); // the new slots first: the pack's items may need them
            foreach (var i in p.Items) GiveOrHold(i.id, i.n);
            if (p.Perk == "season") GrantSeasonPremium();
        }

        /// <summary>Total backpack slots (more with the big backpack).</summary>
        public int BackpackSize { get { return Content.BackpackSlots + (Owns("lasttide.bigpack") ? BigPackSlots : 0); } }

        /// <summary>Delivers purchases this device started but never rewarded (the app died mid-purchase). Returns their names.</summary>
        public List<string> ReconcilePurchases(IEnumerable<StoreReceipt> receipts)
        {
            var got = new List<string>();
            if (receipts == null) return got;   // no answer from the store: nothing lapses unseen
            var list = receipts.Where(r => !string.IsNullOrEmpty(r.ProductId)).ToList();
            // Delivered under the buyer's own id while the store's list was behind: now that it is on the list, it is that one.
            foreach (var x in State.paid.Where(x => RealNow() - x.startedAt < PendingFor && !list.Any(r => r.TransactionId == x.transactionId)))
            {
                var late = list.Where(r => r.ProductId == x.productId && !AlreadyGranted(r.TransactionId) && Math.Abs(r.PurchasedAt - x.startedAt) < PendingFor
                    // nearer to it than to any tap still waiting for its payment
                    && !State.pendingPurchases.Any(m => m.productId == x.productId && Math.Abs(r.PurchasedAt - m.startedAt) <= Math.Abs(r.PurchasedAt - x.startedAt))).OrderBy(r => Math.Abs(r.PurchasedAt - x.startedAt)).FirstOrDefault();
                if (string.IsNullOrEmpty(late.TransactionId)) continue;
                State.grantedTx.Add(late.TransactionId);
                x.transactionId = late.TransactionId;
            }
            foreach (var m in State.pendingPurchases.OrderByDescending(x => x.startedAt).ToList())   // the newest try takes the newest payment
            {
                var paid = list.Where(r => r.ProductId == m.productId && Since(m, r.TransactionId, r.PurchasedAt) && r.PurchasedAt <= m.startedAt + PendingFor).ToList();
                var hit = paid.Where(r => !AlreadyGranted(r.TransactionId)).OrderByDescending(r => r.PurchasedAt).FirstOrDefault();
                // Not charged (yet), or everything charged since has been delivered, perhaps under the store's other id.
                if (hit.ProductId == null || paid.Count <= m.settled) continue;
                if (Grant(m.productId, hit.TransactionId, m, hit.PurchasedAt)) got.Add(Catalog.Product(m.productId).Name);
            }
            // Only now, with the payments looked at, do old tries lapse: a purchase on another device days later isn't theirs.
            State.pendingPurchases.RemoveAll(p => RealNow() - p.startedAt > PendingFor);
            return got;
        }

        /// <summary>This island takes the place of <paramref name="old"/> (the cloud's save, or a new game): what was paid for
        /// there comes along, with payments still waiting for approval. A new game gets the bought doubloons not yet spent.</summary>
        public void CarryPurchases(GameState old, bool newGame)
        {
            // The same payment by its id, or by the moment BUY was tapped (its id changes once the store's list catches up).
            var missing = old.paid.Where(x => !State.paid.Any(y => y.productId == x.productId
                && ((!string.IsNullOrEmpty(x.transactionId) && y.transactionId == x.transactionId) || Math.Abs(y.startedAt - x.startedAt) < 1))
                && (newGame || !AlreadyGranted(x.transactionId))).ToList();
            RestoreNonConsumables(Catalog.Products.Where(p => old.flags.Contains("owned_" + p.Id)).Select(p => p.Id));
            if (newGame)
            {
                State.coins += Math.Min(old.coins, old.grantedTx.Any(t => !old.paid.Any(x => x.transactionId == t)) ? old.coins : missing.Sum(x => x.coins));   // some bought before payments were noted: all of them
                State.seasonPremium = Math.Max(State.seasonPremium, old.seasonPremium);
            }
            else
                foreach (var x in missing)
                {
                    var p = Catalog.Product(x.productId);
                    if (p == null) continue;
                    if (p.Perk != "season") Deliver(p);
                    else if (x.season == 0 || (x.season == Math.Max(SeasonNumber, State.seasonNo) && SeasonPremium)) State.coins += Math.Max(x.coins, x.season == 0 ? 0 : SeasonPassCoins);
                    else if (x.season == Math.Max(SeasonNumber, State.seasonNo)) GrantSeasonPremium();   // a pass for a season gone by has done its work
                }
            State.paid.AddRange(missing);
            State.grantedTx.AddRange(old.grantedTx.Except(State.grantedTx).ToList());
            State.pendingPurchases.AddRange(old.pendingPurchases.Where(m => !State.pendingPurchases.Any(x => x.productId == m.productId && x.startedAt == m.startedAt)
                ).ToList());
            // Delivered on one of the two islands: its marker, saved with the other, must not deliver it again.
            State.pendingPurchases.RemoveAll(m => State.paid.Any(x => x.productId == m.productId && Math.Abs(x.startedAt - m.startedAt) < 1));
        }

        /// <summary>One-time products the account owns come back on a new device. Returns how many were restored.</summary>
        public int RestoreNonConsumables(IEnumerable<string> productIds)
        {
            int n = 0;
            foreach (var id in productIds ?? new string[0])
            {
                var p = Catalog.Product(id);
                if (p == null || p.Consumable || Owns(id)) continue;
                SetFlag("owned_" + id);
                // The lasting perk comes back; the starter pack's consumables were used on the old device.
                if (p.Perk != null) Deliver(new ProductDef { Perk = p.Perk });
                n++;
            }
            if (n > 0) Changed?.Invoke();
            return n;
        }

        // ------------------------------------------------------------------ doubloon shortcuts

        public bool Spend(int coins)
        {
            if (State.coins < coins) { Toast?.Invoke("Not enough doubloons"); return false; }
            State.coins -= coins;
            Changed?.Invoke();
            return true;
        }

        public bool RefillEnergy()
        {
            if (State.energy >= World.EnergyMax) { Toast?.Invoke("Energy is already full"); return false; }
            if (!Spend(RefillEnergyCost)) return false;
            State.energy = World.EnergyMax;
            State.energyStamp = RealNow();
            return true;
        }

        /// <summary>Doubloons to arrive at once: one per half minute still to go.</summary>
        public int RushTravelCost { get { var t = State.travel; return t == null ? 0 : Math.Max(2, (int)Math.Ceiling((t.arriveAt - RealNow()) / 30.0)); } }

        public bool RushTravel()
        {
            if (State.travel == null || Arrived) return false;
            if (!Spend(RushTravelCost)) return false;
            State.travel.arriveAt = RealNow();
            return true;
        }

        public bool RushCraft(string station)
        {
            var j = Job(station);
            // Charge what the SKIP button shows; a job that is already done (waiting for room) needs no rush.
            if (j == null || j.doneAt <= Now || !Spend(RushCost(station))) return false;
            j.doneAt = Now;
            return true;
        }

        public bool RecoverBag()
        {
            var bag = NewestBag;
            if (bag == null || !Spend(RecoverBagCost)) return false;
            // Whatever doesn't fit lands at the castaway's feet.
            bag.location = State.location; bag.x = State.px; bag.z = State.pz;
            TakeBag(bag);
            return true;
        }
    }
}
