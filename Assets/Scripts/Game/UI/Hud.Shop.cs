using LastTide.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LastTide.Game
{
    /// <summary>
    /// The shop: doubloon packs and one-time products for real money (App Store, via the store service), a link to the
    /// trading post (packs for doubloons), and Restore Purchases. Also the small confirm dialog used for doubloon spends.
    /// </summary>
    public sealed partial class Hud
    {
        RectTransform _shop, _shopGrid;
        bool _shopOpen;

        void BuildShop()
        {
            _shop = UIKit.Img("Shop", _root, null, new Color(0.1f, 0.13f, 0.13f, 1f)).rectTransform;
            UIKit.Sheet(_shop);
            _shop.Fill();
            _shop.GetComponent<Image>().raycastTarget = true;
            UIKit.Title(_shop, "SHOP");
            var x = UIKit.Button("Close", _shop, "X", new Color(0, 0, 0, 0), () => { _shopOpen = false; _dirty = true; }, 80);
            ((RectTransform)x.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-60, -30), new Vector2(120, 120));
            _shopGrid = UIKit.Rect("Grid", _shop).Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -10), new Vector2(1560, 760));
            var trade = UIKit.Button("Trading post", _shop, "TRADING POST (DOUBLOONS)", new Color(0.25f, 0.45f, 0.45f), () => { _shopOpen = false; OpenOffers(); }, 30);
            ((RectTransform)trade.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-260, 38), new Vector2(480, 80));
            var restore = UIKit.Button("Restore", _shop, "RESTORE PURCHASES", new Color(0.3f, 0.3f, 0.32f), RestorePurchases, 30);
            ((RectTransform)restore.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(260, 38), new Vector2(420, 80));
            _shop.gameObject.SetActive(false);
        }

        public void OpenShop()
        {
            _shopOpen = true;
            _dirty = true;   // hides the panel it was opened from
            _offersOpen = false;
            Sfx.Play("click");
            Telemetry.Record("Shop.opened");
            RefreshShop();
        }

        void RefreshShop()
        {
            _shop.gameObject.SetActive(_shopOpen);
            if (!_shopOpen) return;
            Clear(_shopGrid);
            var s = G.Session;
            var items = Catalog.Products;
            // Two rows: three cards a row, four when there are more than six products.
            int cols = items.Count > 6 ? 4 : 3;
            // As wide as the screen allows: the cards stop short of CLOSE.
            float wide = Mathf.Min(1960, _root.rect.width - 330), tall = Mathf.Min(520, (_root.rect.height - 262) / 2);
            _shopGrid.sizeDelta = new Vector2(wide, tall * 2);
            float step = wide / cols, cw = step - 20, ch = tall - 18, picH = ch - 224;
            for (int i = 0; i < items.Count; i++)
            {
                var p = items[i];
                int c = i % cols, r = i / cols;
                int inRow = Mathf.Min(cols, items.Count - r * cols);
                float x0 = (cols - inRow) * step / 2; // centre a short last row
                var card = UIKit.Card("Card", _shopGrid, Color.white).rectTransform;
                card.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(x0 + c * step, -r * tall), new Vector2(cw, ch));
                var art = UIKit.Rect("Art", card).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -8), new Vector2(cw - 16, picH));
                art.gameObject.AddComponent<RectMask2D>();
                var place = UIKit.Place(p.Art);
                // Larger than its window: the pictures have a white border.
                if (place != null) { var im = UIKit.Img("Pic", art, place, Color.white); im.rectTransform.Place(new Vector2(0.5f, 0.6f), new Vector2(0.5f, 0.6f), Vector2.zero, new Vector2(cw + 14, (cw + 14) * place.rect.height / place.rect.width)); }
                else if (p.Art == "pack") { var im = UIKit.Img("Pic", art, UIKit.Symbol("pack"), Tropic.Pack); im.preserveAspect = true; im.rectTransform.Fill(10); }
                else
                {
                    // A heap of coins: more coins for a bigger pack.
                    int heap = p.Coins >= 1000 ? 5 : p.Coins >= 500 ? 3 : 1;
                    float coin = Mathf.Min(picH * 0.8f, cw - 24 - (heap - 1) * 54);
                    for (int k = 0; k < heap; k++)
                    {
                        var cn = UIKit.Rect("Coin", art).Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2((k - (heap - 1) / 2f) * 54, (k % 2) * 20 - 6), new Vector2(coin, coin));
                        UIKit.ItemIcon(cn, "doubloon", coin);
                    }
                }
                if (p.Best)
                {
                    var rib = UIKit.Img("Best", card, UIKit.Round, UIKit.Amber);
                    rib.rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -12), new Vector2(170, 44));
                    var t = UIKit.Label("T", rib.transform, "BEST VALUE", 24, new Color(0.2f, 0.12f, 0.05f), TextAnchor.MiddleCenter); t.rectTransform.Fill();
                }
                var name = UIKit.Label("Name", card, p.Name, 36, Color.white, TextAnchor.UpperCenter);
                name.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -picH - 14), new Vector2(cw - 24, 46));
                name.resizeTextForBestFit = true; name.resizeTextMinSize = 24; name.resizeTextMaxSize = 36;
                var blurb = UIKit.Label("Blurb", card, p.Blurb, 24, new Color(1, 1, 1, 0.75f), TextAnchor.UpperCenter, false);
                blurb.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -picH - 60), new Vector2(cw - 28, 74));
                blurb.resizeTextForBestFit = true; blurb.resizeTextMinSize = 18; blurb.resizeTextMaxSize = 28; blurb.verticalOverflow = VerticalWrapMode.Truncate;
                bool owned = (!p.Consumable && s.Owns(p.Id)) || (p.Perk == "season" && s.SeasonPremium);
                string id = p.Id;
                var buy = UIKit.Button("Buy", card, owned ? "OWNED" : Store.PriceOf(p.Id), owned ? new Color(0.3f, 0.3f, 0.3f) : new Color(0.8f, 0.62f, 0.12f), () =>
                {
                    if (owned) return;
                    Store.Buy(id, (ok, msg) => { if (ok) Sfx.Play("buy"); else if (!string.IsNullOrEmpty(msg)) Toast(msg); _dirty = true; RefreshShop(); });
                }, 36);
                ((RectTransform)buy.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(cw - 28, 74));
            }
        }

        void RestorePurchases()
        {
            Telemetry.Record("Purchase.restorePressed");
            Store.Current.Restore(n =>
            {
                if (n < 0) Telemetry.Record("Purchase.restoreFailed");
                else Telemetry.Record("Purchase.restored", ("Purchase.count", n.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                Toast(n > 0 ? "Restored " + n + " purchase" + (n == 1 ? "" : "s") : n < 0 ? "Couldn't ask the shop just now. Try again when you're online." : "Nothing to restore");
                if (n > 0 && GameRoot.Instance != null) GameRoot.Instance.SaveSurely();      // what came back is kept at once, not at the next autosave
                _dirty = true;
                RefreshShop();
            });
        }

        // ------------------------------------------------------------------ confirm

        RectTransform _confirm;

        /// <summary>A small yes/no box ("Refill energy for 40 doubloons?").</summary>
        /// <summary>What happens when the open dialog goes without an answer: another dialog replaces it, or (when
        /// <see cref="_confirmBackCancels"/>) the back button. Null: nothing.</summary>
        System.Action _confirmGone;
        /// <summary>Back closes the dialog without an answer instead of pressing its No button (No does something).</summary>
        bool _confirmBackCancels;

        /// <param name="onDismiss">runs if the dialog is closed with neither button (replaced by another dialog, or Back
        /// when <paramref name="backCancels"/>).</param>
        /// <param name="backCancels">the No button is an action of its own (KEEP THIS ONE, GO ANYWAY), so the back button
        /// must not press it: it just closes the dialog.</param>
        public void Confirm(string title, string body, string yes, System.Action onYes, System.Action onNo = null, string noLabel = "NOT NOW",
            System.Action onDismiss = null, bool backCancels = false)
        {
            if (_confirm != null) { Destroy(_confirm.gameObject); _confirm = null; var gone = _confirmGone; _confirmGone = null; gone?.Invoke(); }
            _confirmGone = onDismiss;
            _confirmBackCancels = backCancels;
            _confirm = UIKit.Img("Confirm", _root, null, new Color(0, 0, 0, 0.8f)).rectTransform;
            _confirm.Fill();
            _confirm.GetComponent<Image>().raycastTarget = true;
            var box = UIKit.Img("Box", _confirm, UIKit.Round, UIKit.Panel).rectTransform;
            box.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(860, 420));
            var t = UIKit.Label("Title", box, title, 48, UIKit.Sand, TextAnchor.UpperCenter);
            t.rectTransform.Fill(); t.rectTransform.offsetMax = new Vector2(0, -30);
            var b = UIKit.Label("Body", box, body, 32, Color.white, TextAnchor.UpperCenter, false);
            b.rectTransform.Fill(); b.rectTransform.offsetMin = new Vector2(40, 0); b.rectTransform.offsetMax = new Vector2(-40, -110);
            // Taller for long messages (deleting the account), so the text never runs under the buttons.
            float textH = b.cachedTextGeneratorForLayout.GetPreferredHeight(body, b.GetGenerationSettings(new Vector2(780, 0))) / b.pixelsPerUnit;
            box.sizeDelta = new Vector2(860, Mathf.Max(420, 110 + textH + 150));
            if (noLabel != null)   // null: just the one button (an information box)
            {
                var no = UIKit.Button("No", box, noLabel, new Color(0.35f, 0.35f, 0.36f), () => { _confirmGone = null; Destroy(_confirm.gameObject); onNo?.Invoke(); }, 32);
                ((RectTransform)no.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-190, 34), new Vector2(330, 84));
            }
            bool harm = yes == "DELETE" || yes == "START OVER" || yes == "THROW AWAY" || yes == "REPLACE IT"; // can't be undone: red, not gold
            var ok = UIKit.Button("Yes", box, yes, harm ? new Color(0.72f, 0.2f, 0.16f) : new Color(0.8f, 0.62f, 0.12f), () => { _confirmGone = null; Destroy(_confirm.gameObject); onYes(); }, 32);
            ((RectTransform)ok.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(noLabel != null ? 190 : 0, 34), new Vector2(330, 84));
        }

        /// <summary>
        /// A doubloon purchase that an advert can pay for instead: the usual two buttons, and under them a free one
        /// while there are adverts left today and one is loaded. Nobody is ever shown an advert they didn't ask for.
        /// </summary>
        public void ConfirmOrWatch(string title, string body, string yes, System.Action onYes, AdReward reward, string adLabel)
        {
            var s = G.Session;
            bool ad = s.AdOffered(reward) && Ads.Ready;
            Confirm(title, body + (ad ? "\n\n<size=26><color=#B9C4C8>Or watch a short advert (" + s.AdsLeft + " left today).</color></size>" : ""), yes, onYes);
            if (!ad) return;
            Telemetry.Record("Ad.offered", ("Ad.reward", reward.ToString()));
            var box = (RectTransform)_confirm.Find("Box");
            box.sizeDelta += new Vector2(0, 100);
            foreach (RectTransform c in box) if (c.name == "No" || c.name == "Yes") c.anchoredPosition += new Vector2(0, 100);
            var watch = UIKit.Button("Ad", box, "FREE:  " + adLabel, new Color(0.16f, 0.5f, 0.3f), () => { _confirmGone = null; Destroy(_confirm.gameObject); Ads.Watch(reward); }, 32);
            ((RectTransform)watch.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 34), new Vector2(710, 84));
        }

        /// <summary>Closes the open dialog without an answer (its <c>onDismiss</c> runs).</summary>
        public void DismissConfirm()
        {
            if (_confirm == null) return;
            Destroy(_confirm.gameObject); _confirm = null;
            var gone = _confirmGone; _confirmGone = null; gone?.Invoke();
        }

        /// <summary>What a supply crate or gold chest can hold, and how likely each thing is.</summary>
        public void ShowOdds(params string[] ids)
        {
            Sfx.Play("click");
            var lines = new System.Collections.Generic.List<string>();
            foreach (var id in ids) lines.Add(Season.OddsText(id));
            Confirm("WHAT'S INSIDE", string.Join("\n\n", lines), "OK", () => { }, null, null);
        }
    }
}
