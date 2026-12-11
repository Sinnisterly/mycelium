using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Mycelium
{
    // System tab, Saves part: copies of your save made by Mycelium, restore, and undo.
    // Rows that change the save (give, set, unlock, place anywhere) make a copy first.
    // The game loads its save only at start, so a restore takes effect after a restart.
    // Until then the game is stopped from saving, so it cannot write over the restored file.
    internal static class SaveFeatures
    {
        private const string SaveName = "PlayerData.saxon";
        private static Range keep, pick;
        private static FieldInfo savePathField;
        private static bool blockSaves;
        private static float lastAuto = -999f;
        private static List<string> files = new List<string>();
        private static float nextList;

        public static string Folder => Path.Combine(Log.Folder, "backups");

        public static void Init()
        {
            keep = Tweaks.Range("backupsKeep", "saves", 3, 50, 15, Tweaks.Whole, null, whole: true, own: true, hardMin: 1, hardMax: 500);
            Pages.Action("backupNow", "saves", () => Report(Make("manual")), "ui.backup");
            pick = Tweaks.Choice("pickBackup", "saves", new string[200], 0, null, own: true);
            pick.Max = pick.HardMax = 0;
            pick.Format = v => Describe(At(v));
            Pages.Action("restoreBackup", "saves", () => Restore(At(pick.Value)), "ui.restore");
            Pages.Action("undoSave", "saves", UndoSave, "ui.undo");
            Pages.Action("openBackups", "saves", () => { Directory.CreateDirectory(Folder); Application.OpenURL("file:///" + Folder.Replace('\\', '/')); }, "ui.open");
            Pages.Add("system", "saves", "backupNow", "backupsKeep", "pickBackup", "restoreBackup", "undoSave", "openBackups");

            savePathField = Features.Member("PlayerData", "savePath") as FieldInfo;
            Tweaks.Every("backupList", () => { if (Time.unscaledTime >= nextList) { nextList = Time.unscaledTime + 2f; List(); } });
            HarmonyHost.Group("saves", Patch, "saves");
        }

        private static void Patch()
        {
            HarmonyHost.Patch("saves", Features.Method("PlayerData", "SaveData"), prefix: HarmonyHost.Own(typeof(SaveFeatures), nameof(AllowSave)));
        }

        private static bool AllowSave() => !blockSaves;

        private static string GameSave
        {
            get
            {
                string dir = savePathField?.GetValue(null) as string;
                return string.IsNullOrEmpty(dir) ? null : Path.Combine(dir, SaveName);
            }
        }

        // Call before a row changes the save. Makes one copy, then none again for 30 seconds,
        // so a run of clicks shares one copy from before the first.
        public static void Before(string reason)
        {
            if (blockSaves || Time.unscaledTime - lastAuto < 30f) return;
            lastAuto = Time.unscaledTime;
            string made = Make(reason);
            if (made != null) Log.Info("Saves", "Backed up before " + reason);
        }

        // Writes the game's current state to its save, then copies the file. Returns the copy's path, or null.
        private static string Make(string reason)
        {
            try
            {
                string from = GameSave;
                if (from == null) { MenuPanel.Status(L.T("ui.noSave")); return null; }
                if (!blockSaves && PlayerData.Instance != null) PlayerData.SaveData();
                if (!File.Exists(from)) { MenuPanel.Status(L.T("ui.noSave")); return null; }
                Directory.CreateDirectory(Folder);
                string to = Path.Combine(Folder, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture) + " " + reason + ".saxon");
                File.Copy(from, to, true);
                Prune();
                List();
                return to;
            }
            catch (Exception ex)
            {
                Log.Error("Saves", "Backup failed: " + ex.Message);
                MenuPanel.Status(L.T("ui.backupFailed"));
                return null;
            }
        }

        private static void Report(string made)
        {
            if (made != null) MenuPanel.Status(L.T("ui.backedUp"));
        }

        private static void Prune()
        {
            var all = Directory.GetFiles(Folder, "*.saxon").OrderByDescending(f => f, StringComparer.Ordinal).ToList();
            for (int i = Mathf.Max(1, Mathf.RoundToInt(keep.Value)); i < all.Count; i++)
            {
                try { File.Delete(all[i]); } catch (Exception ex) { Log.Warn("Saves", "Could not delete old backup: " + ex.Message); }
            }
        }

        // Newest first.
        private static void List()
        {
            files = Directory.Exists(Folder)
                ? Directory.GetFiles(Folder, "*.saxon").OrderByDescending(f => f, StringComparer.Ordinal).Take(pick.Options.Length).ToList()
                : new List<string>();
            float max = Mathf.Max(0, files.Count - 1);
            if (pick.Max != max) pick.Max = pick.HardMax = max;
        }

        private static string At(float v)
        {
            int i = Mathf.RoundToInt(v);
            return i >= 0 && i < files.Count ? files[i] : null;
        }

        // "12-10 14:32  Give resource"
        private static string Describe(string file)
        {
            if (file == null) return L.T("ui.noBackups");
            string name = Path.GetFileNameWithoutExtension(file);
            if (name.Length < 20) return name;
            string when = name.Substring(5, 5) + " " + name.Substring(11, 5).Replace('-', ':');
            string reason = name.Substring(20);
            return when + "  " + L.T("bk." + reason);
        }

        private static void Restore(string file)
        {
            if (file == null || !File.Exists(file)) { MenuPanel.Status(L.T("ui.noBackups")); return; }
            string to = GameSave;
            if (to == null) { MenuPanel.Status(L.T("ui.noSave")); return; }
            try
            {
                // Keep what is there now too, so a restore can be taken back.
                if (!blockSaves) Make("beforeRestore");
                File.Copy(file, to, true);
                blockSaves = true;
                Log.Info("Saves", "Restored " + Path.GetFileName(file) + ". Saving is off until the game restarts");
                MenuPanel.Status(L.T("ui.restored"));
            }
            catch (Exception ex)
            {
                Log.Error("Saves", "Restore failed: " + ex.Message);
                MenuPanel.Status(L.T("ui.restoreFailed"));
            }
        }

        // Puts back the newest copy made before a change.
        private static void UndoSave()
        {
            List();
            string file = files.FirstOrDefault(f => !f.EndsWith(" manual.saxon", StringComparison.Ordinal) && !f.EndsWith(" beforeRestore.saxon", StringComparison.Ordinal));
            if (file == null) { MenuPanel.Status(L.T("ui.nothingToUndo")); return; }
            Restore(file);
        }
    }
}
