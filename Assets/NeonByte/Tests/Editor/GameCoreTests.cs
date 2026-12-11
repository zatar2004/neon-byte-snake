using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace NeonByte.Tests
{
    public class GameCoreTests
    {
        PixelCanvas canvas;
        FakeAudioFeed feed;
        GameCore core;
        const float Dt = 1f / 60f;

        [SetUp]
        public void SetUp()
        {
            canvas = new PixelCanvas(GameCore.W, GameCore.H);
            feed = new FakeAudioFeed();
            core = new GameCore(canvas, new GameSettings(false), feed, feed, feed, 5);
        }

        void Run(float seconds)
        {
            int frames = Mathf.Max(1, Mathf.RoundToInt(seconds / Dt));
            for (int i = 0; i < frames; i++)
            {
                feed.Update(Dt);
                core.Update(Dt, InputState.None);
                core.Render();
            }
        }

        void Press(InputState s)
        {
            feed.Update(Dt);
            core.Update(Dt, s);
            core.Render();
        }

        int DistinctColors()
        {
            var set = new HashSet<int>();
            foreach (var p in canvas.Px) set.Add(p.r << 16 | p.g << 8 | p.b);
            return set.Count;
        }

        [Test]
        public void BootsIntoTitleAndRendersARichFrame()
        {
            Run(1f);
            Assert.AreEqual(UiState.Title, core.State);
            Assert.Greater(DistinctColors(), 40, "the title frame should be far from a flat color");
        }

        [Test]
        public void FullLoop_TitleMenuPlayPauseDieGameOverRetry()
        {
            Run(0.5f);
            Press(new InputState { Any = true, Confirm = true });
            Assert.AreEqual(UiState.Menu, core.State);
            Run(0.4f);
            Press(new InputState { Confirm = true });   // PLAY
            Run(0.4f);
            Assert.AreEqual(UiState.Countdown, core.State);
            Run(2.5f);
            Assert.AreEqual(UiState.Playing, core.State);

            core.DebugAutopilot = true;
            Run(3f);
            Press(new InputState { Pause = true });
            Assert.AreEqual(UiState.Paused, core.State);
            int steps = core.Game.Steps;
            Run(1f);
            Assert.AreEqual(steps, core.Game.Steps, "the snake must not move while paused");
            Press(new InputState { Pause = true });
            Assert.AreEqual(UiState.Playing, core.State);

            core.DebugKill();
            Run(0.1f);
            Assert.AreEqual(UiState.Dying, core.State);
            Run(2.2f);
            Assert.AreEqual(UiState.GameOver, core.State);

            Run(0.5f);
            Press(new InputState { Confirm = true });   // RETRY
            Run(0.4f);
            Assert.AreEqual(UiState.Countdown, core.State);
            Assert.AreEqual(0, core.Game.Score, "a retry starts a clean run");
            Assert.AreEqual(4, core.Game.Body.Count);
            Assert.IsTrue(core.Game.Alive);
        }

        [Test]
        public void SettingsAndHowToOpenAndClose()
        {
            Press(new InputState { Any = true });
            Run(0.4f);
            Press(new InputState { Down = true });
            Press(new InputState { Down = true });
            Press(new InputState { Confirm = true });
            Run(0.4f);
            Assert.AreEqual(UiState.Settings, core.State);
            Press(new InputState { Back = true });
            Run(0.4f);
            Assert.AreEqual(UiState.Menu, core.State);
            Press(new InputState { Down = true });
            Press(new InputState { Confirm = true });
            Run(0.4f);
            Assert.AreEqual(UiState.HowTo, core.State);
            Press(new InputState { Back = true });
            Run(0.4f);
            Assert.AreEqual(UiState.Menu, core.State);
        }

        [Test]
        public void AttractModeRunsForThirtySecondsWithoutErrors()
        {
            Run(30f);
            Assert.AreEqual(UiState.Title, core.State);
            Assert.Greater(core.Game.Steps, 100);
        }

        /// <summary>An audio feed whose beat clock never ticks (e.g. no audio device).</summary>
        sealed class FrozenFeed : IAudioFeed, ISfxPlayer, IMusicControl
        {
            readonly float[] bands = new float[24];
            public float Bass { get { return 0f; } }
            public float Mid { get { return 0f; } }
            public float High { get { return 0f; } }
            public float Level { get { return 0f; } }
            public float BeatPhase { get { return 0.5f; } }
            public float BeatPulse { get { return 0f; } }
            public int HalfBeatSerial { get { return 7; } }
            public bool LastTickOnBeat { get { return true; } }
            public float[] Bands { get { return bands; } }
            public float Bpm { get { return 134.97f; } }
            public void Play(Sfx id, float pitch = 1f, float volume = 1f) { }
            public void SetMuffled(bool on) { }
            public void DeathDip() { }
            public void ClearDip() { }
            public void StartSong() { }
            public void StopSong() { }
        }

        [Test]
        public void Countdown_FinishesEvenIfTheBeatClockStalls()
        {
            var frozen = new FrozenFeed();
            var c = new GameCore(new PixelCanvas(GameCore.W, GameCore.H), new GameSettings(false), frozen, frozen, frozen, 3);
            c.DebugStartRun();
            for (int i = 0; i < 60 * 5; i++) c.Update(Dt, InputState.None);
            Assert.AreEqual(UiState.Playing, c.State);
        }

        [Test]
        public void Countdown_CanBePaused()
        {
            core.DebugStartRun();
            Run(0.5f);
            Assert.AreEqual(UiState.Countdown, core.State);
            Press(new InputState { Pause = true, Back = true });
            Assert.AreEqual(UiState.Paused, core.State);
            Press(new InputState { Back = true });
            Assert.AreEqual(UiState.Playing, core.State);
        }

        [Test]
        public void SfxSynth_RendersEveryEffect()
        {
            foreach (Sfx id in System.Enum.GetValues(typeof(Sfx)))
            {
                float[] data = SfxSynth.Render(id);
                Assert.Greater(data.Length, 100, id.ToString());
                float peak = 0f;
                foreach (float v in data) peak = Mathf.Max(peak, Mathf.Abs(v));
                Assert.Greater(peak, 0.01f, id + " should not be silent");
            }
        }
    }
}
