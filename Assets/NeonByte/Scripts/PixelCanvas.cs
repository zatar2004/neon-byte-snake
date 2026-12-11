using System;
using UnityEngine;

namespace NeonByte
{
    /// <summary>
    /// CPU-side pixel framebuffer (rows stored top-down) plus a half-resolution glow buffer.
    /// Everything in the game is drawn here, then uploaded once per frame as two textures.
    /// </summary>
    public sealed class PixelCanvas
    {
        public readonly int W, H;
        public readonly Color32[] Px;

        public readonly int GW, GH;
        public readonly Color32[] GlowPx;
        public float GlowGain = 3.2f;

        readonly float[] gr, gg, gb, tr, tg, tb;

        /// <summary>Offset applied to every draw call (screen shake, world offset).</summary>
        public int OX, OY;

        int cx0, cy0, cx1, cy1;
        Texture2D tex, glowTex;
        Color32[] rowScratch;

        static readonly int[] Bayer4 = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

        public Texture2D Texture => tex;
        public Texture2D GlowTexture => glowTex;

        public PixelCanvas(int w, int h)
        {
            W = w;
            H = h;
            Px = new Color32[w * h];
            GW = w / 2;
            GH = h / 2;
            int gn = GW * GH;
            gr = new float[gn]; gg = new float[gn]; gb = new float[gn];
            tr = new float[gn]; tg = new float[gn]; tb = new float[gn];
            GlowPx = new Color32[gn];
            ResetClip();
        }

        // ------------------------------------------------------------------ clip / clear

        public void ResetClip()
        {
            cx0 = 0; cy0 = 0; cx1 = W; cy1 = H;
        }

        public void SetClip(int x, int y, int w, int h)
        {
            cx0 = Mathf.Max(0, x); cy0 = Mathf.Max(0, y);
            cx1 = Mathf.Min(W, x + w); cy1 = Mathf.Min(H, y + h);
        }

        public void Clear(Color32 c)
        {
            c.a = 255;
            for (int i = 0; i < Px.Length; i++) Px[i] = c;
            ClearGlow();
        }

        public void ClearGlow()
        {
            Array.Clear(gr, 0, gr.Length);
            Array.Clear(gg, 0, gg.Length);
            Array.Clear(gb, 0, gb.Length);
        }

        public void CopyFrom(Color32[] src)
        {
            Array.Copy(src, Px, Px.Length);
        }

        // ------------------------------------------------------------------ pixels

        public void Set(int x, int y, Color32 c)
        {
            x += OX; y += OY;
            if (x < cx0 || y < cy0 || x >= cx1 || y >= cy1) return;
            c.a = 255;
            Px[y * W + x] = c;
        }

        public void Blend(int x, int y, Color32 c)
        {
            Blend(x, y, c, c.a);
        }

        public void Blend(int x, int y, Color32 c, int a)
        {
            if (a <= 0) return;
            x += OX; y += OY;
            if (x < cx0 || y < cy0 || x >= cx1 || y >= cy1) return;
            int i = y * W + x;
            if (a >= 255)
            {
                c.a = 255;
                Px[i] = c;
                return;
            }
            Color32 d = Px[i];
            int a256 = a + (a >> 7), ia = 256 - a256;
            Px[i] = new Color32(
                (byte)((c.r * a256 + d.r * ia) >> 8),
                (byte)((c.g * a256 + d.g * ia) >> 8),
                (byte)((c.b * a256 + d.b * ia) >> 8),
                255);
        }

        public void Add(int x, int y, Color32 c, float k)
        {
            if (k <= 0f) return;
            x += OX; y += OY;
            if (x < cx0 || y < cy0 || x >= cx1 || y >= cy1) return;
            int i = y * W + x;
            Color32 d = Px[i];
            Px[i] = new Color32(
                (byte)Mathf.Min(255, d.r + (int)(c.r * k)),
                (byte)Mathf.Min(255, d.g + (int)(c.g * k)),
                (byte)Mathf.Min(255, d.b + (int)(c.b * k)),
                255);
        }

