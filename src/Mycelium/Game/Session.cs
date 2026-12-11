using System;
using Unity.Netcode;

namespace Mycelium
{
    internal enum SessionMode { Solo, Host, Guest }

    // Who else is here. Used by "Don't affect co-op" and for rows that only the host can run.
    internal static class Session
    {
        public static SessionMode Mode
        {
            get
            {
                if (!Features.On("session")) return SessionMode.Solo;
                try
                {
                    NetworkManager nm = NetworkManager.Singleton;
                    if (nm == null || !nm.IsListening) return SessionMode.Solo;
                    if (!nm.IsServer) return SessionMode.Guest;
                    return Others ? SessionMode.Host : SessionMode.Solo;
                }
                catch (Exception ex)
                {
                    Features.Disable("session", ex.Message);
                    return SessionMode.Solo;
                }
            }
        }

        // Another player is in this game.
        public static bool Others
        {
            get
            {
                if (!Features.On("session")) return false;
                try { return GameManager.players.Count > 1; }
                catch (Exception ex)
                {
                    Features.Disable("session", ex.Message);
                    return false;
                }
            }
        }

        public static bool IsHost => Mode != SessionMode.Guest;
    }
}
