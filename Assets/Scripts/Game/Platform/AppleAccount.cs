using System;
using UnityEngine;
#if UNITY_IOS
using AppleAuth;
using AppleAuth.Enums;
using AppleAuth.Extensions;
using AppleAuth.Interfaces;
using AppleAuth.Native;
#endif

namespace LastTide.Game
{
    /// <summary>
    /// Sign in with Apple (optional), on iPhone and on Android. Signing in ties purchases (RevenueCat) to the player's
    /// Apple ID so they come back on any device, and names the castaway from the first name Apple sends if the player
    /// hasn't chosen one. On iPhone it is Apple's own sheet. On Android it is Apple's web page for the Services ID
    /// com.rushingtech.lasttide.signin: the statistics worker receives Apple's answer and holds it ten minutes as a
    /// "bottle" under the hash of a key only this phone has; the browser comes back through lasttide://bottle and the
    /// game uncorks the bottle with the key. One sign-in at a time: Apple or Google (<see cref="GoogleSignIn"/>).
    /// </summary>
    public static class AppleAccount
    {
        const string UserKey = "apple.user";
        public static string UserId { get { return PlayerPrefs.GetString(UserKey, ""); } }
        public static bool SignedIn { get { return UserId.Length > 0; } }
        public static event Action Changed;

#if UNITY_IOS
        static IAppleAuthManager _auth;
        public static bool Supported { get { return Application.platform == RuntimePlatform.IPhonePlayer && AppleAuthManager.IsCurrentPlatformSupported; } }

        /// <summary>Call once at startup: checks a saved sign-in is still valid and links purchases to it.</summary>
        public static void Start()
        {
            if (!Supported) return;
            _auth = new AppleAuthManager(new PayloadDeserializer());
            if (!SignedIn) return;
            string me = UserId;
            _auth.GetCredentialState(me, state =>
            {
                if (UserId != me) return;       // signed out (or into Google) while Apple answered
                if (state == CredentialState.Authorized) Store.Current.Identify(me);
                else SignOut(); // revoked in Settings, or a different Apple ID
            }, error => { if (UserId == me) Store.Current.Identify(me); }); // offline: keep the saved sign-in
        }

        /// <summary>Pumps the native callbacks (call every frame).</summary>
        public static void Update() { if (_auth != null) _auth.Update(); }

        public static bool ThroughBrowser { get { return false; } }
        public static string WebRefresh { get { return ""; } }
        static int _round;      // moved on by DropWaiting: an answer for an older round is ignored
        public static void DropWaiting() { _round++; }

        public static void SignIn(Action<bool, string> done)
        {
            if (_auth == null) { done(false, "Sign in with Apple works on iPhone and iPad."); return; }
            if (GoogleSignIn.Active) { done(false, "Sign out of Google first."); return; }
            if (GoogleSignIn.Busy) return;
            int round = ++_round;
            _auth.LoginWithAppleId(new AppleAuthLoginArgs(LoginOptions.IncludeFullName), credential =>
            {
                if (round != _round || GoogleSignIn.Active) { done(false, null); return; }   // signed into Google meanwhile
                var apple = credential as IAppleIDCredential;
                PlayerPrefs.SetString(UserKey, credential.User);
                PlayerPrefs.Save();
                // Apple sends the name only on the very first sign-in.
                if (apple != null && apple.FullName != null && !string.IsNullOrEmpty(apple.FullName.GivenName)
                    && G.Session != null && string.IsNullOrEmpty(G.Session.State.name))
                    G.Session.Rename(apple.FullName.GivenName);
                Store.Current.Identify(credential.User);
                Changed?.Invoke();
                done(true, null);
            }, error =>
            {
                if (round != _round) return;
                var cancelled = error.GetAuthorizationErrorCode() == AuthorizationErrorCode.Canceled;
                done(false, cancelled ? null : "Sign in with Apple failed. Please try again.");
            });
        }

        /// <summary>Delete account, before signing out: fetches a one-time authorization code for the Apple ID in use
        /// (Apple's quick sign-in, no form) and passes it to the server, which revokes Sign in with Apple for the
        /// game. result(true) when Apple confirmed; false when it could not be done here.</summary>
        public static void Withdraw(Action<bool> result)
        {
            if (_auth == null || !SignedIn) { result(false); return; }
            string me = UserId;
            _auth.QuickLogin(found =>
            {
                var id = found as IAppleIDCredential;
                if (id == null || id.User != me || id.AuthorizationCode == null || id.AuthorizationCode.Length == 0) { result(false); return; }
                Telemetry.DropAppleId(System.Text.Encoding.UTF8.GetString(id.AuthorizationCode), result);
            }, failed => result(false));
        }
#elif UNITY_ANDROID
        const string KeyPref = "apple.bottle.key";        // "key|unix seconds": the key whose hash the bottle is held under
        const string RefreshPref = "apple.web.refresh";   // kept to revoke the sign-in when the account is deleted
        const int KeyLife = 600;                           // the worker keeps a bottle ten minutes
        const string Shore = "https://lasttide-stats.mrnickrushing.workers.dev/v1/account/";
        const string WebClient = "com.rushingtech.lasttide.signin";
        const string LinkHead = "lasttide://bottle?";

