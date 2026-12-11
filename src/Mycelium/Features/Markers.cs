using System.Collections.Generic;
using HarmonyLib;
using Pigeon.Movement;
using UnityEngine;

namespace Mycelium
{
    // Lobby markers: the game's own mission waypoint, placed by the host where you choose.
    // Every player sees it on screen and on the map, players who join later get it too,
    // and the game clears all of them when a new level loads.
    //
    // The game keys each waypoint to one of its encounter types, and only keyed ones can be removed.
    // So each marker borrows an encounter type that has no waypoint right now.
    internal static class Markers
    {
        private const int Most = 10;

        private sealed class Marker
        {
            public int Key;
            public Vector3 At;
            public string Name;
        }

        private static readonly List<Marker> markers = new List<Marker>();
        private static Range pick;
        private static string scene;
        private static System.Reflection.FieldInfo waypointsField;

        public static void Init()
        {
            Tweaks.HostOnly.Add("lobby.markers");
            Pages.Action("markHere", "lobby.markers", () => Place(Me != null ? Me.transform.position + Vector3.up : (Vector3?)null, null), "ui.place", shared: true);
            Pages.Action("markAim", "lobby.markers", () => Place(Aim(), null), "ui.place", shared: true);
            Pages.Action("markSpot", "lobby.markers", () =>
            {
                if (!MoveFeatures.PickedSpot(out Vector3 at, out string name)) { MenuPanel.Status(L.T("ui.noSpot")); return; }
                Place(at + Vector3.up, name);
            }, "ui.place", shared: true);
            pick = Tweaks.Choice("markPick", "lobby.markers", new string[Most], 0, null, own: true);
            pick.Max = pick.HardMax = 0;
            pick.BigList = true;
            pick.Format = v => Describe(At(v));
            Pages.Action("markGo", "lobby.markers", GoTo, "ui.go");
            Pages.Action("markRemove", "lobby.markers", () => Remove(At(pick.Value)), "ui.delete", shared: true);
            Pages.Action("markClear", "lobby.markers", Clear, "ui.clear", shared: true);
            Pages.Add("lobby", "markers", "markHere", "markAim", "markSpot", "markPick", "markGo", "markRemove", "markClear");
            Tweaks.Every("markLevel", CheckLevel);
        }

        private static Player Me => Player.LocalPlayer;

        private static Marker At(float v)
        {
            int i = Mathf.RoundToInt(v);
            return i >= 0 && i < markers.Count ? markers[i] : null;
        }

        private static string Describe(Marker m)
        {
            if (m == null) return L.T("ui.noMarkers");
            return Me == null ? m.Name : m.Name + "  " + Tweaks.Meters(Vector3.Distance(Me.transform.position, m.At));
        }

        private static Vector3? Aim()
        {
            Camera cam = Camera.main;
            if (cam == null) return null;
            if (!Physics.Raycast(cam.transform.position, cam.transform.forward, out RaycastHit hit, 1000f, MoveFeatures.WallMask, QueryTriggerInteraction.Ignore))
            {
                MenuPanel.Status(L.T("ui.nothingThere"));
                return null;
            }
            return hit.point + hit.normal * 0.5f;
        }

        // A new level wipes the game's waypoints, so the list here starts over too.
        private static void CheckLevel()
        {
            string now = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (now == scene) return;
            scene = now;
            if (markers.Count == 0) return;
            markers.Clear();
            Listed();
        }

        private static void Listed()
        {
            pick.Max = pick.HardMax = Mathf.Max(0, markers.Count - 1);
            if (pick.SavedValue > pick.Max) Tweaks.Set(pick, pick.Max, false);
            MenuPanel.Refresh();
        }

        // The waypoints the game is showing now, read from the map.
        private static List<Waypoint> Showing()
        {
            if (!Highlighter.TryGetInstance(out Highlighter h) || h.Map == null) return null;
            waypointsField ??= AccessTools.Field(typeof(Minimap), "waypoints");
            return waypointsField?.GetValue(h.Map) as List<Waypoint>;
        }

        // An encounter type with no waypoint on the map and no marker of ours, from the end of the list.
        private static int FreeKey()
        {
            Global g = Global.Instance;
            if (g == null) return -1;
            List<Waypoint> showing = Showing();
            for (int i = g.EncounterCount - 1; i >= 0; i--)
            {
                if (markers.Exists(m => m.Key == i)) continue;
                IEncounter e;
                try { e = g.GetEncounter(i); } catch { continue; }
                if (e == null) continue;
                if (showing != null && showing.Exists(w => ReferenceEquals(w.Reference, e))) continue;
                return i;
            }
            return -1;
        }

        private static void Place(Vector3? at, string name)
        {
            if (at == null) return;
            if (!Session.IsHost) { MenuPanel.Status(L.T("ui.needsHost")); return; }
            if (markers.Count >= Most) { MenuPanel.Status(string.Format(L.T("ui.markersFull"), Most)); return; }
            if (Showing() == null) { MenuPanel.Status(L.T("ui.noMarkerMap")); return; }
            int key = FreeKey();
            if (key < 0) { MenuPanel.Status(L.T("ui.noMarkerMap")); return; }
            if (string.IsNullOrEmpty(name))
            {
                int n = markers.Count + 1;
                while (markers.Exists(m => m.Name == L.T("ui.marker") + " " + n)) n++;
                name = L.T("ui.marker") + " " + n;
            }
            GameManager.Instance.AddEncounterWaypoint_ClientRpc(key, at.Value, 0f, true, -1, 0f, -1);
            markers.Add(new Marker { Key = key, At = at.Value, Name = name });
            Listed();
            Tweaks.Set(pick, markers.Count - 1, false);
            MenuPanel.Status(string.Format(L.T("ui.markerPlaced"), name));
        }

        private static void Remove(Marker m)
        {
            if (m == null) { MenuPanel.Status(L.T("ui.noMarkerPicked")); return; }
            if (!Session.IsHost) { MenuPanel.Status(L.T("ui.needsHost")); return; }
            GameManager.Instance.RemoveEncounterWaypoint_ClientRpc(m.Key);
            markers.Remove(m);
            Listed();
            MenuPanel.Status(string.Format(L.T("ui.markerRemoved"), m.Name));
        }

        private static void Clear()
        {
            if (!Session.IsHost) { MenuPanel.Status(L.T("ui.needsHost")); return; }
            int n = markers.Count;
            foreach (Marker m in markers) GameManager.Instance.RemoveEncounterWaypoint_ClientRpc(m.Key);
            markers.Clear();
            Listed();
            MenuPanel.Status(string.Format(L.T("ui.markersCleared"), n));
        }

        private static void GoTo()
        {
            Marker m = At(pick.Value);
            if (m == null || Me == null) { MenuPanel.Status(L.T("ui.noMarkerPicked")); return; }
            Me.MovePosition(m.At);
            MenuPanel.Status(string.Format(L.T("ui.wentTo"), m.Name));
        }
    }
}
