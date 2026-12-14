using System;
using System.Threading;
using UnityEngine;

namespace LastTide.Game
{
    /// <summary>
    /// Sign in with Google (optional), on Android and on iPhone: the same promise Sign in with Apple makes, that
    /// purchases follow the player's account to another device, either kind. On Android Plugins/Android/IslandGoogle.java
    /// asks Android for a Google ID token. On iPhone Plugins/iOS/LastTideGoogleShore.mm shows Google's page in the
    /// system's secure sign-in window for the iOS OAuth client; the code it returns is traded here with PKCE (no secret
    /// on the phone). Either way the game keeps only the account's id (PlayerPrefs) and gives it to the store.
    /// One sign-in at a time: Google or Apple.
    /// </summary>
    public static class GoogleSignIn
    {
        /// <summary>OAuth web client id (Google Cloud). While empty the Settings row is not shown.</summary>
        public const string ServerClient = "984788872422-lhggosi3coq5prhbps5jq66p717bif07.apps.googleusercontent.com";

        /// <summary>OAuth iOS client (bundle com.rushingtech.lasttide), same Google Cloud project.</summary>
        public const string PhoneClient = "984788872422-oi63f75o2jfns9e8hj0chkgbne1o01c4.apps.googleusercontent.com";

        const string Key = "account.google";

        public static string Id { get { return PlayerPrefs.GetString(Key, ""); } }
        public static bool Active { get { return Id.Length > 0; } }
        public static bool Available
        {
            get
            {
                if (Application.platform == RuntimePlatform.IPhonePlayer) return PhoneClient.Length > 0;
                return Application.platform == RuntimePlatform.Android && ServerClient.Length > 0;
            }
        }
        /// <summary>Google's sheet or window is up.</summary>
        public static bool Busy { get { return _open; } }
        static string StoreName { get { return "ggl_" + Id; } }

        static bool _open;
        static int _round;      // moved on by signing out: an answer for an older round is dropped
        static int _openRound;  // the round that set _open: only its answer clears it

        /// <summary>At launch: a player who signed in before has their purchases filed under the account again.</summary>
        public static void Start() { if (Available && Active) Store.Current.Identify(StoreName); }

        public static void SignIn(Action<bool, string> done)
        {
            if (!Available) { done(false, "Sign in with Google works on phones and tablets."); return; }
            if (AppleAccount.SignedIn) { done(false, "Sign out of Apple first."); return; }
            if (_open) return;
            AppleAccount.DropWaiting();     // an Apple sign-in still open in the browser is dropped
            _open = true;
            int round = _round;
            _openRound = round;
            // Android answers on its own thread: the reply is posted back to the thread this was called on.
            var unity = SynchronizationContext.Current;
            Action<int, string> finish = (status, token) => unity.Post(_ =>
            {
                if (_openRound == round) _open = false;
                if (round != _round) return;                                   // signed out while Google answered
                if (status == 0 && AppleAccount.SignedIn) { done(false, ""); return; }
                string id = status == 0 ? Sub(token) : null;
                if (id == null) { done(false, status == 1 ? "" : "Sign in with Google isn't answering. Try again later."); return; }
                PlayerPrefs.SetString(Key, id);
                PlayerPrefs.Save();
                Store.Current.Identify(StoreName);
                done(true, "Signed in with Google");
            }, null);
#if UNITY_IOS && !UNITY_EDITOR
            OpenShore(finish);
#elif UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var screen = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var google = new AndroidJavaClass("com.rushingtech.lasttide.IslandGoogle"))
                    google.CallStatic("request", screen, ServerClient, new Answer(finish));
            }
            catch (Exception) { finish(2, null); }
#else
            finish(2, null);
#endif
        }

        /// <summary>Sign out: the id leaves this device and the store, and Android forgets the chosen account.</summary>
        public static void SignOut()
        {
            _round++;       // a sign-in still under way finishes unheard
#if UNITY_IOS && !UNITY_EDITOR
            if (_shore != null) { _shore = null; LTGoogleShoreClose(); }
            _open = false;
#endif
            if (!Active) return;
            PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.Save();
            Store.Current.Identify(null);
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var screen = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var google = new AndroidJavaClass("com.rushingtech.lasttide.IslandGoogle"))
                    google.CallStatic("forget", screen);
            }
            catch (Exception) { }
