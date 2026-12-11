using UnityEngine;

namespace NeonByte
{
    /// <summary>
    /// Art bible for NEON BYTE.
    /// 1. Style: neon-noir pixel art on one 480x270 canvas. World, sprites, UI and text all share that single pixel density.
    /// 2. Palette: the fixed colors below. Everything on screen is one of them or a blend between two of them.
    /// 3. Light: a cool, dark night-city base with hot neon accents (magenta, cyan, yellow). Only neon elements glow,
    ///    and every gameplay sprite carries a 1px dark outline.
    /// </summary>
    public static class Pal
    {
        // Darks: sky, panels, outlines, scrims.
        public static readonly Color32 Void = Hex(0x07060F);
        public static readonly Color32 Night = Hex(0x0F0D24);
        public static readonly Color32 Deep = Hex(0x1A1638);
        public static readonly Color32 Dusk = Hex(0x2A2253);
        public static readonly Color32 Haze = Hex(0x3D2F6E);
        public static readonly Color32 Slate = Hex(0x5A4A8A);
        public static readonly Color32 Outline = Hex(0x120A22);

        // Lights: text and highlights.
        public static readonly Color32 Fog = Hex(0x8A7FB8);
        public static readonly Color32 Mist = Hex(0xC4BCE8);
        public static readonly Color32 White = Hex(0xF4F1FF);

        // Neon accents.
        public static readonly Color32 Magenta = Hex(0xFF2BD6);
        public static readonly Color32 Pink = Hex(0xFF6FAE);
        public static readonly Color32 Red = Hex(0xFF3B5C);
        public static readonly Color32 Orange = Hex(0xFF8A3D);
        public static readonly Color32 Yellow = Hex(0xFFE23D);
        public static readonly Color32 Lime = Hex(0xB6FF3D);
        public static readonly Color32 Green = Hex(0x3DFF8A);
        public static readonly Color32 Cyan = Hex(0x29F0FF);
        public static readonly Color32 Blue = Hex(0x2B7BFF);
        public static readonly Color32 Violet = Hex(0x8A3DFF);
        public static readonly Color32 Purple = Hex(0xB04DFF);
        public static readonly Color32 Gold = Hex(0xFFC23D);

        // Fruit shades.
        public static readonly Color32 CherryDark = Hex(0xA8123A);
        public static readonly Color32 GrapeDark = Hex(0x5A1F9E);
        public static readonly Color32 LemonDark = Hex(0xC99A12);
        public static readonly Color32 DragonDark = Hex(0xA3127F);
        public static readonly Color32 GoldDark = Hex(0xB8741A);
        public static readonly Color32 LeafDark = Hex(0x1D8A4A);

        public static Color32 Hex(int rgb, byte a = 255)
        {
            return new Color32((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF), a);
        }

        public static Color32 A(Color32 c, int alpha)
        {
            c.a = (byte)Mathf.Clamp(alpha, 0, 255);
            return c;
        }

        public static Color32 A(Color32 c, float alpha01)
        {
            return A(c, Mathf.RoundToInt(Mathf.Clamp01(alpha01) * 255f));
        }

        public static Color32 Lerp(Color32 a, Color32 b, float t)
        {
            return Color32.Lerp(a, b, Mathf.Clamp01(t));
        }

        public static Color32 Mul(Color32 c, float k)
        {
            return new Color32(
                (byte)Mathf.Clamp(c.r * k, 0f, 255f),
                (byte)Mathf.Clamp(c.g * k, 0f, 255f),
                (byte)Mathf.Clamp(c.b * k, 0f, 255f),
                c.a);
        }

        public static Color32 Bright(Color32 c, float t)
        {
            return Lerp(c, White, t);
        }

        /// <summary>Three-stop gradient used by the snake body: head color to mid to tail.</summary>
        public static Color32 Gradient3(Color32 a, Color32 b, Color32 c, float t)
        {
            t = Mathf.Clamp01(t);
            return t < 0.5f ? Lerp(a, b, t * 2f) : Lerp(b, c, (t - 0.5f) * 2f);
        }
    }
}
