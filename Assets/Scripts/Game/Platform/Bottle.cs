using UnityEngine;

namespace LastTide.Game
{
    /// <summary>
    /// A message in a bottle: Settings > Tell a friend hands a line about the game and its store link to the phone's own
    /// share sheet (iOS: Plugins/iOS/LastTideBottle.mm; Android: an ACTION_SEND chooser). Nothing is sent by the game
    /// itself and nothing about who it went to comes back.
    /// </summary>
    public static class Bottle
    {
        const string AppStore = "https://apps.apple.com/app/id6832382482";
        const string Play = "https://play.google.com/store/apps/details?id=com.rushingtech.lasttide";

        public static string Message
        {
            get
            {
                return "I'm stranded on an island in Last Tide: building a camp, taming a companion and fighting off pirates. Wash up with me: "
                    + (Application.platform == RuntimePlatform.Android ? Play : AppStore);
            }
        }

        /// <summary>False where there is no share sheet (the Editor).</summary>
        public static bool Throw()
        {
#if UNITY_IOS && !UNITY_EDITOR
            LTBottleThrow(Message);
            return true;
#elif UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var send = new AndroidJavaObject("android.content.Intent", "android.intent.action.SEND"))
                {
                    send.Call<AndroidJavaObject>("setType", "text/plain").Dispose();
                    send.Call<AndroidJavaObject>("putExtra", "android.intent.extra.TEXT", Message).Dispose();
                    using (var intents = new AndroidJavaClass("android.content.Intent"))
                    using (var chooser = intents.CallStatic<AndroidJavaObject>("createChooser", send, "Tell a friend about Last Tide"))
                        activity.Call("startActivity", chooser);
                }
                return true;
            }
            catch (System.Exception) { return false; }
#else
            return false;
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void LTBottleThrow(string text);
#endif
    }
}
