using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace NeonByte.Tests
{
    public class SnakeGameTests
    {
        static SnakeGame NewGame(Difficulty d = Difficulty.Normal)
        {
            var g = new SnakeGame(d, 7) { AutoSpawn = false };
            g.ClearFruits();
            g.Events.Clear();
            return g;
        }

        static List<Vector2Int> Line(int headX, int y, int length)
        {
            var cells = new List<Vector2Int>();
            for (int i = 0; i < length; i++) cells.Add(new Vector2Int(headX - i, y));
            return cells;
        }

        [Test]
        public void Step_MovesHeadOneCellAndKeepsLength()
        {
            var g = NewGame();
            g.SetSnake(Line(10, 5, 4), Dir.Right);
            g.Step();
            Assert.AreEqual(new Vector2Int(11, 5), g.Body[0]);
            Assert.AreEqual(4, g.Body.Count);
            Assert.IsTrue(g.TailMoved);
            Assert.AreEqual(new Vector2Int(7, 5), g.PrevTail);
        }

        [Test]
        public void QueueTurn_IgnoresReverseAndSameDirection()
        {
            var g = NewGame();
            g.SetSnake(Line(10, 5, 4), Dir.Right);
            Assert.IsFalse(g.QueueTurn(Dir.Left));
            Assert.IsFalse(g.QueueTurn(Dir.Right));
            Assert.IsTrue(g.QueueTurn(Dir.Up));
            g.Step();
            Assert.AreEqual(new Vector2Int(10, 4), g.Body[0]);
        }

        [Test]
        public void QueueTurn_BuffersQuickDoubleTurns()
        {
            var g = NewGame();
            g.SetSnake(Line(10, 5, 4), Dir.Right);
            Assert.IsTrue(g.QueueTurn(Dir.Up));
            Assert.IsTrue(g.QueueTurn(Dir.Left));
            g.Step();
            g.Step();
            Assert.AreEqual(new Vector2Int(9, 4), g.Body[0]);
            Assert.IsTrue(g.Alive);
        }

        [Test]
        public void QueueTurnBatch_KeepsTheUTurnWhenBothKeysLandInOneFrame()
        {
            var g = NewGame();
            // Moving left; Down and Right arrive in the same frame but in "Right, Down" order.
            g.SetSnake(new List<Vector2Int> { new Vector2Int(10, 5), new Vector2Int(11, 5), new Vector2Int(12, 5), new Vector2Int(13, 5) }, Dir.Left);
            int accepted = g.QueueTurnBatch(new[] { Dir.Right, Dir.Down }, 2);
            Assert.AreEqual(2, accepted);
            g.Step();
            g.Step();
            Assert.IsTrue(g.Alive);
            Assert.AreEqual(new Vector2Int(11, 6), g.Body[0]);
        }

        [Test]
        public void Eating_GrowsScoresAndEmitsEvent()
        {
            var g = NewGame();
            g.SetSnake(Line(10, 5, 4), Dir.Right);
            g.PlaceFruit(FruitKind.Cherry, new Vector2Int(11, 5));
            g.Step();
            Assert.AreEqual(10, g.Score);
            Assert.AreEqual(1, g.FruitsEaten);
            Assert.AreEqual(0, g.Fruits.Count);
            Assert.IsTrue(g.Events.Exists(e => e.Type == GameEventType.Eat && e.Kind == FruitKind.Cherry));
            g.Step();
            Assert.AreEqual(5, g.Body.Count, "growth is applied on the following step");
            Assert.IsFalse(g.TailMoved);
        }

        [Test]
        public void HittingWall_Kills()
        {
            var g = NewGame();
            g.SetSnake(Line(SnakeGame.Cols - 1, 3, 3), Dir.Right);
            g.Step();
            Assert.IsFalse(g.Alive);
            Assert.AreEqual("WALL", g.DeathCause);
        }

        [Test]
        public void HittingOwnBody_Kills()
        {
            var g = NewGame();
            // A 5-long snake curled so that turning down runs into its own body.
            var cells = new List<Vector2Int>
            {
                new Vector2Int(5, 5), new Vector2Int(5, 6), new Vector2Int(6, 6), new Vector2Int(6, 5), new Vector2Int(6, 4), new Vector2Int(6, 3)
            };
            g.SetSnake(cells, Dir.Left);
            g.QueueTurn(Dir.Down);
            g.Step();
            Assert.IsFalse(g.Alive);
            Assert.AreEqual("SELF", g.DeathCause);
        }

        [Test]
        public void MovingIntoVacatingTail_IsAllowed()
        {
            var g = NewGame();
            // 4 cells in a square loop: the head moves into the cell the tail is leaving.
            var cells = new List<Vector2Int> { new Vector2Int(5, 5), new Vector2Int(5, 6), new Vector2Int(6, 6), new Vector2Int(6, 5) };
            g.SetSnake(cells, Dir.Up);
            g.QueueTurn(Dir.Right);
            g.Step();
            Assert.IsTrue(g.Alive);
            Assert.AreEqual(new Vector2Int(6, 5), g.Body[0]);
        }

        [Test]
        public void Lemon_FleesFromNearbyHead()
        {
            var g = NewGame();
            g.SetSnake(Line(10, 9, 4), Dir.Right);
            var lemon = g.PlaceFruit(FruitKind.Lemon, new Vector2Int(13, 9));
            int before = SnakeGame.Manhattan(lemon.Cell, g.Body[0]);
            g.Beat(true);
            int after = SnakeGame.Manhattan(lemon.Cell, g.Body[0]);
            Assert.Greater(after, before);
            Assert.IsTrue(lemon.Alarmed);
        }

        [Test]
        public void Lemon_StaysWhenSnakeIsFar()
        {
            var g = NewGame();
            g.SetSnake(Line(5, 2, 4), Dir.Right);
            var lemon = g.PlaceFruit(FruitKind.Lemon, new Vector2Int(30, 15));
            g.Beat(true);
            Assert.AreEqual(new Vector2Int(30, 15), lemon.Cell);
            Assert.IsFalse(lemon.Alarmed);
        }

        [Test]
        public void Grape_HopsToAFreeNeighbourOnTheBeat()
        {
            var g = NewGame();
            g.SetSnake(Line(5, 2, 4), Dir.Right);
            var grape = g.PlaceFruit(FruitKind.Grape, new Vector2Int(20, 10));
            g.Beat(true);
            g.Beat(true);   // grapes hop every second beat at level 1
            Assert.AreEqual(1, SnakeGame.Manhattan(grape.Cell, new Vector2Int(20, 10)));
        }

        [Test]
        public void Dragon_TeleportsAfterItsBeatCount()
        {
            var g = NewGame();
            g.SetSnake(Line(5, 2, 4), Dir.Right);
            var dragon = g.PlaceFruit(FruitKind.Dragon, new Vector2Int(20, 10));
            int beats = dragon.TeleportIn;
            for (int i = 0; i < beats; i++) g.Beat(true);
            Assert.IsTrue(g.Events.Exists(e => e.Type == GameEventType.GlitchWarning));
            Assert.IsTrue(g.Events.Exists(e => e.Type == GameEventType.FruitTeleport));
            Assert.AreNotEqual(new Vector2Int(20, 10), dragon.Cell);
        }

        [Test]
        public void Golden_ExpiresAfterItsLifetime()
        {
            var g = NewGame();
            g.SetSnake(Line(5, 2, 4), Dir.Right);
            g.PlaceFruit(FruitKind.Golden, new Vector2Int(20, 10));
            g.Advance(g.GoldenLifetime + 0.1f);
            Assert.AreEqual(0, g.Fruits.Count);
            Assert.IsTrue(g.Events.Exists(e => e.Type == GameEventType.FruitExpired));
        }

        [Test]
        public void Combo_MultipliesPointsInsideTheWindow()
        {
            var g = NewGame();
            g.SetSnake(Line(10, 5, 4), Dir.Right);
            g.PlaceFruit(FruitKind.Cherry, new Vector2Int(11, 5));
            g.PlaceFruit(FruitKind.Cherry, new Vector2Int(12, 5));
            g.Step();
            g.Advance(0.2f);
            g.Step();
            Assert.AreEqual(2, g.Combo);
            Assert.AreEqual(10 + 20, g.Score);
            g.Advance(g.ComboWindow + 0.1f);
            Assert.AreEqual(1, g.Combo);
        }

        [Test]
        public void FiveFruits_LevelUpAndUnlockGrapes()
        {
            var g = NewGame();
            g.SetSnake(Line(5, 5, 4), Dir.Right);
            for (int i = 0; i < 5; i++)
            {
                g.PlaceFruit(FruitKind.Cherry, new Vector2Int(6 + i, 5));
                g.Step();
            }
            Assert.AreEqual(2, g.Level);
            var lv = g.Events.Find(e => e.Type == GameEventType.LevelUp);
            Assert.IsTrue(lv.HasNewKind);
            Assert.AreEqual(FruitKind.Grape, lv.NewKind);
        }

        [Test]
        public void EatingAVirus_CostsPointsShrinksAndBreaksTheCombo()
        {
            var g = NewGame();
            g.SetSnake(Line(10, 5, 6), Dir.Right);
            g.PlaceFruit(FruitKind.Cherry, new Vector2Int(11, 5));
            g.PlaceFruit(FruitKind.Cherry, new Vector2Int(12, 5));
            g.PlaceFruit(FruitKind.Virus, new Vector2Int(14, 5));
            g.Step();
            g.Step();
            g.Step();   // empty cell: lets the pending growth finish
            Assert.AreEqual(0, g.PendingGrowth);
            Assert.AreEqual(2, g.Combo);
            int scoreBefore = g.Score, lenBefore = g.Body.Count, eatenBefore = g.FruitsEaten;
            g.Step();
            Assert.IsTrue(g.Alive);
            Assert.AreEqual(scoreBefore - 30, g.Score);
            Assert.AreEqual(lenBefore - 2, g.Body.Count);
            Assert.AreEqual(1, g.Combo);
            Assert.AreEqual(eatenBefore, g.FruitsEaten, "a virus is not food");
            Assert.AreEqual(0, g.PendingGrowth);
        }

        [Test]
        public void Virus_NeverStepsWithinTwoCellsOfTheHead()
        {
            var g = NewGame();
            g.SetSnake(Line(10, 9, 4), Dir.Right);
            var v = g.PlaceFruit(FruitKind.Virus, new Vector2Int(16, 9));
            for (int i = 0; i < 40; i++) g.Beat(true);
            Assert.GreaterOrEqual(SnakeGame.Manhattan(v.Cell, g.Body[0]), 2);
            Assert.Less(SnakeGame.Manhattan(v.Cell, g.Body[0]), 6, "the virus should have closed in");
        }

        [Test]
        public void Blueberry_MovesOnEveryHalfBeat()
        {
            var g = NewGame();
            g.SetSnake(Line(5, 2, 4), Dir.Right);
            var b = g.PlaceFruit(FruitKind.Blueberry, new Vector2Int(20, 10));
            Vector2Int start = b.Cell;
            g.Beat(false);
            Assert.AreEqual(1, SnakeGame.Manhattan(b.Cell, start));
        }

        [Test]
        public void MoreFruit_AndVirusesAppearAsLevelsRise()
        {
            var g = new SnakeGame(Difficulty.Normal, 3);
            int food = 0;
            foreach (var f in g.Fruits) if (!FruitInfo.IsHazard(f.Kind)) food++;
            Assert.AreEqual(2, food, "level 1 already offers two fruit");
            Assert.AreEqual(0, g.TargetVirusCount);
            var od = new SnakeGame(Difficulty.Overdrive, 3);
            Assert.AreEqual(3, od.TargetFruitCount);
            Assert.AreEqual(4, FruitInfo.UnlockLevel(FruitKind.Virus));
        }

        [Test]
        public void Overdrive_StartsFasterAndAtLevelThree()
        {
            var normal = new SnakeGame(Difficulty.Normal, 1);
            var od = new SnakeGame(Difficulty.Overdrive, 1);
            Assert.AreEqual(3, od.Level);
            Assert.Greater(od.MovesPerSecond, normal.MovesPerSecond);
        }

        [TestCase(Difficulty.Chill)]
        [TestCase(Difficulty.Normal)]
        [TestCase(Difficulty.Overdrive)]
        public void Autopilot_SoakRun_KeepsEveryInvariant(Difficulty difficulty)
        {
            // Real timing: the snake steps at the game's speed and fruit reacts to half beats at 134.97 BPM.
            var g = new SnakeGame(difficulty, 99);
            const float dt = 1f / 60f;
            float halfBeat = 60f / 134.97f / 2f;
            float stepAcc = 0f, beatAcc = 0f;
            int halfIndex = 0, deaths = 0, eaten = 0, maxLen = 0, maxLevel = 0;
            int frames = 60 * 60 * 15;   // fifteen minutes of play
            for (int frame = 0; frame < frames; frame++)
            {
                if (!g.Alive)
                {
                    deaths++;
                    g.Reset();
                    stepAcc = 0f;
                }
                g.Advance(dt);
                beatAcc += dt;
                while (beatAcc >= halfBeat)
                {
                    beatAcc -= halfBeat;
                    g.Beat(halfIndex % 2 == 0);
                    halfIndex++;
                }
                stepAcc += dt;
                float interval = 1f / g.MovesPerSecond;
                while (stepAcc >= interval && g.Alive)
                {
                    stepAcc -= interval;
                    g.QueueTurn(Autopilot.Choose(g));
                    g.Step();
                }
                foreach (var e in g.Events) if (e.Type == GameEventType.Eat) eaten++;
                g.Events.Clear();
                maxLen = Mathf.Max(maxLen, g.Body.Count);
                maxLevel = Mathf.Max(maxLevel, g.Level);

                if (frame % 4 != 0) continue;
                var seen = new HashSet<Vector2Int>();
                foreach (var c in g.Body)
                {
                    Assert.IsTrue(SnakeGame.InBounds(c), "snake out of bounds");
                    Assert.IsTrue(seen.Add(c), "snake overlaps itself at frame " + frame);
                }
                foreach (var f in g.Fruits)
                {
                    Assert.IsTrue(SnakeGame.InBounds(f.Cell), "fruit out of bounds");
                    if (g.Alive) Assert.IsFalse(g.IsSnake(f.Cell), "fruit inside the snake");
                }
                if (g.Alive) Assert.GreaterOrEqual(g.Fruits.Count, 1, "the board always offers fruit");
            }
            Debug.Log("[NeonByte] soak " + difficulty + ": eaten=" + eaten + " deaths=" + deaths + " maxLen=" + maxLen + " maxLevel=" + maxLevel);
            Assert.Greater(eaten, 150, "fruit, including the moving kinds, must stay catchable");
        }
    }
}
