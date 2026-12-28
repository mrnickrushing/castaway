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
        const string SaveKey = "lasttide.save", MetaKey = "lasttide.meta", SeenPref = "cloud.seen", SeenSeqPref = "cloud.seenseq", PushedPref = "cloud.pushed", StartOverPref = "cloud.startover", FreshPref = "cloud.fresh", ErasePref = "cloud.erase",
            KnownPref = "cloud.known", BeforePref = "cloud.before", OwnerPref = "cloud.owner";
        const float Every = 60f;
        static float _next;

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern bool LTCloudAvailable();
        [DllImport("__Internal")] static extern void LTCloudSet(string key, string value);
        [DllImport("__Internal")] static extern string LTCloudGet(string key);
        [DllImport("__Internal")] static extern void LTCloudRemove(string key);
        [DllImport("__Internal")] static extern void LTCloudSync();
        [DllImport("__Internal")] static extern int LTCloudChanges();
        public static bool Available { get { try { return LTCloudAvailable(); } catch (Exception) { return false; } } }
        static int _changes;
        /// <summary>iCloud's first download for this launch has come in (or long enough has passed that it never will:
        /// iOS sends nothing when there was nothing to bring down).</summary>
        static bool Known { get { return _changes > 0 || Time.realtimeSinceStartup > SyncWait; } }
        /// <summary>Another device's save (or the first sync) arrived: look again.</summary>
        static void Poll() { int n; try { n = LTCloudChanges(); } catch (Exception) { return; } if (n != _changes) { _changes = n; Recheck(); } }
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
        static CloudSave() { PlayCloud.Changed += Recheck; PlayCloud.Written += Confirmed; }
        static bool Known { get { return PlayCloud.Ready; } }
        static void Poll() { }
#else
        static bool LTCloudAvailable() { return false; }
        static void LTCloudSet(string key, string value) { }
        static string LTCloudGet(string key) { return null; }
        static void LTCloudRemove(string key) { }
        static void LTCloudSync() { }
        static void Commit(string note, bool force = false) { }
        public static bool Available { get { return false; } }
        public const string Name = "iCloud";
        static bool Known { get { return true; } }
        static void Poll() { }
