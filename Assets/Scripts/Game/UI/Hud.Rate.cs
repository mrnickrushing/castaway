using UnityEngine;

namespace LastTide.Game
{
    /// <summary>
    /// Asking for a rating, the stores' own way and no other: at a happy moment (a level's rewards claimed or home from
    /// a trip, level 4 and up, the screen clear) iOS is asked for Apple's rating sheet and Android for Google Play's
    /// in-app review card (Plugins/Android/TideReview.java). No question of the game's own comes first (App Review
    /// Guideline 5.6.1), and each store decides whether its card appears. At most once a season of 120 days, three
    /// times in all. Settings keeps a Rate row that opens the store page.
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

        const string RateTimesPref = "lt_rate_times", RateLastPref = "lt_rate_last";
        const long RateGapSeconds = 120L * 86400;

        /// <summary>Asked three times already, or asked within the last 120 days (or rated from Settings).</summary>
        static bool RateAsked
        {
            get
            {
                if (PlayerPrefs.GetInt(RateAskedPref, 0) == 1 || PlayerPrefs.GetInt(RateTimesPref, 0) >= 3) return true;
                long last;
                long.TryParse(PlayerPrefs.GetString(RateLastPref, "0"), out last);
                return System.DateTimeOffset.UtcNow.ToUnixTimeSeconds() - last < RateGapSeconds;
            }
        }

        static void NoteRateAsk()
        {
            PlayerPrefs.SetInt(RateTimesPref, PlayerPrefs.GetInt(RateTimesPref, 0) + 1);
            PlayerPrefs.SetString(RateLastPref, System.DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
            PlayerPrefs.Save();
        }

        /// <summary>The device's rating-ask record, kept through Delete account (the stores' limits are per device).</summary>
        static string[] RateMemory()
        {
            return new[] { PlayerPrefs.GetInt(RateAskedPref, 0).ToString(), PlayerPrefs.GetInt(RateTimesPref, 0).ToString(), PlayerPrefs.GetString(RateLastPref, "0") };
        }

        static void RateMemory(string[] kept)
        {
            PlayerPrefs.SetInt(RateAskedPref, int.Parse(kept[0]));
            PlayerPrefs.SetInt(RateTimesPref, int.Parse(kept[1]));
            PlayerPrefs.SetString(RateLastPref, kept[2]);
            PlayerPrefs.Save();
        }

        /// <summary>Rated from Settings: never asked again.</summary>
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
            if (Blocking || MapOpen || _confirm != null || InvOpen || _building || _bpOpen || _radioOpen || _offersOpen || _shopOpen || _helpOpen || _pathOpen || _journalOpen || _seasonOpen) return;
            if ((_rateIn -= Time.unscaledDeltaTime) > 0) return;
            _rateIn = -1;
            if (RateAsked) return;
#if UNITY_IOS && !UNITY_EDITOR
            NoteRateAsk();
            Telemetry.Record("Rate.prompted");
            UnityEngine.iOS.Device.RequestStoreReview();
#elif UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var review = new AndroidJavaClass("com.rushingtech.lasttide.TideReview"))
                    review.CallStatic("ask", player.GetStatic<AndroidJavaObject>("currentActivity"));
                NoteRateAsk();      // counted once the ask reached Play; a failed call waits for the next good moment
                Telemetry.Record("Rate.prompted");
            }
            catch (System.Exception) { }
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
