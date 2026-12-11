using UnityEngine;

namespace Mycelium
{
    // Colors matched to the game's own menus.
    internal static class Theme
    {
        public static readonly Color Pink = Hex(0xff4a8d);
        public static readonly Color PinkDim = Hex(0xb8336a);
        public static readonly Color Text = Hex(0xf2eef0);
        public static readonly Color TextDim = Hex(0x8c8590);
        public static readonly Color Panel = Hex(0x151416, 0.88f);
        public static readonly Color Backdrop = Hex(0x1b1a1c);
        public static readonly Color OnPink = Hex(0x1a1013);
        public static readonly Color Epic = Hex(0xc040ff);
        public static readonly Color Line = Hex(0xf2eef0, 0.85f);
        public static readonly Color LineDim = Hex(0xf2eef0, 0.35f);
        public static readonly Color LineFaint = Hex(0xf2eef0, 0.15f);
        public static readonly Color OnLine = Hex(0x141315);
        public static readonly Color Field = Hex(0x0c0b0d);
        public static readonly Color PinkDots = Hex(0xff4a8d, 0.38f);
        public static readonly Color WhiteDots = Hex(0xf2eef0, 0.28f);

        private static Color Hex(int rgb, float a = 1f) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);
    }
}
