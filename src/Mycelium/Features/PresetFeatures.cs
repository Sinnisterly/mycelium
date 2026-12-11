using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace Mycelium
{
    // System tab, Presets part: save every switch and slider to a slot and load it back.
    // Also the language picker. Language packs are Locales\xx.json next to the game.
    internal static class PresetFeatures
    {
        private static Range slot, language;
        private static string[] languages;

        // Menu settings that belong to you, not to a preset.
        private static readonly HashSet<string> notInPresets = new HashSet<string>
        {
            "presetSlot", "language", "coopSafe", "modFlag", "keepOn", "patchLabels", "menuBackdrop", "uiScale",
            "backupsKeep", "pickBackup", "spotSlot", "browseGear", "browseUpgrade", "modifierPick",
        };

        // Which slots have a file. Checked once and after each save, not every frame.
        private static bool[] filled;
        private static bool Filled(int n)
        {
            if (filled == null) { filled = new bool[6]; for (int i = 1; i <= 5; i++) filled[i] = System.IO.File.Exists(File(i)); }
            return filled[n];
        }

        private static string Folder => Path.Combine(Log.Folder, "presets");
        private static string File(int n) => Path.Combine(Folder, "preset" + n + ".json");

        public static void Init()
        {
            slot = Tweaks.Choice("presetSlot", null, new[] { "1", "2", "3", "4", "5" }, 0, null, own: true);
            slot.Format = v => { int n = Mathf.RoundToInt(v) + 1; return n + (Filled(n) ? "" : " (" + L.T("ui.slotEmpty") + ")"); };
            Pages.Action("savePreset", null, Save, "ui.save");
            Pages.Action("loadPreset", null, Load, "ui.load");
            Pages.Add("system", "presets", "presetSlot", "savePreset", "loadPreset");

            languages = L.Languages();
            language = Tweaks.Choice("language", null, languages, 0, SetLanguage, own: true);
            language.Format = v => languages[Mathf.Clamp(Mathf.RoundToInt(v), 0, languages.Length - 1)];
            language.SavedValue = Math.Max(0, Array.IndexOf(languages, Settings.Data.Language));
            Pages.Action("exportLanguage", null, () => MenuPanel.Status(string.Format(L.T("ui.exported"), L.ExportEnglish())), "ui.run");
            Pages.Add("system", "settings", "language", "exportLanguage");
        }

        private static void SetLanguage(float v)
        {
            string pick = languages[Mathf.Clamp(Mathf.RoundToInt(v), 0, languages.Length - 1)];
            if (pick == Settings.Data.Language) return;
            Settings.Data.Language = pick;
            Settings.Save();
            L.Init(pick);
            MenuPanel.Status(L.T("ui.languageSet"));
        }

        private static void Save()
        {
            int n = Mathf.RoundToInt(slot.Value) + 1;
            var values = new Dictionary<string, float>();
            foreach (Toggle t in Tweaks.Toggles) if (!notInPresets.Contains(t.Id)) values[t.Id] = t.Saved ? 1f : 0f;
            foreach (Range r in Tweaks.Ranges) if (!notInPresets.Contains(r.Id)) values[r.Id] = r.SavedValue;
            try
            {
                Directory.CreateDirectory(Folder);
                System.IO.File.WriteAllText(File(n), JsonConvert.SerializeObject(values, Formatting.Indented));
                filled = null;
                MenuPanel.Status(string.Format(L.T("ui.presetSaved"), n));
            }
            catch (Exception ex) { Log.Warn("Presets", "Could not save preset " + n + ": " + ex.Message); }
        }

        // Rows the preset does not mention go back to off or default, so loading gives the same menu every time.
        private static void Load()
        {
            int n = Mathf.RoundToInt(slot.Value) + 1;
            Dictionary<string, float> values;
            try { values = JsonConvert.DeserializeObject<Dictionary<string, float>>(System.IO.File.ReadAllText(File(n))); }
            catch (Exception) { MenuPanel.Status(string.Format(L.T("ui.presetMissing"), n)); return; }
            foreach (Toggle t in Tweaks.Toggles.ToList())
            {
                if (notInPresets.Contains(t.Id)) continue;
                bool on = values.TryGetValue(t.Id, out float v) && v > 0.5f;
                if (on != t.Saved) Tweaks.Set(t, on, "preset");
            }
            foreach (Range r in Tweaks.Ranges.ToList())
            {
                if (notInPresets.Contains(r.Id)) continue;
                float v = values.TryGetValue(r.Id, out float saved) ? saved : r.Default;
                if (Math.Abs(v - r.SavedValue) > 0.00001f) Tweaks.Set(r, v, true);
            }
            Log.Info("Presets", "Loaded preset " + n);
            MenuPanel.Status(string.Format(L.T("ui.presetLoaded"), n));
        }
    }
}
