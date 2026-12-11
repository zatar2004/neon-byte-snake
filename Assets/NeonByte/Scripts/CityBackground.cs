using System.Collections.Generic;
using UnityEngine;

namespace NeonByte
{
    /// <summary>
    /// The night city behind the playfield: dithered sky with a striped neon sun, three parallax skyline layers,
    /// flickering neon signs, flying cars and rain. Signs and the sun pulse with the music.
    /// </summary>
    public sealed class CityBackground
    {
        const int LayerW = 960;
        const int Horizon = 232;

        readonly int W, H;
        readonly Color32[] sky;
        readonly Layer far, mid, near;
        readonly List<Star> stars = new List<Star>();
        readonly Drop[] drops = new Drop[110];
        readonly System.Random rng;
        float t;
        float carTimer = 2f;
        Car car;

        static readonly string[] SignWords = { "RAMEN", "HOTEL", "BAR", "24/7", "SYNTH", "DATA", "NOODLE", "CLUB", "OPEN", "TECH", "SUSHI", "NEON" };
        static readonly Color32[] NeonColors = { Pal.Magenta, Pal.Cyan, Pal.Yellow, Pal.Pink, Pal.Green, Pal.Orange };

        sealed class Layer
        {
            public Color32[] Px;
            public int Top;
            public float Speed;
            public float Offset;
            public readonly List<Sign> Signs = new List<Sign>();
            public readonly List<Beacon> Beacons = new List<Beacon>();
        }

        struct Sign
        {
            public int X, Y;
            public string Text;
            public bool Vertical;
            public Color32 Color;
            public float Phase;
            public float FlickerRate;
        }

        struct Beacon
        {
            public int X, Y;
            public float Phase;
        }

        struct Star
        {
            public int X, Y;
            public float Phase;
            public bool Twinkle;
        }

        struct Drop
        {
            public float X, Y, Speed;
            public int Len;
        }

        struct Car
        {
            public bool Active;
            public float X, Y, Speed;
            public bool Left;
        }

        public CityBackground(int w, int h, int seed)
        {
            W = w;
            H = h;
            rng = new System.Random(seed);
            sky = new Color32[w * h];
            BuildSky();
            far = BuildLayer(seed + 1, 3.5f, 40, 112, 18, 46, Pal.Dusk, Pal.Haze, 0.16f, false, false);
            mid = BuildLayer(seed + 2, 8f, 62, 150, 28, 64, Pal.Deep, Pal.Dusk, 0.24f, true, true);
            near = BuildLayer(seed + 3, 17f, 14, 44, 36, 90, Pal.Night, Pal.Deep, 0.0f, false, false);
            for (int i = 0; i < drops.Length; i++)
            {
                drops[i] = new Drop
                {
                    X = R() * (W + 60),
                    Y = R() * H,
                    Speed = Mathf.Lerp(200f, 300f, R()),
                    Len = 3 + rng.Next(3)
                };
            }
        }

        float R() { return (float)rng.NextDouble(); }

        // ------------------------------------------------------------------ build

