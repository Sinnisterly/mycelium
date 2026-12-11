using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Mycelium
{
    // Combat > Guns, "Shots pierce". Your bullets go through enemies and hit everything in their path.
    // Each bullet family stops on a hit in its own way, so each gets its own patch:
    //   Rail bullets (most guns): the game's own pierce switch is turned on for the shot.
    //   Lasers: the game's own pierce flag reads as on.
    //   Plain projectiles (plasma, shock rods and similar): the hit deals damage and the bullet keeps flying.
    // Rockets and grenades explode on contact, so they are left alone.
    internal static class PierceFeature
    {
        private static Toggle pierce;
        private static MethodInfo tryDamage;

        // Targets each projectile already hit, so it does not damage the same part twice.
        private static readonly ConditionalWeakTable<object, HashSet<ITarget>> hits = new ConditionalWeakTable<object, HashSet<ITarget>>();

        public static Toggle Init()
        {
            pierce = Tweaks.Toggle("pierce", "gun.pierce", null, patch: true);
            tryDamage = Features.Method("SimpleProjectileBullet", "TryDamageTarget");
            HarmonyHost.Group("pierce", Patch, "gun.pierce");
            return pierce;
        }

        private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private static void Patch()
        {
            var t = typeof(PierceFeature);
            var types = typeof(RailBullet).Assembly.GetTypes();

            MethodInfo railPre = HarmonyHost.Own(t, nameof(BeforeRail)), railFin = HarmonyHost.Own(t, nameof(AfterRail));
            foreach (Type type in types.Where(x => typeof(RailBullet).IsAssignableFrom(x)))
            {
                MethodInfo m = type.GetMethod("HandleBulletCollisions", Declared, null, Type.EmptyTypes, null);
                if (m != null && !m.IsAbstract) HarmonyHost.Patch("gun.pierce", m, prefix: railPre, finalizer: railFin);
            }

            var laser = Features.Member("LaserBullet", "PiercesTargets") as PropertyInfo;
            HarmonyHost.Patch("gun.pierce", laser?.GetGetMethod(), postfix: HarmonyHost.Own(t, nameof(LaserPierces)));

            // The base projectile and the plasma bullet share the same "damage, then stop" hit.
            // Shock rods call the base, so they are covered by it.
            MethodInfo hit = HarmonyHost.Own(t, nameof(BeforeProjectileHit));
            HarmonyHost.Patch("gun.pierce", Features.Method("SimpleProjectileBullet", "OnHit"), prefix: hit);
            MethodInfo plasma = typeof(PlasmaBullet).GetMethod("OnHit", Declared);
            if (plasma != null) HarmonyHost.Patch("gun.pierce", plasma, prefix: hit);
        }

        private static bool Mine(IBullet b) => pierce.On && (b.Flags & BulletFlags.IsOwner) != 0 && (b.Flags & BulletFlags.FiredFromEnemy) == 0;

        private static void BeforeRail(RailBullet __instance, out bool __state)
        {
            __state = __instance.PierceTargets;
            if (Mine(__instance)) __instance.PierceTargets = true;
        }

        private static void AfterRail(RailBullet __instance, bool __state) => __instance.PierceTargets = __state;

        private static void LaserPierces(LaserBullet __instance, ref bool __result)
        {
            if (!__result && Mine(__instance)) __result = true;
        }

        // On an enemy hit: deal the damage once, then move the bullet just past the hit so it keeps going.
        private static bool BeforeProjectileHit(SimpleProjectileBullet __instance, ref RaycastHit hit, ref Vector3 direction, ITarget target,
            ref Vector3 ___positionNext, ref BulletData ___data)
        {
            if (target == null || !Mine(__instance)) return true;
            HashSet<ITarget> done = hits.GetOrCreateValue(__instance);
            if (done.Count > 64) done.Clear();
            if (done.Add(target) && IBullet.CanDamageTarget(target, __instance) && tryDamage != null)
            {
                float mult = ___data.range.GetDamageMultiplier((hit.point - ___data.position).magnitude);
                tryDamage.Invoke(__instance, new object[] { target, hit.point, mult, hit.collider });
            }
            Vector3 dir = direction.sqrMagnitude > 0f ? direction.normalized : Vector3.forward;
            ___positionNext = hit.point + dir * 0.3f;
            return false;
        }
    }
}
