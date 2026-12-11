using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace NeonByte.Tests
{
    public class SnakeRendererTests
    {
        /// <summary>A long serpentine snake (rows or columns joined by U-turns), long enough to use run rasterisation.</summary>
        static SnakeGame Serpentine(bool vertical)
        {
            var path = new List<Vector2Int>();
            int lanes = 8, from = 2, to = vertical ? 16 : 30;
            for (int lane = 0; lane < lanes; lane++)
            {
                int fixedCoord = 2 + lane;
                bool forward = lane % 2 == 0;
                for (int k = 0; k <= to - from; k++)
                {
                    int v = forward ? from + k : to - k;
                    path.Add(vertical ? new Vector2Int(fixedCoord, v) : new Vector2Int(v, fixedCoord));
                }
            }
            path.Reverse();   // head first
            Vector2Int d = path[0] - path[1];
            Dir dir;
            DirExt.FromDelta(d, out dir);
            var g = new SnakeGame(Difficulty.Normal, 1) { AutoSpawn = false };
            g.ClearFruits();
            g.SetSnake(path, dir);
            return g;
        }

        static PixelCanvas Render(SnakeGame g, bool forceDiscs)
        {
            var c = new PixelCanvas(GameCore.W, GameCore.H);
            c.Clear(Pal.Void);
            var r = new SnakeRenderer
            {
                OriginX = GameCore.FieldX,
                OriginY = GameCore.FieldY,
                ForceDiscs = forceDiscs,
                HeadColor = Pal.Cyan,
                MidColor = Pal.Cyan,
                TailColor = Pal.Cyan
            };
            r.Draw(c, g, 1f, 0.3f, 0f, 0f, false, false, false);
            return c;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RunRasterisation_IsPixelIdenticalToPerSampleDiscs(bool vertical)
        {
            var g = Serpentine(vertical);
            PixelCanvas reference = Render(g, true), fast = Render(g, false);
            int diff = 0, inked = 0;
            for (int i = 0; i < reference.Px.Length; i++)
            {
                Color32 a = reference.Px[i], b = fast.Px[i];
                if (a.r != b.r || a.g != b.g || a.b != b.b) diff++;
                if (a.r != Pal.Void.r || a.g != Pal.Void.g || a.b != Pal.Void.b) inked++;
            }
            Assert.Greater(inked, 8000, "the serpentine snake should cover a large area");
            Assert.AreEqual(0, diff, "run rasterisation must match the per-sample discs exactly");
        }
    }
}
