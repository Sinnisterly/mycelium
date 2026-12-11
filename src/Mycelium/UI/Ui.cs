using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Mycelium
{
    // Small helpers to build uGUI by code. Positions are 1080p pixels from the top left.
    internal static class Ui
    {
        public static TMP_FontAsset Regular, Bold;
        private static Sprite dot, glow, soft;

        // The game's own fonts: Antikor Mono Regular for text and ExtraBold for titles.
        public static void FindFonts()
        {
            var counts = new Dictionary<TMP_FontAsset, int>();
            foreach (var t in Resources.FindObjectsOfTypeAll<TextMeshProUGUI>())
            {
                if (t.font == null) continue;
                counts.TryGetValue(t.font, out int n);
                counts[t.font] = n + 1;
            }
            int best = 0;
            foreach (var p in counts)
            {
                string name = p.Key.name;
                if (name.IndexOf("ExtraBold", StringComparison.OrdinalIgnoreCase) >= 0) Bold = p.Key;
                else if (p.Value > best) { Regular = p.Key; best = p.Value; }
            }
            Bold ??= Regular;
            Log.Info("Menu", "Fonts: " + (Regular != null ? Regular.name : "TMP default") + ", titles " + (Bold != null ? Bold.name : "TMP default"));
        }

        public static RectTransform Box(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static T Child<T>(Transform parent, string name) where T : Component =>
            Box(parent, name).gameObject.AddComponent<T>();

        public static TextMeshProUGUI Text(Transform parent, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Left, bool bold = false)
        {
            var t = Child<TextMeshProUGUI>(parent, "Text");
            TMP_FontAsset f = bold ? Bold : Regular;
            if (f != null) t.font = f;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.characterSpacing = 8f;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.richText = true;
            return t;
        }

        // A plain filled rectangle that fills its parent. Tilted ones get soft edges.
        public static Image Rect(Transform parent, Color color, string name = "Fill", bool hits = false)
        {
            var img = Child<Image>(parent, name);
            img.color = color;
            img.raycastTarget = hits;
            float e = Soften(img) ? 1 : 0;
            Stretch(img.rectTransform, -e, -e, -e, -e);
            return img;
        }

        // uGUI draws hard pixel edges, so a box turned even a little shows steps along its sides.
        // A tilted image gets a sprite with a see-through outer pixel instead, and the texture
        // filtering blends that edge. The caller grows the image by 1 px so its size looks the same.
        public static bool Soften(Image img)
        {
            if (img.transform.rotation == Quaternion.identity) return false;
            img.sprite = SoftSprite();
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1f;
            return true;
        }

        // 8x8 white, clear outer ring, 2 px slice border. The ring and its neighbor make a 1 px fade.
        private static Sprite SoftSprite()
        {
            if (soft != null) return soft;
            const int n = 8;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    px[y * n + x] = new Color(1, 1, 1, x == 0 || y == 0 || x == n - 1 || y == n - 1 ? 0 : 1);
            tex.SetPixels(px);
            tex.Apply();
            soft = Sprite.Create(tex, new UnityEngine.Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(2, 2, 2, 2));
            return soft;
        }

        // A sharp outline inside its parent. top lets the top edge be thicker, like the tabs.
        public static Frame Frame(Transform parent, Color color, float thickness = 2f, float top = -1f)
        {
            var f = Box(parent, "Frame").gameObject.AddComponent<Frame>();
            Stretch((RectTransform)f.transform);
            f.Build(color, thickness, top < 0 ? thickness : top);
            return f;
        }

        // A strip of round dots, like the game's dot lines between tabs.
        public static Image Dots(Transform parent, Color color, string name = "Dots")
        {
            var img = Child<Image>(parent, name);
            img.sprite = DotSprite();
            img.type = Image.Type.Tiled;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        // The menu background: a warm glow at the top middle fading to near black.
        public static Sprite Glow()
        {
            if (glow != null) return glow;
            const int w = 192, h = 108;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            Color mid = Hex(0x4a2f38), between = Hex(0x2b2328), edge = Hex(0x1b1a1c);
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // Distance from the glow center (50% across, 35% down), 1 at the farthest corner.
                    float dx = (x + 0.5f) / w - 0.5f, dy = 1f - (y + 0.5f) / h - 0.35f;
                    float d = Mathf.Sqrt(dx / 0.5f * (dx / 0.5f) + dy / 0.65f * (dy / 0.65f)) / 1.4142f;
                    Color c = d < 0.45f ? Color.Lerp(mid, between, d / 0.45f) : Color.Lerp(between, edge, Mathf.Clamp01((d - 0.45f) / 0.4f));
                    px[y * w + x] = c;
                }
            tex.SetPixels(px);
            tex.Apply();
            glow = Sprite.Create(tex, new UnityEngine.Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
            return glow;
        }

        // One soft dot in a 7 px cell. Drawn at twice the size for smooth edges.
        private static Sprite DotSprite()
        {
            if (dot != null) return dot;
            const int n = 14;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f));
                    px[y * n + x] = new Color(1, 1, 1, Mathf.Clamp01(3.2f - d));
                }
            tex.SetPixels(px);
            tex.Apply();
            dot = Sprite.Create(tex, new UnityEngine.Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 200f);
            return dot;
        }

        public static Color Hex(int rgb, float a = 1f) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);

        // Catches the mouse without drawing anything.
        public static Image HitArea(Transform parent) => Rect(parent, new Color(0, 0, 0, 0), "Hit", true);

        // A one-line text box. The caller sets size and colors.
        public static TMP_InputField Input(Transform parent, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.Right)
        {
            var root = Box(parent, "Input");
            var bg = root.gameObject.AddComponent<Image>();
            bg.color = new Color(0, 0, 0, 0);
            var area = Box(root, "Area");
            Stretch(area, 8, 2, 8, 2);
            area.gameObject.AddComponent<RectMask2D>();
            var text = Text(area, "", size, color, align);
            Stretch(text.rectTransform);
            text.overflowMode = TextOverflowModes.Overflow;
            text.richText = false;
            var field = root.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = area;
            field.textComponent = text;
            field.fontAsset = text.font;
            field.pointSize = size;
            field.targetGraphic = bg;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.caretColor = Theme.Text;
            field.selectionColor = new Color(1f, 0.29f, 0.55f, 0.45f);
            field.transition = Selectable.Transition.None;
            field.restoreOriginalTextOnEscape = true;
            return field;
        }

        public static void Stretch(RectTransform rt, float left = 0, float top = 0, float right = 0, float bottom = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        // x and y from the top left of the parent.
        public static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        public static void Size(Component c, float w, float h)
        {
            var le = c.gameObject.GetComponent<LayoutElement>() ?? c.gameObject.AddComponent<LayoutElement>();
            if (w >= 0) le.preferredWidth = le.minWidth = w;
            else le.flexibleWidth = 1;
            le.preferredHeight = le.minHeight = h;
        }

        // Tilts a box slightly, like the game's hand-drawn boxes.
        public static void Tilt(Transform t, float degrees) => t.localRotation = Quaternion.Euler(0, 0, degrees);

        public static Pointer On(Component c) => c.gameObject.GetComponent<Pointer>() ?? c.gameObject.AddComponent<Pointer>();
    }

    // Four thin bars around the inside of a box. Sharp at every size, unlike a stretched image.
    internal sealed class Frame : MonoBehaviour
    {
        private Image left, top, right, bottom;
        private float thickness, topThickness, edge;

        public void Build(Color color, float t, float topT)
        {
            left = Bar("L"); top = Bar("T"); right = Bar("R"); bottom = Bar("B");
            edge = Ui.Soften(left) && Ui.Soften(top) && Ui.Soften(right) && Ui.Soften(bottom) ? 1 : 0;
            Color = color;
            Set(t, topT);
        }

        public Color Color
        {
            set { left.color = top.color = right.color = bottom.color = value; }
        }

        public bool Shown
        {
            set { gameObject.SetActive(value); }
        }

        public void Set(float t, float topT)
        {
            thickness = t;
            topThickness = topT;
            float e = edge;
            Edge(left, new Vector2(0, 0), new Vector2(0, 1), new Vector2(-e, -e), new Vector2(t + e, e));
            Edge(right, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-t - e, -e), new Vector2(e, e));
            Edge(top, new Vector2(0, 1), new Vector2(1, 1), new Vector2(-e, -topT - e), new Vector2(e, e));
            Edge(bottom, new Vector2(0, 0), new Vector2(1, 0), new Vector2(-e, -e), new Vector2(e, t + e));
        }

        public void Thicker(bool on) => Set(on ? 3f : 2f, Mathf.Max(topThickness, on ? 3f : 2f));

        // Hides one side, like the open side of the scroll rail.
        public void HideLeft() => left.enabled = false;

        private Image Bar(string name)
        {
            var img = Ui.Child<Image>(transform, name);
            img.raycastTarget = false;
            return img;
        }

        private static void Edge(Image img, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            var rt = img.rectTransform;
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }
    }

    // Mouse events on one element, as plain callbacks. Errors are logged, never thrown into Unity.
    internal sealed class Pointer : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IDragHandler, IScrollHandler
    {
        public Action Left, Right, Middle, Enter, Exit;
        public Action<Vector2> Down, Drag;   // screen position
        public Action<float> Wheel;          // up is positive

        public void OnPointerClick(PointerEventData e) => Run(() =>
        {
            if (e.button == PointerEventData.InputButton.Left) Left?.Invoke();
            else if (e.button == PointerEventData.InputButton.Right) Right?.Invoke();
            else if (e.button == PointerEventData.InputButton.Middle) Middle?.Invoke();
        });

        public void OnPointerEnter(PointerEventData e) => Run(Enter);
        public void OnPointerExit(PointerEventData e) => Run(Exit);

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) Run(() => Down?.Invoke(e.position));
        }

        public void OnDrag(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) Run(() => Drag?.Invoke(e.position));
        }

        public void OnScroll(PointerEventData e)
        {
            // With no wheel handler, pass the scroll on so the page still scrolls.
            if (Wheel == null) { ExecuteEvents.ExecuteHierarchy(transform.parent.gameObject, e, ExecuteEvents.scrollHandler); return; }
            Run(() => Wheel(e.scrollDelta.y));
        }

        private static void Run(Action a)
        {
            if (a == null) return;
            try { a(); }
            catch (Exception ex) { Log.Error("UI", "Mouse handler failed: " + ex); }
        }
    }
}
