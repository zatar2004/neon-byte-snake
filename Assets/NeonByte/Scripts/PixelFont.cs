using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonByte
{
    /// <summary>Hand-made 5x7 bitmap font. Letters are trimmed to their ink width; digits stay monospaced.</summary>
    public static class PixelFont
    {
        public const int GlyphH = 7;

        struct Glyph
        {
            public byte[] Rows;   // bit 4 = leftmost column
            public int Left;      // first inked column
            public int Width;     // inked width
        }

        static readonly Dictionary<char, Glyph> Glyphs = new Dictionary<char, Glyph>();

        static PixelFont()
        {
            Def('A', ".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#");
            Def('B', "####.", "#...#", "#...#", "####.", "#...#", "#...#", "####.");
            Def('C', ".###.", "#...#", "#....", "#....", "#....", "#...#", ".###.");
            Def('D', "####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####.");
            Def('E', "#####", "#....", "#....", "####.", "#....", "#....", "#####");
            Def('F', "#####", "#....", "#....", "####.", "#....", "#....", "#....");
            Def('G', ".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".####");
            Def('H', "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#");
            Def('I', "###", ".#.", ".#.", ".#.", ".#.", ".#.", "###");
            Def('J', "..###", "...#.", "...#.", "...#.", "...#.", "#..#.", ".##..");
            Def('K', "#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#");
            Def('L', "#....", "#....", "#....", "#....", "#....", "#....", "#####");
            Def('M', "#...#", "##.##", "#.#.#", "#.#.#", "#...#", "#...#", "#...#");
            Def('N', "#...#", "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#");
            Def('O', ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###.");
            Def('P', "####.", "#...#", "#...#", "####.", "#....", "#....", "#....");
            Def('Q', ".###.", "#...#", "#...#", "#...#", "#.#.#", "#..#.", ".##.#");
            Def('R', "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#");
            Def('S', ".####", "#....", "#....", ".###.", "....#", "....#", "####.");
            Def('T', "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#..");
            Def('U', "#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###.");
            Def('V', "#...#", "#...#", "#...#", "#...#", "#...#", ".#.#.", "..#..");
            Def('W', "#...#", "#...#", "#...#", "#.#.#", "#.#.#", "#.#.#", ".#.#.");
            Def('X', "#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#");
            Def('Y', "#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#..");
            Def('Z', "#####", "....#", "...#.", "..#..", ".#...", "#....", "#####");

            DefFixed('0', ".###.", "#...#", "#..##", "#.#.#", "##..#", "#...#", ".###.");
            DefFixed('1', "..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###.");
            DefFixed('2', ".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####");
            DefFixed('3', "#####", "...#.", "..#..", "...#.", "....#", "#...#", ".###.");
            DefFixed('4', "...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#.");
            DefFixed('5', "#####", "#....", "####.", "....#", "....#", "#...#", ".###.");
            DefFixed('6', "..##.", ".#...", "#....", "####.", "#...#", "#...#", ".###.");
            DefFixed('7', "#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#...");
            DefFixed('8', ".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###.");
            DefFixed('9', ".###.", "#...#", "#...#", ".####", "....#", "...#.", ".##..");

            Def('.', ".", ".", ".", ".", ".", ".", "#");
            Def(',', "..", "..", "..", "..", "..", ".#", "#.");
            Def('!', "#", "#", "#", "#", "#", ".", "#");
            Def('?', ".###.", "#...#", "....#", "...#.", "..#..", ".....", "..#..");
            Def(':', ".", "#", ".", ".", ".", "#", ".");
            Def(';', "..", ".#", "..", "..", "..", ".#", "#.");
            Def('\'', "#", "#", ".", ".", ".", ".", ".");
            Def('"', "#.#", "#.#", "...", "...", "...", "...", "...");
            Def('-', "....", "....", "....", "####", "....", "....", "....");
            Def('+', ".....", "..#..", "..#..", "#####", "..#..", "..#..", ".....");
            Def('/', "....#", "...#.", "...#.", "..#..", ".#...", ".#...", "#....");
            Def('(', "..#", ".#.", "#..", "#..", "#..", ".#.", "..#");
            Def(')', "#..", ".#.", "..#", "..#", "..#", ".#.", "#..");
            Def('[', "###", "#..", "#..", "#..", "#..", "#..", "###");
            Def(']', "###", "..#", "..#", "..#", "..#", "..#", "###");
            Def('<', "...#", "..#.", ".#..", "#...", ".#..", "..#.", "...#");
            Def('>', "#...", ".#..", "..#.", "...#", "..#.", ".#..", "#...");
            Def('=', "....", "....", "####", "....", "####", "....", "....");
            Def('%', "##..#", "##..#", "...#.", "..#..", ".#...", "#..##", "#..##");
            Def('*', ".....", "#.#.#", ".###.", "#####", ".###.", "#.#.#", ".....");
            Def('#', ".#.#.", ".#.#.", "#####", ".#.#.", "#####", ".#.#.", ".#.#.");
            Def('_', "#####", ".....", ".....", ".....", ".....", ".....", ".....");
            Def('&', ".##..", "#..#.", "#.#..", ".#...", "#.#.#", "#..#.", ".##.#");
            Def('|', "#", "#", "#", "#", "#", "#", "#");
            // Arrow glyphs, used in control hints.
            Def('↑', "..#..", ".###.", "#.#.#", "..#..", "..#..", "..#..", "..#..");
            Def('↓', "..#..", "..#..", "..#..", "..#..", "#.#.#", ".###.", "..#..");
            Def('←', ".....", "..#..", ".#...", "#####", ".#...", "..#..", ".....");
            Def('→', ".....", "..#..", "...#.", "#####", "...#.", "..#..", ".....");
            // Small music note.
            Def('♪', "..##", "..#.", "..#.", "..#.", "###.", "###.", ".#..");

            // '_' is drawn on the baseline: flip the definition above (kept for readability).
            var u = Glyphs['_'];
            Array.Reverse(u.Rows);
            Glyphs['_'] = u;

            Glyphs[' '] = new Glyph { Rows = new byte[GlyphH], Left = 0, Width = 3 };
        }

        static void Def(char ch, params string[] rows) { Add(ch, rows, false); }
        static void DefFixed(char ch, params string[] rows) { Add(ch, rows, true); }

        static void Add(char ch, string[] rows, bool fixedWidth)
        {
            if (rows.Length != GlyphH) throw new ArgumentException("Glyph '" + ch + "' needs " + GlyphH + " rows");
            int cols = rows[0].Length;
            var bits = new byte[GlyphH];
            int minC = cols, maxC = -1;
            for (int r = 0; r < GlyphH; r++)
            {
                string row = rows[r];
                byte b = 0;
                for (int c = 0; c < row.Length; c++)
                {
                    if (row[c] != '#') continue;
                    int col = c + (5 - cols);           // right-align narrow definitions inside a 5-wide cell
                    if (col < 0 || col > 4) continue;
                    b |= (byte)(1 << (4 - col));
                    minC = Mathf.Min(minC, col);
                    maxC = Mathf.Max(maxC, col);
                }
                bits[r] = b;
            }
            var g = new Glyph { Rows = bits };
            if (fixedWidth || maxC < 0) { g.Left = 0; g.Width = 5; }
            else { g.Left = minC; g.Width = maxC - minC + 1; }
            Glyphs[ch] = g;
        }

        static Glyph Lookup(char ch)
        {
            if (Glyphs.TryGetValue(ch, out var g)) return g;
            char up = char.ToUpperInvariant(ch);
            if (Glyphs.TryGetValue(up, out g)) return g;
            return Glyphs['?'];
        }

        public static int Measure(string s, int scale = 1, int spacing = 1)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            int w = 0;
            for (int i = 0; i < s.Length; i++)
            {
                w += Lookup(s[i]).Width * scale;
                if (i < s.Length - 1) w += spacing * scale;
            }
            return w;
        }

        public static int Height(int scale = 1) { return GlyphH * scale; }

        /// <summary>Draws text with its top-left corner at (x, y). Returns the x after the last glyph.</summary>
        public static int Draw(PixelCanvas c, string s, int x, int y, Color32 color, int scale = 1, int spacing = 1)
        {
            if (string.IsNullOrEmpty(s)) return x;
            int cx = x;
            for (int i = 0; i < s.Length; i++)
            {
                var g = Lookup(s[i]);
                for (int r = 0; r < GlyphH; r++)
                {
                    byte bits = g.Rows[r];
                    if (bits == 0) continue;
                    for (int k = 0; k < g.Width; k++)
                    {
                        int gc = g.Left + k;
                        if ((bits & (1 << (4 - gc))) == 0) continue;
                        if (scale == 1) c.Blend(cx + k, y + r, color);
                        else c.Fill(cx + k * scale, y + r * scale, scale, scale, color);
                    }
                }
                cx += g.Width * scale + spacing * scale;
            }
            return cx - spacing * scale;
        }

        public static void DrawCentered(PixelCanvas c, string s, int centerX, int y, Color32 col, int scale = 1, int spacing = 1)
        {
            Draw(c, s, centerX - Measure(s, scale, spacing) / 2, y, col, scale, spacing);
        }

        public static void DrawRight(PixelCanvas c, string s, int rightX, int y, Color32 col, int scale = 1, int spacing = 1)
        {
            Draw(c, s, rightX - Measure(s, scale, spacing), y, col, scale, spacing);
        }

        public static void DrawShadowed(PixelCanvas c, string s, int x, int y, Color32 col, Color32 shadow, int scale = 1, int spacing = 1)
        {
            Draw(c, s, x + Mathf.Max(1, scale / 2), y + Mathf.Max(1, scale / 2), shadow, scale, spacing);
            Draw(c, s, x, y, col, scale, spacing);
        }

        /// <summary>Text with a 1px outline around every inked block (readable over busy backgrounds).</summary>
        public static void DrawOutlined(PixelCanvas c, string s, int x, int y, Color32 col, Color32 outline, int scale = 1, int spacing = 1)
        {
            ForEachBlock(s, x, y, scale, spacing, (bx, by, row, idx) => c.Fill(bx - 1, by - 1, scale + 2, scale + 2, outline));
            Draw(c, s, x, y, col, scale, spacing);
        }

        public static void DrawOutlinedCentered(PixelCanvas c, string s, int centerX, int y, Color32 col, Color32 outline, int scale = 1, int spacing = 1)
        {
            DrawOutlined(c, s, centerX - Measure(s, scale, spacing) / 2, y, col, outline, scale, spacing);
        }

        /// <summary>
        /// Fancy text: per-row color (gradient), optional outline and a per-canvas-row horizontal shift (glitch).
        /// </summary>
        public static void DrawFancy(PixelCanvas c, string s, int x, int y, int scale, int spacing,
            Func<int, Color32> colorForGlyphRow, Color32 outline, bool drawOutline, Func<int, int> shiftForCanvasRow = null)
        {
            if (drawOutline)
            {
                ForEachBlock(s, x, y, scale, spacing, (bx, by, row, idx) =>
                {
                    int dx = shiftForCanvasRow != null ? shiftForCanvasRow(by) : 0;
                    c.Fill(bx - 1 + dx, by - 1, scale + 2, scale + 2, outline);
                });
            }
            ForEachBlock(s, x, y, scale, spacing, (bx, by, row, idx) =>
            {
                int dx = shiftForCanvasRow != null ? shiftForCanvasRow(by) : 0;
                c.Fill(bx + dx, by, scale, scale, colorForGlyphRow(row));
            });
        }

        static void ForEachBlock(string s, int x, int y, int scale, int spacing, Action<int, int, int, int> visit)
        {
            if (string.IsNullOrEmpty(s)) return;
            int cx = x;
            for (int i = 0; i < s.Length; i++)
            {
                var g = Lookup(s[i]);
                for (int r = 0; r < GlyphH; r++)
                {
                    byte bits = g.Rows[r];
                    if (bits == 0) continue;
                    for (int k = 0; k < g.Width; k++)
                    {
                        int col = g.Left + k;
                        if ((bits & (1 << (4 - col))) == 0) continue;
                        visit(cx + k * scale, y + r * scale, r, i);
                    }
                }
                cx += g.Width * scale + spacing * scale;
            }
        }
    }
}
