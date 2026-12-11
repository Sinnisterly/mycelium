using System;
using System.Collections.Generic;
using System.Linq;
using Pigeon.Movement;
using Unity.Collections;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Mycelium
{
    // Lobby tab. Host only. Everything here goes through messages the game already sends between
    // players, so guests do not need Mycelium for any of it.
    internal static class Lobby
    {
        // ---------- target ----------
        private static Range target;
        private static readonly List<Player> list = new List<Player>();

        // ---------- rows ----------
        private static Range reviveAt, speedStacks, launchForce, bounceEvery, freezeTime, rouletteEvery, huntEvery, huntCount;
        private static Range puChance, puTime, annPreset;
        private static Toggle bouncy, roulette, hunted, overclockParty, powerups, puAnnounce;
        private static Toggle puInsta, puDouble, puNuke, puFireSale, puDeathMachine, puCarpenter;
        private static ActionRow annText;

        public static float InstaUntil;
        public static bool InstaKill => Time.time < InstaUntil;

        private static readonly string[] presets = { "custom", "insta", "double", "nuke", "firesale", "deathmachine", "carpenter", "wave", "boss", "gg" };

        public static void Init()
        {
            foreach (string f in new[] { "lobby.players", "lobby.fx", "lobby.gear", "lobby.chat", "lobby.rules" }) Tweaks.HostOnly.Add(f);

            target = Tweaks.Choice("lobbyTarget", null, new string[18], 0, null, own: true);
            target.Max = target.HardMax = 1;
            target.Format = TargetName;
            Pages.Add("lobby", "target", "lobbyTarget");

            // Help
            Pages.Action("healAll", "lobby.players", () => ForTargets(p => p.Heal(100000f, null), "ui.lobbyHealed"), "ui.run", shared: true);
            reviveAt = Tweaks.Choice("reviveAt", "lobby.players", new[] { "fell", "me" }, 0, null, own: true);
            Pages.Action("reviveAll", "lobby.players", ReviveAll, "ui.run", shared: true);
            Pages.Action("refillDash", "lobby.players", () => ForTargets(p => p.RechargeMovementAbility_Rpc(10f), "ui.lobbyDone"), "ui.run", shared: true);
            Pages.Action("bringToMe", "lobby.players", () => MoveTargets(Me.transform.position, true), "ui.go", shared: true);
            Pages.Action("sendObjective", "lobby.players", () =>
            {
                if (MoveFeatures.ObjectivePosition(out Vector3 at)) MoveTargets(at, false); else MenuPanel.Status(L.T("ui.noObjective"));
            }, "ui.go", shared: true);
            Pages.Action("sendStart", "lobby.players", () =>
            {
                if (MissionManager.Instance == null || LevelData.IsHub) MenuPanel.Status(L.T("ui.noMission"));
                else MoveTargets(MissionManager.GetMissionStartPosition(), false);
            }, "ui.go", shared: true);
            speedStacks = Tweaks.Range("speedStacks", "lobby.fx", 1, 10, 3, Tweaks.Whole, null, whole: true, own: true, hardMin: 1, hardMax: 50);
            Pages.Action("speedBoost", "lobby.fx", () => Speed(1), "ui.give", shared: true);
            Pages.Action("speedClear", "lobby.fx", () => Speed(-1), "ui.run", shared: true);
            Pages.Action("bubbleShield", "lobby.fx", () => ForTargets(Bubble, "ui.lobbyDone"), "ui.run", shared: true);
            Pages.Action("mysteryBox", "lobby.fx", () => ForTargets(MysteryBox, "ui.lobbyDone"), "ui.run", shared: true);
            Pages.Action("heavyCrate", "lobby.fx", () => ForTargets(Crate, "ui.lobbyDone"), "ui.run", shared: true);
            Pages.Add("lobby", "help", "healAll", "reviveAt", "reviveAll", "refillDash", "bringToMe", "sendObjective", "sendStart",
                "speedStacks", "speedBoost", "speedClear", "bubbleShield", "mysteryBox", "heavyCrate");

            // Chaos
            launchForce = Tweaks.Range("launchForce", "lobby.players", 20, 150, 50, Tweaks.Whole, null, whole: true, own: true, hardMin: 1, hardMax: 500);
            Pages.Action("launch", "lobby.players", () => ForTargets(p => Push(p, Vector3.up * launchForce.Value), "ui.lobbyDone"), "ui.run", shared: true);
            Pages.Action("blastAway", "lobby.players", BlastAway, "ui.run", shared: true);
            bounceEvery = Tweaks.Range("bounceEvery", "lobby.players", 1, 30, 5, v => Tweaks.Whole(v) + " s", null, whole: true, own: true, hardMin: 1, hardMax: 600);
            bouncy = Tweaks.Toggle("bouncy", "lobby.players", null, () => Every(ref nextBounce, bounceEvery.Value,
                () => ForTargets(p => Push(p, Vector3.up * launchForce.Value), null)), shared: true);
            freezeTime = Tweaks.Range("freezeTime", "lobby.players", 1, 30, 5, v => Tweaks.Whole(v) + " s", null, whole: true, own: true, hardMin: 1, hardMax: 600);
            Pages.Action("freeze", "lobby.players", Freeze, "ui.run", shared: true);
            rouletteEvery = Tweaks.Range("rouletteEvery", "lobby.gear", 5, 120, 30, v => Tweaks.Whole(v) + " s", null, whole: true, own: true, hardMin: 1, hardMax: 3600);
            roulette = Tweaks.Toggle("gearRoulette", "lobby.gear", null, () => Every(ref nextRoulette, rouletteEvery.Value, () => ForTargets(Roulette, null)), shared: true);
            huntEvery = Tweaks.Range("huntEvery", "lobby.players", 5, 120, 20, v => Tweaks.Whole(v) + " s", null, whole: true, own: true, hardMin: 1, hardMax: 3600);
            huntCount = Tweaks.Range("huntCount", "lobby.players", 1, 20, 3, Tweaks.Whole, null, whole: true, own: true, hardMin: 1, hardMax: 100);
            hunted = Tweaks.Toggle("hunted", "lobby.players", null, () => Every(ref nextHunt, huntEvery.Value, () => ForTargets(Hunt, null)), shared: true);
            overclockParty = Tweaks.Toggle("overclockParty", "world.overclock", null, () => Every(ref nextOverclock, 1f, () => WorldExtras.Overclock(true)), shared: true);
            Pages.Action("floatEnemies", "lobby.fx", () => GameManager.Instance.FloatEnemies_Rpc(Me.transform.position, 35f, 6f, 0.2f), "ui.run", shared: true);
            Pages.Action("shockwave", "lobby.fx", () => GameManager.Instance.SpawnShockwave_Rpc(Me.transform.position, 18f, 40f), "ui.run", shared: true);
            Pages.Action("lightning", "lobby.fx", () => ForTargets(p => GameManager.Instance.SpawnLightningEffect_Rpc(p.transform.position + Vector3.up * 60f, p.transform.position), "ui.lobbyDone"), "ui.run", shared: true);
            Pages.Action("confetti", "lobby.fx", () => ForTargets(p => GameManager.Instance.SpawnConfetti_ServerRpc(p.transform.position + Vector3.up, 2f), "ui.lobbyDone"), "ui.run", shared: true);
            Pages.Action("killPlayer", "lobby.players", () => ForTargets(p => p.Kill(GameManager.Instance, new DamageData(100000f)), "ui.lobbyDone"), "ui.run", shared: true);
            Pages.Add("lobby", "chaos", "launchForce", "launch", "blastAway", "bounceEvery", "bouncy", "freezeTime", "freeze",
                "rouletteEvery", "gearRoulette", "huntEvery", "huntCount", "hunted", "overclockParty", "floatEnemies", "shockwave", "lightning", "confetti", "killPlayer");

            // Power-ups
            powerups = Tweaks.Toggle("powerups", "lobby.fx", null, shared: true);
            puChance = Tweaks.Range("puChance", "lobby.fx", 1, 50, 4, v => Tweaks.Whole(v) + "%", null, whole: true, shared: true, hardMin: 0, hardMax: 100);
            puTime = Tweaks.Range("puTime", "lobby.fx", 5, 120, 30, v => Tweaks.Whole(v) + " s", null, whole: true, shared: true, hardMin: 1, hardMax: 3600);
            puAnnounce = Tweaks.Toggle("puAnnounce", "lobby.chat", null, own: true);
            puInsta = Tweaks.Toggle("puInsta", "lobby.fx", null, own: true);
            puDouble = Tweaks.Toggle("puDouble", "lobby.fx", null, own: true);
            puNuke = Tweaks.Toggle("puNuke", "lobby.fx", null, own: true);
            puFireSale = Tweaks.Toggle("puFireSale", "lobby.fx", null, own: true);
            puDeathMachine = Tweaks.Toggle("puDeathMachine", "lobby.fx", null, own: true);
            puCarpenter = Tweaks.Toggle("puCarpenter", "lobby.fx", null, own: true);
            Pages.Add("lobby", "powerups", "powerups", "puChance", "puTime", "puAnnounce",
                "puInsta", "puDouble", "puNuke", "puFireSale", "puDeathMachine", "puCarpenter");

            // Announcer
            annPreset = Tweaks.Choice("annPreset", "lobby.chat", presets, 0, null, own: true);
            annText = Pages.TextBox("annText", "lobby.chat", "Good luck out there");
            Pages.Action("sendAnnounce", "lobby.chat", () =>
            {
                int i = Mathf.RoundToInt(annPreset.Value);
                Announce(i == 0 ? annText.GetText() : L.T("ann." + presets[i]));
            }, "ui.send", shared: true);
            Pages.Add("lobby", "announcer", "annPreset", "annText", "sendAnnounce");

            // Global rules: the game's own mission modifiers, turned on now (host) or added before launch (everyone).
            Pages.Action("ruleOn", "lobby.rules", () => Rule(true), "ui.run", shared: true);
            Pages.Action("ruleOff", "lobby.rules", () => Rule(false), "ui.run", shared: true);
            Pages.Action("rulesOffAll", "lobby.rules", RulesOff, "ui.run", shared: true);
            Pages.Add("lobby", "rules", "modifierPick", "ruleOn", "ruleOff", "rulesOffAll", "addModifier", "clearModifiers");

            Tweaks.Every("lobby", Tick);
            // Default switches on for the power-up kinds the first time.
            foreach (Toggle t in new[] { puInsta, puDouble, puNuke, puFireSale, puDeathMachine, puCarpenter, puAnnounce })
                if (!Settings.Data.Values.ContainsKey(t.Id)) t.Saved = true;
        }

        private static Player Me => Player.LocalPlayer;

        // ---------- targets ----------
        private static string TargetName(float v)
        {
            int i = Mathf.RoundToInt(v);
            if (i == 0) return L.T("ui.everyone");
            if (i == 1) return L.T("ui.everyoneButMe");
            Player p = i - 2 < GameManager.players.Count ? GameManager.players[i - 2] : null;
            return p != null ? p.Name : "-";
        }

        private static List<Player> Targets()
        {
            list.Clear();
            int i = Mathf.RoundToInt(target.Value);
            for (int n = 0; n < GameManager.players.Count; n++)
            {
                Player p = GameManager.players[n];
                if (p == null) continue;
                if (i == 0 || (i == 1 && p != Me) || i - 2 == n) list.Add(p);
            }
            return list;
        }

        private static void ForTargets(Action<Player> run, string statusKey)
        {
            if (!Session.IsHost) { MenuPanel.Status(L.T("ui.needsHost")); return; }
            int n = 0;
            foreach (Player p in Targets().ToList())
            {
                try { run(p); n++; }
                catch (Exception ex) { Log.Warn("Lobby", "Failed for " + p.Name + ": " + ex.Message); }
            }
            if (statusKey != null) MenuPanel.Status(string.Format(L.T(statusKey), n));
        }

        private static void Every(ref float next, float seconds, Action run)
        {
            if (!Session.IsHost || LevelData.IsHub || Time.time < next) return;
            next = Time.time + Mathf.Max(0.5f, seconds);
            run();
        }

        private static float nextBounce, nextRoulette, nextHunt, nextOverclock, nextPin;

        // ---------- help ----------
        private static void ReviveAll()
        {
            bool atMe = Mathf.RoundToInt(reviveAt.Value) == 1;
            ForTargets(p =>
            {
                if (p.IsAlive) return;
                Vector3 at = atMe ? Me.transform.position + Random.insideUnitSphere.Flat() * 2f : p.transform.position;
                p.Resurrect_ServerRpc(at + Vector3.up, p.transform.rotation);
            }, "ui.lobbyDone");
        }

        private static void MoveTargets(Vector3 to, bool skipMe)
        {
            ForTargets(p =>
            {
                if (skipMe && p == Me) return;
                p.MovePosition_ServerRpc(to + Vector3.up * 1.5f + Random.insideUnitSphere.Flat() * 2f, true);
            }, "ui.lobbyDone");
        }

        // Speed boosts are the game's speed stacks. Clear takes back what was given here.
        private static readonly Dictionary<ulong, int> given = new Dictionary<ulong, int>();
        private static void Speed(int sign)
        {
            ForTargets(p =>
            {
                ulong id = p.OwnerClientId;
                given.TryGetValue(id, out int had);
                int add = sign > 0 ? Mathf.RoundToInt(speedStacks.Value) : -had;
                if (add == 0) return;
                GameManager.Instance.AddMovementStacks_ServerRpc(id, add);
                given[id] = had + add;
            }, "ui.lobbyDone");
        }

        private static void Bubble(Player p) => GameManager.Instance.SpawnFriendlyBubbleShield_Rpc(p.transform.position, 7f, puTime.Value);

        private static IGear RandomGun()
        {
            var guns = Global.Instance.AllGear.Where(g => g is Gun).ToList();
            return guns.Count == 0 ? null : (IGear)guns[Random.Range(0, guns.Count)];
        }

        private static void MysteryBox(Player p)
        {
            IGear gun = RandomGun();
            if (gun != null) GameManager.Instance.SpawnWeapon_Server(gun, p.transform.position + p.transform.forward * 2f + Vector3.up, true, false, false, 120f);
        }

        private static void Crate(Player p) => GameManager.Instance.SpawnHeavyWeaponCrate_ClientRpc(p.transform.position + p.transform.forward * 3f, p.OwnerClientId, 120f);

        // ---------- chaos ----------
        // On the ground the game zeroes upward speed each step, so a launch needs to be strong (the game's own use 40 or more).
        // Your own player is pushed directly, so your knockback setting does not shrink it.
        private static void Push(Player p, Vector3 force)
        {
            if (!p.IsAlive) return;
            if (p == Me) p.AddImpulseForce(force);
            else p.AddImpulseForceFromServer(force);
        }

        // Other players in the target fly away from you, and a shockwave throws nearby enemies too.
        private static void BlastAway()
        {
            if (!Session.IsHost) { MenuPanel.Status(L.T("ui.needsHost")); return; }
            Vector3 from = Me.transform.position;
            int n = 0;
            foreach (Player p in Targets().ToList())
            {
                if (p == Me || !p.IsAlive) continue;
                Vector3 away = (p.transform.position - from).Flat();
                if (away.sqrMagnitude < 0.01f) away = Random.insideUnitSphere.Flat();
                Push(p, (away.normalized + Vector3.up * 0.6f) * launchForce.Value);
                n++;
            }
            try { GameManager.Instance.SpawnShockwave_Rpc(from, 18f, launchForce.Value); }
            catch (Exception ex) { Log.Warn("Lobby", "Shockwave failed: " + ex.Message); }
            MenuPanel.Status(n > 0 ? string.Format(L.T("ui.lobbyDone"), n) : L.T("ui.noOthers"));
        }

        private sealed class Pin { public Player P; public Vector3 At; public float Until; }
        private static readonly List<Pin> pins = new List<Pin>();

        // Freeze: the game's ice cube shows on everyone else's screen, and the player is held in place.
        private static void Freeze()
        {
            float until = Time.time + freezeTime.Value;
            ForTargets(p =>
            {
                if (pins.Any(x => x.P == p)) return;
                pins.Add(new Pin { P = p, At = p.transform.position, Until = until });
                p.ActivateIceCube_Rpc(true);
            }, "ui.lobbyDone");
        }

        private static void HoldPins()
        {
            if (pins.Count == 0 || Time.time < nextPin) return;
            nextPin = Time.time + 0.15f;
            for (int i = pins.Count - 1; i >= 0; i--)
            {
                Pin pin = pins[i];
                try
                {
                    if (pin.P == null || Time.time >= pin.Until) { pin.P?.ActivateIceCube_Rpc(false); pins.RemoveAt(i); continue; }
                    pin.P.MovePosition_ServerRpc(pin.At, true);
                }
                catch (Exception) { pins.RemoveAt(i); }
            }
        }

        private static void Roulette(Player p)
        {
            if (!p.IsAlive) return;
            var guns = Global.Instance.AllGear.Where(g => g is Gun).ToList();
            if (guns.Count == 0) return;
            int index = Array.IndexOf(Global.Instance.AllGear, guns[Random.Range(0, guns.Count)]);
            p.SpawnGear_Server(0, index, true, true);
        }

        private static void Hunt(Player p)
        {
            if (!p.IsAlive || EnemyManager.Instance == null) return;
            int n = Mathf.RoundToInt(huntCount.Value);
            for (int i = 0; i < n; i++) EnemyManager.Instance.SpawnEnemy_Debug_ServerRpc((EnemyManager.SpawnType)0, new Unity.Netcode.NetworkBehaviourReference(p));
        }

        // ---------- power-ups ----------
        internal static void OnKill(EnemyCore core, Vector3 position)
        {
            if (!powerups.On || Random.value * 100f > puChance.Value) return;
            var kinds = new List<string>();
            if (puInsta.Saved) kinds.Add("insta");
            if (puDouble.Saved) kinds.Add("double");
            if (puNuke.Saved) kinds.Add("nuke");
            if (puFireSale.Saved) kinds.Add("firesale");
            if (puDeathMachine.Saved) kinds.Add("deathmachine");
            if (puCarpenter.Saved) kinds.Add("carpenter");
            if (kinds.Count == 0) return;
            string kind = kinds[Random.Range(0, kinds.Count)];
            float until = Time.time + puTime.Value;
            try
            {
                GameManager.Instance.SpawnConfetti_ServerRpc(position, 2f);
                switch (kind)
                {
                    case "insta": InstaUntil = until; break;
                    case "double": LobbyLoot.DoubleUntil = until; break;
                    case "nuke": WorldFeatures.KillAll(); break;
                    case "firesale": LobbyLoot.Send(core, position, 12, true); break;
                    case "deathmachine": foreach (Player p in GameManager.players.ToList()) if (p != null && p.IsAlive) Crate(p); break;
                    case "carpenter": foreach (Player p in GameManager.players.ToList()) if (p != null && p.IsAlive) Bubble(p); break;
                }
            }
            catch (Exception ex) { Log.Warn("Lobby", "Power-up " + kind + " failed: " + ex.Message); }
            Log.Info("Lobby", "Power-up: " + kind);
            if (puAnnounce.Saved) Announce(L.T("ann." + kind));
        }

        // ---------- announcer ----------
        // The game's chat always shows the sender's name, so messages appear as yours.
        internal static void Announce(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || Me == null || GameManager.Instance == null) return;
            if (text.Length > 200) text = text.Substring(0, 200);
            try
            {
                GameManager.Instance.SendTextChatMessage512_Rpc(new FixedString512Bytes(text), Me.OwnerClientId);
                PlayerLook.Instance?.AddTextChatMessage(text, Me);
            }
            catch (Exception ex) { Log.Warn("Lobby", "Could not send the message: " + ex.Message); }
        }

        // ---------- global rules ----------
        private static readonly HashSet<int> live = new HashSet<int>();
        private static MissionManager liveIn;

        private static void Rule(bool on)
        {
            MissionModifier m = WorldExtras.PickedModifier(out int index);
            if (m == null || MissionManager.Instance == null || LevelData.IsHub) { MenuPanel.Status(L.T("ui.noMission")); return; }
            if (liveIn != MissionManager.Instance) { live.Clear(); liveIn = MissionManager.Instance; }
            if (on == live.Contains(index)) { MenuPanel.Status(L.T(on ? "ui.ruleAlready" : "ui.ruleNotOn")); return; }
            try
            {
                if (on) { m.Apply(true); live.Add(index); } else { m.Remove(true); live.Remove(index); }
                MenuPanel.Status(string.Format(L.T(on ? "ui.ruleOn" : "ui.ruleOff"), m.Name));
            }
            catch (Exception ex) { Log.Warn("Lobby", "Rule " + m.APIName + " failed: " + ex.Message); MenuPanel.Status(L.T("ui.failed")); }
        }

        private static void RulesOff()
        {
            if (liveIn == MissionManager.Instance)
                foreach (int i in live.ToList())
                {
                    try { Global.Instance.MissionModifiers[i].Remove(true); } catch (Exception) { }
                }
            live.Clear();
            MenuPanel.Status(L.T("ui.rulesOff"));
        }

        // ---------- every frame ----------
        private static void Tick()
        {
            target.Max = target.HardMax = Mathf.Min(1 + GameManager.players.Count, target.Options.Length - 1);
            if (target.SavedValue > target.Max) target.SavedValue = 0;
            if (Session.IsHost) HoldPins();
        }

        private static Vector3 Flat(this Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
