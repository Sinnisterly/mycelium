using System;
using System.Collections.Generic;

namespace Mycelium
{
    // "Show as modded": adds Mycelium to the game's own mod list, so lobbies you host get the
    // game's [MODDED] tag. Off by default. It marks the mod as not client-side and not sandbox:
    // the tag shows, and saves and progress are treated as normal.
    // The game writes the lobby tag when a lobby is made, so a change shows on the next lobby.
    internal static class ModFlag
    {
        private const string Guid = HarmonyHost.Id;

        public static void Set(bool on)
        {
            var list = (List<ModInfo>)Reflect.Get("ModManager", "mods", null);
            if (on)
            {
                if (list == null)
                {
                    list = new List<ModInfo>();
                    Reflect.Set("ModManager", "mods", null, list);
                }
                if (!list.Exists(m => m.GUID == Guid))
                    list.Add(new ModInfo(Brand.Name, "Mod menu " + Brand.Credit, Guid, isClientSide: false, isSandbox: false));
            }
            else list?.RemoveAll(m => m.GUID == Guid);
            // The game caches the text it shows for the mod list.
            Reflect.Set("ModManager", "_modsDisplayString", null, null);
            Log.Info("Mods", on ? "Listed in the game's mod list" : "Not in the game's mod list");
        }
    }
}
