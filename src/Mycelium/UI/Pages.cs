using System;
using System.Collections.Generic;

namespace Mycelium
{
    // A one-time action row, like "Heal to full".
    internal sealed class ActionRow
    {
        public string Id;
        public string Feature;
        public bool Shared, Patch;
        public string ButtonKey;   // locale key for the button text, "ui.run" if null
        public Action Run;
        public Func<string> GetText;     // a text box row: what it shows
        public Action<string> SetText;   // and what happens when Enter is pressed
        public string Name => L.T("f." + Id);
    }

    internal sealed class Part
    {
        public string Id;
        public readonly List<string> Rows = new List<string>();  // toggle, range or action ids
        public string Name => L.T("part." + Id);
    }

    internal sealed class Tab
    {
        public string Id;
        public readonly List<Part> Parts = new List<Part>();
        public string Name => L.T("tab." + Id);
    }

    // What is on each tab. Feature files add their rows here.
    internal static class Pages
    {
        public static readonly List<Tab> Tabs = new List<Tab>();
        private static readonly Dictionary<string, ActionRow> actions = new Dictionary<string, ActionRow>();

        public static ActionRow FindAction(string id) => id != null && actions.TryGetValue(id, out var a) ? a : null;

        public static void Init()
        {
            Tab("player", "health", "abilities", "misc");
            Tab("combat", "guns", "aim");
            Tab("loot", "resources", "upgrades", "progress");
            Tab("movement", "speed", "vehicle", "teleport");
            Tab("esp", "labels", "style", "colors", "radar", "camera", "hud");
            Tab("world", "enemies", "mission", "extract", "weather");
            Tab("lobby", "target", "help", "chaos", "powerups", "announcer", "markers", "rules", "mission", "loot");
            Tab("spawn", "enemies", "gear", "browse");
            Tab("system", "settings", "presets", "saves");

            Add("system", "settings", "coopSafe", "modFlag", "keepOn", "menuBackdrop", "uiScale", "patchLabels", "undoChange", "resetKeys", "openFolder");
            Action("undoChange", null, Tweaks.Undo, "ui.undo");
            Action("resetKeys", null, () => { Hotkeys.ResetAll(); MenuPanel.Refresh(); MenuPanel.Status(L.T("ui.keysReset")); }, "ui.reset");
            Action("openFolder", null, () => UnityEngine.Application.OpenURL("file:///" + Log.Folder.Replace('\\', '/')), "ui.open");
        }

        public static Tab Find(string id) => Tabs.Find(t => t.Id == id) ?? Tabs[0];

        private static void Tab(string id, params string[] parts)
        {
            var tab = new Tab { Id = id };
            foreach (string p in parts) tab.Parts.Add(new Part { Id = p });
            Tabs.Add(tab);
        }

        public static void Add(string tab, string part, params string[] rows)
        {
            Part p = Find(tab).Parts.Find(x => x.Id == part);
            if (p == null) { Log.Error("Pages", "No part " + tab + "/" + part); return; }
            p.Rows.AddRange(rows);
        }

        public static ActionRow Action(string id, string feature, Action run, string buttonKey = null, bool shared = false, bool patch = false)
        {
            var a = new ActionRow { Id = id, Feature = feature, Run = run, ButtonKey = buttonKey, Shared = shared, Patch = patch };
            actions[id] = a;
            Hotkeys.Register(id, "", () => Press(a), null, "f." + id);
            return a;
        }

        // A row with a text box. The text is kept in the settings file under its id.
        public static ActionRow TextBox(string id, string feature, string def, Action<string> changed = null)
        {
            var a = new ActionRow { Id = id, Feature = feature };
            a.GetText = () => Settings.Data.Texts.TryGetValue(id, out string v) ? v : def;
            a.SetText = v => { Settings.Data.Texts[id] = v; Settings.Save(); changed?.Invoke(v); };
            actions[id] = a;
            return a;
        }

        // A row whose job is to hold a key, like the aim key. Its button and key box both start rebinding.
        public static ActionRow HoldKey(string id, string feature)
        {
            Hotkeys.RegisterHold(id, "", "f." + id);
            var a = new ActionRow { Id = id, Feature = feature, ButtonKey = "ui.setKey" };
            a.Run = () => { Hotkeys.Capturing = Hotkeys.Find(id).Keys[0]; Hotkeys.Refusal = null; };
            actions[id] = a;
            return a;
        }

        public static void Press(ActionRow a)
        {
            string why = Tweaks.Blocked(a.Feature, a.Shared);
            if (why != null) { MenuPanel.Status(a.Name + ": " + why); return; }
            try
            {
                a.Run();
                Log.Info("Actions", a.Id);
            }
            catch (Exception ex)
            {
                Log.Error("Actions", a.Id + " failed: " + ex);
                MenuPanel.Status(a.Name + ": " + L.T("ui.failed"));
            }
        }
    }
}
