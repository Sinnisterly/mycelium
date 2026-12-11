using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Mycelium
{
    // The on-screen layer under the menu: ESP labels, the radar and the quick panel.
    // Panels move only in "Edit HUD layout" mode. The rest of the time the layer never takes the mouse.
    internal static class Hud
    {
        internal sealed class Panel
        {
            public string Id;
            public RectTransform Root;
            public Frame EditFrame;
            public Vector2 Default;   // top left, in 1080p pixels from the top left of the screen
            public bool Wanted;       // set by the panel's owner each frame
        }

        private static GameObject root;
        private static Canvas canvas;
        private static GraphicRaycaster raycaster;
        private static RectTransform panelLayer, banner;
        public static RectTransform Labels { get; private set; }
        private static readonly List<Panel> panels = new List<Panel>();

        public static bool Editing { get; private set; }
        public static float Scale => canvas != null && canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;

        public static void Init()
        {
            Pages.Action("editHud", null, StartEdit, "ui.edit");
        }

        public static RectTransform Layer
        {
            get
            {
                if (root == null) Build();
                return panelLayer;
            }
        }

        private static void Build()
        {
            root = new GameObject(Brand.Name + " HUD");
            UnityEngine.Object.DontDestroyOnLoad(root);
            canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 29990;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            raycaster = root.AddComponent<GraphicRaycaster>();
            raycaster.enabled = false;

            Labels = Ui.Box(root.transform, "Labels");
            Ui.Stretch(Labels);
            panelLayer = Ui.Box(root.transform, "Panels");
            Ui.Stretch(panelLayer);

            banner = Ui.Box(root.transform, "Edit banner");
            banner.anchorMin = banner.anchorMax = new Vector2(0.5f, 1f);
            banner.pivot = new Vector2(0.5f, 1f);
            banner.anchoredPosition = new Vector2(0, -40);
            Ui.Rect(banner, Theme.Panel, "Back");
            Ui.Frame(banner, Theme.Pink, 2f);
            var text = Ui.Text(banner, L.T("ui.editHudBanner"), 18, Theme.Text, TextAlignmentOptions.Center, bold: true);
            text.characterSpacing = 4f;
            Ui.Stretch(text.rectTransform, 20, 0, 20, 0);
            banner.sizeDelta = new Vector2(text.preferredWidth + 60, 52);
            banner.gameObject.SetActive(false);
        }

        // Makes a movable panel. Its saved place is kept by id.
        public static Panel AddPanel(string id, Vector2 defaultTopLeft, Vector2 size)
        {
            var box = Ui.Box(Layer, "Panel " + id);
            box.anchorMin = box.anchorMax = new Vector2(0, 1);
            box.pivot = new Vector2(0, 1);
            box.sizeDelta = size;
            var p = new Panel { Id = id, Root = box, Default = defaultTopLeft };
            var hit = Ui.HitArea(box);
            Ui.Stretch(hit.rectTransform);
            p.EditFrame = Ui.Frame(box, Theme.Pink, 2f);
            p.EditFrame.Shown = false;

            Vector2 grab = Vector2.zero;
            var drag = Ui.On(hit);
            drag.Down = screen => grab = ToCanvas(screen) - box.anchoredPosition;
            drag.Drag = screen =>
            {
                if (!Editing) return;
                Vector2 at = ToCanvas(screen) - grab;
                box.anchoredPosition = Clamp(at, box.sizeDelta);
                Settings.Data.Positions[id] = new[] { box.anchoredPosition.x, -box.anchoredPosition.y };
                Settings.Save();
            };
            Place(p);
            panels.Add(p);
            return p;
        }

        // Screen point to the panel layer's top-left space.
        private static Vector2 ToCanvas(Vector2 screen)
        {
            float s = Scale;
            return new Vector2(screen.x / s, screen.y / s - Screen.height / s);
        }

        private static Vector2 Clamp(Vector2 at, Vector2 size)
        {
            float w = Screen.width / Scale, h = Screen.height / Scale;
            return new Vector2(Mathf.Clamp(at.x, 0, Mathf.Max(0, w - size.x)), Mathf.Clamp(at.y, -Mathf.Max(0, h - size.y), 0));
        }

        public static void Place(Panel p)
        {
            Vector2 at = p.Default;
            if (Settings.Data.Positions.TryGetValue(p.Id, out float[] v) && v != null && v.Length == 2) at = new Vector2(v[0], v[1]);
            p.Root.anchoredPosition = Clamp(new Vector2(at.x, -at.y), p.Root.sizeDelta);
        }

        public static void ResetLayout()
        {
            foreach (Panel p in panels) Settings.Data.Positions.Remove(p.Id);
            Settings.Save();
            foreach (Panel p in panels) Place(p);
        }

        // Hides the menu, frees the mouse and shows every panel with a frame you can drag.
        private static void StartEdit()
        {
            if (root == null) Build();
            MenuPanel.Hide();
            InputLock.Lock();
            Editing = true;
            raycaster.enabled = true;
            banner.gameObject.SetActive(true);
        }

        private static void EndEdit()
        {
            Editing = false;
            if (raycaster != null) raycaster.enabled = false;
            if (banner != null) banner.gameObject.SetActive(false);
            // If the menu opened during editing, it holds the lock now.
            if (!MenuPanel.Open) InputLock.Unlock();
            Settings.Save();
        }

        public static void Tick()
        {
            if (root == null) return;
            if (Editing)
            {
                var kb = Keyboard.current;
                bool done = MenuPanel.Open || (kb != null && (kb[Key.Escape].wasPressedThisFrame || kb[Key.Enter].wasPressedThisFrame));
                if (done) EndEdit();
            }
            // While the menu covers the screen, the HUD hides. In edit mode every panel shows.
            bool show = !MenuPanel.Open;
            if (Labels.gameObject.activeSelf != (show && !Editing)) Labels.gameObject.SetActive(show && !Editing);
            foreach (Panel p in panels)
            {
                bool on = show && (p.Wanted || Editing);
                if (p.Root.gameObject.activeSelf != on) p.Root.gameObject.SetActive(on);
                p.EditFrame.Shown = Editing;
            }
        }

        public static void Destroy()
        {
            if (Editing) EndEdit();
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
            root = null;
            panels.Clear();
        }
    }
}
