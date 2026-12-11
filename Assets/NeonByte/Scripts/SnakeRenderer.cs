using System.Collections.Generic;
using UnityEngine;

namespace NeonByte
{
    /// <summary>
    /// Draws the snake as ONE continuous tube: a dense path through the cells with rounded corners,
    /// interpolated head and tail, a tapered tail, swallow bulges and a beat pulse running down the body.
    /// </summary>
    public sealed class SnakeRenderer
    {
        public const int Cell = 12;
        const float Half = Cell * 0.5f;
        const float BodyRadius = 4.5f;

        public int OriginX, OriginY;

        public Color32 HeadColor = Pal.Cyan;
        public Color32 MidColor = Pal.Blue;
        public Color32 TailColor = Pal.Violet;

        /// <summary>Reference mode for tests: always one disc per path sample.</summary>
        public bool ForceDiscs;

        readonly List<Vector2> pts = new List<Vector2>(4096);
        readonly List<float> sAt = new List<float>(4096);
        readonly List<float> midS = new List<float>(512);
        readonly List<Vector2Int> cells = new List<Vector2Int>(512);
        readonly List<float> bulges = new List<float>();
        float popT = 10f;
        float blinkT;
        float tongueT;

        public float HeadS { get; private set; }
        public float TailS { get; private set; }
        public Vector2 HeadPos { get; private set; }
        public Vector2 HeadDir { get; private set; }

        public void Reset()
        {
            bulges.Clear();
            popT = 10f;
        }

        public void Pop() { popT = 0f; }
        public void AddBulge() { bulges.Add(-4f); }

        public void Update(float dt, float movesPerSecond)
        {
            popT += dt;
            blinkT += dt;
            tongueT += dt;
            float speed = movesPerSecond * Cell * 1.6f;
            for (int i = bulges.Count - 1; i >= 0; i--)
            {
                bulges[i] += speed * dt;
                if (bulges[i] > HeadS - TailS + 16f) bulges.RemoveAt(i);
            }
        }

        public Vector2 CellCenter(Vector2Int c)
        {
            return new Vector2(OriginX + c.x * Cell + Half, OriginY + c.y * Cell + Half);
        }

        /// <summary>Point on the current path at arc length s (clamped).</summary>
        public Vector2 PointAt(float s)
        {
            if (pts.Count == 0) return Vector2.zero;
            if (s <= sAt[0]) return pts[0];
            for (int i = 1; i < pts.Count; i++)
            {
                if (sAt[i] >= s)
                {
                    float seg = sAt[i] - sAt[i - 1];
                    float t = seg > 0f ? (s - sAt[i - 1]) / seg : 0f;
                    return Vector2.Lerp(pts[i - 1], pts[i], t);
                }
            }
            return pts[pts.Count - 1];
        }

        void BuildPath(SnakeGame g, float alpha)
        {
            cells.Clear();
            bool tailMoved = g.TailMoved && g.Alive;
            if (tailMoved) cells.Add(g.PrevTail);
            for (int i = g.Body.Count - 1; i >= 0; i--) cells.Add(g.Body[i]);

            pts.Clear();
            sAt.Clear();
            midS.Clear();
            int n = cells.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 center = CellCenter(cells[i]);
                bool hasPrev = i > 0, hasNext = i < n - 1;
                Vector2 inDir = hasPrev ? (Vector2)(cells[i] - cells[i - 1]) : Vector2.zero;
                Vector2 outDir = hasNext ? (Vector2)(cells[i + 1] - cells[i]) : Vector2.zero;
                if (!hasPrev && !hasNext)
                {
                    AddPoint(center);
                    midS.Add(CurrentS);
                }
                else if (!hasPrev)
                {
                    AddPoint(center);
                    midS.Add(CurrentS);
                    AddSegment(center, center + outDir * Half);
                }
                else if (!hasNext)
                {
                    AddSegment(center - inDir * Half, center);
                    midS.Add(CurrentS);
                }
                else if (inDir == outDir)
                {
                    Vector2 a = center - inDir * Half;
                    AddSegment(a, center);
                    midS.Add(CurrentS);
                    AddSegment(center, center + outDir * Half);
                }
                else
                {
                    Vector2 a = center - inDir * Half;
                    Vector2 pivot = a + outDir * Half;
                    AddPoint(a);
                    float angA = Mathf.Atan2(a.y - pivot.y, a.x - pivot.x);
                    Vector2 b = center + outDir * Half;
                    float angB = Mathf.Atan2(b.y - pivot.y, b.x - pivot.x);
                    float delta = Mathf.DeltaAngle(angA * Mathf.Rad2Deg, angB * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                    const int steps = 10;
                    for (int k = 1; k <= steps; k++)
                    {
                        float ang = angA + delta * k / steps;
                        AddPoint(pivot + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * Half);
                        if (k == steps / 2) midS.Add(CurrentS);
                    }
                }
            }

            if (n >= 2)
            {
                HeadS = Mathf.Lerp(midS[n - 2], midS[n - 1], alpha);
                TailS = tailMoved ? Mathf.Lerp(midS[0], midS[1], alpha) : midS[0];
            }
            else
            {
                HeadS = CurrentS;
                TailS = 0f;
            }
        }

