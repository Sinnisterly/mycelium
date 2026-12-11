using System.Collections.Generic;
using System.Linq;
using Pigeon.Movement;
using Unity.Netcode;
using UnityEngine;

namespace Mycelium
{
    // Spawn tab: enemies near you, upgrades and skins, and gear unlocks.
    // Upgrades, skins and unlocks are written to your save.
    internal static class SpawnFeatures
    {
        private static Range enemyType, enemyAmount, rarity, kind, target, upgradeAmount, browseGear, browseUpgrade, unlockScope;
        private static readonly List<IUpgradable> gearList = new List<IUpgradable>();
        private static List<Upgrade> upgradeList = new List<Upgrade>();
        private static int listedGear = -1;

        private static readonly Rarity[] Rarities = { Rarity.Standard, Rarity.Rare, Rarity.Epic, Rarity.Exotic, Rarity.Oddity, Rarity.Contraband };

        public static void Init()
        {
            // Enemies use the game's own test spawner, which places them a short way from you. It runs on the host.
            Tweaks.HostOnly.Add("spawn.enemy");
            enemyType = Tweaks.Choice("enemyType", "spawn.enemy", new[] { "random", "grunt", "brute", "abomination" }, 0, null, own: true);
            enemyAmount = Tweaks.Range("enemyAmount", "spawn.enemy", 1, 20, 1, Tweaks.Whole, null, whole: true, own: true, hardMin: 1, hardMax: 200);
            Pages.Action("spawnEnemy", "spawn.enemy", SpawnEnemies, "ui.spawn", shared: true);
            Pages.Add("spawn", "enemies", "enemyType", "enemyAmount", "spawnEnemy");

            rarity = Tweaks.Choice("upgradeRarity", "spawn.upgrade", new[] { "standard", "rare", "epic", "exotic", "oddity", "contraband" }, 2, null, own: true);
            kind = Tweaks.Choice("upgradeKind", "spawn.upgrade", new[] { "upgrade", "skin" }, 0, null, own: true);
            target = Tweaks.Choice("upgradeFor", "spawn.upgrade", new[] { "held", "all" }, 0, null, own: true);
            upgradeAmount = Tweaks.Range("upgradeAmount", "spawn.upgrade", 1, 20, 1, Tweaks.Whole, null, whole: true, own: true, hardMin: 1, hardMax: 200);
            Pages.Action("giveUpgrades", "spawn.upgrade", GiveUpgrades, "ui.give");
            unlockScope = Tweaks.Choice("unlockScope", "spawn.unlock", new[] { "all", "gear", "skins", "skills" }, 0, null, own: true);
            Pages.Action("fixSkills", "spawn.unlock", () => RepairSkills(true), "ui.run");
            Tweaks.Every("skillRepair", () => { if (!skillsChecked && PlayerData.Instance != null && Global.Instance != null) { skillsChecked = true; RepairSkills(false); } });
            Pages.Action("unlockGear", "spawn.unlock", UnlockAll, "ui.run");
            Pages.Add("spawn", "gear", "upgradeRarity", "upgradeKind", "upgradeFor", "upgradeAmount", "giveUpgrades", "unlockScope", "unlockGear", "fixSkills");

            // Browse: pick a gear (characters first), then one of its upgrades or skins, and give that one.
            browseGear = Tweaks.Choice("browseGear", "spawn.upgrade", new string[200], 0, _ => listedGear = -1, own: true);
            browseGear.Max = browseGear.HardMax = 0;
            browseGear.Format = v => GearAt(v)?.Info?.Name ?? "-";
            browseGear.Icon = v => GearAt(v)?.Info?.Icon;
            browseUpgrade = Tweaks.Choice("browseUpgrade", "spawn.upgrade", new string[600], 0, null, own: true);
            browseUpgrade.Max = browseUpgrade.HardMax = 0;
            browseUpgrade.Format = v => Describe(UpgradeAt(v));
            browseUpgrade.Icon = v => UpgradeAt(v)?.Icon;
            // Upgrade icons are white shapes the game colors by rarity. Skin icons are full pictures.
            browseUpgrade.IconTint = v => { Upgrade u = UpgradeAt(v); return u != null && u.ColorIcon() ? u.Color : Color.white; };
            Pages.Action("giveOne", "spawn.upgrade", GiveOne, "ui.give");
            Pages.Add("spawn", "browse", "browseGear", "browseUpgrade", "giveOne");
            Tweaks.Every("browseLists", FillLists);
        }

        private static IUpgradable GearAt(float v)
        {
            int i = Mathf.RoundToInt(v);
            return i >= 0 && i < gearList.Count ? gearList[i] : null;
        }

        private static Upgrade UpgradeAt(float v)
        {
            int i = Mathf.RoundToInt(v);
            return i >= 0 && i < upgradeList.Count ? upgradeList[i] : null;
        }

        private static string Describe(Upgrade u)
        {
            if (u == null) return "-";
            string text = u.Name + "  " + u.RarityName;
            return u.IsSkin() ? text + "  " + L.T("ui.skin") : text;
        }

