using System;
using System.Threading;
using UnityEngine;

namespace LastTide.Game
{
    /// <summary>
    /// Sign in with Google on Android (optional): the same promise Sign in with Apple makes on iPhone, that
    /// purchases follow the player's account to another device. Plugins/Android/IslandGoogle.java asks Android
    /// for a Google ID token; the game keeps the account's id from it (PlayerPrefs) and gives it to the store.
    /// Nothing else is read from the token and nothing is sent to a server.
    /// </summary>
    public static class GoogleSignIn
    {
        /// <summary>OAuth web client id (Google Cloud). While empty the Settings row is not shown.</summary>
        public const string ServerClient = "984788872422-lhggosi3coq5prhbps5jq66p717bif07.apps.googleusercontent.com";

        const string Key = "account.google";

        public static string Id { get { return PlayerPrefs.GetString(Key, ""); } }
        public static bool Active { get { return Id.Length > 0; } }
        public static bool Available { get { return Application.platform == RuntimePlatform.Android && ServerClient.Length > 0; } }
        static string StoreName { get { return "ggl_" + Id; } }

        static bool _open;

        /// <summary>At launch: a player who signed in before has their purchases filed under the account again.</summary>
        public static void Start() { if (Available && Active) Store.Current.Identify(StoreName); }

        public static void SignIn(Action<bool, string> done)
        {
            if (!Available) { done(false, "Sign in with Google works on Android."); return; }
            if (_open) return;
            _open = true;
            // Android answers on its own thread: the reply is posted back to the thread this was called on.
            var unity = SynchronizationContext.Current;
            Action<int, string> finish = (status, token) => unity.Post(_ =>
            {
                _open = false;
                string id = status == 0 ? Sub(token) : null;
                if (id == null) { done(false, status == 1 ? "" : "Sign in with Google isn't answering. Try again later."); return; }
                PlayerPrefs.SetString(Key, id);
                PlayerPrefs.Save();
                Store.Current.Identify(StoreName);
                done(true, "Signed in with Google");
            }, null);
#if UNITY_ANDROID && !UNITY_EDITOR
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