        float CurrentS { get { return sAt.Count > 0 ? sAt[sAt.Count - 1] : 0f; } }

        void AddPoint(Vector2 p)
        {
            if (pts.Count == 0)
            {
                pts.Add(p);
                sAt.Add(0f);
                return;
            }
            Vector2 last = pts[pts.Count - 1];
            float d = Vector2.Distance(last, p);
            if (d < 0.001f) return;
            pts.Add(p);
            sAt.Add(sAt[sAt.Count - 1] + d);
        }

        void AddSegment(Vector2 a, Vector2 b)
        {
            AddPoint(a);
            float len = Vector2.Distance(a, b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(len));
            for (int k = 1; k <= steps; k++) AddPoint(Vector2.Lerp(a, b, k / (float)steps));
        }

        float RadiusAt(float s, float len)
        {
            float fromTail = s - TailS, fromHead = HeadS - s;
            float r = BodyRadius;
            if (fromTail < 14f) r = Mathf.Lerp(2.2f, BodyRadius, Mathf.Clamp01(fromTail / 14f));
            for (int i = 0; i < bulges.Count; i++)
            {
                float d = fromHead - bulges[i];
                r += 1.6f * Mathf.Exp(-d * d / 30f);
            }
            if (fromHead < 10f)
            {
                float k = 1f - fromHead / 10f;
                r += 1.0f * Mathf.Sqrt(k);
                if (popT < 0.18f) r += 1.3f * k * (1f - popT / 0.18f);
            }
            return r;
        }

