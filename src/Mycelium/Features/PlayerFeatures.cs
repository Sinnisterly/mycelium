using System.Collections.Generic;
using System.Reflection;
using Pigeon.Movement;
using UnityEngine;

namespace Mycelium
{
    // Player tab: health, abilities and voice lines. Everything here changes only your own player.
    internal static class PlayerFeatures
    {
        private static Toggle god, noScriptKill, infiniteCharges, muteVoice, noFall, hidden;
        private static Range damageTaken, knockback, maxHealth, recharge, healing;
        private static FieldInfo maxHealthField;
        private static float gameMaxHealth = -1f, ourMaxHealth;

        public static Player Me => Player.LocalPlayer;

        public static void Init()
        {
            god = Tweaks.Toggle("godMode", "player.damage", null, patch: true);
            damageTaken = Tweaks.Range("damageTaken", "player.damage", 0, 2, 1, Tweaks.Times, null, patch: true, hardMin: 0, hardMax: 1000);
            noScriptKill = Tweaks.Toggle("noScriptKill", "player.kill", null, patch: true);
            knockback = Tweaks.Range("knockback", "player.knockback", 0, 2, 1, Tweaks.Times, null, patch: true, hardMin: 0, hardMax: 100);
            healing = Tweaks.Range("healing", "player.heal", 0, 5, 1, Tweaks.Times, null, patch: true, hardMin: 0, hardMax: 1000);
            Pages.Action("healFull", "player.health", HealFull, "ui.run");
            maxHealth = Tweaks.Range("maxHealth", "player.health", 0, 1000, 0, v => v <= 0 ? L.T("ui.game") : Tweaks.Whole(v), null,
                whole: true, hardMin: 0, hardMax: 1000000);
            noFall = Tweaks.Toggle("noFallDamage", "player.fall", null);
            Pages.Action("reviveSelf", "player.revive", ReviveSelf, "ui.run");
            Pages.Add("player", "health", "godMode", "damageTaken", "healing", "noScriptKill", "noFallDamage", "knockback", "healFull", "reviveSelf", "maxHealth");

            infiniteCharges = Tweaks.Toggle("infiniteCharges", "player.abilities", null, patch: true);
            recharge = Tweaks.Range("abilityRecharge", "player.abilities", 0.5f, 10, 1, Tweaks.Times, null, patch: true, hardMin: 0, hardMax: 1000);
            Pages.Add("player", "abilities", "infiniteCharges", "abilityRecharge", "airJumps");

            muteVoice = Tweaks.Toggle("muteVoice", "player.voice", null, patch: true);
            // Enemies pick targets on the host's game, so this only works when you host or play solo.
            Tweaks.HostOnly.Add("player.hidden");
            hidden = Tweaks.Toggle("enemiesIgnore", "player.hidden", null, patch: true);
            Pages.Add("player", "misc", "enemiesIgnore", "muteVoice");

            maxHealthField = Features.Member(P, "maxHealth") as FieldInfo;
            Tweaks.Every("maxHealth", KeepMaxHealth);
            Tweaks.Every("noFall", () => { if (noFall.On && Me != null) Me.DisableFallDamage(); });

            HarmonyHost.Group("player", Patch, "player.damage", "player.kill", "player.knockback", "player.voice", "player.abilities", "player.hidden", "player.heal");
        }

        private const string P = "Pigeon.Movement.Player";

        private static void Patch()
        {
            var t = typeof(PlayerFeatures);
            HarmonyHost.Patch("player.damage", Features.Method(P, "ApplyDamage_Owner"), prefix: HarmonyHost.Own(t, nameof(BeforeDamage)));
            MethodInfo keep = HarmonyHost.Own(t, nameof(AllowKill));
            foreach (string m in new[] { "Kill", "Kill_Client", "Kill_Server" })
                HarmonyHost.Patch("player.kill", Features.Method(P, m), prefix: keep);
            HarmonyHost.Patch("player.heal", Features.Method(P, "ApplyHeal_Owner"), prefix: HarmonyHost.Own(t, nameof(BeforeHeal)));
            HarmonyHost.Patch("player.knockback", Features.Method(P, "AddImpulseForce_ClientRpc"), prefix: HarmonyHost.Own(t, nameof(BeforePush)));
            HarmonyHost.Patch("player.voice", Features.Method(P, "PlayVoiceline_Rpc"), prefix: HarmonyHost.Own(t, nameof(AllowVoice)));
            var follow = Features.Member(P, "CanBeFollowed") as PropertyInfo;
            HarmonyHost.Patch("player.hidden", follow?.GetGetMethod(), postfix: HarmonyHost.Own(t, nameof(CanBeFollowed)));
            HarmonyHost.Patch("player.abilities", Features.Method("CooldownData", "UseCharge"), prefix: HarmonyHost.Own(t, nameof(BeforeUseCharge)));
            HarmonyHost.Patch("player.abilities", Features.Method("CooldownData", "AddCharge"), prefix: HarmonyHost.Own(t, nameof(BeforeRecharge)));
        }

