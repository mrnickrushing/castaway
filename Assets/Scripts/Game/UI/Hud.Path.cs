using System.Linq;
using LastTide.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LastTide.Game
{
    /// <summary>
    /// The Survivor's Path: the story's chapters as cards, each with its steps and their rewards. Finished steps pay
    /// on the free track, and on the golden Ultra track for owners of the Ultra pass. Take them one by one or all at once.
    /// </summary>
    public sealed partial class Hud
    {
        RectTransform _path, _pathBody;
        bool _pathOpen;
        int _pathChapter = -1, _pathShown = -1;
        float _pathScroll;
        float _tile = 92;
        static readonly string[] ChapterArt = { "home", "shore", "pier", "cave", "pirates", "keyart" };

        void BuildPath()
        {
            _path = UIKit.Img("Path", _root, null, new Color(0.36f, 0.38f, 0.33f, 1f)).rectTransform;
            UIKit.Sheet(_path);
            _path.Fill();
            _path.GetComponent<Image>().raycastTarget = true;
            UIKit.Title(_path, "SURVIVOR'S PATH", 90);
            _pathBody = UIKit.Rect("Body", _path);
            _pathBody.anchorMin = Vector2.zero; _pathBody.anchorMax = Vector2.one; _pathBody.offsetMin = new Vector2(90, 30); _pathBody.offsetMax = new Vector2(-240, -120);
            var x = UIKit.Button("Close", _path, "X", new Color(0, 0, 0, 0), () => { _pathOpen = false; _dirty = true; }, 80);
            ((RectTransform)x.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-70, -20), new Vector2(120, 120));
            _path.gameObject.SetActive(false);
        }

        static bool RewardDue(Quest q) { var s = G.Session; return !s.Claimed(q) || (s.Ultra && !s.ClaimedUltra(q)); }

        public void OpenPath()
        {
            _pathOpen = true;
            _pathShown = -1;
            var s = G.Session;
            // Open on the earliest chapter with something to claim, else the current one.
            int first = -1;
            for (int i = 0; i < s.State.quest && first < 0; i++) if (RewardDue(Quests.All[i])) first = i;
            _pathChapter = Story.Chapters.IndexOf(Story.ChapterOf(first >= 0 ? first : s.State.quest));
            Sfx.Play("click");
            RefreshPath();
        }

        void RefreshPath()
        {
            _path.gameObject.SetActive(_pathOpen);
            if (!_pathOpen) return;
            var s = G.Session;
            Clear(_pathBody);
            _pathBody.offsetMin = new Vector2(Mathf.Max(90, EdgeLeft + 45), 30);   // the arrow to the chapter before stands left of the card
            // The card and the rows need 1700 across: on a narrower canvas (16:9 phones, iPads) shrink the whole body
            // from its top-left corner rather than let the CLAIM column run under CLOSE.
            FitWidth(_pathBody, 1700);
            var ch = Story.Chapters[_pathChapter];
            int start = Quests.All.FindIndex(q => q.Id == ch.FirstQuest);
            int end = _pathChapter + 1 < Story.Chapters.Count ? Quests.All.FindIndex(q => q.Id == Story.Chapters[_pathChapter + 1].FirstQuest) : Quests.All.Count;

            // The chapter card.
            var card = UIKit.Card("Card", _pathBody, Color.white).rectTransform;
            card.Place(new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(560, 760));
            var art = UIKit.Img("Art", card, UIKit.Place(ChapterArt[_pathChapter % ChapterArt.Length]), Color.white);
            art.preserveAspect = false;
            art.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(560, 400));
            var title = UIKit.Label("Title", card, (_pathChapter + 1) + ". " + ch.Title.ToUpper(), 44, Color.white, TextAnchor.UpperLeft, false);
            title.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(26, -420), new Vector2(520, 60));
            var sum = UIKit.Label("Summary", card, s.State.quest >= start ? ch.Summary : "Keep surviving to open this chapter.", 28, new Color(1, 1, 1, 0.75f), TextAnchor.UpperLeft, false);
            sum.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(26, -490), new Vector2(510, 220));
            foreach (int dir in new[] { -1, 1 })
            {
                int to = _pathChapter + dir;
                if (to < 0 || to >= Story.Chapters.Count) continue;
                var a = UIKit.Button("Arrow", _pathBody, dir < 0 ? "<" : ">", new Color(0, 0, 0, 0.3f), () => { _pathChapter = to; RefreshPath(); }, 70);
                ((RectTransform)a.transform).Place(new Vector2(0, 1), new Vector2(0.5f, 0.5f), new Vector2(dir < 0 ? -40 : 600, -380), new Vector2(70, 140));
            }

            // The steps and their rewards, rows large enough to tap; a long chapter scrolls.
            // Column heads first: which rewards are free and which are the Ultra pass's.
            const float head = 46, freeX = -590, ultraX = -440;
            float y = head, rowH = Mathf.Clamp((_pathBody.rect.height - 110 - head) / Mathf.Max(1, end - start), 92, 120), tile = 72;   // two Ultra chips end where CLAIM begins
            // A phone's wide canvas has room to spare: give it to the step names (rewards stay on the right) so the
            // larger type keeps each step on one line.
            float rowW = 1060 + (UIKit.Phone ? Mathf.Max(0, _pathBody.rect.width - 1700) : 0);
            _tile = tile;
            foreach (var (label, at, col) in new[] { ("FREE", freeX, new Color(0.55f, 0.9f, 0.45f)), ("ULTRA", ultraX, new Color(1f, 0.8f, 0.3f)) })
            {
                var h = UIKit.Label("Head", _pathBody, label, 26, col, TextAnchor.LowerLeft, false);
                h.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(640 + rowW + at + 4, -2), new Vector2(200, head - 8));
            }
            var view = UIKit.Rect("Steps", _pathBody).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(640, -head), new Vector2(rowW, _pathBody.rect.height - 110 - head));
            var page = UIKit.Scroller(view);
            UIKit.ScrollHeight(page, (end - start) * rowH);
            // Open on the first step with something to claim, else the one being done; then stay where it was left.
            if (_pathShown != _pathChapter)
            {
                _pathShown = _pathChapter;
                int at = Quests.All.FindIndex(start, end - start, q => { int k = Quests.All.IndexOf(q); return k >= s.State.quest || RewardDue(q); });
                _pathScroll = Mathf.Max(0, at - start - 1) * rowH;
            }
            page.anchoredPosition = new Vector2(0, Mathf.Clamp(_pathScroll, 0, page.sizeDelta.y - view.rect.height));
            view.GetComponent<ScrollRect>().onValueChanged.AddListener(_ => _pathScroll = page.anchoredPosition.y);
            y = 0;
            for (int i = start; i < end; i++)
            {
                var q = Quests.All[i];
                bool done = s.Completed(i), now = i == s.State.quest;
                var row = UIKit.Card("Step", page, now ? new Color(1.5f, 1.35f, 1f) : Color.white).rectTransform;
                row.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -y), new Vector2(rowW, rowH - 8));
                var t = UIKit.Label("T", row, (i - start + 1) + ". " + q.Text, 30, done ? new Color(0.55f, 0.9f, 0.45f) : now ? Color.white : new Color(1, 1, 1, 0.45f), TextAnchor.MiddleLeft, false);
                t.rectTransform.Fill(); t.rectTransform.offsetMin = new Vector2(20, 0); t.rectTransform.offsetMax = new Vector2(-600, 0);
                float x = freeX;
                foreach (var r in q.Reward) { RewardTile(row, r, x, false, s.Claimed(q)); x += ChipWidth + 8; }
                x = ultraX;
                foreach (var r in q.Premium) { RewardTile(row, r, x, !s.Ultra, s.ClaimedUltra(q)); x += ChipWidth + 8; }
                bool waiting = done && RewardDue(q);
                if (waiting)
                {
                    int idx = i;
                    var b = UIKit.Button("Claim", row, "CLAIM", new Color(0.8f, 0.62f, 0.12f), () => { if (s.Claim(idx)) Sfx.Play("coin"); RefreshPath(); }, 28);
                    ((RectTransform)b.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(150, 70));
                }
                else if (done)
                {
                    var ok = UIKit.Label("OK", row, "DONE", 26, new Color(0.55f, 0.9f, 0.45f), TextAnchor.MiddleRight, false);
                    ok.rectTransform.Fill(); ok.rectTransform.offsetMax = new Vector2(-30, 0);
                }
                y += rowH;
            }

            int claim = s.Claimable;
            var all = UIKit.Button("All", _pathBody, "TAKE ALL (" + claim + ")", claim > 0 ? new Color(0.12f, 0.5f, 0.5f) : new Color(0.3f, 0.32f, 0.3f), () =>
            {
                if (s.ClaimAll() > 0) Sfx.Play("coin");
                RefreshPath();
            }, 38);
            ((RectTransform)all.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(120, 0), new Vector2(400, 90));
            if (!s.Ultra)
            {
                var ultra = UIKit.Button("Ultra", _pathBody, "BUY ULTRA  " + Store.PriceOf("lasttide.ultra"), new Color(0.8f, 0.62f, 0.12f), () =>
                    Store.Buy("lasttide.ultra", (ok, msg) => { if (ok) Sfx.Play("buy"); else if (!string.IsNullOrEmpty(msg)) Toast(msg); RefreshPath(); }), 34);
                ((RectTransform)ultra.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(560, 0), new Vector2(420, 90));
            }
        }

        /// <summary>A reward chip: the item's picture with its count beside it (not over it, where a phone's larger type hid the picture).</summary>
        float ChipWidth { get { return _tile + 58; } }

        void RewardTile(RectTransform row, ItemCount r, float x, bool locked, bool taken)
        {
            var tile = UIKit.Img("Reward", row, UIKit.Round, locked ? new Color(0.45f, 0.34f, 0.12f) : new Color(0.05f, 0.14f, 0.16f)).rectTransform;
            tile.Place(new Vector2(1, 0.5f), new Vector2(0, 0.5f), new Vector2(x, 0), new Vector2(ChipWidth, _tile));
            var pic = UIKit.Rect("Pic", tile);
            pic.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(_tile, _tile));
            UIKit.ItemIcon(pic, r.id, _tile * 0.84f);
            var n = UIKit.Label("N", tile, "x" + r.n, 26, locked ? new Color(1f, 0.9f, 0.6f) : Color.white, TextAnchor.MiddleLeft);
            n.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(_tile + 2, 0), new Vector2(54, _tile));
            if (locked) { var l = UIKit.Img("Lock", tile, UIKit.Symbol("lock"), new Color(1f, 0.85f, 0.4f)); l.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(2, -2), new Vector2(_tile * 0.4f, _tile * 0.4f)); } // top left, clear of the count
            if (taken) { var c = UIKit.Img("Taken", tile, null, new Color(0, 0, 0, 0.55f)); c.rectTransform.Fill(); var k = UIKit.Img("Tick", tile, UIKit.Symbol("check"), new Color(0.55f, 0.9f, 0.45f)); k.rectTransform.Fill(22); }
        }
    }
}
