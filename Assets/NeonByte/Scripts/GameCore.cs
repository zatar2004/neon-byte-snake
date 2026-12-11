using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonByte
{
    public enum UiState { Title, Menu, Settings, HowTo, Countdown, Playing, Paused, Dying, GameOver }

    /// <summary>
    /// The whole game minus Unity plumbing: state machine, gameplay timing, event-to-feedback wiring and every screen.
    /// The host feeds it input, time and audio; it draws into a PixelCanvas.
    /// </summary>
    public sealed class GameCore
    {
        public const int W = 480, H = 270;
        public const int Cell = SnakeRenderer.Cell;
        public const int FieldX = 12, FieldY = 30;
        public const int FieldW = SnakeGame.Cols * Cell, FieldH = SnakeGame.Rows * Cell;
        const float FadeHalf = 0.15f;

        public readonly PixelCanvas Canvas;
        public readonly SnakeGame Game;
        public UiState State { get; private set; }
        public float StateTime { get; private set; }

        /// <summary>Set by the core, consumed by the host.</summary>
        public bool RequestQuit;
        public bool RequestFullscreenToggle;
        /// <summary>Reported by the host so the settings screen can show it.</summary>
        public bool IsFullscreen;
        /// <summary>Demo / capture mode: the player's snake is steered by the autopilot.</summary>
        public bool DebugAutopilot;

        /// <summary>Current glitch intensity (drives the shader's chromatic aberration).</summary>
        public float GlitchAmount { get { return fx.Glitch; } }

        /// <summary>Canvas position of the snake's head as last drawn.</summary>
        public Vector2 SnakeHead { get { return snake.HeadPos; } }

        readonly GameSettings settings;
        readonly IAudioFeed audio;
        readonly ISfxPlayer sfx;
        readonly IMusicControl music;
        readonly CityBackground city;
        readonly SnakeRenderer snake;
        readonly Fx fx;
        readonly System.Random rng;

        float time, dtCache;
        float tickAcc, alpha;
        int lastHalfSerial;
        bool attract = true;

        float fade;
        int fadeDir;
        UiState fadeTarget;

        int menuSel, settingsSel, pauseSel, overSel;
        UiState settingsReturn = UiState.Menu;
        float menuAppear;

        float shownScore, overScore;
        float fieldAlpha = 95f;
        int bestAtStart;
        bool passedBest;
        float countStepAt;
        float fullscreenCooldown;
        readonly Dir[] turnBuf = new Dir[4];
        float bannerT = 99f;
        int bannerLevel;
        bool bannerHasKind;
        FruitKind bannerKind;
        int countStep, countSerial;
        float goT = 99f;
        float deathT;
        bool newRecord;
        float runTime;
        bool attractResetPending;

        struct Ghost
        {
            public FruitKind Kind;
            public Vector2Int Cell;
            public float T;
        }

        readonly List<Ghost> ghosts = new List<Ghost>();
        readonly Dictionary<int, float> born = new Dictionary<int, float>();
        readonly List<RectInt> hit = new List<RectInt>();
        readonly List<int> staleIds = new List<int>();

        static readonly string[] MainItems = { "PLAY", "MODE", "SETTINGS", "HOW TO PLAY", "QUIT GAME" };
        static readonly string[] PauseItems = { "RESUME", "RESTART", "SETTINGS", "MAIN MENU", "QUIT GAME" };
        static readonly string[] OverItems = { "RETRY", "MAIN MENU", "QUIT GAME" };
        static readonly string[] SettingItems = { "MUSIC", "SOUND FX", "CRT EFFECT", "SCREEN SHAKE", "FULLSCREEN", "BACK" };
        static readonly Color32[] ConfettiColors = { Pal.Magenta, Pal.Cyan, Pal.Yellow, Pal.Pink };

        public GameCore(PixelCanvas canvas, GameSettings settings, IAudioFeed audio, ISfxPlayer sfx, IMusicControl music, int seed)
        {
            Canvas = canvas;
            this.settings = settings;
            this.audio = audio;
            this.sfx = sfx;
            this.music = music;
            rng = new System.Random(seed);
            city = new CityBackground(W, H, 1337);
            snake = new SnakeRenderer { OriginX = FieldX, OriginY = FieldY };
            fx = new Fx();
            Game = new SnakeGame(settings.Difficulty, seed);
            HandleEvents(false);
            lastHalfSerial = audio.HalfBeatSerial;
            SwitchState(UiState.Title);
        }

        // ================================================================== update

        public void Update(float dt, InputState input)
        {
            dt = Mathf.Clamp(dt, 0f, 0.1f);
            dtCache = dt;
            time += dt;
            StateTime += dt;
            menuAppear += dt;
            if (input.ToggleFullscreen) RequestFullscreenToggle = true;

            UpdateFade(dt);
            InputState inp = fadeDir != 0 ? InputState.None : input;
            bool simulated = false;

            switch (State)
            {
                case UiState.Title:
                    if (inp.Any || inp.Click)
                    {
                        sfx.Play(Sfx.UiSelect);
                        SwitchState(UiState.Menu);
                    }
                    simulated = SimulateAttract(dt);
                    break;
                case UiState.Menu:
                    UpdateMainMenu(inp);
                    simulated = SimulateAttract(dt);
                    break;
                case UiState.Settings:
                    UpdateSettings(inp);
                    if (settingsReturn == UiState.Menu) simulated = SimulateAttract(dt);
                    break;
                case UiState.HowTo:
                    if (inp.Back || inp.Confirm || inp.Click)
                    {
                        sfx.Play(Sfx.UiBack);
                        GoTo(UiState.Menu);
                    }
                    simulated = SimulateAttract(dt);
                    break;
                case UiState.Countdown:
                    UpdateCountdown(inp);
                    break;
                case UiState.Playing:
                    if (inp.Pause)
                    {
                        EnterPause();
                        break;
                    }
                    Simulate(dt, inp, true);
                    simulated = true;
                    goT += dt;
                    break;
                case UiState.Paused:
                    UpdatePause(inp);
                    break;
                case UiState.Dying:
                    UpdateDying(dt);
                    break;
                case UiState.GameOver:
                    UpdateGameOver(inp, dt);
                    break;
            }

            if (!simulated) lastHalfSerial = audio.HalfBeatSerial;
            if (attractResetPending)
            {
                attractResetPending = false;
                ResetWorld(settings.Difficulty);
            }

            bannerT += dt;
            for (int i = ghosts.Count - 1; i >= 0; i--)
            {
                var g = ghosts[i];
                g.T += dt;
                if (g.T > 0.16f) ghosts.RemoveAt(i);
                else ghosts[i] = g;
            }
            float target = Game.Score;
            shownScore = Mathf.MoveTowards(shownScore, target, Mathf.Max(150f, Mathf.Abs(target - shownScore) * 7f) * dt);
            // The arena is see-through on the menus (city atmosphere) and solid while playing (readability).
            bool menuLook = attract && (State == UiState.Title || State == UiState.Menu || State == UiState.HowTo || State == UiState.Settings);
            fieldAlpha = Mathf.MoveTowards(fieldAlpha, menuLook ? 95f : 224f, 500f * dt);
            fx.Update(dt);
            city.Update(dt);
            CleanupBorn();
        }

        bool SimulateAttract(float dt)
        {
            if (!attract) return false;
            Simulate(dt, InputState.None, false);
            if (Game.Body.Count > 70) attractResetPending = true;
            return true;
        }

        void Simulate(float dt, InputState inp, bool player)
        {
            if (player && !DebugAutopilot && inp.DirCount > 0)
            {
                for (int i = 0; i < inp.DirCount; i++) turnBuf[i] = inp.GetDir(i);
                if (Game.QueueTurnBatch(turnBuf, inp.DirCount) > 0) sfx.Play(Sfx.Turn, 0.95f + 0.1f * (float)rng.NextDouble());
            }
            Game.Advance(dt);
            ProcessBeatTicks();
            float interval = 1f / Game.MovesPerSecond;
            tickAcc += dt;
            int guard = 0;
            while (tickAcc >= interval && Game.Alive && guard++ < 4)
            {
                tickAcc -= interval;
                if (!player || DebugAutopilot) Game.QueueTurn(Autopilot.Choose(Game));
                Game.Step();
            }
            if (!Game.Alive) tickAcc = 0f;
            alpha = Mathf.Clamp01(tickAcc / interval);
            snake.Update(dt, Game.MovesPerSecond);
            if (player) runTime += dt;
            HandleEvents(player);
        }

        void ProcessBeatTicks()
        {
            int serial = audio.HalfBeatSerial;
            int n = serial - lastHalfSerial;
            lastHalfSerial = serial;
            if (n <= 0) return;
            n = Mathf.Min(n, 4);
            bool on = audio.LastTickOnBeat;
            for (int i = n - 1; i >= 0; i--) Game.Beat((i % 2 == 0) ? on : !on);
        }

        void HandleEvents(bool player)
        {
            var evs = Game.Events;
            for (int i = 0; i < evs.Count; i++)
            {
                GameEvent e = evs[i];
                Vector2 p = CellCenter(e.Cell);
                switch (e.Type)
                {
                    case GameEventType.Eat:
                    {
                        if (FruitInfo.IsHazard(e.Kind))
                        {
                            fx.Burst(p.x, p.y, 22, Pal.Green, Pal.Lime, 30f, 110f, 0.6f);
                            fx.Text(e.Points + " VIRUS!", p.x, p.y - 8, Pal.Red);
                            if (player)
                            {
                                fx.Flash(Pal.Red, 0.35f, 0.18f);
                                fx.AddGlitch(0.6f);
                                fx.Shake(0.45f);
                                sfx.Play(Sfx.Glitch, 0.8f);
                                sfx.Play(Sfx.Expire, 0.9f);
                            }
                            break;
                        }
                        bool golden = e.Kind == FruitKind.Golden;
                        fx.Burst(p.x, p.y, golden ? 28 : 12, Art.FruitColor(e.Kind), Art.FruitAccent(e.Kind), 30f, golden ? 130f : 95f, 0.55f);
                        ghosts.Add(new Ghost { Kind = e.Kind, Cell = e.Cell, T = 0f });
                        snake.Pop();
                        snake.AddBulge();
                        string txt = e.Combo > 1 ? "+" + e.Points + " X" + e.Combo : "+" + e.Points;
                        fx.Text(txt, p.x, p.y - 8, e.Combo > 1 ? Pal.Magenta : Pal.Yellow);
                        if (player)
                        {
                            float pitch = 1f + 0.09f * (e.Combo - 1) + (float)(rng.NextDouble() * 0.08 - 0.04);
                            sfx.Play(golden ? Sfx.EatGolden : Sfx.Eat, pitch);
                            fx.Shake(golden ? 0.35f : 0.18f);
                            if (golden) fx.Flash(Pal.Gold, 0.25f, 0.15f);
                            if (!passedBest && bestAtStart > 0 && Game.Score > bestAtStart)
                            {
                                passedBest = true;
                                fx.Text("NEW BEST!", W / 2f, FieldY + 26, Pal.Yellow, 2, 1.4f);
                                fx.Flash(Pal.Yellow, 0.2f, 0.12f);
                                sfx.Play(Sfx.NewRecord, 1f, 0.6f);
                            }
                        }
                        break;
                    }
                    case GameEventType.LevelUp:
                        if (player) ShowLevelUp(e.Level, e.HasNewKind, e.NewKind);
                        break;
                    case GameEventType.Death:
                        if (player) EnterDying();
                        else attractResetPending = true;
                        break;
                    case GameEventType.FruitSpawn:
                        born[e.FruitId] = time;
                        fx.Burst(p.x, p.y, 6, Pal.White, Art.FruitColor(e.Kind), 10f, 40f, 0.35f);
                        if (player && StateTime > 0.5f) sfx.Play(Sfx.Spawn, 1f, 0.8f);
                        break;
                    case GameEventType.FruitHop:
                    {
                        Vector2 from = CellCenter(e.From);
                        fx.Burst(from.x, from.y + 4f, 3, Pal.Fog, Pal.Slate, 8f, 22f, 0.3f, 30f, false);
                        break;
                    }
                    case GameEventType.FruitTeleport:
                    {
                        Vector2 from = CellCenter(e.From);
                        fx.Burst(from.x, from.y, 10, Pal.Magenta, Pal.Cyan, 20f, 70f, 0.4f);
                        fx.Burst(p.x, p.y, 10, Pal.Cyan, Pal.Magenta, 20f, 70f, 0.4f);
                        if (player)
                        {
                            fx.AddGlitch(0.25f);
                            sfx.Play(Sfx.Glitch, 1f, 0.8f);
                        }
                        break;
                    }
                    case GameEventType.FruitExpired:
                        fx.Burst(p.x, p.y, 14, Pal.Gold, Pal.Orange, 15f, 60f, 0.5f);
                        if (player) sfx.Play(Sfx.Expire);
                        break;
                    case GameEventType.Alarm:
                        if (player)
                        {
                            fx.Text("!", p.x, p.y - 8, Pal.Yellow, 1, 0.5f);
                            sfx.Play(Sfx.Alarm, 1f, 0.7f);
                        }
                        break;
                }
            }
            evs.Clear();
        }

        void ShowLevelUp(int level, bool hasKind, FruitKind kind)
        {
            bannerT = 0f;
            bannerLevel = level;
            bannerHasKind = hasKind;
            bannerKind = kind;
            fx.Flash(Pal.Magenta, 0.6f, 0.1f);
            sfx.Play(Sfx.LevelUp);
            fx.Confetti(W / 2f, 150f, 44, ConfettiColors);
        }

        void ResetWorld(Difficulty d)
        {
            Game.Reset(d);
            snake.Reset();
            ghosts.Clear();
            born.Clear();
            tickAcc = 0f;
            alpha = 0f;
            HandleEvents(false);
        }

        void CleanupBorn()
        {
            if (born.Count < 24) return;
            staleIds.Clear();
            foreach (var kv in born)
            {
                if (time - kv.Value > 2f) staleIds.Add(kv.Key);
            }
            foreach (int id in staleIds) born.Remove(id);
        }

        // ------------------------------------------------------------------ flow

        void StartRun()
        {
            ResetWorld(settings.Difficulty);
            fx.Clear();
            attract = false;
            runTime = 0f;
            shownScore = 0f;
            bannerT = 99f;
            goT = 99f;
            newRecord = false;
            bestAtStart = settings.Best(settings.Difficulty);
            passedBest = false;
            if (music != null)
            {
                music.SetMuffled(false);
                music.ClearDip();
            }
            GoTo(UiState.Countdown);
        }

        void ReturnToMenu()
        {
            attract = true;
            ResetWorld(settings.Difficulty);
            fx.Clear();
            if (music != null)
            {
                music.StopSong();
                music.SetMuffled(false);
                music.ClearDip();
            }
            GoTo(UiState.Menu);
        }

        void EnterPause()
        {
            pauseSel = 0;
            sfx.Play(Sfx.UiSelect);
            if (music != null) music.SetMuffled(true);
            SwitchState(UiState.Paused);
        }

        void Resume()
        {
            sfx.Play(Sfx.UiBack);
            if (music != null) music.SetMuffled(false);
            SwitchState(UiState.Playing);
        }

        void EnterDying()
        {
            SwitchState(UiState.Dying);
            deathT = 0f;
            fx.Shake(0.8f);
            fx.AddGlitch(0.9f);
            fx.Flash(Pal.Red, 0.4f, 0.25f);
            sfx.Play(Sfx.Die);
            if (music != null) music.DeathDip();
            newRecord = settings.SubmitScore(Game.Difficulty, Game.Score);
        }

        public void OnFocusLost()
        {
            if (State == UiState.Playing) EnterPause();
        }

        void GoTo(UiState target)
        {
            if (fadeDir != 0) return;
            fadeDir = 1;
            fadeTarget = target;
        }

        void UpdateFade(float dt)
        {
            if (fadeDir > 0)
            {
                fade += dt / FadeHalf;
                if (fade >= 1f)
                {
                    fade = 1f;
                    fadeDir = -1;
                    SwitchState(fadeTarget);
                }
            }
            else if (fadeDir < 0)
            {
                fade -= dt / FadeHalf;
                if (fade <= 0f)
                {
                    fade = 0f;
                    fadeDir = 0;
                }
            }
        }

        void SwitchState(UiState s)
        {
            State = s;
            StateTime = 0f;
            switch (s)
            {
                case UiState.Menu:
                    menuAppear = 0f;
                    break;
                case UiState.Settings:
                    settingsSel = 0;
                    menuAppear = 0f;
                    break;
                case UiState.Countdown:
                    countStep = 0;
                    countStepAt = 0f;
                    countSerial = audio.HalfBeatSerial;
                    sfx.Play(Sfx.Tick);
                    if (music != null) music.StartSong();   // the song starts with the run, from the top
                    break;
                case UiState.GameOver:
                    overSel = 0;
                    overScore = 0f;
                    menuAppear = 0f;
                    if (music != null)
                    {
                        music.ClearDip();
                        music.SetMuffled(true);
                    }
                    if (newRecord) sfx.Play(Sfx.NewRecord);
                    break;
            }
        }

        // ------------------------------------------------------------------ per-state updates

        void UpdateMainMenu(InputState inp)
        {
            bool activate;
            Nav(ref menuSel, MainItems.Length, inp, out activate);
            if (menuSel == 1 && (inp.Left || inp.Right))
            {
                int d = (int)settings.Difficulty + (inp.Right ? 1 : 2);
                settings.Difficulty = (Difficulty)(d % 3);
                settings.Save();
                sfx.Play(Sfx.UiMove);
            }
            if (inp.Back)
            {
                sfx.Play(Sfx.UiBack);
                SwitchState(UiState.Title);
                return;
            }
            if (!activate) return;
            switch (menuSel)
            {
                case 0: StartRun(); break;
                case 1:
                    settings.Difficulty = (Difficulty)(((int)settings.Difficulty + 1) % 3);
                    settings.Save();
                    break;
                case 2:
                    settingsReturn = UiState.Menu;
                    GoTo(UiState.Settings);
                    break;
                case 3: GoTo(UiState.HowTo); break;
                case 4: RequestQuit = true; break;
            }
        }

        void UpdateSettings(InputState inp)
        {
            bool activate;
            Nav(ref settingsSel, SettingItems.Length, inp, out activate);
            int dir = inp.Right ? 1 : inp.Left ? -1 : 0;
            float clickValue = -1f;
            if (activate && inp.Click && settingsSel <= 1 && inp.MouseValid)
            {
                // The volume bar spans x 240..308: a click sets the level where it lands; left/right of it nudges.
                float mx = inp.Mouse.x;
                if (mx >= 236f && mx <= 312f) clickValue = Mathf.Clamp(Mathf.FloorToInt((mx - 240f) / 7f) + 1, 0, 10) / 10f;
                else dir = mx < 236f ? -1 : 1;
            }
            fullscreenCooldown = Mathf.Max(0f, fullscreenCooldown - dtCache);
            bool changed = false;
            switch (settingsSel)
            {
                case 0:
                    if (clickValue >= 0f) { settings.Music = clickValue; changed = true; }
                    else if (dir != 0) { settings.Music = Mathf.Clamp01(Mathf.Round((settings.Music + 0.1f * dir) * 10f) / 10f); changed = true; }
                    break;
                case 1:
                    if (clickValue >= 0f) { settings.Sfx = clickValue; changed = true; }
                    else if (dir != 0) { settings.Sfx = Mathf.Clamp01(Mathf.Round((settings.Sfx + 0.1f * dir) * 10f) / 10f); changed = true; }
                    break;
                case 2:
                    // Left = off, right = on (safe under key repeat); confirm or click flips.
                    if (dir != 0) { bool v = dir > 0; if (settings.Crt != v) { settings.Crt = v; changed = true; } }
                    else if (activate) { settings.Crt = !settings.Crt; changed = true; }
                    break;
                case 3:
                    if (dir != 0) { bool v = dir > 0; if (settings.Shake != v) { settings.Shake = v; changed = true; } }
                    else if (activate) { settings.Shake = !settings.Shake; changed = true; }
                    break;
                case 4:
                    if (fullscreenCooldown <= 0f && ((dir != 0 && (dir > 0) != IsFullscreen) || (dir == 0 && activate)))
                    {
                        RequestFullscreenToggle = true;
                        fullscreenCooldown = 0.6f;
                        changed = true;
                    }
                    break;
                case 5:
                    if (activate) { CloseSettings(); return; }
                    break;
            }
            if (changed)
            {
                settings.Save();
                if (dir != 0) sfx.Play(Sfx.UiMove);
            }
            if (inp.Back) CloseSettings();
        }

        void CloseSettings()
        {
            settings.Save();
            sfx.Play(Sfx.UiBack);
            if (settingsReturn == UiState.Paused) SwitchState(UiState.Paused);
            else GoTo(UiState.Menu);
        }

        void UpdateCountdown(InputState inp)
        {
            if (inp.Pause || inp.Back)
            {
                EnterPause();
                return;
            }
            bool advance = false;
            if (StateTime < 0.2f)
            {
                countSerial = audio.HalfBeatSerial;
            }
            else if (audio.HalfBeatSerial != countSerial)
            {
                countSerial = audio.HalfBeatSerial;
                advance = audio.LastTickOnBeat;
            }
            // Safety net: if the beat clock ever stalls, the count still moves on.
            if (!advance && StateTime - countStepAt > 0.75f) advance = true;
            if (!advance) return;
            countStepAt = StateTime;
            countStep++;
            if (countStep >= 3)
            {
                sfx.Play(Sfx.Go);
                goT = 0f;
                lastHalfSerial = audio.HalfBeatSerial;
                SwitchState(UiState.Playing);
            }
            else
            {
                sfx.Play(Sfx.Tick);
            }
        }

        void UpdatePause(InputState inp)
        {
            if ((inp.Pause || inp.Back) && !inp.Confirm)
            {
                Resume();
                return;
            }
            bool activate;
            Nav(ref pauseSel, PauseItems.Length, inp, out activate);
            if (!activate) return;
            switch (pauseSel)
            {
                case 0: Resume(); break;
                case 1:
                    settings.SubmitScore(Game.Difficulty, Game.Score);   // an abandoned run still counts toward the best
                    StartRun();
                    break;
                case 2:
                    settingsReturn = UiState.Paused;
                    SwitchState(UiState.Settings);
                    break;
                case 3:
                    settings.SubmitScore(Game.Difficulty, Game.Score);
                    ReturnToMenu();
                    break;
                case 4:
                    settings.SubmitScore(Game.Difficulty, Game.Score);
                    RequestQuit = true;
                    break;
            }
        }

        void UpdateDying(float dt)
        {
            deathT += dt;
            float len = Mathf.Max(1f, snake.HeadS - snake.TailS);
            float cut = Mathf.Clamp01((deathT - 0.3f) / 0.9f);
            if (cut > 0f && cut < 1f)
            {
                Vector2 pt = snake.PointAt(snake.HeadS - cut * (len + 12f));
                fx.Burst(pt.x, pt.y, 3, Pal.Cyan, Pal.Violet, 20f, 70f, 0.5f, 40f);
            }
            snake.Update(dt, 0f);
            if (deathT > 1.45f) GoTo(UiState.GameOver);
        }

        void UpdateGameOver(InputState inp, float dt)
        {
            overScore = Mathf.MoveTowards(overScore, Game.Score, Mathf.Max(200f, Game.Score * 1.4f) * dt);
            if (StateTime < 0.35f) return;
            bool activate;
            Nav(ref overSel, OverItems.Length, inp, out activate);
            if (inp.Back)
            {
                ReturnToMenu();
                return;
            }
            if (!activate) return;
            if (overSel == 0) StartRun();
            else if (overSel == 1) ReturnToMenu();
            else RequestQuit = true;
        }

        void Nav(ref int sel, int count, InputState inp, out bool activate)
        {
            activate = false;
            if (inp.Up)
            {
                sel = (sel + count - 1) % count;
                sfx.Play(Sfx.UiMove);
            }
            if (inp.Down)
            {
                sel = (sel + 1) % count;
                sfx.Play(Sfx.UiMove);
            }
            if (inp.MouseValid)
            {
                var m = new Vector2Int(Mathf.FloorToInt(inp.Mouse.x), Mathf.FloorToInt(inp.Mouse.y));
                for (int i = 0; i < hit.Count && i < count; i++)
                {
                    if (hit[i].width <= 0 || !hit[i].Contains(m)) continue;
                    if (inp.MouseMoved && sel != i)
                    {
                        sel = i;
                        sfx.Play(Sfx.UiMove);
                    }
                    if (inp.Click)
                    {
                        sel = i;
                        activate = true;
                    }
                }
            }
            if (inp.Confirm) activate = true;
            if (activate) sfx.Play(Sfx.UiSelect);
        }

        // ================================================================== render

        public void Render()
        {
            var c = Canvas;
            c.ResetClip();
            c.OX = 0;
            c.OY = 0;
            city.Draw(c, audio.BeatPulse, audio.Bass, true);

            Vector2Int sh = settings.Shake ? fx.ShakeOffset() : Vector2Int.zero;
            c.OX = sh.x;
            c.OY = sh.y;
            DrawField(c);
            DrawFruits(c);
            DrawSnake(c);
            fx.DrawParticles(c);
            fx.DrawFloaters(c);
            c.OX = 0;
            c.OY = 0;

            hit.Clear();
            switch (State)
            {
                case UiState.Title:
                    Scrim(c, 0.5f);
                    DrawTitle(c);
                    break;
                case UiState.Menu:
                    Scrim(c, 0.74f);
                    DrawLogo(c, 26);
                    DrawMainMenu(c);
                    break;
                case UiState.Settings:
                    Scrim(c, 0.8f);
                    DrawSettings(c);
                    break;
                case UiState.HowTo:
                    Scrim(c, 0.85f);
                    DrawHowTo(c);
                    break;
                case UiState.Countdown:
                    DrawHud(c);
                    DrawCountdown(c);
                    DrawNowPlaying(c, Mathf.Clamp01(StateTime / 0.3f));
                    break;
                case UiState.Playing:
                    DrawHud(c);
                    DrawBanner(c);
                    DrawGo(c);
                    if (goT < 4f) DrawNowPlaying(c, 1f - Mathf.Clamp01((goT - 3f) / 1f));
                    break;
                case UiState.Paused:
                    DrawHud(c);
                    Scrim(c, 0.62f);
                    DrawPause(c);
                    break;
                case UiState.Dying:
                    DrawHud(c);
                    break;
                case UiState.GameOver:
                    DrawHud(c);
                    Scrim(c, 0.55f * Mathf.Clamp01(StateTime / 0.25f) + 0.05f);
                    DrawGameOver(c);
                    break;
            }

            fx.DrawFlash(c);
            fx.DrawGlitch(c);
            if (fade > 0f)
            {
                c.Fill(0, 0, W, H, Pal.A(Pal.Void, fade));
                c.ScaleGlow(1f - fade);
            }
            c.BlurGlow();
        }

        void Scrim(PixelCanvas c, float a)
        {
            c.Fill(0, 0, W, H, Pal.A(Pal.Void, a));
            c.ScaleGlow(1f - a * 0.85f);
        }

        Vector2 CellCenter(Vector2Int cell)
        {
            return new Vector2(FieldX + cell.x * Cell + Cell * 0.5f, FieldY + cell.y * Cell + Cell * 0.5f);
        }

        // ------------------------------------------------------------------ world

        void DrawField(PixelCanvas c)
        {
            float bp = audio.BeatPulse;
            int fa = Mathf.RoundToInt(fieldAlpha);
            Color32 a = Pal.A(Pal.Void, fa), b = Pal.A(Pal.Night, fa);
            for (int y = 0; y < SnakeGame.Rows; y++)
                for (int x = 0; x < SnakeGame.Cols; x++)
                    c.Fill(FieldX + x * Cell, FieldY + y * Cell, Cell, Cell, ((x + y) & 1) == 0 ? a : b);
            // The city's glow sits behind the arena glass: dim it as much as the panel dims the city.
            c.ScaleGlowRect(FieldX, FieldY, FieldW, FieldH, 1f - fieldAlpha / 255f * 0.92f);

            Color32 dot = Pal.Lerp(Pal.Dusk, Pal.Haze, bp * 0.8f + audio.Bass * 0.2f);
            for (int y = 1; y < SnakeGame.Rows; y++)
                for (int x = 1; x < SnakeGame.Cols; x++)
                    c.Set(FieldX + x * Cell, FieldY + y * Cell, dot);

            int bx = FieldX - 3, by = FieldY - 3, bw = FieldW + 6, bh = FieldH + 6;
            c.Rect(bx, by, bw, bh, Pal.Outline);
            c.Rect(bx + 1, by + 1, bw - 2, bh - 2, Pal.Lerp(Pal.Mul(Pal.Magenta, 0.8f), Pal.Pink, bp * 0.6f));
            c.Rect(bx + 2, by + 2, bw - 4, bh - 4, Pal.Mul(Pal.Cyan, 0.45f));

            // Yellow corner brackets.
            int L = 8;
            c.Fill(bx, by, L, 2, Pal.Yellow); c.Fill(bx, by, 2, L, Pal.Yellow);
            c.Fill(bx + bw - L, by, L, 2, Pal.Yellow); c.Fill(bx + bw - 2, by, 2, L, Pal.Yellow);
            c.Fill(bx, by + bh - 2, L, 2, Pal.Yellow); c.Fill(bx, by + bh - L, 2, L, Pal.Yellow);
            c.Fill(bx + bw - L, by + bh - 2, L, 2, Pal.Yellow); c.Fill(bx + bw - 2, by + bh - L, 2, L, Pal.Yellow);

            float k = 0.05f + 0.07f * bp;
            c.GlowRect(bx, by, bw, 2, Pal.Magenta, k);
            c.GlowRect(bx, by + bh - 2, bw, 2, Pal.Magenta, k);
            c.GlowRect(bx, by, 2, bh, Pal.Magenta, k);
            c.GlowRect(bx + bw - 2, by, 2, bh, Pal.Magenta, k);

            // Two runner lights circle the frame once every four beats.
            float lap = Mathf.Repeat(time * audio.Bpm / 60f / 4f, 1f);
            for (int r = 0; r < 2; r++)
            {
                float u = Mathf.Repeat(lap + r * 0.5f, 1f);
                for (int s = 0; s < 8; s++)
                {
                    Vector2Int p = PerimeterPoint(bx + 1, by + 1, bw - 2, bh - 2, u - s * 0.0025f);
                    c.Set(p.x, p.y, s < 2 ? Pal.White : Pal.Yellow);
                    if (s == 0) c.Glow(p.x, p.y, Pal.Yellow, 0.6f);
                }
            }

            // Danger cue: the frame near the head turns red when the snake is about to hit it.
            if (Game.Alive && !attract)
            {
                Vector2Int next = Game.Body[0] + Game.Direction.Vec();
                if (!SnakeGame.InBounds(next))
                {
                    Vector2 hp = CellCenter(Game.Body[0]);
                    Color32 red = Pal.Lerp(Pal.Red, Pal.White, bp * 0.3f);
                    if (next.x < 0) c.Fill(bx, Mathf.RoundToInt(hp.y) - 10, 3, 20, red);
                    if (next.x >= SnakeGame.Cols) c.Fill(bx + bw - 3, Mathf.RoundToInt(hp.y) - 10, 3, 20, red);
                    if (next.y < 0) c.Fill(Mathf.RoundToInt(hp.x) - 10, by, 20, 3, red);
                    if (next.y >= SnakeGame.Rows) c.Fill(Mathf.RoundToInt(hp.x) - 10, by + bh - 3, 20, 3, red);
                }
            }
        }

        static Vector2Int PerimeterPoint(int x, int y, int w, int h, float u)
        {
            u = Mathf.Repeat(u, 1f);
            float per = 2f * (w + h);
            float d = u * per;
            if (d < w) return new Vector2Int(x + (int)d, y);
            d -= w;
            if (d < h) return new Vector2Int(x + w - 1, y + (int)d);
            d -= h;
            if (d < w) return new Vector2Int(x + w - 1 - (int)d, y + h - 1);
            d -= w;
            return new Vector2Int(x, y + h - 1 - (int)d);
        }

        void DrawFruits(PixelCanvas c)
        {
            foreach (var f in Game.Fruits)
            {
                Vector2 pos = CellCenter(f.Cell);
                float lift = 0f;
                float since = Game.Time - f.MovedAt;
                const float hopDur = 0.17f;
                if (since >= 0f && since < hopDur && !f.LastMoveWasTeleport)
                {
                    float t = since / hopDur;
                    pos = Vector2.Lerp(CellCenter(f.PrevCell), pos, Ease.OutCubic(t));
                    lift -= Mathf.Sin(t * Mathf.PI) * 5f;
                }
                float bornAt;
                if (born.TryGetValue(f.Id, out bornAt))
                {
                    float age = time - bornAt;
                    if (age < 0.4f) lift -= (1f - Ease.OutBounce(age / 0.4f)) * 14f;
                }
                if (f.Kind == FruitKind.Cherry || f.Kind == FruitKind.Golden) lift -= audio.BeatPulse > 0.55f ? 1f : 0f;

                int px = Mathf.RoundToInt(pos.x), py = Mathf.RoundToInt(pos.y);
                int x = px - 6, y = Mathf.RoundToInt(pos.y + lift) - 6;
                if (f.Kind == FruitKind.Lemon && f.Alarmed) x += ((int)(time * 24f) & 1) == 0 ? -1 : 1;

                // Ground shadow (shows under hops and drops).
                c.Fill(px - 3, py + 5, 7, 1, Pal.A(Pal.Void, 150));

                var spr = Art.Fruit(f.Kind);
                bool glitchy = f.Kind == FruitKind.Dragon && f.TeleportIn <= 2;
                bool blink = (f.Kind == FruitKind.Golden || f.Kind == FruitKind.Virus) && f.ExpiresAt > 0f && f.ExpiresAt - Game.Time < 2f && ((int)(time * 12f) & 1) == 0;
                if (f.Kind == FruitKind.Virus)
                {
                    // A danger ring that pulses on the beat, so the hazard reads at a glance.
                    float ringR = 6.5f + 1.5f * audio.BeatPulse;
                    c.Ring(pos.x, pos.y + lift, ringR, Pal.A(Pal.Red, 90 + Mathf.RoundToInt(100 * audio.BeatPulse)));
                    c.GlowDisc(pos.x, pos.y + lift, 5f, Pal.Green, 0.08f + 0.08f * audio.BeatPulse);
                }
                if (glitchy)
                {
                    int g = ((int)(time * 24f) % 3) - 1;
                    spr.DrawSilhouette(c, x - 2 + g, y, Pal.A(Pal.Cyan, 150));
                    spr.DrawSilhouette(c, x + 2 - g, y, Pal.A(Pal.Magenta, 150));
                }
                if (blink) spr.DrawTinted(c, x, y, Pal.White, 0.65f);
                else spr.Draw(c, x, y);
                c.GlowDisc(pos.x, pos.y + lift, 4f, Art.FruitColor(f.Kind), 0.08f + 0.05f * audio.BeatPulse);

                if (f.Kind == FruitKind.Golden)
                {
                    for (int k = 0; k < 2; k++)
                    {
                        float ang = time * 4f + k * Mathf.PI;
                        int sx = Mathf.RoundToInt(pos.x + Mathf.Cos(ang) * 8f), sy = Mathf.RoundToInt(pos.y + lift + Mathf.Sin(ang) * 8f);
                        c.Set(sx, sy, Pal.White);
                        c.Glow(sx, sy, Pal.Yellow, 0.4f);
                    }
                    float left = Mathf.Clamp01((f.ExpiresAt - Game.Time) / Game.GoldenLifetime);
                    int bwid = Mathf.RoundToInt(10 * left);
                    c.Fill(px - 5, py + 7, 10, 1, Pal.A(Pal.Void, 200));
                    c.Fill(px - 5, py + 7, bwid, 1, Pal.Gold);
                }
            }

            foreach (var g in ghosts)
            {
                Vector2 pos = CellCenter(g.Cell);
                if (((int)(g.T * 40f) & 1) == 0)
                    Art.Fruit(g.Kind).DrawSilhouette(c, Mathf.RoundToInt(pos.x) - 6, Mathf.RoundToInt(pos.y) - 6, Pal.A(Pal.White, 220));
            }
        }

        void DrawSnake(PixelCanvas c)
        {
            float cut = 0f;
            bool flash = false;
            if (State == UiState.Dying)
            {
                flash = deathT < 0.1f || (deathT < 0.3f && ((int)(deathT * 30f) & 1) == 0);
                cut = Mathf.Clamp01((deathT - 0.3f) / 0.9f);
            }
            else if (State == UiState.GameOver && !Game.Alive)
            {
                cut = 1f;
            }
            if (cut >= 1f) return;
            // A hot streak shows on the snake itself: x3 turns the body magenta, x5 goes yellow-hot.
            int combo = Game.Alive && Game.ComboTimer > 0f ? Game.Combo : 1;
            snake.HeadColor = combo >= 5 ? Pal.Yellow : Pal.Cyan;
            snake.MidColor = combo >= 3 ? Pal.Magenta : Pal.Blue;
            snake.TailColor = Pal.Violet;
            snake.Draw(c, Game, alpha, audio.BeatPhase, audio.BeatPulse, cut, flash, MouthOpen());
        }

        bool MouthOpen()
        {
            if (ghosts.Count > 0) return true;
            if (!Game.Alive) return false;
            Vector2Int a1 = Game.Body[0] + Game.Direction.Vec();
            return Game.IsFoodAt(a1) || Game.IsFoodAt(a1 + Game.Direction.Vec());
        }

        // ------------------------------------------------------------------ HUD

        void DrawHud(PixelCanvas c)
        {
            c.Fill(0, 0, W, 24, Pal.A(Pal.Void, 150));
            PixelFont.Draw(c, "SCORE", 14, 9, Pal.Fog);
            string sc = Mathf.RoundToInt(shownScore).ToString("D6");
            PixelFont.DrawShadowed(c, sc, 46, 5, Pal.White, Pal.Magenta, 2);

            if (Game.Alive && Game.Combo > 1 && Game.ComboTimer > 0f)
            {
                string cs = "X" + Game.Combo;
                bool hot = audio.BeatPulse > 0.6f;
                PixelFont.DrawShadowed(c, cs, 126, 5, hot ? Pal.White : Pal.Magenta, Pal.Outline, 2);
                int cw = PixelFont.Measure(cs, 2);
                int barW = Mathf.RoundToInt(28f * Game.ComboTimer / Game.ComboWindow);
                c.Fill(126 + cw + 4, 12, 28, 3, Pal.Dusk);
                c.Fill(126 + cw + 4, 12, barW, 3, Pal.Magenta);
                c.GlowRect(126, 5, cw, 14, Pal.Magenta, 0.12f);
            }

            string lv = "LEVEL " + Game.Level;
            PixelFont.DrawCentered(c, lv, W / 2, 4, Pal.Yellow);
            int pips = SnakeGame.FruitsPerLevel;
            int px0 = W / 2 - (pips * 10 - 2) / 2;
            int filled = Game.LevelProgress;
            for (int i = 0; i < pips; i++)
            {
                bool on = i < filled;
                c.Fill(px0 + i * 10, 15, 8, 3, on ? Pal.Cyan : Pal.Dusk);
                if (on) c.GlowRect(px0 + i * 10, 15, 8, 3, Pal.Cyan, 0.15f);
            }

            int best = Mathf.Max(settings.Best(Game.Difficulty), Game.Score);
            string bs = best.ToString("D6");
            int bw = PixelFont.Measure(bs, 2);
            PixelFont.DrawRight(c, "BEST", W - 14 - bw - 6, 9, Pal.Fog);
            PixelFont.DrawShadowed(c, bs, W - 14 - bw, 5, Pal.Mist, Pal.Outline, 2);

            string mode = DifficultyName(Game.Difficulty);
            PixelFont.DrawRight(c, mode, W - 12, 262, Pal.A(Pal.Fog, 160));
        }

        static string DifficultyName(Difficulty d)
        {
            return d == Difficulty.Chill ? "CHILL" : d == Difficulty.Overdrive ? "OVERDRIVE" : "NORMAL";
        }

        void DrawCountdown(PixelCanvas c)
        {
            string s = countStep == 0 ? "3" : countStep == 1 ? "2" : "1";
            int scale = audio.BeatPhase < 0.1f ? 7 : 6;
            int y = H / 2 - 3 * scale - 6;
            PixelFont.DrawOutlinedCentered(c, s, W / 2, y, Pal.Yellow, Pal.Outline, scale);
            c.GlowRect(W / 2 - 16, y, 32, 7 * scale, Pal.Yellow, 0.1f);
            PixelFont.DrawOutlinedCentered(c, "GET READY", W / 2, y + 7 * scale + 8, Pal.Mist, Pal.Outline, 1, 2);
            PixelFont.DrawOutlinedCentered(c, "ARROWS / WASD TO STEER  -  ESC TO PAUSE", W / 2, 246, Pal.Fog, Pal.Outline);
        }

        void DrawGo(PixelCanvas c)
        {
            if (goT > 0.6f) return;
            if (goT > 0.4f && ((int)(goT * 30f) & 1) == 1) return;
            int y = H / 2 - 27;
            PixelFont.DrawOutlinedCentered(c, "GO!", W / 2, y, Pal.Lime, Pal.Outline, 6);
            c.GlowRect(W / 2 - 40, y, 80, 42, Pal.Lime, 0.12f);
        }

        void DrawBanner(PixelCanvas c)
        {
            if (bannerT > 1.9f) return;
            float tin = Ease.OutBack(Mathf.Clamp01((bannerT - 0.05f) / 0.35f));
            float tout = Ease.InCubic(Mathf.Clamp01((bannerT - 1.5f) / 0.3f));
            int stripH = bannerHasKind ? 46 : 30;
            int cy = 112;
            float a = Mathf.Clamp01(bannerT / 0.1f) * (1f - tout);
            c.Fill(0, cy, W, stripH, Pal.A(Pal.Void, 0.78f * a));
            c.Fill(0, cy, W, 1, Pal.A(Pal.Magenta, a));
            c.Fill(0, cy + stripH - 1, W, 1, Pal.A(Pal.Cyan, a));
            c.GlowRect(0, cy, W, 2, Pal.Magenta, 0.1f * a);

            string t1 = "LEVEL " + bannerLevel;
            int w1 = PixelFont.Measure(t1, 3);
            int x1 = Mathf.RoundToInt(Mathf.Lerp(-w1 - 10f, W / 2f - w1 / 2f, tin) + tout * (W / 2f + w1));
            PixelFont.DrawShadowed(c, t1, x1, cy + 5, Pal.Yellow, Pal.Magenta, 3);
            c.GlowRect(x1, cy + 5, w1, 21, Pal.Yellow, 0.07f * a);

            if (bannerHasKind)
            {
                string t2 = "NEW: " + FruitInfo.Name(bannerKind) + " - " + FruitInfo.Behaviour(bannerKind) + "!";
                int w2 = PixelFont.Measure(t2) + 16;
                int x2 = Mathf.RoundToInt(Mathf.Lerp(W + 10f, W / 2f - w2 / 2f, tin) - tout * (W / 2f + w2));
                Art.Fruit(bannerKind).Draw(c, x2, cy + 29);
                PixelFont.Draw(c, t2, x2 + 16, cy + 32, Pal.White);
            }
        }

        // ------------------------------------------------------------------ title & menus

        void DrawLogo(PixelCanvas c, int y)
        {
            const string name = "NEON BYTE";
            const int scale = 4;
            int w = PixelFont.Measure(name, scale);
            int x = W / 2 - w / 2;
            bool glitch = Mathf.Repeat(time, 4.3f) < 0.16f;
            int seed = (int)(time * 25f);
            Func<int, int> shift = null;
            if (glitch) shift = row => ((row / 3 + seed) % 4 == 0) ? ((seed & 1) == 0 ? 4 : -4) : 0;
            PixelFont.DrawFancy(c, name, x + 3, y + 2, scale, 1, r => Pal.A(Pal.Cyan, 150), Pal.Outline, false, shift);
            PixelFont.DrawFancy(c, name, x, y, scale, 1, r => Pal.Gradient3(Pal.Yellow, Pal.Pink, Pal.Magenta, r / 6f), Pal.Outline, true, shift);
            c.GlowRect(x, y, w, 28, Pal.Magenta, 0.05f + 0.07f * audio.BeatPulse);
            PixelFont.DrawCentered(c, "EAT THE BEAT", W / 2, y + 36, Pal.Mist, 1, 2);
        }

        void DrawTitle(PixelCanvas c)
        {
            DrawLogo(c, 88);
            float pulse = 0.5f + 0.5f * (0.5f + 0.5f * Mathf.Sin(time * Mathf.PI * 2f / 1.6f));
            PixelFont.DrawOutlinedCentered(c, "PRESS ENTER", W / 2, 196, Pal.A(Pal.White, pulse), Pal.A(Pal.Outline, pulse), 2, 1);
            DrawHint(c, "ARROWS / WASD MOVE   -   ENTER SELECT   -   ESC BACK");
        }

        /// <summary>A small controls hint centered at the bottom of the screen.</summary>
        void DrawHint(PixelCanvas c, string text)
        {
            int w = PixelFont.Measure(text) + 16;
            c.Fill(W / 2 - w / 2, 248, w, 13, Pal.A(Pal.Void, 170));
            PixelFont.DrawCentered(c, text, W / 2, 251, Pal.A(Pal.Mist, 220));
        }

        void DrawEq(PixelCanvas c)
        {
            var b = audio.Bands;
            int n = b.Length, bw = 5, gap = 2;
            int total = n * (bw + gap) - gap;
            int x0 = W / 2 - total / 2, baseY = 252;
            for (int i = 0; i < n; i++)
            {
                int h = 2 + Mathf.RoundToInt(Mathf.Clamp01(b[i]) * 16f);
                for (int k = 0; k < h; k += 2)
                {
                    Color32 col = Pal.Lerp(Pal.Magenta, Pal.Yellow, k / 18f);
                    c.Fill(x0 + i * (bw + gap), baseY - k, bw, 1, col);
                }
                c.Glow(x0 + i * (bw + gap) + 2, baseY - h / 2, Pal.Magenta, 0.12f);
            }
        }

        /// <summary>"Now playing" tag shown while the song kicks in at the start of a run.</summary>
        void DrawNowPlaying(PixelCanvas c, float alpha)
        {
            if (alpha <= 0.01f) return;
            const string text = "♪ NOW PLAYING: NEON DRIVE - ORIGINAL SOUNDTRACK";
            int w = PixelFont.Measure(text) + 12;
            int y = FieldY + 4;
            c.Fill(FieldX + 4, y, w, 13, Pal.A(Pal.Void, 0.75f * alpha));
            c.Fill(FieldX + 4, y, 2, 13, Pal.A(Pal.Magenta, alpha));
            PixelFont.Draw(c, text, FieldX + 12, y + 3, Pal.A(Pal.Mist, alpha));
        }

        void DrawMainMenu(PixelCanvas c)
        {
            var values = new string[MainItems.Length];
            string mode = DifficultyName(settings.Difficulty);
            values[1] = menuSel == 1 ? "< " + mode + " >" : mode;
            DrawMenuItems(c, MainItems, values, menuSel, 90, 24, menuAppear, 2);
            int best = settings.Best(settings.Difficulty);
            PixelFont.DrawCentered(c, "BEST " + mode + ": " + best.ToString("D6"), W / 2, 220, Pal.Yellow);
            DrawHint(c, "↑ ↓ CHOOSE   -   ← → MODE   -   ENTER SELECT");
        }

        void DrawMenuItems(PixelCanvas c, string[] labels, string[] values, int sel, int y0, int spacing, float appear, int scale = 1)
        {
            int th = PixelFont.Height(scale);
            int pad = 3 + scale;
            for (int i = 0; i < labels.Length; i++)
            {
                float t = Ease.OutBack(Mathf.Clamp01((appear - i * 0.05f) / 0.3f));
                string text = values != null && values[i] != null ? labels[i] + "  " + values[i] : labels[i];
                int w = PixelFont.Measure(text, scale);
                int y = y0 + i * spacing;
                int x = W / 2 - w / 2 + Mathf.RoundToInt((1f - t) * 40f);
                hit.Add(new RectInt(W / 2 - 110, y - pad, 220, spacing - 1));
                if (t <= 0.01f) continue;
                bool on = i == sel;
                bool danger = labels[i] == "QUIT GAME";
                Color32 accent = danger ? Pal.Red : Pal.Magenta;
                if (on)
                {
                    int bob = audio.BeatPulse > 0.5f ? 1 : 0;
                    int bx = x - 12 - 6 * scale, bw = w + 24 + 12 * scale;
                    c.Fill(bx, y - pad, bw, th + pad * 2, Pal.A(accent, 60));
                    c.Rect(bx, y - pad, bw, th + pad * 2, Pal.A(accent, 210));
                    PixelFont.Draw(c, ">", bx + 4 - bob, y + (th - 7) / 2, Pal.Cyan);
                    PixelFont.Draw(c, "<", bx + bw - 8 + bob, y + (th - 7) / 2, Pal.Cyan);
                    c.GlowRect(bx, y - pad, bw, th + pad * 2, accent, 0.08f);
                }
                Color32 col = on ? Pal.White : (danger ? Pal.Mul(Pal.Red, 0.85f) : Pal.Mist);
                if (scale > 1) PixelFont.DrawShadowed(c, text, x, y, col, Pal.Outline, scale);
                else PixelFont.Draw(c, text, x, y, col);
            }
        }

        void DrawPanel(PixelCanvas c, int x, int y, int w, int h, Color32 edgeA, Color32 edgeB)
        {
            c.Fill(x, y, w, h, Pal.A(Pal.Night, 235));
            c.Rect(x, y, w, h, Pal.Outline);
            c.Rect(x + 1, y + 1, w - 2, h - 2, edgeA);
            c.Fill(x + 1, y + h - 2, w - 2, 1, edgeB);
            c.GlowRect(x, y, w, 2, edgeA, 0.08f);
            c.GlowRect(x, y + h - 2, w, 2, edgeB, 0.08f);
        }

        void DrawSettings(PixelCanvas c)
        {
            DrawPanel(c, 110, 40, 260, 190, Pal.Cyan, Pal.Magenta);
            PixelFont.DrawShadowed(c, "SETTINGS", W / 2 - PixelFont.Measure("SETTINGS", 2) / 2, 52, Pal.Yellow, Pal.Magenta, 2);
            int y0 = 84, sp = 20;
            for (int i = 0; i < SettingItems.Length; i++)
            {
                int y = y0 + i * sp;
                bool on = i == settingsSel;
                hit.Add(new RectInt(126, y - 5, 228, sp - 2));
                if (on)
                {
                    c.Fill(126, y - 4, 228, 15, Pal.A(Pal.Magenta, 50));
                    c.Rect(126, y - 4, 228, 15, Pal.A(Pal.Magenta, 180));
                }
                Color32 col = on ? Pal.White : Pal.Fog;
                if (i == SettingItems.Length - 1)
                {
                    PixelFont.DrawCentered(c, on ? "> BACK <" : "BACK", W / 2, y, col);
                    continue;
                }
                PixelFont.Draw(c, SettingItems[i], 136, y, col);
                if (i <= 1)
                {
                    float v = i == 0 ? settings.Music : settings.Sfx;
                    int segs = Mathf.RoundToInt(v * 10f);
                    for (int s = 0; s < 10; s++)
                    {
                        Color32 sc = s < segs ? (on ? Pal.Cyan : Pal.Mul(Pal.Cyan, 0.7f)) : Pal.Dusk;
                        c.Fill(240 + s * 7, y, 5, 7, sc);
                    }
                    PixelFont.DrawRight(c, Mathf.RoundToInt(v * 100f) + "%", 344, y, col);
                }
                else
                {
                    bool val = i == 2 ? settings.Crt : i == 3 ? settings.Shake : IsFullscreen;
                    string s = val ? "ON" : "OFF";
                    if (on) s = "< " + s + " >";
                    PixelFont.DrawRight(c, s, 344, y, val ? Pal.Green : Pal.Red);
                }
            }
            PixelFont.DrawCentered(c, "← → CHANGE    ENTER SELECT    ESC BACK", W / 2, 214, Pal.A(Pal.Fog, 190));
        }

        void DrawHowTo(PixelCanvas c)
        {
            DrawPanel(c, 40, 18, 400, 236, Pal.Yellow, Pal.Magenta);
            PixelFont.DrawShadowed(c, "HOW TO PLAY", W / 2 - PixelFont.Measure("HOW TO PLAY", 2) / 2, 28, Pal.Yellow, Pal.Magenta, 2);

            // Controls.
            int ky = 56;
            DrawKey(c, 70, ky, "↑");
            DrawKey(c, 58, ky + 12, "←");
            DrawKey(c, 70, ky + 12, "↓");
            DrawKey(c, 82, ky + 12, "→");
            PixelFont.Draw(c, "OR WASD", 98, ky + 14, Pal.Mist);
            PixelFont.Draw(c, "STEER THE SNAKE", 150, ky + 14, Pal.Fog);
            DrawKey(c, 270, ky + 12, "ESC", 22);
            PixelFont.Draw(c, "PAUSE", 298, ky + 14, Pal.Fog);
            DrawKey(c, 344, ky + 12, "F11", 22);
            PixelFont.Draw(c, "FULLSCREEN", 372, ky + 14, Pal.Fog);

            c.Fill(60, 86, 360, 1, Pal.Dusk);
            PixelFont.Draw(c, "FRUIT", 62, 91, Pal.Cyan);
            PixelFont.Draw(c, "UNLOCKS", 330, 91, Pal.Cyan);
            PixelFont.DrawRight(c, "POINTS", 418, 91, Pal.Cyan);
            for (int k = 0; k < FruitInfo.All.Length; k++)
            {
                var kind = FruitInfo.All[k];
                int y = 106 + k * 14;
                bool hazard = FruitInfo.IsHazard(kind);
                if (hazard) c.Fill(58, y - 4, 364, 14, Pal.A(Pal.Red, 40));
                int bob = (audio.BeatPulse > 0.55f && (k & 1) == (audio.HalfBeatSerial & 1)) ? -1 : 0;
                Art.Fruit(kind).Draw(c, 62, y - 3 + bob);
                PixelFont.Draw(c, FruitInfo.Name(kind), 80, y, hazard ? Pal.Red : Pal.White);
                PixelFont.Draw(c, FruitInfo.Behaviour(kind), 162, y, hazard ? Pal.Pink : Pal.Fog);
                string lvl = kind == FruitKind.Golden ? "BONUS" : "LEVEL " + FruitInfo.UnlockLevel(kind);
                PixelFont.Draw(c, lvl, 330, y, Pal.Slate);
                int pts = FruitInfo.Points(kind);
                PixelFont.DrawRight(c, pts > 0 ? "+" + pts : pts.ToString(), 418, y, hazard ? Pal.Red : Pal.Yellow);
            }
            c.Fill(60, 206, 360, 1, Pal.Dusk);
            PixelFont.DrawCentered(c, "EAT FRUIT QUICKLY TO CHAIN A COMBO - UP TO X5 POINTS", W / 2, 213, Pal.Magenta);
            PixelFont.DrawCentered(c, "FRUIT MOVES ON THE BEAT. WALLS AND YOUR OWN TAIL ARE FATAL.", W / 2, 225, Pal.Mist);
            PixelFont.DrawCentered(c, "> BACK <", W / 2, 240, Pal.White);
        }

        void DrawKey(PixelCanvas c, int x, int y, string label, int w = 11)
        {
            c.Fill(x, y, w, 11, Pal.Dusk);
            c.Rect(x, y, w, 11, Pal.Slate);
            c.Fill(x + 1, y + 9, w - 2, 1, Pal.Haze);
            int lw = PixelFont.Measure(label);
            PixelFont.Draw(c, label, x + (w - lw) / 2, y + 2, Pal.White);
        }

        void DrawPause(PixelCanvas c)
        {
            DrawPanel(c, 130, 34, 220, 178, Pal.Cyan, Pal.Magenta);
            PixelFont.DrawShadowed(c, "PAUSED", W / 2 - PixelFont.Measure("PAUSED", 3) / 2, 46, Pal.Cyan, Pal.Magenta, 3);
            DrawMenuItems(c, PauseItems, null, pauseSel, 84, 24, 1f, 2);
            DrawHint(c, "↑ ↓ CHOOSE   -   ENTER SELECT   -   ESC RESUME");
        }

        void DrawGameOver(PixelCanvas c)
        {
            float appear = Ease.OutBack(Mathf.Clamp01(StateTime / 0.35f));
            int py = Mathf.RoundToInt(Mathf.Lerp(-200f, 36f, appear));
            DrawPanel(c, 120, py, 240, 200, Pal.Red, Pal.Magenta);

            const string title = "FLATLINED";
            int tw = PixelFont.Measure(title, 3);
            bool glitch = Mathf.Repeat(time, 2.7f) < 0.12f;
            int seed = (int)(time * 25f);
            Func<int, int> shift = null;
            if (glitch) shift = row => ((row / 2 + seed) % 3 == 0) ? ((seed & 1) == 0 ? 3 : -3) : 0;
            PixelFont.DrawFancy(c, title, W / 2 - tw / 2 + 2, py + 12, 3, 1, r => Pal.A(Pal.Cyan, 130), Pal.Outline, false, shift);
            PixelFont.DrawFancy(c, title, W / 2 - tw / 2, py + 10, 3, 1, r => Pal.Lerp(Pal.Red, Pal.Magenta, r / 6f), Pal.Outline, true, shift);

            int y = py + 42;
            if (newRecord)
            {
                bool blink = ((int)(time * 6f) & 1) == 0;
                PixelFont.DrawCentered(c, "NEW RECORD!", W / 2, y, blink ? Pal.Yellow : Pal.White, 1, 2);
                c.GlowRect(W / 2 - 40, y, 80, 7, Pal.Yellow, 0.1f);
            }
            y += 14;
            StatRow(c, "SCORE", Mathf.RoundToInt(overScore).ToString("D6"), y, Pal.Yellow); y += 12;
            StatRow(c, "BEST", settings.Best(Game.Difficulty).ToString("D6"), y, Pal.Mist); y += 12;
            StatRow(c, "LENGTH", Game.Body.Count.ToString(), y, Pal.White); y += 12;
            StatRow(c, "FRUIT EATEN", Game.FruitsEaten.ToString(), y, Pal.White); y += 12;
            StatRow(c, "BEST COMBO", "X" + Game.BestCombo, y, Pal.Magenta); y += 12;
            int secs = Mathf.FloorToInt(runTime);
            StatRow(c, "LEVEL / TIME", Game.Level + "  /  " + (secs / 60) + ":" + (secs % 60).ToString("D2"), y, Pal.Cyan);
            c.Fill(140, py + 138, 200, 1, Pal.Dusk);
            DrawMenuItems(c, OverItems, null, overSel, py + 148, 16, StateTime * 1.5f);
            if (StateTime > 0.4f) DrawHint(c, "ENTER RETRY   -   ESC MAIN MENU");
        }

        void StatRow(PixelCanvas c, string label, string value, int y, Color32 col)
        {
            PixelFont.Draw(c, label, 146, y, Pal.Fog);
            PixelFont.DrawRight(c, value, 334, y, col);
        }

        // ================================================================== debug / capture hooks

        public void DebugPressConfirm() { Update(0f, new InputState { Confirm = true, Any = true }); }

        public void DebugStartRun()
        {
            StartRun();
        }

        public void DebugShowLevelUp()
        {
            ShowLevelUp(Game.Level + 1, true, FruitKind.Lemon);
        }

        public void DebugKill()
        {
            Game.DebugKill();
        }

        public void DebugPause()
        {
            if (State == UiState.Playing) EnterPause();
        }

        public void DebugOpen(UiState s)
        {
            if (s == UiState.Settings) settingsReturn = State == UiState.Paused ? UiState.Paused : UiState.Menu;
            SwitchState(s);
        }

        public void DebugPlaceFruitAhead(FruitKind kind)
        {
            Vector2Int c = Game.Body[0] + Game.Direction.Vec() * 2;
            if (Game.IsFreeForFruit(c)) Game.PlaceFruit(kind, c);
        }
    }
}
