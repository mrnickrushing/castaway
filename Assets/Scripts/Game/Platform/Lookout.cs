using System.Collections.Generic;
using System.Linq;
using LastTide.Core;
using UnityEngine;

namespace LastTide.Game
{
    /// <summary>
    /// Game Center on iPhone and iPad: the castaway's standing on three boards (survivor level, pirates driven off,
    /// islands reached) and fourteen feats. Signs in quietly after launch (Apple shows its own banner), then posts what
    /// changed every minute and when the game goes to the background. Feats already posted are remembered on the device
    /// so each is sent once. The ids match docs/appstore/gamecenter.json. Elsewhere it does nothing.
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

        static bool Here { get { return Application.platform == RuntimePlatform.IPhonePlayer; } }
        public static bool SignedIn { get { return Here && Social.localUser.authenticated; } }

        public static void Start()
        {
            if (!Here || _asked) return;
            _asked = true;
            Social.localUser.Authenticate(ok => { _nextAt = 0; });
        }

        public static void Update()
        {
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
            string who = PostedPref + "." + Hash(Social.localUser.id);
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
                Social.ReportProgress(Feat + id, 100.0, ok =>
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
            Social.ReportScore(value, Board + board, ok => { if (!ok) _sentScores.Remove(board); });
        }

        /// <summary>Settings > Game Center: Apple's own boards and feats, or its sign-in if the player isn't in yet.</summary>
        public static void Open()
        {
            if (!Here) return;
            if (SignedIn) { Post(); Social.ShowAchievementsUI(); }
            else Social.localUser.Authenticate(ok => { if (ok) { Post(); Social.ShowAchievementsUI(); } });
        }

        /// <summary>Delete account: forget which feats were sent (Game Center keeps its own record under the player's name).</summary>
        public static void Forget() { _era++; _posted = null; _postedFor = null; _sentScores.Clear(); }

        static string Hash(string id)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return System.BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(id ?? ""))).Replace("-", "").Substring(0, 16);
        }
    }
}