        public Color32 Get(int x, int y)
        {
            if (x < 0 || y < 0 || x >= W || y >= H) return default;
            return Px[y * W + x];
        }

        // ------------------------------------------------------------------ shapes

        public void Fill(int x, int y, int w, int h, Color32 c)
        {
            if (c.a == 0 || w <= 0 || h <= 0) return;
            int x0 = Mathf.Max(cx0, x + OX), y0 = Mathf.Max(cy0, y + OY);
            int x1 = Mathf.Min(cx1, x + OX + w), y1 = Mathf.Min(cy1, y + OY + h);
            if (x0 >= x1 || y0 >= y1) return;
            if (c.a == 255)
            {
                for (int yy = y0; yy < y1; yy++)
                {
                    int row = yy * W;
                    for (int xx = x0; xx < x1; xx++) Px[row + xx] = c;
                }
                return;
            }
            int a256 = c.a + (c.a >> 7), ia = 256 - a256;
            int cr = c.r * a256, cg = c.g * a256, cb = c.b * a256;
            for (int yy = y0; yy < y1; yy++)
            {
                int row = yy * W;
                for (int xx = x0; xx < x1; xx++)
                {
                    Color32 d = Px[row + xx];
                    Px[row + xx] = new Color32(
                        (byte)((cr + d.r * ia) >> 8),
                        (byte)((cg + d.g * ia) >> 8),
                        (byte)((cb + d.b * ia) >> 8),
                        255);
                }
            }
        }

        /// <summary>Ordered-dither fill: level 0 draws nothing, 16 fills solid.</summary>
        public void Dither(int x, int y, int w, int h, Color32 c, int level)
        {
            if (level <= 0) return;
            if (level >= 16) { Fill(x, y, w, h, c); return; }
            for (int yy = y; yy < y + h; yy++)
                for (int xx = x; xx < x + w; xx++)
                    if (Bayer4[((xx + OX) & 3) + (((yy + OY) & 3) << 2)] < level) Blend(xx, yy, c);
        }

        public void Darken(int x, int y, int w, int h, float k)
        {
            int x0 = Mathf.Max(cx0, x + OX), y0 = Mathf.Max(cy0, y + OY);
            int x1 = Mathf.Min(cx1, x + OX + w), y1 = Mathf.Min(cy1, y + OY + h);
            int kk = Mathf.Clamp(Mathf.RoundToInt(k * 256f), 0, 256);
            for (int yy = y0; yy < y1; yy++)
            {
                int row = yy * W;
                for (int xx = x0; xx < x1; xx++)
                {
                    Color32 d = Px[row + xx];
                    Px[row + xx] = new Color32((byte)((d.r * kk) >> 8), (byte)((d.g * kk) >> 8), (byte)((d.b * kk) >> 8), 255);
                }
            }
        }

        public void Rect(int x, int y, int w, int h, Color32 c)
        {
            if (w <= 0 || h <= 0) return;
            Fill(x, y, w, 1, c);
            Fill(x, y + h - 1, w, 1, c);
            Fill(x, y + 1, 1, h - 2, c);
            Fill(x + w - 1, y + 1, 1, h - 2, c);
        }

        public void HLine(int x0, int x1, int y, Color32 c)
        {
            if (x1 < x0) { int t = x0; x0 = x1; x1 = t; }
            Fill(x0, y, x1 - x0 + 1, 1, c);
        }

        public void VLine(int x, int y0, int y1, Color32 c)
        {
            if (y1 < y0) { int t = y0; y0 = y1; y1 = t; }
            Fill(x, y0, 1, y1 - y0 + 1, c);
        }

        public void Line(int x0, int y0, int x1, int y1, Color32 c)
        {
            int dx = Mathf.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
            int dy = -Mathf.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
            int err = dx + dy;
            int guard = 0;
            while (guard++ < 4096)
            {
                Blend(x0, y0, c);
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x0 += sx; }
                if (e2 <= dx) { err += dx; y0 += sy; }
            }
        }

