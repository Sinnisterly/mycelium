using System.Collections.Generic;
using System.Reflection;
using Pigeon.Movement;
using UnityEngine;

namespace Mycelium
{
    // Loot tab: resources and upgrades. These change your save, because resources and XP are saved.
    internal static class LootFeatures
    {
        private static Toggle noCap, free, rareSkins, placeAnywhere;
        private static Range resourceMult, pickupRange, xpMult, pick, giveAmount, xpAmount, xpFor, skillAmount;
        private static bool giving;
        private static FieldInfo maxField;
        private static MethodInfo collect;
        private static float nextPickup;

        public static void Init()
        {
            resourceMult = Tweaks.Range("resourceMult", "loot.add", 1, 20, 1, Tweaks.Times, null, whole: true, patch: true, hardMin: 0, hardMax: 10000);
            noCap = Tweaks.Toggle("noResourceCap", "loot.add", null, patch: true);
            pickupRange = Tweaks.Range("pickupRange", "loot.pickup", 0, 50, 0, v => v <= 0 ? L.T("ui.off") : Tweaks.Meters(v), null, whole: true, hardMin: 0, hardMax: 1000);
            // The resource list comes from the game once it has loaded, so the choice starts empty and fills in.
            pick = Tweaks.Choice("pickResource", "loot.add", new string[64], 0, null, own: true);
            pick.Max = pick.HardMax = 0;
            pick.Format = v => Resource(v)?.Name ?? "-";
            pick.Icon = v => Resource(v)?.Icon;
            giveAmount = Tweaks.Range("giveAmount", "loot.add", 1, 1000, 100, Tweaks.Whole, null, whole: true, own: true, hardMin: 1, hardMax: 1000000);
            Pages.Action("giveResource", "loot.add", () => Give(false), "ui.give");
            Pages.Action("setResource", "loot.add", () => Give(true), "ui.set");
            Pages.Action("giveAllResources", "loot.add", () => GiveAll(false), "ui.give");
            Pages.Action("setAllResources", "loot.add", () => GiveAll(true), "ui.set");
            Pages.Add("loot", "resources", "resourceMult", "noResourceCap", "pickupRange", "pickResource", "giveAmount", "giveResource", "setResource", "giveAllResources", "setAllResources");
            Tweaks.Every("resourceList", FillResources);

            free = Tweaks.Toggle("freePurchases", "loot.free", null, patch: true);
            xpMult = Tweaks.Range("xpMult", "loot.xp", 1, 20, 1, Tweaks.Times, null, whole: true, patch: true, hardMin: 0, hardMax: 10000);
            rareSkins = Tweaks.Toggle("rareSkins", "loot.skin", null, patch: true);
            placeAnywhere = Tweaks.Toggle("placeAnywhere", "upgrade.place", on => { if (on && MenuPanel.Open) SaveFeatures.Before("placeAnywhere"); }, patch: true);
            Pages.Add("loot", "upgrades", "freePurchases", "xpMult", "rareSkins", "placeAnywhere");

            // XP and skill points. Levelling a character up also gives the game's own skill points.
            xpAmount = Tweaks.Range("xpAmount", "loot.xp", 100, 100000, 5000, Tweaks.Whole, null, whole: true, own: true, hardMin: 1, hardMax: 100000000);
            xpFor = Tweaks.Choice("xpFor", "loot.xp", new[] { "character", "held", "allCharacters", "allGear" }, 0, null, own: true);
            Pages.Action("giveXp", "loot.xp", GiveXp, "ui.give");
            skillAmount = Tweaks.Range("skillAmount", "loot.add", 1, 100, 10, Tweaks.Whole, null, whole: true, own: true, hardMin: 1, hardMax: 100000);
            Pages.Action("giveSkillPoints", "loot.add", GiveSkillPoints, "ui.give");
            Pages.Add("loot", "progress", "xpAmount", "xpFor", "giveXp", "skillAmount", "giveSkillPoints");

            maxField = Features.Member("PlayerResource", "<Max>k__BackingField") as FieldInfo;
            collect = Features.Method("ClientCollectable", "Collect");
            Tweaks.Every("pickup", Vacuum);
            HarmonyHost.Group("loot", Patch, "loot.add", "loot.free", "loot.xp", "loot.skin", "upgrade.place");
        }

