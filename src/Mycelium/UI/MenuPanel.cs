using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Mycelium
{
    // The F8 window. Positions and sizes are in pixels on a 1920x1080 screen.
    internal static class MenuPanel
    {
        private static GameObject root;
        private static RectTransform content, tabBar, partList, rowList, strip, rail, railBar, statusBox;
        private static Image backdrop;
        private static TextMeshProUGUI pageTitle, pageSub, statusText, sessionText, emptyText, countText;
        private static TMP_InputField search;
        private static ScrollRect scroll;
        private static readonly List<(string id, RectTransform row, Action sync)> rows = new List<(string, RectTransform, Action)>();
        private static readonly List<(PlayerResource res, TextMeshProUGUI text, GameObject box)> resources = new List<(PlayerResource, TextMeshProUGUI, GameObject)>();
        private static Tab tab;
        private static Part part;
        private static float statusUntil, nextStrip;
        private static int typingEndedFrame = -1;
        private static bool refreshSoon, loggedEvents, scaleWaiting;

        public static bool Open { get; private set; }
        public static bool Typing { get; private set; }

        // Esc that ends typing must not also close the menu.
        public static bool JustTyped => Typing || typingEndedFrame >= Time.frameCount - 1;

        public static void Toggle()
        {
            if (Open) Hide();
            else Show();
        }

        public static void Show()
        {
            if (root == null) Build();
            root.SetActive(true);
            Open = true;
            InputLock.Lock();
            CheckEventSystem();
            Refresh();
        }

        public static void ShowPicker(Range r) => Picker.Show(content, r);

        public static void Hide()
        {
            Picker.Hide();
            if (root != null) root.SetActive(false);
            Open = false;
            Typing = false;
            Hotkeys.Capturing = null;
            Tip.Hide();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            InputLock.Unlock();
        }

        public static void TypingStarted() => Typing = true;

        public static void TypingEnded()
        {
            Typing = false;
            typingEndedFrame = Time.frameCount;
        }

        public static void Tick()
        {
            if (!Open || root == null) return;
            if (refreshSoon) { refreshSoon = false; BuildPage(); }
            if (scaleWaiting && !MouseHeld()) ApplyLook();
            foreach (var r in rows) if (r.row.gameObject.activeSelf) r.sync();
            if (statusBox.gameObject.activeSelf && Time.unscaledTime > statusUntil) statusBox.gameObject.SetActive(false);
            if (Time.unscaledTime >= nextStrip) UpdateStrip();
            if (Hotkeys.Refusal != null) { Status(Hotkeys.Refusal); Hotkeys.Refusal = null; }
            UpdateRail();
        }

        // Rebuilds the open page on the next frame, so a click that caused it can finish first.
        public static void Refresh() => refreshSoon = true;

        // A short note at the bottom right, like "God mode on".
        public static void Status(string text)
        {
            if (statusBox == null || string.IsNullOrEmpty(text)) return;
            statusText.text = text.ToUpperInvariant();
            float w = Mathf.Min(760, statusText.preferredWidth + 34);
            Ui.Place(statusBox, 1800 - w, 1010, w, 40);
            statusBox.gameObject.SetActive(true);
            statusUntil = Time.unscaledTime + 2.5f;
        }

        // Background opacity and UI scale, from System > Settings.
        public static void ApplyLook()
        {
            if (root == null) return;
            backdrop.color = new Color(1, 1, 1, Mathf.Clamp01(OwnOptions.Backdrop.Value / 100f));
            // Rescaling while the slider is held moves the slider under the mouse, which changes the
            // value again and makes the menu jump. So the new size waits until the mouse is let go.
            scaleWaiting = MouseHeld();
            if (scaleWaiting) return;
            float s = OwnOptions.Scale.Value;
            content.localScale = new Vector3(s, s, 1);
        }

        private static bool MouseHeld() => UnityEngine.InputSystem.Mouse.current?.leftButton.isPressed == true;

        public static void Destroy()
        {
            if (Open) Hide();
            if (root != null) UnityEngine.Object.Destroy(root);
            root = null;
            Picker.Forget();
            rows.Clear();
            resources.Clear();
        }

        // Clicks need an EventSystem. The game has one in every scene, but if not, make one.
        private static void CheckEventSystem()
        {
            EventSystem es = EventSystem.current;
            if (es != null)
            {
                if (!loggedEvents)
                {
                    loggedEvents = true;
                    Log.Info("Menu", "Using the game's EventSystem (" + (es.currentInputModule != null ? es.currentInputModule.GetType().Name : "no input module") + ")");
                }
                return;
            }
            var go = new GameObject(Brand.Name + " EventSystem");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<EventSystem>();
            go.AddComponent<InputSystemUIInputModule>();
            Log.Info("Menu", "No EventSystem in this scene, made one");
        }

        private static void Build()
        {
            Ui.FindFonts();
            root = new GameObject(Brand.Name + " Menu");
            UnityEngine.Object.DontDestroyOnLoad(root);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            root.AddComponent<GraphicRaycaster>();
            var rt = (RectTransform)root.transform;

            // The warm glow background. It also stops clicks reaching anything behind the menu.
            backdrop = Ui.Rect(rt, Color.white, "Backdrop", hits: true);
            backdrop.sprite = Ui.Glow();

            // Everything else sits in a 1920x1080 box in the middle, which the UI scale grows or shrinks.
            content = Ui.Box(rt, "Content");
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(0.5f, 0.5f);
            content.sizeDelta = new Vector2(1920, 1080);

            tabBar = Ui.Box(content, "Tabs");
            Ui.Stretch(tabBar);
            var tabLine = Ui.Child<Image>(content, "Tab line");
            tabLine.color = Theme.Pink;
            tabLine.raycastTarget = false;
            Ui.Place(tabLine.rectTransform, 110, 143, 1700, 2);

            BuildStrip();

            partList = Ui.Box(content, "Parts");
            Ui.Place(partList, 118, 212, 300, 620);

            BuildBrand();
            BuildHeader();
            BuildRowList();
            BuildRail();

            emptyText = Ui.Text(content, L.T("ui.empty"), 26, Theme.TextDim, TextAlignmentOptions.Center);
            Ui.Place(emptyText.rectTransform, 775, 480, 1030, 60);

            BuildHints();
            BuildStatus();
            Tip.Build(content);

            tab = Pages.Find(Settings.Data.LastTab);
            root.SetActive(false);
            ApplyLook();
        }

        // Resources on the left, as in the game's pause menu. Session on the right.
        private static void BuildStrip()
        {
            strip = Ui.Box(content, "Strip");
            Ui.Place(strip, 130, 158, 1660, 30);
            var layout = Ui.Box(strip, "Resources");
            Ui.Stretch(layout, 0, 0, 760, 0);
            var h = layout.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 46;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            sessionText = Ui.Text(strip, "", 17, Theme.TextDim, TextAlignmentOptions.Right);
            Ui.Stretch(sessionText.rectTransform, 900, 0, 0, 0);
            resources.Clear();
            try { AddResources(layout); }
            catch (Exception ex) { Log.Warn("Menu", "Resource strip not shown: " + ex.Message); }
        }

        private static void AddResources(RectTransform layout)
        {
            if (Global.Instance == null || Global.Instance.PlayerResources == null) return;
            foreach (PlayerResource res in Global.Instance.PlayerResources)
            {
                if (res == null || res.Icon == null || res.Visibility == PlayerResource.VisibilityOptions.DontShow) continue;
                var box = Ui.Box(layout, "Resource " + res.ID);
                var h = box.gameObject.AddComponent<HorizontalLayoutGroup>();
                h.spacing = 8;
                h.childAlignment = TextAnchor.MiddleLeft;
                h.childControlWidth = h.childControlHeight = true;
                h.childForceExpandWidth = h.childForceExpandHeight = false;
                var icon = Ui.Child<Image>(box, "Icon");
                icon.sprite = res.Icon;
                icon.color = res.IconColor.a > 0 ? res.IconColor : Color.white;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                Ui.Size(icon, 26, 26);
                var text = Ui.Text(box, "", 17, Theme.Text);
                text.overflowMode = TextOverflowModes.Overflow;
                resources.Add((res, text, box.gameObject));
            }
        }

        private static void UpdateStrip()
        {
            nextStrip = Time.unscaledTime + 0.5f;
            PlayerData data = PlayerData.Instance;
            foreach (var (res, text, box) in resources)
            {
                int n = data != null ? data.GetResource(res) : 0;
                // The same rule the game uses: some resources only show once you have one.
                box.SetActive(res.Visibility == PlayerResource.VisibilityOptions.AlwaysShow || n > 0);
                text.text = n.ToString("N0");
            }

            SessionMode mode = Session.Mode;
            int players = 1;
            try { if (Features.On("session")) players = Mathf.Max(1, GameManager.players.Count); } catch (Exception) { }
            string role = L.T(mode == SessionMode.Guest ? "ui.guest" : mode == SessionMode.Host ? "ui.host" : "ui.solo");
            string coop = L.T(Tweaks.CoopSafe.Saved ? "ui.on" : "ui.off");
            sessionText.text = string.Format(L.T("ui.session"), Pink(role), Pink(players.ToString()), Pink(coop)).ToUpperInvariant();
        }

        private static string Pink(string s) => "<color=#ff4a8d>" + s + "</color>";

        private static void BuildBrand()
        {
            var name = Ui.Text(content, Brand.Name.ToUpperInvariant(), 40, Theme.Text, bold: true);
            Ui.Place(name.rectTransform, 118, 862, 400, 48);
            var version = Ui.Text(content, L.T("ui.modMenu") + "  v" + Boot.Version, 16, Theme.TextDim);
            Ui.Place(version.rectTransform, 118, 910, 400, 22);
            var dots = Ui.Dots(content, Theme.PinkDots);
            Ui.Place(dots.rectTransform, 118, 940, 290, 10);
            var logo = Logo(content);
            if (logo != null) Ui.Place(logo.rectTransform, 118, 962, 190, 46);
        }

        // Dot rule, big white title, pink tab name, and search with a count on the right.
        private static void BuildHeader()
        {
            var rule = Ui.Dots(content, Theme.WhiteDots);
            Ui.Place(rule.rectTransform, 775, 191, 380, 8);
            pageTitle = Ui.Text(content, "", 44, Theme.Text, bold: true);
            Ui.Place(pageTitle.rectTransform, 775, 205, 600, 50);
            pageSub = Ui.Text(content, "", 17, Theme.Pink);
            Ui.Place(pageSub.rectTransform, 775, 257, 600, 24);

            var box = Ui.Box(content, "Search");
            Ui.Place(box, 1805 - 420, 211, 318, 44);
            Ui.Tilt(box, -0.25f);
            Ui.Frame(box, Theme.Line);
            search = Ui.Input(box, 18, Theme.Text, TextAlignmentOptions.Left);
            Ui.Stretch((RectTransform)search.transform, 4, 0, 4, 0);
            var hint = Ui.Text(search.textViewport, L.T("ui.search"), 18, Theme.TextDim);
            Ui.Stretch(hint.rectTransform);
            search.placeholder = hint;
            search.onSelect.AddListener(_ => TypingStarted());
            search.onEndEdit.AddListener(_ => TypingEnded());
            search.onValueChanged.AddListener(_ => Filter());
            countText = Ui.Text(content, "", 22, Theme.Text);
            Ui.Place(countText.rectTransform, 1805 - 90, 211, 90, 44);
        }

        private static void BuildRowList()
        {
            var view = Ui.Box(content, "Rows");
            Ui.Place(view, 775, 305, 1030, 660);
            view.gameObject.AddComponent<RectMask2D>();
            var hit = view.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;
            rowList = Ui.Box(view, "List");
            rowList.anchorMin = new Vector2(0, 1);
            rowList.anchorMax = new Vector2(1, 1);
            rowList.pivot = new Vector2(0, 1);
            rowList.offsetMin = rowList.offsetMax = Vector2.zero;
            var layout = rowList.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childForceExpandHeight = false;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.padding = new RectOffset(0, 30, 0, 0);
            rowList.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = rowList;
            scroll.viewport = view;
        }

        // The tilted bracket on the right. The bar shows where the page is scrolled to.
        private static void BuildRail()
        {
            rail = Ui.Box(content, "Rail");
            Ui.Place(rail, 1920 - 70 - 26, 210, 26, 790);
            Ui.Tilt(rail, -1.2f);
            Ui.Frame(rail, Theme.Pink).HideLeft();
            railBar = Ui.Child<Image>(rail, "Bar").rectTransform;
            railBar.GetComponent<Image>().color = Theme.Pink;
            railBar.GetComponent<Image>().raycastTarget = false;
            Ui.Soften(railBar.GetComponent<Image>());
        }

        private static void UpdateRail()
        {
            float view = 660f, full = Mathf.Max(view, rowList.rect.height);
            float h = 790f * view / full;
            float y = (790f - h) * (1f - scroll.verticalNormalizedPosition);
            if (full <= view) y = 0;
            railBar.anchorMin = railBar.anchorMax = new Vector2(1, 1);
            railBar.pivot = new Vector2(1, 1);
            // 1 px bigger on each side for the soft edge.
            railBar.sizeDelta = new Vector2(20, h + 2);
            railBar.anchoredPosition = new Vector2(1, -y + 1);
        }

        // Key caps with a word after each, like the game's own hints.
        private static void BuildHints()
        {
            var bar = Ui.Box(content, "Hints");
            Ui.Place(bar, 775, 1018, 1000, 30);
            var h = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 42;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            foreach (string hint in L.T("ui.hints").Split('|'))
            {
                string[] parts = hint.Split(new[] { ' ' }, 2);
                var item = Ui.Box(bar, "Hint");
                var ih = item.gameObject.AddComponent<HorizontalLayoutGroup>();
                ih.spacing = 10;
                ih.childAlignment = TextAnchor.MiddleLeft;
                ih.childControlWidth = ih.childControlHeight = true;
                ih.childForceExpandWidth = ih.childForceExpandHeight = false;
                var cap = Ui.Box(item, "Key");
                var capText = Ui.Text(cap, parts[0], 14, Theme.TextDim, TextAlignmentOptions.Center);
                capText.overflowMode = TextOverflowModes.Overflow;
                Ui.Stretch(capText.rectTransform);
                Ui.Size(cap, capText.preferredWidth + 14, 22);
                Ui.Frame(cap, Theme.TextDim);
                var word = Ui.Text(item, parts.Length > 1 ? parts[1] : "", 18, Theme.Text, bold: true);
                word.overflowMode = TextOverflowModes.Overflow;
            }
        }

        private static void BuildStatus()
        {
            statusBox = Ui.Box(content, "Status");
            Ui.Rect(statusBox, Theme.Panel, "Bg");
            var bar = Ui.Child<Image>(statusBox, "Bar");
            bar.color = Theme.Pink;
            bar.raycastTarget = false;
            bar.rectTransform.anchorMin = new Vector2(0, 0);
            bar.rectTransform.anchorMax = new Vector2(0, 1);
            bar.rectTransform.pivot = new Vector2(0, 0.5f);
            bar.rectTransform.sizeDelta = new Vector2(6, 0);
            statusText = Ui.Text(statusBox, "", 17, Theme.Text);
            Ui.Stretch(statusText.rectTransform, 20, 0, 14, 0);
            statusBox.gameObject.SetActive(false);
        }

        // Tabs, the part list and the rows of the open part.
        private static void BuildPage()
        {
            Tip.Hide();
            if (!Settings.Data.LastPart.TryGetValue(tab.Id, out string partId) || (part = tab.Parts.Find(p => p.Id == partId)) == null)
                part = tab.Parts[0];
            BuildTabs();
            BuildParts();

            pageTitle.text = part.Name.ToUpperInvariant();
            pageSub.text = tab.Name.ToUpperInvariant();
            Clear(rowList);
            rows.Clear();
            for (int i = 0; i < part.Rows.Count; i++)
            {
                RectTransform row;
                Action sync = Rows.Build(rowList, part.Rows[i], i, out row);
                if (sync != null) rows.Add((part.Rows[i], row, sync));
            }
            scroll.verticalNormalizedPosition = 1f;
            Filter();
            UpdateStrip();
        }

        // Tabs sit on one line, with dot strips in the gaps. The open tab is pink and taller.
        private static void BuildTabs()
        {
            Clear(tabBar);
            float left = 110, gap = 34, w = (1700 - gap * (Pages.Tabs.Count - 1)) / Pages.Tabs.Count;
            for (int i = 0; i < Pages.Tabs.Count; i++)
            {
                Tab t = Pages.Tabs[i];
                bool on = t == tab;
                float x = left + i * (w + gap);
                if (i > 0)
                {
                    var dots = Ui.Dots(tabBar, Theme.PinkDots, "Gap");
                    Ui.Place(dots.rectTransform, x - gap, 145 - 8 - 42, gap, 42);
                }
                float h = on ? 72 : 58;
                var box = Ui.Box(tabBar, "Tab " + t.Id);
                Ui.Place(box, x, 145 - h, w, h);
                var bg = Ui.Rect(box, on ? Theme.Pink : Theme.Panel, "Bg", hits: true);
                var frame = Ui.Frame(box, Theme.Pink, 2, 8);
                var label = Ui.Text(box, t.Name.ToUpperInvariant(), 24, on ? Theme.OnPink : Theme.Text, TextAlignmentOptions.Center);
                Ui.Stretch(label.rectTransform, 0, 8, 0, 0);
                var p = Ui.On(bg);
                p.Left = () => SelectTab(t);
                if (!on)
                {
                    p.Enter = () => frame.Thicker(true);
                    p.Exit = () => frame.Thicker(false);
                }
            }
        }

        // The side list: pink outlines, the open one filled. Each box tilts a little, like the game's.
        private static void BuildParts()
        {
            Clear(partList);
            float y = 0;
            for (int i = 0; i < tab.Parts.Count; i++)
            {
                Part p = tab.Parts[i];
                bool on = p == part;
                const float h = 54;
                var box = Ui.Box(partList, "Part " + p.Id);
                Ui.Place(box, i % 2 == 1 ? 5 : 0, y, 290, h);
                Ui.Tilt(box, i % 2 == 1 ? -0.3f : 0.35f);
                var bg = Ui.Rect(box, on ? Theme.Pink : Theme.Panel, "Bg", hits: true);
                var frame = Ui.Frame(box, Theme.Pink);
                var label = Ui.Text(box, p.Name.ToUpperInvariant(), 22, on ? Theme.OnPink : Theme.Pink);
                Ui.Stretch(label.rectTransform, 12, 0, 12, 0);
                var ptr = Ui.On(bg);
                ptr.Left = () => SelectPart(p);
                if (!on)
                {
                    ptr.Enter = () => frame.Thicker(true);
                    ptr.Exit = () => frame.Thicker(false);
                }
                y += h + 16;
            }
        }

        // Search hides rows whose name does not match. The count shows how many are left.
        private static void Filter()
        {
            if (search == null) return;
            string q = (search.text ?? "").Trim();
            int shown = 0;
            foreach (var (id, row, _) in rows)
            {
                string name = Tweaks.FindToggle(id)?.Name ?? Tweaks.FindRange(id)?.Name ?? Pages.FindAction(id)?.Name ?? id;
                bool match = q.Length == 0 || name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                row.gameObject.SetActive(match);
                if (match) shown++;
            }
            countText.text = rows.Count > 0 ? shown + "/" + rows.Count : "";
            emptyText.gameObject.SetActive(shown == 0);
        }

        private static void SelectTab(Tab t)
        {
            Picker.Hide();
            tab = t;
            Settings.Data.LastTab = t.Id;
            Settings.Save();
            BuildPage();
        }

        private static void SelectPart(Part p)
        {
            Picker.Hide();
            Settings.Data.LastPart[tab.Id] = p.Id;
            Settings.Save();
            BuildPage();
        }

        private static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                var child = t.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
        }

        private static Image Logo(RectTransform parent)
        {
            try
            {
                using (var s = typeof(MenuPanel).Assembly.GetManifestResourceStream("Mycelium.logo.png"))
                {
                    if (s == null) return null;
                    var ms = new MemoryStream();
                    s.CopyTo(ms);
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!tex.LoadImage(ms.ToArray())) return null;
                    var img = Ui.Child<Image>(parent, "Logo");
                    img.sprite = Sprite.Create(tex, new UnityEngine.Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
                    img.preserveAspect = true;
                    img.color = new Color(1, 1, 1, 0.9f);
                    img.raycastTarget = false;
                    return img;
                }
            }
            catch (Exception ex)
            {
                Log.Warn("Menu", "Logo did not load: " + ex.Message);
                return null;
            }
        }
    }
}