        public static bool Supported { get { return Application.platform == RuntimePlatform.Android; } }
        /// <summary>Signed in through Apple's web page (Android): removing it from the Apple ID is done on the web.</summary>
        public static bool ThroughBrowser { get { return true; } }
        public static string WebRefresh { get { return PlayerPrefs.GetString(RefreshPref, ""); } }

        static Action<bool, string> _waiting;
        static int _round;
        static bool _uncorking, _again, _coldLinkSeen;
        static Beachcomber _comber;

        public static void Start()
        {
            if (!Supported) return;
            if (_comber == null)
            {
                var go = new GameObject("Apple sign-in");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _comber = go.AddComponent<Beachcomber>();
            }
            Application.deepLinkActivated -= Landed;
            Application.deepLinkActivated += Landed;
            if (SignedIn) Store.Current.Identify(UserId);
            string cold = _coldLinkSeen ? null : Application.absoluteURL;
            _coldLinkSeen = true;
            if (!string.IsNullOrEmpty(cold) && cold.StartsWith(LinkHead, StringComparison.Ordinal)) Landed(cold);
            else Uncork(false, null);       // a sign-in finished in the browser while the game was closed
        }

        public static void Update() { }

        public static void SignIn(Action<bool, string> done)
        {
            if (!Supported || _comber == null) { done(false, "Sign in with Apple isn't available here."); return; }
            if (GoogleSignIn.Active) { done(false, "Sign out of Google first."); return; }
            if (GoogleSignIn.Busy || _uncorking) return;
            _waiting = done;
            string key = HeldKey();
            if (key == null) OpenPage(NewKey());
            else Uncork(true, () => OpenPage(NewKey()));   // an answer may be waiting from the last try; else a fresh start
        }

        static void OpenPage(string key)
        {
            Application.OpenURL("https://appleid.apple.com/auth/authorize?response_type=code%20id_token&response_mode=form_post&scope=name"
                + "&client_id=" + WebClient + "&redirect_uri=" + Uri.EscapeDataString(Shore + "bottle")
                + "&state=" + Hash(key) + "&nonce=" + Hash("nonce:" + key));
        }

        static void Landed(string url)
        {
            if (url == null || !url.StartsWith(LinkHead, StringComparison.Ordinal)) return;
            string key = HeldKey();
            if (key == null || Param(url, "state") != Hash(key)) { Uncork(false, null); return; }   // not this phone's, or too old
            string error = Param(url, "error");
            if (error == "cancelled") { Finish(false, null); return; }        // the key stays: a retry may still find a bottle
            if (!string.IsNullOrEmpty(error)) { Finish(false, "Sign in with Apple failed. Please try again."); return; }
            Uncork(true, null);
        }

        /// <summary>Asks the worker for the answer held under this phone's key. loud: the player is waiting on it.</summary>
        static void Uncork(bool loud, Action nothingYet)
        {
            string key = HeldKey();
            if (key == null || _comber == null) { nothingYet?.Invoke(); return; }
            if (_uncorking) { _again = true; return; }
            int round = _round;
            _uncorking = true;
            _comber.StartCoroutine(_comber.Fetch(Shore + "uncork", key, (status, token, given, refresh) =>
            {
                if (round != _round) return;
                _uncorking = false;
                if (_again && status == 404) { _again = false; Uncork(true, null); return; }   // the browser came back meanwhile
                _again = false;
                if (status == 404)
                {
                    if (nothingYet != null) nothingYet();
                    else if (loud) Finish(false, "Sign in with Apple didn't finish. Please try again.");
                    return;
                }
                if (status != 200) { if (loud) Finish(false, "Couldn't reach Sign in with Apple. Check your connection and try again."); return; }
                string user = SubjectOf(token);
                if (user == null) { DropWaiting(); Finish(false, "Sign in with Apple failed. Please try again."); return; }
                if (SignedIn || GoogleSignIn.Active) { DropWaiting(); Finish(false, null); return; }
                PlayerPrefs.SetString(UserKey, user);
                if (!string.IsNullOrEmpty(refresh)) PlayerPrefs.SetString(RefreshPref, refresh);
                PlayerPrefs.Save();
                DropWaiting();      // only once the sign-in is saved: the key could have fetched it again
                if (!string.IsNullOrEmpty(given) && G.Session != null && string.IsNullOrEmpty(G.Session.State.name))
                    G.Session.Rename(given);
                Store.Current.Identify(user);
                Changed?.Invoke();
                Finish(true, null);
            }));
        }

