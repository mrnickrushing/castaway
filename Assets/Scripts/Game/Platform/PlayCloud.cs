using System;
using System.Collections.Generic;
using System.Text;
using LastTide.Core;
using UnityEngine;

namespace LastTide.Game
{
    /// <summary>
    /// Google Play Games on Android: the sign-in (Play Games signs the player in by itself at launch; Settings has a
    /// button for when it couldn't) and one saved game in the player's Google account holding a few named strings,
    /// the way iCloud's key-value store does on iPhone (<see cref="CloudSave"/> keeps the island in it).
    /// The saved game is read after sign-in and again each time the app comes back to the front. Writes go out one
    /// at a time and never over a copy another device wrote since this one last looked: then nothing is written,
    /// the newer copy is taken in and <see cref="Changed"/> fires. Everywhere but an Android device every call does
    /// nothing. The Java side is Plugins/Android/PlayCloud.java (answers arrive as messages to this object).
    /// </summary>
    public sealed class PlayCloud : MonoBehaviour
    {
        const string Host = "PlayCloud", SavedGame = "save", Java = "com.rushingtech.playcloud.PlayCloud";
        const float GiveUp = 30f;   // a read or write with no answer after this long counts as failed

        static PlayCloud _host;
        static readonly Dictionary<string, string> Box = new Dictionary<string, string>();
        static string _remote;      // the saved game as last read or written (base64); null = not read yet
        static bool _dirty, _force;
        static float _saving = -1, _loading = -1;   // when the write / read went out (unscaled time), -1 = none
        static float _checking = -1;                // when the sign-in check on coming back went out, -1 = none
        // Every request carries a ticket the Java side echoes; an answer whose ticket isn't the one now awaited (a
        // superseded request, or one for the player before a switch) is dropped.
        static int _tickets;
        static string _authTicket = "", _loadTicket = "", _saveTicket = "";
        // Writes given up on (no answer within GiveUp) for this player: if one is answered after all it still counts as
        // written, but only the newest write sets what the saved game holds.
        static readonly HashSet<string> _lateSaves = new HashSet<string>();
        static string NextTicket() { return (++_tickets).ToString(); }
        static string _note = "";
        static Action<bool> _asked;

        public static bool Supported { get { return Application.platform == RuntimePlatform.Android; } }
        public static bool SignedIn { get; private set; }
        public static string PlayerName { get; private set; } = "";
        /// <summary>Play Games' id for the signed-in player ("" when signed out).</summary>
        public static string PlayerId { get; private set; } = "";
        const string LastPref = "play.last";
        /// <summary>The Play Games player this device is, or last was, signed in as ("" if never): a deletion that
        /// has to wait is owed to this player's saved game and to nobody else's.</summary>
        public static string LastPlayer { get { return PlayerId.Length > 0 ? PlayerId : PlayerPrefs.GetString(LastPref, ""); } }

        /// <summary>A score or feat posted to Play Games came back: the ticket it was sent with and whether it was taken.</summary>
        public static event Action<string, bool> Posted;

        /// <summary>Posts a score to a Play Games leaderboard (Play id); the answer is <see cref="Posted"/> with the ticket.
        /// False if it could not be sent at all.</summary>
        public static bool PostScore(string playId, long value, string ticket) { return SignedIn && Call("score", playId, value, ticket); }

        /// <summary>Unlocks a Play Games achievement (Play id); the answer is <see cref="Posted"/> with the ticket.</summary>
        public static bool Unlock(string playId, string ticket) { return SignedIn && Call("unlock", playId, ticket); }

        /// <summary>Play Games' own achievements screen.</summary>
        public static void ShowFeats() { if (SignedIn) Call("showFeats"); }

        /// <summary>Signed in and the saved game has been read: only then can it be looked at or written.</summary>
        public static bool Ready { get { return SignedIn && _remote != null && !Checking; } }

        /// <summary>Finding out who is signed in after coming back to the front (the player may have switched Google
        /// accounts meanwhile): until the answer, nothing is posted or written under the old player.</summary>
        public static bool Checking { get { return _checking >= 0; } }

        // A sign-in check with no answer is asked again (posts and writes stay held until one comes).
        static float _readAgain;

        void Update()
        {
            // The saved game couldn't be read (no signal at launch): asked again every minute, or nothing would be backed up.
            if (SignedIn && _remote == null && !Checking && _loading < 0 && Time.unscaledTime > _readAgain) { _readAgain = Time.unscaledTime + 60; Load(); }
            // Not while the player is answering Play's own sign-in (that answer, under its own ticket, settles it).
            if (_checking < 0 || Time.unscaledTime - _checking <= GiveUp) return;
            if (_asked != null && Time.unscaledTime - _checking <= 5 * 60f) return;
            Answer(false);   // a sign-in with no answer for five minutes counts as not signed in
            Check();
        }