        // Every heal you get (pickups, abilities, other players) passes through here on your machine.
        private static void BeforeHeal(Player __instance, ref float amount)
        {
            if (__instance == Player.LocalPlayer && amount > 0f) amount *= healing.Value;
        }

        // Runs before the game applies damage to a player on its owner's machine.
        private static bool BeforeDamage(Player __instance, ref DamageData data)
        {
            if (__instance != Me) return true;
            if (god.On) return false;
            float scale = damageTaken.Value;
            data.damage *= scale;
            data.effectAmount *= scale;
            return true;
        }

        // A kill while you still have health came from a script, like the reward spinner.
        // Real deaths drop health to 0 first, and falling out of the world is always allowed.
        private static bool AllowKill(Player __instance)
        {
            if (!noScriptKill.On || __instance != Me) return true;
            return __instance.Health <= 0f || __instance.transform.position.y < -400f;
        }

        private static void BeforePush(Player __instance, ref Vector3 force)
        {
            if (__instance == Me) force *= knockback.Value;
        }

        private static bool AllowVoice(Player __instance) => !(muteVoice.On && __instance == Me);

        private static void HealFull()
        {
            Player me = Me;
            if (me == null || !me.IsAlive) return;
            me.Heal(me.MaxHealth - me.Health, null);
        }

        // 0 means the game's own value. Upgrades and respawns reset max health, so it is kept every frame.
        // The game's value is remembered so it comes back when the slider returns to 0.
        private static void KeepMaxHealth()
        {
            Player me = Me;
            if (me == null || maxHealthField == null || !Features.On("player.health")) return;
            float want = maxHealth.Value;
            float now = me.MaxHealth;
            if (want > 0f)
            {
                if (Mathf.Approximately(now, want)) return;
                if (!Mathf.Approximately(now, ourMaxHealth)) gameMaxHealth = now;
                maxHealthField.SetValue(me, want);
                ourMaxHealth = want;
                if (me.Health > want) me.SetHealth(want);
            }
            else if (ourMaxHealth > 0f)
            {
                if (Mathf.Approximately(now, ourMaxHealth) && gameMaxHealth > 0f)
                {
                    maxHealthField.SetValue(me, gameMaxHealth);
                    if (me.Health > gameMaxHealth) me.SetHealth(gameMaxHealth);
                }
                ourMaxHealth = 0f;
            }
        }

        // Enemies choose only players that can be followed, so they pass you by.
        private static void CanBeFollowed(Player __instance, ref bool __result)
        {
            if (hidden.On && __instance == Me && Tweaks.Blocked("player.hidden", false) == null) __result = false;
        }

        // Brings you back where you stand, the same way the game's own respawn points do.
        private static void ReviveSelf()
        {
            Player me = Me;
            if (me == null) return;
            if (me.IsAlive) { MenuPanel.Status(L.T("ui.alreadyAlive")); return; }
            me.Resurrect_ServerRpc(me.PhysicsPosition, me.transform.rotation);
        }

        // Every ability, grenade and gear skill keeps its charge in the game's cooldown data.
        // Only player gear uses it, so enemies are not changed.
        // With no cooldown, using a charge takes nothing.
        private static bool BeforeUseCharge() => !infiniteCharges.On;

        // Faster recharge: every bit of charge the game adds is multiplied.
        private static void BeforeRecharge(ref float amount)
        {
            if (amount > 0f) amount *= recharge.Value;
        }
    }
}
