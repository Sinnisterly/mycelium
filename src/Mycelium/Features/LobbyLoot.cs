using System.Reflection;
using Unity.Netcode;
using UnityEngine;

namespace Mycelium
{
    // World tab, Lobby loot part. Host only.
    //
    // When an enemy dies, the host's game tells every player's game "spawn loot here", and each game
    // rolls that drop for its own player. Guests get real upgrades for their own gear without the mod.
    // These rows send that message more often. A set rarity uses the game's other drop call, which only
    // works from an enemy that has just died, so Loot rain always uses the game's own rarity roll.
    internal static class LobbyLoot
    {
        private static Range chance, count, resourceShare, rarity, rainAmount;
        private static MethodInfo sendDrop;
        public static float DoubleUntil;   // the Double loot power-up
        private static bool Double => Time.time < DoubleUntil;

        public static void Init()
        {
            Tweaks.HostOnly.Add("lobby.loot");
            chance = Tweaks.Range("lootChance", "lobby.loot", 0, 100, 0, v => v <= 0f ? L.T("ui.off") : Tweaks.Whole(v) + "%",
                null, whole: true, shared: true, patch: true, hardMin: 0, hardMax: 100);
            count = Tweaks.Range("lootCount", "lobby.loot", 1, 20, 1, Tweaks.Whole, null, whole: true, shared: true, hardMin: 1, hardMax: 100);
            resourceShare = Tweaks.Range("lootResources", "lobby.loot", 0, 100, 25, Tweaks.Percent, null, whole: true, shared: true, hardMin: 0, hardMax: 100);
            rarity = Tweaks.Choice("lootRarity", "lobby.loot", new[] { "game", "standard", "rare", "epic", "exotic" }, 0, null, shared: true);
            rainAmount = Tweaks.Range("rainAmount", "lobby.loot", 1, 50, 10, Tweaks.Whole, null, whole: true, own: true, hardMin: 1, hardMax: 200);
            Pages.Action("lootRain", "lobby.loot", Rain, "ui.run", shared: true);
            Pages.Add("lobby", "loot", "lootChance", "lootCount", "lootResources", "lootRarity", "rainAmount", "lootRain");
            HarmonyHost.Group("lobbyLoot", Patch, "lobby.loot");
        }

        private static void Patch()
        {
            sendDrop = Features.Method("EnemyCore", "OnSpawnedUpgrades_Server");
            HarmonyHost.Patch("lobby.loot", Features.Method("EnemyCore", "SpawnUpgrade"), postfix: HarmonyHost.Own(typeof(LobbyLoot), nameof(AfterKill)));
        }

        // Runs on the host after the game decides an enemy's own drop. Every enemy rolls, not only the big ones.
        private static void AfterKill(EnemyCore __instance, Vector3 position)
        {
            if (!Session.IsHost || LevelData.IsHub || __instance == null) return;
            float c = chance.Value;
            if (c > 0f && Random.value * 100f <= c) Send(__instance, position, Mathf.RoundToInt(count.Value), true);
            if (Double) Send(__instance, position, 1, true);
            Lobby.OnKill(__instance, position);
        }

        internal static void Send(EnemyCore core, Vector3 position, int n, bool dead)
        {
            int pick = Mathf.RoundToInt(rarity.Value);
            float share = resourceShare.Value / 100f;
            for (int i = 0; i < n; i++)
            {
                bool resource = Random.value < share;
                try
                {
                    if (!resource && pick > 0 && dead && GameManager.Instance != null)
                        GameManager.Instance.SpawnUpgrade_Rpc(new NetworkBehaviourReference(core), position, (Rarity)(pick - 1), 1.4f);
                    else
                        sendDrop?.Invoke(core, new object[] { position, resource });
                }
                catch (System.Exception ex)
                {
                    Log.Debug("Loot", "Drop failed: " + ex.Message);
                    return;
                }
            }
        }

        // Drops at your feet for everyone. The message has to come from an enemy, so one must be in the level.
        private static void Rain()
        {
            if (!Session.IsHost) { MenuPanel.Status(L.T("ui.needsHost")); return; }
            Pigeon.Movement.Player me = Pigeon.Movement.Player.LocalPlayer;
            if (me == null || LevelData.IsHub) { MenuPanel.Status(L.T("ui.noMission")); return; }
            EnemyCore from = null;
            foreach (EnemyCore c in Object.FindObjectsByType<EnemyCore>())
                if (c != null && c.IsSpawned) { from = c; break; }
            if (from == null) { MenuPanel.Status(L.T("ui.noEnemyForRain")); return; }
            int n = Mathf.RoundToInt(rainAmount.Value);
            Send(from, me.transform.position + Vector3.up * 1.5f, n, false);
            MenuPanel.Status(string.Format(L.T("ui.rained"), n));
        }
    }
}
