using System.Reflection;
using Pigeon.Movement;
using UnityEngine;

namespace Mycelium
{
    // World tab, Weather and Setup parts, plus pet rocks on Loot > Progress.
    internal static class WorldExtras
    {
        private static Range weather, rockAmount, threatPick, seed, modifier;
        private static MethodInfo sendMission;

        public static void Init()
        {
            // Weather: rain, fog and sulfur rain show on your screen only. The debris storm is real and needs host.
            weather = Tweaks.Choice("weatherPick", "world.weather", new[] { "clear", "rain", "fog", "sulfur", "debris" }, 1, null, own: true);
            Pages.Action("applyWeather", "world.weather", ApplyWeather, "ui.run");
            Pages.Action("overclockAll", "world.overclock", OverclockAll, "ui.run", shared: true);
            Pages.Add("world", "weather", "weatherPick", "applyWeather", "overclockAll");

            rockAmount = Tweaks.Range("rockAmount", "loot.rock", 1, 20, 1, Tweaks.Whole, null, whole: true, own: true, hardMin: 1, hardMax: 100);
            Pages.Action("giveRock", "loot.rock", GiveRocks, "ui.give");
            Pages.Add("loot", "progress", "rockAmount", "giveRock");

            // Mission setup: changes the mission picked at the drop pod terminal, before launch.
            Tweaks.HostOnly.Add("mission.setup");
            threatPick = Tweaks.Range("missionThreat", "mission.setup", 0, 8, 0, v => v < 1f ? L.T("ui.game") : Tweaks.Whole(v),
                null, whole: true, shared: true, patch: true, hardMin: 0, hardMax: 8);
            seed = Tweaks.Range("missionSeed", "mission.setup", 0, 99999, 0, v => v < 1f ? L.T("ui.game") : Tweaks.Whole(v),
                null, whole: true, own: true, hardMin: 0, hardMax: 99999999);
            Pages.Action("randomSeed", "mission.setup", () => Tweaks.Set(seed, Random.Range(1, 99999), true), "ui.run");
            modifier = Tweaks.Choice("modifierPick", "mission.setup", new string[128], 0, null, own: true);
            modifier.Max = modifier.HardMax = 0;
            modifier.Format = v => ModifierAt(v)?.Name ?? "-";
            Pages.Action("applyMission", "mission.setup", () => ChangeMission(false, false), "ui.run", shared: true);
            Pages.Action("addModifier", "mission.setup", () => ChangeMission(true, false), "ui.add", shared: true);
            Pages.Action("clearModifiers", "mission.setup", () => ChangeMission(false, true), "ui.run", shared: true);
            Pages.Add("lobby", "mission", "missionThreat", "missionSeed", "randomSeed", "applyMission");
            Tweaks.Every("modifierList", FillModifiers);

            HarmonyHost.Group("worldExtras", Patch, "mission.setup");
        }

        private static void Patch()
        {
            sendMission = Features.Method("DropPod", "SetMission_ClientRpc");
            // The threat you pick at the terminal goes through here, so a set threat wins at lock in.
            HarmonyHost.Patch("mission.setup", Features.Method("GameManager", "SetThreatLevel"), prefix: HarmonyHost.Own(typeof(WorldExtras), nameof(BeforeThreat)));
        }

        private static void BeforeThreat(ref int threat)
        {
            int t = Mathf.RoundToInt(threatPick.Value);
            if (t >= 1) threat = t;
        }

        // ---------- weather ----------
        private static void ApplyWeather()
        {
            WeatherManager w = WeatherManager.Instance;
            if (w == null) { MenuPanel.Status(L.T("ui.noWeather")); return; }
            int pick = Mathf.RoundToInt(weather.Value);
            if (pick == 4)
            {
                if (!Session.IsHost) { MenuPanel.Status(L.T("ui.needsHost")); return; }
                w.StartDebrisStorm_Server();
            }
            else
            {
                w.DisableRain();
                w.DisableFog();
                w.DisableSulfurRain(true);
                if (Session.IsHost) w.StopDebrisStorm_Server();
                if (pick == 1) w.EnableRain();
                else if (pick == 2) w.EnableFog();
                else if (pick == 3) w.EnableSulfurRain();
            }
            MenuPanel.Status(string.Format(L.T("ui.weatherSet"), weather.Format(weather.Value)));
        }

        // ---------- enemies ----------
        private static void OverclockAll() => Overclock(false);

        internal static void Overclock(bool quiet)
        {
            if (!Session.IsHost) { if (!quiet) MenuPanel.Status(L.T("ui.needsHost")); return; }
            int n = 0;
            foreach (EnemyBrain b in Object.FindObjectsByType<EnemyBrain>())
            {
                if (b == null || b.Core == null || !b.Core.IsAlive || b.Overclocked > 0f) continue;
                try { b.Overclock(); n++; }
                catch (System.Exception ex) { Log.Debug("World", "Overclock failed: " + ex.Message); }
            }
            if (!quiet) MenuPanel.Status(string.Format(L.T("ui.overclocked"), n));
        }

        // ---------- pet rocks ----------
        private static void GiveRocks()
        {
            if (PlayerData.Instance == null) return;
            SaveFeatures.Before("giveRock");
            int n = Mathf.RoundToInt(rockAmount.Value);
            for (int i = 0; i < n; i++) new PetRock(0, Random.Range(int.MinValue, int.MaxValue)).Unlock();
            MenuPanel.Status(string.Format(L.T("ui.gaveRocks"), n));
        }

        // ---------- mission setup ----------
        private static MissionModifier ModifierAt(float v)
        {
            var list = Global.Instance?.MissionModifiers;
            int i = Mathf.RoundToInt(v);
            return list != null && i >= 0 && i < list.Length ? list[i] : null;
        }

        internal static MissionModifier PickedModifier(out int index)
        {
            index = Mathf.RoundToInt(modifier.Value);
            return ModifierAt(modifier.Value);
        }

        private static void FillModifiers()
        {
            if (modifier.Max > 0 || Global.Instance?.MissionModifiers == null) return;
            modifier.Max = modifier.HardMax = Mathf.Min(Global.Instance.MissionModifiers.Length, modifier.Options.Length) - 1;
        }

        // Edits the picked mission on the host, then sends it to everyone the way the game does.
        private static void ChangeMission(bool addModifier, bool clear)
        {
            if (!Session.IsHost) { MenuPanel.Status(L.T("ui.needsHost")); return; }
            DropPod pod = DropPod.Instance;
            if (pod == null || !pod.SelectedMission.HasMission()) { MenuPanel.Status(L.T("ui.noPicked")); return; }
            ref MissionData m = ref pod.SelectedMission;
            int s = Mathf.RoundToInt(seed.Value);
            if (!addModifier && !clear && s >= 1) m.SetSeed(s);
            if (clear) m.ClearModifiers();
            if (addModifier && ModifierAt(modifier.Value) != null) m.AddModifier(Mathf.RoundToInt(modifier.Value), false, true);
            int t = Mathf.RoundToInt(threatPick.Value);
            if (t >= 1) GameManager.SetThreatLevel(t);
            try { sendMission?.Invoke(pod, new object[] { m }); }
            catch (System.Exception ex) { Log.Warn("World", "Could not send the mission: " + ex.Message); }
            Log.Info("World", "Mission set: seed " + m.Seed + ", " + m.GetModifierCount() + " modifiers, threat " + GameManager.ThreatLevel);
            MenuPanel.Status(string.Format(L.T("ui.missionSet"), m.Seed, m.GetModifierCount(), GameManager.ThreatLevel));
        }
    }
}
