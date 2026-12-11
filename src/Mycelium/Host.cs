using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Mycelium
{
    // Lives for the whole session and drives everything else.
    internal sealed class Host : MonoBehaviour
    {
        private bool started;

        private void Awake()
        {
            Settings.Load();
            Log.Level = Settings.Data.LogLevel;
            L.Init(Settings.Data.Language);
            Log.HookUnity();
            Log.Info("Env", "Game " + Application.version + ", Unity " + Application.unityVersion + ", " +
                SystemInfo.graphicsDeviceType + ", " + Screen.width + "x" + Screen.height);

            Features.ResolveAll();
            HarmonyHost.Start();
            InputLock.Init();
            Pages.Init();
            Hotkeys.Register("menu.toggle", "F8", MenuPanel.Toggle);
            OwnOptions.Init();
            PlayerFeatures.Init();
            CombatFeatures.Init();
            MoveFeatures.Init();
            CameraFeatures.Init();
            Hud.Init();
            Esp.Init();
            QuickPanel.Init();
            VehicleFeatures.Init();
            LootFeatures.Init();
            SpawnFeatures.Init();
            SaveFeatures.Init();
            Layouts.Init();
            WorldFeatures.Init();
            ExtraFeatures.Init();
            MissionFeatures.Init();
            TimerFeatures.Init();
            WorldExtras.Init();
            PresetFeatures.Init();
            LobbyLoot.Init();
            Lobby.Init();
            Markers.Init();

            // One group failing to patch must not stop the others.
            HarmonyHost.Group("input", InputLock.Patch, "input.esc");
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Log.Info("Scene", "Loaded " + scene.name);
            // The game resets input when the main menu loads, so the menu closes with a scene change.
            if (MenuPanel.Open) MenuPanel.Hide();
            // Saved choices are applied once the game has its first real scene.
            if (!started)
            {
                started = true;
                Tweaks.ApplyAll();
                Log.Info("Boot", "Ready. Press " + Hotkeys.Find("menu.toggle").Keys[0].Current + " to open " + Brand.Name);
            }
        }

        private void Update()
        {
            Guard.Frame("keys", PollKeys);
            Guard.Frame("tweaks", Tweaks.Tick);
            Guard.Frame("menu", MenuPanel.Tick);
            Guard.Frame("hud", Hud.Tick);
            Guard.Frame("settings", Settings.Tick);
        }

        private static void PollKeys()
        {
            // Esc first cancels a key capture or typing, and only then closes the menu.
            bool capturing = Hotkeys.Capturing != null;
            Hotkeys.Poll(MenuPanel.Typing, TypingElsewhere());
            var kb = Keyboard.current;
            if (MenuPanel.Open && !capturing && !MenuPanel.JustTyped && kb != null && kb[Key.Escape].wasPressedThisFrame)
            {
                if (Picker.Open) Picker.Hide();
                else MenuPanel.Hide();
            }
        }

        // The game's chat or another text box has the keyboard. Only the menu key works then.
        private static bool TypingElsewhere()
        {
            if (MenuPanel.Typing) return false;
            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            TMP_InputField field = selected != null ? selected.GetComponent<TMP_InputField>() : null;
            return field != null && field.isFocused;
        }

        private void OnApplicationQuit() => Shutdown();
        private void OnDestroy() => Shutdown();

        private void Shutdown()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            HarmonyHost.Shutdown();
            MenuPanel.Destroy();
            Hud.Destroy();
            Settings.SaveNow();
            Log.UnhookUnity();
        }
    }
}
