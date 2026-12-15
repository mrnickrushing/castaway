using UnityEngine;

namespace LastTide.Game
{
    /// <summary>
    /// Feeling the island in your hands: a brush for taps and pickups, a thud for each swing that lands (chopping,
    /// mining, a blade), a jolt when the castaway is hurt, a cheer for a level, a quest or a build, and a snag when
    /// something can't be done. iOS plays these on the Taptic Engine (Plugins/iOS/LastTideTremor.mm); Android uses the
    /// system's predefined vibration effects (API 29+, a short pulse on older phones). Settings > Vibration turns it off.
    /// Every sound the game plays is read here first (<see cref="Sfx"/>), so the feel follows the sound even with sound off.
    /// </summary>
    public static class Tremor
    {
        public enum Weight { Brush, Thud, Jolt, Cheer, Snag }

        const string QuietPref = "lt_tremor_quiet";
        static float _nextAt;

        public static bool Enabled
        {
            get { return PlayerPrefs.GetInt(QuietPref, 0) == 0; }
            set { PlayerPrefs.SetInt(QuietPref, value ? 0 : 1); PlayerPrefs.Save(); if (value) Feel(Weight.Thud); }
        }

        /// <summary>The sound's name, as a weight in the hand; null for sounds that aren't felt (radio static, animals).</summary>
        static Weight? Of(string sound)
        {
            switch (sound)
            {
                case "click": case "gather": case "coin": case "cloth": case "map": case "drink": case "beep": return Weight.Brush;
                case "chop": case "mine": case "swing": case "slash": case "stab": case "hit": case "treefall": return Weight.Thud;
                case "hurt": case "grunt": return Weight.Jolt;
                case "levelup": case "quest": case "built": case "craft": case "deliver": case "buy": case "depart": return Weight.Cheer;
                case "error": return Weight.Snag;
                default: return null;
            }
        }

        public static void OnSound(string sound)
        {
            var w = Of(sound);
            if (w.HasValue) Feel(w.Value);
        }

        public static void Feel(Weight w)
        {
            if (!Enabled) return;
            // A flurry of blows is felt as a rhythm, not a buzz: brushes give way, the heavier ones space themselves out.
            float now = Time.unscaledTime;
            if (now < _nextAt && w == Weight.Brush) return;
            _nextAt = now + (w == Weight.Brush ? 0.06f : 0.09f);
#if UNITY_IOS && !UNITY_EDITOR
            LTTremor((int)w);
#elif UNITY_ANDROID && !UNITY_EDITOR
            Buzz(w);
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void LTTremor(int weight);
#elif UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject _vibrator;
        static int _sdk = -1;

        // android.os.VibrationEffect predefined effects: CLICK 0, DOUBLE_CLICK 1, TICK 2, HEAVY_CLICK 5. Before Android 10
        // (no predefined effects) a one-shot of a few milliseconds stands in; Android 7 (no VibrationEffect) vibrates by length.
        static void Buzz(Weight w)
        {
            try
            {
                if (_sdk < 0) using (var v = new AndroidJavaClass("android.os.Build$VERSION")) _sdk = v.GetStatic<int>("SDK_INT");
                if (_vibrator == null)
                {
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                        _vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                }
                if (_vibrator == null || !_vibrator.Call<bool>("hasVibrator")) return;
                if (_sdk < 26) { _vibrator.Call("vibrate", (long)(w == Weight.Brush ? 8 : w == Weight.Jolt ? 40 : 20)); return; }
                using (var effects = new AndroidJavaClass("android.os.VibrationEffect"))
                {
                    AndroidJavaObject effect;
                    if (_sdk >= 29)
                    {
                        int id = w == Weight.Brush ? 2 : w == Weight.Thud ? 0 : w == Weight.Jolt ? 5 : w == Weight.Cheer ? 1 : 5;
                        effect = effects.CallStatic<AndroidJavaObject>("createPredefined", id);
                    }
                    else effect = effects.CallStatic<AndroidJavaObject>("createOneShot", (long)(w == Weight.Brush ? 8 : w == Weight.Jolt ? 40 : 20), -1);
                    using (effect) _vibrator.Call("vibrate", effect);
                }
            }
            catch (System.Exception) { _vibrator = null; }
        }
#endif
    }
}
