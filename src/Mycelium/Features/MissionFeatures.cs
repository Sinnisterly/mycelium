using System;
using System.Linq;
using System.Reflection;
using Pigeon.Movement;
using UnityEngine;

namespace Mycelium
{
    // World tab, Extract part: finishing a mission the game's own way, the drop pod, and mission rewards.
    //
    // A mission only really ends when the drop pod launches. Ending it any other way leaves the game
    // thinking it is over while nobody can leave, so "Complete mission" launches the pod as a success.
    internal static class MissionFeatures
    {
        private static Range podTime, rewards;
        private static bool forceWin, rewarding;

        public static float RewardFactor => rewarding ? rewards.Value : 1f;

        public static void Init()
        {
            Tweaks.HostOnly.Add("mission.pod");
            Pages.Action("callPod", "mission.call", CallPod, "ui.run");
            podTime = Tweaks.Range("podTime", "mission.pod", 0, 120, 0, v => v <= 0f ? L.T("ui.game") : Tweaks.Whole(Mathf.Max(10f, v)) + " s",
                null, whole: true, shared: true, patch: true, hardMin: 0, hardMax: 600);
            rewards = Tweaks.Range("missionRewards", "mission.rewards", 1, 10, 1, Tweaks.Times, null, patch: true, hardMin: 0, hardMax: 1000);
            Pages.Add("world", "extract", "callPod", "podTime", "completeMission", "missionRewards");
            HarmonyHost.Group("mission", Patch, "mission.pod", "mission.rewards", "world.mission");
        }

        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private static void Patch()
        {
            var t = typeof(MissionFeatures);
            HarmonyHost.Patch("world.mission", Features.Method("MissionManager", "CompleteMission_Server"), prefix: HarmonyHost.Own(t, nameof(BeforeComplete)));
            HarmonyHost.Patch("mission.pod", Features.Method("ExtractObjective", "CallDropPod_Server"), prefix: HarmonyHost.Own(t, nameof(BeforePod)));
            HarmonyHost.Patch("mission.rewards", Features.Method("PlayerData", "AddGearXP"), prefix: HarmonyHost.Own(t, nameof(BeforeXP)));

            // Mission-end rewards are handed out inside a coroutine. While it runs, rewards are multiplied.
            Type step = typeof(MissionManager).GetNestedTypes(BindingFlags.NonPublic).FirstOrDefault(x => x.Name.Contains("OnMissionCompleteCoroutine"));
            MethodInfo next = step?.GetMethod("MoveNext", Any);
            if (next == null) { Features.Disable("mission.rewards", "mission reward step not found"); return; }
            HarmonyHost.Patch("mission.rewards", next, prefix: HarmonyHost.Own(t, nameof(RewardStart)), finalizer: HarmonyHost.Own(t, nameof(RewardEnd)));
        }

        private static void BeforeComplete(ref bool completed) { if (forceWin) completed = true; }

        private static void BeforePod(ref float ___dropPodCallInTime)
        {
            float v = podTime.Value;
            if (v > 0f) ___dropPodCallInTime = Mathf.Max(10f, v);
        }

        private static void BeforeXP(ref int xp)
        {
            if (rewarding && xp > 0) xp = Mathf.RoundToInt(xp * rewards.Value);
        }

        private static void RewardStart() => rewarding = !Mathf.Approximately(rewards.Value, 1f);
        private static Exception RewardEnd(Exception __exception) { rewarding = false; return __exception; }

        // Calls the drop pod to where you stand, once the mission is at its extraction step.
        public static void CallPod()
        {
            var manager = MissionManager.Instance;
            Player me = Player.LocalPlayer;
            if (manager == null || me == null || GameManager.Instance == null) return;
            if (!(manager.CurrentObjective is ICanCallExtract extract)) { MenuPanel.Status(L.T("ui.noExtract")); return; }
            if (!extract.CanCallExtraction()) { MenuPanel.Status(L.T("ui.podComing")); return; }
            GameManager.Instance.RequestExtraction(me.PhysicsPosition);
            MenuPanel.Status(L.T("ui.podCalled"));
        }

        // Launches the drop pod now and counts the mission as a success.
        public static void Finish()
        {
            var manager = MissionManager.Instance;
            if (manager == null || !manager.IsMissionActive) { MenuPanel.Status(L.T("ui.noMission")); return; }
            forceWin = true;
            try
            {
                if (DropPod.Instance != null) DropPod.Instance.LaunchFromMission_Server();
                else manager.CompleteMission_Server(true);
            }
            finally { forceWin = false; }
            MenuPanel.Status(L.T("ui.missionDone"));
        }
    }
}
