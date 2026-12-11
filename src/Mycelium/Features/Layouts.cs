using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace Mycelium
{
    // Keeps overlapping upgrade layouts across restarts.
    //
    // The game loads the save before Mycelium starts, and its load-time cleanup removes upgrades that
    // overlap. So Mycelium keeps its own copy of every grid layout (written each time the game saves),
    // and when it starts it puts back anything the cleanup took out. Only upgrades you still own and
    // that fit inside the grid are put back.
    internal static class Layouts
    {
        private static FieldInfo upgradesField, skinsField;
        private static bool restored;

        private static string File => Path.Combine(Log.Folder, "layouts.txt");

        public static void Init()
        {
            upgradesField = Features.Member("PlayerData+GearData", "equippedUpgrades") as FieldInfo;
            skinsField = Features.Member("PlayerData+GearData", "equippedSkins") as FieldInfo;
            HarmonyHost.Group("layouts", () => HarmonyHost.Patch("upgrade.place", Features.Method("PlayerData", "SaveData"),
                prefix: HarmonyHost.Own(typeof(Layouts), nameof(BeforeSave))), "upgrade.place");
            // The save may still be loading on the first frames, so this waits for it.
            Tweaks.Every("layouts", () => { if (!restored && PlayerData.Instance != null) Restore(); });
        }

        private static void BeforeSave()
        {
            if (!restored) return;
            try { Write(); } catch (Exception ex) { Log.Warn("Layouts", "Could not keep layout copy: " + ex.Message); }
        }

        private static List<PlayerData.UpgradeEquipData> List(FieldInfo f, PlayerData.GearData g) =>
            f?.GetValue(g) as List<PlayerData.UpgradeEquipData>;

        // One line per list: gear id, u or s, then upgradeID,x,y,rotation entries.
        private static void Write()
        {
            if (PlayerData.Instance == null || upgradesField == null) return;
            var sb = new StringBuilder();
            foreach (var pair in PlayerData.Instance.collectedGear)
            {
                Line(sb, pair.Key, 'u', List(upgradesField, pair.Value));
                Line(sb, pair.Key, 's', List(skinsField, pair.Value));
            }
            System.IO.File.WriteAllText(File, sb.ToString());
        }

        private static void Line(StringBuilder sb, int gear, char kind, List<PlayerData.UpgradeEquipData> list)
        {
            if (list == null || list.Count == 0) return;
            sb.Append(gear.ToString(CultureInfo.InvariantCulture)).Append('|').Append(kind).Append('|');
            foreach (var d in list)
                sb.Append(d.upgradeID).Append(',').Append(d.x).Append(',').Append(d.y).Append(',').Append(d.rotation).Append(';');
            sb.Append('\n');
        }

        private static void Restore()
        {
            restored = true;
            try
            {
                if (upgradesField == null || !System.IO.File.Exists(File)) return;
                int back = 0;
                foreach (string line in System.IO.File.ReadAllLines(File))
                {
                    string[] parts = line.Split('|');
                    if (parts.Length != 3 || !int.TryParse(parts[0], out int id)) continue;
                    if (!PlayerData.Instance.collectedGear.TryGetValue(id, out var gear) || gear?.Gear == null) continue;
                    bool skins = parts[1] == "s";
                    var live = List(skins ? skinsField : upgradesField, gear);
                    if (live == null) continue;
                    int added = 0;
                    foreach (string entry in parts[2].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string[] v = entry.Split(',');
                        if (v.Length != 4) continue;
                        var d = new PlayerData.UpgradeEquipData
                        {
                            upgradeID = int.Parse(v[0], CultureInfo.InvariantCulture),
                            x = sbyte.Parse(v[1], CultureInfo.InvariantCulture),
                            y = sbyte.Parse(v[2], CultureInfo.InvariantCulture),
                            rotation = byte.Parse(v[3], CultureInfo.InvariantCulture),
                        };
                        if (live.Exists(e => e.upgradeID == d.upgradeID) || !Fits(gear, d, skins)) continue;
                        live.Add(d);
                        added++;
                    }
                    if (added > 0) { gear.SortUpgrades(); back += added; }
                }
                if (back > 0) Log.Info("Layouts", "Put back " + back + " overlapping upgrades the game removed on load");
            }
            catch (Exception ex) { Log.Warn("Layouts", "Could not put back layouts: " + ex.Message); }
        }

        // Still owned, and every cell inside the grid.
        private static bool Fits(PlayerData.GearData gear, PlayerData.UpgradeEquipData d, bool skins)
        {
            UpgradeInstance upgrade = d.GetUpgrade();
            if (upgrade == null) return false;
            if (d.x == sbyte.MaxValue && d.y == sbyte.MaxValue) return true;
            int w, h;
            if (skins) { w = Global.Instance.SkinEquipSlotSize.x; h = Global.Instance.SkinEquipSlotSize.y; }
            else gear.Gear.Info.GetUpgradeGridSize(out w, out h);
            return LootFeatures.Cells(upgrade.GetPattern().GetModifiedMap(d.rotation), d.x, d.y, w, h, null, null);
        }
    }
}
