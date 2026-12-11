using System.Collections.Generic;
using UnityEngine;

namespace NeonByte
{
    /// <summary>A small pixel image (rows stored top-down). Transparent pixels have alpha 0.</summary>
    public sealed class PixelSprite
    {
        public readonly int W, H;
        public readonly Color32[] Px;

        public PixelSprite(int w, int h)
        {
            W = w;
            H = h;
            Px = new Color32[w * h];
        }

        public void Draw(PixelCanvas c, int x, int y, int alpha = 255, bool flipX = false)
        {
            for (int j = 0; j < H; j++)
            {
                for (int i = 0; i < W; i++)
                {
                    Color32 p = Px[j * W + (flipX ? W - 1 - i : i)];
                    if (p.a == 0) continue;
                    c.Blend(x + i, y + j, p, p.a * alpha / 255);
                }
            }
        }

        /// <summary>Draws every opaque pixel in one color (hit flashes, glitch ghosts, shadows).</summary>
        public void DrawSilhouette(PixelCanvas c, int x, int y, Color32 color, bool flipX = false)
        {
            for (int j = 0; j < H; j++)
            {
                for (int i = 0; i < W; i++)
                {
                    Color32 p = Px[j * W + (flipX ? W - 1 - i : i)];
                    if (p.a == 0) continue;
                    c.Blend(x + i, y + j, color);
                }
            }
        }

        /// <summary>Draws the sprite with its colors pushed toward a tint (0 = original, 1 = solid tint).</summary>
        public void DrawTinted(PixelCanvas c, int x, int y, Color32 tint, float amount)
        {
            for (int j = 0; j < H; j++)
            {
                for (int i = 0; i < W; i++)
                {
                    Color32 p = Px[j * W + i];
                    if (p.a == 0) continue;
                    Color32 q = Pal.Lerp(p, tint, amount);
                    q.a = p.a;
                    c.Blend(x + i, y + j, q);
                }
            }
        }

        /// <summary>Integer-scaled draw (used for big icons in menus).</summary>
        public void DrawScaled(PixelCanvas c, int x, int y, int scale)
        {
            for (int j = 0; j < H; j++)
                for (int i = 0; i < W; i++)
                {
                    Color32 p = Px[j * W + i];
                    if (p.a == 0) continue;
                    c.Fill(x + i * scale, y + j * scale, scale, scale, p);
                }
        }
    }

    /// <summary>Builds pixel sprites from shaded ellipses and hand-placed pixels, then outlines them.</summary>
    public sealed class SpriteBuilder
    {
        readonly int w, h;
        readonly Color32[] px;
        readonly bool[] solid;

        public SpriteBuilder(int w, int h)
        {
            this.w = w;
            this.h = h;
            px = new Color32[w * h];
            solid = new bool[w * h];
        }

