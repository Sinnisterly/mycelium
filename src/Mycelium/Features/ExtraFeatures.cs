using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Mycelium
{
    // Smaller extras that sit on other tabs: enemy damage and explosions, minimap and vehicles in every
    // mission, grapple tuning, and random reload skins.
    internal static class ExtraFeatures
    {
        private static Range enemyDamage, enemyBlast, grappleRange, grappleSpeed;
        private static Toggle minimap, vehicles, grappleAir, randomReloads;
        private static FieldInfo damageField, blastField, rangeField, speedField, airField;

        // Missions set these multipliers themselves. We keep the mission's own value as the base and
        // apply ours on top, so turning ours back to x1 gives the mission's value again.
        private static float damageBase = 1f, damageSet = float.NaN, blastBase = 1f, blastSet = float.NaN;

        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        public static void Init()
        {
            Tweaks.HostOnly.Add("world.damage");
            Tweaks.HostOnly.Add("world.blast");
            Tweaks.HostOnly.Add("mission.vehicles");

            enemyDamage = Tweaks.Range("enemyDamage", "world.damage", 0, 10, 1, Tweaks.Times, null, shared: true, hardMin: 0, hardMax: 1000);
            enemyBlast = Tweaks.Range("enemyBlast", "world.blast", 0.1f, 5, 1, Tweaks.Times, null, shared: true, hardMin: 0, hardMax: 100);
            Pages.Add("world", "enemies", "enemyDamage", "enemyBlast");

            minimap = Tweaks.Toggle("alwaysMinimap", "mission.minimap", null, patch: true);
            vehicles = Tweaks.Toggle("allowVehicles", "mission.vehicles", null, shared: true, patch: true);
            Pages.Add("world", "mission", "alwaysMinimap", "allowVehicles");

            grappleRange = Tweaks.Range("grappleRange", "move.grapple", 0.5f, 5, 1, Tweaks.Times, null, hardMin: 0.1f, hardMax: 100);
            grappleSpeed = Tweaks.Range("grappleSpeed", "move.grapple", 0.5f, 5, 1, Tweaks.Times, null, hardMin: 0.1f, hardMax: 100);
            grappleAir = Tweaks.Toggle("grappleAir", "move.grapple", null);
            Pages.Add("movement", "speed", "grappleRange", "grappleSpeed", "grappleAir");

            randomReloads = Tweaks.Toggle("randomReloads", "gun.skinReload", on => Gun.RandomizeSkinReloads = on);
            Pages.Add("combat", "guns", "randomReloads");

            damageField = Features.Member("EnemyManager", "EnemyDamageMultiplier") as FieldInfo;
            blastField = Features.Member("EnemyManager", "EnemyExplosionSizeMultiplier") as FieldInfo;
            rangeField = Features.Member("Grapple", "range") as FieldInfo;
            speedField = Features.Member("Grapple", "grappleSpeed") as FieldInfo;
            airField = Features.Member("Grapple", "canGrappleToAir") as FieldInfo;

            Tweaks.Every("extras", Tick);
            HarmonyHost.Group("extras", Patch, "mission.minimap", "mission.vehicles");
        }

        private static void Patch()
        {
            var t = typeof(ExtraFeatures);
            foreach (Type type in typeof(Mission).Assembly.GetTypes().Where(x => typeof(Mission).IsAssignableFrom(x)))
            {
                MethodInfo map = type.GetMethods(Any).FirstOrDefault(m => m.Name == "GenerateMinimap" && !m.IsAbstract);
                if (map != null) HarmonyHost.Patch("mission.minimap", map, postfix: HarmonyHost.Own(t, nameof(MapOn)));
                MethodInfo car = type.GetMethods(Any).FirstOrDefault(m => m.Name == "DisableVehicles" && !m.IsAbstract);
                if (car != null) HarmonyHost.Patch("mission.vehicles", car, postfix: HarmonyHost.Own(t, nameof(CarsOn)));
            }
        }

        private static void MapOn(ref bool __result) { if (minimap.On) __result = true; }
        private static void CarsOn(ref bool __result) { if (vehicles.On) __result = false; }

        private static void Tick()
        {
            Keep(damageField, enemyDamage, ref damageBase, ref damageSet, "world.damage");
            Keep(blastField, enemyBlast, ref blastBase, ref blastSet, "world.blast");
            Grapple();
        }

        // If the game changed the value since we last set it, that new value is the base.
        private static void Keep(FieldInfo field, Range r, ref float baseValue, ref float lastSet, string feature)
        {
            if (field == null || !Features.On(feature)) return;
            if (Session.Mode == SessionMode.Guest) return;
            float now = (float)field.GetValue(null);
            if (float.IsNaN(lastSet) || Mathf.Abs(now - lastSet) > 0.0001f) baseValue = now;
            float want = baseValue * r.Value;
            if (Mathf.Abs(now - want) > 0.0001f) field.SetValue(null, want);
            lastSet = want;
        }

        private static Grapple lastGrapple;
        private static float rangeBase, speedBase;
        private static bool airBase;

        private static void Grapple()
        {
            if (rangeField == null || speedField == null || !Features.On("move.grapple")) return;
            Grapple g = global::Grapple.Instance;
            if (g == null) { lastGrapple = null; return; }
            if (g != lastGrapple)
            {
                lastGrapple = g;
                rangeBase = (float)rangeField.GetValue(g);
                speedBase = (float)speedField.GetValue(g);
                airBase = airField != null && (bool)airField.GetValue(g);
            }
            rangeField.SetValue(g, rangeBase * grappleRange.Value);
            speedField.SetValue(g, speedBase * grappleSpeed.Value);
            airField?.SetValue(g, airBase || grappleAir.On);
        }
    }
}