        /// <summary>Filled disc; a pixel is inside when its center lies within radius r of (cx, cy).</summary>
        public void Disc(float cx, float cy, float r, Color32 c)
        {
            if (r <= 0f || c.a == 0) return;
            float r2 = r * r;
            int ymin = Mathf.CeilToInt(cy - r - 0.5f), ymax = Mathf.FloorToInt(cy + r - 0.5f);
            bool opaque = c.a == 255;
            for (int y = ymin; y <= ymax; y++)
            {
                float dy = y + 0.5f - cy;
                float h2 = r2 - dy * dy;
                if (h2 < 0f) continue;
                float half = Mathf.Sqrt(h2);
                // Pixel x is inside when |x + 0.5 - cx| <= half.
                int x0 = Mathf.CeilToInt(cx - half - 0.5f), x1 = Mathf.FloorToInt(cx + half - 0.5f);
                if (x1 < x0) continue;
                if (opaque) Span(x0, x1, y, c);
                else for (int x = x0; x <= x1; x++) Blend(x, y, c);
            }
        }

        /// <summary>Opaque horizontal run from x0 to x1 inclusive.</summary>
        public void Span(int x0, int x1, int y, Color32 c)
        {
            y += OY;
            if (y < cy0 || y >= cy1) return;
            x0 += OX;
            x1 += OX;
            if (x0 < cx0) x0 = cx0;
            if (x1 >= cx1) x1 = cx1 - 1;
            if (x1 < x0) return;
            c.a = 255;
            int row = y * W;
            for (int x = x0; x <= x1; x++) Px[row + x] = c;
        }

        /// <summary>One-pixel ring of radius r.</summary>
        public void Ring(float cx, float cy, float r, Color32 c)
        {
            int xmin = Mathf.FloorToInt(cx - r - 1), xmax = Mathf.CeilToInt(cx + r + 1);
            int ymin = Mathf.FloorToInt(cy - r - 1), ymax = Mathf.CeilToInt(cy + r + 1);
            for (int y = ymin; y <= ymax; y++)
            {
                for (int x = xmin; x <= xmax; x++)
                {
                    float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (Mathf.Abs(d - r) < 0.5f) Blend(x, y, c);
                }
            }
        }

        // ------------------------------------------------------------------ glow (half resolution)

        public void Glow(float x, float y, Color32 c, float k)
        {
            if (k <= 0f) return;
            int gx = (int)((x + OX) * 0.5f), gy = (int)((y + OY) * 0.5f);
            if (gx < 0 || gy < 0 || gx >= GW || gy >= GH) return;
            int i = gy * GW + gx;
            float s = k / 255f;
            gr[i] += c.r * s;
            gg[i] += c.g * s;
            gb[i] += c.b * s;
        }

        /// <summary>Scales the accumulated glow (used when a scrim or fade darkens the scene).</summary>
        public void ScaleGlow(float k)
        {
            k = Mathf.Max(0f, k);
            for (int i = 0; i < gr.Length; i++)
            {
                gr[i] *= k;
                gg[i] *= k;
                gb[i] *= k;
            }
        }

        /// <summary>Scales the accumulated glow inside a canvas-space rectangle.</summary>
        public void ScaleGlowRect(int x, int y, int w, int h, float k)
        {
            k = Mathf.Max(0f, k);
            int gx0 = Mathf.Clamp((x + OX) / 2, 0, GW), gy0 = Mathf.Clamp((y + OY) / 2, 0, GH);
            int gx1 = Mathf.Clamp((x + OX + w + 1) / 2, 0, GW), gy1 = Mathf.Clamp((y + OY + h + 1) / 2, 0, GH);
            for (int gy = gy0; gy < gy1; gy++)
            {
                int row = gy * GW;
                for (int gx = gx0; gx < gx1; gx++)
                {
                    gr[row + gx] *= k;
                    gg[row + gx] *= k;
                    gb[row + gx] *= k;
                }
            }
        }