        void BuildSky()
        {
            Color32[] bands = { Pal.Void, Pal.Night, Pal.Deep, Pal.Dusk, Pal.Haze };
            int[] bayer = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
            for (int y = 0; y < H; y++)
            {
                float f = Mathf.Clamp01((float)y / Horizon);
                f = Mathf.Pow(f, 1.6f) * (bands.Length - 1);
                int lo = Mathf.Min(bands.Length - 2, (int)f);
                float frac = f - lo;
                for (int x = 0; x < W; x++)
                {
                    float th = (bayer[(x & 3) + ((y & 3) << 2)] + 0.5f) / 16f;
                    sky[y * W + x] = frac > th ? bands[lo + 1] : bands[lo];
                }
            }
            for (int i = 0; i < 70; i++)
            {
                stars.Add(new Star { X = rng.Next(W), Y = rng.Next(130), Phase = R() * 10f, Twinkle = R() < 0.4f });
            }
            // Striped retro sun sitting on the horizon.
            int cx = 338, cy = 168, r = 50;
            for (int y = cy - r; y <= cy + r; y++)
            {
                if (y < 0 || y >= H) continue;
                int dy = y - cy;
                if (dy > 6)
                {
                    int k = dy - 6;
                    int gap = 1 + k / 10;
                    if (k % 9 < gap) continue;
                }
                float v = (float)(y - (cy - r)) / (2f * r);
                Color32 col = v < 0.45f ? Pal.Lerp(Pal.Yellow, Pal.Orange, v / 0.45f) : Pal.Lerp(Pal.Orange, Pal.Magenta, (v - 0.45f) / 0.55f);
                col = Pal.Mul(col, 0.62f);
                int half = Mathf.FloorToInt(Mathf.Sqrt(r * r - dy * dy));
                for (int x = cx - half; x <= cx + half; x++)
                {
                    if (x < 0 || x >= W) continue;
                    sky[y * W + x] = col;
                }
            }
            // Magenta haze near the street.
            for (int y = Horizon - 50; y < H; y++)
            {
                float k = Mathf.Clamp01((y - (Horizon - 50)) / 80f) * 0.22f;
                for (int x = 0; x < W; x++)
                {
                    Color32 d = sky[y * W + x];
                    sky[y * W + x] = Pal.Lerp(d, Pal.Magenta, k);
                }
            }
        }

        Layer BuildLayer(int seed, float speed, int minH, int maxH, int minW, int maxW, Color32 body, Color32 edge,
            float windowChance, bool signs, bool antennas)
        {
            var r = new System.Random(seed);
            var L = new Layer { Px = new Color32[LayerW * H], Speed = speed, Top = H };
            int x = 0;
            while (x < LayerW)
            {
                int bw = r.Next(minW, maxW + 1);
                int bh = r.Next(minH, maxH + 1);
                int top = (minH < 20 ? H : Horizon + 6) - bh;
                L.Top = Mathf.Min(L.Top, top - 12);
                int bottom = H;
                for (int yy = top; yy < bottom; yy++)
                {
                    for (int xx = x; xx < x + bw && xx < LayerW; xx++)
                    {
                        Color32 col = (xx == x) ? edge : body;
                        if (yy == top) col = edge;
                        L.Px[yy * LayerW + xx] = col;
                    }
                }
                // Stepped roof on some buildings.
                if (r.NextDouble() < 0.35 && bw > 24)
                {
                    int sw = bw / 3, sh = r.Next(4, 10);
                    int sx = x + r.Next(2, bw - sw - 2);
                    for (int yy = top - sh; yy < top; yy++)
                        for (int xx = sx; xx < sx + sw && xx < LayerW; xx++)
                            L.Px[yy * LayerW + xx] = yy == top - sh ? edge : body;
                }
                // Windows.
                if (windowChance > 0f)
                {
                    for (int wy = top + 4; wy < Horizon + 30 && wy < H - 2; wy += 5)
                    {
                        for (int wx = x + 3; wx < x + bw - 3 && wx < LayerW - 1; wx += 4)
                        {
                            if (r.NextDouble() > windowChance) continue;
                            double pick = r.NextDouble();
                            Color32 wc = pick < 0.55 ? Pal.Mul(Pal.Yellow, 0.55f) : pick < 0.8 ? Pal.Mul(Pal.Cyan, 0.5f) : Pal.Mul(Pal.Magenta, 0.5f);
                            if (minH < 50) wc = Pal.Mul(wc, 0.7f);
                            L.Px[wy * LayerW + wx] = wc;
                            if (r.NextDouble() < 0.5 && wx + 1 < LayerW) L.Px[wy * LayerW + wx + 1] = wc;
                        }
                    }
                }
                if (antennas && r.NextDouble() < 0.45)
                {
                    int ax = Mathf.Min(LayerW - 1, x + r.Next(3, Mathf.Max(4, bw - 3)));
                    int ah = r.Next(8, 20);
                    for (int yy = top - ah; yy < top; yy++) L.Px[yy * LayerW + ax] = edge;
                    L.Beacons.Add(new Beacon { X = ax, Y = top - ah - 1, Phase = (float)r.NextDouble() * 6f });
                    L.Top = Mathf.Min(L.Top, top - ah - 4);
                }
                if (signs && r.NextDouble() < 0.55)
                {
                    string word = SignWords[r.Next(SignWords.Length)];
                    bool vertical = r.NextDouble() < 0.55;
                    var s = new Sign
                    {
                        Text = word,
                        Vertical = vertical,
                        Color = NeonColors[r.Next(NeonColors.Length)],
                        Phase = (float)r.NextDouble() * 20f,
                        FlickerRate = 0.3f + (float)r.NextDouble() * 1.4f
                    };
                    if (vertical)
                    {
                        s.X = x + r.Next(2, Mathf.Max(3, bw - 9));
                        s.Y = top + 6;
                    }
                    else
                    {
                        int tw = PixelFont.Measure(word) + 6;
                        s.X = x + Mathf.Max(1, (bw - tw) / 2);
                        s.Y = top - 12;
                        L.Top = Mathf.Min(L.Top, s.Y - 2);
                    }
                    L.Signs.Add(s);
                }
                x += bw + r.Next(0, 6);
            }
            L.Top = Mathf.Clamp(L.Top, 0, H);
            return L;
        }

