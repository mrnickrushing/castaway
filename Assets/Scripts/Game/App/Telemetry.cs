using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using LastTide.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace LastTide.Game
{
    /// <summary>
    /// Anonymous play statistics, sent to the game's own Cloudflare Worker (`Tools/stats-worker`, stored in D1), to see
    /// where players stop: launches and how
    /// long a sitting lasts, each guide step reached, level-ups, islands landed on, passing out, camp structures,
    /// island plans and improvements, the first-run tutorial's steps, the shop and its purchases (product id and outcome
    /// only, never a price or receipt), rewarded adverts, Settings switches, sharing and rating, sign-in and the cloud
    /// save's choices, the reminder permission, unexpected errors (a short message and where it happened), and a
    /// frame-rate sample every five minutes. The player is a random id made on
    /// this device, hashed before it leaves it; nothing about the person, no advertising id, no IP kept, no tracking.
    /// Off in the Editor and when the player turns it off in Settings. Events wait in a small queue (kept across launches) and go out in batches.
    /// </summary>
    public sealed class Telemetry : MonoBehaviour
    {
        /// <summary>Where the events go (the Worker in Tools/stats-worker). Empty: nothing is sent.</summary>
        public const string Endpoint = "https://lasttide-stats.mrnickrushing.workers.dev/v1/events";
        const string Salt = "lasttide-7c1f";     // fixed: the same player keeps the same hash across launches
        const string IdKey = "lt_stats_id", OffKey = "lt_stats_off", QueueKey = "lt_stats_queue";
        const int QueueMax = 200, BatchMax = 50;
        const float SendEvery = 60f, SampleEvery = 300f;

        public static Telemetry Instance { get; private set; }

        /// <summary>The player's choice in Settings (on unless turned off).</summary>
        public static bool Sharing
        {
            get { return PlayerPrefs.GetInt(OffKey, 0) == 0; }
            set
            {
                PlayerPrefs.SetInt(OffKey, value ? 0 : 1);
                if (!value && Instance != null) Instance._queue.Clear();   // nothing more leaves, not even what waited
                PlayerPrefs.DeleteKey(QueueKey);
                PlayerPrefs.Save();
            }
        }

        /// <summary>Delete account: the waiting events go, and the next ones come from a new anonymous id.</summary>
        public static void Forget()
        {
            if (Instance == null) return;
            // The server erases this install's events as well. Delete account has just wiped PlayerPrefs, so the id to
            // erase is the one still in memory; it is written back under EraseKey until the server has answered.
            EraseOwed = string.IsNullOrEmpty(_eraseOwed) ? Instance._user : _eraseOwed + "\n" + Instance._user;   // with any deletion still unanswered
            Courier.StartCoroutine(EraseOnServer());
            Instance._queue.Clear();
            PlayerPrefs.DeleteKey(QueueKey);
            if (!string.IsNullOrEmpty(_webOwed)) WebOwed = _webOwed;       // earlier deletions' revocations are still owed
            PlayerPrefs.SetString(IdKey, Guid.NewGuid().ToString("N"));
            PlayerPrefs.Save();
            Instance._user = Hash(PlayerPrefs.GetString(IdKey) + Salt);
            Instance._sessionId = Guid.NewGuid().ToString();     // nothing ties the new id to the old one's sitting
            // Counted under the new id only (the old one's events are being erased): how many players delete.
            Instance.Send("Account.deleted");
            Instance.Keep();     // the game restarts next: the new GameRoot's Telemetry sends it
        }

        /// <summary>Queues one event from anywhere, whether or not the statistics component is up yet (then it's dropped).</summary>
        public static void Record(string type, params (string key, string value)[] extra)
        {
            if (Instance != null) Instance.Send(type, extra);
        }

        /// <summary>A Settings switch flipped: which one and where it now stands.</summary>
        public static void Switched(string name, bool on)
        {
            Record("Settings.changed", ("Settings.name", name), ("Settings.on", on ? "true" : "false"));
        }

        // Unexpected errors: each distinct message once a sitting, ten at most, so a fault that repeats every frame
        // costs one event, not a flood. Static: Start over and Delete account rebuild this component mid-sitting.
        const int FaultsMax = 10;
        static readonly HashSet<string> _faultsSeen = new HashSet<string>();
        static bool _inFault;

        static void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Exception || _inFault || Instance == null) return;
            _inFault = true;      // whatever sending does, it never lands back here
            try
            {
                string msg = Scrub(message, 100);
                if (_faultsSeen.Count >= FaultsMax || !_faultsSeen.Add(msg)) return;
                string at = "";
                if (!string.IsNullOrEmpty(stack))
                {
                    foreach (var line in stack.Split('\n')) { var t = line.Trim(); if (t.Length > 0) { at = Scrub(t, 150); break; } }
                }
                Instance.Send("Error.caught", ("Error.message", msg), ("Error.at", at));
            }
            catch (Exception) { }
            finally { _inFault = false; }
        }

        static readonly System.Text.RegularExpressions.Regex Mail = new System.Text.RegularExpressions.Regex(@"\S+@\S+"),
            Long = new System.Text.RegularExpressions.Regex(@"(?=[A-Za-z0-9_\-+/=]*[0-9])[A-Za-z0-9_\-+/=]{24,}"), Home = new System.Text.RegularExpressions.Regex(@"(/(Users|home|var/mobile/Containers/Data/Application|data/user/\d+)/)[^/\s]+");

        /// <summary>A message made safe to send: one line, no e-mail addresses, no long ids or tokens, no folder
        /// names that could carry a person's or device's name, at most <paramref name="n"/> characters.</summary>
        public static string Scrub(string s, int n)
        {
            s = (s ?? "").Replace('\n', ' ').Replace('\r', ' ').Trim();
            s = Mail.Replace(s, "<email>");
            s = Home.Replace(s, "$1<x>");
            s = Long.Replace(s, "<id>");
            return s.Length <= n ? s : s.Substring(0, n);
        }

        static bool Active { get { return !Application.isEditor && Endpoint.Length > 0 && Sharing; } }

        /// <summary>The last events made, sent or not (the Editor and tests read these).</summary>
        public static readonly List<string> Recent = new List<string>();

        readonly List<string> _queue = new List<string>();
        string _user, _sessionId;
        bool _firstLaunch, _started, _sending, _test;
        float _sendIn = 10f, _sampleIn = SampleEvery, _frameSum, _sittingStart;
        int _frames;
        Session _session;
        int _quest = -1, _level = -1;
        string _location;

        void Awake()
        {
            Instance = this;
            _firstLaunch = !PlayerPrefs.HasKey(IdKey);
            if (_firstLaunch) { PlayerPrefs.SetString(IdKey, Guid.NewGuid().ToString("N")); PlayerPrefs.Save(); }
            _user = Hash(PlayerPrefs.GetString(IdKey) + Salt);
            _sessionId = Guid.NewGuid().ToString();
            _test = TestBuild;
            var saved = PlayerPrefs.GetString(QueueKey, "");
            if (saved.Length > 0 && Sharing) _queue.AddRange(saved.Split('\n'));
            PlayerPrefs.DeleteKey(QueueKey);
            _sittingStart = Time.realtimeSinceStartup;
            Application.logMessageReceived += OnLog;
            Courier.StartCoroutine(EraseOnServer());     // an erase asked for while offline
            Courier.StartCoroutine(DropAppleWebOwed());   // and Android Apple sign-ins still to revoke
        }

        const string EraseKey = "telemetry.erase";
        static string AccountUrl(string what) { return Endpoint.Substring(0, Endpoint.Length - "events".Length) + "account/" + what; }

        static UnityWebRequest JsonPost(string url, string json)
        {
            var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST);
            req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = 20;
            return req;
        }

        /// <summary>Delete account restarts the game, which destroys this component with the GameRoot it sits on:
        /// the requests that must outlive that run on an object of their own.</summary>
        sealed class Carrier : MonoBehaviour { }
        static Carrier _courier;
        static Carrier Courier
        {
            get
            {
                if (_courier == null)
                {
                    var go = new GameObject("TelemetryCourier");
                    DontDestroyOnLoad(go);
                    _courier = go.AddComponent<Carrier>();
                }
                return _courier;
            }
        }

        // Installs whose events the server must still erase, one a line; also kept here, since Delete account wipes PlayerPrefs.
        static string _eraseOwed;
        static string EraseOwed
        {
            get { return _eraseOwed = PlayerPrefs.GetString(EraseKey, ""); }
            set { _eraseOwed = value; if (value.Length > 0) PlayerPrefs.SetString(EraseKey, value); else PlayerPrefs.DeleteKey(EraseKey); PlayerPrefs.Save(); }
        }

        static IEnumerator EraseOnServer()
        {
            foreach (var id in EraseOwed.Split('\n'))
            {
                if (id.Length != 64 || Application.isEditor) continue;
                using (var req = JsonPost(AccountUrl("erase"), "{\"clientUser\":\"" + id + "\"}"))
                {
                    yield return req.SendWebRequest();
                    if (req.responseCode != 200 && req.responseCode != 422) yield break;     // offline or busy: next launch
                    var left = new List<string>(EraseOwed.Split('\n'));
                    left.Remove(id);
                    EraseOwed = string.Join("\n", left);
                }
            }
        }

        const string WebDropKey = "telemetry.apple.web";   // refresh tokens of deleted Android sign-ins, one a line
        static bool _droppingWeb;
        static readonly Dictionary<string, Action<bool>> _webResults = new Dictionary<string, Action<bool>>();
        // The owed list as last written, so Delete account's wipe of PlayerPrefs can't lose an earlier deletion's.
        static string _webOwed;

        static string WebOwed
        {
            get { if (_webOwed == null) _webOwed = PlayerPrefs.GetString(WebDropKey, ""); return _webOwed; }
            set
            {
                _webOwed = value;
                if (value.Length == 0) PlayerPrefs.DeleteKey(WebDropKey); else PlayerPrefs.SetString(WebDropKey, value);
                PlayerPrefs.Save();
            }
        }

        /// <summary>Delete account on Android (call after PlayerPrefs are wiped): the worker revokes the Sign in with
        /// Apple made through the browser. The token is kept until Apple confirms, and retried at each launch.
        /// result(true) when Apple did.</summary>
        public static void DropAppleWeb(string refresh, Action<bool> result)
        {
            if (Application.isEditor || string.IsNullOrEmpty(refresh) || refresh.IndexOf('\n') >= 0) { result(false); return; }
            string owed = WebOwed;
            if (("\n" + owed + "\n").IndexOf("\n" + refresh + "\n", StringComparison.Ordinal) < 0)
                owed = owed.Length == 0 ? refresh : owed + "\n" + refresh;
            WebOwed = owed;
            _webResults[refresh] = result;
            Courier.StartCoroutine(DropAppleWebOwed());
        }

        static IEnumerator DropAppleWebOwed()
        {
            if (_droppingWeb || Application.isEditor) yield break;
            _droppingWeb = true;
            var tried = new HashSet<string>();
            string token;
            // One at a time, reading the list afresh each time, so a token added meanwhile is sent too.
            while ((token = Array.Find(WebOwed.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries), t => !tried.Contains(t))) != null)
            {
                tried.Add(token);
                var safe = new StringBuilder();
                foreach (char c in token) if (c != '"' && c != '\\' && c >= ' ') safe.Append(c);
                bool done;
                using (var req = JsonPost(AccountUrl("apple-web"), "{\"refresh\":\"" + safe + "\"}"))
                {
                    yield return req.SendWebRequest();
                    done = req.responseCode == 200 || req.responseCode == 422;   // revoked, or a token Apple will never take
                    Action<bool> r;
                    if (_webResults.TryGetValue(token, out r)) { _webResults.Remove(token); r(req.responseCode == 200); }
                }
                if (!done) continue;
                var left = new List<string>(WebOwed.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
                left.Remove(token);
                WebOwed = string.Join("\n", left);
            }
            _droppingWeb = false;
        }

        /// <summary>Delete account: the server tells Apple to drop the game from the player's Apple ID, using the
        /// one-time code. result(true) when Apple did.</summary>
        public static void DropAppleId(string code, Action<bool> result)
        {
            if (Application.isEditor || string.IsNullOrEmpty(code)) { result(false); return; }
            Courier.StartCoroutine(DropApple(code, result));
        }

        static IEnumerator DropApple(string code, Action<bool> result)
        {
            var safe = new StringBuilder();
            foreach (char c in code) if (c != '"' && c != '\\' && c >= ' ') safe.Append(c);
            using (var req = JsonPost(AccountUrl("apple"), "{\"code\":\"" + safe + "\"}"))
            {
                yield return req.SendWebRequest();
                result(req.responseCode == 200);
            }
        }

        void Update()
        {
            var s = G.Session;
            if (s == null) return;
            if (s != _session) Watch(s);
            if (!_started) { _started = true; Send("Session.started", ("Session.firstLaunch", _firstLaunch ? "true" : "false")); }

            // What changed since the last frame: the guide step, the level, the island.
            if (s.State.quest != _quest)
            {
                if (_quest >= 0) Send("Guide.stepReached", ("Guide.previous", QuestId(_quest)));
                _quest = s.State.quest;
            }
            if (s.State.level != _level) { if (_level >= 0) Send("Progress.levelUp"); _level = s.State.level; }
            if (s.State.location != _location) { if (_location != null) Send("Travel.arrived", ("Travel.from", _location)); _location = s.State.location; }

            if (Time.unscaledDeltaTime < 1f) { _frameSum += Time.unscaledDeltaTime; _frames++; }   // a loading hitch or a break isn't the frame rate
            if ((_sampleIn -= Time.unscaledDeltaTime) <= 0)
            {
                float fps = _frames / Mathf.Max(0.001f, _frameSum);
                Send("Performance.sample", fps, ("Performance.fps", Mathf.RoundToInt(fps).ToString(CultureInfo.InvariantCulture)),
                    ("Performance.renderScale", FrameBudget.Scale.ToString("0.00", CultureInfo.InvariantCulture)),
                    ("Performance.batterySaver", FrameBudget.BatterySaver ? "true" : "false"),
                    ("Performance.screen", Screen.width + "x" + Screen.height));
                _sampleIn = SampleEvery; _frameSum = 0; _frames = 0;
            }
            if ((_sendIn -= Time.unscaledDeltaTime) <= 0 || _queue.Count >= BatchMax) { _sendIn = SendEvery; Flush(); }
        }

        void Watch(Session s)
        {
            if (_session != null)
            {
                _session.Died -= OnDied; _session.BuildFinished -= OnBuilt; _session.PlanFound -= OnPlan; _session.Gained -= OnGained;
            }
            _session = s;
            s.Died += OnDied; s.BuildFinished += OnBuilt; s.PlanFound += OnPlan; s.Gained += OnGained;
            _quest = s.State.quest; _level = s.State.level; _location = s.State.location;
        }

        void OnDied() { Send("Survival.passedOut"); }
        void OnBuilt(string id) { Send("Camp.built", ("Camp.structure", id)); }
        void OnPlan(IslandDef i) { Send("Island.planFound", ("Island.plan", i.Location)); }
        void OnGained(string id, int n) { if (Content.IsPerk(id)) Send("Island.improvementBuilt", ("Island.improvement", id)); }

        static string QuestId(int i) { return i < Quests.All.Count ? Quests.All[i].Id : "end"; }

        /// <summary>Queues one event with where the game stands (step, level, island, day, minutes played).</summary>
        public void Send(string type, params (string key, string value)[] extra) { Send(type, float.NaN, extra); }

        public void Send(string type, float value, params (string key, string value)[] extra)
        {
            var s = G.Session;
            var p = new List<(string, string)>
            {
                ("App.version", Application.version),
                ("Device.platform", Application.platform == RuntimePlatform.IPhonePlayer ? (SystemInfo.deviceModel.StartsWith("iPad") ? "iPadOS" : "iOS") : Application.platform.ToString()),
                ("Device.model", SystemInfo.deviceModel),
                ("Device.os", SystemInfo.operatingSystem),
                ("Device.locale", CultureInfo.CurrentCulture.Name),
                ("App.debug", Debug.isDebugBuild ? "true" : "false"),
            };
            if (s != null)
            {
                p.Add(("Game.step", QuestId(s.State.quest)));
                p.Add(("Game.stepIndex", s.State.quest.ToString(CultureInfo.InvariantCulture)));
                p.Add(("Game.level", s.State.level.ToString(CultureInfo.InvariantCulture)));
                p.Add(("Game.location", s.State.location));
                p.Add(("Game.day", s.Day.ToString(CultureInfo.InvariantCulture)));
                p.Add(("Game.minutesPlayed", Mathf.FloorToInt((float)(s.State.time / 60)).ToString(CultureInfo.InvariantCulture)));
                p.Add(("Game.settled", s.Settled ? "true" : "false"));
            }
            p.Add(("Session.minutes", Mathf.FloorToInt((Time.realtimeSinceStartup - _sittingStart) / 60f).ToString(CultureInfo.InvariantCulture)));
            foreach (var e in extra) p.Add(e);

            var j = new StringBuilder(512);
            j.Append("{\"clientUser\":").Append(Str(_user))
             .Append(",\"sessionID\":").Append(Str(_sessionId)).Append(",\"type\":").Append(Str(type))
             .Append(",\"isTestMode\":").Append(_test ? "true" : "false")
             .Append(",\"receivedAt\":").Append(Str(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)));
            if (!float.IsNaN(value)) j.Append(",\"floatValue\":").Append(value.ToString("0.###", CultureInfo.InvariantCulture));
            j.Append(",\"payload\":{");
            for (int i = 0; i < p.Count; i++) j.Append(i > 0 ? "," : "").Append(Str(p[i].Item1)).Append(':').Append(Str(p[i].Item2 ?? ""));
            j.Append("}}");
            var json = j.ToString();

            Recent.Add(json);
            if (Recent.Count > 30) Recent.RemoveAt(0);
            if (!Active) return;
            _queue.Add(json);
            if (_queue.Count > QueueMax) _queue.RemoveRange(0, _queue.Count - QueueMax);   // the oldest go first
        }

        void Flush()
        {
            if (!Active || _sending || _queue.Count == 0 || Application.internetReachability == NetworkReachability.NotReachable) return;
            StartCoroutine(Post(Mathf.Min(BatchMax, _queue.Count)));
        }

        IEnumerator Post(int n)
        {
            _sending = true;
            var batch = _queue.GetRange(0, n);
            var body = "[" + string.Join(",", batch) + "]";
            using (var req = new UnityWebRequest(Endpoint, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
                req.timeout = 15;
                yield return req.SendWebRequest();
                long code = req.responseCode;
                // Stored, or refused for good (bad input would fail again): either way they leave the queue. A full
                // server queue (503) or no connection keeps them for the next try.
                if (code == 200 || code == 400 || code == 413 || code == 422) foreach (var sent in batch) _queue.Remove(sent);   // these very ones: the queue may have been trimmed or cleared meanwhile
                if (code == 503) _sendIn = 10f;
            }
            _sending = false;
        }

        bool _wasPaused;   // Android sends OnApplicationPause(false) once at launch too: that isn't a new sitting

        void OnApplicationPause(bool paused)
        {
            if (!paused && !_wasPaused) return;
            _wasPaused = paused;
            if (paused)
            {
                Send("Session.paused");
                Keep();
                Flush();
            }
            else
            {
                _sessionId = Guid.NewGuid().ToString();   // back after a while: a new sitting
                _sittingStart = Time.realtimeSinceStartup;
                _faultsSeen.Clear();
                _frameSum = 0; _frames = 0; _sampleIn = SampleEvery;   // the time away was counted as one long frame
                Send("Session.started", ("Session.firstLaunch", "false"));
            }
        }

        void OnApplicationQuit() { Keep(); }

        /// <summary>Start over, Delete account and a cloud island taken rebuild the game: what waited goes with the next one.</summary>
        void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
            Keep();
            if (Instance == this) Instance = null;
        }

        /// <summary>What hasn't gone out yet waits for the next launch.</summary>
        void Keep()
        {
            if (!Active) return;
            if (_queue.Count > 0) PlayerPrefs.SetString(QueueKey, string.Join("\n", _queue)); else PlayerPrefs.DeleteKey(QueueKey);
            PlayerPrefs.Save();
        }

        static string Str(string s)
        {
            var b = new StringBuilder(s.Length + 2).Append('"');
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') b.Append('\\').Append(c);
                else if (c < 0x20) b.Append("\\u").Append(((int)c).ToString("x4"));
                else b.Append(c);
            }
            return b.Append('"').ToString();
        }

        static string Hash(string s)
        {
            using (var sha = SHA256.Create())
            {
                var h = sha.ComputeHash(Encoding.UTF8.GetBytes(s));
                var b = new StringBuilder(64);
                foreach (var x in h) b.Append(x.ToString("x2"));
                return b.ToString();
            }
        }

/// <summary>A debug or TestFlight build: its statistics are marked test, and it shows test adverts only.</summary>
        public static bool TestBuild { get { return Debug.isDebugBuild || IsTestFlight(); } }

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern bool LTIsTestFlight();
        static bool IsTestFlight() { try { return LTIsTestFlight(); } catch (Exception) { return false; } }
#else
        static bool IsTestFlight() { return false; }
#endif
    }
}
