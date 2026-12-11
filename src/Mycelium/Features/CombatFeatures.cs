using System;
using System.Linq;
using System.Reflection;
using Pigeon.Movement;
using UnityEngine;

namespace Mycelium
{
    // Combat tab: guns and aim. Only guns you own are changed; your save is never touched.
    internal static class CombatFeatures
    {
        private static Toggle infiniteAmmo, reloadAnywhere, magicBullets, autoFire;
        private static Range fireRate, reloadSpeed, multishot, element, hitRadius, aimAssist, aimMode, gunDamage, recoil, spread, bulletSpeed, ricochets;
        private static HotkeyAction aimKey;
        private static FieldInfo deviceField;

        // Game colliders that hold enemies, and the walls that block a line of sight (from PlayerLook).
        private const int EnemyMask = 344192, WallMask = 8193;

        private static readonly EffectType[] Elements = { EffectType.Normal, EffectType.Fire, EffectType.Acid, EffectType.Shock, EffectType.Cryo };

        public static void Init()
        {
            infiniteAmmo = Tweaks.Toggle("infiniteAmmo", "gun.ammo", null, patch: true);
            fireRate = Tweaks.Range("fireRate", "gun.rate", 0.5f, 5, 1, Tweaks.Times, null, patch: true, hardMin: 0.01f, hardMax: 1000);
            reloadSpeed = Tweaks.Range("reloadSpeed", "gun.reload", 0.5f, 10, 1, Tweaks.Times, null, patch: true, hardMin: 0.01f, hardMax: 1000);
            reloadAnywhere = Tweaks.Toggle("reloadAnywhere", "gun.reloadAnywhere", null, patch: true);
            multishot = Tweaks.Range("bulletsPerShot", "gun.multishot", 1, 10, 1, Tweaks.Times, null, whole: true, patch: true, hardMin: 1, hardMax: 100);
            element = Tweaks.Choice("element", "gun.bullets", new[] { "off", "fire", "acid", "shock", "cryo" }, 0, null, patch: true);
            gunDamage = Tweaks.Range("gunDamage", "gun.bullets", 0.5f, 10, 1, Tweaks.Times, null, patch: true, hardMin: 0, hardMax: 100000);
            recoil = Tweaks.Range("recoil", "gun.recoil", 0, 100, 100, Tweaks.Percent, null, whole: true, patch: true, hardMin: 0, hardMax: 1000);
            spread = Tweaks.Range("spread", "gun.spread", 0, 100, 100, Tweaks.Percent, null, whole: true, patch: true, hardMin: 0, hardMax: 1000);
            bulletSpeed = Tweaks.Range("bulletSpeed", "gun.bullets", 0.5f, 10, 1, Tweaks.Times, null, patch: true, hardMin: 0.05f, hardMax: 1000);
            ricochets = Tweaks.Range("ricochets", "gun.bullets", 0, 10, 0, v => "+" + Tweaks.Whole(v), null, whole: true, patch: true, hardMin: 0, hardMax: 100);
            autoFire = Tweaks.Toggle("autoFire", "gun.auto", null, patch: true);
            PierceFeature.Init();
            Pages.Add("combat", "guns", "infiniteAmmo", "fireRate", "reloadSpeed", "reloadAnywhere", "autoFire", "gunDamage", "recoil", "spread",
                "bulletsPerShot", "bulletSpeed", "ricochets", "pierce", "element");

            // When the aim rows work: always, while holding the game's aim button, or while holding our own key.
            aimMode = Tweaks.Choice("aimMode", null, new[] { "always", "aiming", "key" }, 1, null, own: true);
            Pages.HoldKey("aimKey", null);
            aimKey = Hotkeys.Find("aimKey").Keys[0];
            aimAssist = Tweaks.Range("aimAssist", "aim.assist", 0, 100, 0, Tweaks.Percent, null, whole: true, patch: true, hardMin: 0, hardMax: 1000);
            magicBullets = Tweaks.Toggle("magicBullets", "gun.bullets", null, patch: true);
            hitRadius = Tweaks.Range("hitRadius", "gun.bullets", 0, 2, 0, Radius, null, patch: true, hardMin: 0, hardMax: 50);
            Pages.Add("combat", "aim", "aimMode", "aimKey", "aimAssist", "magicBullets", "hitRadius");

            deviceField = Features.Member("PlayerInput", "<Device>k__BackingField") as FieldInfo;
            HarmonyHost.Group("guns", Patch, "gun.ammo", "gun.rate", "gun.reload", "gun.reloadAnywhere", "gun.multishot", "gun.bullets", "aim.assist", "gun.recoil", "gun.spread", "gun.auto");
        }

        private const string P = "Pigeon.Movement.Player";