#endif
        }

        /// <summary>Called every frame (PlatformServices): on iPhone, waits for Google's window to answer.</summary>
        public static void Update()
        {
#if UNITY_IOS && !UNITY_EDITOR
            var tide = _shore;
            if (tide == null) return;
            string back = LTGoogleShoreAnswer() ?? "";
            if (back.Length == 0)
            {
                if (Time.realtimeSinceStartup - tide.Opened < 900f) return;
                _shore = null; LTGoogleShoreClose(); tide.Finish(2, null);      // given up on: the window goes too
                return;
            }
            _shore = null;
            if (back == "!cancelled") { tide.Finish(1, null); return; }
            string code = Field(back, "code");
            if (code == null || Field(back, "state") != tide.State)
            {
                tide.Finish(Field(back, "error") == "access_denied" ? 1 : 2, null);
                return;
            }
            string form = "grant_type=authorization_code&client_id=" + PhoneClient + "&code=" + Uri.EscapeDataString(code)
                + "&code_verifier=" + tide.Verifier + "&redirect_uri=" + Uri.EscapeDataString(tide.Redirect);
            var post = new UnityEngine.Networking.UnityWebRequest("https://oauth2.googleapis.com/token", "POST");
            post.uploadHandler = new UnityEngine.Networking.UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(form));
            post.downloadHandler = new UnityEngine.Networking.DownloadHandlerBuffer();
            post.SetRequestHeader("Content-Type", "application/x-www-form-urlencoded");
            post.timeout = 20;
            post.SendWebRequest().completed += _ =>
            {
                TokenReply got = null;
                if (post.result == UnityEngine.Networking.UnityWebRequest.Result.Success)
                    try { got = JsonUtility.FromJson<TokenReply>(post.downloadHandler.text); } catch (Exception) { got = null; }
                post.Dispose();
                if (got != null && !string.IsNullOrEmpty(got.id_token)) tide.Finish(0, got.id_token);   // the other tokens are dropped
                else tide.Finish(2, null);
            };
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        sealed class Tide { public Action<int, string> Finish; public string Verifier, State, Redirect; public float Opened; }
        static Tide _shore;

        static void OpenShore(Action<int, string> finish)
        {
            string verifier = Rand(48), state = Rand(24), challenge;
            using (var sha = System.Security.Cryptography.SHA256.Create())
                challenge = Url64(sha.ComputeHash(System.Text.Encoding.ASCII.GetBytes(verifier)));
            string scheme = "com.googleusercontent.apps." + PhoneClient.Substring(0, PhoneClient.IndexOf(".apps.", StringComparison.Ordinal));
            string redirect = scheme + ":/oauth2redirect";
            string page = "https://accounts.google.com/o/oauth2/v2/auth?response_type=code&scope=openid&prompt=select_account"
                + "&client_id=" + PhoneClient + "&redirect_uri=" + Uri.EscapeDataString(redirect)
                + "&code_challenge=" + challenge + "&code_challenge_method=S256&state=" + state;
            if (!LTGoogleShoreOpen(page, scheme)) { finish(2, null); return; }
            _shore = new Tide { Finish = finish, Verifier = verifier, State = state, Redirect = redirect, Opened = Time.realtimeSinceStartup };
        }

        [System.Runtime.InteropServices.DllImport("__Internal")] static extern bool LTGoogleShoreOpen(string page, string scheme);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern string LTGoogleShoreAnswer();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void LTGoogleShoreClose();
#endif

        [Serializable] sealed class TokenReply { public string id_token = ""; }

        static string Field(string url, string name)
        {
            int q = url.IndexOf('?');
            if (q < 0) return null;
            foreach (string pair in url.Substring(q + 1).Split('&'))
                if (pair.StartsWith(name + "=", StringComparison.Ordinal)) return Uri.UnescapeDataString(pair.Substring(name.Length + 1));
            return null;
        }

        static string Rand(int bytes)
        {
            var b = new byte[bytes];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(b);
            return Url64(b);
        }

        static string Url64(byte[] b) { return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_'); }

        /// <summary>The "sub" claim of an ID token: Google's id for the account.</summary>
        static string Sub(string token)
        {
            if (string.IsNullOrEmpty(token)) return null;
            int first = token.IndexOf('.');
            int second = first < 0 ? -1 : token.IndexOf('.', first + 1);
            if (second < 0) return null;
            char[] middle = token.Substring(first + 1, second - first - 1).ToCharArray();
            for (int i = 0; i < middle.Length; i++) middle[i] = middle[i] == '-' ? '+' : middle[i] == '_' ? '/' : middle[i];
            string padded = new string(middle) + new string('=', (4 - middle.Length % 4) % 4);
            try
            {
                var claims = JsonUtility.FromJson<Claims>(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(padded)));
                return string.IsNullOrEmpty(claims.sub) ? null : claims.sub;
            }
            catch (Exception) { return null; }
        }

        [Serializable] sealed class Claims { public string sub; }

        sealed class Answer : AndroidJavaProxy
        {
            readonly Action<int, string> _finish;
            public Answer(Action<int, string> finish) : base("com.rushingtech.lasttide.IslandGoogle$Answer") { _finish = finish; }
            public void arrived(int status, string token) { _finish(status, token); }
        }
    }
}
