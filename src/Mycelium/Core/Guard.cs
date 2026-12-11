using System;
using System.Collections.Generic;

namespace Mycelium
{
    // Keeps Mycelium's errors from breaking the game. If a hook fails, the game's own code still runs.
    // A system that fails frame after frame turns off until restart.
    internal static class Guard
    {
        private sealed class Sys
        {
            public int Errors, Streak;
            public bool Off;
        }

        private const int StreakLimit = 60;
        private static readonly Dictionary<string, Sys> systems = new Dictionary<string, Sys>();
        private static readonly Dictionary<string, int> hookErrors = new Dictionary<string, int>();

        // A hook failed. The first error is logged in full, then every 100th as a count.
        public static void Failed(string hook, Exception ex)
        {
            hookErrors.TryGetValue(hook, out int n);
            hookErrors[hook] = ++n;
            if (n == 1) Log.Error("Guard", "Hook " + hook + " failed, the game's own code ran instead: " + ex);
            else if (n % 100 == 0) Log.Warn("Guard", "Hook " + hook + " has failed " + n + " times");
        }

        // Runs one per-frame system and turns it off if it fails 60 frames in a row.
        public static void Frame(string id, Action body)
        {
            if (!systems.TryGetValue(id, out Sys s)) systems[id] = s = new Sys();
            if (s.Off) return;
            try
            {
                body();
                s.Streak = 0;
            }
            catch (Exception ex)
            {
                s.Errors++;
                s.Streak++;
                if (s.Errors == 1) Log.Error("Guard", id + " failed: " + ex);
                if (s.Streak >= StreakLimit)
                {
                    s.Off = true;
                    Log.Error("Guard", id + " failed " + StreakLimit + " frames in a row and is off until the game restarts. Last error: " + ex.Message);
                    MenuPanel.Status(string.Format(L.T("guard.off"), id));
                }
            }
        }
    }
}
