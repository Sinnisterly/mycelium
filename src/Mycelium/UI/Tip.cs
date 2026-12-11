using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mycelium
{
    // The hover card, styled like the game's own: title, kind, text, and the mouse hints at the bottom.
    // It opens just under the row, or above it when there is no room below.
    internal static class Tip
    {
        private static RectTransform card;
        private static TextMeshProUGUI title, kind, body;

        public static void Build(RectTransform parent)
        {
            card = Ui.Box(parent, "Tip");
            var bg = card.gameObject.AddComponent<Image>();
            bg.color = Theme.Field;
            bg.raycastTarget = false;
            title = Ui.Text(card, "", 22, Theme.Text, TextAlignmentOptions.Center, bold: true);
            Ui.Place(title.rectTransform, 14, 10, 412, 28);
            kind = Ui.Text(card, "", 14, Theme.TextDim, TextAlignmentOptions.Center);
            Ui.Place(kind.rectTransform, 14, 38, 412, 20);
            body = Ui.Text(card, "", 17, Theme.Text, TextAlignmentOptions.Top);
            body.lineSpacing = 12f;
            body.textWrappingMode = TextWrappingModes.Normal;
            body.overflowMode = TextOverflowModes.Overflow;
            body.characterSpacing = 4f;
            Ui.Place(body.rectTransform, 16, 64, 408, 10);
            var bar = Ui.Box(card, "Bar");
            var barBg = bar.gameObject.AddComponent<Image>();
            barBg.color = new Color(0.165f, 0.157f, 0.173f);
            barBg.raycastTarget = false;
            var left = Ui.Text(bar, L.T("ui.tipChange"), 16, Theme.Text, bold: true);
            Ui.Stretch(left.rectTransform, 14, 0, 0, 0);
            var right = Ui.Text(bar, L.T("ui.tipBind"), 16, Theme.Text, TextAlignmentOptions.Right, bold: true);
            Ui.Stretch(right.rectTransform, 0, 0, 14, 0);
            bar.anchorMin = new Vector2(0, 0);
            bar.anchorMax = new Vector2(1, 0);
            bar.pivot = new Vector2(0.5f, 0);
            bar.anchoredPosition = new Vector2(0, 2);
            bar.sizeDelta = new Vector2(-4, 34);
            var barTop = Ui.Child<Image>(bar, "Top");
            barTop.color = Ui.Hex(0x333333);
            barTop.raycastTarget = false;
            barTop.rectTransform.anchorMin = new Vector2(0, 1);
            barTop.rectTransform.anchorMax = new Vector2(1, 1);
            barTop.rectTransform.pivot = new Vector2(0.5f, 1);
            barTop.rectTransform.sizeDelta = new Vector2(0, 2);
            var barMid = Ui.Child<Image>(bar, "Divider");
            barMid.color = Ui.Hex(0x111111);
            barMid.raycastTarget = false;
            barMid.rectTransform.anchorMin = new Vector2(0.5f, 0);
            barMid.rectTransform.anchorMax = new Vector2(0.5f, 1);
            barMid.rectTransform.sizeDelta = new Vector2(2, 0);
            // The outline goes last so it draws over the bar's edges.
            Ui.Frame(card, Theme.Text);
            card.gameObject.SetActive(false);
        }

        public static void Show(RectTransform row, string name, string kindText, bool shared, string text, string blocked)
        {
            if (card == null) return;
            title.text = name.ToUpperInvariant();
            kind.text = kindText + (shared ? "  ·  " + L.T("ui.shared") : "");
            if (text == null || text.StartsWith("f.")) text = "";
            if (blocked != null) text = (text.Length > 0 ? text + "\n\n" : "") + "<color=#8c8590>" + blocked + "</color>";
            body.text = text;
            float bodyH = Mathf.Max(24, body.GetPreferredValues(text, 408, 0).y);
            body.rectTransform.sizeDelta = new Vector2(408, bodyH);
            float h = 64 + bodyH + 14 + 36;

            // Row corners in the menu's 1920x1080 space, whose center is 0,0.
            var parent = (RectTransform)card.parent;
            var corners = new Vector3[4];
            row.GetWorldCorners(corners);
            float bottom = parent.InverseTransformPoint(corners[0]).y;
            float top = parent.InverseTransformPoint(corners[1]).y;
            float y = 540 - bottom + 4;
            if (y + h > 1060) y = 540 - top - h - 4;
            Ui.Place(card, 775, y, 440, h);
            card.gameObject.SetActive(true);
            card.SetAsLastSibling();
        }

        public static void Hide()
        {
            if (card != null) card.gameObject.SetActive(false);
        }
    }
}