        private static void Patch()
        {
            var t = typeof(CombatFeatures);
            var ammo = Features.Member("Gun", "RemainingAmmo") as PropertyInfo;
            HarmonyHost.Patch("gun.ammo", ammo?.GetSetMethod(true), prefix: HarmonyHost.Own(t, nameof(KeepAmmo)));
            HarmonyHost.Patch("gun.rate", Features.Method(P, "ModifyFireInterval"), postfix: HarmonyHost.Own(t, nameof(FireInterval)));
            HarmonyHost.Patch("gun.reload", Features.Method(P, "ModifyReloadDuration"), postfix: HarmonyHost.Own(t, nameof(ReloadDuration)));
            HarmonyHost.Patch("gun.reloadAnywhere", Features.Method("Gun", "CanReload"), postfix: HarmonyHost.Own(t, nameof(CanReload)));
            HarmonyHost.Patch("gun.multishot", Features.Method("Gun", "Fire"),
                prefix: HarmonyHost.Own(t, nameof(BeforeFire)), finalizer: HarmonyHost.Own(t, nameof(AfterFire)));
            HarmonyHost.Patch("aim.assist", Features.Method("Pigeon.Movement.PlayerLook", "GetAimAssistDelta"),
                prefix: HarmonyHost.Own(t, nameof(BeforeAimAssist)), finalizer: HarmonyHost.Own(t, nameof(AfterAimAssist)));

            // Many guns override ModifyBulletData, so every override is patched as well as the base.
            MethodInfo pre = HarmonyHost.Own(t, nameof(BulletEnter)), post = HarmonyHost.Own(t, nameof(ChangeBullet)), fin = HarmonyHost.Own(t, nameof(BulletExit));
            MethodInfo baseMethod = Features.Method("Gun", "ModifyBulletData");
            HarmonyHost.Patch("gun.bullets", baseMethod, pre, post, fin);
            int overrides = 0;
            foreach (Type type in typeof(Gun).Assembly.GetTypes().Where(x => x != typeof(Gun) && typeof(Gun).IsAssignableFrom(x)))
            {
                MethodInfo m = type.GetMethod("ModifyBulletData", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (m == null || m.IsAbstract || m.GetParameters().Length != 2) continue;
                HarmonyHost.Patch("gun.bullets", m, pre, post, fin);
                overrides++;
            }
            Log.Info("Combat", "Bullet changes cover the base gun and " + overrides + " gun types");

            HarmonyHost.Patch("gun.auto", Features.Method("Gun", "TryFire"),
                prefix: HarmonyHost.Own(t, nameof(BeforeTryFire)), finalizer: HarmonyHost.Own(t, nameof(AfterTryFire)));

            // Recoil: every gun's kick goes through RecoilData, which only your own guns use.
            HarmonyHost.Patch("gun.recoil", Features.Method("RecoilData", "AddRecoil"), prefix: HarmonyHost.Own(t, nameof(BeforeRecoil)));

            // Spread: some guns have their own GetSpread, so each one is patched, with the same once-only guard as bullets.
            MethodInfo sPre = HarmonyHost.Own(t, nameof(SpreadEnter)), sPost = HarmonyHost.Own(t, nameof(ChangeSpread)), sFin = HarmonyHost.Own(t, nameof(SpreadExit));
            HarmonyHost.Patch("gun.spread", Features.Method("Gun", "GetSpread"), sPre, sPost, sFin);
            foreach (Type type in typeof(Gun).Assembly.GetTypes().Where(x => x != typeof(Gun) && typeof(Gun).IsAssignableFrom(x)))
            {
                MethodInfo m = type.GetMethod("GetSpread", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly, null, new[] { typeof(int) }, null);
                if (m != null && !m.IsAbstract) HarmonyHost.Patch("gun.spread", m, sPre, sPost, sFin);
            }
        }

        private static bool Mine(Gun gun) => gun != null && gun.IsOwner;

        private static string Radius(float v) => v <= 0f ? L.T("ui.game") : v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " m";

        // True while the aim rows should work, by the Aim mode row.
        private static bool Aiming()
        {
            switch (Mathf.RoundToInt(aimMode.Value))
            {
                case 0: return true;
                case 1: return PlayerInput.Controls != null && PlayerInput.Controls.Player.Aim.IsPressed();
                default: return !MenuPanel.Typing && aimKey.Current.IsSet && aimKey.Current.IsHeld();
            }
        }

        // Ammo only goes up while infinite ammo is on. Reloads and pickups still work.
        private static bool KeepAmmo(Gun __instance, float value) =>
            !(infiniteAmmo.On && Mine(__instance) && value < __instance.RemainingAmmo);

        private static void FireInterval(Player __instance, ref float __result)
        {
            if (__instance == Player.LocalPlayer && fireRate.Value > 0f) __result /= fireRate.Value;
        }

        private static void ReloadDuration(Player __instance, ref float __result)
        {
            if (__instance == Player.LocalPlayer && reloadSpeed.Value > 0f) __result /= reloadSpeed.Value;
        }

        // The game blocks reloads while sprinting, jumping or sliding. Guns that can't reload at all stay that way.
        private static void CanReload(Gun __instance, ref bool __result, bool ___canReload)
        {
            if (!__result && ___canReload && reloadAnywhere.On && Mine(__instance)) __result = true;
        }

        // More bullets for this one shot only. The gun's own number is put back after, even if the game throws.
        private static void BeforeFire(Gun __instance, out int __state)
        {
            __state = -1;
            int times = Mathf.RoundToInt(multishot.Value);
            if (times <= 1 || !Mine(__instance)) return;
            ref GunData data = ref __instance.GunData;
            __state = data.bulletsPerShot;
            data.bulletsPerShot = Mathf.Max(1, data.bulletsPerShot) * times;
        }

        private static void AfterFire(Gun __instance, int __state)
        {
            if (__state >= 0) __instance.GunData.bulletsPerShot = __state;
        }

        // The game turns aim assist off for mouse and keyboard. For this one call, it is told a gamepad is used.
        private static void BeforeAimAssist(out object __state)
        {
            __state = null;
            if (aimAssist.Value <= 0f || deviceField == null || !Aiming()) return;
            __state = (deviceField.GetValue(null), PlayerLook.AimAssistIntensity);
            deviceField.SetValue(null, PlayerInput.DeviceType.GamepadDefault);
            PlayerLook.AimAssistIntensity = aimAssist.Value / 50f;
        }

        private static void AfterAimAssist(object __state)
        {
            if (!(__state is ValueTuple<object, float> s)) return;
            deviceField.SetValue(null, s.Item1);
            PlayerLook.AimAssistIntensity = s.Item2;
        }

        // An override often calls the base, so the change is made once, by the outermost call.
        [ThreadStatic] private static int bulletDepth;

        private static void BulletEnter() => bulletDepth++;
        private static void BulletExit() => bulletDepth--;

        // Auto fire: the gun counts as automatic while it decides whether to shoot.
        private static void BeforeTryFire(Gun __instance, ref GunData ___gunData, out int __state)
        {
            __state = -1;
            if (!autoFire.On || !Mine(__instance) || ___gunData.automatic > 0) return;
            __state = ___gunData.automatic;
            ___gunData.automatic = 1;
        }

        private static void AfterTryFire(ref GunData ___gunData, int __state)
        {
            if (__state >= 0) ___gunData.automatic = __state;
        }

        private static void BeforeRecoil(ref float multiplier) => multiplier *= recoil.Value / 100f;

        [ThreadStatic] private static int spreadDepth;

        private static void SpreadEnter() => spreadDepth++;
        private static void SpreadExit() => spreadDepth--;

        private static void ChangeSpread(Gun __instance, ref Vector2 __result)
        {
            if (spreadDepth == 1 && Mine(__instance)) __result *= spread.Value / 100f;
        }

        private static void ChangeBullet(Gun __instance, ref BulletData data)
        {
            if (bulletDepth != 1 || !Mine(__instance)) return;
            if (!Mathf.Approximately(gunDamage.Value, 1f)) data.damage *= gunDamage.Value;
            if (!Mathf.Approximately(bulletSpeed.Value, 1f)) data.speed *= bulletSpeed.Value;
            if (ricochets.Value >= 1f) data.maxBounces += Mathf.RoundToInt(ricochets.Value);
            int e = Mathf.RoundToInt(element.Value);
            if (e > 0 && e < Elements.Length)
            {
                data.damageEffect = Elements[e];
                data.damageEffectAmount = Mathf.Max(data.damageEffectAmount, data.damage);
            }
            // The game's magnetism is the radius of each bullet's hit check, and many guns use 0.
            // This sets a smallest radius, so it works on every gun.
            bool aiming = (hitRadius.Value > 0f || magicBullets.On) && Aiming();
            if (aiming && hitRadius.Value > data.targetMagnetism) data.targetMagnetism = hitRadius.Value;
            if (aiming && magicBullets.On) AimAtNearest(ref data);
        }

        // Points the bullet at the closest enemy part in a 30 degree cone that is not behind a wall.
        private static void AimAtNearest(ref BulletData data)
        {
            Vector3 from = data.position, forward = data.direction.sqrMagnitude > 0 ? data.direction.normalized : data.rotation * Vector3.forward;
            float bestAngle = 30f;
            Vector3 best = default;
            bool found = false;
            using (var e = default(IDamageSource.TargetEnumerator))
            {
                if (!e.GetTargetsInSphere(from, 150f, EnemyMask, TargetType.Enemy)) return;
                while (e.MoveNext())
                {
                    ITarget target = e.Current;
                    if (!target.IsAlive) continue;
                    Vector3 center = e.CurrentCollider.bounds.center, to = center - from;
                    float angle = Vector3.Angle(forward, to), dist = to.magnitude;
                    if (angle >= bestAngle || dist < 0.01f) continue;
                    if (Physics.Raycast(from, to / dist, dist, WallMask)) continue;
                    bestAngle = angle;
                    best = center;
                    found = true;
                }
            }
            if (!found) return;
            data.direction = (best - from).normalized;
            data.rotation = Quaternion.LookRotation(data.direction);
        }
    }
}
