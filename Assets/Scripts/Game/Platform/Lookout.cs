using System.Collections.Generic;
using System.Linq;
using LastTide.Core;
using UnityEngine;

namespace LastTide.Game
{
    /// <summary>
    /// Game Center on iPhone and iPad, Google Play Games on Android: the castaway's standing on three boards (survivor
    /// level, pirates driven off, islands reached) and fourteen feats. On iPhone it signs in quietly after launch (Apple
    /// shows its own banner); on Android Play Games signs in by itself (<see cref="PlayCloud"/>). Then it posts what
    /// changed every minute and when the game goes to the background. Feats already posted are remembered on the device
    /// per player so each is sent once. The ids match docs/appstore/gamecenter.json; Play's own ids (docs/play/games.json)
    /// are in <see cref="PlayBoards"/> and <see cref="PlayFeats"/>. Elsewhere it does nothing.
    /// </summary>
    public static class Lookout
    {
        public const string Board = "lt.board.";
        public const string Feat = "lt.feat.";
        const string PostedPref = "lt_gc_posted";

        /// <summary>A feat: its id (after <see cref="Feat"/>) and when the save has earned it.</summary>
        sealed class Mark { public string Id; public System.Func<Session, bool> Earned; }

        static readonly Mark[] Marks =
        {
            new Mark { Id = "first_shelter", Earned = s => s.State.builds.Any(b => b.done) },
            new Mark { Id = "level_5", Earned = s => s.State.level >= 5 },
            new Mark { Id = "level_10", Earned = s => s.State.level >= 10 },
            new Mark { Id = "level_20", Earned = s => s.State.level >= 20 },
            new Mark { Id = "level_30", Earned = s => s.State.level >= 30 },
            new Mark { Id = "pirates_10", Earned = s => s.State.pirates >= 10 },
            new Mark { Id = "pirates_50", Earned = s => s.State.pirates >= 50 },
            new Mark { Id = "pirates_200", Earned = s => s.State.pirates >= 200 },
            new Mark { Id = "first_voyage", Earned = s => IslesReached(s) >= 1 },
            new Mark { Id = "three_isles", Earned = s => IslesReached(s) >= 3 },
            new Mark { Id = "every_isle", Earned = s => Content.Islands.Count > 0 && Content.Islands.All(i => s.State.flags.Contains(Visited + i.Location)) },
            new Mark { Id = "companion", Earned = s => s.OwnedPets.Count >= 2 },
            new Mark { Id = "ten_builds", Earned = s => s.State.builds.Count(b => b.done) >= 10 },
            new Mark { Id = "hundred_foes", Earned = s => s.State.kills >= 100 },
        };

        // Arriving somewhere sets visited_<place> (Session.World); home doesn't count as a voyage.
        const string Visited = "visited_";
        static int IslesReached(Session s) { return s.State.flags.Count(f => f.StartsWith(Visited) && f != Visited + World.HomeId); }

        static bool _asked;
        static float _nextAt;
        static readonly Dictionary<string, long> _sentScores = new Dictionary<string, long>();
        static HashSet<string> _posted;
        static string _postedFor;       // the Game Center player the set belongs to
        static int _era;                // bumped by Forget: answers from before it are dropped

        // Play Games' ids for the same boards and feats (created to match Game Center; docs/play/games.json).
        static readonly Dictionary<string, string> PlayBoards = new Dictionary<string, string>
        {
            { "level", "CgkI5tn2z9QcEAIQAQ" },
            { "pirates", "CgkI5tn2z9QcEAIQAg" },
            { "isles", "CgkI5tn2z9QcEAIQAw" }
        };
        static readonly Dictionary<string, string> PlayFeats = new Dictionary<string, string>
        {
            { "first_shelter", "CgkI5tn2z9QcEAIQBA" },
            { "level_5", "CgkI5tn2z9QcEAIQBQ" },
            { "level_10", "CgkI5tn2z9QcEAIQBg" },
            { "level_20", "CgkI5tn2z9QcEAIQBw" },
            { "level_30", "CgkI5tn2z9QcEAIQCA" },
            { "pirates_10", "CgkI5tn2z9QcEAIQCQ" },
            { "pirates_50", "CgkI5tn2z9QcEAIQCg" },
            { "pirates_200", "CgkI5tn2z9QcEAIQCw" },
            { "first_voyage", "CgkI5tn2z9QcEAIQDA" },
            { "three_isles", "CgkI5tn2z9QcEAIQDQ" },
            { "every_isle", "CgkI5tn2z9QcEAIQDg" },
            { "companion", "CgkI5tn2z9QcEAIQDw" },
            { "ten_builds", "CgkI5tn2z9QcEAIQEA" },
            { "hundred_foes", "CgkI5tn2z9QcEAIQEQ" }
        };

        static bool Here { get { return Application.platform == RuntimePlatform.IPhonePlayer; } }
        static bool OnPlay { get { return PlayCloud.Supported; } }
        // On Android only with Play's id for the player: the sent-feats record is kept per player.
        public static bool SignedIn { get { return Here ? Social.localUser.authenticated : OnPlay && PlayCloud.SignedIn && !PlayCloud.Checking && PlayCloud.PlayerId.Length > 0; } }
        static string PlayerKey { get { return Here ? Social.localUser.id : "play:" + PlayCloud.PlayerId; } }

        // Requests out to Play Games, by the ticket each was sent with: what to do with the answer, which board or feat
        // it is for (one at a time each), and when it went (no answer within PlayWait counts as a failure).
        sealed class Waiting { public System.Action<bool> Done; public string Key; public float At; }
        static readonly Dictionary<string, Waiting> _playWaiting = new Dictionary<string, Waiting>();
        const float PlayWait = 30f;
        static int _ticket;
        static bool _playHooked;
        static string _playFor;         // the Play player the sent-scores cache belongs to

