using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LastTide.Game
{
    /// <summary>
    /// The first twenty minutes are about surviving: the season button, the trading post (gift), the shop's "+" and
    /// the map's RADIO / TRADE / SHOP wait until the castaway is settled (<see cref="Core.Session.Settled"/>), then
    /// appear with a word about where they are. The field buttons come one at a time too, each when the guide first has a use
    /// for it (<see cref="When"/>): half the players on phones used to leave a first screen of seventeen buttons before
    /// taking a step. A button that has shown stays.
    /// </summary>
    public sealed partial class Hud
    {
        readonly List<GameObject> _later = new List<GameObject>();
        int _settled = -1; // -1 not checked yet

        CanvasGroup _field;
        readonly List<(GameObject go, System.Func<bool> when)> _when = new List<(GameObject, System.Func<bool>)>();
        float _whenT;

        /// <summary>Shows a field button from the moment it has a use.</summary>
        void When(Component c, System.Func<bool> use) { if (c == null) return; _when.Add((c.gameObject, use)); c.gameObject.SetActive(use()); }

        /// <summary>This game was already under way when it was opened: nothing is held back from someone who had it all before.</summary>
        bool _returning;

        void PaceButtons()
        {
            _returning = G.Session.Settled;
            RectTransform B(string name) { return _islandUi.Find(name) as RectTransform; }
            // Away from home the guide is behind them, whatever its step: everything the field needs is there.
            bool Past(string step) { return _returning || !G.Session.AtHome || QuestPast(step); }
            bool Fight() { return Past("workbench") || QuestIs("spear") && G.Session.WeaponId != null || (Player.Instance != null && Enemy.Nearest(Player.Instance.transform.position, 12f) != null); }
            When(_handBtn, () => Past("hatchet"));
            When(B("BAG"), () => Past("hatchet") || G.Session.State.backpack.Exists(x => !x.Empty));
            When(_mini, () => Past("campfire"));
            When(B("Help"), () => Past("campfire"));
            When(B("CRAFT"), () => Past("fiber"));
            When(_weaponSlot, Fight);
            When(_autoBtn, Fight);
            When(_targetBtn, () => Past("hunt"));
            When(_sneakBtn, () => Past("hunt"));
            When(B("PATH"), () => Past("shelter"));
            When(B("MAP"), () => Past("rain"));
            When(B("Coins"), () => Past("cook") || G.Session.State.coins > 0);
        }

        CanvasGroup _place; Text _placeName;

        /// <summary>The island's name across the arrival shot, gone as the view settles on the castaway.</summary>
        void PlaceName(float shown)
        {
            if (shown <= 0 || LoadingScreen.Active || StoryPlaying || Cinema.Playing) { if (_place != null) _place.alpha = 0; return; }
            if (_place == null)
            {
                var r = UIKit.Rect("Place name", _root).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 90), new Vector2(1500, 170));
                _place = r.gameObject.AddComponent<CanvasGroup>(); _place.blocksRaycasts = false; _place.alpha = 0;
                _placeName = UIKit.Outlined(UIKit.Label("Name", r, "", 104, new Color(1f, 0.95f, 0.84f), TextAnchor.MiddleCenter), 3f);
                _placeName.rectTransform.Fill();
                var line = UIKit.Img("Line", r, null, UIKit.Amber);
                line.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(320, 5));
            }
            _placeName.text = G.Session.Here.Name.ToUpper();
            _place.alpha = Mathf.MoveTowards(_place.alpha, Mathf.Clamp01(shown * 3f - 1.6f), Time.unscaledDeltaTime * 2.5f);
        }

        void UpdateButtons()
        {
            if ((_whenT -= Time.unscaledDeltaTime) > 0) return;
            _whenT = 0.4f;
            for (int i = _when.Count - 1; i >= 0; i--)
            {
                var (go, use) = _when[i];
                if (go == null) { _when.RemoveAt(i); continue; }
                if (!go.activeSelf && !use()) continue;
                if (!go.activeSelf) { go.SetActive(true); StartCoroutine(PopButton((RectTransform)go.transform)); }
                _when.RemoveAt(i);
            }
        }

        System.Collections.IEnumerator PopButton(RectTransform r)
        {
            var full = r.localScale;
            for (float t = 0; t < 1 && r != null; t += Time.unscaledDeltaTime / 0.35f) { r.localScale = full * PopIn(t); yield return null; }
            if (r != null) r.localScale = full;
        }

        void UpdatePacing()
        {
            UpdateButtons();
            // The opening view has the screen to itself.
            bool opening = CameraRig.Instance != null && CameraRig.Instance.OnVista;
            PlaceName(opening ? CameraRig.Instance.VistaShown : 0);
            _stickBase.localScale = opening ? Vector3.zero : Vector3.one;
            _field.blocksRaycasts = !opening;
            _field.alpha = opening ? 0 : Mathf.MoveTowards(_field.alpha, 1, Time.unscaledDeltaTime * 2);
            bool now = _returning || G.Session.Settled && QuestPast("cook");
            int v = now ? 1 : 0;
            if (v == _settled) return;
            if (_settled == 0 && now) Toast("Camp is settled: the season pass and the trading post are open (top right)");
            _settled = v;
            foreach (var g in _later) if (g != null) g.SetActive(now);
        }
    }
}