        // ------------------------------------------------------------------ update / draw

        public void Update(float dt)
        {
            t += dt;
            far.Offset = Wrap(far.Offset + far.Speed * dt);
            mid.Offset = Wrap(mid.Offset + mid.Speed * dt);
            near.Offset = Wrap(near.Offset + near.Speed * dt);
            for (int i = 0; i < drops.Length; i++)
            {
                drops[i].Y += drops[i].Speed * dt;
                drops[i].X -= drops[i].Speed * 0.22f * dt;
                if (drops[i].Y > H + 6)
                {
                    drops[i].Y = -6f - R() * 30f;
                    drops[i].X = R() * (W + 60);
                }
            }
            if (car.Active)
            {
                car.X += (car.Left ? -car.Speed : car.Speed) * dt;
                if (car.X < -30f || car.X > W + 30f) car.Active = false;
            }
            else
            {
                carTimer -= dt;
                if (carTimer <= 0f)
                {
                    carTimer = Mathf.Lerp(5f, 11f, R());
                    car = new Car
                    {
                        Active = true,
                        Left = R() < 0.5f,
                        Y = Mathf.Lerp(46f, 120f, R()),
                        Speed = Mathf.Lerp(40f, 75f, R())
                    };
                    car.X = car.Left ? W + 20f : -20f;
                }
            }
        }

        static float Wrap(float v)
        {
            while (v >= LayerW) v -= LayerW;
            return v;
        }

        public void Draw(PixelCanvas c, float beatPulse, float bass, bool glowOn)
        {
            c.CopyFrom(sky);
            c.ClearGlow();

            // Stars.
            foreach (var s in stars)
            {
                float k = s.Twinkle ? 0.5f + 0.5f * Mathf.Sin(t * 2.3f + s.Phase) : 0.7f;
                c.Set(s.X, s.Y, Pal.Lerp(Pal.Dusk, Pal.Mist, k));
            }
            // Sun glow on the beat.
            if (glowOn) c.GlowDisc(338, 160, 40f, Pal.Magenta, 0.025f + 0.035f * beatPulse + 0.02f * bass);

            DrawLayer(c, far, 0.75f, beatPulse, glowOn);
            DrawCar(c, glowOn);
            DrawLayer(c, mid, 1f, beatPulse, glowOn);
            DrawLayer(c, near, 1f, beatPulse, glowOn);
            DrawRain(c);
        }

