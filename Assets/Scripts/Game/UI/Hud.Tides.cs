using System.Collections.Generic;
using System.Linq;
using LastTide.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LastTide.Game
{
    /// <summary>
    /// The journal (island pages and feats, each paying doubloons once), the card for the day's bottle, and word of
    /// the weather and the week's tide. Rules: <c>Session.Tides</c>.
    /// </summary>
    public sealed partial class Hud
    {
        RectTransform _journal, _journalBody;
        bool _journalOpen, _journalFeats;
        Text _journalBadge;
        Sky _skyTold; bool _skyKnown;

        void BuildJournal()
        {
            _journal = UIKit.Img("Journal", _root, null, new Color(0.36f, 0.38f, 0.33f, 1f)).rectTransform;
            UIKit.Sheet(_journal);
            _journal.Fill();
            _journal.GetComponent<Image>().raycastTarget = true;
            var tab = UIKit.Img("Tab", _journal, null, new Color(0.15f, 0.5f, 0.5f)).rectTransform;
            tab.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(90, -20), new Vector2(460, 80));
            UIKit.Label("T", tab, "CASTAWAY'S JOURNAL", 40, Color.white, TextAnchor.MiddleCenter, false).rectTransform.Fill();
            _journalBody = UIKit.Rect("Body", _journal);
            _journalBody.anchorMin = Vector2.zero; _journalBody.anchorMax = Vector2.one; _journalBody.offsetMin = new Vector2(90, 30); _journalBody.offsetMax = new Vector2(-240, -120);
            var x = UIKit.Button("Close", _journal, "X", new Color(0, 0, 0, 0), () => { _journalOpen = false; _dirty = true; }, 80);
            ((RectTransform)x.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-70, -20), new Vector2(120, 120));
            _journal.gameObject.SetActive(false);
        }

        public void OpenJournal()
        {
            _journalOpen = true;
            _journalFeats = G.Session.PagesWaiting == 0 && G.Session.FeatsWaiting > 0;      // open where something waits
            Sfx.Play("click");
            RefreshJournal();
        }

        void RefreshJournalBadge()
        {
            if (_journalBadge == null) return;
            int n = G.Session.JournalWaiting;
            _journalBadge.transform.parent.gameObject.SetActive(n > 0);
            _journalBadge.text = n > 9 ? "9+" : n.ToString();
        }

        void RefreshJournal()
        {
            _journal.gameObject.SetActive(_journalOpen);
            RefreshJournalBadge();
            if (!_journalOpen) return;
            var s = G.Session;
            Clear(_journalBody);
            FitWidth(_journalBody, 1700);
            var gold = new Color(0.8f, 0.62f, 0.12f); var dim = new Color(1, 1, 1, 0.55f);

            // What the sky and the week are doing, and the two tabs.
            var tide = s.Tide;
            string now = "<color=#FFC24A>" + Session.SkySays(s.Sky) + "</color>" + (tide != null ? "\n<color=#FF8A70>" + tide.Name.ToUpper() + "</color>  " + tide.Blurb + "  (" + s.TideDaysLeft + (s.TideDaysLeft == 1 ? " day left)" : " days left)") : "");
            var head = UIKit.Label("Now", _journalBody, now, 26, Color.white, TextAnchor.UpperLeft, false); head.supportRichText = true;
            head.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(1180, 84));
            int pagesWait = s.PagesWaiting, featsWait = s.FeatsWaiting;
            foreach (bool feats in new[] { false, true })
            {
                bool on = feats == _journalFeats; int wait = feats ? featsWait : pagesWait;
                var b = UIKit.Button(feats ? "Feats" : "Pages", _journalBody, (feats ? "FEATS" : "ISLANDS") + (wait > 0 ? "  (" + wait + ")" : ""), on ? new Color(0.15f, 0.5f, 0.5f) : new Color(0.25f, 0.27f, 0.24f), () => { _journalFeats = feats; RefreshJournal(); }, 32);
                ((RectTransform)b.transform).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(feats ? 1460 : 1210, -4), new Vector2(240, 72));
            }

            const float top = -100;
            if (!_journalFeats)
            {
                int k = 0;
                foreach (var id in Session.Pages)
                {
                    var lines = s.Page(id); bool done = lines.All(l => l.Done), claimed = s.PageClaimed(id);
                    var card = UIKit.Img("Page", _journalBody, null, new Color(0.3f, 0.32f, 0.28f)).rectTransform;
                    card.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2((k % 4) * 430, top - (k / 4) * 350), new Vector2(410, 330));
                    bool known = id == Session.CompanyPage || s.Flag("visited_" + id);
                    string name = id == Session.CompanyPage ? "COMPANY" : known ? World.Location(id).Name.ToUpper() : "UNCHARTED";
                    var title = UIKit.Label("Title", card, name, 32, known ? UIKit.Sand : dim, TextAnchor.UpperLeft, true);
                    title.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -14), new Vector2(370, 44));
                    for (int i = 0; i < lines.Count; i++)
                    {
                        var l = UIKit.Label("Line", card, "<color=" + (lines[i].Done ? "#8FE3A8" : "#FFFFFF50") + ">•</color>  " + lines[i].Text, 22, lines[i].Done ? Color.white : dim, TextAnchor.UpperLeft, false);
                        l.supportRichText = true;
                        l.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -64 - i * 50), new Vector2(372, 50));
                    }
                    int coins = id == Session.CompanyPage ? Session.CompanyCoins : Session.PageCoins;
                    if (done && !claimed)
                    {
                        string page = id;
                        var c = UIKit.Button("Claim", card, "CLAIM " + coins, gold, () => { if (G.Session.ClaimPage(page)) { Sfx.Play("buy"); GameRoot.Instance.Save(); RefreshJournal(); } }, 28);
                        ((RectTransform)c.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(260, 56));
                    }
                    else
                    {
                        var foot = UIKit.Label("Foot", card, claimed ? "<color=#8FE3A8>PAGE COMPLETE</color>" : lines.Count(l => l.Done) + " / " + lines.Count + "   ·   " + coins + " doubloons", 22, dim, TextAnchor.LowerCenter, false);
                        foot.supportRichText = true; foot.rectTransform.Fill(); foot.rectTransform.offsetMin = new Vector2(0, 18);
                    }
                    k++;
                }
            }
            else
            {
                for (int k = 0; k < Tides.Feats.Count; k++)
                {
                    var f = Tides.Feats[k]; bool earned = f.Earned(s), claimed = s.FeatClaimed(f);
                    var row = UIKit.Img("Feat", _journalBody, null, new Color(0.3f, 0.32f, 0.28f)).rectTransform;
                    row.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2((k / 7) * 860, top - (k % 7) * 98), new Vector2(840, 88));
                    var name = UIKit.Label("Name", row, f.Name, 30, earned ? Color.white : dim, TextAnchor.MiddleLeft, false);
                    name.rectTransform.Fill(); name.rectTransform.offsetMin = new Vector2(24, 0); name.rectTransform.offsetMax = new Vector2(-300, 0);
                    if (earned && !claimed)
                    {
                        var feat = f;
                        var c = UIKit.Button("Claim", row, "CLAIM " + f.Coins, gold, () => { if (G.Session.ClaimFeat(feat)) { Sfx.Play("buy"); GameRoot.Instance.Save(); RefreshJournal(); } }, 28);
                        ((RectTransform)c.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-16, 0), new Vector2(250, 60));
                    }
                    else
                    {
                        var st = UIKit.Label("State", row, claimed ? "<color=#8FE3A8>DONE</color>" : f.Coins + " doubloons", 24, dim, TextAnchor.MiddleRight, false);
                        st.supportRichText = true; st.rectTransform.Fill(); st.rectTransform.offsetMax = new Vector2(-24, 0);
                    }
                }
            }
        }

        /// <summary>The day's bottle: its note, then what was in it.</summary>
        void ShowBottle(BottleFind f)
        {
            Sfx.Play("quest");
            ShowRewards("A MESSAGE IN A BOTTLE", f.Items);
            // The note itself, under what the bottle held.
            var note = UIKit.Label("Note", _rewardCard, f.Note, 26, UIKit.Sand, TextAnchor.MiddleCenter, false);
            note.fontStyle = FontStyle.Italic;
            note.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -150), new Vector2(1100, 70));
        }

        /// <summary>Says when the sky turns, and what rules the week, so neither is a surprise.</summary>
        void UpdateTides()
        {
            var s = G.Session;
            if (!s.Settled || LoadingScreen.Active || StoryPlaying) return;
            var sky = s.Sky;
            if (!_skyKnown) { _skyKnown = true; _skyTold = sky; if (sky != Sky.Fair) Toast(Session.SkySays(sky)); if (s.Tide != null) Toast(s.Tide.Name + " this week: see the journal"); return; }
            if (sky != _skyTold) { _skyTold = sky; Toast(Session.SkySays(sky)); }
        }
    }
}
