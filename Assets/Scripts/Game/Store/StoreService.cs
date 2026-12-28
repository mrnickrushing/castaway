using System;
using System.Collections.Generic;
using System.Linq;
using LastTide.Core;
using UnityEngine;

namespace LastTide.Game
{
    public enum PurchaseOutcome { Paid, Cancelled, Failed }

    /// <summary>Real-money store abstraction. The game only talks to this interface.</summary>
    public interface IStore
    {
        bool Ready { get; }
        /// <summary>Localized price ("$4.99", "4,99 €") or null if unknown.</summary>
        string Price(string productId);
        /// <summary>Calls back with the outcome and the transaction id (Paid, may be null) or a message.</summary>
        void Purchase(string productId, Action<PurchaseOutcome, string> done);
        void Restore(Action<int> done);
        /// <summary>The account's one-time transactions, for <see cref="Session.ReconcilePurchases"/> (null if unavailable).</summary>
        void Receipts(Action<List<StoreReceipt>> done);
        /// <summary>Ids on the store's list of this product's payments as last heard, or null if it hasn't been.</summary>
        IEnumerable<string> Known(string productId);
        /// <summary>Ties purchases to a signed-in account (Sign in with Apple user id), or null to go anonymous.</summary>
        void Identify(string appUserId);
    }

    /// <summary>
    /// Picks the store implementation:
    ///  • RevenueCat (App Store, Google Play) on device when the RevenueCat Unity SDK is installed (which defines
    ///    LASTTIDE_REVENUECAT) and RevenueCatStore.ApiKey is set (see docs/STORE.md).
    ///  • TestStore otherwise: instant fake purchases in the editor and development builds only.
    ///    In a release build without RevenueCat, purchases are disabled, never free.
    /// </summary>
    public static class Store
    {
        static IStore _store;
        public static IStore Current
        {
            get
            {
                if (_store != null) return _store;
#if LASTTIDE_REVENUECAT
                // The RevenueCat package is installed (LastTide.Game.asmdef versionDefines); it's used once the
                // project's SDK key for the platform is filled in, and on device only (the Editor has no store).
                _store = RevenueCatStore.Configured && !Application.isEditor ? RevenueCatStore.Create() : (IStore)new TestStore();
#else
                _store = new TestStore();
#endif
                return _store;
            }
        }

        public static string PriceOf(string productId)
        {
            var p = Current.Price(productId);
            if (!string.IsNullOrEmpty(p)) return p;
            var def = Catalog.Product(productId);
            return def != null ? def.FallbackPrice : "?";
        }

        static float _openUntil; static bool _unanswered;

        /// <summary>
        /// Buys a product and grants it through the simulation (idempotent per transaction). A pending
        /// marker is saved first, so a purchase charged while the app dies is delivered by <see cref="Reconcile"/>.
        /// </summary>
        public static void Buy(string productId, Action<bool, string> done = null)
        {
            // One at a time: RevenueCat keeps a single callback, so a second tap would take over the first purchase's answer.
            if (Time.realtimeSinceStartup < _openUntil) { if (done != null) done(false, "The store is still answering. Try again in a moment."); return; }
            var refused = G.Session.BuyRefused(productId);
            if (refused != null) { if (done != null) done(false, refused); return; }
            // Offline nothing can be charged, and a marker left behind could later take a purchase made on another device for this one.
            if (Application.internetReachability == NetworkReachability.NotReachable) { if (done != null) done(false, "No internet connection. Connect and try again."); return; }
            var marker = G.Session.BeginPurchase(productId, Current.Known(productId));
            if (!GameRoot.Instance.SaveSurely())
            {
                // Without the marker on disk, a charge followed by a crash could never be delivered: don't open checkout.
                G.Session.State.pendingPurchases.Remove(marker);
                Telemetry.Record("Purchase.failed", ("Purchase.product", productId), ("Purchase.reason", "save"));
                if (done != null) done(false, "Couldn't save just now, so nothing was bought. Free some space on your phone and try again.");
                return;
            }
            Telemetry.Record("Purchase.started", ("Purchase.product", productId));
            _openUntil = Time.realtimeSinceStartup + 120; // shortcut: an answer that never comes frees the shop after two minutes
            bool late = _unanswered; // an earlier purchase was never answered, so this answer may be that one's
            _unanswered = true;
            Current.Purchase(productId, (outcome, txOrMessage) =>
            {
                _openUntil = 0;
                _unanswered = late;
                bool ok = false; string msg = null;
                switch (outcome)
                {
                    case PurchaseOutcome.Paid when late: // for this try or the earlier one: the store's list says which
                        msg = "Thank you! Your purchase is on its way.";
                        Reconcile();
                        break;
                    case PurchaseOutcome.Paid:
                        ok = G.Session.GrantPurchase(productId, txOrMessage, marker);
                        if (!ok) msg = "Already delivered.";
                        Telemetry.Record("Purchase.completed", ("Purchase.product", productId), ("Purchase.delivered", ok ? "true" : "false"));
                        Reconcile(); // an earlier try at it may have been charged too
                        break;
                    case PurchaseOutcome.Cancelled:
                        if (!late) G.Session.State.pendingPurchases.Remove(marker); // else it stays and the store's list decides
                        msg = txOrMessage;
                        Telemetry.Record("Purchase.cancelled", ("Purchase.product", productId));
                        break;
                    default: // the store may still have charged (network drop, Ask to Buy): keep watching
                        msg = txOrMessage;
                        Telemetry.Record("Purchase.failed", ("Purchase.product", productId), ("Purchase.reason", Reason(txOrMessage)));
                        Reconcile();
                        break;
                }
                GameRoot.Instance.Save(); // persist at once after a paid grant
                done?.Invoke(ok, msg);
            });
        }

