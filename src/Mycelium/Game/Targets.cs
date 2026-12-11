using System;
using System.Linq;
using System.Reflection;

namespace Mycelium
{
    public enum MemberKind { Method, Property, Field, Event }

    // One game member a feature depends on. Checked at startup: if it is gone after a game update,
    // only its feature turns off and its rows say why.
    public sealed class Target
    {
        public readonly string Feature;
        public readonly string Assembly;
        public readonly string TypeName;
        public readonly MemberKind Kind;
        public readonly string Member;
        public readonly string[] Params; // full type names, methods only
        public readonly bool Heal;       // may be found again by signature if renamed (read-only use)

        public Target(string feature, string typeName, MemberKind kind, string member, string[] parameters = null,
            bool heal = false, string assembly = "Assembly-CSharp")
        {
            Feature = feature; TypeName = typeName; Kind = kind; Member = member;
            Params = parameters ?? new string[0]; Heal = heal; Assembly = assembly;
        }

        public string Key => TypeName + "." + Member;
    }

    public static class Targets
    {
        private const string Callback = "UnityEngine.InputSystem.InputAction+CallbackContext";
        private const string Netcode = "Unity.Netcode.Runtime";

        public static readonly Target[] All =
        {
            new Target("input.lock", "PlayerInput", MemberKind.Method, "DisablePlayer"),
            new Target("input.lock", "PlayerInput", MemberKind.Method, "EnablePlayer"),
            new Target("input.lock", "PlayerInput", MemberKind.Method, "UnlockCursor"),
            new Target("input.lock", "PlayerInput", MemberKind.Method, "LockCursor"),
            new Target("input.esc", "Menu", MemberKind.Method, "OnCancel", new[] { Callback }),
            new Target("input.esc", "WindowSystem", MemberKind.Method, "OnCancelPressed", new[] { Callback }),
            new Target("input.esc", "GameManager", MemberKind.Method, "OnMenuPressed", new[] { Callback }),
            new Target("input.esc", "GameManager", MemberKind.Method, "OnMenuClosePressed", new[] { Callback }),
            new Target("session", "GameManager", MemberKind.Field, "players"),
            new Target("session", "Unity.Netcode.NetworkManager", MemberKind.Property, "Singleton", assembly: Netcode),
            new Target("mod.flag", "ModManager", MemberKind.Field, "mods"),
            new Target("mod.flag", "ModManager", MemberKind.Field, "_modsDisplayString"),

            // Player
            new Target("player.damage", P, MemberKind.Method, "ApplyDamage_Owner", new[] { "DamageData", "IDamageSource" }),
            new Target("player.kill", P, MemberKind.Method, "Kill", new[] { "IDamageSource", "DamageData" }),
            new Target("player.kill", P, MemberKind.Method, "Kill_Client", new[] { "IDamageSource", "DamageData&" }),
            new Target("player.kill", P, MemberKind.Method, "Kill_Server", new[] { "IDamageSource", "DamageData&" }),
            new Target("player.knockback", P, MemberKind.Method, "AddImpulseForce_ClientRpc", new[] { "UnityEngine.Vector3", "Unity.Netcode.ClientRpcParams" }),
            new Target("player.health", P, MemberKind.Field, "maxHealth"),
            new Target("player.health", P, MemberKind.Method, "SetHealth", new[] { "System.Single" }),
            new Target("player.abilities", "CooldownData", MemberKind.Method, "UseCharge"),
            new Target("player.abilities", "CooldownData", MemberKind.Method, "AddCharge", new[] { "System.Single" }),
            new Target("player.voice", P, MemberKind.Method, "PlayVoiceline_Rpc", new[] { "System.Int32", "System.Int32" }),

            // Guns and aim
            new Target("gun.ammo", "Gun", MemberKind.Property, "RemainingAmmo"),
            new Target("gun.rate", P, MemberKind.Method, "ModifyFireInterval", new[] { "System.Single" }),
            new Target("gun.reload", P, MemberKind.Method, "ModifyReloadDuration", new[] { "System.Single" }),
            new Target("gun.reloadAnywhere", "Gun", MemberKind.Method, "CanReload"),
            new Target("gun.reloadAnywhere", "Gun", MemberKind.Field, "canReload"),
            new Target("gun.multishot", "Gun", MemberKind.Method, "Fire"),
            new Target("gun.bullets", "Gun", MemberKind.Method, "ModifyBulletData", new[] { "BulletData&", "BulletFlags" }),
            new Target("aim.assist", "Pigeon.Movement.PlayerLook", MemberKind.Method, "GetAimAssistDelta", new[] { "System.Single" }),
            new Target("aim.assist", "PlayerInput", MemberKind.Field, "<Device>k__BackingField"),

            // Movement
            new Target("move.body", P, MemberKind.Method, "Movement"),
            new Target("move.body", P, MemberKind.Field, "jumpSpeed"),
            new Target("move.body", P, MemberKind.Field, "airJumps"),
            new Target("move.body", P, MemberKind.Field, "airJumpUpSpeed"),
            new Target("move.body", P, MemberKind.Field, "TempSkipMovement"),
            new Target("move.speed", P, MemberKind.Method, "GetTargetVelocityAndAcceleration", new[] { "UnityEngine.Vector3&", "UnityEngine.Vector3&",
                "UnityEngine.Vector2", "System.Boolean", "UnityEngine.Vector3&", "System.Single&", "System.Single&", "System.Single&", "System.Single", "UnityEngine.Vector3&" }),
            new Target("move.dash", P, MemberKind.Method, "StartAirDash"),
            new Target("move.dash", P, MemberKind.Field, "currentMoveSpeed"),
            new Target("move.dash", P, MemberKind.Field, "airDashInitialSpeed"),
            new Target("teleport", P, MemberKind.Method, "MovePosition", new[] { "UnityEngine.Vector3", "System.Boolean" }),
            new Target("teleport", "Highlighter", MemberKind.Field, "pings"),

            new Target("move.body", P, MemberKind.Field, "gravityMultiplier"),
            new Target("player.heal", P, MemberKind.Method, "ApplyHeal_Owner", new[] { "System.Single", "IDamageSource", "System.Boolean" }),
            new Target("move.stats", P, MemberKind.Property, "UpgradeVariables"),
            new Target("world.weather", "WeatherManager", MemberKind.Method, "EnableRain"),
            new Target("world.overclock", "EnemyBrain", MemberKind.Method, "Overclock"),
            new Target("loot.rock", "PetRock", MemberKind.Method, "Unlock"),
            new Target("mission.setup", "DropPod", MemberKind.Method, "SetMission_ClientRpc", new[] { "MissionData" }),
            new Target("mission.setup", "GameManager", MemberKind.Method, "SetThreatLevel", new[] { "System.Int32" }),
            new Target("lobby.loot", "EnemyCore", MemberKind.Method, "SpawnUpgrade", new[] { "UnityEngine.Vector3" }),
            new Target("lobby.loot", "EnemyCore", MemberKind.Method, "OnSpawnedUpgrades_Server", new[] { "UnityEngine.Vector3", "System.Boolean" }),
            new Target("lobby.players", P, MemberKind.Method, "MovePosition_ServerRpc", new[] { "UnityEngine.Vector3", "System.Boolean" }),
            new Target("lobby.players", P, MemberKind.Method, "AddImpulseForce_ServerRpc", new[] { "UnityEngine.Vector3" }),
            new Target("lobby.players", P, MemberKind.Method, "Resurrect_ServerRpc", new[] { "UnityEngine.Vector3", "UnityEngine.Quaternion" }),
            new Target("lobby.fx", "GameManager", MemberKind.Method, "SpawnFriendlyBubbleShield_Rpc", new[] { "UnityEngine.Vector3", "System.Single", "System.Single" }),
            new Target("lobby.fx", "GameManager", MemberKind.Method, "AddMovementStacks_ServerRpc", new[] { "System.UInt64", "System.Int32" }),
            new Target("lobby.gear", P, MemberKind.Method, "SpawnGear_Server", new[] { "System.Int32", "System.Int32", "System.Boolean", "System.Boolean", "System.Int32", "System.Int32" }),
            new Target("lobby.chat", "GameManager", MemberKind.Method, "SendTextChatMessage512_Rpc", new[] { "Unity.Collections.FixedString512Bytes", "System.UInt64" }),
            new Target("lobby.markers", "GameManager", MemberKind.Method, "AddEncounterWaypoint_ClientRpc", new[] { "System.Int32", "UnityEngine.Vector3", "System.Single", "System.Boolean", "System.Int32", "System.Single", "System.Int32", "Unity.Netcode.ClientRpcParams" }),
            new Target("lobby.markers", "GameManager", MemberKind.Method, "RemoveEncounterWaypoint_ClientRpc", new[] { "System.Int32" }),
            new Target("lobby.markers", "Minimap", MemberKind.Field, "waypoints"),
            new Target("lobby.rules", "MissionModifier", MemberKind.Method, "Apply", new[] { "System.Boolean" }),
            new Target("player.fall", P, MemberKind.Method, "DisableFallDamage"),
            new Target("player.hidden", P, MemberKind.Property, "CanBeFollowed"),
            new Target("player.revive", P, MemberKind.Method, "Resurrect_ServerRpc", new[] { "UnityEngine.Vector3", "UnityEngine.Quaternion" }),
            new Target("mission.revives", "MissionManager", MemberKind.Method, "SetTeamRevives_Server", new[] { "System.Int32" }),
            new Target("gun.auto", "Gun", MemberKind.Method, "TryFire"),
            new Target("gun.auto", "Gun", MemberKind.Field, "gunData"),
            new Target("gun.pierce", "RailBullet", MemberKind.Method, "HandleBulletCollisions"),
            new Target("gun.pierce", "RailBullet", MemberKind.Property, "PierceTargets"),
            new Target("gun.pierce", "LaserBullet", MemberKind.Property, "PiercesTargets"),
            new Target("gun.pierce", "SimpleProjectileBullet", MemberKind.Method, "OnHit", new[] { "UnityEngine.RaycastHit&", "UnityEngine.Vector3&", "ITarget" }),
            new Target("gun.pierce", "SimpleProjectileBullet", MemberKind.Method, "TryDamageTarget", new[] { "ITarget", "UnityEngine.Vector3", "System.Single", "UnityEngine.Collider" }),
            new Target("gun.recoil", "RecoilData", MemberKind.Method, "AddRecoil", new[] { "System.Boolean", "System.Single" }),
            new Target("gun.spread", "Gun", MemberKind.Method, "GetSpread", new[] { "System.Int32" }),

            // Vehicles
            new Target("vehicle.drive", "Vehicle", MemberKind.Method, "HandleDriving", new[] { "UnityEngine.Vector2", "System.Single", "System.Boolean",
                "System.Single", "System.Boolean", "System.Boolean", "UnityEngine.RaycastHit&" }),
            new Target("vehicle.drive", "Vehicle", MemberKind.Field, "maxMotorTorque"),
            new Target("vehicle.drive", "Vehicle", MemberKind.Field, "maxSpeed"),
            new Target("vehicle.drive", "Vehicle", MemberKind.Field, "jumpForce"),
            new Target("vehicle.boost", "Blitseg", MemberKind.Method, "HandleDriving", new[] { "UnityEngine.Vector2", "System.Single", "System.Boolean",
                "System.Single", "System.Boolean", "System.Boolean", "UnityEngine.RaycastHit&" }),
            new Target("vehicle.boost", "Blitseg", MemberKind.Field, "boostCharge"),
            new Target("vehicle.boost", "Blitseg", MemberKind.Field, "data"),
            new Target("vehicle.fly", "Vehicle", MemberKind.Method, "FixedUpdate"),
            new Target("vehicle.fly", "Vehicle", MemberKind.Field, "localPlayerSeatIndex"),
            new Target("vehicle.fly", "Vehicle", MemberKind.Field, "velocity"),
            new Target("vehicle.fly", "Vehicle", MemberKind.Field, "angularVelocity"),
            new Target("vehicle.ram", "Vehicle", MemberKind.Method, "DamageTarget", new[] { "ITarget", "System.Single", "UnityEngine.Vector3", "UnityEngine.Collider" }),

            // Loot
            new Target("loot.add", "PlayerData", MemberKind.Method, "AddResource", new[] { "PlayerResource", "System.Int32", "System.Boolean" }),
            new Target("loot.add", "PlayerResource", MemberKind.Field, "<Max>k__BackingField"),
            new Target("loot.free", "PlayerData", MemberKind.Method, "CanAffordCost", new[] { "PlayerResource", "System.Int32" }),
            new Target("loot.free", "PlayerData", MemberKind.Method, "TryRemoveResource", new[] { "PlayerResource", "System.Int32" }),
            new Target("loot.pickup", "ClientCollectable", MemberKind.Method, "Collect", new[] { P }),
            new Target("loot.xp", "PlayerData+GearData", MemberKind.Method, "AddXP", new[] { "System.Int32" }),
            new Target("loot.skin", "LotteryLarry", MemberKind.Method, "TrySpin_ServerRpc", new[] { "System.UInt64", "System.Boolean" }),

            // World
            new Target("world.freeze", "EnemyBrain", MemberKind.Method, "Update"),
            new Target("world.freeze", "EnemyBrain", MemberKind.Method, "FixedUpdate"),
            // The spawn overload with a health multiplier is found by that parameter when patching.
            new Target("world.health", "EnemyManager", MemberKind.Field, "EnemyHealthMultiplier"),
            new Target("world.count", "EnemyManager", MemberKind.Method, "ModifyEnemyCount", new[] { "System.Int32" }),
            new Target("world.count", "EnemyManager", MemberKind.Method, "GetEnemyGroupCount", new[] { "System.Single" }),
            new Target("world.waves", "EnemyManager", MemberKind.Method, "Update"),
            new Target("world.waves", "EnemyManager", MemberKind.Field, "enableAmbientWave"),
            new Target("world.waves", "EnemyManager", MemberKind.Method, "SpawnWave", new[] { "System.Int32", "CustomWave" }),
            new Target("world.onehit", "EnemyPart", MemberKind.Method, "Damage", new[] { "DamageData", "IDamageSource", "UnityEngine.Vector3" }),
            new Target("world.lobby", "Mission", MemberKind.Method, "GetMaxPlayers", new[] { "MissionContainer" }),
            new Target("world.lobby", "Online", MemberKind.Method, "SetMaxLobbyPlayers", new[] { "System.Int32" }),
            new Target("world.weekly", "PlayerData", MemberKind.Method, "GetMissionCompletedWeek", new[] { "Mission" }),
            new Target("camera.fov", "Pigeon.Movement.PlayerLook", MemberKind.Method, "UpdateCameraFOV"),
            new Target("camera.fov", "Pigeon.Movement.PlayerLook", MemberKind.Field, "addFOV"),
            new Target("camera.shake", "Pigeon.Movement.PlayerLook", MemberKind.Method, "SetShakeMultiplier", new[] { "System.Single" }),
            new Target("camera.hud", "Pigeon.Movement.PlayerLook", MemberKind.Property, "DisablePlayerHUD"),
            new Target("camera.free", "Pigeon.Movement.PlayerLook", MemberKind.Method, "LateUpdate"),
            new Target("spawn.enemy", "EnemyManager", MemberKind.Method, "SpawnEnemy_Debug_ServerRpc", new[] { "EnemyManager+SpawnType", "Unity.Netcode.NetworkBehaviourReference" }),
            new Target("spawn.upgrade", "PlayerData", MemberKind.Method, "CollectInstance", new[] { "IUpgradable", "Rarity", "PlayerData+DuplicateMode", "System.Boolean", "PlayerData+UnlockFlags" }),
            new Target("spawn.upgrade", "PlayerData", MemberKind.Method, "CollectSkin", new[] { "IUpgradable", "Rarity", "PlayerData+DuplicateMode", "System.Boolean", "PlayerData+UnlockFlags" }),
            new Target("spawn.unlock", "PlayerData", MemberKind.Method, "UnlockGear", new[] { "IUpgradable", "System.Boolean" }),
            new Target("saves", "PlayerData", MemberKind.Field, "savePath"),
            new Target("saves", "PlayerData", MemberKind.Method, "SaveData", new[] { "System.Boolean" }),
            new Target("upgrade.place", "ModuleEquipSlots", MemberKind.Method, "CanEquip", new[] { "UpgradeInstance", "HexMap", "System.Int32", "System.Int32" }),
            new Target("upgrade.place", "PlayerData+GearData", MemberKind.Method, "TryFitUpgradeIntoMap", new[] { "HexMap", "PlayerData+UpgradeEquipData" }),
            new Target("world.damage", "EnemyManager", MemberKind.Field, "EnemyDamageMultiplier"),
            new Target("world.blast", "EnemyManager", MemberKind.Field, "EnemyExplosionSizeMultiplier"),
            new Target("mission.minimap", "Mission", MemberKind.Method, "GenerateMinimap"),
            new Target("mission.vehicles", "Mission", MemberKind.Method, "DisableVehicles"),
            new Target("move.grapple", "Grapple", MemberKind.Field, "range"),
            new Target("move.grapple", "Grapple", MemberKind.Field, "grappleSpeed"),
            new Target("gun.skinReload", "Gun", MemberKind.Field, "RandomizeSkinReloads"),
            new Target("esp.minimap", "Minimap", MemberKind.Method, "OnUpdate"),
            new Target("esp.minimap", "Minimap", MemberKind.Field, "mapRenderer"),
            new Target("esp.minimap", "Minimap", MemberKind.Field, "minPos"),
            new Target("upgrade.place", "ModuleEquipSlots", MemberKind.Method, "Unequip", new[] { "IUpgradable", "UpgradeInstance" }),
            new Target("upgrade.place", "ModuleEquipSlots", MemberKind.Method, "Setup", new[] { "IUpgradable", "System.Boolean", "IUpgradeWindow" }),
            new Target("esp.minimap", "Minimap", MemberKind.Field, "maxPos"),
            new Target("upgrade.place", "ModuleEquipSlots", MemberKind.Method, "EquipModule", new[] { "IUpgradable", "UpgradeInstance", "System.Int32", "System.Int32", "System.Byte", "System.Boolean", "System.Boolean" }),
            new Target("upgrade.place", "ModuleEquipSlots", MemberKind.Field, "target"),
            new Target("upgrade.place", "ModuleEquipSlots", MemberKind.Field, "skins"),
            new Target("upgrade.place", "ModuleEquipSlots", MemberKind.Field, "window"),
            new Target("spawn.unlock", "PlayerData", MemberKind.Field, "data"),
            new Target("upgrade.place", "PlayerData+GearData", MemberKind.Field, "equippedUpgrades"),
            new Target("upgrade.place", "PlayerData+GearData", MemberKind.Field, "equippedSkins"),
            new Target("world.mission", "DropPod", MemberKind.Method, "LaunchFromMission_Server"),
            new Target("mission.call", "GameManager", MemberKind.Method, "RequestExtraction", new[] { "UnityEngine.Vector3" }),
            new Target("mission.pod", "ExtractObjective", MemberKind.Method, "CallDropPod_Server", new[] { "UnityEngine.Vector3" }),
            new Target("mission.pod", "ExtractObjective", MemberKind.Field, "dropPodCallInTime"),
            new Target("mission.rewards", "PlayerData", MemberKind.Method, "AddGearXP", new[] { "IUpgradable", "System.Int32" }),
            new Target("mission.timers", "ObjectiveBase", MemberKind.Method, "Complete", new[] { "System.Boolean" }),
            new Target("world.speed", "UnityEngine.Time", MemberKind.Property, "timeScale", assembly: "UnityEngine.CoreModule"),
            new Target("world.kill", "EnemyBrain", MemberKind.Method, "KillBrain_Server"),
            new Target("world.mission", "MissionManager", MemberKind.Method, "CompleteMission_Server", new[] { "System.Boolean" }),
            new Target("world.objective", "ObjectiveBase", MemberKind.Method, "Complete", new[] { "System.Boolean" }),
        };

