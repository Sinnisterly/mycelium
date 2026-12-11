using System.Collections.Generic;
using Pigeon.Movement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mycelium
{
    // Movement tab: speed, jumps, noclip and teleports. Also the air jump switch on Player > Abilities.
    internal static class MoveFeatures
    {
        private static Toggle airJumps, noclip, fly;
        private static Range moveSpeed, jumpForce, dashSpeed, noclipSpeed, gravity, spotPick, dashLength, slideJump;
        private static ActionRow spotName;
        private static readonly Scaled dashTime = new Scaled(), slideUp = new Scaled(), slideForward = new Scaled();
        private static int nextPlayer;
        // Named spots are kept in the settings file. Each level has its own list.
        private static readonly List<SavedSpot> here = new List<SavedSpot>();
        private static string hereScene;
        private static int hereCount = -1;
        internal const int WallMask = 8193;

        public static void Init()
        {
            airJumps = Tweaks.Toggle("airJumps", "move.body", null, patch: true);

            moveSpeed = Tweaks.Range("moveSpeed", "move.speed", 0.5f, 5, 1, Tweaks.Times, null, patch: true, hardMin: 0, hardMax: 100);
            jumpForce = Tweaks.Range("jumpForce", "move.body", 0.5f, 5, 1, Tweaks.Times, null, patch: true, hardMin: 0, hardMax: 100);
            dashSpeed = Tweaks.Range("dashSpeed", "move.dash", 0.5f, 5, 1, Tweaks.Times, null, patch: true, hardMin: 0, hardMax: 100);
            noclip = Tweaks.Toggle("noclip", "move.body", null, patch: true);
            fly = Tweaks.Toggle("fly", "move.body", null, patch: true);
            noclipSpeed = Tweaks.Range("noclipSpeed", "move.body", 5, 60, 15, Meters, null, whole: true, hardMin: 1, hardMax: 1000);
            dashLength = Tweaks.Range("dashLength", "move.stats", 0.5f, 5, 1, Tweaks.Times, null, hardMin: 0.1f, hardMax: 100);
            slideJump = Tweaks.Range("slideJump", "move.stats", 0.5f, 5, 1, Tweaks.Times, null, hardMin: 0, hardMax: 100);
            Tweaks.Every("moveStats", ScaleStats);
            gravity = Tweaks.Range("gravity", "move.body", 0, 3, 1, Tweaks.Times, null, patch: true, hardMin: 0, hardMax: 100);
            Pages.Add("movement", "speed", "moveSpeed", "jumpForce", "dashSpeed", "dashLength", "slideJump", "gravity", "fly", "noclip", "noclipSpeed");

            Pages.Action("tpObjective", "teleport", ToObjective, "ui.go");
            Pages.Action("tpStart", "teleport", ToStart, "ui.go");
            Pages.Action("tpPlayer", "teleport", ToNextPlayer, "ui.go");
            Pages.Action("tpCrosshair", "teleport", ToCrosshair, "ui.go");
            spotPick = Tweaks.Choice("spotPick", null, new string[200], 0, null, own: true);
            spotPick.Max = spotPick.HardMax = 0;
            spotPick.BigList = true;
            spotPick.Format = v => SpotText(SpotAt(v));
            Pages.Action("loadSpot", "teleport", LoadSpot, "ui.go");
            spotName = Pages.TextBox("spotName", "teleport", "");
            Pages.Action("saveSpot", "teleport", SaveSpot, "ui.save");
            Pages.Action("renameSpot", "teleport", RenameSpot, "ui.rename");
            Pages.Action("deleteSpot", "teleport", DeleteSpot, "ui.delete");
            Tweaks.Every("spotList", ListSpots);
            Pages.Add("movement", "teleport", "tpObjective", "tpStart", "tpPlayer", "tpCrosshair",
                "spotPick", "loadSpot", "spotName", "saveSpot", "renameSpot", "deleteSpot");

            HarmonyHost.Group("movement", Patch, "move.body", "move.speed", "move.dash");
        }

        private static string Meters(float v) => Tweaks.Whole(v) + " m/s";

        private const string P = "Pigeon.Movement.Player";

        private static void Patch()
        {
            var t = typeof(MoveFeatures);
            HarmonyHost.Patch("move.body", Features.Method(P, "Movement"),
                prefix: HarmonyHost.Own(t, nameof(BeforeMove)), finalizer: HarmonyHost.Own(t, nameof(AfterMove)));
            HarmonyHost.Patch("move.speed", Features.Method(P, "GetTargetVelocityAndAcceleration"), postfix: HarmonyHost.Own(t, nameof(TargetSpeed)));
            HarmonyHost.Patch("move.dash", Features.Method(P, "StartAirDash"), postfix: HarmonyHost.Own(t, nameof(AfterDash)));
        }

        // Runs before each physics step of your player. Jump force and air jumps are swapped in for this
        // step only and put back after, so the game's own values and upgrades are never lost.
        // An air jump lifts you by airJumpUpSpeed, which only an air jump upgrade sets. Without one
        // it is too low to lift you, so it is raised to a normal jump for this step.
        private static bool BeforeMove(Player __instance, ref float ___jumpSpeed, ref int ___airJumps, ref float ___airJumpUpSpeed,
            ref float ___gravityMultiplier, ref Vector3 ___iPositionNow, ref Vector3 ___iPositionNext, out Vector4 __state)
        {
            __state = new Vector4(float.NaN, 0, 0, 0);
            if (__instance != Player.LocalPlayer) return true;
            if (noclip.On || fly.On) { Fly(__instance, !noclip.On, ref ___iPositionNow, ref ___iPositionNext); return false; }
            bool jump = !Mathf.Approximately(jumpForce.Value, 1f), fall = !Mathf.Approximately(gravity.Value, 1f);
            if (!jump && !fall && !airJumps.On) return true;
            __state = new Vector4(___jumpSpeed, ___airJumps, ___airJumpUpSpeed, ___gravityMultiplier);
            if (fall) ___gravityMultiplier *= gravity.Value;
            if (jump)
            {
                ___jumpSpeed *= jumpForce.Value;
                ___airJumpUpSpeed *= jumpForce.Value;
            }
            if (airJumps.On)
            {
                ___airJumps = 9999;
                ___airJumpUpSpeed = Mathf.Max(___airJumpUpSpeed, ___jumpSpeed);
            }
            return true;
        }

        private static void AfterMove(ref float ___jumpSpeed, ref int ___airJumps, ref float ___airJumpUpSpeed, ref float ___gravityMultiplier, Vector4 __state)
        {
            if (float.IsNaN(__state.x)) return;
            ___gravityMultiplier = __state.w;
            ___jumpSpeed = __state.x;
            ___airJumps = (int)__state.y;
            ___airJumpUpSpeed = __state.z;
        }

        // Noclip: move along the camera, Space up, Ctrl down, Shift faster. The game's movement
        // (and with it, walls and gravity) skips this step.
        // Fly does the same but keeps walls: the body's collider is moved the way the game moves it.
        // The game's movement step is skipped and this one runs in its place, with the same start and end:
        // the last end point becomes the start, the body moves, and where it ends up is the next end point.
        private static void Fly(Player me, bool collide, ref Vector3 now, ref Vector3 next)
        {
            Vector3 step = FlyInput(me.transform) * noclipSpeed.Value * Time.fixedDeltaTime;
            now = next;
            me.transform.localPosition = now;
            if (collide && me.MoveController != null)
            {
                Physics.SyncTransforms();
                me.MoveController.Move(step);
            }
            else me.transform.localPosition = now + step;
            next = me.transform.localPosition;
            me.SetPhysicsVelocity(Vector3.zero);
        }

        // Direction from the move keys along the camera. Space up, Ctrl down, Shift three times faster.
        // Also used by vehicle fly.
        internal static Vector3 FlyInput(Transform fallback)
        {
            if (MenuPanel.Open) return Vector3.zero;
            Transform cam = Camera.main != null ? Camera.main.transform : fallback;
            Vector2 move = PlayerInput.MoveInput();
            Vector3 dir = cam.forward * move.y + cam.right * move.x;
            var kb = Keyboard.current;
            if (kb != null && kb.spaceKey.isPressed) dir += Vector3.up;
            if (kb != null && kb.leftCtrlKey.isPressed) dir -= Vector3.up;
            if (kb != null && kb.leftShiftKey.isPressed) dir *= 3f;
            return dir;
        }

        private static void TargetSpeed(Player __instance, ref float targetSpeed)
        {
            if (__instance == Player.LocalPlayer) targetSpeed *= moveSpeed.Value;
        }

        private static void AfterDash(Player __instance, bool __result, ref float ___currentMoveSpeed, ref float ___airDashInitialSpeed)
        {
            if (!__result || __instance != Player.LocalPlayer || Mathf.Approximately(dashSpeed.Value, 1f)) return;
            ___currentMoveSpeed *= dashSpeed.Value;
            ___airDashInitialSpeed = ___currentMoveSpeed;
        }

        // Dash length and slide jump forces live in your upgrade stats, which the game rebuilds when your
        // upgrades change. Each frame the game's own value is kept and the scaled one is written over it.
        private sealed class Scaled
        {
            private float gameValue, written = float.NaN;
            public void Apply(ref float v, float by)
            {
                if (float.IsNaN(written) || !Mathf.Approximately(v, written)) gameValue = v;
                v = gameValue * by;
                written = v;
            }
        }

        private static void ScaleStats()
        {
            Player me = Player.LocalPlayer;
            if (me == null || !Features.On("move.stats")) return;
            ref Player.UpgradeVariableData u = ref me.UpgradeVariables;
            dashTime.Apply(ref u.airDashDuration, dashLength.Value);
            slideUp.Apply(ref u.slideJumpUpForce, slideJump.Value);
            slideForward.Apply(ref u.slideJumpForwardForce, slideJump.Value);
        }

        private static void ToStart()
        {
            Player me = Player.LocalPlayer;
            if (me == null) return;
            if (MissionManager.Instance == null || LevelData.IsHub) { MenuPanel.Status(L.T("ui.noMission")); return; }
            me.MovePosition(MissionManager.GetMissionStartPosition() + Vector3.up * 1.5f);
        }

        // The newest objective marker the game shows (the same markers you see on screen).
        private static void ToObjective()
        {
            Player me = Player.LocalPlayer;
            if (me == null) return;
            if (!ObjectivePosition(out Vector3 at)) { MenuPanel.Status(L.T("ui.noObjective")); return; }
            me.MovePosition(at + Vector3.up * 1.5f);
        }

        internal static bool ObjectivePosition(out Vector3 at)
        {
            at = default;
            Highlighter.Ping best = null;
            foreach (Highlighter.Ping p in Highlighter.pings)
            {
                if (p == null || !p.isPersistent || !p.showInWorld) continue;
                if (best == null || p.spawnTime > best.spawnTime) best = p;
            }
            if (best == null) return false;
            at = best.target == null ? best.localPosition
                : best.isPositionOffset ? best.target.position + best.localPosition : best.target.TransformPoint(best.localPosition);
            return true;
        }

        // Goes to the spot you look at, up to 500 m away, standing just off the surface.
        private static void ToCrosshair()
        {
            Player me = Player.LocalPlayer;
            Camera cam = Camera.main;
            if (me == null || cam == null) return;
            if (!Physics.Raycast(cam.transform.position, cam.transform.forward, out RaycastHit hit, 500f, WallMask, QueryTriggerInteraction.Ignore))
            {
                MenuPanel.Status(L.T("ui.nothingThere"));
                return;
            }
            me.MovePosition(hit.point + hit.normal * 0.6f + Vector3.up * 0.5f);
        }

        private static string Scene => UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;

        // Keeps the list of this level's spots in step with the settings file and the level you are in.
        private static void ListSpots()
        {
            string scene = Scene;
            if (scene == hereScene && Settings.Data.Spots.Count == hereCount) return;
            hereScene = scene;
            hereCount = Settings.Data.Spots.Count;
            here.Clear();
            foreach (SavedSpot s in Settings.Data.Spots) if (s.Scene == scene) here.Add(s);
            spotPick.Max = spotPick.HardMax = Mathf.Clamp(here.Count - 1, 0, spotPick.Options.Length - 1);
            if (spotPick.SavedValue > spotPick.Max) Tweaks.Set(spotPick, spotPick.Max, false);
        }

        private static SavedSpot SpotAt(float v)
        {
            int i = Mathf.RoundToInt(v);
            return i >= 0 && i < here.Count ? here[i] : null;
        }

        // The saved spot picked on the teleport page, for other pages that place things there.
        internal static bool PickedSpot(out Vector3 at, out string name)
        {
            SavedSpot s = SpotAt(spotPick.Value);
            at = s != null ? Where(s) : Vector3.zero;
            name = s?.Name;
            return s != null;
        }

        private static Vector3 Where(SavedSpot s) => new Vector3(s.X, s.Y, s.Z);

        private static string SpotText(SavedSpot s)
        {
            if (s == null) return L.T("ui.noSpots");
            Player me = Player.LocalPlayer;
            return me == null ? s.Name : s.Name + "  " + Tweaks.Meters(Vector3.Distance(me.PhysicsPosition, Where(s)));
        }

        private static string TypedName() => (spotName.GetText() ?? "").Trim();

        private static void Changed(SavedSpot pick)
        {
            Settings.Save();
            hereCount = -1;
            ListSpots();
            int i = pick != null ? here.IndexOf(pick) : -1;
            if (i >= 0) Tweaks.Set(spotPick, i, false);
            MenuPanel.Refresh();
        }

        // Saves where you stand under the typed name. The same name in this level is moved, not added twice.
        private static void SaveSpot()
        {
            Player me = Player.LocalPlayer;
            if (me == null) return;
            string scene = Scene;
            string name = TypedName();
            if (name.Length == 0)
            {
                int n = here.Count + 1;
                while (here.Exists(x => x.Name == "Spot " + n)) n++;
                name = "Spot " + n;
            }
            SavedSpot s = Settings.Data.Spots.Find(x => x.Scene == scene && x.Name == name);
            bool moved = s != null;
            if (s == null) { s = new SavedSpot { Name = name, Scene = scene }; Settings.Data.Spots.Add(s); }
            Vector3 p = me.PhysicsPosition;
            s.X = p.x; s.Y = p.y; s.Z = p.z;
            Changed(s);
            MenuPanel.Status(string.Format(L.T(moved ? "ui.spotMoved" : "ui.spotSaved"), name));
        }

        private static void LoadSpot()
        {
            Player me = Player.LocalPlayer;
            if (me == null) return;
            SavedSpot s = SpotAt(spotPick.Value);
            if (s == null) { MenuPanel.Status(L.T("ui.noSpot")); return; }
            me.MovePosition(Where(s) + Vector3.up * 0.2f);
            MenuPanel.Status(string.Format(L.T("ui.wentTo"), s.Name));
        }

        private static void RenameSpot()
        {
            SavedSpot s = SpotAt(spotPick.Value);
            if (s == null) { MenuPanel.Status(L.T("ui.noSpot")); return; }
            string name = TypedName();
            if (name.Length == 0) { MenuPanel.Status(L.T("ui.typeName")); return; }
            if (here.Exists(x => x != s && x.Name == name)) { MenuPanel.Status(L.T("ui.nameTaken")); return; }
            s.Name = name;
            Changed(s);
            MenuPanel.Status(string.Format(L.T("ui.spotRenamed"), name));
        }

        private static void DeleteSpot()
        {
            SavedSpot s = SpotAt(spotPick.Value);
            if (s == null) { MenuPanel.Status(L.T("ui.noSpot")); return; }
            Settings.Data.Spots.Remove(s);
            Changed(null);
            MenuPanel.Status(string.Format(L.T("ui.spotDeleted"), s.Name));
        }

        // Each press goes to the next other player in the lobby.
        private static void ToNextPlayer()
        {
            Player me = Player.LocalPlayer;
            if (me == null) return;
            var others = new List<Player>();
            foreach (Player p in GameManager.players) if (p != null && p != me) others.Add(p);
            if (others.Count == 0) { MenuPanel.Status(L.T("ui.noPlayers")); return; }
            Player to = others[nextPlayer++ % others.Count];
            me.MovePosition(to.PhysicsPosition + Vector3.up);
            MenuPanel.Status(string.Format(L.T("ui.wentTo"), to.Name));
        }
    }
}
