using LastTide.Core;
using UnityEngine;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace LastTide.Game
{
    /// <summary>
    /// The home-screen widget's news from the island (iPhone and iPad): when the game is put down it leaves
    /// <see cref="Session.Shore"/> where the widget can read it (the app group's defaults, Plugins/iOS/LastTideShorewatch.swift)
    /// and asks the widget to redraw. The widget itself is Editor/TidesWidget~/TidesWidget.swift, added to the Xcode
    /// project by Editor/IosCapabilities.cs. Nothing leaves the phone.
    /// </summary>
    public static class Shorewatch
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void LTShorewatchPost(string json);
#endif
        public static void Post(Session s)
        {
            if (s == null) return;
#if UNITY_IOS && !UNITY_EDITOR
            LTShorewatchPost(JsonUtility.ToJson(s.Shore()));
#endif
        }
    }
}
