using System;
using UnityEngine;

namespace NeonByte
{
    /// <summary>
    /// A simple snake AI: breadth-first search to the nearest fruit, guarded by a flood-fill space check.
    /// Drives the attract-mode snake behind the title screen and the automated soak tests.
    /// </summary>
    public static class Autopilot
    {
        const int C = SnakeGame.Cols, R = SnakeGame.Rows, N = C * R;
        static readonly int[] FirstDir = new int[N];
        static readonly int[] Queue = new int[N];
        static readonly bool[] Blocked = new bool[N];
        static readonly bool[] Seen = new bool[N];

        public static Dir Choose(SnakeGame g)
        {
            Array.Clear(Blocked, 0, N);
            var body = g.Body;
            for (int i = 0; i < body.Count; i++) Blocked[body[i].y * C + body[i].x] = true;
            if (g.PendingGrowth == 0)
            {
                var t = body[body.Count - 1];
                Blocked[t.y * C + t.x] = false;
            }
            foreach (var f in g.Fruits)
                if (FruitInfo.IsHazard(f.Kind)) Blocked[f.Cell.y * C + f.Cell.x] = true;   // never eat a virus
            Vector2Int head = body[0];
            Dir cur = g.Direction;

            for (int i = 0; i < N; i++) FirstDir[i] = -1;
            int qh = 0, qt = 0, target = -1;
            for (int k = 0; k < 4; k++)
            {
                Dir d = (Dir)k;
                if (d == cur.Opposite()) continue;
                Vector2Int c = head + d.Vec();
                if (!SnakeGame.InBounds(c)) continue;
                int ci = c.y * C + c.x;
                if (Blocked[ci] || FirstDir[ci] >= 0) continue;
                FirstDir[ci] = k;
                Queue[qt++] = ci;
            }
            while (qh < qt)
            {
                int ci = Queue[qh++];
                var cell = new Vector2Int(ci % C, ci / C);
                if (g.IsFoodAt(cell)) { target = ci; break; }
                for (int k = 0; k < 4; k++)
                {
                    Vector2Int nb = cell + ((Dir)k).Vec();
                    if (!SnakeGame.InBounds(nb)) continue;
                    int ni = nb.y * C + nb.x;
                    if (Blocked[ni] || FirstDir[ni] >= 0) continue;
                    FirstDir[ni] = FirstDir[ci];
                    Queue[qt++] = ni;
                }
            }

            int need = Mathf.Max(4, body.Count + 2);
            if (target >= 0)
            {
                Dir d = (Dir)FirstDir[target];
                if (Space(head + d.Vec(), need) >= need) return d;
            }

            Dir best = cur;
            int bestSpace = -1;
            for (int k = 0; k < 4; k++)
            {
                Dir d = (Dir)k;
                if (d == cur.Opposite()) continue;
                Vector2Int c = head + d.Vec();
                if (!SnakeGame.InBounds(c) || Blocked[c.y * C + c.x]) continue;
                int s = Space(c, N) * 2 + (d == cur ? 1 : 0);
                if (s > bestSpace)
                {
                    bestSpace = s;
                    best = d;
                }
            }
            return best;
        }

        static int Space(Vector2Int start, int cap)
        {
            if (!SnakeGame.InBounds(start)) return 0;
            int si = start.y * C + start.x;
            if (Blocked[si]) return 0;
            Array.Clear(Seen, 0, N);
            int qh = 0, qt = 0, count = 0;
            Queue[qt++] = si;
            Seen[si] = true;
            while (qh < qt && count < cap)
            {
                int ci = Queue[qh++];
                count++;
                int cx = ci % C, cy = ci / C;
                if (cx > 0) Visit(ci - 1, ref qt);
                if (cx < C - 1) Visit(ci + 1, ref qt);
                if (cy > 0) Visit(ci - C, ref qt);
                if (cy < R - 1) Visit(ci + C, ref qt);
            }
            return count;
        }

        static void Visit(int i, ref int qt)
        {
            if (Seen[i] || Blocked[i]) return;
            Seen[i] = true;
            Queue[qt++] = i;
        }
    }
}
