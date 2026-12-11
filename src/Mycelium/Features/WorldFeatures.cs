using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Pigeon.Movement;
using UnityEngine;

namespace Mycelium
{
    // World tab: enemies and mission. Most of this runs on the host's game, so guests see "Needs host".
    // Everything here except weekly missions is SHARED, so "Don't affect co-op" skips it.
    internal static class WorldFeatures
    {
        private static Toggle freeze, noWaves, oneHit, weekly;
        private static Range enemyHealth, enemyCount, maxPlayers, gameSpeed;
        private static bool speedSet;
        private static readonly HashSet<EnemyBrain> stopped = new HashSet<EnemyBrain>();

        public static void Init()
        {
            foreach (string f in new[] { "world.freeze", "world.health", "world.count", "world.waves", "world.lobby", "world.objective", "world.kill", "world.mission", "mission.revives", "world.speed" })
                Tweaks.HostOnly.Add(f);

            freeze = Tweaks.Toggle("freezeEnemies", "world.freeze", null, shared: true, patch: true);
            enemyHealth = Tweaks.Range("enemyHealth", "world.health", 0.1f, 10, 1, Tweaks.Times, null, shared: true, patch: true, hardMin: 0.01f, hardMax: 10000);
            enemyCount = Tweaks.Range("enemyCount", "world.count", 0, 5, 1, Tweaks.Times, null, shared: true, patch: true, hardMin: 0, hardMax: 100);
            noWaves = Tweaks.Toggle("noWaves", "world.waves", null, shared: true, patch: true);
            oneHit = Tweaks.Toggle("oneHitKills", "world.onehit", null, shared: true, patch: true);
            Pages.Action("killAll", "world.kill", KillAll, "ui.run", shared: true);
            Pages.Add("world", "enemies", "freezeEnemies", "enemyHealth", "enemyCount", "noWaves", "oneHitKills", "killAll");

            maxPlayers = Tweaks.Range("maxPlayers", "world.lobby", 0, 16, 0, v => v <= 0 ? L.T("ui.game") : Tweaks.Whole(v), SetLobbySize,
                whole: true, shared: true, patch: true, hardMin: 0, hardMax: 250);
            weekly = Tweaks.Toggle("replayWeekly", "world.weekly", null, patch: true);
            Pages.Action("completeObjective", "world.objective", CompleteObjective, "ui.run", shared: true);
            Pages.Action("addRevive", "mission.revives", AddRevive, "ui.add", shared: true);
            Pages.Action("completeMission", "world.mission", MissionFeatures.Finish, "ui.run", shared: true);
            gameSpeed = Tweaks.Range("gameSpeed", "world.speed", 0.1f, 3, 1, Tweaks.Times, null, shared: true, hardMin: 0.05f, hardMax: 10);
            Tweaks.Every("gameSpeed", KeepSpeed);
            Pages.Add("world", "mission", "gameSpeed", "maxPlayers", "replayWeekly", "addRevive", "completeObjective");

            HarmonyHost.Group("world", Patch, "world.freeze", "world.health", "world.count", "world.waves", "world.onehit", "world.lobby", "world.weekly");
        }

        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private static void Patch()
        {
            var t = typeof(WorldFeatures);
            MethodInfo hold = HarmonyHost.Own(t, nameof(Hold));
            HarmonyHost.Patch("world.freeze", Features.Method("EnemyBrain", "Update"), prefix: hold);
            HarmonyHost.Patch("world.freeze", Features.Method("EnemyBrain", "FixedUpdate"), prefix: hold);

            // Every spawn passes through the overload that takes a health multiplier.
            foreach (MethodInfo m in typeof(EnemyManager).GetMethods(Any))
                if (m.Name == "SpawnEnemy_Server" && m.GetParameters().Any(p => p.Name == "healthMultiplier"))
                    HarmonyHost.Patch("world.health", m, prefix: HarmonyHost.Own(t, nameof(BeforeSpawn)));

            MethodInfo count = HarmonyHost.Own(t, nameof(Count));
            HarmonyHost.Patch("world.count", Features.Method("EnemyManager", "ModifyEnemyCount"), postfix: count);
            HarmonyHost.Patch("world.count", Features.Method("EnemyManager", "GetEnemyGroupCount"), postfix: count);

            // No waves: the ambient spawner is off during each update, and the wave starters do nothing.
            HarmonyHost.Patch("world.waves", Features.Method("EnemyManager", "Update"),
                prefix: HarmonyHost.Own(t, nameof(BeforeManager)), finalizer: HarmonyHost.Own(t, nameof(AfterManager)));
            MethodInfo skip = HarmonyHost.Own(t, nameof(SkipWave));
            foreach (MethodInfo m in typeof(EnemyManager).GetMethods(Any))
                if ((m.Name == "SpawnWave" || m.Name == "SpawnWave_Server" || m.Name == "StartSpawningWave_Server") && m.ReturnType == typeof(void))
                    HarmonyHost.Patch("world.waves", m, prefix: skip);

            // Enemy parts override Damage, so each override is patched as well as the base.
            MethodInfo hit = HarmonyHost.Own(t, nameof(BeforeHit));
            foreach (Type type in typeof(EnemyPart).Assembly.GetTypes().Where(x => typeof(EnemyPart).IsAssignableFrom(x)))
            {
                MethodInfo m = type.GetMethods(Any).FirstOrDefault(x => x.Name == "Damage" && !x.IsAbstract && x.GetParameters().Length == 3);
                if (m != null) HarmonyHost.Patch("world.onehit", m, prefix: hit);
            }

            MethodInfo lobby = HarmonyHost.Own(t, nameof(MaxPlayers));
            foreach (Type type in typeof(Mission).Assembly.GetTypes().Where(x => typeof(Mission).IsAssignableFrom(x)))
            {
                MethodInfo m = type.GetMethods(Any).FirstOrDefault(x => x.Name == "GetMaxPlayers" && !x.IsAbstract);
                if (m != null) HarmonyHost.Patch("world.lobby", m, postfix: lobby);
            }
            HarmonyHost.Patch("world.lobby", Features.Method("Online", "SetMaxLobbyPlayers"), prefix: HarmonyHost.Own(t, nameof(BeforeLobbySize)));

            HarmonyHost.Patch("world.weekly", Features.Method("PlayerData", "GetMissionCompletedWeek"), postfix: HarmonyHost.Own(t, nameof(CompletedWeek)));
        }

