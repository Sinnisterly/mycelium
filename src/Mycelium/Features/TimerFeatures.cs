using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Mycelium
{
    // World tab, Extract part: one speed for every objective timer.
    //
    // Each of the game's objective types (defend, survive, uploads, charges, waves, escorts, the pod
    // countdown and the rest) counts its own time with Time.deltaTime or Time.fixedDeltaTime. Inside
    // objective code only, those reads are multiplied by this speed. x0 stops the timers, x1 is normal.
    // The rest of the game runs at normal speed. Patching happens the first time the speed leaves x1.
    internal static class TimerFeatures
    {
        private static Range speed;
        private static bool patched;
        private static MethodInfo gameDelta, gameFixed;

        public static void Init()
        {
            Tweaks.HostOnly.Add("mission.timers");
            speed = Tweaks.Range("objectiveSpeed", "mission.timers", 0, 10, 1, Tweaks.Times, v => { if (!Mathf.Approximately(v, 1f)) PatchAll(); },
                shared: true, hardMin: 0, hardMax: 100);
            Pages.Add("world", "extract", "objectiveSpeed");
        }

        public static float Delta() => Time.deltaTime * speed.Value;
        public static float FixedDelta() => Time.fixedDeltaTime * speed.Value;

        private static IEnumerable<CodeInstruction> Swap(IEnumerable<CodeInstruction> code)
        {
            MethodInfo delta = AccessTools.Method(typeof(TimerFeatures), nameof(Delta));
            MethodInfo fixedDelta = AccessTools.Method(typeof(TimerFeatures), nameof(FixedDelta));
            foreach (CodeInstruction ci in code)
            {
                if (ci.Calls(gameDelta)) ci.operand = delta;
                else if (ci.Calls(gameFixed)) ci.operand = fixedDelta;
                yield return ci;
            }
        }

        private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private static void PatchAll()
        {
            if (patched || !HarmonyHost.Ready || !Features.On("mission.timers")) return;
            patched = true;
            gameDelta = AccessTools.PropertyGetter(typeof(Time), nameof(Time.deltaTime));
            gameFixed = AccessTools.PropertyGetter(typeof(Time), nameof(Time.fixedDeltaTime));
            MethodInfo swap = AccessTools.Method(typeof(TimerFeatures), nameof(Swap));
            int count = 0;
            var types = new List<Type>();
            foreach (Type t in typeof(ObjectiveBase).Assembly.GetTypes())
                if (typeof(ObjectiveBase).IsAssignableFrom(t)) { types.Add(t); types.AddRange(t.GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public)); }

            foreach (Type t in types.Distinct())
            {
                if (t.IsGenericTypeDefinition) continue;
                foreach (MethodInfo m in t.GetMethods(Declared))
                {
                    if (m.IsAbstract || m.IsGenericMethodDefinition || m.GetMethodBody() == null) continue;
                    try
                    {
                        var il = PatchProcessor.GetOriginalInstructions(m);
                        if (!il.Any(ci => ci.Calls(gameDelta) || ci.Calls(gameFixed))) continue;
                        HarmonyHost.Patch("mission.timers", m, transpiler: swap);
                        count++;
                    }
                    catch (Exception ex) { Log.Debug("Timers", "Skipped " + t.Name + "." + m.Name + ": " + ex.Message); }
                }
            }
            Log.Info("Timers", "Objective timer speed covers " + count + " methods");
        }
    }
}