        public void GlowRect(int x, int y, int w, int h, Color32 c, float k)
        {
            for (int yy = y; yy < y + h; yy += 2)
                for (int xx = x; xx < x + w; xx += 2)
                    Glow(xx, yy, c, k);
        }

        public void GlowDisc(float cx, float cy, float r, Color32 c, float k)
        {
            for (float yy = -r; yy <= r; yy += 2f)
                for (float xx = -r; xx <= r; xx += 2f)
                    if (xx * xx + yy * yy <= r * r) Glow(cx + xx, cy + yy, c, k);
        }

        /// <summary>Blurs the glow accumulation and converts it into GlowPx (top-down rows).</summary>
        public void BlurGlow(int radius = 2, int passes = 2)
        {
            PrepareBlurIndices(radius);
            for (int p = 0; p < passes; p++)
            {
                BoxH3(radius);   // g* -> t*
                BoxV3(radius);   // t* -> g*
            }
            float gain = GlowGain * 255f;
            for (int i = 0; i < GlowPx.Length; i++)
            {
                float r = gr[i] * gain, g = gg[i] * gain, b = gb[i] * gain;
                GlowPx[i] = new Color32(
                    r >= 255f ? (byte)255 : (byte)r,
                    g >= 255f ? (byte)255 : (byte)g,
                    b >= 255f ? (byte)255 : (byte)b,
                    255);
            }
        }

        int blurRadius = -1;
        int[] addH, subH, addV, subV;
        float[] colR, colG, colB;

        void PrepareBlurIndices(int r)
        {
            if (blurRadius == r) return;
            blurRadius = r;
            addH = new int[GW]; subH = new int[GW];
            for (int x = 0; x < GW; x++) { addH[x] = Mathf.Min(x + r + 1, GW - 1); subH[x] = Mathf.Max(x - r, 0); }
            addV = new int[GH]; subV = new int[GH];
            for (int y = 0; y < GH; y++) { addV[y] = Mathf.Min(y + r + 1, GH - 1) * GW; subV[y] = Mathf.Max(y - r, 0) * GW; }
            colR = new float[GW]; colG = new float[GW]; colB = new float[GW];
        }

        // Horizontal running-sum box blur of all three channels: g* -> t*.
        void BoxH3(int r)
        {
            float inv = 1f / (2 * r + 1);
            int last = GW - 1;
            for (int y = 0; y < GH; y++)
            {
                int row = y * GW;
                float ar = 0f, ag = 0f, ab = 0f;
                for (int i = -r; i <= r; i++)
                {
                    int k = row + (i < 0 ? 0 : i > last ? last : i);
                    ar += gr[k]; ag += gg[k]; ab += gb[k];
                }
                for (int x = 0; x < GW; x++)
                {
                    int o = row + x;
                    tr[o] = ar * inv; tg[o] = ag * inv; tb[o] = ab * inv;
                    int ka = row + addH[x], ks = row + subH[x];
                    ar += gr[ka] - gr[ks];
                    ag += gg[ka] - gg[ks];
                    ab += gb[ka] - gb[ks];
                }
            }
        }

        // Vertical running-sum box blur, row-major with per-column accumulators: t* -> g*.
        void BoxV3(int r)
        {
            float inv = 1f / (2 * r + 1);
            int last = GH - 1;
            for (int x = 0; x < GW; x++) { colR[x] = 0f; colG[x] = 0f; colB[x] = 0f; }
            for (int i = -r; i <= r; i++)
            {
                int row = (i < 0 ? 0 : i > last ? last : i) * GW;
                for (int x = 0; x < GW; x++) { colR[x] += tr[row + x]; colG[x] += tg[row + x]; colB[x] += tb[row + x]; }
            }
            for (int y = 0; y < GH; y++)
            {
                int row = y * GW, ra = addV[y], rs = subV[y];
                for (int x = 0; x < GW; x++)
                {
                    gr[row + x] = colR[x] * inv; gg[row + x] = colG[x] * inv; gb[row + x] = colB[x] * inv;
                    colR[x] += tr[ra + x] - tr[rs + x];
                    colG[x] += tg[ra + x] - tg[rs + x];
                    colB[x] += tb[ra + x] - tb[rs + x];
                }
            }
        }