        /// <summary>
        /// Draws the snake. deathCut (0..1) removes the body from the head toward the tail as it dissolves.
        /// </summary>
        public void Draw(PixelCanvas c, SnakeGame g, float alpha, float beatPhase, float beatPulse,
            float deathCut, bool flashWhite, bool mouthOpen, bool glowOn = true)
        {
            BuildPath(g, g.Alive ? Mathf.Clamp01(alpha) : 1f);
            if (pts.Count == 0) return;
            float len = Mathf.Max(1f, HeadS - TailS);
            float cut = HeadS - deathCut * (len + 12f);

            int i0 = 0, i1 = pts.Count - 1;
            while (i0 < pts.Count - 1 && sAt[i0] < TailS) i0++;
            while (i1 > 0 && sAt[i1] > HeadS) i1--;
            while (i1 > i0 && sAt[i1] > cut) i1--;
            if (deathCut > 0f && cut <= TailS) return;

            float pulsePos = beatPhase * (len + 30f) - 15f;
            if (rad.Length < pts.Count) rad = new float[Mathf.NextPowerOfTwo(pts.Count)];
            for (int i = i0; i <= i1; i++) rad[i] = RadiusAt(sAt[i], len);
            // Long snakes draw straight, constant-radius stretches as runs (same pixels, far fewer spans);
            // short snakes keep one disc per sample so the colour gradient stays perfectly smooth.
            int maxRun = ForceDiscs ? 1 : Mathf.Clamp((int)(len / 80f), 1, 24);

            TubePass(c, i0, i1, len, 1f, 0f, 0f, 0, flashWhite, maxRun);        // Pass 1: outline
            TubePass(c, i0, i1, len, 0f, 0f, 0f, 1, flashWhite, maxRun);        // Pass 2: shadow tone (bottom-right rim)
            TubePass(c, i0, i1, len, -0.9f, -0.5f, -0.6f, 2, flashWhite, maxRun); // Pass 3: base tone

            // Pass 4: highlight stripe with a data pulse running from head to tail on every beat.
            for (int i = i0; i <= i1; i++)
            {
                float r = rad[i];
                float fromHead = HeadS - sAt[i];
                float d = fromHead - pulsePos;
                float pulse = Mathf.Exp(-d * d / 60f) * 0.85f;
                Color32 col = flashWhite ? Pal.White : Pal.Lerp(Pal.Bright(BodyColor(sAt[i], len), 0.45f), Pal.White, pulse);
                c.Disc(pts[i].x - 1.4f, pts[i].y - 1.7f, Mathf.Max(0.7f, r - 3.1f), col);
                if (glowOn && (i % 3) == 0)
                    c.Glow(pts[i].x, pts[i].y, BodyColor(sAt[i], len), 0.16f + 0.18f * pulse + 0.06f * beatPulse);
            }

            if (deathCut > 0f || i1 < 1) return;

            // Head features.
            Vector2 head = pts[i1];
            Vector2 prev = pts[Mathf.Max(i0, i1 - 3)];
            Vector2 fwd = head - prev;
            if (fwd.sqrMagnitude < 0.0001f) fwd = (Vector2)g.Direction.Vec();
            fwd.Normalize();
            HeadPos = head;
            HeadDir = fwd;
            Vector2 side = new Vector2(-fwd.y, fwd.x);
            if (glowOn) c.GlowDisc(head.x, head.y, 6f, HeadColor, 0.22f + 0.2f * beatPulse);

            bool blink = (blinkT % 3.7f) < 0.12f;
            for (int e = -1; e <= 1; e += 2)
            {
                Vector2 ep = head + fwd * 0.4f + side * (2.7f * e);
                int ex = Mathf.RoundToInt(ep.x - 0.5f), ey = Mathf.RoundToInt(ep.y - 0.5f);
                if (blink)
                {
                    c.Set(ex, ey, Pal.Outline);
                    c.Set(ex + (Mathf.Abs(fwd.x) > 0.5f ? 0 : 1), ey + (Mathf.Abs(fwd.x) > 0.5f ? 1 : 0), Pal.Outline);
                }
                else
                {
                    c.Fill(ex, ey, 2, 2, Pal.White);
                    // The pupil sits in the forward-facing column/row of the 2x2 eye.
                    int px = fwd.x > 0.5f ? ex + 1 : fwd.x < -0.5f ? ex : ex + (e > 0 ? 0 : 1);
                    int py = fwd.y > 0.5f ? ey + 1 : fwd.y < -0.5f ? ey : ey + 1;
                    // Dark pupil so the eye still reads on top of the white highlight stripe.
                    c.Set(px, py, Pal.Outline);
                    if (glowOn) c.Glow(ex + 1, ey + 1, Pal.Magenta, 0.35f);
                }
            }

            if (mouthOpen)
            {
                Vector2 m = head + fwd * 3.6f;
                int mx = Mathf.RoundToInt(m.x - 0.5f), my = Mathf.RoundToInt(m.y - 0.5f);
                c.Set(mx, my, Pal.Outline);
                c.Set(mx + Mathf.RoundToInt(side.x), my + Mathf.RoundToInt(side.y), Pal.Outline);
                c.Set(mx - Mathf.RoundToInt(side.x), my - Mathf.RoundToInt(side.y), Pal.Outline);
                c.Set(mx + Mathf.RoundToInt(fwd.x), my + Mathf.RoundToInt(fwd.y), Pal.Outline);
            }
            else if ((tongueT % 2.6f) < 0.2f && g.Alive)
            {
                Vector2 t0 = head + fwd * 5.5f;
                for (int k = 0; k < 3; k++)
                {
                    Vector2 p = t0 + fwd * k;
                    c.Set(Mathf.RoundToInt(p.x - 0.5f), Mathf.RoundToInt(p.y - 0.5f), Pal.Magenta);
                }
                Vector2 tip = t0 + fwd * 3f;
                c.Set(Mathf.RoundToInt(tip.x + side.x - 0.5f), Mathf.RoundToInt(tip.y + side.y - 0.5f), Pal.Magenta);
                c.Set(Mathf.RoundToInt(tip.x - side.x - 0.5f), Mathf.RoundToInt(tip.y - side.y - 0.5f), Pal.Magenta);
            }
        }

        Color32 BodyColor(float s, float len)
        {
            float t = (HeadS - s) / len;
            return Pal.Gradient3(HeadColor, MidColor, TailColor, t);
        }

        float[] rad = new float[512];