        static void Check()
        {
            _checking = Time.unscaledTime;
            _authTicket = NextTicket();
            Call("begin", Host, _authTicket);
        }

        /// <summary>Signed in or out, or the saved game was read and isn't what it was (first read, or another device wrote).</summary>
        public static event Action Changed;
        /// <summary>Everything set or removed so far is written in the player's account.</summary>
        public static event Action Written;

        /// <summary>Call once at launch: starts Play Games and finds out whether the player is signed in.</summary>
        public static void Begin()
        {
            if (!Supported || _host != null) return;
            MakeHost();
            _authTicket = NextTicket();
            Call("begin", Host, _authTicket);
        }

        static void MakeHost()
        {
            var go = new GameObject(Host);
            DontDestroyOnLoad(go);
            _host = go.AddComponent<PlayCloud>();
        }

        /// <summary>The Settings button: asks the player to sign in to Play Games.</summary>
        public static void SignIn(Action<bool> done)
        {
            if (!Supported) { if (done != null) done(false); return; }
            if (_host == null) MakeHost();
            _asked = done;
            _checking = Time.unscaledTime;
            _authTicket = NextTicket();
            Call("signIn", _authTicket);
        }

        /// <summary>The app is back in front: sign-in may have changed, and another device may have saved.</summary>
        public static void Resume()
        {
            if (_host == null) return;
            // Always ask again: the player may have switched Google accounts while the game was in the background.
            // Signed in, the answer (OnSignedIn) reads the saved game again. One check at a time.
            if (Checking || _asked != null) return;   // a check, or the player's own sign-in, is already out
            Check();
        }

        public static string Get(string key)
        {
            string v;
            return Ready && Box.TryGetValue(key, out v) ? v : null;
        }

        public static void Set(string key, string value)
        {
            if (!Ready) return;
            string old;
            if (Box.TryGetValue(key, out old) && old == value) return;
            Box[key] = value;
            _dirty = true;
        }

        public static void Remove(string key)
        {
            if (Ready && Box.Remove(key)) _dirty = true;
        }

        /// <summary>Sends what <see cref="Set"/> and <see cref="Remove"/> changed. <paramref name="note"/> is what Play
        /// Games shows beside the saved game; <paramref name="force"/> writes even over another device's newer copy.</summary>
        public static void Commit(string note = "", bool force = false)
        {
            if (!Ready) return;
            _note = note ?? "";
            if (_dirty) _force |= force;   // only for what is being written now, not for some later save
            Flush();
        }

        static bool Busy(ref float since)
        {
            if (since < 0) return false;
            if (Time.unscaledTime - since < GiveUp) return true;
            since = -1;
            return false;
        }

        static void Load()
        {
            if (Busy(ref _loading) || Busy(ref _saving)) return;
            if (_saveTicket.Length > 0) { _lateSaves.Add(_saveTicket); _saveTicket = ""; }
            _loading = Time.unscaledTime;
            _loadTicket = NextTicket();
            Call("load", SavedGame, _loadTicket);
        }

        static void Flush()
        {
            if (!_dirty || Checking || !SignedIn || Busy(ref _loading)) return;
            if (Busy(ref _saving)) return;
            if (_saveTicket.Length > 0) { _lateSaves.Add(_saveTicket); _saveTicket = ""; }   // the last write was given up on
            if (_loading < 0) _loadTicket = "";   // a read given up on: its answer, if it comes, is old
            _dirty = false;
            _saving = Time.unscaledTime;
            _saveTicket = NextTicket();
            if (!Call("save", SavedGame, Encode(CloudBox.Write(Box)), _remote ?? "", _force, _note, _saveTicket))
            {
                _dirty = true; _saving = -1; _saveTicket = "";   // never went out: kept for the next Commit
                return;
            }
            _force = false;
        }

        /// <summary>Takes in the saved game as it is in the player's account.</summary>
        static void Take(string data)
        {
            data = data ?? "";
            bool same = _remote == data;
            _remote = data;
            if (same) return;
            try { CloudBox.Read(Decode(data), Box); }
            catch (Exception e) { Box.Clear(); Debug.LogWarning("[PlayCloud] saved game unreadable: " + e.Message); }
            if (Changed != null) Changed();
        }

        // ---- answers from PlayCloud.java (UnitySendMessage, on the main thread) ----

