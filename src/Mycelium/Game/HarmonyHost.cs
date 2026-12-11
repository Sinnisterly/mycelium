using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace Mycelium
{
    // One Harmony instance for all of Mycelium. version.dll loads 0Harmony before the menu,
    // or another mod loader already did. Each group patches on its own: if one fails, only
    // its features turn off. Nothing outside this file and the patch classes touches HarmonyLib,
    // so if 0Harmony is missing, the rest of the menu still runs.
    internal static class HarmonyHost
    {
        public const string Id = "loathe.mycelium";
        private static Harmony harmony;
        private static readonly List<MethodBase> patched = new List<MethodBase>();

        public static bool Ready { get; private set; }

        public static void Start()
        {
            try { Create(); }
            catch (Exception ex) { Log.Warn("Harmony", "Harmony is not available, patched features stay off: " + ex.Message); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Create()
        {
            var asm = typeof(Harmony).Assembly;
            harmony = new Harmony(Id);
            Ready = true;
            Log.Info("Harmony", "Using 0Harmony " + asm.GetName().Version +
                (string.IsNullOrEmpty(asm.Location) ? " (embedded copy)" : " from " + asm.Location));
        }

        // Runs one patch group. features are turned off if it fails.
        public static void Group(string name, Action patch, params string[] features)
        {
            if (!Ready)
            {
                foreach (string f in features) Features.Disable(f, "Harmony is not available");
                return;
            }
            try { patch(); }
            catch (Exception ex)
            {
                Log.Error("Harmony", "Patching " + name + " failed, its features stay off: " + ex);
                foreach (string f in features) Features.Disable(f, "patch failed");
            }
        }

        // Patches one target if its feature is on. prefix and postfix are static methods in the caller's class.
        public static void Patch(string feature, MethodBase target, MethodInfo prefix = null, MethodInfo postfix = null, MethodInfo finalizer = null,
            MethodInfo transpiler = null)
        {
            if (!Features.On(feature) || target == null) return;
            harmony.Patch(target,
                prefix != null ? new HarmonyMethod(prefix) : null,
                postfix != null ? new HarmonyMethod(postfix) : null,
                transpiler != null ? new HarmonyMethod(transpiler) : null,
                finalizer != null ? new HarmonyMethod(finalizer) : null);
            patched.Add(target);
            LogOwners(target);
        }

        // Says when another mod patches the same method, which helps when two mods clash.
        private static void LogOwners(MethodBase target)
        {
            Patches info = Harmony.GetPatchInfo(target);
            if (info == null) return;
            var others = new List<string>();
            foreach (string owner in info.Owners) if (owner != Id) others.Add(owner);
            string name = target.DeclaringType?.Name + "." + target.Name;
            Log.Debug("Harmony", "Patched " + name);
            if (others.Count > 0) Log.Info("Harmony", name + " is also patched by " + string.Join(", ", others));
        }

        public static void Shutdown()
        {
            if (!Ready) return;
            try { harmony.UnpatchAll(Id); }
            catch (Exception ex) { Log.Warn("Harmony", "Unpatching failed: " + ex.Message); }
            Ready = false;
        }

        public static MethodInfo Own(Type type, string name) =>
            type.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
    }
}
