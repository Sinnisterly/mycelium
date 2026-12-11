namespace Mycelium
{
    // Mycelium's own settings, shown on System > Settings. All are remembered between game starts.
    internal static class OwnOptions
    {
        public static Toggle PatchLabels;
        public static Range Backdrop, Scale;

        public static void Init()
        {
            Tweaks.CoopSafe = Tweaks.Toggle("coopSafe", null, null, own: true);
            Tweaks.Toggle("modFlag", "mod.flag", ModFlag.Set, own: true);
            Tweaks.Toggle("keepOn", null, on => { Settings.Data.KeepOn = on; Settings.Save(); }, own: true);
            Backdrop = Tweaks.Range("menuBackdrop", null, 0, 100, 96, Tweaks.Percent, v => MenuPanel.ApplyLook(), whole: true, own: true);
            Scale = Tweaks.Range("uiScale", null, 0.6f, 1.6f, 1f, Tweaks.Times, v => MenuPanel.ApplyLook(), own: true);
            PatchLabels = Tweaks.Toggle("patchLabels", null, on => MenuPanel.Refresh(), own: true);
        }
    }
}