        private static void Patch()
        {
            var t = typeof(LootFeatures);
            HarmonyHost.Patch("loot.add", Features.Method("PlayerData", "AddResource"),
                prefix: HarmonyHost.Own(t, nameof(BeforeAdd)), finalizer: HarmonyHost.Own(t, nameof(AfterAdd)));

            // Every cost check says yes, and paying takes nothing.
            MethodInfo yes = HarmonyHost.Own(t, nameof(CanAfford));
            foreach (MethodInfo m in typeof(PlayerData).GetMethods(BindingFlags.Instance | BindingFlags.Public))
                if (m.Name == "CanAffordCost") HarmonyHost.Patch("loot.free", m, postfix: yes);
            HarmonyHost.Patch("loot.free", Features.Method("PlayerData", "TryRemoveResource"), prefix: HarmonyHost.Own(t, nameof(Pay)));

            HarmonyHost.Patch("loot.xp", Features.Method("PlayerData+GearData", "AddXP"), prefix: HarmonyHost.Own(t, nameof(BeforeXP)));
            HarmonyHost.Patch("upgrade.place", Features.Method("ModuleEquipSlots", "CanEquip"), prefix: HarmonyHost.Own(t, nameof(CanEquip)));
            HarmonyHost.Patch("upgrade.place", Features.Method("PlayerData+GearData", "TryFitUpgradeIntoMap"), prefix: HarmonyHost.Own(t, nameof(FitOnLoad)));
            HarmonyHost.Patch("upgrade.place", Features.Method("ModuleEquipSlots", "Unequip"), postfix: HarmonyHost.Own(t, nameof(GridChanged)));
            HarmonyHost.Patch("upgrade.place", Features.Method("ModuleEquipSlots", "EquipModule"), postfix: HarmonyHost.Own(t, nameof(GridChanged)));
            Tweaks.Every("placeRedraw", Redraw);
            HarmonyHost.Patch("loot.skin", Features.Method("LotteryLarry", "TrySpin_ServerRpc"), prefix: HarmonyHost.Own(t, nameof(BeforeSpin)));
        }

        // More of each pickup. With no cap, the resource's max is lifted for this one call and put back after.
        private static void BeforeAdd(PlayerResource resource, ref int amount, out int __state)
        {
            __state = -1;
            float m = giving ? 1f : resourceMult.Value * WorldFeatures.RewardFactor;
            if (amount > 0 && !Mathf.Approximately(m, 1f))
            {
                int was = amount;
                amount = Mathf.Max(0, Mathf.RoundToInt(amount * m));
                Log.Info("Loot", "Resource multiplier x" + m.ToString("0.##") + ": " + was + " became " + amount);
            }
            if ((noCap.On || giving) && maxField != null && resource != null)
            {
                __state = resource.Max;
                maxField.SetValue(resource, int.MaxValue / 2);
            }
        }

        private static void AfterAdd(PlayerResource resource, int amount, int __state)
        {
            if (__state >= 0 && resource != null) maxField.SetValue(resource, __state);
            if (resource != null && PlayerData.Instance != null)
                Log.Info("Loot", "Added " + amount + " " + resource.name + ", now " + PlayerData.Instance.GetResource(resource) + " (max " + resource.Max + ")");
        }

        private static void CanAfford(ref bool __result)
        {
            if (free.On) __result = true;
        }

        private static bool Pay(ref bool __result)
        {
            if (!free.On || giving) return true;
            Log.Info("Loot", "Free purchase: nothing taken");
            __result = true;
            return false;
        }