        // Frozen enemies skip their brain on the host and their walking is paused. They walk again when it turns off.
        private static bool Hold(EnemyBrain __instance)
        {
            if (!__instance.IsServer) return true;
            var agent = __instance.NavAgent;
            if (freeze.On)
            {
                if (agent != null && agent.isOnNavMesh && !agent.isStopped) { agent.isStopped = true; stopped.Add(__instance); }
                return false;
            }
            if (stopped.Remove(__instance) && agent != null && agent.isOnNavMesh) agent.isStopped = false;
            return true;
        }

        private static void BeforeSpawn(ref float healthMultiplier) => healthMultiplier *= enemyHealth.Value;

        private static void Count(ref int __result)
        {
            float m = enemyCount.Value;
            if (!Mathf.Approximately(m, 1f)) __result = Mathf.Max(0, Mathf.RoundToInt(__result * m));
        }

        private static void BeforeManager(ref bool ___enableAmbientWave, out bool __state)
        {
            __state = ___enableAmbientWave;
            if (noWaves.On) ___enableAmbientWave = false;
        }

        private static void AfterManager(ref bool ___enableAmbientWave, bool __state) => ___enableAmbientWave = __state;

        private static bool SkipWave() => !noWaves.On;

        // Your hits do enough damage to kill any part. As a guest, the hit is sent to the host like any other.
        private static void BeforeHit(ref DamageData data, IDamageSource source)
        {
            if (source == null || !(source.GetBase() is Player p)) return;
            if ((oneHit.On && p == Player.LocalPlayer) || Lobby.InstaKill) data.damage = Mathf.Max(data.damage, 10000000f);
        }

        private static void MaxPlayers(ref int __result)
        {
            int n = Mathf.RoundToInt(maxPlayers.Value);
            if (n > 0) __result = n;
        }

        private static void BeforeLobbySize(ref int count)
        {
            int n = Mathf.RoundToInt(maxPlayers.Value);
            if (n > 0) count = n;
        }

        // A new size applies to the open lobby at once when you host one.
        private static void SetLobbySize(float v)
        {
            if (v <= 0f || Session.Mode == SessionMode.Guest) return;
            Online.SetMaxLobbyPlayers(Mathf.RoundToInt(v));
        }

        private static void CompletedWeek(ref int __result)
        {
            if (weekly.On) __result = 0;
        }

        // Kills every living enemy the host's game knows about.
        internal static void KillAll()
        {
            int n = 0;
            foreach (EnemyBrain e in UnityEngine.Object.FindObjectsByType<EnemyBrain>())
                if (e != null && e.IsAlive) { e.KillBrain_Server(); n++; }
            MenuPanel.Status(string.Format(L.T("ui.killed"), n));
        }

        private static void AddRevive()
        {
            var m = MissionManager.Instance;
            if (m == null) return;
            if (m.RemainingTeamRevives < 0) { MenuPanel.Status(L.T("ui.unlimitedRevives")); return; }
            m.SetTeamRevives_Server(m.RemainingTeamRevives + 1);
            MenuPanel.Status(string.Format(L.T("ui.revivesNow"), m.RemainingTeamRevives + 1));
        }

        // Game speed: kept every frame while changed, and set back to normal once when it returns to x1.
        private static void KeepSpeed()
        {
            float v = gameSpeed.Value;
            bool on = !Mathf.Approximately(v, 1f) && Tweaks.Blocked("world.speed", true) == null;
            if (on) { Time.timeScale = v; speedSet = true; }
            else if (speedSet) { Time.timeScale = 1f; speedSet = false; }
        }

        public static float RewardFactor => MissionFeatures.RewardFactor;

        // At the extraction step, completing it means calling the pod (the step ends when the pod leaves).
        private static void CompleteObjective()
        {
            var manager = MissionManager.Instance;
            if (manager == null || !(manager.CurrentObjective is ObjectiveBase objective)) { MenuPanel.Status(L.T("ui.noObjective")); return; }
            if (objective is ExtractObjective) { MissionFeatures.CallPod(); return; }
            objective.Complete(true);
            MenuPanel.Status(L.T("ui.objectiveDone"));
        }
    }
}