        /// <summary>
        /// One tone of the tube. mode 0 = outline, 1 = shadow tone, 2 = base tone.
        /// Straight runs of samples (1px apart, same radius) are rasterised exactly like the union of their discs.
        /// </summary>
        void TubePass(PixelCanvas c, int i0, int i1, float len, float radiusAdd, float ox, float oy, int mode, bool flash, int maxRun)
        {
            int i = i0;
            while (i <= i1)
            {
                float r = rad[i];
                int j = i;
                if (maxRun > 1 && i < i1)
                {
                    Vector2 p0 = pts[i], p1 = pts[i + 1];
                    bool horiz = Mathf.Abs(p1.y - p0.y) < 0.001f && Mathf.Abs(Mathf.Abs(p1.x - p0.x) - 1f) < 0.001f;
                    bool vert = Mathf.Abs(p1.x - p0.x) < 0.001f && Mathf.Abs(Mathf.Abs(p1.y - p0.y) - 1f) < 0.001f;
                    if (horiz || vert)
                    {
                        while (j < i1 && j + 1 - i < maxRun)
                        {
                            Vector2 q = pts[j + 1], qp = pts[j];
                            bool ok = horiz
                                ? Mathf.Abs(q.y - p0.y) < 0.001f && Mathf.Abs(Mathf.Abs(q.x - qp.x) - 1f) < 0.001f
                                : Mathf.Abs(q.x - p0.x) < 0.001f && Mathf.Abs(Mathf.Abs(q.y - qp.y) - 1f) < 0.001f;
                            if (!ok || Mathf.Abs(rad[j + 1] - r) > 0.001f) break;
                            j++;
                        }
                    }
                }
                int mid = (i + j) >> 1;
                Color32 col;
                if (mode == 0) col = Pal.Outline;
                else if (flash) col = Pal.White;
                else col = mode == 1 ? Pal.Mul(BodyColor(sAt[mid], len), 0.5f) : BodyColor(sAt[mid], len);
                float rr = r + radiusAdd;
                if (j == i)
                {
                    c.Disc(pts[i].x + ox, pts[i].y + oy, rr, col);
                }
                else if (Mathf.Abs(pts[j].y - pts[i].y) < 0.001f)
                {
                    RunH(c, pts[i].y + oy, pts[i].x + ox, pts[j].x + ox, rr, col);
                }
                else
                {
                    RunV(c, pts[i].x + ox, pts[i].y + oy, pts[j].y + oy, rr, col);
                }
                i = j + 1;
            }
        }

        // Union of discs centred at 1px-spaced samples along a horizontal line.
        static void RunH(PixelCanvas c, float y, float xa, float xb, float r, Color32 col)
        {
            float minX = Mathf.Min(xa, xb), maxX = Mathf.Max(xa, xb);
            float f = Mathf.Repeat(0.5f - minX, 1f);
            float df = Mathf.Min(f, 1f - f);   // distance from pixel centres to the nearest sample
            int ymin = Mathf.CeilToInt(y - r - 0.5f), ymax = Mathf.FloorToInt(y + r - 0.5f);
            for (int py = ymin; py <= ymax; py++)
            {
                float dy = py + 0.5f - y;
                float h2 = r * r - dy * dy;
                if (h2 < 0f) continue;
                float half = Mathf.Sqrt(h2);
                if (half < df) continue;
                c.Span(Mathf.CeilToInt(minX - half - 0.5f), Mathf.FloorToInt(maxX + half - 0.5f), py, col);
            }
        }

        // Union of discs centred at 1px-spaced samples along a vertical line.
        static void RunV(PixelCanvas c, float x, float ya, float yb, float r, Color32 col)
        {
            float minY = Mathf.Min(ya, yb), maxY = Mathf.Max(ya, yb);
            int ymin = Mathf.CeilToInt(minY - r - 0.5f), ymax = Mathf.FloorToInt(maxY + r - 0.5f);
            for (int py = ymin; py <= ymax; py++)
            {
                float pc = py + 0.5f, dy;
                if (pc < minY) dy = minY - pc;
                else if (pc > maxY) dy = pc - maxY;
                else
                {
                    float t = pc - minY;
                    dy = Mathf.Abs(t - Mathf.Round(t));
                }
                float h2 = r * r - dy * dy;
                if (h2 < 0f) continue;
                float half = Mathf.Sqrt(h2);
                int x0 = Mathf.CeilToInt(x - half - 0.5f), x1 = Mathf.FloorToInt(x + half - 0.5f);
                if (x1 >= x0) c.Span(x0, x1, py, col);
            }
        }
    }
}
