using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Mycelium
{
    // A switch in the menu. Its name is locale key "f.<id>", its hint "f.<id>.d".
    internal sealed class Toggle
    {
        public string Id;
        public string Feature;     // target feature that must be available, or null for Mycelium's own options
        public bool Shared;        // changes enemies, the world or other players: obeys "Don't affect co-op"
        public bool Patch;         // works through a Harmony patch (shown only with "Show patch labels")
        public bool Own;           // Mycelium's own option: always remembered
        public bool Saved;         // the player's choice
        public bool On => Saved && !Tweaks.Skipped(Shared);
        public Action<bool> Apply; // turn the effect on or off
        public Action Tick;        // runs every frame while on
        public string Name => L.T("f." + Id);
    }

    // A slider or a choice. Default means no change.
    internal sealed class Range
    {
        public string Id;
        public string Feature;
        public bool Shared, Patch, Own;
        public float Min, Max;           // the slider's range
        public float HardMin, HardMax;   // what can be typed. Equal to Min and Max unless Open is used.
        public float Default, SavedValue;
        public float Value => Tweaks.Skipped(Shared) ? Default : SavedValue;
        public bool Whole;
        public string[] Options;         // a choice: the value is an index into this
        public Func<float, string> Format;
        public Action<float> Apply;
        public Func<int, UnityEngine.Sprite> Icon;       // the game's picture for each option, if it has one
        public Func<int, UnityEngine.Color> IconTint;
        public bool BigList;                             // always pick from the big list, even when short
        public string Name => L.T("f." + Id);
        public bool Choice => Options != null;
        public bool Changed => Math.Abs(Value - Default) > 0.0001f;
        public float Step => Whole || Choice ? 1f : Max - Min > 20f ? 1f : 0.1f;
        public bool PastRange => Value > Max + 0.0001f || Value < Min - 0.0001f;
    }

    // Every switch and slider, with saved values, hotkeys and the "Don't affect co-op" rule.
    internal static class Tweaks
    {
        private static readonly Dictionary<string, Toggle> toggles = new Dictionary<string, Toggle>();
        private static readonly Dictionary<string, Range> ranges = new Dictionary<string, Range>();
        private static bool skipShared;
        private static float nextCheck;

        // Set by OwnOptions. When on and another player is here, shared tweaks are skipped.
        public static Toggle CoopSafe;

        // Feature code that runs every frame, like keeping ability charges full.
        private static readonly List<(string id, Action run)> ticks = new List<(string, Action)>();
        public static void Every(string id, Action run) => ticks.Add((id, run));

        public static IEnumerable<Toggle> Toggles => toggles.Values;
        public static IEnumerable<Range> Ranges => ranges.Values;
        public static Toggle FindToggle(string id) => id != null && toggles.TryGetValue(id, out var t) ? t : null;
        public static Range FindRange(string id) => id != null && ranges.TryGetValue(id, out var r) ? r : null;

        public static bool Skipped(bool shared) => shared && skipShared;

        public static Toggle Toggle(string id, string feature, Action<bool> apply, Action tick = null,
            bool shared = false, bool patch = false, bool own = false)
        {
            var t = new Toggle { Id = id, Feature = feature, Apply = apply, Tick = tick, Shared = shared, Patch = patch, Own = own };
            toggles[id] = t;
            Hotkeys.Register(id, "", () => Set(t, !t.Saved, "hotkey"), () => t.On, "f." + id);
            t.Saved = Start(t);
            return t;
        }

        // open lets typed values go past the slider, down to hardMin and up to hardMax.
        public static Range Range(string id, string feature, float min, float max, float def, Func<float, string> format,
            Action<float> apply, bool whole = false, bool shared = false, bool patch = false, bool own = false,
            float hardMin = float.NaN, float hardMax = float.NaN)
        {
            var r = new Range
            {
                Id = id, Feature = feature, Min = min, Max = max, Default = def, Format = format, Apply = apply,
                Whole = whole, Shared = shared, Patch = patch, Own = own,
                HardMin = float.IsNaN(hardMin) ? min : hardMin, HardMax = float.IsNaN(hardMax) ? max : hardMax,
            };
            r.SavedValue = Start(r);
            ranges[id] = r;
            Hotkeys.AddSlider(id, () => r.Name, by => Press(r, by), () => r.Format(r.Value), () => r.Changed);
            return r;
        }

        public static Range Choice(string id, string feature, string[] options, int def, Action<float> apply,
            bool shared = false, bool patch = false, bool own = false)
        {
            var r = new Range
            {
                Id = id, Feature = feature, Min = 0, Max = options.Length - 1, HardMin = 0, HardMax = options.Length - 1,
                Default = def, Options = options, Whole = true, Apply = apply, Shared = shared, Patch = patch, Own = own,
            };
            r.Format = v => L.T("opt." + id + "." + options[Mathf.Clamp(Mathf.RoundToInt(v), 0, options.Length - 1)]);
            r.SavedValue = Start(r);
            ranges[id] = r;
            Hotkeys.AddPicker(id, () => r.Name, () => Press(r, 1), () => r.Format(r.Value), () => r.Changed);
            return r;
        }

        // Own options are always remembered. Others only when "Keep switches on" is set.
        private static bool Start(Toggle t)
        {
            bool has = Settings.Data.Values.TryGetValue(t.Id, out float v);
            return has && v > 0.5f && (t.Own || Settings.Data.KeepOn);
        }

        private static float Start(Range r) =>
            Settings.Data.Values.TryGetValue(r.Id, out float v) && (r.Own || Settings.Data.KeepOn) ? Clean(r, v) : r.Default;

        // In the allowed range, whole if it has to be, and always a real number.
        public static float Clean(Range r, float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return r.Default;
            v = Mathf.Clamp(v, r.HardMin, r.HardMax);
            return r.Whole ? Mathf.Round(v) : v;
        }

        // A slider or picker key. It follows the same limits as the row, and says the new value.
        private static void Press(Range r, int by)
        {
            string why = Blocked(r.Feature, r.Shared);
            if (why == null) Nudge(r, by, 1f);
            MenuPanel.Status(r.Name + ": " + (why ?? r.Format(r.Value)));
        }

        // One step down or up. Pickers wrap around at both ends. fine is 0.1 for Shift + wheel.
        public static void Nudge(Range r, int by, float fine)
        {
            if (r.Choice)
            {
                Set(r, Mathf.Repeat(Mathf.Round(r.SavedValue) + by, r.Max + 1f), true);
                return;
            }
            float s = r.Whole ? 1f : r.Step * fine;
            float to = Mathf.Round((r.SavedValue + by * s) / s) * s;
            Set(r, to, true);
        }

        // Why this cannot be used right now, or null if it can.
        // Features that only work on the host's game. A guest sees why the row is off.
        public static readonly HashSet<string> HostOnly = new HashSet<string>();

        public static string Blocked(string feature, bool shared)
        {
            if (!Features.On(feature)) return Features.Reason(feature);
            if (feature != null && HostOnly.Contains(feature) && Session.Mode == SessionMode.Guest) return L.T("ui.needsHost");
            if (Skipped(shared)) return L.T("ui.coopSkipped");
            return null;
        }

        // Past values of rows you changed, newest last, for "Undo last change".
        private static readonly List<(string id, float value, float time)> history = new List<(string, float, float)>();
        private static bool undoing;

        private static void Remember(string id, float old)
        {
            if (undoing) return;
            // A slider drag sends many changes. Within 1.5 s they count as one, kept from before the first.
            if (history.Count > 0 && history[history.Count - 1].id == id && Time.unscaledTime - history[history.Count - 1].time < 1.5f)
            {
                var last = history[history.Count - 1];
                history[history.Count - 1] = (id, last.value, Time.unscaledTime);
                return;
            }
            history.Add((id, old, Time.unscaledTime));
            if (history.Count > 50) history.RemoveAt(0);
        }

        public static void Undo()
        {
            if (history.Count == 0) { MenuPanel.Status(L.T("ui.nothingToUndo")); return; }
            var (id, value, _) = history[history.Count - 1];
            history.RemoveAt(history.Count - 1);
            undoing = true;
            try
            {
                if (toggles.TryGetValue(id, out Toggle t)) Set(t, value > 0.5f, "undo");
                else if (ranges.TryGetValue(id, out Range r)) Set(r, value, true);
            }
            finally { undoing = false; }
        }

        public static void Set(Toggle t, bool on, string by = "menu")
        {
            if (on && !Features.On(t.Feature))
            {
                Log.Info("Tweaks", t.Id + " can't turn on: " + Features.Reason(t.Feature));
                return;
            }
            if (t.Saved == on) return;
            Remember(t.Id, t.Saved ? 1f : 0f);
            t.Saved = on;
            Save(t.Id, on ? 1f : 0f);
            if (!Skipped(t.Shared)) Run(t, on);
            Log.Info("Tweaks", t.Id + (on ? " on" : " off") + " (" + by + ")");
            MenuPanel.Status(t.Name + " " + L.T(on ? "ui.on" : "ui.off").ToLowerInvariant());
            if (t == CoopSafe) Check();
        }

        public static void Set(Range r, float value, bool save)
        {
            if (!Features.On(r.Feature)) return;
            float old = r.SavedValue;
            r.SavedValue = Clean(r, value);
            if (save && Math.Abs(old - r.SavedValue) > 0.00001f) Remember(r.Id, old);
            if (!Skipped(r.Shared)) Run(r);
            if (!save) return;
            Save(r.Id, r.SavedValue);
            Log.Info("Tweaks", r.Id + " set to " + r.SavedValue.ToString("0.###", CultureInfo.InvariantCulture));
            MenuPanel.Status(string.Format(L.T("ui.setTo"), r.Name, r.Format(r.SavedValue)));
        }

        // Applies every saved choice once the game is ready. Own options and kept switches start here.
        public static void ApplyAll()
        {
            foreach (var t in toggles.Values) if (t.Saved && !Skipped(t.Shared)) Run(t, true);
            foreach (var r in ranges.Values) if (Math.Abs(r.SavedValue - r.Default) > 0.0001f && !Skipped(r.Shared)) Run(r);
        }

        public static void Tick()
        {
            if (Time.unscaledTime >= nextCheck) Check();
            foreach (var t in toggles.Values)
                if (t.On && t.Tick != null) Safe(t.Id, t.Tick);
            foreach (var (id, run) in ticks) Safe(id, run);
        }

        // Once a second: should shared tweaks be skipped right now?
        private static void Check()
        {
            nextCheck = Time.unscaledTime + 1f;
            bool skip = CoopSafe != null && CoopSafe.Saved && Session.Others;
            if (skip == skipShared) return;
            skipShared = skip;
            Log.Info("Tweaks", skip ? "Another player is here and Don't affect co-op is on: shared tweaks skipped" : "Shared tweaks active again");
            foreach (var t in toggles.Values)
                if (t.Shared && t.Saved) Run(t, !skip);
            foreach (var r in ranges.Values)
                if (r.Shared && Math.Abs(r.SavedValue - r.Default) > 0.0001f) Safe(r.Id, () => r.Apply(skip ? r.Default : r.SavedValue));
            if (MenuPanel.Open) MenuPanel.Refresh();
        }

        private static void Run(Toggle t, bool on)
        {
            if (t.Apply != null && Features.On(t.Feature)) Safe(t.Id, () => t.Apply(on));
        }

        private static void Run(Range r)
        {
            if (r.Apply != null && Features.On(r.Feature)) Safe(r.Id, () => r.Apply(r.Value));
        }

        private static void Save(string id, float value)
        {
            Settings.Data.Values[id] = value;
            Settings.Save();
        }

        private static readonly HashSet<string> failing = new HashSet<string>();

        private static void Safe(string id, Action a)
        {
            try { a(); failing.Remove(id); }
            catch (Exception ex)
            {
                if (failing.Add(id)) Log.Error("Tweaks", id + " failed: " + ex);
            }
        }

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // "x1.5", "x50", "x0.25"
        public static string Times(float v) => "x" + v.ToString("0.##", Inv);
        public static string Whole(float v) => Mathf.RoundToInt(v).ToString(Inv);
        public static string Percent(float v) => Mathf.RoundToInt(v).ToString(Inv) + "%";
        public static string Meters(float v) => Mathf.RoundToInt(v).ToString(Inv) + " m";
    }
}
