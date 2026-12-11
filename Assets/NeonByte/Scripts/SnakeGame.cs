using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonByte
{
    public enum Dir { Up = 0, Right = 1, Down = 2, Left = 3 }

    public static class DirExt
    {
        static readonly Vector2Int[] Vecs =
        {
            new Vector2Int(0, -1), new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(-1, 0)
        };

        public static Vector2Int Vec(this Dir d) { return Vecs[(int)d]; }
        public static Dir Opposite(this Dir d) { return (Dir)(((int)d + 2) & 3); }

        public static bool FromDelta(Vector2Int v, out Dir d)
        {
            for (int i = 0; i < 4; i++)
            {
                if (Vecs[i] == v) { d = (Dir)i; return true; }
            }
            d = Dir.Right;
            return false;
        }
    }

    public enum FruitKind { Cherry = 0, Grape = 1, Lemon = 2, Dragon = 3, Golden = 4, Blueberry = 5, Virus = 6 }

    public enum Difficulty { Chill = 0, Normal = 1, Overdrive = 2 }

    public sealed class Fruit
    {
        public int Id;
        public FruitKind Kind;
        public Vector2Int Cell;
        public Vector2Int PrevCell;
        public float MovedAt = -100f;
        public bool LastMoveWasTeleport;
        public float SpawnedAt;
        public float ExpiresAt;          // 0 = never expires
        public int TeleportIn;           // dragon fruit: beats until it glitches away
        public bool Alarmed;             // lemon / golden: currently fleeing
        public Dir LastDir = Dir.Right;
    }

    public enum GameEventType { Eat, Death, LevelUp, FruitSpawn, FruitHop, FruitTeleport, GlitchWarning, FruitExpired, ComboLost, Alarm }

    public struct GameEvent
    {
        public GameEventType Type;
        public FruitKind Kind;
        public Vector2Int Cell;
        public Vector2Int From;
        public int Points;
        public int Combo;
        public int Level;
        public int FruitId;
        public bool HasNewKind;
        public FruitKind NewKind;
    }

    public static class FruitInfo
    {
        public static int Points(FruitKind k)
        {
            switch (k)
            {
                case FruitKind.Cherry: return 10;
                case FruitKind.Grape: return 20;
                case FruitKind.Lemon: return 30;
                case FruitKind.Dragon: return 40;
                case FruitKind.Blueberry: return 25;
                case FruitKind.Virus: return -30;
                default: return 100;
            }
        }

        public static int Growth(FruitKind k) { return k == FruitKind.Golden ? 2 : k == FruitKind.Virus ? 0 : 1; }

        /// <summary>The Virus is a hazard: it is never food.</summary>
        public static bool IsHazard(FruitKind k) { return k == FruitKind.Virus; }

        /// <summary>Every kind in the order it is introduced (used by the How-to screen).</summary>
        public static readonly FruitKind[] All =
        {
            FruitKind.Cherry, FruitKind.Grape, FruitKind.Lemon, FruitKind.Virus, FruitKind.Dragon, FruitKind.Blueberry, FruitKind.Golden
        };

        public static string Name(FruitKind k)
        {
            switch (k)
            {
                case FruitKind.Cherry: return "CHERRY";
                case FruitKind.Grape: return "GRAPES";
                case FruitKind.Lemon: return "LEMON";
                case FruitKind.Dragon: return "DRAGONFRUIT";
                case FruitKind.Blueberry: return "BLUEBERRY";
                case FruitKind.Virus: return "VIRUS";
                default: return "GOLDEN APPLE";
            }
        }

        public static string Behaviour(FruitKind k)
        {
            switch (k)
            {
                case FruitKind.Cherry: return "STAYS PUT";
                case FruitKind.Grape: return "HOPS TO THE BEAT";
                case FruitKind.Lemon: return "RUNS FROM YOU";
                case FruitKind.Dragon: return "GLITCHES AWAY";
                case FruitKind.Blueberry: return "ZIPS ON EVERY HALF BEAT";
                case FruitKind.Virus: return "AVOID! HUNTS YOU, SHRINKS YOU";
                default: return "RARE, FAST, TIMED";
            }
        }

        public static int UnlockLevel(FruitKind k)
        {
            switch (k)
            {
                case FruitKind.Cherry: return 1;
                case FruitKind.Grape: return 2;
                case FruitKind.Lemon: return 3;
                case FruitKind.Virus: return 4;
                case FruitKind.Dragon: return 5;
                case FruitKind.Blueberry: return 6;
                default: return 3;
            }
        }
    }

    /// <summary>
    /// Pure game rules: a grid snake, buffered turns, fruit that moves on the music's beat, levels and combos.
    /// No Unity objects; the presentation layer reads state and consumes <see cref="Events"/>.
    /// </summary>
    public sealed class SnakeGame
    {
        public const int Cols = 38;
        public const int Rows = 19;
        public const int FruitsPerLevel = 5;
        public const int MaxLevel = 15;
        public const int MaxCombo = 5;

        public readonly List<Vector2Int> Body = new List<Vector2Int>(256);
        public readonly List<Fruit> Fruits = new List<Fruit>();
        public readonly List<GameEvent> Events = new List<GameEvent>();

        public Vector2Int PrevTail { get; private set; }
        public bool TailMoved { get; private set; }
        public Dir Direction { get; private set; }
        public bool Alive { get; private set; }
        public Vector2Int DeathCell { get; private set; }
        public string DeathCause { get; private set; }
        public Difficulty Difficulty { get; private set; }
        public int Score { get; private set; }
        public int FruitsEaten { get; private set; }
        public int Level { get; private set; }
        public int Combo { get; private set; }
        public int BestCombo { get; private set; }
        public float ComboTimer { get; private set; }
        public float Time { get; private set; }
        public int Steps { get; private set; }
        public int PendingGrowth { get; private set; }
        public int BeatCount { get; private set; }

        /// <summary>Tests can switch automatic fruit spawning off.</summary>
        public bool AutoSpawn = true;

        readonly List<Dir> turnQueue = new List<Dir>(4);
        readonly bool[] snakeGrid = new bool[Cols * Rows];
        readonly System.Random rng;
        int nextFruitId = 1;
        bool hasIntroduce;
        FruitKind introduceKind;

        public SnakeGame(Difficulty difficulty, int seed)
        {
            Difficulty = difficulty;
            rng = new System.Random(seed);
            Reset();
        }

        public void Reset(Difficulty difficulty)
        {
            Difficulty = difficulty;
            Reset();
        }

        public void Reset()
        {
            Body.Clear();
            Fruits.Clear();
            Events.Clear();
            turnQueue.Clear();
            Array.Clear(snakeGrid, 0, snakeGrid.Length);
            int y = Rows / 2;
            for (int i = 0; i < 4; i++)
            {
                var c = new Vector2Int(9 - i, y);
                Body.Add(c);
                snakeGrid[Idx(c)] = true;
            }
            PrevTail = Body[Body.Count - 1];
            TailMoved = false;
            Direction = Dir.Right;
            Alive = true;
            DeathCell = default;
            DeathCause = null;
            Score = 0;
            FruitsEaten = 0;
            Level = StartLevel;
            Combo = 1;
            BestCombo = 1;
            ComboTimer = 0f;
            Time = 0f;
            Steps = 0;
            PendingGrowth = 0;
            BeatCount = 0;
            hasIntroduce = false;
            EnsureFruits();
        }

        // ------------------------------------------------------------------ tuning

        public int StartLevel { get { return Difficulty == Difficulty.Overdrive ? 3 : 1; } }

        public float MovesPerSecond
        {
            get
            {
                float baseSpeed = Difficulty == Difficulty.Chill ? 5.2f : Difficulty == Difficulty.Overdrive ? 7.6f : 6.4f;
                float perLevel = Difficulty == Difficulty.Chill ? 0.28f : 0.38f;
                float cap = Difficulty == Difficulty.Chill ? 8.5f : Difficulty == Difficulty.Overdrive ? 13f : 11f;
                return Mathf.Min(cap, baseSpeed + perLevel * (Level - 1));
            }
        }

        public float ComboWindow
        {
            get { return Difficulty == Difficulty.Chill ? 3.6f : Difficulty == Difficulty.Overdrive ? 2.6f : 3.0f; }
        }

        /// <summary>Food on the board at once: more targets (and more of them moving) as the level climbs.</summary>
        public int TargetFruitCount { get { return Level >= 6 ? 4 : Level >= 3 ? 3 : 2; } }

        /// <summary>Viruses (hazards) on the board at once.</summary>
        public int TargetVirusCount
        {
            get
            {
                if (Level < FruitInfo.UnlockLevel(FruitKind.Virus)) return 0;
                int n = Level >= 9 ? 3 : Level >= 6 ? 2 : 1;
                if (Difficulty == Difficulty.Chill) n--;
                else if (Difficulty == Difficulty.Overdrive && Level >= 6) n++;
                return Mathf.Max(0, n);
            }
        }

        public float VirusLifetime { get { return 15f; } }
        public int GrapeHopEvery { get { return (Difficulty == Difficulty.Chill || Level < 5) ? 2 : 1; } }

        public bool LemonOnHalfBeats
        {
            get { return Difficulty != Difficulty.Chill && Level >= (Difficulty == Difficulty.Overdrive ? 4 : 6); }
        }

        public int FleeRadius { get { return Difficulty == Difficulty.Chill ? 4 : Difficulty == Difficulty.Overdrive ? 6 : 5; } }
        public int DragonTeleportEvery { get { return Level >= 7 ? 6 : 8; } }
        public float GoldenChance { get { return Level < 3 ? 0f : Difficulty == Difficulty.Overdrive ? 0.16f : 0.12f; } }
        public float GoldenLifetime { get { return Difficulty == Difficulty.Chill ? 9f : Difficulty == Difficulty.Overdrive ? 6f : 7.5f; } }

        public bool IsUnlocked(FruitKind k)
        {
            return k != FruitKind.Golden && Level >= FruitInfo.UnlockLevel(k);
        }

        /// <summary>Fruits eaten toward the next level (0..FruitsPerLevel-1).</summary>
        public int LevelProgress { get { return Level >= MaxLevel ? FruitsPerLevel : FruitsEaten % FruitsPerLevel; } }

        // ------------------------------------------------------------------ input

        /// <summary>Buffers a turn. Returns false when the turn is ignored (same, reversed, or buffer full).</summary>
        public bool QueueTurn(Dir d)
        {
            if (!Alive) return false;
            Dir last = turnQueue.Count > 0 ? turnQueue[turnQueue.Count - 1] : Direction;
            if (d == last || d == last.Opposite()) return false;
            if (turnQueue.Count >= 3) return false;
            turnQueue.Add(d);
            return true;
        }

        public int QueuedTurns { get { return turnQueue.Count; } }

        /// <summary>
        /// Queues several turns that arrived in the same frame. Their press order is unknown, so a turn
        /// rejected as a reversal is retried once the others are queued (e.g. Down+Right while moving Left
        /// still produces the U-turn). Returns how many turns were accepted.
        /// </summary>
        public int QueueTurnBatch(Dir[] dirs, int count)
        {
            int accepted = 0, retry = 0;
            for (int i = 0; i < count; i++)
            {
                if (QueueTurn(dirs[i])) accepted++;
                else retry |= 1 << i;
            }
            for (int i = 0; i < count; i++)
            {
                if ((retry & (1 << i)) != 0 && QueueTurn(dirs[i])) accepted++;
            }
            return accepted;
        }

        // ------------------------------------------------------------------ simulation

        /// <summary>Moves the snake one cell.</summary>
        public void Step()
        {
            if (!Alive) return;
            if (turnQueue.Count > 0)
            {
                Direction = turnQueue[0];
                turnQueue.RemoveAt(0);
            }
            Vector2Int head = Body[0];
            Vector2Int next = head + Direction.Vec();
            if (!InBounds(next)) { Die(next, "WALL"); return; }
            Vector2Int tail = Body[Body.Count - 1];
            bool growing = PendingGrowth > 0;
            if (snakeGrid[Idx(next)] && (growing || next != tail)) { Die(next, "SELF"); return; }

            if (growing)
            {
                PendingGrowth--;
                PrevTail = tail;
                TailMoved = false;
            }
            else
            {
                Body.RemoveAt(Body.Count - 1);
                snakeGrid[Idx(tail)] = false;
                PrevTail = tail;
                TailMoved = true;
            }
            Body.Insert(0, next);
            snakeGrid[Idx(next)] = true;
            Steps++;

            int fi = FruitIndexAt(next);
            if (fi >= 0) Eat(fi);
            EnsureFruits();
        }

        /// <summary>Advances timers (combo window, golden apple lifetime).</summary>
        public void Advance(float dt)
        {
            if (!Alive) return;
            Time += dt;
            if (ComboTimer > 0f)
            {
                ComboTimer -= dt;
                if (ComboTimer <= 0f)
                {
                    ComboTimer = 0f;
                    if (Combo > 1) Events.Add(new GameEvent { Type = GameEventType.ComboLost, Combo = Combo });
                    Combo = 1;
                }
            }
            for (int i = Fruits.Count - 1; i >= 0; i--)
            {
                Fruit f = Fruits[i];
                if (f.ExpiresAt > 0f && Time >= f.ExpiresAt)
                {
                    Fruits.RemoveAt(i);
                    Events.Add(new GameEvent { Type = GameEventType.FruitExpired, Kind = f.Kind, Cell = f.Cell, FruitId = f.Id });
                }
            }
            EnsureFruits();   // replace expired viruses
        }

        /// <summary>Called on every half beat of the music. onBeat is true for the full beats.</summary>
        public void Beat(bool onBeat)
        {
            if (!Alive) return;
            if (onBeat) BeatCount++;
            Vector2Int head = Body[0];
            for (int i = 0; i < Fruits.Count; i++)
            {
                Fruit f = Fruits[i];
                switch (f.Kind)
                {
                    case FruitKind.Grape:
                        if (onBeat && BeatCount % GrapeHopEvery == 0) Wander(f);
                        break;
                    case FruitKind.Lemon:
                        if (onBeat || LemonOnHalfBeats) Flee(f, head, FleeRadius, true);
                        break;
                    case FruitKind.Golden:
                        Flee(f, head, FleeRadius + 1, false);
                        break;
                    case FruitKind.Blueberry:
                        Wander(f);   // every half beat: the fastest fruit
                        break;
                    case FruitKind.Virus:
                        if (onBeat && BeatCount % 2 == 0) Hunt(f, head);
                        break;
                    case FruitKind.Dragon:
                        if (onBeat)
                        {
                            f.TeleportIn--;
                            if (f.TeleportIn == 2)
                                Events.Add(new GameEvent { Type = GameEventType.GlitchWarning, Kind = f.Kind, Cell = f.Cell, FruitId = f.Id });
                            if (f.TeleportIn <= 0) Teleport(f);
                        }
                        break;
                }
            }
        }

        void Die(Vector2Int cell, string cause)
        {
            Alive = false;
            DeathCell = cell;
            DeathCause = cause;
            turnQueue.Clear();
            Events.Add(new GameEvent { Type = GameEventType.Death, Cell = cell, From = Body[0], Points = Score, Level = Level });
        }

        void Eat(int index)
        {
            Fruit f = Fruits[index];
            Fruits.RemoveAt(index);
            if (FruitInfo.IsHazard(f.Kind))
            {
                EatVirus(f);
                return;
            }
            Combo = ComboTimer > 0f ? Mathf.Min(Combo + 1, MaxCombo) : 1;
            BestCombo = Mathf.Max(BestCombo, Combo);
            ComboTimer = ComboWindow;
            int pts = FruitInfo.Points(f.Kind) * Combo;
            Score += pts;
            FruitsEaten++;
            PendingGrowth += FruitInfo.Growth(f.Kind);
            Events.Add(new GameEvent { Type = GameEventType.Eat, Kind = f.Kind, Cell = f.Cell, Points = pts, Combo = Combo, FruitId = f.Id, Level = Level });

            int newLevel = Mathf.Min(MaxLevel, StartLevel + FruitsEaten / FruitsPerLevel);
            if (newLevel > Level)
            {
                Level = newLevel;
                var ev = new GameEvent { Type = GameEventType.LevelUp, Level = Level };
                foreach (FruitKind k in FruitInfo.All)
                {
                    if (k == FruitKind.Golden || FruitInfo.UnlockLevel(k) != Level) continue;
                    ev.HasNewKind = true;
                    ev.NewKind = k;
                    if (!FruitInfo.IsHazard(k))
                    {
                        hasIntroduce = true;
                        introduceKind = k;
                    }
                }
                Events.Add(ev);
            }

            if (AutoSpawn && f.Kind != FruitKind.Golden && GoldenChance > 0f && !HasKind(FruitKind.Golden) && rng.NextDouble() < GoldenChance)
                Spawn(FruitKind.Golden);
        }

        /// <summary>Eating a virus: lose points, the combo and two segments of length.</summary>
        void EatVirus(Fruit f)
        {
            int pts = FruitInfo.Points(f.Kind);
            Score = Mathf.Max(0, Score + pts);
            Combo = 1;
            ComboTimer = 0f;
            PendingGrowth = 0;
            int cut = Mathf.Min(2, Body.Count - 3);
            for (int i = 0; i < cut; i++)
            {
                Vector2Int t = Body[Body.Count - 1];
                Body.RemoveAt(Body.Count - 1);
                snakeGrid[Idx(t)] = false;
            }
            PrevTail = Body[Body.Count - 1];
            TailMoved = false;
            Events.Add(new GameEvent { Type = GameEventType.Eat, Kind = f.Kind, Cell = f.Cell, Points = pts, Combo = 1, FruitId = f.Id, Level = Level });
        }

        /// <summary>The virus drifts toward the head but never closer than two cells (no unavoidable hits).</summary>
        void Hunt(Fruit f, Vector2Int head)
        {
            int d0 = Manhattan(f.Cell, head);
            if (d0 > 9)
            {
                Wander(f);
                return;
            }
            int best = d0;
            Vector2Int target = f.Cell;
            Dir bestDir = f.LastDir;
            int start = rng.Next(4);
            for (int k = 0; k < 4; k++)
            {
                Dir d = (Dir)((start + k) & 3);
                Vector2Int c = f.Cell + d.Vec();
                if (!IsFreeForFruit(c)) continue;
                int dist = Manhattan(c, head);
                if (dist < 2 || dist >= best) continue;
                best = dist;
                target = c;
                bestDir = d;
            }
            if (target != f.Cell) MoveFruit(f, target, bestDir);
        }

        // ------------------------------------------------------------------ fruit behaviour

        void Wander(Fruit f)
        {
            if (rng.NextDouble() < 0.55)
            {
                Vector2Int ahead = f.Cell + f.LastDir.Vec();
                if (IsFreeForFruit(ahead)) { MoveFruit(f, ahead, f.LastDir); return; }
            }
            int start = rng.Next(4);
            for (int k = 0; k < 4; k++)
            {
                Dir d = (Dir)((start + k) & 3);
                Vector2Int c = f.Cell + d.Vec();
                if (IsFreeForFruit(c)) { MoveFruit(f, c, d); return; }
            }
        }

        void Flee(Fruit f, Vector2Int head, int radius, bool emitAlarm)
        {
            int d0 = Manhattan(f.Cell, head);
            bool alarmed = d0 <= radius;
            if (alarmed && !f.Alarmed && emitAlarm)
                Events.Add(new GameEvent { Type = GameEventType.Alarm, Kind = f.Kind, Cell = f.Cell, FruitId = f.Id });
            f.Alarmed = alarmed;
            if (!alarmed) return;

            int bestScore = int.MinValue;
            Vector2Int best = f.Cell;
            Dir bestDir = f.LastDir;
            for (int k = 0; k < 4; k++)
            {
                Dir d = (Dir)k;
                Vector2Int c = f.Cell + d.Vec();
                if (!IsFreeForFruit(c)) continue;
                int dist = Manhattan(c, head);
                if (dist <= d0) continue;
                int score = dist * 10 + FreeNeighbours(c) * 3 + rng.Next(3);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                    bestDir = d;
                }
            }
            if (best != f.Cell) MoveFruit(f, best, bestDir);
        }

        void Teleport(Fruit f)
        {
            f.TeleportIn = DragonTeleportEvery;
            Vector2Int c;
            if (!TryRandomFreeCell(5, out c)) return;
            f.PrevCell = f.Cell;
            f.Cell = c;
            f.MovedAt = Time;
            f.LastMoveWasTeleport = true;
            Events.Add(new GameEvent { Type = GameEventType.FruitTeleport, Kind = f.Kind, Cell = c, From = f.PrevCell, FruitId = f.Id });
        }

        void MoveFruit(Fruit f, Vector2Int to, Dir d)
        {
            f.PrevCell = f.Cell;
            f.Cell = to;
            f.LastDir = d;
            f.MovedAt = Time;
            f.LastMoveWasTeleport = false;
            Events.Add(new GameEvent { Type = GameEventType.FruitHop, Kind = f.Kind, Cell = to, From = f.PrevCell, FruitId = f.Id });
        }

        // ------------------------------------------------------------------ spawning

        void EnsureFruits()
        {
            if (!AutoSpawn || !Alive) return;
            int normal = 0, viruses = 0;
            foreach (var f in Fruits)
            {
                if (f.Kind == FruitKind.Virus) viruses++;
                else if (f.Kind != FruitKind.Golden) normal++;
            }
            int guard = 0;
            while (normal < TargetFruitCount && guard++ < 10)
            {
                FruitKind k = hasIntroduce ? introduceKind : PickKind();
                if (!Spawn(k)) break;
                normal++;
                hasIntroduce = false;
            }
            guard = 0;
            while (viruses < TargetVirusCount && guard++ < 10)
            {
                if (!Spawn(FruitKind.Virus)) break;
                viruses++;
            }
        }

        FruitKind PickKind()
        {
            float wC = Mathf.Max(0.35f, 1f - 0.1f * (Level - 1));
            float wG = IsUnlocked(FruitKind.Grape) ? 0.8f : 0f;
            float wL = IsUnlocked(FruitKind.Lemon) ? 0.7f : 0f;
            float wD = IsUnlocked(FruitKind.Dragon) ? 0.55f : 0f;
            float wB = IsUnlocked(FruitKind.Blueberry) ? 0.6f : 0f;
            float r = (float)rng.NextDouble() * (wC + wG + wL + wD + wB);
            if ((r -= wC) < 0f) return FruitKind.Cherry;
            if ((r -= wG) < 0f) return FruitKind.Grape;
            if ((r -= wL) < 0f) return FruitKind.Lemon;
            if ((r -= wD) < 0f) return FruitKind.Dragon;
            return wB > 0f ? FruitKind.Blueberry : FruitKind.Cherry;
        }

        bool Spawn(FruitKind kind)
        {
            Vector2Int cell;
            if (!TryRandomFreeCell(kind == FruitKind.Virus ? 8 : 4, out cell)) return false;
            var f = new Fruit
            {
                Id = nextFruitId++,
                Kind = kind,
                Cell = cell,
                PrevCell = cell,
                SpawnedAt = Time,
                TeleportIn = DragonTeleportEvery,
                LastDir = (Dir)rng.Next(4)
            };
            if (kind == FruitKind.Golden) f.ExpiresAt = Time + GoldenLifetime;
            if (kind == FruitKind.Virus) f.ExpiresAt = Time + VirusLifetime;   // viruses come and go
            Fruits.Add(f);
            Events.Add(new GameEvent { Type = GameEventType.FruitSpawn, Kind = kind, Cell = cell, FruitId = f.Id });
            return true;
        }

        bool TryRandomFreeCell(int minHeadDist, out Vector2Int cell)
        {
            Vector2Int head = Body[0];
            Vector2Int ahead1 = head + Direction.Vec(), ahead2 = ahead1 + Direction.Vec();
            for (int attempt = 0; attempt < 300; attempt++)
            {
                var c = new Vector2Int(rng.Next(Cols), rng.Next(Rows));
                if (!IsFreeForFruit(c)) continue;
                if (attempt < 200 && Manhattan(c, head) < minHeadDist) continue;
                if (attempt < 250 && (c == ahead1 || c == ahead2)) continue;
                cell = c;
                return true;
            }
            for (int y = 0; y < Rows; y++)
            {
                for (int x = 0; x < Cols; x++)
                {
                    var c = new Vector2Int(x, y);
                    if (IsFreeForFruit(c)) { cell = c; return true; }
                }
            }
            cell = default;
            return false;
        }

        // ------------------------------------------------------------------ queries

        public static bool InBounds(Vector2Int c) { return c.x >= 0 && c.y >= 0 && c.x < Cols && c.y < Rows; }
        static int Idx(Vector2Int c) { return c.y * Cols + c.x; }
        public static int Manhattan(Vector2Int a, Vector2Int b) { return Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y); }

        public bool IsSnake(Vector2Int c) { return InBounds(c) && snakeGrid[Idx(c)]; }

        public int FruitIndexAt(Vector2Int c)
        {
            for (int i = 0; i < Fruits.Count; i++) if (Fruits[i].Cell == c) return i;
            return -1;
        }

        public Fruit FruitAt(Vector2Int c)
        {
            int i = FruitIndexAt(c);
            return i >= 0 ? Fruits[i] : null;
        }

        public bool HasKind(FruitKind k)
        {
            foreach (var f in Fruits) if (f.Kind == k) return true;
            return false;
        }

        public bool IsFreeForFruit(Vector2Int c) { return InBounds(c) && !snakeGrid[Idx(c)] && FruitIndexAt(c) < 0; }

        /// <summary>True when there is edible fruit (not a virus) at the cell.</summary>
        public bool IsFoodAt(Vector2Int c)
        {
            int i = FruitIndexAt(c);
            return i >= 0 && !FruitInfo.IsHazard(Fruits[i].Kind);
        }

        int FreeNeighbours(Vector2Int c)
        {
            int n = 0;
            for (int k = 0; k < 4; k++) if (IsFreeForFruit(c + ((Dir)k).Vec())) n++;
            return n;
        }

        // ------------------------------------------------------------------ test / tooling hooks

        public void SetSnake(IList<Vector2Int> cells, Dir dir)
        {
            Body.Clear();
            Array.Clear(snakeGrid, 0, snakeGrid.Length);
            foreach (var c in cells)
            {
                Body.Add(c);
                snakeGrid[Idx(c)] = true;
            }
            PrevTail = Body[Body.Count - 1];
            TailMoved = false;
            Direction = dir;
            turnQueue.Clear();
            Alive = true;
            PendingGrowth = 0;
        }

        public Fruit PlaceFruit(FruitKind kind, Vector2Int cell)
        {
            var f = new Fruit
            {
                Id = nextFruitId++,
                Kind = kind,
                Cell = cell,
                PrevCell = cell,
                SpawnedAt = Time,
                TeleportIn = DragonTeleportEvery
            };
            if (kind == FruitKind.Golden) f.ExpiresAt = Time + GoldenLifetime;
            Fruits.Add(f);
            return f;
        }

        public void ClearFruits() { Fruits.Clear(); }

        /// <summary>Debug helper for demos: counts fruit as eaten until the next level is reached.</summary>
        public void DebugAdvanceLevel()
        {
            int target = (Level - StartLevel + 1) * FruitsPerLevel;
            while (FruitsEaten < target - 1) FruitsEaten++;
        }

        /// <summary>Debug helper: ends the run as if the snake hit a wall.</summary>
        public void DebugKill()
        {
            if (Alive) Die(Body[0] + Direction.Vec(), "WALL");
        }
    }
}