        // The grid's own cell walk. Returns false if any cell is off the grid. With overlap allowed,
        // a cell that already holds an upgrade is fine. With mark, each cell is set to this upgrade.
        internal static bool Cells(HexMap pattern, int offsetX, int offsetY, int width, int height, HexMap map, UpgradeInstance mark)
        {
            int mid = offsetX + pattern.Width / 2;
            HexMap.Enumerator cells = pattern.GetActiveCells();
            while (cells.MoveNext())
            {
                int x = cells.X + offsetX, y = cells.Y + offsetY;
                if (cells.X % 2 == 1 && x % 2 == 0) y++;
                if (mid % 2 == 1) y++;
                if (mid % 2 == 1 && pattern.Width / 2 % 2 == 0) y--;
                if (x < 0 || y < 0 || x >= width || y >= height) return false;
                if (mark != null) map[x, y].SetUpgrade(mark, HexMap.Direction.None);
            }
            return true;
        }

        // Upgrade grid: with "Place upgrades anywhere", a spot only has to be on the grid. Overlaps are allowed.
        private static bool CanEquip(ModuleEquipSlots __instance, HexMap pattern, int offsetX, int offsetY, ref bool __result)
        {
            if (!placeAnywhere.On) return true;
            __result = Cells(pattern, offsetX, offsetY, __instance.Width, __instance.Height, null, null);
            return false;
        }

        // On load the game removes upgrades that overlap. This keeps them, so a layout made with
        // "Place upgrades anywhere" survives a restart even after the switch is off.
        private static bool FitOnLoad(HexMap map, PlayerData.UpgradeEquipData data, ref bool __result)
        {
            if (data.x == sbyte.MaxValue && data.y == sbyte.MaxValue) { __result = true; return false; }
            UpgradeInstance upgrade = data.GetUpgrade();
            if (upgrade == null) { __result = true; return false; }
            HexMap pattern = upgrade.GetPattern().GetModifiedMap(data.rotation);
            if (!Cells(pattern, data.x, data.y, map.Width, map.Height, null, null)) { __result = false; return false; }
            Cells(pattern, data.x, data.y, map.Width, map.Height, map, upgrade);
            __result = true;
            return false;
        }

        // When upgrades overlap, the game's grid keeps one picture and one owner per cell, so lifting or
        // dropping one leaves stale pictures and cells behind. After each change the grid is redrawn
        // from the save, the same way the game draws it when the window opens.
        private static ModuleEquipSlots redraw;
        private static bool redrawing;
        private static System.Reflection.FieldInfo slotsTarget, slotsSkins, slotsWindow;

        private static void GridChanged(ModuleEquipSlots __instance)
        {
            if (placeAnywhere.On && !redrawing) redraw = __instance;
        }

        private static void Redraw()
        {
            if (redraw == null) return;
            ModuleEquipSlots slots = redraw;
            redraw = null;
            if (!slots.isActiveAndEnabled) return;
            if (slotsTarget == null)
            {
                slotsTarget = Features.Member("ModuleEquipSlots", "target") as System.Reflection.FieldInfo;
                slotsSkins = Features.Member("ModuleEquipSlots", "skins") as System.Reflection.FieldInfo;
                slotsWindow = Features.Member("ModuleEquipSlots", "window") as System.Reflection.FieldInfo;
            }
            var target = slotsTarget?.GetValue(slots) as IUpgradable;
            var window = slotsWindow?.GetValue(slots) as IUpgradeWindow;
            if (target == null || window == null) return;
            redrawing = true;
            try { slots.Setup(target, (bool)slotsSkins.GetValue(slots), window); }
            catch (System.Exception ex) { Log.Warn("Loot", "Grid redraw failed: " + ex.Message); }
            finally { redrawing = false; }
        }

        private static void GiveXp()
        {
            Player me = Player.LocalPlayer;
            if (PlayerData.Instance == null || Global.Instance == null) return;
            var targets = new List<IUpgradable>();
            switch (Mathf.RoundToInt(xpFor.Value))
            {
                case 0: if (me?.Character != null) targets.Add(me.Character); break;
                case 1: if (me?.HeldGear != null) targets.Add(me.HeldGear); break;
                case 2: targets.AddRange(Global.Instance.Characters); break;
                default: foreach (var d in PlayerData.Instance.collectedGear.Values) if (d?.Gear != null && d.IsCollected) targets.Add(d.Gear); break;
            }
            if (targets.Count == 0) { MenuPanel.Status(L.T("ui.noGear")); return; }
            SaveFeatures.Before("giveXp");
            int amount = Mathf.RoundToInt(xpAmount.Value);
            giving = true;
            try { foreach (IUpgradable g in targets) if (g != null) PlayerData.AddGearXP(g, amount); }
            finally { giving = false; }
            MenuPanel.Status(string.Format(L.T("ui.gaveXp"), amount, targets.Count));
        }