        // Lists come from the game once it has loaded. The upgrade list follows the picked gear.
        private static void FillLists()
        {
            if (Global.Instance == null) return;
            if (gearList.Count == 0)
            {
                if (Global.Instance.Characters != null) foreach (var c in Global.Instance.Characters) if (c != null) gearList.Add(c);
                if (Global.Instance.AllGear != null) foreach (var g in Global.Instance.AllGear) if (g != null && !gearList.Contains(g)) gearList.Add(g);
                if (gearList.Count == 0) return;
                browseGear.Max = browseGear.HardMax = Mathf.Min(gearList.Count, browseGear.Options.Length) - 1;
            }
            int gi = Mathf.RoundToInt(browseGear.Value);
            if (gi == listedGear) return;
            listedGear = gi;
            IUpgradable gear = GearAt(gi);
            upgradeList = gear?.Info?.Upgrades?.Where(u => u != null).OrderBy(u => (int)u.Rarity).ThenBy(u => u.Name).ToList() ?? new List<Upgrade>();
            browseUpgrade.Max = browseUpgrade.HardMax = Mathf.Max(0, Mathf.Min(upgradeList.Count, browseUpgrade.Options.Length) - 1);
            if (browseUpgrade.SavedValue > browseUpgrade.Max) browseUpgrade.SavedValue = 0;
        }

        private static void GiveOne()
        {
            IUpgradable gear = GearAt(browseGear.Value);
            Upgrade u = UpgradeAt(browseUpgrade.Value);
            if (gear == null || u == null || PlayerData.Instance == null) return;
            SaveFeatures.Before("giveUpgrades");
            PlayerData.CollectInstance(gear, u);
            MenuPanel.Status(string.Format(L.T("ui.gaveOne"), u.Name));
        }

        private static void SpawnEnemies()
        {
            Player me = Player.LocalPlayer;
            if (EnemyManager.Instance == null || me == null) return;
            var type = (EnemyManager.SpawnType)Mathf.RoundToInt(enemyType.Value);
            int n = Mathf.RoundToInt(enemyAmount.Value);
            for (int i = 0; i < n; i++) EnemyManager.Instance.SpawnEnemy_Debug_ServerRpc(type, new NetworkBehaviourReference(me));
            MenuPanel.Status(string.Format(L.T("ui.spawned"), n));
        }

        // Random upgrades or skins of the picked rarity, for the gear in your hand or for every gear.
        // The game skips upgrades it has none left of, so fewer may arrive than asked.
        private static void GiveUpgrades()
        {
            Player me = Player.LocalPlayer;
            if (PlayerData.Instance == null || Global.Instance == null) return;
            Rarity r = Rarities[Mathf.Clamp(Mathf.RoundToInt(rarity.Value), 0, Rarities.Length - 1)];
            bool skin = Mathf.RoundToInt(kind.Value) == 1;
            int n = Mathf.RoundToInt(upgradeAmount.Value), got = 0;
            SaveFeatures.Before("giveUpgrades");

            IUpgradable[] gear;
            if (Mathf.RoundToInt(target.Value) == 0)
            {
                IUpgradable held = me?.HeldGear;
                if (held == null) { MenuPanel.Status(L.T("ui.noGear")); return; }
                gear = new[] { held.Prefab ?? held };
            }
            else gear = Global.Instance.AllGear;

            foreach (IUpgradable g in gear)
            {
                if (g == null) continue;
                for (int i = 0; i < n; i++)
                {
                    UpgradeInstance u = skin
                        ? PlayerData.CollectSkin(g, r)
                        : PlayerData.CollectInstance(g, r, PlayerData.DuplicateMode.AllowDuplicates);
                    if (u != null) got++;
                }
            }
            MenuPanel.Status(string.Format(L.T("ui.upgradesGiven"), got));
        }

        // Every upgrade owner the game tracks (characters, gear, vehicles, drop pods, the shared
        // "Global" list) is unlocked, then, for "everything", every upgrade and skin it lacks.
        // "skins" gives only skins. Ownership is checked per owner, so shared upgrades reach each one.
        private static System.Reflection.FieldInfo dataField;

        private static List<IUpgradable> Owners()
        {
            var all = new List<IUpgradable>();
            void Add(IUpgradable g) { if (g != null && g.Info != null && !all.Contains(g)) all.Add(g); }
            if (Global.Instance.Characters != null) foreach (var c in Global.Instance.Characters) Add(c);
            if (Global.Instance.AllGear != null) foreach (var g in Global.Instance.AllGear) Add(g);
            Add(Global.Instance);
            foreach (var d in PlayerData.Instance.collectedGear.Values) if (d != null) Add(d.Gear);
            return all;
        }

