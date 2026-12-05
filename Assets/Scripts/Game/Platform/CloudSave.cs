using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using LastTide.Core;
using UnityEngine;

namespace LastTide.Game
{
    /// <summary>
    /// The save in the player's own iCloud (key-value storage, no server of ours): written beside the local file
    /// at most once a minute and when the game goes to the background, read at launch. A new phone continues the
    /// island at once; a newer save from another device is offered, never forced (<see cref="CloudRules"/>).
    /// Only on an iPhone signed in to iCloud. On Android the same save lives in the player's Google Play Games
    /// saved game (<see cref="PlayCloud"/>), which is read over the network after launch: see <see cref="Fresh"/>.
    /// Elsewhere every call does nothing.
    /// </summary>
    public static class CloudSave
    {
        const string SaveKey = "lasttide.save", MetaKey = "lasttide.meta", SeenPref = "cloud.seen", PushedPref = "cloud.pushed", StartOverPref = "cloud.startover", FreshPref = "cloud.fresh";
        const float Every = 60f;
        static float _next;

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern bool LTCloudAvailable();
        [DllImport("__Internal")] static extern void LTCloudSet(string key, string value);
        [DllImport("__Internal")] static extern string LTCloudGet(string key);
        [DllImport("__Internal")] static extern void LTCloudRemove(string key);
        [DllImport("__Internal")] static extern void LTCloudSync();
        public static bool Available { get { try { return LTCloudAvailable(); } catch (Exception) { return false; } } }
        static void Commit(string note, bool force = false) { }
        /// <summary>What the player knows the cloud copy by.</summary>
        public const string Name = "iCloud";
#elif UNITY_ANDROID && !UNITY_EDITOR
        // Android: the same calls on the Google Play Games saved game.
        static bool LTCloudAvailable() { return PlayCloud.Ready; }
        static void LTCloudSet(string key, string value) { PlayCloud.Set(key, value); }
        static string LTCloudGet(string key) { return PlayCloud.Get(key); }
        static void LTCloudRemove(string key) { PlayCloud.Remove(key); }
        static void LTCloudSync() { }
        static void Commit(string note, bool force = false) { PlayCloud.Commit(note, force); }
        public static bool Available { get { return PlayCloud.Ready; } }
        public const string Name = "Google Play Games";
        static CloudSave() { PlayCloud.Changed += Recheck; }
#else
        static bool LTCloudAvailable() { return false; }
        static void LTCloudSet(string key, string value) { }
        static string LTCloudGet(string key) { return null; }
        static void LTCloudRemove(string key) { }
        static void LTCloudSync() { }
        static void Commit(string note, bool force = false) { }
        public static bool Available { get { return false; } }
        public const string Name = "iCloud";
#endif

        /// <summary>This device, as the meta names it.</summary>
        public static string Me { get { return SystemInfo.deviceUniqueIdentifier; } }