        void DrawLayer(PixelCanvas c, Layer L, float signDim, float beatPulse, bool glowOn)
        {
            int off = (int)L.Offset;
            var src = L.Px;
            var dst = c.Px;
            int run1 = Mathf.Min(W, LayerW - off);   // pixels before the layer wraps around
            for (int y = L.Top; y < H; y++)
            {
                int srow = y * LayerW, drow = y * W;
                int s1 = srow + off;
                for (int x = 0; x < run1; x++)
                {
                    Color32 p = src[s1 + x];
                    if (p.a != 0) dst[drow + x] = p;
                }
                int s2 = srow + off - LayerW;
                for (int x = run1; x < W; x++)
                {
                    Color32 p = src[s2 + x];
                    if (p.a != 0) dst[drow + x] = p;
                }
            }
            foreach (var b in L.Beacons)
            {
                int sx = ScreenX(b.X, off);
                if (sx < -2 || sx > W + 2) continue;
                bool on = Mathf.Repeat(t + b.Phase, 1.6f) < 0.8f;
                if (!on) continue;
                c.Set(sx, b.Y, Pal.Red);
                if (glowOn) c.Glow(sx, b.Y, Pal.Red, 0.5f);
            }
            foreach (var s in L.Signs)
            {
                int sx = ScreenX(s.X, off);
                int w = s.Vertical ? 9 : PixelFont.Measure(s.Text) + 6;
                if (sx + w < 0 || sx > W) continue;
                DrawSign(c, s, sx, signDim, beatPulse, glowOn);
            }
        }

        int ScreenX(int layerX, int off)
        {
            int sx = layerX - off;
            if (sx < -LayerW / 2) sx += LayerW;
            if (sx > LayerW / 2) sx -= LayerW;
            return sx;
        }

        void DrawSign(PixelCanvas c, Sign s, int x, float dim, float beatPulse, bool glowOn)
        {
            // Occasional flicker: the tube drops out for a moment.
            float f = Mathf.Repeat(t * s.FlickerRate + s.Phase, 7f);
            bool off = f > 6.55f && ((int)(t * 30f) & 1) == 0;
            Color32 tube = off ? Pal.Mul(s.Color, 0.25f) : Pal.Mul(s.Color, dim);
            Color32 board = Pal.Night;
            if (s.Vertical)
            {
                int h = s.Text.Length * 8 + 4;
                c.Fill(x, s.Y, 9, h, board);
                c.Rect(x, s.Y, 9, h, Pal.Mul(s.Color, off ? 0.2f : 0.45f));
                for (int i = 0; i < s.Text.Length; i++)
                {
                    string ch = s.Text.Substring(i, 1);
                    int cw = PixelFont.Measure(ch);
                    PixelFont.Draw(c, ch, x + 5 - (cw + 1) / 2, s.Y + 3 + i * 8, tube);
                }
                if (glowOn && !off) c.GlowRect(x, s.Y, 9, h, s.Color, 0.10f + 0.10f * beatPulse);
            }
            else
            {
                int w = PixelFont.Measure(s.Text) + 6;
                c.Fill(x, s.Y, w, 11, board);
                c.Rect(x, s.Y, w, 11, Pal.Mul(s.Color, off ? 0.2f : 0.45f));
                PixelFont.Draw(c, s.Text, x + 3, s.Y + 2, tube);
                if (glowOn && !off) c.GlowRect(x, s.Y, w, 11, s.Color, 0.10f + 0.10f * beatPulse);
            }
        }

        void DrawCar(PixelCanvas c, bool glowOn)
        {
            if (!car.Active) return;
            int x = Mathf.RoundToInt(car.X), y = Mathf.RoundToInt(car.Y);
            Art.Car.Draw(c, x, y, 255, car.Left);
            int tailX = car.Left ? x + Art.Car.W : x - 1;
            int dir = car.Left ? 1 : -1;
            for (int i = 0; i < 10; i++) c.Blend(tailX + dir * i, y + 3, Pal.A(Pal.Red, 200 - i * 18));
            int headX = car.Left ? x - 1 : x + Art.Car.W;
            if (glowOn)
            {
                c.Glow(headX, y + 2, Pal.Yellow, 0.7f);
                c.Glow(tailX, y + 3, Pal.Red, 0.4f);
            }
        }

        void DrawRain(PixelCanvas c)
        {
            Color32 col = Pal.A(Pal.Fog, 70);
            for (int i = 0; i < drops.Length; i++)
            {
                int x = Mathf.RoundToInt(drops[i].X), y = Mathf.RoundToInt(drops[i].Y);
                for (int k = 0; k < drops[i].Len; k++) c.Blend(x + k / 3, y - k, col);
            }
        }
    }
}
