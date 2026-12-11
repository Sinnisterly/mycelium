using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace Mycelium
{
    // A small panel that lists the rows you pinned (middle click a row in the menu), with their value and key.
    // It only shows; it never takes the mouse. Move it with "Edit HUD layout".
    internal static class QuickPanel
    {
        private const float Width = 330f, RowH = 30f, Pad = 10f;

        private static Toggle shown;
        private static Hud.Panel panel;
        private static RectTransform list;
        private static readonly List<(TextMeshProUGUI name, TextMeshProUGUI value, TextMeshProUGUI key)> rows =
            new List<(TextMeshProUGUI, TextMeshProUGUI, TextMeshProUGUI)>();
        private static float nextCheck;
        private static int shownKey = int.MinValue;

        public static void Init()
        {
            shown = Tweaks.Toggle("quickPanel", null, null, own: true);
            Pages.Action("resetHud", null, Hud.ResetLayout, "ui.reset");
            Pages.Add("esp", "hud", "quickPanel", "editHud", "resetHud");
            Tweaks.Every("quickPanel", Tick);
        }

        private static void Tick()
        {
            List<Control> pins = Hotkeys.Pinned.ToList();
            bool want = shown.On && (pins.Count > 0 || Hud.Editing);
            if (panel == null)
            {
                if (!want && !Hud.Editing) return;
                Build();
            }
            panel.Wanted = shown.On && pins.Count > 0;
            if (!panel.Root.gameObject.activeInHierarchy || Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.15f;

            // A number made from what is shown, so text is only set when something changed.
            int key = 17;
            foreach (Control c in pins)
            {
                key = key * 31 + c.Name.GetHashCode();
                key = key * 31 + (c.Value?.Invoke() ?? "").GetHashCode();
                key = key * 31 + (c.Lit?.Invoke() == true ? 1 : 0);
                key = key * 31 + KeyText(c).GetHashCode();
            }
            if (key == shownKey) return;
            shownKey = key;
            Fill(pins);
        }

        private static string KeyText(Control c)
        {
            foreach (HotkeyAction k in c.Keys) if (k.Current.IsSet) return k.Current.ToString();
            return "";
        }

        private static void Build()
        {
            panel = Hud.AddPanel("quick", new Vector2(1920 - Width - 40, 300), new Vector2(Width, 60));
            var back = Ui.Rect(panel.Root, Theme.Panel, "Back");
            Ui.Stretch(back.rectTransform);
            back.transform.SetSiblingIndex(0);
            Ui.Frame(panel.Root, Theme.LineDim, 1f);
            var title = Ui.Text(panel.Root, L.T("ui.quickTitle"), 14, Theme.Pink, TextAlignmentOptions.Left, bold: true);
            title.characterSpacing = 6f;
            Ui.Place(title.rectTransform, Pad, 6, Width - Pad * 2, 20);
            list = Ui.Box(panel.Root, "Rows");
            Ui.Stretch(list, 0, 28, 0, 0);
        }

        private static void Fill(List<Control> pins)
        {
            while (rows.Count < pins.Count)
            {
                float y = rows.Count * RowH;
                var n = Ui.Text(list, "", 16, Theme.Text, TextAlignmentOptions.Left);
                var v = Ui.Text(list, "", 16, Theme.Text, TextAlignmentOptions.Right, bold: true);
                var k = Ui.Text(list, "", 13, Theme.TextDim, TextAlignmentOptions.Right);
                Ui.Place(n.rectTransform, Pad, y, Width - 170, RowH);
                Ui.Place(v.rectTransform, Width - 160, y, 90, RowH);
                Ui.Place(k.rectTransform, Width - 66, y, 56, RowH);
                rows.Add((n, v, k));
            }
            for (int i = 0; i < rows.Count; i++)
            {
                bool on = i < pins.Count;
                rows[i].name.gameObject.SetActive(on);
                rows[i].value.gameObject.SetActive(on);
                rows[i].key.gameObject.SetActive(on);
                if (!on) continue;
                Control c = pins[i];
                rows[i].name.text = c.Name.ToUpperInvariant();
                rows[i].value.text = (c.Value?.Invoke() ?? "").ToUpperInvariant();
                rows[i].value.color = c.Lit?.Invoke() == true ? Theme.Pink : Theme.TextDim;
                rows[i].key.text = KeyText(c);
            }
            panel.Root.sizeDelta = new Vector2(Width, 28 + Mathf.Max(1, pins.Count) * RowH + 8);
            Hud.Place(panel);
        }
    }
}