        /// <summary>Saved-at of the newest iCloud save this device took, kept over or wrote itself.</summary>
        public static double Seen
        {
            get { double v; return double.TryParse(PlayerPrefs.GetString(SeenPref, "0"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : 0; }
            set { PlayerPrefs.SetString(SeenPref, value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)); PlayerPrefs.DeleteKey(FreshPref); PlayerPrefs.Save(); }
        }

        /// <summary>
        /// Android: this island was begun with nothing saved on the device, before the Google Play Games copy had been
        /// read (it arrives a few seconds after launch). Until the player has taken that copy, kept this island over it,
        /// or the copy turned out to be empty, this island never overwrites it (<see cref="CloudRules.Decide"/>).
        /// </summary>
        public static bool Fresh
        {
            get { return PlayerPrefs.GetInt(FreshPref, 0) != 0; }
            set { if (value) PlayerPrefs.SetInt(FreshPref, 1); else PlayerPrefs.DeleteKey(FreshPref); PlayerPrefs.Save(); }
        }

        /// <summary>What to do about the cloud copy now that there is an island on this device.</summary>
        static CloudStep Step(CloudMeta meta)
        {
            if (meta == null) { if (Fresh) Fresh = false; return CloudStep.Upload; }   // nothing there to protect
            return CloudRules.Decide(true, meta, Me, Seen, Fresh);
        }

        /// <summary>Looks at the cloud copy again and raises <see cref="NewerElsewhere"/> if the player has to choose.
        /// Android calls it when the saved game has been read (after sign-in, and when the app comes back).</summary>
        public static void Recheck()
        {
            if (!Available) return;
            var meta = Meta();
            if (Step(meta) == CloudStep.Offer && NewerElsewhere != null) NewerElsewhere(meta);
        }

        /// <summary>Real time of this device's last upload (0 = never), for Settings.</summary>
        public static double LastPushed
        {
            get { double v; return double.TryParse(PlayerPrefs.GetString(PushedPref, "0"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : 0; }
        }

        /// <summary>Raised when a newer save from another device turns up mid-game (the HUD asks what to do).</summary>
        public static event Action<CloudMeta> NewerElsewhere;

        public static CloudMeta Meta()
        {
            if (!Available) return null;
            return CloudMeta.Parse(LTCloudGet(MetaKey));
        }

        /// <summary>The save in iCloud, or null (none, unreadable, or no iCloud). Call at launch.</summary>
        public static GameState Fetch()
        {
            if (!Available) return null;
            try
            {
                LTCloudSync();
                var packed = LTCloudGet(SaveKey);
                if (string.IsNullOrEmpty(packed)) return null;
                var s = JsonUtility.FromJson<GameState>(Unpack(packed));
                return s != null && s.backpack != null && s.backpack.Count > 0 ? s : null;
            }
            catch (Exception e) { Debug.LogWarning("iCloud save unreadable: " + e.Message); return null; }
        }

        /// <summary>Writes the save to iCloud (at most once a minute unless <paramref name="now"/>), unless another
        /// device has saved since: then <see cref="NewerElsewhere"/> fires and nothing is written.</summary>
        public static void Push(GameState s, bool now = false)
        {
            if (!now && Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + Every;
            if (!Available || s == null) return;
            try
            {
                var meta = Meta();
                if (Step(meta) == CloudStep.Offer) { NewerElsewhere?.Invoke(meta); return; }
                LTCloudSet(SaveKey, Pack(JsonUtility.ToJson(s)));
                LTCloudSet(MetaKey, new CloudMeta { SavedAt = s.savedAt, Level = s.level, Device = Me }.ToString());
                Commit("Level " + s.level);
                Seen = s.savedAt;
                PlayerPrefs.SetString(PushedPref, s.savedAt.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                PlayerPrefs.Save();
            }
            catch (Exception e) { Debug.LogWarning("iCloud save failed: " + e.Message); }
        }

        /// <summary>
        /// START OVER: the next launch begins a new island instead of continuing the one in iCloud (with nothing saved
        /// on the phone it would adopt it again), and that new island replaces the iCloud copy.
        /// </summary>
        public static void StartOver()
        {
            PlayerPrefs.SetInt(StartOverPref, 1);
            var meta = Meta();
            if (meta != null) Seen = meta.SavedAt;   // ours may overwrite it
            PlayerPrefs.Save();
        }

        /// <summary>True once after <see cref="StartOver"/>.</summary>
        public static bool TakeStartOver()
        {
            if (PlayerPrefs.GetInt(StartOverPref, 0) == 0) return false;
            PlayerPrefs.DeleteKey(StartOverPref);
            PlayerPrefs.Save();
            return true;
        }

        /// <summary>Removes the save from iCloud (Delete account).</summary>
        public static void Erase()
        {
            if (Available) { LTCloudRemove(SaveKey); LTCloudRemove(MetaKey); Commit("", true); }
            PlayerPrefs.DeleteKey(FreshPref);
            PlayerPrefs.DeleteKey(SeenPref);
            PlayerPrefs.DeleteKey(PushedPref);
        }

        static string Pack(string json)
        {
            using (var ms = new MemoryStream())
            {
                using (var gz = new GZipStream(ms, CompressionMode.Compress))
                {
                    var b = Encoding.UTF8.GetBytes(json);
                    gz.Write(b, 0, b.Length);
                }
                return Convert.ToBase64String(ms.ToArray());
            }
        }

        static string Unpack(string packed)
        {
            using (var ms = new MemoryStream(Convert.FromBase64String(packed)))
            using (var gz = new GZipStream(ms, CompressionMode.Decompress))
            using (var r = new StreamReader(gz, Encoding.UTF8))
                return r.ReadToEnd();
        }
    }
}
