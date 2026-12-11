using UnityEngine;

namespace NeonByte
{
    /// <summary>What the visuals and the fruit rules need to know about the music.</summary>
    public interface IAudioFeed
    {
        float Bass { get; }
        float Mid { get; }
        float High { get; }
        float Level { get; }
        /// <summary>0..1 position inside the current beat.</summary>
        float BeatPhase { get; }
        /// <summary>1 on the beat, decaying toward 0 before the next one.</summary>
        float BeatPulse { get; }
        /// <summary>Increments on every half beat.</summary>
        int HalfBeatSerial { get; }
        /// <summary>True when the most recent half-beat tick was a full beat.</summary>
        bool LastTickOnBeat { get; }
        /// <summary>Spectrum bands for the equalizer, 0..1 each.</summary>
        float[] Bands { get; }
        float Bpm { get; }
    }

    public enum Sfx
    {
        Eat, EatGolden, LevelUp, Die, Turn, UiMove, UiSelect, UiBack, Tick, Go, Glitch, Alarm, Expire, Spawn, NewRecord
    }

    public interface ISfxPlayer
    {
        void Play(Sfx id, float pitch = 1f, float volume = 1f);
    }

    public interface IMusicControl
    {
        /// <summary>Muffles and ducks the music (pause menu, game over).</summary>
        void SetMuffled(bool on);
        /// <summary>Tape-stop style pitch dip when the snake dies.</summary>
        void DeathDip();
        void ClearDip();
        /// <summary>Starts the song from the beginning (called when a run starts).</summary>
        void StartSong();
        /// <summary>Stops the song (back to the menus).</summary>
        void StopSong();
    }

    /// <summary>A silent, deterministic stand-in: a 135 BPM clock with synthetic levels.</summary>
    public sealed class FakeAudioFeed : IAudioFeed, ISfxPlayer, IMusicControl
    {
        public const float DefaultBpm = 134.97f;
        float time;
        int lastHalf = int.MinValue;
        readonly float[] bands = new float[24];

        public float Bass { get; private set; }
        public float Mid { get; private set; }
        public float High { get; private set; }
        public float Level { get; private set; }
        public float BeatPhase { get; private set; }
        public float BeatPulse { get; private set; }
        public int HalfBeatSerial { get; private set; }
        public bool LastTickOnBeat { get; private set; }
        public float[] Bands { get { return bands; } }
        public float Bpm { get { return DefaultBpm; } }

        public void Update(float dt)
        {
            time += dt;
            float beatPos = time * DefaultBpm / 60f;
            int half = Mathf.FloorToInt(beatPos * 2f);
            if (half != lastHalf)
            {
                if (lastHalf != int.MinValue) HalfBeatSerial++;
                lastHalf = half;
                LastTickOnBeat = (half & 1) == 0;
            }
            BeatPhase = beatPos - Mathf.Floor(beatPos);
            BeatPulse = Mathf.Exp(-BeatPhase * 6f);
            Bass = 0.35f + 0.6f * BeatPulse;
            Mid = 0.5f + 0.25f * Mathf.Sin(time * 1.7f);
            High = 0.4f + 0.3f * Mathf.Sin(time * 3.1f + 1f);
            Level = 0.55f + 0.3f * BeatPulse;
            for (int i = 0; i < bands.Length; i++)
            {
                float shape = 1f - i / (float)bands.Length * 0.6f;
                bands[i] = Mathf.Clamp01(shape * (0.35f + 0.35f * Mathf.Sin(time * (2f + i * 0.37f) + i) + 0.3f * BeatPulse));
            }
        }

        public void Play(Sfx id, float pitch = 1f, float volume = 1f) { }
        public void SetMuffled(bool on) { }
        public void DeathDip() { }
        public void ClearDip() { }
        public void StartSong() { }
        public void StopSong() { }
    }
}
