using UnityEngine;

namespace LastTide.Game
{
    /// <summary>
    /// Asking for an App Store rating, once: at a happy moment (a level's rewards claimed or home from a trip, level 4
    /// and up) a small card asks "Enjoying Last Tide?". RATE IT brings up Apple's own rating sheet; either answer
    /// means it never asks again on this device. Settings keeps a Rate row that opens the App Store page. On Android
    /// both open the game's Google Play page (the Play Store app, else the web page).
    /// </summary>
    public sealed partial class Hud
    {
        const string RateAskedPref = "lt_rate_asked";
        const int RateFromLevel = 4;
        public const string ReviewUrl = "https://apps.apple.com/app/id6832382482?action=write-review";
        /// <summary>Google Play: the Play Store app's page for the game, and the web page where there's no Play Store.</summary>
        public const string PlayPackage = "com.rushingtech.lasttide";
        public const string PlayMarketUrl = "market://details?id=" + PlayPackage, PlayWebUrl = "https://play.google.com/store/apps/details?id=" + PlayPackage;

        /// <summary>The store the player bought the game from, as rating texts name it.</summary>
        public static string StoreName { get { return Application.platform == RuntimePlatform.Android ? "Google Play" : "the App Store"; } }

        float _rateIn = -1;

        /// <summary>Never ask (the PlayBot sets it, so the card can't stall its run).</summary>
        public static bool RateOff;

        static bool RateAsked { get { return PlayerPrefs.GetInt(RateAskedPref, 0) == 1; } }

        static void MarkRateAsked() { PlayerPrefs.SetInt(RateAskedPref, 1); PlayerPrefs.Save(); }

        /// <summary>A good moment just happened: ask once the screen is clear again.</summary>
        void RateSoon()
        {
            if (RateOff || RateAsked || G.Session.State.level < RateFromLevel || !G.Session.Settled) return;
            _rateIn = 1.5f;
        }

        void UpdateRate()
        {
            if (_rateIn < 0) return;
            // Wait for the reward card, a story scene, the map or an open panel to be gone.
            if (Blocking || MapOpen || _confirm != null || InvOpen || _building || _bpOpen || _radioOpen || _offersOpen || _shopOpen || _helpOpen || _pathOpen || _seasonOpen) return;
            if ((_rateIn -= Time.unscaledDeltaTime) > 0) return;
            _rateIn = -1;
            if (RateAsked) return;
            MarkRateAsked();
            Confirm("Enjoying Last Tide?",
                "If you're having fun on the island, a quick rating on " + StoreName + " helps other castaways find it.",
                "RATE IT", RequestRating, null, "NO THANKS");
        }

        /// <summary>Apple's in-app rating sheet (the App Store page where that isn't available); the Play page on Android.</summary>
        static void RequestRating()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            OpenPlayPage();
#else
#if UNITY_IOS && !UNITY_EDITOR
            if (UnityEngine.iOS.Device.RequestStoreReview()) return;
#endif
            Application.OpenURL(ReviewUrl);
#endif
        }

        /// <summary>The Settings row: straight to the App Store's review page (the Play page on Android).</summary>
        static void OpenStoreReview()
        {
            MarkRateAsked();
#if UNITY_ANDROID && !UNITY_EDITOR
            OpenPlayPage();
#else
            Application.OpenURL(ReviewUrl);
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        /// <summary>The game's page in the Play Store app (market://), else on the web (no Play Store on the device).</summary>
        static void OpenPlayPage()
        {
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var uris = new AndroidJavaClass("android.net.Uri"))
                using (var uri = uris.CallStatic<AndroidJavaObject>("parse", PlayMarketUrl))
                using (var intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.VIEW", uri))
                {
                    activity.Call("startActivity", intent); // ActivityNotFoundException without a store app
                    return;
                }
            }
            catch (System.Exception) { }
            Application.OpenURL(PlayWebUrl);
        }
#endif
    }
}
