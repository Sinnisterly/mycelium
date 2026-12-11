using Pigeon.Movement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mycelium
{
    // ESP tab, Camera part: field of view, zoom, screen shake, HUD and a free camera. Only your own view changes.
    internal static class CameraFeatures
    {
        private static Toggle noShake, hideHud, freecam;
        private static Range fov, zoomFov, freecamSpeed;
        private static HotkeyAction zoomKey;

        private static float gameShake = float.NaN;
        private static bool hudHidden;

        // Free camera state. The player is held still while it is on, and gets its controls back after.
        private static bool flying;
        private static Vector3 flyPos, keptLocalPos;
        private static Quaternion keptLocalRot;
        private static float yaw, pitch;
        private static Camera flyCam;

        private const string Look = "Pigeon.Movement.PlayerLook";

        public static void Init()
        {
            fov = Tweaks.Range("fov", "camera.fov", -30, 60, 0, v => (v > 0 ? "+" : "") + Tweaks.Whole(v), null, whole: true, patch: true, hardMin: -80, hardMax: 120);
            zoomFov = Tweaks.Range("zoomFov", "camera.fov", 5, 60, 20, Tweaks.Whole, null, whole: true, patch: true, hardMin: 1, hardMax: 120);
            Pages.HoldKey("zoomKey", "camera.fov");
            zoomKey = Hotkeys.Find("zoomKey").Keys[0];
            noShake = Tweaks.Toggle("noShake", "camera.shake", null);
            hideHud = Tweaks.Toggle("hideHud", "camera.hud", null);
            freecam = Tweaks.Toggle("freecam", "camera.free", null, patch: true);
            freecamSpeed = Tweaks.Range("freecamSpeed", "camera.free", 2, 60, 12, v => Tweaks.Whole(v) + " m/s", null, whole: true, hardMin: 0.5f, hardMax: 1000);
            Pages.Add("esp", "camera", "fov", "zoomKey", "zoomFov", "noShake", "hideHud", "freecam", "freecamSpeed");

            Tweaks.Every("cameraLook", Tick);
            HarmonyHost.Group("camera", Patch, "camera.fov", "camera.free");
        }

        private static void Patch()
        {
            var t = typeof(CameraFeatures);
            HarmonyHost.Patch("camera.fov", Features.Method(Look, "UpdateCameraFOV"), prefix: HarmonyHost.Own(t, nameof(BeforeFov)));
            HarmonyHost.Patch("camera.free", Features.Method(Look, "LateUpdate"), postfix: HarmonyHost.Own(t, nameof(AfterLook)));
        }

        private static bool Zooming => !MenuPanel.Typing && !MenuPanel.Open && zoomKey.Current.IsSet && zoomKey.Current.IsHeld();

        // The game adds its own FOV changes (sprint, dash) through addFOV each frame. Ours goes in the same way.
        // While the zoom key is held, the view is set to the zoom FOV instead.
        private static void BeforeFov(float ____fov, ref float ___addFOV)
        {
            if (Zooming) ___addFOV = zoomFov.Value - ____fov;
            else ___addFOV += fov.Value;
        }

        private static void Tick()
        {
            PlayerLook look = PlayerLook.Instance;
            if (look == null) { flying = false; return; }

            // Screen shake: the game's own setting is remembered and put back when this turns off.
            if (noShake.On)
            {
                if (float.IsNaN(gameShake)) gameShake = PlayerLook.shakeMultiplier;
                if (PlayerLook.shakeMultiplier != 0f) look.SetShakeMultiplier(0f);
            }
            else if (!float.IsNaN(gameShake))
            {
                look.SetShakeMultiplier(gameShake);
                gameShake = float.NaN;
            }

            if (hideHud.On || flying) { look.DisablePlayerHUD = true; hudHidden = true; }
            else if (hudHidden) { look.DisablePlayerHUD = false; hudHidden = false; }

            if (freecam.On && !flying) StartFlying(look);
            else if (!freecam.On && flying) StopFlying();
        }

        private static void StartFlying(PlayerLook look)
        {
            flyCam = look.Camera;
            if (flyCam == null) return;
            flying = true;
            keptLocalPos = flyCam.transform.localPosition;
            keptLocalRot = flyCam.transform.localRotation;
            flyPos = flyCam.transform.position;
            Vector3 e = flyCam.transform.eulerAngles;
            yaw = e.y;
            pitch = e.x > 180f ? e.x - 360f : e.x;
            if (look.FirstPersonCamera != null) look.FirstPersonCamera.enabled = false;
            PlayerInput.DisablePlayer();
        }

        private static void StopFlying()
        {
            flying = false;
            PlayerInput.EnablePlayer();
            PlayerLook look = PlayerLook.Instance;
            if (look != null && look.FirstPersonCamera != null) look.FirstPersonCamera.enabled = true;
            if (flyCam != null)
            {
                flyCam.transform.localPosition = keptLocalPos;
                flyCam.transform.localRotation = keptLocalRot;
            }
            flyCam = null;
        }

        // Runs after the game places its camera, so the free camera wins for this frame.
        // Mouse looks around, WASD moves, Space up, Ctrl down, Shift faster.
        private static void AfterLook(PlayerLook __instance)
        {
            if (!flying || flyCam == null || __instance != PlayerLook.Instance) return;
            if (!MenuPanel.Open)
            {
                var mouse = Mouse.current;
                var kb = Keyboard.current;
                if (mouse != null)
                {
                    Vector2 d = mouse.delta.ReadValue() * 0.1f;
                    yaw += d.x;
                    pitch = Mathf.Clamp(pitch - d.y, -89f, 89f);
                }
                if (kb != null)
                {
                    Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
                    Vector3 dir = Vector3.zero;
                    if (kb.wKey.isPressed) dir += rot * Vector3.forward;
                    if (kb.sKey.isPressed) dir -= rot * Vector3.forward;
                    if (kb.dKey.isPressed) dir += rot * Vector3.right;
                    if (kb.aKey.isPressed) dir -= rot * Vector3.right;
                    if (kb.spaceKey.isPressed) dir += Vector3.up;
                    if (kb.leftCtrlKey.isPressed) dir -= Vector3.up;
                    float speed = freecamSpeed.Value * (kb.leftShiftKey.isPressed ? 3f : 1f);
                    flyPos += dir * speed * Time.unscaledDeltaTime;
                }
            }
            flyCam.transform.SetPositionAndRotation(flyPos, Quaternion.Euler(pitch, yaw, 0f));
        }
    }
}