        static void HookPlay()
        {
            if (_playHooked || !OnPlay) return;
            _playHooked = true;
            PlayCloud.Posted += (ticket, ok) =>
            {
                Waiting w;
                if (_playWaiting.TryGetValue(ticket, out w)) { _playWaiting.Remove(ticket); w.Done(ok); }
            };
            PlayCloud.Changed += () =>
            {
                string now = PlayCloud.SignedIn ? PlayCloud.PlayerId : "";
                if (now != _playFor) { _playFor = now; _sentScores.Clear(); DropWaiting(); }
                if (PlayCloud.SignedIn) _nextAt = 0;
            };
        }

        static bool Busy(string key) { foreach (var w in _playWaiting.Values) if (w.Key == key) return true; return false; }

        // Fails every request still out (account switch, Forget): their answers, if they come, find nothing waiting.
        static void DropWaiting()
        {
            var all = new List<Waiting>(_playWaiting.Values);
            _playWaiting.Clear();
            foreach (var w in all) w.Done(false);
        }

        static void ExpireWaiting()
        {
            List<string> old = null;
            foreach (var kv in _playWaiting) if (Time.unscaledTime - kv.Value.At > PlayWait) (old ?? (old = new List<string>())).Add(kv.Key);
            if (old == null) return;
            foreach (var t in old) { var w = _playWaiting[t]; _playWaiting.Remove(t); w.Done(false); }
        }

        static bool SendPlay(string key, System.Action<bool> done, System.Func<string, bool> send)
        {
            if (Busy(key)) return false;
            string ticket = (++_ticket).ToString();
            _playWaiting[ticket] = new Waiting { Done = done, Key = key, At = Time.unscaledTime };
            if (send(ticket)) return true;
            _playWaiting.Remove(ticket);
            return false;
        }

        // Returns false when nothing went out (the caller then doesn't count it as sent).
        static bool ReportFeat(string id, System.Action<bool> done)
        {
            if (Here) { Social.ReportProgress(Feat + id, 100.0, done); return true; }
            string play;
            return PlayFeats.TryGetValue(id, out play) && SendPlay("feat:" + id, done, t => PlayCloud.Unlock(play, t));
        }

        static bool ReportScore(string board, long value, System.Action<bool> done)
        {
            if (Here) { Social.ReportScore(value, Board + board, done); return true; }
            string play;
            return PlayBoards.TryGetValue(board, out play) && SendPlay("board:" + board, done, t => PlayCloud.PostScore(play, value, t));
        }

        public static void Start()
        {
            HookPlay();
            if (!Here || _asked) return;
            _asked = true;
            Social.localUser.Authenticate(ok => { _nextAt = 0; });
        }

        public static void Update()
        {
            if (OnPlay) ExpireWaiting();
            if (!SignedIn || Time.unscaledTime < _nextAt) return;
            _nextAt = Time.unscaledTime + 60f;
            Post();
        }

        /// <summary>Scores and feats that changed since the last post (also called when the game goes to the background).</summary>
        public static void Post()
        {
            if (!SignedIn || G.Session == null) return;
            var s = G.Session;
            Score("level", s.State.level);
            Score("pirates", s.State.pirates);
            Score("isles", IslesReached(s));
            // Remembered per Game Center player (by a hash of Apple's id for them), so another player on this device
            // still gets their own feats sent.
            string who = PostedPref + "." + Hash(PlayerKey);
            if (_posted == null || _postedFor != who)
            {
                _posted = new HashSet<string>(PlayerPrefs.GetString(who, "").Split(',').Where(x => x.Length > 0));
                _postedFor = who;
            }
            var posted = _posted;
            int era = _era;
            foreach (var m in Marks)
            {
                if (posted.Contains(m.Id) || !m.Earned(s)) continue;
                string id = m.Id;
                ReportFeat(id, ok =>
                {
                    if (!ok || era != _era || posted != _posted || posted.Contains(id)) return;
                    posted.Add(id);
                    PlayerPrefs.SetString(who, string.Join(",", posted));
                    PlayerPrefs.Save();
                });
            }
        }

        static void Score(string board, long value)
        {
            long sent;
            if (value <= 0 || (_sentScores.TryGetValue(board, out sent) && sent == value)) return;
            _sentScores[board] = value;
            if (!ReportScore(board, value, ok => { long had; if (!ok && _sentScores.TryGetValue(board, out had) && had == value) _sentScores.Remove(board); }))
                _sentScores.Remove(board);
        }

        /// <summary>Settings > Game Center (Apple's own boards and feats, or its sign-in if the player isn't in yet), or on
        /// Android Play Games' achievements screen.</summary>
        public static void Open()
        {
            if (OnPlay) { if (PlayCloud.SignedIn) { Post(); PlayCloud.ShowFeats(); } return; }
            if (!Here) return;
            if (SignedIn) { Post(); Social.ShowAchievementsUI(); }
            else Social.localUser.Authenticate(ok => { if (ok) { Post(); Social.ShowAchievementsUI(); } });
        }

        /// <summary>Delete account: forget which feats were sent (Game Center keeps its own record under the player's name).</summary>
        public static void Forget() { _era++; _posted = null; _postedFor = null; _sentScores.Clear(); DropWaiting(); }

        static string Hash(string id)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return System.BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(id ?? ""))).Replace("-", "").Substring(0, 16);
        }
    }
}
