using System;
using LastTide.Core;
using UnityEngine;
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
using GoogleMobileAds.Api;
using GoogleMobileAds.Ump.Api;
#endif

namespace LastTide.Game
{
    /// <summary>
    /// Rewarded adverts (Google AdMob): only ever shown because the player tapped WATCH, and paid out through
    /// <see cref="Session.GrantAd"/>. Requests are non-personalised ("npa"), so nothing is tracked and iOS never asks
    /// for tracking permission. iPhone and Android (each with its own ad unit). In the Editor an advert is "watched"
    /// at once so the rewards can be tried.
    /// Before the advert SDK starts, Google's consent service is asked where this player stands (its form appears
    /// only where the law calls for one); nothing is requested until it says adverts may be. Where a way back to
    /// those choices must stay open, Settings shows one (<see cref="ChoicesOwed"/>).
    /// </summary>
    public static class Ads
    {
        // The rewarded unit from the AdMob account, and Google's public test unit, which only ever serves test
        // adverts: debug and TestFlight builds use that one, so nobody testing taps a real advert (Google closes
        // accounts for that). On Android only debug builds count as test builds (Play's testing tracks run the release
        // build): register testers' phones in TestDevices instead.
#if UNITY_ANDROID
        const string LiveUnit = "ca-app-pub-2509790196257770/2008492212", TestUnit = "ca-app-pub-3940256099942544/5224354917";
#else
        const string LiveUnit = "ca-app-pub-2509790196257770/4749389986", TestUnit = "ca-app-pub-3940256099942544/1712485313";
#endif
        static string RewardedUnit { get { return Telemetry.TestBuild ? TestUnit : LiveUnit; } }

        static bool _started, _loading;
        static float _retryAt;
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
        static RewardedAd _ad;
#endif
#if UNITY_ANDROID && !UNITY_EDITOR
        /// <summary>AdMob test device ids (the hashed id AdMob prints in the device log on the first ad request): these
        /// devices only ever get test adverts, even from the live unit.</summary>
        static readonly System.Collections.Generic.List<string> TestDevices = new System.Collections.Generic.List<string>();
#endif

        /// <summary>An advert is loaded and can be shown this moment.</summary>
        public static bool Ready
        {
            get
            {
#if UNITY_EDITOR
                return true;
#elif UNITY_IOS || UNITY_ANDROID
                return _ad != null && _ad.CanShowAd();
#else
                return false;
#endif
            }
        }

        /// <summary>Asks for consent, then starts the SDK and loads the first advert. Called once the game is running,
        /// never at launch.</summary>
        public static void Start()
        {
            if (_started) return;
            _started = true;
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
            MobileAds.RaiseAdEventsOnUnityMainThread = true;
            // The consent answers come back through the plugin's main-thread queue, which normally only exists once
            // the advert SDK has started. Start the queue now, or the answer that starts the SDK would never arrive.
            GoogleMobileAds.Common.MobileAdsEventExecutor.Initialize();
            SettleConsent();
#endif
        }

#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
        static bool _running;          // the advert SDK has been started (only ever after consent allows requests)
        static int _answer;            // goes up when the privacy choices change: an advert fetched before is not kept
        static float _consentAt;       // when to ask the consent service again after it couldn't be reached

        static void SettleConsent()
        {
            _consentAt = 0;
            ConsentInformation.Update(new ConsentRequestParameters(), failed =>
            {
                if (failed != null)
                {
                    // No answer (offline, most likely). An answer from an earlier launch still stands; without one,
                    // ask again in a few minutes and show no adverts until then.
                    Run();
                    if (!_running) _consentAt = Time.unscaledTime + 180;
                    return;
                }
                ConsentForm.LoadAndShowConsentFormIfRequired(_ => { Run(); if (!_running) _consentAt = Time.unscaledTime + 180; });
            });
        }

        static void Run()
        {
            if (_running || !ConsentInformation.CanRequestAds()) return;
            _running = true;
#if UNITY_IOS
            MobileAds.SetiOSAppPauseOnBackground(true);
            MobileAds.SetRequestConfiguration(new RequestConfiguration { MaxAdContentRating = MaxAdContentRating.PG });      // nothing stronger than the game itself
#else
            MobileAds.SetRequestConfiguration(new RequestConfiguration { MaxAdContentRating = MaxAdContentRating.PG, TestDeviceIds = TestDevices });
#endif
            MobileAds.Initialize(_ => Load());
        }
#endif