        /// <summary>A shaded ellipse lit from the top-left: four tones (highlight, mid, shade, dark rim).</summary>
        public SpriteBuilder Ball(float cx, float cy, float rx, float ry, Color32 hi, Color32 mid, Color32 lo, Color32 dark)
        {
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float nx = (x + 0.5f - cx) / rx, ny = (y + 0.5f - cy) / ry;
                    float d2 = nx * nx + ny * ny;
                    if (d2 > 1f) continue;
                    float nz = Mathf.Sqrt(1f - d2);
                    float l = -0.45f * nx - 0.55f * ny + 0.70f * nz;
                    Color32 col = l > 0.80f ? hi : l > 0.42f ? mid : l > 0.08f ? lo : dark;
                    Put(x, y, col);
                }
            }
            return this;
        }

        public SpriteBuilder P(int x, int y, Color32 c)
        {
            Put(x, y, c);
            return this;
        }

        public SpriteBuilder Pixels(Color32 c, params int[] xy)
        {
            for (int i = 0; i + 1 < xy.Length; i += 2) Put(xy[i], xy[i + 1], c);
            return this;
        }

        public SpriteBuilder Clear(int x, int y)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return this;
            px[y * w + x] = default;
            solid[y * w + x] = false;
            return this;
        }

        /// <summary>Adds a 1px outline (4-neighbourhood) around everything drawn so far.</summary>
        public SpriteBuilder Outline(Color32 c)
        {
            var add = new List<int>();
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (solid[y * w + x]) continue;
                    if (IsSolid(x - 1, y) || IsSolid(x + 1, y) || IsSolid(x, y - 1) || IsSolid(x, y + 1)) add.Add(y * w + x);
                }
            }
            foreach (int i in add)
            {
                px[i] = c;
                solid[i] = true;
            }
            return this;
        }

        public PixelSprite Build()
        {
            var s = new PixelSprite(w, h);
            System.Array.Copy(px, s.Px, px.Length);
            return s;
        }

        bool IsSolid(int x, int y)
        {
            return x >= 0 && y >= 0 && x < w && y < h && solid[y * w + x];
        }

        void Put(int x, int y, Color32 c)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return;
            c.a = 255;
            px[y * w + x] = c;
            solid[y * w + x] = true;
        }

        /// <summary>Parses rows of characters through a legend ('.' and ' ' are transparent).</summary>
        public static PixelSprite FromRows(string[] rows, Dictionary<char, Color32> legend)
        {
            int hh = rows.Length, ww = rows[0].Length;
            var s = new PixelSprite(ww, hh);
            for (int y = 0; y < hh; y++)
            {
                for (int x = 0; x < ww && x < rows[y].Length; x++)
                {
                    char ch = rows[y][x];
                    if (ch == '.' || ch == ' ') continue;
                    if (legend.TryGetValue(ch, out var col))
                    {
                        col.a = 255;
                        s.Px[y * ww + x] = col;
                    }
                }
            }
            return s;
        }
    }

    /// <summary>All game sprites, built once from the palette.</summary>
    public static class Art
    {
        public const int FruitSize = 12;

        public static readonly PixelSprite Cherry;
        public static readonly PixelSprite Grape;
        public static readonly PixelSprite Lemon;
        public static readonly PixelSprite Dragon;
        public static readonly PixelSprite Golden;
        public static readonly PixelSprite Blueberry;
        public static readonly PixelSprite Virus;
        public static readonly PixelSprite Car;
        public static readonly PixelSprite Heart;

        static Art()
        {
            Color32 o = Pal.Outline;

            // Cherry: two glossy berries hanging from a forked stem with a leaf.
            Cherry = new SpriteBuilder(12, 12)
                .Pixels(Pal.Green, 7, 1, 8, 1, 6, 2, 8, 2, 5, 3, 8, 3, 4, 4, 8, 4)
                .Pixels(Pal.Lime, 9, 0, 10, 0, 9, 1)
                .Pixels(Pal.LeafDark, 10, 1, 11, 0)
                .Ball(8.3f, 7.6f, 2.75f, 2.75f, Pal.Pink, Pal.Red, Pal.CherryDark, Pal.Mul(Pal.CherryDark, 0.65f))
                .Ball(3.9f, 8.3f, 2.75f, 2.75f, Pal.Pink, Pal.Red, Pal.CherryDark, Pal.Mul(Pal.CherryDark, 0.65f))
                .P(2, 7, Pal.White).P(7, 6, Pal.White)
                .Outline(o)
                .Build();

            // Grapes: a bunch of six small balls under a stem.
            var gb = new SpriteBuilder(12, 12)
                .Pixels(Pal.Green, 6, 1, 6, 2)
                .Pixels(Pal.Lime, 7, 1, 8, 1)
                .Pixels(Pal.LeafDark, 8, 2);
            Color32 gHi = Pal.Lerp(Pal.Purple, Pal.Mist, 0.55f), gMid = Pal.Purple, gLo = Pal.GrapeDark, gDk = Pal.Mul(Pal.GrapeDark, 0.65f);
            gb.Ball(3.8f, 4.9f, 1.9f, 1.9f, gHi, gMid, gLo, gDk)
              .Ball(6.2f, 4.6f, 1.9f, 1.9f, gHi, gMid, gLo, gDk)
              .Ball(8.6f, 4.9f, 1.9f, 1.9f, gHi, gMid, gLo, gDk)
              .Ball(5.0f, 7.1f, 1.9f, 1.9f, gHi, gMid, gLo, gDk)
              .Ball(7.4f, 7.1f, 1.9f, 1.9f, gHi, gMid, gLo, gDk)
              .Ball(6.2f, 9.3f, 1.9f, 1.9f, gHi, gMid, gLo, gDk);
            Grape = gb.Outline(o).Build();

            // Lemon: a pointed oval with a leaf.
            Lemon = new SpriteBuilder(12, 12)
                .Ball(6.0f, 6.9f, 4.4f, 3.5f, Pal.Bright(Pal.Yellow, 0.55f), Pal.Yellow, Pal.LemonDark, Pal.Mul(Pal.LemonDark, 0.7f))
                .P(1, 7, Pal.LemonDark).P(10, 6, Pal.Yellow)
                .Pixels(Pal.Green, 6, 2, 7, 2, 7, 1)
                .Pixels(Pal.LeafDark, 8, 1)
                .P(4, 5, Pal.White)
                .Outline(o)
                .Build();

            // Dragon fruit: magenta body with green scale tips.
            Dragon = new SpriteBuilder(12, 12)
                .Ball(6.0f, 6.8f, 3.9f, 4.3f, Pal.Pink, Pal.Magenta, Pal.DragonDark, Pal.Mul(Pal.DragonDark, 0.65f))
                .Pixels(Pal.Green, 6, 1, 5, 2, 7, 2, 2, 4, 9, 5, 2, 8, 9, 9)
                .Pixels(Pal.Lime, 4, 5, 7, 7, 5, 9)
                .P(4, 4, Pal.White)
                .Outline(o)
                .Build();

            // Golden apple: big, glossy, rare.
            Golden = new SpriteBuilder(12, 12)
                .Ball(6.0f, 7.1f, 4.4f, 4.0f, Pal.Bright(Pal.Yellow, 0.45f), Pal.Gold, Pal.GoldDark, Pal.Mul(Pal.GoldDark, 0.65f))
                .Clear(6, 3)
                .Pixels(Pal.Mul(Pal.GoldDark, 0.6f), 6, 2, 6, 1)
                .Pixels(Pal.Green, 7, 1, 8, 1, 8, 2)
                .Pixels(Pal.White, 3, 5, 4, 4)
                .Outline(o)
                .Build();

            // Blueberry: a small, quick berry with a crown on top.
            Blueberry = new SpriteBuilder(12, 12)
                .Ball(6.0f, 6.8f, 3.4f, 3.4f, Pal.Lerp(Pal.Cyan, Pal.White, 0.3f), Pal.Blue, Pal.Mul(Pal.Blue, 0.6f), Pal.Mul(Pal.Violet, 0.45f))
                .Pixels(Pal.Mul(Pal.Violet, 0.5f), 5, 3, 7, 3)
                .Pixels(Pal.Mist, 6, 3)
                .P(4, 5, Pal.White)
                .Outline(o)
                .Build();

            // Virus: a dark spiky orb with toxic green eyes. A hazard, not food.
            var vb = new SpriteBuilder(12, 12)
                .Ball(6.0f, 6.0f, 3.5f, 3.5f, Pal.Slate, Pal.Haze, Pal.Dusk, Pal.Night)
                .Pixels(Pal.Green, 6, 1, 6, 10, 1, 6, 10, 6, 2, 2, 9, 2, 2, 9, 9, 9)
                .Pixels(Pal.Lime, 4, 5, 7, 5)
                .Pixels(Pal.Green, 5, 7, 6, 7);
            Virus = vb.Outline(o).Build();

            Car = SpriteBuilder.FromRows(new[]
            {
                "...ooo...",
                "..occco..",
                "osssssssy",
                "rsssssssO",
                ".oo...oo.",
            }, new Dictionary<char, Color32>
            {
                { 'o', Pal.Outline }, { 'c', Pal.Cyan }, { 's', Pal.Slate }, { 'y', Pal.Yellow }, { 'r', Pal.Red }, { 'O', Pal.Outline }
            });

            Heart = SpriteBuilder.FromRows(new[]
            {
                ".mm.mm.",
                "mmmmmmm",
                "mmmmmmm",
                ".mmmmm.",
                "..mmm..",
                "...m...",
            }, new Dictionary<char, Color32> { { 'm', Pal.Magenta } });
        }

        public static PixelSprite Fruit(FruitKind k)
        {
            switch (k)
            {
                case FruitKind.Cherry: return Cherry;
                case FruitKind.Grape: return Grape;
                case FruitKind.Lemon: return Lemon;
                case FruitKind.Dragon: return Dragon;
                case FruitKind.Blueberry: return Blueberry;
                case FruitKind.Virus: return Virus;
                default: return Golden;
            }
        }

        public static Color32 FruitColor(FruitKind k)
        {
            switch (k)
            {
                case FruitKind.Cherry: return Pal.Red;
                case FruitKind.Grape: return Pal.Purple;
                case FruitKind.Lemon: return Pal.Yellow;
                case FruitKind.Dragon: return Pal.Magenta;
                case FruitKind.Blueberry: return Pal.Blue;
                case FruitKind.Virus: return Pal.Green;
                default: return Pal.Gold;
            }
        }

        public static Color32 FruitAccent(FruitKind k)
        {
            switch (k)
            {
                case FruitKind.Cherry: return Pal.Pink;
                case FruitKind.Grape: return Pal.Violet;
                case FruitKind.Lemon: return Pal.Lime;
                case FruitKind.Dragon: return Pal.Green;
                case FruitKind.Blueberry: return Pal.Cyan;
                case FruitKind.Virus: return Pal.Lime;
                default: return Pal.Yellow;
            }
        }
    }
}