        /// <summary>The store's message, short, for the statistics (the reason a purchase failed).</summary>
        static string Reason(string message)
        {
            if (string.IsNullOrEmpty(message)) return "unknown";
            return Telemetry.Scrub(message, 80);
        }

        /// <summary>Delivers purchases this device started that never got their reward (crash, lost callback).</summary>
        public static void Reconcile()
        {
            if (G.Session == null || !G.Session.HasPendingPurchases) return;
            Current.Receipts(Deliver);
        }

        /// <summary>Matches the store's transactions against this device's pending purchases.</summary>
        public static void Deliver(List<StoreReceipt> receipts)
        {
            if (G.Session == null || !G.Session.HasPendingPurchases || receipts == null) return;
            var got = G.Session.ReconcilePurchases(receipts);
            GameRoot.Instance.Save();
            if (got.Count > 0) Telemetry.Record("Purchase.reconciled", ("Purchase.count", got.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            if (got.Count > 0 && Hud.Instance != null) Hud.Instance.Toast("Your purchase arrived: " + string.Join(", ", got));
        }
    }

    public sealed class TestStore : IStore
    {
        static bool Allowed { get { return Application.isEditor || Debug.isDebugBuild; } }
        public bool Ready { get { return Allowed; } }
        public string Price(string productId) { return null; }

        public void Purchase(string productId, Action<PurchaseOutcome, string> done)
        {
            if (!Allowed) { done(PurchaseOutcome.Failed, "The store isn't available yet."); return; }
            Debug.Log("[TestStore] Simulated purchase of " + productId);
            done(PurchaseOutcome.Paid, "test-" + Guid.NewGuid().ToString("N"));
        }

        public void Restore(Action<int> done) { done(0); }
        public IEnumerable<string> Known(string productId) { return null; }
        public void Receipts(Action<List<StoreReceipt>> done) { done(new List<StoreReceipt>()); }
        public void Identify(string appUserId) { }
    }

#if LASTTIDE_REVENUECAT
    /// <summary>
    /// App Store and Google Play purchases via RevenueCat. Requires the RevenueCat Unity SDK (Purchases) and the
    /// project's public SDK keys (<see cref="AppleKey"/>, <see cref="GoogleKey"/>). Product ids must match
    /// Catalog.Products, App Store Connect and Play Console (docs/ANDROID.md). Compiled only when LASTTIDE_REVENUECAT
    /// is defined.
    /// </summary>
    public sealed class RevenueCatStore : IStore
    {
        /// <summary>RevenueCat → Project → API keys: the App Store (appl_...) and Play Store (goog_...) public keys.
        /// Public by design (they ship in the app).</summary>
        public const string AppleKey = "appl_yPmoGUAkFUXhRODLFAHphhfckYc", GoogleKey = "goog_AOOeCDobDdAhqWkLFcHXTfeSIop";
#if UNITY_ANDROID
        public const string ApiKey = GoogleKey;
#else
        public const string ApiKey = AppleKey;
#endif
        public static bool Configured { get { return (ApiKey.StartsWith("appl_") || ApiKey.StartsWith("goog_")) && !ApiKey.Contains("REPLACE"); } }

        Purchases _purchases;
        bool _booted; // Purchases configures itself in its Start(); calls before that hit an unset native wrapper
        string _pendingUser; bool _hasPendingUser; // Identify() before boot
        readonly Dictionary<string, string> _prices = new Dictionary<string, string>();
        public bool Ready { get; private set; }

        sealed class Boot : MonoBehaviour
        {
            public RevenueCatStore Store;
            System.Collections.IEnumerator Start()
            {
                yield return null;
                Store._booted = true;
                if (Store._hasPendingUser) Store.Identify(Store._pendingUser); // reconciles once logged in
                else LastTide.Game.Store.Reconcile();
                Store.LoadPrices();
            }
        }

        /// <summary>RevenueCat reports transactions StoreKit re-delivers at launch (after a crash mid-purchase) here.</summary>
        sealed class Listener : Purchases.UpdatedCustomerInfoListener
        {
            public override void CustomerInfoReceived(Purchases.CustomerInfo info)
            {
                if (Switching) return;      // mid-switch it may still be the outgoing account's; the switch delivers
                // A purchase still being answered can be delivered here first: its marker is settled then, and the
                // buyer's answer doesn't give it again (Session.GrantPurchase).
                if (G.Session != null && G.Session.HasPendingPurchases) LastTide.Game.Store.Deliver(ToReceipts(info));
            }
        }

        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        static List<StoreReceipt> _list;   // as last heard, for the account signed in now
        public IEnumerable<string> Known(string productId) { return _list == null || Switching ? null : _list.Where(r => r.ProductId == productId).Select(r => r.TransactionId).ToList(); }

        static List<StoreReceipt> ToReceipts(Purchases.CustomerInfo info)
        {
            if (info == null || info.NonSubscriptionTransactions == null) return null;
            return _list = info.NonSubscriptionTransactions.Where(t => t != null)
                .Select(t => new StoreReceipt(t.ProductIdentifier, t.TransactionIdentifier, (t.PurchaseDate - Epoch).TotalSeconds)).ToList();
        }

        public static RevenueCatStore Create()
        {
            var s = new RevenueCatStore();
            var go = new GameObject("RevenueCat");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.SetActive(false);
            s._purchases = go.AddComponent<Purchases>();
            s._purchases.revenueCatAPIKeyApple = AppleKey;
            s._purchases.revenueCatAPIKeyGoogle = GoogleKey; // the SDK picks the key for the platform it runs on
            s._purchases.useRuntimeSetup = false;
            s._purchases.productIdentifiers = Catalog.Products.Select(p => p.Id).ToArray();
            s._purchases.listener = go.AddComponent<Listener>();
            go.AddComponent<Boot>().Store = s; // load prices one frame after Purchases.Start has configured the SDK
            go.SetActive(true);
            return s;
        }

        int _priceTries;

        /// <summary>Asked again until the shop has its prices: offline at launch, or (Android) the SDK's own first question
        /// about subscriptions answered in place of ours, with nothing in it.</summary>
        System.Collections.IEnumerator PricesLater()
        {
            yield return new WaitForSecondsRealtime(Mathf.Min(300, 3 << Mathf.Min(_priceTries++, 7)));
            LoadPrices();
        }

        void LoadPrices()
        {
            var ids = Catalog.Products.Select(p => p.Id).ToArray();
            _purchases.GetProducts(ids, (products, error) =>
            {
                if (error != null) Debug.LogWarning("[RevenueCat] " + error.Message);
                if (error != null || products == null || products.Count == 0) { _purchases.StartCoroutine(PricesLater()); return; }
                foreach (var p in products) _prices[p.Identifier] = p.PriceString;
                Ready = true;
            }, "inapp");
        }

        public string Price(string productId) { string p; return _prices.TryGetValue(productId, out p) ? p : null; }

        public void Purchase(string productId, Action<PurchaseOutcome, string> done)
        {
            if (!_booted) { done(PurchaseOutcome.Cancelled, "The store is still loading. Try again in a moment."); return; }
            _purchases.PurchaseProduct(productId, result =>
            {
                if (result.UserCancelled) { done(PurchaseOutcome.Cancelled, "Purchase cancelled."); return; }
                if (result.Error != null) { done(PurchaseOutcome.Failed, result.Error.Message); return; }
                var tx = result.StoreTransaction;
                // The answer to an earlier purchase, given up on after two minutes: its own marker delivers that one.
                if (tx != null && !string.IsNullOrEmpty(tx.ProductIdentifier) && tx.ProductIdentifier != productId) { done(PurchaseOutcome.Failed, "The store is still answering. Your purchase will arrive in a moment."); return; }
                // The id RevenueCat's own list uses, so the list never looks like a second payment; the store's id only if the
                // list that came along doesn't have this purchase yet.
                var r = ToReceipts(result.CustomerInfo);
                string id = r != null ? r.Where(x => x.ProductId == productId).OrderByDescending(x => x.PurchasedAt).Select(x => x.TransactionId).FirstOrDefault() : null;
                if (tx != null && (string.IsNullOrEmpty(id) || G.Session == null || G.Session.AlreadyGranted(id))) id = tx.TransactionIdentifier;
                done(PurchaseOutcome.Paid, id);
            }, "inapp");
        }

        public void Receipts(Action<List<StoreReceipt>> done)
        {
            if (!_booted || Switching) { done(null); return; }
            int tide = _tide;
            _purchases.GetCustomerInfo((info, error) =>
            {
                if (error != null) { Debug.LogWarning("[RevenueCat] customer info: " + error.Message); done(null); return; }
                if (tide != _tide || Switching) { done(null); return; }     // the account changed while RevenueCat answered
                done(ToReceipts(info));
            });
        }

        // RevenueCat answers one log in/out at a time: a switch asked for during another waits, and only the newest
        // wish is carried out. Answers from before an account change are dropped (_tide).
        string _wanted; bool _switching; int _tide;
        static bool Switching;

        public void Identify(string appUserId)
        {
            if (!_booted) { _pendingUser = appUserId; _hasPendingUser = true; return; }
            _hasPendingUser = false;
            _wanted = appUserId;
            _tide++;
            if (_switching) return;
            _switching = Switching = true;
            _list = null;
            Action after = () => { _switching = Switching = false; if (_wanted != appUserId) Identify(_wanted); };
            if (!string.IsNullOrEmpty(appUserId))
                _purchases.LogIn(appUserId, (info, created, error) =>
                {
                    bool stale = _wanted != appUserId;
                    after();
                    if (error != null) { Debug.LogWarning("[RevenueCat] log in: " + error.Message); return; }
                    if (stale || G.Session == null) return;
                    LastTide.Game.Store.Deliver(ToReceipts(info)); // first: a Starter Pack still owed comes with its contents
                    G.Session.RestoreNonConsumables(info.AllPurchasedProductIdentifiers); // one-time items follow the account
                });
            else if (_purchases.IsAnonymous()) { after(); if (!Switching) LastTide.Game.Store.Reconcile(); }   // nobody to log out (RevenueCat calls that an error)
            else
                _purchases.LogOut((info, error) =>
                {
                    bool stale = _wanted != appUserId;
                    after();
                    if (error != null) { Debug.LogWarning("[RevenueCat] log out: " + error.Message); return; }
                    if (!stale) LastTide.Game.Store.Deliver(ToReceipts(info));
                });
        }

        public void Restore(Action<int> done)
        {
            // A negative count means the shop could not be asked at all, which is not the same as owning nothing.
            if (!_booted || Switching) { done(-1); return; }
            int tide = _tide;
            _purchases.RestorePurchases((info, error) =>
            {
                if (error != null) { done(-1); return; }
                if (tide != _tide || Switching || G.Session == null) { done(-1); return; }   // signed out, switched or deleted meanwhile
                LastTide.Game.Store.Deliver(ToReceipts(info)); // what is still owed comes whole, before ownership is restored
                done(G.Session.RestoreNonConsumables(info.AllPurchasedProductIdentifiers));
            });
        }
    }
#endif
}
