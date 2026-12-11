using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mycelium
{
    // A big list for choices with many options. It covers the rows, has a search box, and shows each option
    // as a tile, with the game's icon when the choice has one. Clicking a tile picks it and closes the list.
    internal static class Picker
    {
        private const float X = 775, Y = 200, W = 1045, H = 800;

        private static RectTransform root, grid;
        private static TextMeshProUGUI title;
        private static TMP_InputField search;
        private static ScrollRect scroll;
        private static Range range;
        private static readonly List<(int value, string name, GameObject tile)> tiles = new List<(int, string, GameObject)>();

        public static bool Open => root != null && root.gameObject.activeSelf;

        // Choices with an icon, or more options than fit as arrows comfortably, open the list.
        public static bool Wants(Range r) => r.Icon != null || r.BigList || r.Max - r.Min >= 6;

        public static void Show(RectTransform content, Range r)
        {
            if (root == null) Build(content);
            range = r;
            title.text = r.Name.ToUpperInvariant();
            search.SetTextWithoutNotify("");
            Fill();
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            scroll.verticalNormalizedPosition = 1f;
        }

        public static void Hide()
        {
            if (root != null) root.gameObject.SetActive(false);
            range = null;
            if (MenuPanel.Typing) MenuPanel.TypingEnded();
        }

        // The menu was rebuilt, so the old list went with it.
        public static void Forget()
        {
            root = null;
            range = null;
            tiles.Clear();
        }

        private static void Build(RectTransform content)
        {
            root = Ui.Box(content, "Picker");
            Ui.Place(root, X, Y, W, H);
            var bg = Ui.Rect(root, new Color(0.06f, 0.055f, 0.065f, 0.98f), "Back", hits: true);
            Ui.Stretch(bg.rectTransform);
            Ui.Frame(root, Theme.Pink);

            title = Ui.Text(root, "", 26, Theme.Pink, bold: true);
            Ui.Place(title.rectTransform, 24, 18, 560, 40);

            var box = Ui.Box(root, "Search");
            Ui.Place(box, W - 24 - 60 - 16 - 360, 16, 360, 44);
            Ui.Frame(box, Theme.Line);
            search = Ui.Input(box, 18, Theme.Text, TextAlignmentOptions.Left);
            Ui.Stretch((RectTransform)search.transform, 4, 0, 4, 0);
            var hint = Ui.Text(search.textViewport, L.T("ui.search"), 18, Theme.TextDim);
            Ui.Stretch(hint.rectTransform);
            search.placeholder = hint;
            search.onSelect.AddListener(_ => MenuPanel.TypingStarted());
            search.onEndEdit.AddListener(_ => MenuPanel.TypingEnded());
            search.onValueChanged.AddListener(_ => Filter());

            var close = Ui.Box(root, "Close");
            Ui.Place(close, W - 24 - 60, 16, 60, 44);
            Ui.Frame(close, Theme.Pink);
            var x = Ui.Text(close, Glyphs.Cross, 22, Theme.Pink, TextAlignmentOptions.Center, bold: true);
            x.characterSpacing = 0;
            Ui.Stretch(x.rectTransform);
            Ui.On(Ui.HitArea(close)).Left = Hide;

            var view = Ui.Box(root, "View");
            Ui.Place(view, 20, 80, W - 40, H - 100);
            view.gameObject.AddComponent<RectMask2D>();
            var hit = view.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;
            grid = Ui.Box(view, "Grid");
            grid.anchorMin = new Vector2(0, 1);
            grid.anchorMax = new Vector2(1, 1);
            grid.pivot = new Vector2(0, 1);
            grid.offsetMin = grid.offsetMax = Vector2.zero;
            var layout = grid.gameObject.AddComponent<GridLayoutGroup>();
            layout.spacing = new Vector2(10, 10);
            layout.startCorner = GridLayoutGroup.Corner.UpperLeft;
            grid.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = grid;
            scroll.viewport = view;
        }

        private static void Fill()
        {
            foreach (var t in tiles) Object.Destroy(t.tile);
            tiles.Clear();
            bool icons = range.Icon != null;
            var layout = grid.GetComponent<GridLayoutGroup>();
            // With icons: 6 tiles a row. Without: 3 wide text tiles a row.
            layout.cellSize = icons ? new Vector2(155, 170) : new Vector2(325, 56);
            int now = Mathf.RoundToInt(range.SavedValue);
            for (int v = Mathf.RoundToInt(range.Min); v <= Mathf.RoundToInt(range.Max); v++)
            {
                string name = range.Format(v);
                tiles.Add((v, name, Tile(v, name, icons, v == now)));
            }
        }

        private static GameObject Tile(int v, string name, bool icons, bool current)
        {
            var tile = Ui.Box(grid, "Tile");
            var bg = Ui.Rect(tile, current ? Theme.Pink : new Color(1, 1, 1, 0.04f), "Bg", hits: true);
            var frame = Ui.Frame(tile, current ? Theme.Pink : Theme.LineFaint);
            Color textColor = current ? Theme.OnPink : Theme.Text;
            TextMeshProUGUI text;
            if (icons)
            {
                Sprite s = SafeIcon(v);
                var img = Ui.Child<Image>(tile, "Icon");
                img.raycastTarget = false;
                img.preserveAspect = true;
                Ui.Place(img.rectTransform, (155 - 88) / 2f, 12, 88, 88);
                if (s != null) { img.sprite = s; img.color = SafeTint(v); }
                else img.color = new Color(1, 1, 1, 0.08f);
                text = Ui.Text(tile, name, 14, textColor, TextAlignmentOptions.Top);
                text.characterSpacing = 2f;
                text.textWrappingMode = TextWrappingModes.Normal;
                Ui.Place(text.rectTransform, 6, 108, 143, 58);
            }
            else
            {
                text = Ui.Text(tile, name.ToUpperInvariant(), 17, textColor, TextAlignmentOptions.Left);
                Ui.Stretch(text.rectTransform, 14, 0, 10, 0);
            }
            var p = Ui.On(bg);
            p.Left = () =>
            {
                Range r = range;
                Hide();
                if (r != null) Tweaks.Set(r, v, true);
            };
            if (!current)
            {
                p.Enter = () => frame.Thicker(true);
                p.Exit = () => frame.Thicker(false);
            }
            return tile.gameObject;
        }

        private static Sprite SafeIcon(int v)
        {
            try { return range.Icon(v); }
            catch { return null; }
        }

        private static Color SafeTint(int v)
        {
            try { return range.IconTint != null ? range.IconTint(v) : Color.white; }
            catch { return Color.white; }
        }

        private static void Filter()
        {
            string q = (search.text ?? "").Trim();
            foreach (var (_, name, tile) in tiles)
                tile.SetActive(q.Length == 0 || name.IndexOf(q, System.StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }
}