        private const string P = "Pigeon.Movement.Player";

        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        public static MemberInfo Find(Target t, Type type, out bool healed)
        {
            healed = false;
            switch (t.Kind)
            {
                case MemberKind.Property: return type.GetProperty(t.Member, Any);
                case MemberKind.Field: return type.GetField(t.Member, Any);
                case MemberKind.Event: return type.GetEvent(t.Member, Any);
            }

            MethodInfo[] methods = type.GetMethods(Any | BindingFlags.DeclaredOnly);
            MethodInfo exact = methods.FirstOrDefault(m => m.Name == t.Member && SameParams(m, t.Params));
            if (exact != null || !t.Heal) return exact;

            // Renamed: accept only one method with the same parameters, and only for read-only use.
            MethodInfo[] bySignature = methods.Where(m => !m.IsSpecialName && SameParams(m, t.Params)).ToArray();
            if (bySignature.Length != 1) return null;
            healed = true;
            return bySignature[0];
        }

        private static bool SameParams(MethodInfo m, string[] names)
        {
            ParameterInfo[] ps = m.GetParameters();
            if (ps.Length != names.Length) return false;
            for (int i = 0; i < ps.Length; i++)
                if (ps[i].ParameterType.FullName != names[i]) return false;
            return true;
        }
    }
}
