using System.Collections.Generic;
using UnityEngine;

namespace NeonByte
{
    /// <summary>Pixel particles, floating texts, screen shake, flashes and glitch: the game's "juice" layer.</summary>
    public sealed class Fx
    {
        struct Particle
        {
            public float X, Y, VX, VY, Life, Max, Gravity, Drag;
            public Color32 C0, C1;
            public byte Size;
            public bool Glow;
        }

        struct Floater
        {
            public string Text;
            public float X, Y, Life, Max;
            public Color32 Color;
            public int Scale;
        }

        const int MaxParticles = 1200;
        readonly Particle[] parts = new Particle[MaxParticles];
        int count;
        readonly List<Floater> floaters = new List<Floater>();
        readonly System.Random rng = new System.Random(4242);

        public float Trauma;
        public float Glitch;
        public Color32 FlashColor;
        float flashAlpha, flashDur, flashT = 1f;
        float noiseT;

        public void Clear()
        {
            count = 0;
            floaters.Clear();
            Trauma = 0f;
            Glitch = 0f;
            flashT = 1f;
        }

        float R() { return (float)rng.NextDouble(); }

        public void Burst(float x, float y, int n, Color32 a, Color32 b, float speedMin, float speedMax, float life,
            float gravity = 0f, bool glow = true, float upBias = 0f, byte size = 1)
        {
            for (int i = 0; i < n; i++)
            {
                float ang = R() * Mathf.PI * 2f;
                float sp = Mathf.Lerp(speedMin, speedMax, R());
                Emit(x, y, Mathf.Cos(ang) * sp, Mathf.Sin(ang) * sp - upBias, life * Mathf.Lerp(0.6f, 1.2f, R()),
                    R() < 0.5f ? a : b, Pal.Mul(R() < 0.5f ? a : b, 0.55f), gravity, glow, (byte)(R() < 0.35f ? size + 1 : size));
            }
        }

        /// <summary>Upward cone of confetti for milestones.</summary>
        public void Confetti(float x, float y, int n, Color32[] colors)
        {
            for (int i = 0; i < n; i++)
            {
                float ang = Mathf.Lerp(-2.4f, -0.7f, R());
                float sp = Mathf.Lerp(70f, 170f, R());
                Color32 col = colors[rng.Next(colors.Length)];
                Emit(x + Mathf.Lerp(-30f, 30f, R()), y, Mathf.Cos(ang) * sp, Mathf.Sin(ang) * sp, Mathf.Lerp(0.8f, 1.5f, R()),
                    col, Pal.Mul(col, 0.6f), 160f, true, (byte)(R() < 0.5f ? 2 : 1), 1.5f);
            }
        }

        public void Emit(float x, float y, float vx, float vy, float life, Color32 c0, Color32 c1, float gravity,
            bool glow, byte size, float drag = 3f)
        {
            if (count >= MaxParticles) return;
            parts[count++] = new Particle
            {
                X = x, Y = y, VX = vx, VY = vy, Life = life, Max = life, Gravity = gravity, Drag = drag,
                C0 = c0, C1 = c1, Size = size, Glow = glow
            };
        }

        public void Text(string s, float x, float y, Color32 col, int scale = 1, float life = 0.8f)
        {
            floaters.Add(new Floater { Text = s, X = x, Y = y, Life = life, Max = life, Color = col, Scale = scale });
        }

        public void Shake(float amount) { Trauma = Mathf.Min(1f, Trauma + amount); }
        public void AddGlitch(float amount) { Glitch = Mathf.Min(1f, Glitch + amount); }

        public void Flash(Color32 c, float alpha, float duration)
        {
            FlashColor = c;
            flashAlpha = alpha;
            flashDur = Mathf.Max(0.01f, duration);
            flashT = 0f;
        }

        public void Update(float dt)
        {
            noiseT += dt;
            Trauma = Mathf.Max(0f, Trauma - dt * 1.6f);
            Glitch = Mathf.Max(0f, Glitch - dt * 2.2f);
            flashT += dt;

            for (int i = 0; i < count; i++)
            {
                ref Particle p = ref parts[i];
                p.Life -= dt;
                if (p.Life <= 0f)
                {
                    parts[i] = parts[--count];
                    i--;
                    continue;
                }
                float damp = Mathf.Exp(-p.Drag * dt);
                p.VX *= damp;
                p.VY = p.VY * damp + p.Gravity * dt;
                p.X += p.VX * dt;
                p.Y += p.VY * dt;
            }
            for (int i = floaters.Count - 1; i >= 0; i--)
            {
                var f = floaters[i];
                f.Life -= dt;
                if (f.Life <= 0f) floaters.RemoveAt(i);
                else floaters[i] = f;
            }
        }

        public void DrawParticles(PixelCanvas c, bool glowOn = true)
        {
            for (int i = 0; i < count; i++)
            {
                Particle p = parts[i];
                float t = 1f - p.Life / p.Max;
                if (p.Life < p.Max * 0.2f && ((int)(p.Life * 40f) & 1) == 1) continue;   // blink out
                Color32 col = Pal.Lerp(p.C0, p.C1, t);
                int x = Mathf.RoundToInt(p.X), y = Mathf.RoundToInt(p.Y);
                int s = t > 0.6f ? 1 : p.Size;
                c.Fill(x, y, s, s, col);
                if (glowOn && p.Glow) c.Glow(x, y, col, 0.35f * (1f - t));
            }
        }

        public void DrawFloaters(PixelCanvas c)
        {
            for (int i = 0; i < floaters.Count; i++)
            {
                var f = floaters[i];
                float t = 1f - f.Life / f.Max;
                if (t > 0.7f && ((int)(f.Life * 30f) & 1) == 1) continue;
                float rise = Ease.OutCubic(Mathf.Min(1f, t * 1.6f)) * 16f;
                int w = PixelFont.Measure(f.Text, f.Scale);
                PixelFont.DrawOutlined(c, f.Text, Mathf.RoundToInt(f.X - w * 0.5f), Mathf.RoundToInt(f.Y - rise), f.Color, Pal.Outline, f.Scale);
            }
        }

        public void DrawFlash(PixelCanvas c)
        {
            if (flashT >= flashDur) return;
            float a = flashAlpha * (1f - Ease.OutCubic(flashT / flashDur));
            c.Fill(0, 0, c.W, c.H, Pal.A(FlashColor, a));
        }

        /// <summary>Integer pixel offset for screen shake (trauma squared, smooth noise).</summary>
        public Vector2Int ShakeOffset()
        {
            float mag = Trauma * Trauma * 5f;
            if (mag < 0.4f) return Vector2Int.zero;
            float nx = Mathf.PerlinNoise(noiseT * 28f, 0.3f) * 2f - 1f;
            float ny = Mathf.PerlinNoise(0.7f, noiseT * 28f) * 2f - 1f;
            return new Vector2Int(Mathf.RoundToInt(nx * mag), Mathf.RoundToInt(ny * mag));
        }

        /// <summary>Applies pixel-perfect glitch slices to the canvas.</summary>
        public void DrawGlitch(PixelCanvas c)
        {
            if (Glitch < 0.05f) return;
            int bands = 1 + Mathf.RoundToInt(Glitch * 5f);
            for (int i = 0; i < bands; i++)
            {
                int y = rng.Next(c.H);
                int h = 2 + rng.Next(Mathf.Max(1, Mathf.RoundToInt(10 * Glitch)));
                int dx = Mathf.RoundToInt((R() * 2f - 1f) * 14f * Glitch);
                c.ShiftRows(y, h, dx);
            }
        }
    }
}
