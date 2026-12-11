using Pigeon.Movement;
using Unity.Netcode;
using UnityEngine;

namespace Mycelium
{
    // Movement tab, Vehicle part. The driver's game moves the vehicle, so speed and jump work for whoever drives.
    internal static class VehicleFeatures
    {
        private static Range speed, jump, ram, flyMode, flySpeed;
        private static Toggle boost;
        private static Vehicle flying;
        private static bool hadGravity;

        public static void Init()
        {
            Tweaks.HostOnly.Add("vehicle.ram");
            speed = Tweaks.Range("vehicleSpeed", "vehicle.drive", 0.5f, 5, 1, Tweaks.Times, null, patch: true, hardMin: 0.1f, hardMax: 100);
            jump = Tweaks.Range("vehicleJump", "vehicle.drive", 0, 5, 1, Tweaks.Times, null, patch: true, hardMin: 0, hardMax: 100);
            ram = Tweaks.Range("vehicleRam", "vehicle.ram", 0, 10, 1, Tweaks.Times, null, shared: true, patch: true, hardMin: 0, hardMax: 100000);
            boost = Tweaks.Toggle("vehicleBoost", "vehicle.boost", null, patch: true);
            flyMode = Tweaks.Choice("vehicleFly", "vehicle.fly", new[] { "off", "fly", "noclip" }, 0, null, patch: true);
            flySpeed = Tweaks.Range("vehicleFlySpeed", "vehicle.fly", 5, 100, 30, v => Tweaks.Whole(v) + " m/s", null, whole: true, hardMin: 1, hardMax: 1000);
            Pages.Add("movement", "vehicle", "vehicleSpeed", "vehicleJump", "vehicleRam", "vehicleBoost", "vehicleFly", "vehicleFlySpeed");
            HarmonyHost.Group("vehicles", Patch, "vehicle.drive", "vehicle.ram", "vehicle.boost", "vehicle.fly");
        }

        private static void Patch()
        {
            var t = typeof(VehicleFeatures);
            HarmonyHost.Patch("vehicle.drive", Features.Method("Vehicle", "HandleDriving"),
                prefix: HarmonyHost.Own(t, nameof(BeforeDrive)), finalizer: HarmonyHost.Own(t, nameof(AfterDrive)));
            HarmonyHost.Patch("vehicle.ram", Features.Method("Vehicle", "DamageTarget"), prefix: HarmonyHost.Own(t, nameof(BeforeRam)));
            HarmonyHost.Patch("vehicle.boost", Features.Method("Blitseg", "HandleDriving"), prefix: HarmonyHost.Own(t, nameof(FillBoost)));
            HarmonyHost.Patch("vehicle.fly", Features.Method("Vehicle", "FixedUpdate"), prefix: HarmonyHost.Own(t, nameof(BeforeStep)));
        }

        // The boost bar is kept full while you drive.
        private static void FillBoost(ref float ___boostCharge, BlitsegData ___data)
        {
            if (boost.On && ___data != null) ___boostCharge = ___data.maxBoostCharge;
        }

        // Vehicle fly: while you drive, the game's driving step is skipped and the body moves with the
        // fly keys, facing where you look. Noclip also turns off its collisions. Both are put back
        // when you get out or turn it off.
        private static bool BeforeStep(Vehicle __instance, int ___localPlayerSeatIndex,
            NetworkVariable<Vector3> ___velocity, NetworkVariable<Vector3> ___angularVelocity)
        {
            int mode = Mathf.RoundToInt(flyMode.Value);
            Rigidbody rb = __instance.Rigidbody;
            bool driving = ___localPlayerSeatIndex == 0 && __instance.IsOwner && rb != null;
            if (mode == 0 || !driving)
            {
                if (flying == __instance) Land();
                return true;
            }
            if (flying != __instance) { Land(); flying = __instance; hadGravity = rb.useGravity; }
            rb.useGravity = false;
            rb.detectCollisions = mode != 2;
            Vector3 v = MoveFeatures.FlyInput(__instance.transform) * flySpeed.Value;
            rb.linearVelocity = v;
            rb.angularVelocity = Vector3.zero;
            Transform cam = Camera.main != null ? Camera.main.transform : null;
            if (cam != null) rb.MoveRotation(Quaternion.Euler(0f, cam.eulerAngles.y, 0f));
            ___velocity.Value = v;
            ___angularVelocity.Value = Vector3.zero;
            return false;
        }

        private static void Land()
        {
            if (flying != null && flying.Rigidbody != null)
            {
                flying.Rigidbody.useGravity = hadGravity;
                flying.Rigidbody.detectCollisions = true;
            }
            flying = null;
        }

        // Engine power, top speed and jump are raised for this one drive step, then put back.
        private static void BeforeDrive(Vehicle __instance, ref float ___maxMotorTorque, ref float ___maxSpeed, ref float ___jumpForce, out Vector3 __state)
        {
            __state = new Vector3(float.NaN, 0, 0);
            if (!__instance.IsOwner) return;
            float s = speed.Value, j = jump.Value;
            if (Mathf.Approximately(s, 1f) && Mathf.Approximately(j, 1f)) return;
            __state = new Vector3(___maxMotorTorque, ___maxSpeed, ___jumpForce);
            ___maxMotorTorque *= s;
            ___maxSpeed *= s;
            ___jumpForce *= j;
        }

        private static void AfterDrive(ref float ___maxMotorTorque, ref float ___maxSpeed, ref float ___jumpForce, Vector3 __state)
        {
            if (float.IsNaN(__state.x)) return;
            ___maxMotorTorque = __state.x;
            ___maxSpeed = __state.y;
            ___jumpForce = __state.z;
        }

        // Ramming damage to enemies. Players are never hit harder.
        private static void BeforeRam(ITarget target, ref float damage)
        {
            if (!(target is Player)) damage *= ram.Value;
        }
    }
}