        private static bool Owned(IUpgradable gear, Upgrade u)
        {
            if (dataField == null) dataField = Features.Member("PlayerData", "data") as System.Reflection.FieldInfo;
            if (dataField?.GetValue(PlayerData.Instance) is Dictionary<int, List<UpgradeInfo>> data)
            {
                if (!data.TryGetValue(gear.Info.ID, out var list) || list == null) return false;
                foreach (UpgradeInfo info in list)
                    if (info != null && info.Upgrade != null && info.Upgrade.ID == u.ID) return info.TotalInstancesCollected > 0;
                return false;
            }
            return (PlayerData.GetUnlockedInstances(u)?.TotalInstancesCollected ?? 0) > 0;
        }

        // ---------- skill trees ----------
        // Claiming a skill node the game's way: collect it, give it the fixed seed the tree uses,
        // mark it unlocked, and count one skill point as spent. Deeper rows need 5, 9, 14 and 18
        // points spent, so the count matters.
        private static bool skillsChecked;

        private static IEnumerable<(Character who, Upgrade node)> SkillNodes()
        {
            foreach (Character c in Global.Instance.Characters)
            {
                if (c == null || c.SkillTree == null) continue;
                foreach (SkillTreeUpgradeUI ui in c.SkillTree.GetComponentsInChildren<SkillTreeUpgradeUI>(true))
                    if (ui != null && ui.Upgrade != null) yield return (c, ui.Upgrade);
            }
        }

        private static int ClaimSkills()
        {
            int n = 0;
            foreach (var (who, node) in SkillNodes())
            {
                if (PlayerData.HasEverUnlocked(node)) continue;
                try
                {
                    UpgradeInstance inst = PlayerData.CollectInstance(who, node);
                    inst.Seed = (int)Pigeon.Math.MathUtil.WangHash((uint)node.NumberID, (uint)PlayerData.Instance.userSeed);
                    inst.Unlock();
                    PlayerData.Instance.TotalSkillPointsSpent++;
                    n++;
                }
                catch (System.Exception ex) { Log.Warn("Spawn", "Could not claim skill " + node.APIName + ": " + ex.Message); }
            }
            return n;
        }

        // Saves where skills were given without counting them: the spent count is raised to the number of
        // skill nodes you own, so the deeper rows open. It never lowers the count.
        private static void RepairSkills(bool fromMenu)
        {
            if (PlayerData.Instance == null || Global.Instance == null) return;
            int owned = SkillNodes().Count(s => PlayerData.HasEverUnlocked(s.node));
            int spent = PlayerData.Instance.TotalSkillPointsSpent;
            if (owned > spent)
            {
                PlayerData.Instance.TotalSkillPointsSpent = owned;
                Log.Info("Spawn", "Skill points spent was " + spent + " with " + owned + " skills owned. Set to " + owned);
            }
            if (fromMenu) MenuPanel.Status(string.Format(L.T("ui.skillsFixed"), owned, PlayerData.Instance.TotalSkillPointsSpent));
        }

        private static void UnlockAll()
        {
            if (PlayerData.Instance == null || Global.Instance == null) return;
            SaveFeatures.Before("unlockGear");
            int mode = Mathf.RoundToInt(unlockScope.Value);   // 0 everything, 1 gear, 2 skins, 3 skill trees
            int gear = 0, upgrades = 0, skins = 0, failed = 0;
            int skills = mode == 0 || mode == 3 ? ClaimSkills() : 0;
            if (mode == 3)
            {
                RepairSkills(false);
                Log.Info("Spawn", "Claimed " + skills + " skills");
                MenuPanel.Status(string.Format(L.T("ui.skillsClaimed"), skills));
                return;
            }

            foreach (IUpgradable g in Owners())
            {
                if (mode != 2)
                {
                    var data = PlayerData.GetGearData(g);
                    if (data != null && !data.IsUnlocked) { PlayerData.UnlockGear(g); gear++; }
                }
                if (mode == 1) continue;
                var list = new List<Upgrade>();
                if (g.Info.Upgrades != null) list.AddRange(g.Info.Upgrades);
                if (g.Info.DefaultSkin != null && !list.Contains(g.Info.DefaultSkin)) list.Add(g.Info.DefaultSkin);
                foreach (Upgrade u in list)
                {
                    if (u == null) continue;
                    bool skin = u.IsSkin();
                    if (mode == 2 && !skin) continue;
                    if (Owned(g, u)) continue;
                    try
                    {
                        PlayerData.CollectInstance(g, u);
                        if (skin) skins++; else upgrades++;
                    }
                    catch (System.Exception ex)
                    {
                        failed++;
                        Log.Warn("Spawn", "Could not give " + u.APIName + " to " + g.Info.APIName + ": " + ex.Message);
                    }
                }
            }
            RepairSkills(false);
            Log.Info("Spawn", "Unlocked " + gear + " gear, " + upgrades + " upgrades, " + skins + " skins, " + skills + " skills" + (failed > 0 ? ", " + failed + " failed" : ""));
            MenuPanel.Status(string.Format(L.T("ui.unlockedAll"), gear, upgrades, skins));
        }
    }
}
