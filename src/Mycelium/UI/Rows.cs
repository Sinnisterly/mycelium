using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mycelium
{
    // Builds one menu row: name, value box, control, key box.
    // Each row returns a sync action the menu runs every frame, so hotkeys and other changes show at once.
    internal static class Rows
    {
        public const float Height = 60f;

        // Row width is 1000. From the right: key box 92, gap 14, control 300, value 120, then the name.
        private const float KeyX = 908, ControlX = 594, ValueX = 474, ControlWidth = 300;

        public static Action Build(Transform list, string id, int index, out RectTransform row)
        {
            row = null;
            Toggle t = Tweaks.FindToggle(id);
            Range r = t == null ? Tweaks.FindRange(id) : null;
            ActionRow a = t == null && r == null ? Pages.FindAction(id) : null;
            if (t == null && r == null && a == null) { Log.Error("Rows", "Unknown row " + id); return null; }

            // Own options have no feature (null), so pick by which kind of row this is.
            string feature = t != null ? t.Feature : r != null ? r.Feature : a.Feature;
            bool shared = t != null ? t.Shared : r != null ? r.Shared : a.Shared;
            bool patch = t != null ? t.Patch : r != null ? r.Patch : a.Patch;
            string name = t != null ? t.Name : r != null ? r.Name : a.Name;

            var box = Ui.Box(list, "Row " + id);
            row = box;
            Ui.Size(box, -1, Height);

            // Name, then the PATCH and SHARED tags, then a reason line when the row can't be used.
            var label = Ui.Text(box, name.ToUpperInvariant(), 20, Theme.Text);
            var patchTag = Tag(box, "PATCH", Theme.Pink);
            var sharedTag = Tag(box, L.T("ui.shared"), Theme.Epic);
            var pinTag = Tag(box, L.T("ui.pinned"), Theme.Line);
            sharedTag.gameObject.SetActive(shared);
            var why = Ui.Text(box, "", 14, Theme.TextDim);
            why.characterSpacing = 4f;
            var hit = Ui.Box(box, "Name hover");
            Ui.Place(hit, 0, 0, ValueX - 10, Height);
            var hp = Ui.On(Ui.HitArea(hit));
            hp.Enter = () => Tip.Show(box, name, Kind(t, r), shared, L.T("f." + id + ".d"), Tweaks.Blocked(feature, shared));
            hp.Exit = Tip.Hide;
            // Middle click pins the row to the quick panel, or unpins it.
            hp.Middle = () =>
            {
                if (Hotkeys.Find(id) == null) return;
                bool now = !Hotkeys.IsPinned(id);
                if (!Hotkeys.SetPinned(id, now)) MenuPanel.Status(string.Format(L.T("ui.pinsFull"), Hotkeys.MaxPins));
                else MenuPanel.Status(L.T(now ? "ui.pinAdded" : "ui.pinRemoved"));
            };

            // The control, tilted a little on every other row like the game's hand-drawn boxes.
            var ctl = Ui.Box(box, "Control");
            Ui.Place(ctl, ControlX, 10, ControlWidth, 40);
            if (index % 2 == 0) Ui.Tilt(ctl, 0.25f);
            var ctlGroup = ctl.gameObject.AddComponent<CanvasGroup>();

            Action sync;
            if (t != null) sync = Switch(ctl, t);
            else if (r != null && r.Choice) sync = Choice(ctl, r);
            else if (r != null) sync = Slider(box, ctl, r);
            else if (a.GetText != null) sync = TextField(ctl, a);
            else sync = Button(ctl, a);

            Action key = KeyBox(box, id, r != null && !r.Choice);

            string shown = null;
            return () =>
            {
                string reason = Tweaks.Blocked(feature, shared);
                bool showPatch = patch && OwnOptions.PatchLabels.Saved;
                bool pinned = Hotkeys.IsPinned(id);
                string state = reason + "|" + showPatch + "|" + pinned;
                if (state != shown)
                {
                    shown = state;
                    bool off = reason != null;
                    label.color = off ? Theme.TextDim : Theme.Text;
                    ctlGroup.alpha = off ? 0.4f : 1f;
                    ctlGroup.blocksRaycasts = !off;
                    why.text = reason ?? "";
                    // With a reason line the two lines sit together in the middle of the row.
                    float y = off ? 8 : 16;
                    float w = Mathf.Min(label.preferredWidth, ValueX - 20);
                    Ui.Place(label.rectTransform, 0, y, w + 2, 28);
                    Ui.Place(why.rectTransform, 0, y + 28, ValueX - 10, 20);
                    float x = w + 12;
                    patchTag.gameObject.SetActive(showPatch);
                    if (showPatch) { Ui.Place(patchTag, x, y + 3, patchTag.sizeDelta.x, 22); x += patchTag.sizeDelta.x + 8; }
                    if (shared) { Ui.Place(sharedTag, x, y + 3, sharedTag.sizeDelta.x, 22); x += sharedTag.sizeDelta.x + 8; }
                    pinTag.gameObject.SetActive(pinned);
                    if (pinned) Ui.Place(pinTag, x, y + 3, pinTag.sizeDelta.x, 22);
                }
                sync?.Invoke();
                key();
            };
        }

        private static string Kind(Toggle t, Range r) =>
            L.T(t != null ? "ui.kindSwitch" : r == null ? "ui.kindAction" : r.Choice ? "ui.kindChoice" : "ui.kindSlider");

        // A small boxed word like SHARED, 1 px border.
        private static RectTransform Tag(RectTransform parent, string text, Color color)
        {
            var box = Ui.Box(parent, "Tag");
            var t = Ui.Text(box, text, 13, color, TextAlignmentOptions.Center);
            t.characterSpacing = 6f;
            t.overflowMode = TextOverflowModes.Overflow;
            Ui.Stretch(t.rectTransform);
            Ui.Frame(box, color, 1f);
            box.sizeDelta = new Vector2(t.preferredWidth + 14, 22);
            return box;
        }

        // Two states, half filled: X on the left when off, a check on the right when on.
        private static Action Switch(RectTransform ctl, Toggle t)
        {
            ctl.sizeDelta = new Vector2(130, 40);
            Ui.Frame(ctl, Theme.Pink);
            var fill = Ui.Child<Image>(ctl, "Half");
            fill.color = Theme.Pink;
            fill.raycastTarget = false;
            var glyph = Ui.Text(fill.transform, "", 24, Theme.OnPink, TextAlignmentOptions.Center, bold: true);
            glyph.characterSpacing = 0;
            Ui.Stretch(glyph.rectTransform);
            Ui.On(Ui.HitArea(ctl)).Left = () => Tweaks.Set(t, !t.Saved);
            bool? shown = null;
            return () =>
            {
                if (shown == t.Saved) return;
                shown = t.Saved;
                var rt = fill.rectTransform;
                rt.anchorMin = new Vector2(t.Saved ? 0.5f : 0f, 0f);
                rt.anchorMax = new Vector2(t.Saved ? 1f : 0.5f, 1f);
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                glyph.text = t.Saved ? Glyphs.Check : Glyphs.Cross;
            };
        }

        // The slider covers the usual range. The value box takes any number; past the slider,
        // the thumb sits at the end and shows + or -. The wheel steps it, Shift+wheel steps finer.
        private static Action Slider(RectTransform row, RectTransform ctl, Range r)
        {
            var field = NumberBox.Add(row,
                () => r.Format(r.SavedValue),
                () => r.SavedValue.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
                text =>
                {
                    if (!Numbers.TryRead(text, out double v)) return false;
                    Tweaks.Set(r, (float)v, true);
                    return true;
                });
            Ui.Place((RectTransform)field.transform, ValueX + 6, 12, 100, 36);

            Ui.Frame(ctl, Theme.Pink);
            var thumb = Ui.Child<Image>(ctl, "Thumb");
            thumb.color = Theme.Pink;
            thumb.raycastTarget = false;
            var mark = Ui.Text(thumb.transform, "", 24, Theme.OnPink, TextAlignmentOptions.Center, bold: true);
            mark.characterSpacing = 0;
            Ui.Stretch(mark.rectTransform);
            var p = Ui.On(Ui.HitArea(ctl));
            Action<Vector2> drag = screen =>
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(ctl, screen, null, out Vector2 local);
                float f = Mathf.Clamp01((local.x - ctl.rect.xMin) / ctl.rect.width);
                float v = r.Min + f * (r.Max - r.Min);
                v = Mathf.Round(v / r.Step) * r.Step;
                Tweaks.Set(r, v, false);
            };
            p.Down = drag;
            p.Drag = drag;
            p.Left = () => Tweaks.Set(r, r.SavedValue, true);   // release saves and says the value
            p.Wheel = dy =>
            {
                if (Tweaks.Blocked(r.Feature, r.Shared) != null) return;
                bool fine = UnityEngine.InputSystem.Keyboard.current?.shiftKey.isPressed == true;
                Tweaks.Nudge(r, dy > 0 ? 1 : -1, fine ? 0.1f : 1f);
            };

            float shownValue = float.NaN;
            return () =>
            {
                float v = r.SavedValue;
                if (v == shownValue) return;
                shownValue = v;
                float f = Mathf.Clamp01((v - r.Min) / (r.Max - r.Min));
                var rt = thumb.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0, 0.5f);
                rt.pivot = new Vector2(0, 0.5f);
                rt.sizeDelta = new Vector2(56, 32);
                rt.anchoredPosition = new Vector2(4 + f * 236, 0);
                mark.text = v > r.Max + 0.0001f ? "+" : v < r.Min - 0.0001f ? "-" : "";
                NumberBox.Show(field, r.Format(v));
            };
        }

        // Up to 3 options of 6 letters or less show as a segmented bar. Others use arrows.
        private static Action Choice(RectTransform ctl, Range r)
        {
            bool segments = r.Options.Length <= 3;
            for (int i = 0; i < r.Options.Length && segments; i++) if (r.Format(i).Length > 6) segments = false;
            Ui.Frame(ctl, Theme.Line);
            if (!segments) return Arrows(ctl, r);

            float w = (ControlWidth - 4) / r.Options.Length;
            var fills = new List<Image>();
            var texts = new List<TextMeshProUGUI>();
            for (int i = 0; i < r.Options.Length; i++)
            {
                int index = i;
                var seg = Ui.Box(ctl, "Option");
                Ui.Place(seg, 2 + i * w, 2, w, 36);
                var fill = Ui.Rect(seg, Theme.Pink);
                fills.Add(fill);
                if (i > 0)
                {
                    var line = Ui.Child<Image>(seg, "Divider");
                    line.color = Theme.LineDim;
                    line.raycastTarget = false;
                    Ui.Place(line.rectTransform, 0, 0, 2, 36);
                }
                var text = Ui.Text(seg, r.Format(i).ToUpperInvariant(), 16, Theme.Text, TextAlignmentOptions.Center);
                text.characterSpacing = 2f;
                Ui.Stretch(text.rectTransform);
                texts.Add(text);
                Ui.On(Ui.HitArea(seg)).Left = () => Tweaks.Set(r, index, true);
            }
            int shown = -1;
            return () =>
            {
                int v = Mathf.RoundToInt(r.SavedValue);
                if (v == shown) return;
                shown = v;
                for (int i = 0; i < fills.Count; i++)
                {
                    fills[i].enabled = i == v;
                    texts[i].color = i == v ? Theme.OnPink : Theme.Text;
                }
            };
        }

        private static Action Arrows(RectTransform ctl, Range r)
        {
            var left = Ui.Text(ctl, Glyphs.Left, 16, Theme.Text, TextAlignmentOptions.Left, bold: true);
            Ui.Stretch(left.rectTransform, 14, 0, 0, 0);
            var right = Ui.Text(ctl, Glyphs.Right, 16, Theme.Text, TextAlignmentOptions.Right, bold: true);
            Ui.Stretch(right.rectTransform, 0, 0, 14, 0);
            Image icon = null;
            if (r.Icon != null)
            {
                icon = Ui.Child<Image>(ctl, "Icon");
                icon.raycastTarget = false;
                icon.preserveAspect = true;
                Ui.Place(icon.rectTransform, 38, 4, 32, 32);
            }
            var value = Ui.Text(ctl, "", 19, Theme.Text, TextAlignmentOptions.Center, bold: true);
            Ui.Stretch(value.rectTransform, icon != null ? 74 : 40, 0, 40, 0);
            // The arrow ends step through. The middle opens the big list when the choice has one.
            Ui.On(Ui.HitArea(ctl)).Down = screen =>
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(ctl, screen, null, out Vector2 local);
                float x = local.x - ctl.rect.xMin;
                if (Picker.Wants(r) && x > 40 && x < ctl.rect.width - 40) { MenuPanel.ShowPicker(r); return; }
                Tweaks.Nudge(r, local.x < ctl.rect.center.x ? -1 : 1, 1f);
            };
            float shown = float.NaN;
            float shownMax = float.NaN;
            return () =>
            {
                if (r.SavedValue == shown && r.Max == shownMax) return;
                shown = r.SavedValue;
                shownMax = r.Max;
                value.text = r.Format(shown).ToUpperInvariant();
                if (icon == null) return;
                Sprite s = null;
                try { s = r.Icon(Mathf.RoundToInt(shown)); } catch { }
                icon.enabled = s != null;
                icon.sprite = s;
                Color tint = Color.white;
                try { if (r.IconTint != null) tint = r.IconTint(Mathf.RoundToInt(shown)); } catch { }
                icon.color = tint;
            };
        }

        // Click, type, Enter keeps it. Esc puts the old text back.
        private static Action TextField(RectTransform ctl, ActionRow a)
        {
            var frame = Ui.Frame(ctl, Theme.LineDim);
            TMP_InputField f = Ui.Input(ctl, 18, Theme.Text, TextAlignmentOptions.Left);
            Ui.Stretch((RectTransform)f.transform);
            f.characterLimit = 200;
            f.SetTextWithoutNotify(a.GetText());
            f.onSelect.AddListener(_ => { frame.Color = Theme.Pink; MenuPanel.TypingStarted(); });
            f.onEndEdit.AddListener(text =>
            {
                frame.Color = Theme.LineDim;
                if (!f.wasCanceled) a.SetText((text ?? "").Trim());
                f.SetTextWithoutNotify(a.GetText());
                MenuPanel.TypingEnded();
            });
            return () => { if (!f.isFocused && f.text != a.GetText()) f.SetTextWithoutNotify(a.GetText()); };
        }

        private static Action Button(RectTransform ctl, ActionRow a)
        {
            var hover = Ui.Rect(ctl, Theme.Line);
            hover.enabled = false;
            Ui.Frame(ctl, Theme.Line);
            var text = Ui.Text(ctl, L.T(a.ButtonKey ?? "ui.run").ToUpperInvariant(), 18, Theme.Text, TextAlignmentOptions.Center);
            Ui.Stretch(text.rectTransform);
            var p = Ui.On(Ui.HitArea(ctl));
            p.Enter = () => { hover.enabled = true; text.color = Theme.OnLine; };
            p.Exit = () => { hover.enabled = false; text.color = Theme.Text; };
            p.Left = () => Pages.Press(a);
            return null;
        }

        // Right click (or left click) to set a key. Esc cancels, Backspace clears.
        // Sliders get the key that raises the value. Lowering keys are set in the Hotkeys list later.
        private static Action KeyBox(RectTransform row, string id, bool slider)
        {
            Control c = Hotkeys.Find(id);
            var box = Ui.Box(row, "Key");
            Ui.Place(box, KeyX, 12, 92, 36);
            var frame = Ui.Frame(box, Theme.LineFaint);
            var text = Ui.Text(box, "", 15, Theme.TextDim, TextAlignmentOptions.Center);
            Ui.Stretch(text.rectTransform, 4, 0, 4, 0);
            if (c == null) return () => { };
            HotkeyAction action = c.Keys[slider && c.Keys.Length > 1 ? 1 : 0];
            bool hover = false;
            var p = Ui.On(Ui.HitArea(box));
            p.Left = p.Right = () => { Hotkeys.Capturing = action; Hotkeys.Refusal = null; };
            p.Enter = () => hover = true;
            p.Exit = () => hover = false;
            return () =>
            {
                bool capturing = Hotkeys.Capturing == action;
                bool set = action.Current.IsSet;
                text.text = capturing ? "..." : set ? action.Current.Cap.ToUpperInvariant() : hover ? L.T("ui.bind") : "";
                text.color = capturing || hover ? Theme.Text : Theme.TextDim;
                frame.Color = capturing ? Theme.Pink : hover ? Theme.Line : set ? Theme.LineDim : Theme.LineFaint;
            };
        }
    }

    // Characters the game font may not have. Checked once, with plain letters as the fallback.
    internal static class Glyphs
    {
        private static string check, cross, left, right;
        public static string Check => check ??= Has('✓') ? "✓" : "ON";
        public static string Cross => cross ??= Has('✕') ? "✕" : "X";
        public static string Left => left ??= Has('◀') ? "◀" : "<";
        public static string Right => right ??= Has('▶') ? "▶" : ">";

        private static bool Has(char c) => Ui.Bold != null && Ui.Bold.HasCharacter(c, true, false);
    }
}
