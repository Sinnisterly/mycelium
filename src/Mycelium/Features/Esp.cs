using System.Collections.Generic;
using Pigeon.Movement;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mycelium
{
    // ESP tab: labels, boxes, lines and edge arrows over enemies, players, pickups and objectives,
    // and a radar panel. Only your own screen shows them. Nothing in the game changes.
    //
    // Speed: things are found on staggered timers (enemies 0.3 s, players and objectives 0.5 s,
    // pickups 1 s) and kept between scans. Label text is only rebuilt when what it says changes.
    internal static class Esp
    {
        private enum Kind { Enemy, Boss, Player, Pickup, Objective }

        private sealed class Thing
        {
            public Kind Kind;
            public Transform At;
            public Vector3 Fixed;           // objectives with no transform
            public Vector3 Center;          // from At to the middle of its body
            public float Half = 1f;         // half its height
            public float Wide = 0.5f;       // width / height
            public string Name;
            public EnemyPart Part;
            public EnemyBrain Brain;
            public Player Player;
            public bool Upgrade;            // pickups: upgrade or gear, not a resource
            public int Seen;
            public float Dist;
            public float MaxHp;             // the most health seen, so losing a part does not refill the bar
            public int TextKey = int.MinValue;
            public string Text;

            public bool Gone => Kind != Kind.Objective && At == null;
            public Vector3 Middle => At != null ? At.position + Center : Fixed;
            public Vector3 Top => Middle + Vector3.up * Half;
            public Vector3 Bottom => Middle - Vector3.up * Half;
        }

        private sealed class Label
        {
            public RectTransform Root, Bar;
            public Image Back, Fill;
            public TextMeshProUGUI Text;
            public string Shown;
            public Color Tint;
            public Image[] Box;
        }

        // Settings
        private static Toggle enemies, players, objectives, offscreen, fade, radar, radarHeight;
        private static Range radarMode;
        private static Range pickups, maxDistance, maxLabels, labelStyle, textMode, healthMode, boxMode, tracerMode,
            labelSize, opacity, backOpacity, cEnemy, cBoss, cPlayer, cPickup, cObjective,
            radarRange, radarSize, radarShape, radarTurn, radarShows, radarDot, radarOpacity;

        private static readonly string[] Palette = { "pink", "purple", "red", "orange", "yellow", "green", "cyan", "blue", "white" };
        private static readonly Color[] Colors =
        {
            Theme.Pink, Theme.Epic, new Color(1f, 0.25f, 0.25f), new Color(1f, 0.6f, 0.24f), new Color(1f, 0.85f, 0.29f),
            new Color(0.43f, 1f, 0.54f), new Color(0.29f, 0.91f, 1f), new Color(0.45f, 0.78f, 1f), Theme.Text,
        };

        // Found things
        private static readonly Dictionary<Component, Thing> known = new Dictionary<Component, Thing>();
        private static readonly List<Thing> objectiveThings = new List<Thing>();
        private static readonly List<Thing> order = new List<Thing>();
        private static readonly List<Component> drop = new List<Component>();
        private static float nextEnemies, nextPlayers, nextPickups, nextObjectives, nextSort;
        private static int scans;

        // Drawn things
        private static readonly List<Label> labels = new List<Label>();
        private static readonly List<Image> lines = new List<Image>();
        private static readonly List<Image> arrows = new List<Image>();
        private static RectTransform lineLayer, arrowLayer;
        private static bool labelsDirty;

        // Radar
        private static Hud.Panel radarPanel;
        private static RectTransform radarBody, radarField;
        private static Image radarMe;
        private static readonly List<Image> dots = new List<Image>();
        private static bool radarDirty;
        private static Sprite circle, ring;

        public static void Init()
        {
            // What to show
            enemies = Tweaks.Toggle("espEnemies", null, null);
            players = Tweaks.Toggle("espPlayers", null, null);
            pickups = Tweaks.Choice("espPickups", null, new[] { "off", "all", "upgrades", "resources" }, 0, null);
            objectives = Tweaks.Toggle("espObjectives", null, null);
            maxDistance = Tweaks.Range("espMaxDistance", null, 25, 500, 150, Tweaks.Meters, null, whole: true, own: true, hardMin: 5, hardMax: 5000);
            maxLabels = Tweaks.Range("espMaxLabels", null, 5, 100, 40, Tweaks.Whole, null, whole: true, own: true, hardMin: 1, hardMax: 500);
            Pages.Add("esp", "labels", "espEnemies", "espPlayers", "espPickups", "espObjectives", "espMaxDistance", "espMaxLabels");

            // How it looks
            labelStyle = Tweaks.Choice("espStyle", null, new[] { "boxed", "text" }, 0, null, own: true);
            backOpacity = Tweaks.Range("espBack", null, 0, 100, 85, Tweaks.Percent, _ => Recolor(), whole: true, own: true, hardMin: 0, hardMax: 100);
            textMode = Tweaks.Choice("espText", null, new[] { "both", "name", "distance" }, 0, _ => Restring(), own: true);
            healthMode = Tweaks.Choice("espHealth", null, new[] { "off", "text", "bar" }, 2, _ => Restring(), own: true);
            boxMode = Tweaks.Choice("espBox", null, new[] { "off", "box", "corners" }, 0, null, own: true);
            tracerMode = Tweaks.Choice("espTracers", null, new[] { "off", "enemies", "all" }, 0, null, own: true);
            offscreen = Tweaks.Toggle("espOffscreen", null, null, own: true);
            fade = Tweaks.Toggle("espFade", null, null, own: true);
            labelSize = Tweaks.Range("espLabelSize", null, 12, 28, 16, Tweaks.Whole, _ => labelsDirty = true, whole: true, own: true, hardMin: 8, hardMax: 60);
            opacity = Tweaks.Range("espOpacity", null, 20, 100, 100, Tweaks.Percent, _ => Recolor(), whole: true, own: true, hardMin: 5, hardMax: 100);
            Pages.Add("esp", "style", "espStyle", "espBack", "espText", "espHealth", "espBox", "espTracers", "espOffscreen", "espFade", "espLabelSize", "espOpacity");

            cEnemy = ColorRow("espColorEnemy", 0);
            cBoss = ColorRow("espColorBoss", 1);
            cPlayer = ColorRow("espColorPlayer", 7);
            cPickup = ColorRow("espColorPickup", 4);
            cObjective = ColorRow("espColorObjective", 5);
            Pages.Add("esp", "colors", "espColorEnemy", "espColorBoss", "espColorPlayer", "espColorPickup", "espColorObjective");

            radar = Tweaks.Toggle("radar", null, null);
            radarMode = Tweaks.Choice("radarMode", null, new[] { "minimap", "panel", "both" }, 0, null, own: true);
            radarShows = Tweaks.Choice("radarShows", null, new[] { "all", "labels", "enemies" }, 0, null, own: true);
            radarRange = Tweaks.Range("radarRange", null, 25, 300, 100, Tweaks.Meters, null, whole: true, own: true, hardMin: 5, hardMax: 3000);
            radarSize = Tweaks.Range("radarSize", null, 150, 400, 220, Tweaks.Whole, _ => radarDirty = true, whole: true, own: true, hardMin: 80, hardMax: 1000);
            radarShape = Tweaks.Choice("radarShape", null, new[] { "round", "square" }, 0, _ => radarDirty = true, own: true);
            radarTurn = Tweaks.Choice("radarTurn", null, new[] { "view", "north" }, 0, null, own: true);
            radarDot = Tweaks.Range("radarDot", null, 3, 14, 6, Tweaks.Whole, null, whole: true, own: true, hardMin: 2, hardMax: 40);
            radarOpacity = Tweaks.Range("radarOpacity", null, 0, 100, 88, Tweaks.Percent, _ => radarDirty = true, whole: true, own: true, hardMin: 0, hardMax: 100);
            radarHeight = Tweaks.Toggle("radarHeight", null, null, own: true);
            Pages.Add("esp", "radar", "radar", "radarMode", "radarShows", "radarRange", "radarSize", "radarShape", "radarTurn", "radarDot", "radarOpacity", "radarHeight");

            Tweaks.Every("esp", Tick);
            HarmonyHost.Group("espMinimap", () => HarmonyHost.Patch("esp.minimap", Features.Method("Minimap", "OnUpdate"),
                postfix: HarmonyHost.Own(typeof(Esp), nameof(AfterMinimap))), "esp.minimap");
        }

        private static Range ColorRow(string id, int def)
        {
            Range r = Tweaks.Choice(id, null, Palette, def, _ => Recolor(), own: true);
            r.Format = v => L.T("color." + Palette[Mathf.Clamp(Mathf.RoundToInt(v), 0, Palette.Length - 1)]);
            return r;
        }

        private static void Restring()
        {
            foreach (Thing t in known.Values) t.TextKey = int.MinValue;
            foreach (Thing t in objectiveThings) t.TextKey = int.MinValue;
        }

        private static void Recolor() { foreach (Label l in labels) l.Tint = Color.clear; }

        private static int Pick(Range r) => Mathf.RoundToInt(r.Value);

        // ---------- what is wanted ----------

        private static bool LabelWants(Kind k)
        {
            switch (k)
            {
                case Kind.Enemy: case Kind.Boss: return enemies.On;
                case Kind.Player: return players.On;
                case Kind.Pickup: return Pick(pickups) != 0;
                default: return objectives.On;
            }
        }

        private static bool PickupWanted(Thing t, int mode) => mode == 1 || (mode == 2 && t.Upgrade) || (mode == 3 && !t.Upgrade);

        private static bool RadarWants(Thing t)
        {
            switch (Pick(radarShows))
            {
                case 1: return LabelWants(t.Kind) && (t.Kind != Kind.Pickup || PickupWanted(t, Pick(pickups)));
                case 2: return t.Kind == Kind.Enemy || t.Kind == Kind.Boss;
                default: return true;
            }
        }

        private static bool AnyLabels => enemies.On || players.On || Pick(pickups) != 0 || objectives.On;

        private static Color ColorOf(Kind k)
        {
            Range r = k == Kind.Enemy ? cEnemy : k == Kind.Boss ? cBoss : k == Kind.Player ? cPlayer : k == Kind.Pickup ? cPickup : cObjective;
            return Colors[Mathf.Clamp(Pick(r), 0, Colors.Length - 1)];
        }

        // ---------- main loop ----------

        private static void Tick()
        {
            Player me = Player.LocalPlayer;
            Camera cam = PlayerLook.LocalCamera != null ? PlayerLook.LocalCamera : Camera.main;
            bool labelsOn = AnyLabels && me != null && cam != null;
            bool radarOn = radar.On && me != null;

            if (radarPanel == null && (radar.On || Hud.Editing)) BuildRadar();
            if (radarPanel != null)
            {
                radarPanel.Wanted = radarOn && Pick(radarMode) != 0;
                if (radarDirty) { radarDirty = false; BuildRadarBody(); }
            }

            if (!labelsOn && !radarOn)
            {
                HideAll();
                HideFrom(dots, 0);
                if (known.Count > 0 || objectiveThings.Count > 0) { known.Clear(); objectiveThings.Clear(); order.Clear(); }
                return;
            }

            Scan(me, labelsOn, radarOn);
            if (labelsOn) DrawLabels(me, cam); else HideAll();
            if (radarOn && Pick(radarMode) != 0) DrawRadar(me, cam); else HideFrom(dots, 0);
        }

        // ---------- finding things ----------

        private static void Scan(Player me, bool labelsOn, bool radarOn)
        {
            float now = Time.unscaledTime;
            bool all = radarOn && Pick(radarShows) == 0;
            bool changed = false;

            if ((enemies.On && labelsOn) || radarOn) { if (now >= nextEnemies) { nextEnemies = now + 0.3f; ScanEnemies(); changed = true; } }
            if ((players.On && labelsOn) || all) { if (now >= nextPlayers) { nextPlayers = now + 0.5f; ScanPlayers(me); changed = true; } }
            if ((Pick(pickups) != 0 && labelsOn) || all) { if (now >= nextPickups) { nextPickups = now + 1f; ScanPickups(); changed = true; } }
            if ((objectives.On && labelsOn) || all) { if (now >= nextObjectives) { nextObjectives = now + 0.5f; ScanObjectives(); changed = true; } }

            if (!changed && now < nextSort) return;
            nextSort = now + 0.25f;

            // Drop what is destroyed, or was missed by 4 of its own scans in a row.
            drop.Clear();
            foreach (var pair in known) if (pair.Value.Gone || scans - pair.Value.Seen > 40) drop.Add(pair.Key);
            foreach (Component c in drop) known.Remove(c);

            order.Clear();
            Vector3 from = me.transform.position;
            foreach (Thing t in known.Values) { t.Dist = Vector3.Distance(from, t.Middle); order.Add(t); }
            foreach (Thing t in objectiveThings) { t.Dist = Vector3.Distance(from, t.Middle); order.Add(t); }
            order.Sort(ByDistance);
        }

        private static readonly System.Comparison<Thing> ByDistance = (a, b) => a.Dist.CompareTo(b.Dist);

        private static Thing Keep(Component c, Kind kind, out bool fresh)
        {
            fresh = !known.TryGetValue(c, out Thing t);
            if (fresh)
            {
                t = new Thing { Kind = kind, At = c.transform };
                known[c] = t;
            }
            t.Kind = kind;
            t.Seen = scans;
            return t;
        }

        // Enemies with a brain, plus turrets and cores that stand alone with no brain.
        // Labels follow the core, which moves with the body even when the brain object stays put.
        private static void ScanEnemies()
        {
            scans++;
            foreach (EnemyBrain e in Object.FindObjectsByType<EnemyBrain>())
            {
                if (e == null) continue;
                if (!e.IsAlive) { known.Remove(e); continue; }
                Thing t = Keep(e, e.EnemyType == EnemyType.Boss ? Kind.Boss : Kind.Enemy, out bool fresh);
                if (!fresh) continue;
                t.Part = e.Core;
                t.Brain = e;
                t.Name = string.IsNullOrEmpty(e.SourceName) ? e.EnemyType.ToString() : e.SourceName;
                if (e.Core != null) t.At = e.Core.transform;
                Measure(t, e.transform, t.At);
            }
            foreach (EnemyCore c in Object.FindObjectsByType<EnemyCore>()) Alone(c);
            foreach (EnemyTurret c in Object.FindObjectsByType<EnemyTurret>()) Alone(c);
        }

        private static void Alone(EnemyPart p)
        {
            if (p == null || p.Brain != null) return;
            if (!p.IsAlive) { known.Remove(p); return; }
            Thing t = Keep(p, Kind.Enemy, out bool fresh);
            if (!fresh) return;
            t.Part = p;
            t.Name = p.gameObject.name.Replace("(Clone)", "").Trim();
            Measure(t, p.transform, p.transform);
        }

        private static void ScanPlayers(Player me)
        {
            scans++;
            foreach (Player p in GameManager.players)
            {
                if (p == null || p == me) continue;
                Thing t = Keep(p, Kind.Player, out bool fresh);
                if (!fresh) continue;
                t.Player = p;
                t.Name = p.Name;
                t.Center = Vector3.up;
                t.Half = 1f;
                t.Wide = 0.45f;
            }
        }

        private static void ScanPickups()
        {
            scans++;
            foreach (ClientCollectable c in Object.FindObjectsByType<ClientCollectable>())
            {
                if (c == null) continue;
                if (!c.gameObject.activeInHierarchy) { known.Remove(c); continue; }
                Thing t = Keep(c, Kind.Pickup, out bool fresh);
                if (!fresh) continue;
                t.Name = PickupName(c, out t.Upgrade);
                t.Center = Vector3.up * 0.3f;
                t.Half = 0.3f;
                t.Wide = 1f;
            }
        }

        private static void ScanObjectives()
        {
            int n = 0;
            foreach (Highlighter.Ping p in Highlighter.pings)
            {
                if (p == null || !p.isPersistent || !p.showInWorld) continue;
                Vector3 at = p.target == null ? p.localPosition
                    : p.isPositionOffset ? p.target.position + p.localPosition : p.target.TransformPoint(p.localPosition);
                if (n == objectiveThings.Count) objectiveThings.Add(new Thing { Kind = Kind.Objective, Half = 0.4f, Wide = 1f, Name = L.T("esp.objective") });
                objectiveThings[n++].Fixed = at;
            }
            if (objectiveThings.Count > n) objectiveThings.RemoveRange(n, objectiveThings.Count - n);
        }

        // Body size from its renderers, measured once when first seen.
        private static readonly List<Renderer> rendererBuffer = new List<Renderer>();
        private static void Measure(Thing t, Transform root, Transform anchor)
        {
            root.GetComponentsInChildren(false, rendererBuffer);
            bool any = false;
            Bounds b = default;
            foreach (Renderer r in rendererBuffer)
            {
                if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            rendererBuffer.Clear();
            if (!any || b.extents.y < 0.05f) { t.Center = Vector3.up; t.Half = 1f; t.Wide = 0.5f; return; }
            t.Center = b.center - anchor.position;
            t.Half = Mathf.Clamp(b.extents.y, 0.2f, 30f);
            t.Wide = Mathf.Clamp(Mathf.Max(b.extents.x, b.extents.z) / t.Half, 0.25f, 2f);
        }

        private static string PickupName(ClientCollectable c, out bool upgrade)
        {
            upgrade = false;
            switch (c)
            {
                case ResourceCollectable r: return r.Resource != null ? r.Resource.Name : L.T("esp.resource");
                case UpgradeCollectable _: upgrade = true; return L.T("esp.upgrade");
                case GearClientCollectable _: upgrade = true; return L.T("esp.gear");
                case AmmoCollectable _: return L.T("esp.ammo");
                case HealingCollectable _: return L.T("esp.healing");
                default: return L.T("esp.pickup");
            }
        }

        // ---------- labels ----------

        private static void Layers()
        {
            if (Hud.Labels == null) _ = Hud.Layer;
            if (lineLayer != null) return;
            lineLayer = Ui.Box(Hud.Labels, "Lines");
            Ui.Stretch(lineLayer);
            lineLayer.SetSiblingIndex(0);
            arrowLayer = Ui.Box(Hud.Labels, "Arrows");
            Ui.Stretch(arrowLayer);
        }

        private static void DrawLabels(Player me, Camera cam)
        {
            Layers();
            if (labelsDirty)
            {
                labelsDirty = false;
                foreach (Label l in labels)
                {
                    if (l.Root != null) Object.Destroy(l.Root.gameObject);
                    if (l.Box != null) foreach (Image b in l.Box) if (b != null) Object.Destroy(b.gameObject);
                }
                labels.Clear();
            }
            float scale = Hud.Scale, max = maxDistance.Value, alpha = opacity.Value / 100f;
            float sw = Screen.width, sh = Screen.height;
            Vector2 lineFrom = new Vector2(sw * 0.5f / scale, 0f);
            int limit = Mathf.RoundToInt(maxLabels.Value), pickMode = Pick(pickups), box = Pick(boxMode), tracers = Pick(tracerMode);
            bool boxed = Pick(labelStyle) == 0;
            int used = 0, usedLines = 0, usedArrows = 0;
            Vector3 from = me.transform.position;

            foreach (Thing t in order)
            {
                if (used >= limit) break;
                if (t.Gone || !LabelWants(t.Kind)) continue;
                if (t.Kind == Kind.Pickup && !PickupWanted(t, pickMode)) continue;
                if (t.Brain != null ? !t.Brain.IsAlive : t.Part != null && !t.Part.IsAlive) continue;
                float dist = Vector3.Distance(from, t.Middle);
                if (dist > max && t.Kind != Kind.Objective) continue;

                Color color = ColorOf(t.Kind);
                float a = alpha * (fade.On && t.Kind != Kind.Objective ? Mathf.Lerp(1f, 0.35f, dist / Mathf.Max(1f, max)) : 1f);
                color.a = a;

                Vector3 top = cam.WorldToScreenPoint(t.Top), mid = cam.WorldToScreenPoint(t.Middle);
                bool onScreen = mid.z > 0f && mid.x >= 0 && mid.y >= 0 && mid.x <= sw && mid.y <= sh;
                if (onScreen && (top.z <= 0f || top.y > sh - 40f)) top = new Vector3(mid.x, Mathf.Min(Mathf.Max(top.y, mid.y), sh - 40f), mid.z);
                if (!onScreen)
                {
                    if (offscreen.On && t.Kind != Kind.Enemy && t.Kind != Kind.Pickup)
                        DrawArrow(usedArrows++, cam, t.Middle, color, sw, sh, scale);
                    continue;
                }

                Label l = used < labels.Count ? labels[used] : NewLabel();
                used++;
                string text = TextFor(t, dist);
                if (!ReferenceEquals(text, l.Shown))
                {
                    l.Shown = text;
                    l.Text.text = text;
                    Vector2 size = l.Text.GetPreferredValues(text);
                    l.Root.sizeDelta = new Vector2(Mathf.Max(size.x + 14, 40), size.y + 6);
                }
                if (l.Tint != color)
                {
                    l.Tint = color;
                    l.Text.color = color;
                    l.Back.color = new Color(0.01f, 0.01f, 0.015f, backOpacity.Value / 100f * a);
                }
                if (l.Back.enabled != boxed) l.Back.enabled = boxed;
                l.Root.anchoredPosition = new Vector2(top.x / scale, top.y / scale + 4f);
                if (!l.Root.gameObject.activeSelf) l.Root.gameObject.SetActive(true);

                HealthBar(l, t, color);

                Vector3 bottom = cam.WorldToScreenPoint(t.Bottom);
                bool body = box != 0 && (t.Kind == Kind.Enemy || t.Kind == Kind.Boss || t.Kind == Kind.Player) && bottom.z > 0f;
                DrawBox(l, body ? box : 0, top / scale, bottom / scale, t.Wide, color);

                bool line = tracers == 2 || (tracers == 1 && (t.Kind == Kind.Enemy || t.Kind == Kind.Boss));
                if (line && bottom.z > 0f) DrawLine(usedLines++, lineFrom, new Vector2(bottom.x / scale, bottom.y / scale), color);
            }
            HideFrom(labels, used);
            HideFrom(lines, usedLines);
            HideFrom(arrows, usedArrows);
        }

        // Text is only rebuilt when the shown numbers change.
        private static string TextFor(Thing t, float dist)
        {
            int mode = Pick(textMode);
            int meters = mode != 1 ? Mathf.RoundToInt(dist) : -1;
            float h = Health(t);
            int hp = Pick(healthMode) == 1 && h >= 0f ? Mathf.RoundToInt(h * 100f) : -1;
            int key = meters * 1000 + hp;
            if (key == t.TextKey && t.Text != null) return t.Text;
            t.TextKey = key;
            string line = mode == 2 ? "" : t.Name ?? "";
            if (meters >= 0) line = line.Length > 0 ? line + "  " + meters + " m" : meters + " m";
            if (hp >= 0) line += "\n" + hp + "%";
            t.Text = line;
            return line;
        }

        // 0 to 1, or below 0 when the thing has no health.
        // Enemies: the core plus its living shell parts, the same sum the game uses for boss health bars.
        // (The game only keeps that value up to date for enemies that show a bar, so it is added up here.)
        private static float Health(Thing t)
        {
            if (t.Brain != null)
            {
                EnemyPart core = t.Brain.Core;
                if (core == null) return -1f;
                bool coreOnly = t.Brain.EnemyClass != null && t.Brain.EnemyClass.config.onlyUseCoreHealthForHealthbar;
                float hp = 0f, max = 0f;
                if (coreOnly) { hp = core.IsAlive ? core.Health : 0f; max = core.MaxHealth; }
                else Sum(core, ref hp, ref max, 0);
                if (max > t.MaxHp) t.MaxHp = max;
                max = t.MaxHp;
                return max > 0f ? Mathf.Clamp01(hp / max) : -1f;
            }
            if (t.Part != null && t.Part.MaxHealth > 0f) return Mathf.Clamp01(t.Part.Health / t.Part.MaxHealth);
            if (t.Player != null && t.Player.MaxHealth > 0f) return Mathf.Clamp01(t.Player.Health / t.Player.MaxHealth);
            return -1f;
        }

        private static void Sum(IEnemyComponent c, ref float hp, ref float max, int depth)
        {
            if (c == null || depth > 12) return;
            if (c is EnemyPart p)
            {
                max += p.MaxHealth;
                if (c.IsAlive) hp += Mathf.Max(0f, p.Health);
            }
            var children = c.ChildComponents;
            if (children == null) return;
            for (int i = 0; i < children.Count; i++)
            {
                IEnemyComponent child = children[i];
                if (child != null && (child.ComponentType & EnemyComponentType.Shell) != 0) Sum(child, ref hp, ref max, depth + 1);
            }
        }

        private static void HealthBar(Label l, Thing t, Color color)
        {
            float hp = Health(t);
            bool show = Pick(healthMode) == 2 && hp >= 0f;
            if (!show) { if (l.Bar != null && l.Bar.gameObject.activeSelf) l.Bar.gameObject.SetActive(false); return; }
            if (l.Bar == null)
            {
                var back = Ui.Rect(l.Root, new Color(0f, 0f, 0f, 0.6f), "Health");
                l.Bar = back.rectTransform;
                l.Bar.anchorMin = l.Bar.anchorMax = new Vector2(0.5f, 0f);
                l.Bar.pivot = new Vector2(0.5f, 1f);
                l.Bar.sizeDelta = new Vector2(44f, 4f);
                l.Bar.anchoredPosition = new Vector2(0f, -2f);
                l.Fill = Ui.Rect(l.Bar, Color.white, "Fill");
                l.Fill.rectTransform.anchorMin = Vector2.zero; l.Fill.rectTransform.anchorMax = Vector2.one;
                l.Fill.rectTransform.offsetMin = l.Fill.rectTransform.offsetMax = Vector2.zero;
            }
            if (!l.Bar.gameObject.activeSelf) l.Bar.gameObject.SetActive(true);
            l.Fill.rectTransform.anchorMax = new Vector2(hp, 1f);
            Color c = Color.Lerp(new Color(1f, 0.25f, 0.25f), new Color(0.43f, 1f, 0.54f), hp);
            c.a = color.a;
            l.Fill.color = c;
        }

        // Box from the body's top and bottom on screen. "corners" draws only the four corners.
        private static void DrawBox(Label l, int mode, Vector3 top, Vector3 bottom, float wide, Color color)
        {
            if (mode == 0)
            {
                if (l.Box != null) foreach (Image i in l.Box) if (i.gameObject.activeSelf) i.gameObject.SetActive(false);
                return;
            }
            if (l.Box == null)
            {
                l.Box = new Image[8];
                for (int i = 0; i < 8; i++)
                {
                    l.Box[i] = Ui.Rect(lineLayer, Color.white, "Box");
                    l.Box[i].rectTransform.anchorMin = l.Box[i].rectTransform.anchorMax = Vector2.zero;
                    l.Box[i].rectTransform.pivot = Vector2.zero;
                }
            }
            float h = Mathf.Max(6f, top.y - bottom.y), w = Mathf.Max(6f, h * wide), x = (top.x + bottom.x) * 0.5f - w * 0.5f, y = bottom.y;
            bool corners = mode == 2;
            float th = 1.5f, cw = corners ? w * 0.28f : w, ch = corners ? h * 0.22f : h;
            // In "box" mode the first four make the full frame and the last four are hidden.
            Seg(l.Box[0], x, y + h - th, cw, th, color, true);
            Seg(l.Box[1], x + w - cw, y + h - th, cw, th, color, corners);
            Seg(l.Box[2], x, y, cw, th, color, true);
            Seg(l.Box[3], x + w - cw, y, cw, th, color, corners);
            Seg(l.Box[4], x, y + h - ch, th, ch, color, true);
            Seg(l.Box[5], x, y, th, ch, color, corners);
            Seg(l.Box[6], x + w - th, y + h - ch, th, ch, color, true);
            Seg(l.Box[7], x + w - th, y, th, ch, color, corners);
        }

        private static void Seg(Image i, float x, float y, float w, float h, Color c, bool show)
        {
            if (!show) { if (i.gameObject.activeSelf) i.gameObject.SetActive(false); return; }
            i.rectTransform.anchoredPosition = new Vector2(x, y);
            i.rectTransform.sizeDelta = new Vector2(w, h);
            i.color = c;
            if (!i.gameObject.activeSelf) i.gameObject.SetActive(true);
        }

        private static void DrawLine(int index, Vector2 a, Vector2 b, Color color)
        {
            Image line;
            if (index < lines.Count) line = lines[index];
            else
            {
                line = Ui.Rect(lineLayer, Color.white, "Line");
                line.rectTransform.anchorMin = line.rectTransform.anchorMax = Vector2.zero;
                line.rectTransform.pivot = new Vector2(0f, 0.5f);
                lines.Add(line);
            }
            Vector2 d = b - a;
            line.rectTransform.anchoredPosition = a;
            line.rectTransform.sizeDelta = new Vector2(d.magnitude, 1.5f);
            line.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            color.a *= 0.7f;
            line.color = color;
            if (!line.gameObject.activeSelf) line.gameObject.SetActive(true);
        }

        // A diamond at the screen edge, toward something you cannot see.
        private static void DrawArrow(int index, Camera cam, Vector3 world, Color color, float sw, float sh, float scale)
        {
            Image arrow;
            if (index < arrows.Count) arrow = arrows[index];
            else
            {
                arrow = Ui.Rect(arrowLayer, Color.white, "Arrow");
                arrow.rectTransform.anchorMin = arrow.rectTransform.anchorMax = Vector2.zero;
                arrow.rectTransform.sizeDelta = new Vector2(12f, 12f);
                arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                arrows.Add(arrow);
            }
            Vector3 local = cam.transform.InverseTransformPoint(world);
            Vector2 dir = new Vector2(local.x, local.y);
            if (dir.sqrMagnitude < 0.0001f) dir = local.z < 0f ? Vector2.down : Vector2.up;
            dir.Normalize();
            Vector2 center = new Vector2(sw, sh) * 0.5f / scale, half = center - new Vector2(30f, 30f);
            float k = Mathf.Min(Mathf.Abs(dir.x) > 0.0001f ? half.x / Mathf.Abs(dir.x) : float.MaxValue,
                                Mathf.Abs(dir.y) > 0.0001f ? half.y / Mathf.Abs(dir.y) : float.MaxValue);
            arrow.rectTransform.anchoredPosition = center + dir * k;
            arrow.color = color;
            if (!arrow.gameObject.activeSelf) arrow.gameObject.SetActive(true);
        }

        private static Label NewLabel()
        {
            var box = Ui.Box(Hud.Labels, "Label");
            box.anchorMin = box.anchorMax = Vector2.zero;
            box.pivot = new Vector2(0.5f, 0f);
            var back = Ui.Rect(box, new Color(0.01f, 0.01f, 0.015f, 0.85f), "Back");
            Ui.Stretch(back.rectTransform);
            var text = Ui.Text(box, "", labelSize.Value, Theme.Text, TextAlignmentOptions.Center, bold: true);
            Ui.Stretch(text.rectTransform, 7, 3, 7, 3);
            var l = new Label { Root = box, Back = back, Text = text, Tint = Color.clear };
            labels.Add(l);
            return l;
        }

        private static void HideFrom(List<Label> list, int from)
        {
            for (int i = from; i < list.Count; i++)
            {
                Label l = list[i];
                if (l.Root != null && l.Root.gameObject.activeSelf) l.Root.gameObject.SetActive(false);
                if (l.Box != null) foreach (Image b in l.Box) if (b != null && b.gameObject.activeSelf) b.gameObject.SetActive(false);
            }
        }

        private static void HideFrom(List<Image> list, int from)
        {
            for (int i = from; i < list.Count; i++)
                if (list[i] != null && list[i].gameObject.activeSelf) list[i].gameObject.SetActive(false);
        }

        private static void HideAll()
        {
            HideFrom(labels, 0);
            HideFrom(lines, 0);
            HideFrom(arrows, 0);
        }

        // ---------- radar ----------

        private static void Sprites()
        {
            if (circle != null) return;
            circle = MakeCircle(64, 0f);
            ring = MakeCircle(128, 0.03f);
        }

        // A white disc, or a thin ring when ringWidth > 0 (as a share of the size), with soft edges.
        private static Sprite MakeCircle(int size, float ringWidth)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            float r = size * 0.5f - 1f, w = ringWidth * size;
            Vector2 c = new Vector2(size * 0.5f, size * 0.5f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), c);
                    float a = Mathf.Clamp01(r - d + 0.5f);
                    if (w > 0f) a *= Mathf.Clamp01(d - (r - w) + 0.5f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static void BuildRadar()
        {
            float size = radarSize.Value;
            radarPanel = Hud.AddPanel("radar", new Vector2(40, 300), new Vector2(size, size));
            BuildRadarBody();
        }

        // The radar's insides, rebuilt when its shape, size or opacity changes.
        private static void BuildRadarBody()
        {
            if (radarPanel == null) return;
            Sprites();
            float size = radarSize.Value;
            radarPanel.Root.sizeDelta = new Vector2(size, size);
            Hud.Place(radarPanel);
            if (radarBody != null) Object.Destroy(radarBody.gameObject);
            dots.Clear();

            bool round = Pick(radarShape) == 0;
            radarBody = Ui.Box(radarPanel.Root, "Body");
            Ui.Stretch(radarBody);
            radarBody.SetSiblingIndex(0);

            Color back = Theme.Panel;
            back.a = radarOpacity.Value / 100f;
            var fill = Ui.Rect(radarBody, back, "Back");
            Ui.Stretch(fill.rectTransform);
            if (round)
            {
                fill.sprite = circle;
                var edge = Ui.Rect(radarBody, Theme.LineDim, "Edge");
                edge.sprite = ring;
                Ui.Stretch(edge.rectTransform);
                var mid = Ui.Rect(radarBody, Theme.LineFaint, "Half range");
                mid.sprite = ring;
                mid.rectTransform.anchorMin = new Vector2(0.25f, 0.25f); mid.rectTransform.anchorMax = new Vector2(0.75f, 0.75f);
                mid.rectTransform.offsetMin = mid.rectTransform.offsetMax = Vector2.zero;
            }
            else Ui.Frame(radarBody, Theme.LineDim, 1f);
            Cross(new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, 1));
            Cross(new Vector2(0.5f, 0), new Vector2(0.5f, 1), new Vector2(1, 0));

            radarField = Ui.Box(radarBody, "Dots");
            Ui.Stretch(radarField);
            if (round)
            {
                var maskImage = radarField.gameObject.AddComponent<Image>();
                maskImage.sprite = circle;
                maskImage.raycastTarget = false;
                radarField.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            }

            radarMe = Ui.Rect(radarBody, Theme.Text, "Me");
            radarMe.rectTransform.anchorMin = radarMe.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            radarMe.rectTransform.sizeDelta = new Vector2(6, 12);
        }

        private static void Cross(Vector2 min, Vector2 max, Vector2 size)
        {
            var line = Ui.Rect(radarBody, Theme.LineFaint, "Cross");
            line.rectTransform.anchorMin = min; line.rectTransform.anchorMax = max;
            line.rectTransform.sizeDelta = size;
        }

        private static void DrawRadar(Player me, Camera cam)
        {
            if (radarField == null) return;
            Vector3 center = me.transform.position;
            Vector3 fwd = cam != null ? cam.transform.forward : me.transform.forward;
            float yaw = Mathf.Atan2(fwd.x, fwd.z);
            bool turn = Pick(radarTurn) == 0, round = Pick(radarShape) == 0;
            float rot = turn ? -yaw : 0f;
            float cos = Mathf.Cos(rot), sin = Mathf.Sin(rot);
            radarMe.rectTransform.localRotation = Quaternion.Euler(0f, 0f, turn ? 0f : -yaw * Mathf.Rad2Deg);

            float half = radarPanel.Root.sizeDelta.x * 0.5f - 4f, range = Mathf.Max(1f, radarRange.Value), dot = radarDot.Value;
            int used = 0;
            foreach (Thing t in order)
            {
                if (t.Gone || !RadarWants(t)) continue;
                Vector3 d = t.Middle - center;
                float x = d.x * cos - d.z * sin, y = d.x * sin + d.z * cos;
                Vector2 p = new Vector2(x, y) / range * half;
                float reach = round ? p.magnitude : Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y));
                if (reach > half)
                {
                    if (t.Kind != Kind.Objective) continue;
                    p *= half / reach;   // objectives stay on the edge
                }
                Image img = used < dots.Count ? dots[used] : NewDot();
                used++;
                Color c = ColorOf(t.Kind);
                float s = t.Kind == Kind.Boss ? dot + 4f : t.Kind == Kind.Objective ? dot + 3f : dot;
                if (radarHeight.On && Mathf.Abs(d.y) > 4f) { c.a = 0.45f; s *= 0.75f; }
                img.color = c;
                img.rectTransform.sizeDelta = new Vector2(s, s);
                img.rectTransform.anchoredPosition = p;
                bool diamond = t.Kind == Kind.Objective;
                img.rectTransform.localRotation = diamond ? Quaternion.Euler(0, 0, 45f) : Quaternion.identity;
                img.sprite = diamond ? null : circle;
                if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
            }
            HideFrom(dots, used);
        }

        // ---------- dots on the game's minimap ----------

        private static readonly List<Image> mapDots = new List<Image>();
        private static RectTransform mapLayer;
        private static System.Reflection.FieldInfo minPosField, maxPosField;

        // Runs right after the game moves its minimap. The dots are children of the map image, so the
        // game's own turning, zoom, fullscreen view and round edge apply to them.
        private static void AfterMinimap(RawImage ___mapRenderer)
        {
            bool want = radar.On && Pick(radarMode) != 1 && Player.LocalPlayer != null && ___mapRenderer != null && ___mapRenderer.texture != null;
            if (!want) { HideFrom(mapDots, 0); return; }
            if (minPosField == null)
            {
                minPosField = Features.Member("Minimap", "minPos") as System.Reflection.FieldInfo;
                maxPosField = Features.Member("Minimap", "maxPos") as System.Reflection.FieldInfo;
                if (minPosField == null || maxPosField == null) return;
            }
            RectTransform map = ___mapRenderer.rectTransform;
            if (mapLayer == null || mapLayer.parent != map)
            {
                if (mapLayer != null) Object.Destroy(mapLayer.gameObject);
                mapDots.Clear();
                mapLayer = Ui.Box(map, "Mycelium dots");
                Ui.Stretch(mapLayer);
            }
            Sprites();
            Vector2 min = (Vector2)minPosField.GetValue(null), max = (Vector2)maxPosField.GetValue(null);
            Rect r = map.rect;
            Vector2 pivot = map.pivot;
            float zoom = Mathf.Max(0.0001f, map.localScale.x), dot = radarDot.Value;
            Vector3 me = Player.LocalPlayer.transform.position;
            int used = 0;
            foreach (Thing t in order)
            {
                if (t.Gone || !RadarWants(t)) continue;
                Vector3 w = t.Middle;
                float u = Mathf.InverseLerp(min.x, max.x, w.x), v = Mathf.InverseLerp(min.y, max.y, w.z);
                Image img = used < mapDots.Count ? mapDots[used] : NewMapDot();
                used++;
                Color c = ColorOf(t.Kind);
                float s = t.Kind == Kind.Boss ? dot + 4f : t.Kind == Kind.Objective ? dot + 3f : dot;
                if (radarHeight.On && Mathf.Abs(w.y - me.y) > 4f) { c.a = 0.45f; s *= 0.75f; }
                img.color = c;
                img.rectTransform.sizeDelta = new Vector2(s, s);
                img.rectTransform.localScale = Vector3.one / zoom;
                img.rectTransform.anchoredPosition = new Vector2((u - pivot.x) * r.width, (v - pivot.y) * r.height);
                if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
            }
            HideFrom(mapDots, used);
        }

        private static Image NewMapDot()
        {
            var img = Ui.Rect(mapLayer, Color.white, "Dot");
            img.sprite = circle;
            img.rectTransform.anchorMin = img.rectTransform.anchorMax = Vector2.zero;
            img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            mapDots.Add(img);
            return img;
        }

        private static Image NewDot()
        {
            var img = Ui.Rect(radarField, Color.white, "Dot");
            img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            dots.Add(img);
            return img;
        }
    }
}