        // ------------------------------------------------------------------ effects

        /// <summary>Shifts a band of rows sideways (pixel-perfect glitch).</summary>
        public void ShiftRows(int y, int h, int dx)
        {
            if (dx == 0) return;
            int y0 = Mathf.Max(0, y), y1 = Mathf.Min(H, y + h);
            if (rowScratch == null) rowScratch = new Color32[W];
            var tmp = rowScratch;
            for (int yy = y0; yy < y1; yy++)
            {
                int row = yy * W;
                Array.Copy(Px, row, tmp, 0, W);
                for (int x = 0; x < W; x++)
                {
                    int sx = x - dx;
                    if (sx < 0) sx = 0; else if (sx >= W) sx = W - 1;
                    Px[row + x] = tmp[sx];
                }
            }
        }

        // ------------------------------------------------------------------ GPU upload

        public void Upload()
        {
            if (tex == null)
            {
                tex = new Texture2D(W, H, TextureFormat.RGBA32, false, false)
                {
                    name = "NeonByteCanvas",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                glowTex = new Texture2D(GW, GH, TextureFormat.RGBA32, false, false)
                {
                    name = "NeonByteGlow",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
            }
            tex.SetPixelData(Px, 0);
            tex.Apply(false, false);
            glowTex.SetPixelData(GlowPx, 0);
            glowTex.Apply(false, false);
        }

        public void ReleaseTextures()
        {
            if (tex != null) UnityEngine.Object.Destroy(tex);
            if (glowTex != null) UnityEngine.Object.Destroy(glowTex);
            tex = null;
            glowTex = null;
        }

        /// <summary>
        /// Builds a preview image (top-down rows) at an integer scale with the glow composited in,
        /// matching what the CRT shader shows minus scanlines. Used by snapshot tooling.
        /// </summary>
        public Color32[] ComposePreview(int scale, float glowStrength)
        {
            int ow = W * scale, oh = H * scale;
            var outPx = new Color32[ow * oh];
            for (int y = 0; y < oh; y++)
            {
                int sy = y / scale;
                float gyf = (y + 0.5f) / (2f * scale) - 0.5f;
                int gy0 = Mathf.Clamp(Mathf.FloorToInt(gyf), 0, GH - 1), gy1 = Mathf.Min(gy0 + 1, GH - 1);
                float fy = Mathf.Clamp01(gyf - gy0);
                for (int x = 0; x < ow; x++)
                {
                    int sx = x / scale;
                    Color32 b = Px[sy * W + sx];
                    float gxf = (x + 0.5f) / (2f * scale) - 0.5f;
                    int gx0 = Mathf.Clamp(Mathf.FloorToInt(gxf), 0, GW - 1), gx1 = Mathf.Min(gx0 + 1, GW - 1);
                    float fx = Mathf.Clamp01(gxf - gx0);
                    Color32 g00 = GlowPx[gy0 * GW + gx0], g10 = GlowPx[gy0 * GW + gx1];
                    Color32 g01 = GlowPx[gy1 * GW + gx0], g11 = GlowPx[gy1 * GW + gx1];
                    float grr = Mathf.Lerp(Mathf.Lerp(g00.r, g10.r, fx), Mathf.Lerp(g01.r, g11.r, fx), fy);
                    float ggg = Mathf.Lerp(Mathf.Lerp(g00.g, g10.g, fx), Mathf.Lerp(g01.g, g11.g, fx), fy);
                    float gbb = Mathf.Lerp(Mathf.Lerp(g00.b, g10.b, fx), Mathf.Lerp(g01.b, g11.b, fx), fy);
                    outPx[y * ow + x] = new Color32(
                        (byte)Mathf.Min(255f, b.r + grr * glowStrength),
                        (byte)Mathf.Min(255f, b.g + ggg * glowStrength),
                        (byte)Mathf.Min(255f, b.b + gbb * glowStrength),
                        255);
                }
            }
            return outPx;
        }
    }
}
