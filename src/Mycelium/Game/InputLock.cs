using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Mycelium
{
    // Stops the player moving and frees the mouse while the menu is open.
    // The game counts these calls (PlayerInput.DisablePlayer / EnablePlayer, UnlockCursor / LockCursor),
    // so every lock is matched by exactly one unlock. The main menu resets the game's counts when it loads,
    // so a lock taken before a scene change is not undone after it.
    internal static class InputLock
    {
        private static bool held;
        private static int heldScene = -1;
        private static int sceneNumber;
        private static int closedFrame = -1;

        public static void Init()
        {
            SceneManager.sceneLoaded += (s, m) => sceneNumber++;
        }

        // True while the menu is open and on the frame it closed, so the key that closed it
        // does not also reach the game.
        public static bool Blocking => held || closedFrame == Time.frameCount;

        public static void Lock()
        {
            if (held || !Features.On("input.lock")) return;
            try
            {
                PlayerInput.DisablePlayer();
                PlayerInput.UnlockCursor();
                held = true;
                heldScene = sceneNumber;
            }
            catch (Exception ex) { Features.Disable("input.lock", ex.Message); }
        }

        public static void Unlock()
        {
            if (!held) return;
            held = false;
            closedFrame = Time.frameCount;
            if (heldScene != sceneNumber)
            {
                Log.Info("Input", "Scene changed while the menu was open; the game already reset input");
                return;
            }
            try
            {
                PlayerInput.EnablePlayer();
                PlayerInput.LockCursor();
            }
            catch (Exception ex) { Log.Error("Input", "Could not unlock player input: " + ex); }
        }

        // The game's Esc and pause-key handlers skip while the menu is open, so Esc closes only Mycelium.
        public static void Patch()
        {
            MethodInfo skip = HarmonyHost.Own(typeof(InputLock), nameof(SkipWhileOpen));
            foreach (var (type, method) in new[] { ("Menu", "OnCancel"), ("WindowSystem", "OnCancelPressed"),
                ("GameManager", "OnMenuPressed"), ("GameManager", "OnMenuClosePressed") })
                HarmonyHost.Patch("input.esc", Features.Method(type, method), prefix: skip);
        }

        private static bool SkipWhileOpen() => !Blocking;
    }
}