        /// <summary>This player must be able to reopen the advert privacy choices (Settings shows the row).</summary>
        public static bool ChoicesOwed
        {
            get
            {
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
                return _started && ConsentInformation.PrivacyOptionsRequirementStatus == PrivacyOptionsRequirementStatus.Required;
#else
                return false;
#endif
            }
        }

        /// <summary>Reopens Google's privacy choices. An advert fetched under the old answer is thrown away.</summary>
        public static void ReopenChoices(Action<bool> done)
        {
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
            ConsentForm.ShowPrivacyOptionsForm(failed =>
            {
                _answer++;
                if (_ad != null) { _ad.Destroy(); _ad = null; }
                if (ConsentInformation.CanRequestAds()) { if (_running) Load(); else Run(); }
                if (done != null) done(failed == null);
            });
#else
            if (done != null) done(false);
#endif
        }

        /// <summary>Keeps an advert waiting: tries again a while after a failed load.</summary>
        public static void Tick()
        {
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
            if (_started && !_running && _consentAt > 0 && Time.unscaledTime >= _consentAt) SettleConsent();
            if (_running && _ad == null && !_loading && _retryAt > 0 && Time.unscaledTime >= _retryAt) Load();
#endif
        }

#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
        static void Load()
        {
            if (_loading || !_running || !ConsentInformation.CanRequestAds()) return;
            _loading = true; _retryAt = 0;
            var request = new AdRequest();
            request.Extras.Add("npa", "1");       // non-personalised: no tracking
            int asked = _answer;
            RewardedAd.Load(RewardedUnit, request, (ad, error) =>
            {
                _loading = false;
                if (error != null || ad == null) { _retryAt = Time.unscaledTime + 60; return; }
                if (asked != _answer) { ad.Destroy(); _retryAt = Time.unscaledTime + 1; return; }   // fetched under choices since changed
                _ad = ad;
            });
        }
#endif

        /// <summary>Shows an advert; <paramref name="done"/> hears true only if it was watched to the reward.</summary>
        public static void Show(Action<bool> done)
        {
#if UNITY_EDITOR
            done(true);
#elif UNITY_IOS || UNITY_ANDROID
            if (!Ready) { done(false); return; }
            var ad = _ad; _ad = null;
            bool told = false, closed = false;
            // The reward is given the moment it is earned (events come on the main thread, see Init), not when the
            // advert closes: an app suspended or killed in between still keeps what was watched.
            Action finish = () => { if (closed) return; closed = true; ad.Destroy(); Sfx.Duck = 1; Load(); if (!told) { told = true; done(false); } };
            ad.OnAdFullScreenContentClosed += finish;
            ad.OnAdFullScreenContentFailed += _ => finish();
            Sfx.Duck = 0;
            ad.Show(_ => { if (told) return; told = true; done(true); });
#else
            done(false);
#endif
        }

        /// <summary>Watch an advert for a reward: the one call the HUD makes.</summary>
        public static void Watch(AdReward reward, Action<bool> after = null)
        {
            var s = G.Session;
            var kind = ("Ad.reward", reward.ToString());
            Telemetry.Record("Ad.requested", kind);
            if (!s.AdOffered(reward) || !Ready)
            {
                Telemetry.Record("Ad.unavailable", kind, ("Ad.why", s.AdOffered(reward) ? "notLoaded" : "limit"));
                Hud.Instance.Toast("No advert ready just now. Try again in a moment."); after?.Invoke(false); return;
            }
            Show(ok =>
            {
                bool paid = ok && s.GrantAd(reward);
                if (ok) Telemetry.Record("Ad.rewarded", kind, ("Ad.paid", paid ? "true" : "false"));
                else Telemetry.Record("Ad.unfinished", kind);
                if (paid) { Sfx.Play("coin"); GameRoot.Instance.Save(); }
                else if (!ok) Hud.Instance.Toast("The advert wasn't finished, so there's no reward.");
                after?.Invoke(paid);
            });
        }
    }
}