        private static void GiveSkillPoints()
        {
            PlayerResource r = Global.Instance?.SkillPointResource;
            if (r == null || PlayerData.Instance == null) return;
            SaveFeatures.Before("giveResource");
            giving = true;
            try { PlayerData.Instance.AddResource(r, Mathf.RoundToInt(skillAmount.Value), false); }
            finally { giving = false; }
            MenuPanel.Status(string.Format(L.T("ui.resourceNow"), r.Name, PlayerData.Instance.GetResource(r)));
        }

        private static void BeforeXP(ref int xp)
        {
            if (giving) return;
            float m = xpMult.Value;
            if (xp > 0 && !Mathf.Approximately(m, 1f)) xp = Mathf.Max(0, Mathf.RoundToInt(xp * m));
        }

        private static PlayerResource Resource(float v)
        {
            var list = Global.Instance != null ? Global.Instance.PlayerResources : null;
            int i = Mathf.RoundToInt(v);
            return list != null && i >= 0 && i < list.Length ? list[i] : null;
        }

        private static void FillResources()
        {
            var list = Global.Instance != null ? Global.Instance.PlayerResources : null;
            int max = list == null ? 0 : Mathf.Min(list.Length, pick.Options.Length) - 1;
            if (max >= 0 && pick.Max != max) pick.Max = pick.HardMax = max;
        }

        // Give adds the amount. Set makes your total exactly the amount. Neither is multiplied or capped.
        private static void Give(bool exact)
        {
            PlayerResource r = Resource(pick.Value);
            if (r == null || PlayerData.Instance == null) return;
            SaveFeatures.Before(exact ? "setResource" : "giveResource");
            Change(r, exact);
            MenuPanel.Status(string.Format(L.T("ui.resourceNow"), r.Name, PlayerData.Instance.GetResource(r)));
        }

        // Every resource the game has, by the amount on the Amount row.
        private static void GiveAll(bool exact)
        {
            var list = Global.Instance != null ? Global.Instance.PlayerResources : null;
            if (list == null || PlayerData.Instance == null) return;
            SaveFeatures.Before(exact ? "setResource" : "giveResource");
            int n = 0;
            foreach (PlayerResource r in list) if (r != null) { Change(r, exact); n++; }
            MenuPanel.Status(string.Format(L.T(exact ? "ui.setAll" : "ui.gaveAll"), n, Mathf.RoundToInt(giveAmount.Value)));
        }

        private static void Change(PlayerResource r, bool exact)
        {
            PlayerData data = PlayerData.Instance;
            int amount = Mathf.RoundToInt(giveAmount.Value), have = data.GetResource(r);
            int add = exact ? amount - have : amount;
            giving = true;
            try
            {
                if (add > 0) data.AddResource(r, add, false);
                else if (add < 0) data.TryRemoveResource(r, -add);
            }
            finally { giving = false; }
        }

        // The game gives a rare skin roll every 6th spin. This asks for it on every spin.
        private static void BeforeSpin(ref bool findRareSkin)
        {
            if (rareSkins.On) findRareSkin = true;
        }

        // Picks up resources, ammo and other pickups within range, a few times a second.
        private static void Vacuum()
        {
            float range = pickupRange.Value;
            Player me = Player.LocalPlayer;
            if (range <= 0f || me == null || collect == null || !me.IsAlive || Time.unscaledTime < nextPickup) return;
            nextPickup = Time.unscaledTime + 0.25f;
            Vector3 at = me.transform.position;
            float r2 = range * range;
            var args = new object[] { me };
            foreach (ClientCollectable c in Object.FindObjectsByType<ClientCollectable>())
            {
                if (c == null || !c.gameObject.activeInHierarchy) continue;
                if ((c.transform.position - at).sqrMagnitude > r2) continue;
                collect.Invoke(c, args);
            }
        }
    }
}