#endif
        /// <summary>How long a new island on an iPhone waits for iCloud's first sync before it may write over nothing.</summary>
        const float SyncWait = 180f;

        /// <summary>This device, as the meta names it.</summary>
        public static string Me { get { return SystemInfo.deviceUniqueIdentifier; } }

        /// <summary>Saved-at of the newest iCloud save this device took, kept over or wrote itself.</summary>
        public static double Seen
        {
            get { double v; return double.TryParse(PlayerPrefs.GetString(SeenPref, "0"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : 0; }
            set { PlayerPrefs.SetString(SeenPref, value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)); PlayerPrefs.DeleteKey(FreshPref); PlayerPrefs.Save(); }
        }

        /// <summary>The upload counter of the newest cloud save this device took, kept over or wrote (see CloudMeta.Seq).</summary>
        public static long SeenSeq
        {
            get { long v; return long.TryParse(PlayerPrefs.GetString(SeenSeqPref, "0"), out v) ? v : 0; }
            set { PlayerPrefs.SetString(SeenSeqPref, value.ToString(System.Globalization.CultureInfo.InvariantCulture)); PlayerPrefs.Save(); }
        }

        /// <summary>This device has taken, or kept its own island over, the cloud copy <paramref name="meta"/>.</summary>
        public static void MarkSeen(CloudMeta meta)
        {
            if (meta == null) return;
            Seen = meta.SavedAt;
            if (meta.Seq > SeenSeq) SeenSeq = meta.Seq;
            PlayerPrefs.SetString(KnownPref, meta.ToString());
            PlayerPrefs.SetString(OwnerPref, PlayCloud.PlayerId ?? "");
            PlayerPrefs.Save();
        }

        /// <summary>The cloud copies this device may write over: the last one it took, kept over or wrote, and the one that
        /// was there before its last write (still there when that write never arrived).</summary>
        public static string[] KnownCopies { get { return new[] { PlayerPrefs.GetString(KnownPref, ""), PlayerPrefs.GetString(BeforePref, "") }; } }

        /// <summary>Android: Play confirms that everything put into the saved game is in the player's account.</summary>
        static void Confirmed()
        {
            if (PlayerPrefs.GetInt(ErasePref, 0) != 0 && OwesErase()) { PlayerPrefs.DeleteKey(ErasePref); PlayerPrefs.DeleteKey(EraseForPref); }
            var meta = Meta();
            if (meta != null && meta.Device == Me) PlayerPrefs.SetString(PushedPref, meta.SavedAt.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            PlayerPrefs.Save();
        }

        /// <summary>The deletion still owed is this Play Games player's (or was asked for by an older build that didn't note whose).</summary>
        static bool OwesErase() { return !PlayerPrefs.HasKey(EraseForPref) || PlayerPrefs.GetString(EraseForPref, "") == PlayCloud.PlayerId; }

        /// <summary>
        /// A new island begun with nothing saved on the device, before the cloud copy had been read: on Android the
        /// Google Play Games copy arrives a few seconds after launch, and on an iPhone iCloud's first sync can land after
        /// the game has started. Until the player has taken that copy, kept this island over it,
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
            if (meta == null)
            {
                if (Fresh) { if (!Known) return CloudStep.Wait; Fresh = false; }   // synced and empty: nothing to protect
                return CloudStep.Upload;
            }
            // Another Play Games player's account now: this phone has decided nothing about their island yet.
            string owner = PlayerPrefs.GetString(OwnerPref, "");
            bool stranger = PlayCloud.Supported && owner.Length > 0 && owner != PlayCloud.PlayerId;
            return CloudRules.Decide(true, meta, Me, Seen, Fresh || stranger, SeenSeq, KnownCopies);
        }

        /// <summary>Delete account couldn't reach the cloud copy (offline, or not signed in to Play Games): it is
        /// erased the first time the cloud can be reached, before anything else is written there.</summary>
        public static void EraseLater(string whose) { PlayerPrefs.SetInt(ErasePref, 1); PlayerPrefs.SetString(EraseForPref, whose ?? ""); PlayerPrefs.SetString(EraseAtPref, Math.Max(_erasing, DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 60).ToString(System.Globalization.CultureInfo.InvariantCulture)); PlayerPrefs.Save(); }
        const string EraseForPref = "cloud.erasefor", EraseAtPref = "cloud.eraseat";
        static double _erasing;   // saved-at of the copy being deleted

        static void FinishErase()
        {
            if (PlayerPrefs.GetInt(ErasePref, 0) == 0 || !Available) return;
            // Another Play Games player signed in on this phone since: their island is not the one that was deleted.
            // The deletion stays owed until its own player is back.
            string whose = PlayerPrefs.GetString(EraseForPref, "");
            if (PlayCloud.Supported)
            {
                // Never signed in to Play Games on this phone before deleting: no island of theirs was ever put there.
                // (No owner on record at all: the deletion was asked for by an older build, and goes as it always did.)
                if (PlayerPrefs.HasKey(EraseForPref))
                {
                    if (whose.Length == 0) { PlayerPrefs.DeleteKey(ErasePref); PlayerPrefs.DeleteKey(EraseForPref); PlayerPrefs.Save(); return; }
                    if (PlayCloud.PlayerId != whose) return;
                }
            }
            var there = Meta(); double until;
            if (there != null && double.TryParse(PlayerPrefs.GetString(EraseAtPref, ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out until) && there.SavedAt > until)
            {
                // Saved after the deletion, on another device: not the island that was to go. Nothing is owed any more.
                PlayerPrefs.DeleteKey(ErasePref); PlayerPrefs.DeleteKey(EraseForPref); PlayerPrefs.Save();
                return;
            }
            if (there == null || there.Device != Me || !PlayerPrefs.HasKey(KnownPref)) { LTCloudRemove(SaveKey); LTCloudRemove(MetaKey); Commit("", true); }
            if (!PlayCloud.Supported) { PlayerPrefs.DeleteKey(ErasePref); PlayerPrefs.DeleteKey(EraseForPref); }   // Android: once Play has written it (Confirmed)
            PlayerPrefs.DeleteKey(FreshPref);
            PlayerPrefs.Save();
            Debug.Log("[LastTide] erased the cloud copy left from Delete account");
        }

        /// <summary>Looks at the cloud copy again and raises <see cref="NewerElsewhere"/> if the player has to choose.
        /// Android calls it when the saved game has been read (after sign-in, and when the app comes back).</summary>
        public static void Recheck()
        {
            if (!Available) return;
            FinishErase();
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
        /// <returns>false when nothing was put into the cloud (no account, another device's save to decide about, or too soon).</returns>
        public static bool Push(GameState s, bool now = false)
        {
            Poll();
            if (!now && Time.unscaledTime < _next) return false;
            _next = Time.unscaledTime + Every;
            if (!Available || s == null) return false;
            try
            {
                FinishErase();
                var meta = Meta();
                var step = Step(meta);
                if (step == CloudStep.Wait) return false;
                if (step == CloudStep.Offer) { NewerElsewhere?.Invoke(meta); return false; }
                long seq = CloudRules.NextSeq(meta, SeenSeq);
                LTCloudSet(SaveKey, Pack(JsonUtility.ToJson(s)));
                var ours = new CloudMeta { SavedAt = s.savedAt, Level = s.level, Device = Me, Seq = seq };
                if (meta != null && meta.Device != Me) PlayerPrefs.SetString(BeforePref, meta.ToString());
                MarkSeen(ours);
                LTCloudSet(MetaKey, ours.ToString());
                Commit("Level " + s.level);
                if (!PlayCloud.Supported) PlayerPrefs.SetString(PushedPref, s.savedAt.ToString("R", System.Globalization.CultureInfo.InvariantCulture));   // Android: when Play confirms it
                PlayerPrefs.Save();
                return true;
            }
            catch (Exception e) { Debug.LogWarning("iCloud save failed: " + e.Message); return false; }
        }

        /// <summary>
        /// START OVER: the next launch begins a new island instead of continuing the one in iCloud (with nothing saved
        /// on the phone it would adopt it again), and that new island replaces the iCloud copy.
        /// </summary>
        public static void StartOver()
        {
            PlayerPrefs.SetInt(StartOverPref, 1);
            // Ours may write over a copy this device has already settled about; one it hasn't is still asked about.
            var meta = Meta();
            if (meta != null && Step(meta) == CloudStep.Upload) MarkSeen(meta); else if (meta != null) Fresh = true;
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

        /// <summary>Removes the save from iCloud or Google Play Games (Delete account). False when the cloud copy
        /// couldn't be reached now: call <see cref="EraseLater"/> (after clearing PlayerPrefs) so it goes when it can.</summary>
        public static bool Erase()
        {
            bool done = Available;
            var last = Meta();
            _erasing = Math.Max(Seen, last != null ? last.SavedAt : 0);   // the clock that stamped it may have been fast
            if (done) { LTCloudRemove(SaveKey); LTCloudRemove(MetaKey); Commit("", true); }
            PlayerPrefs.DeleteKey(FreshPref);
            PlayerPrefs.DeleteKey(SeenPref);
            PlayerPrefs.DeleteKey(SeenSeqPref);
            PlayerPrefs.DeleteKey(PushedPref);
            PlayerPrefs.DeleteKey(KnownPref); PlayerPrefs.DeleteKey(BeforePref); PlayerPrefs.DeleteKey(OwnerPref);
            // Android: asked for, but only gone once Play says so: it stays owed until then (Confirmed). An iPhone signed
            // out of iCloud owes it too: a copy from before may still be there when it signs in again.
            return done && !PlayCloud.Supported;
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