        static void Finish(bool ok, string message)
        {
            var done = _waiting;
            _waiting = null;
            done?.Invoke(ok, message);
        }

        /// <summary>Forgets a sign-in still open in the browser: its answer, if it comes, is never collected.</summary>
        public static void DropWaiting()
        {
            _round++;
            _uncorking = _again = false;
            PlayerPrefs.DeleteKey(KeyPref);
            PlayerPrefs.Save();
        }

        static string HeldKey()
        {
            string[] held = PlayerPrefs.GetString(KeyPref, "").Split('|');
            long at;
            if (held.Length != 2 || held[0].Length != 43 || !long.TryParse(held[1], out at)) return null;
            if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - at > KeyLife) { PlayerPrefs.DeleteKey(KeyPref); PlayerPrefs.Save(); return null; }
            return held[0];
        }

        static string NewKey()
        {
            var bytes = new byte[32];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            string key = Url64(bytes);
            PlayerPrefs.SetString(KeyPref, key + "|" + DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            PlayerPrefs.Save();
            return key;
        }

        static string Hash(string text)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create()) return Url64(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text)));
        }

        static string Url64(byte[] bytes) { return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_'); }

        static string Param(string url, string name)
        {
            int q = url.IndexOf('?');
            if (q < 0) return null;
            foreach (string pair in url.Substring(q + 1).Split('&'))
                if (pair.StartsWith(name + "=", StringComparison.Ordinal)) return Uri.UnescapeDataString(pair.Substring(name.Length + 1));
            return null;
        }

        /// <summary>The token's "sub": Apple's id for the player in this team (the same as on iPhone). The worker has
        /// already checked the signature.</summary>
        static string SubjectOf(string token)
        {
            string[] parts = (token ?? "").Split('.');
            if (parts.Length != 3) return null;
            string middle = parts[1].Replace('-', '+').Replace('_', '/');
            middle += new string('=', (4 - middle.Length % 4) % 4);
            try
            {
                var c = JsonUtility.FromJson<TokenClaims>(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(middle)));
                return c == null || string.IsNullOrEmpty(c.sub) ? null : c.sub;
            }
            catch (Exception) { return null; }
        }

        [Serializable] sealed class TokenClaims { public string sub = ""; }
        [Serializable] sealed class Bottle { public string token = "", given = "", refresh = ""; }

        sealed class Beachcomber : MonoBehaviour
        {
            public System.Collections.IEnumerator Fetch(string url, string key, Action<long, string, string, string> then)
            {
                using (var req = new UnityEngine.Networking.UnityWebRequest(url, "POST"))
                {
                    req.uploadHandler = new UnityEngine.Networking.UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes("{\"key\":\"" + key + "\"}"));
                    req.downloadHandler = new UnityEngine.Networking.DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = 20;
                    yield return req.SendWebRequest();
                    Bottle b = null;
                    if (req.responseCode == 200)
                        try { b = JsonUtility.FromJson<Bottle>(req.downloadHandler.text); } catch (Exception) { b = null; }
                    if (req.responseCode == 200 && b == null) then(0, null, null, null);
                    else if (b != null) then(200, b.token, b.given, b.refresh);
                    else then(req.responseCode, null, null, null);
                }
            }
        }

        /// <summary>Delete account on Android: Telemetry sends the refresh token to the worker, which revokes it.</summary>
        public static void Withdraw(Action<bool> result) { result(false); }
#else
        public static void Withdraw(Action<bool> result) { result(false); }
        public static bool Supported { get { return false; } }
        public static bool ThroughBrowser { get { return false; } }
        public static string WebRefresh { get { return ""; } }
        public static void DropWaiting() { }
        public static void Start() { }
        public static void Update() { }
        public static void SignIn(Action<bool, string> done) { done(false, "Sign in with Apple works on iPhone, iPad and Android."); }
#endif

        public static void SignOut()
        {
            DropWaiting();
#if UNITY_ANDROID
            PlayerPrefs.DeleteKey("apple.web.refresh");
#endif
            PlayerPrefs.DeleteKey(UserKey);
            PlayerPrefs.Save();
            Store.Current.Identify(null);
            Changed?.Invoke();
        }
    }
}
