using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace Mycelium
{
    internal sealed class SettingsData
    {
        public int Version = Settings.CurrentVersion;
        public string Language = "en";
        [JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
        public LogLevel LogLevel = LogLevel.Info;
        public bool KeepOn;                        // switches stay on between game starts
        public string LastTab = "player";
        public Dictionary<string, string> LastPart = new Dictionary<string, string>(); // by tab
        public Dictionary<string, string> Hotkeys = new Dictionary<string, string>();
        public List<string> Pinned = new List<string>();          // rows shown on the F7 quick panel
        public Dictionary<string, float> Values = new Dictionary<string, float>();
        public Dictionary<string, float[]> Positions = new Dictionary<string, float[]>(); // HUD panels
        public Dictionary<string, string> Texts = new Dictionary<string, string>();       // text box rows
        public List<SavedSpot> Spots = new List<SavedSpot>();     // named teleport spots
    }

    // A teleport spot. Scene is the level it belongs to, so each level has its own list.
    internal sealed class SavedSpot
    {
        public string Name, Scene;
        public float X, Y, Z;
    }

    // Mycelium.settings.json next to the log. A file that fails to read is kept as .bad, never overwritten.
    internal static class Settings
    {
        private static string path;
        public const int CurrentVersion = 1;
        public static SettingsData Data { get; private set; } = new SettingsData();

        public static void Load()
        {
            path = Path.Combine(Log.Folder, "Mycelium.settings.json");
            if (!File.Exists(path))
            {
                Log.Info("Settings", "No settings file yet, using defaults");
                Save();
                return;
            }
            try
            {
                Data = Read(path);
                Log.Info("Settings", "Loaded");
            }
            catch (Exception ex)
            {
                string bad = path + ".bad";
                try { File.Copy(path, bad, true); } catch (Exception) { }
                Data = new SettingsData();
                Log.Warn("Settings", "Could not read the settings file, using defaults. Old file kept as " + Path.GetFileName(bad) + ". " + ex.Message);
                Save();
            }
        }

        private static SettingsData Read(string file)
        {
            var d = JsonConvert.DeserializeObject<SettingsData>(File.ReadAllText(file)) ?? new SettingsData();
            d.LastPart ??= new Dictionary<string, string>();
            d.Hotkeys ??= new Dictionary<string, string>();
            d.Pinned ??= new List<string>();
            d.Values ??= new Dictionary<string, float>();
            d.Positions ??= new Dictionary<string, float[]>();
            d.Texts ??= new Dictionary<string, string>();
            d.Spots ??= new List<SavedSpot>();
            d.Version = CurrentVersion;
            return d;
        }

        private static bool dirty;
        private static float saveAt;

        // Saves are batched: many changes in a row write the file once, about a second later.
        public static void Save()
        {
            if (!dirty) saveAt = UnityEngine.Time.unscaledTime + 1f;
            dirty = true;
        }

        public static void Tick()
        {
            if (dirty && UnityEngine.Time.unscaledTime >= saveAt) SaveNow();
        }

        // Written to a temp file and swapped in, so a crash mid-write never leaves a broken file.
        public static void SaveNow()
        {
            dirty = false;
            if (path == null) return;
            string tmp = path + ".tmp";
            try
            {
                File.WriteAllText(tmp, JsonConvert.SerializeObject(Data, Formatting.Indented));
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                Log.Warn("Settings", "Could not save settings: " + ex.Message);
            }
        }
    }
}