        void OnSignedIn(string answer)
        {
            string who;
            if (!Mine(answer, ref _authTicket, out who)) return;
            var p = (who ?? "").Split('\n');
            PlayerName = p.Length > 1 ? p[1] : "";
            string before = PlayerId;
            PlayerId = p.Length > 0 ? p[0] : "";
            if (PlayerId.Length > 0) { PlayerPrefs.SetString(LastPref, PlayerId); PlayerPrefs.Save(); }
            _checking = -1;
            bool was = SignedIn;
            if (was && before != PlayerId) Forget();   // another player now: nothing of the last one's save carries over
            SignedIn = true;
            Answer(true);
            if ((!was || before != PlayerId) && Changed != null) Changed();
            Load();
        }

        void OnSignedOut(string answer)
        {
            string why;
            if (!Mine(answer, ref _authTicket, out why)) return;
            if (!string.IsNullOrEmpty(why)) Debug.Log("[PlayCloud] not signed in: " + why);
            _checking = -1;
            bool was = SignedIn;
            if (was) Forget();
            SignedIn = false;
            PlayerName = "";
            PlayerId = "";
            _remote = null;
            Box.Clear();
            _dirty = false;
            Answer(false);
            if (was && Changed != null) Changed();
        }

        static void Answer(bool ok)
        {
            var done = _asked;
            _asked = null;
            if (done != null) done(ok);
        }

        // The saved game as known for the last player goes; answers still owed for it are dropped when they come.
        static void Forget()
        {
            _lateSaves.Clear();
            _loadTicket = _saveTicket = "";
            _loading = _saving = -1;
            _remote = null;
            Box.Clear();
            _dirty = _force = false;
        }

        // Splits "ticket\npayload"; false (drop it) unless the ticket is the one awaited, which is then used up.
        static bool Mine(string answer, ref string awaited, out string payload)
        {
            answer = answer ?? "";
            int n = answer.IndexOf('\n');
            string ticket = n < 0 ? answer : answer.Substring(0, n);
            payload = n < 0 ? "" : answer.Substring(n + 1);
            if (awaited.Length == 0 || ticket != awaited) return false;
            awaited = "";
            return true;
        }

        // An answer for a write given up on earlier (same player): used up once.
        static bool Late(string answer, out string payload)
        {
            answer = answer ?? "";
            int n = answer.IndexOf('\n');
            string ticket = n < 0 ? answer : answer.Substring(0, n);
            payload = n < 0 ? "" : answer.Substring(n + 1);
            return _lateSaves.Remove(ticket);
        }

        void OnPosted(string answer) { var p = (answer ?? "").Split('\n'); if (Posted != null) Posted(p[0], p.Length > 1 && p[1] == "1"); }

        void OnLoaded(string answer)
        {
            string data;
            if (!Mine(answer, ref _loadTicket, out data)) return;
            _loading = -1;
            if (_dirty) { Flush(); return; }   // ours is on its way out; the write itself checks what is there
            Take(data);
        }

        void OnLoadFailed(string answer)
        {
            string why;
            if (!Mine(answer, ref _loadTicket, out why)) return;
            _loading = -1;
            Debug.LogWarning("[PlayCloud] saved game not read: " + why);
        }

        void OnSaved(string answer)
        {
            string data;
            if (!Mine(answer, ref _saveTicket, out data))
            {
                if (!Late(answer, out data)) return;
                // written after all; the newer write on its way checks what is there
                return;
            }
            _saving = -1;
            _remote = data ?? "";
            if (_dirty) Flush(); else if (Written != null) Written();
        }

        void OnChanged(string answer)
        {
            string data;
            if (!Mine(answer, ref _saveTicket, out data)) return;
            _saving = -1;
            _dirty = false;   // ours was not written: another device's copy is newer
            Take(data);
        }

        void OnSaveFailed(string answer)
        {
            string why;
            if (!Mine(answer, ref _saveTicket, out why)) return;
            _saving = -1;
            _dirty = true;    // goes out with the next Commit
            Debug.LogWarning("[PlayCloud] saved game not written: " + why);
        }

        static string Encode(string text) { return string.IsNullOrEmpty(text) ? "" : Convert.ToBase64String(Encoding.UTF8.GetBytes(text)); }
        static string Decode(string data) { return string.IsNullOrEmpty(data) ? "" : Encoding.UTF8.GetString(Convert.FromBase64String(data)); }

#if UNITY_ANDROID && !UNITY_EDITOR
        static bool Call(string method, params object[] args)
        {
            try { using (var c = new AndroidJavaClass(Java)) c.CallStatic(method, args); return true; }
            catch (Exception e) { Debug.LogWarning("[PlayCloud] " + method + ": " + e.Message); return false; }
        }
#else
        static bool Call(string method, params object[] args) { return false; }
#endif
    }
}
