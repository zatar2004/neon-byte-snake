using System;
using UnityEngine;

namespace NeonByte
{
    /// <summary>
    /// Procedural chiptune sound effects (no audio files). Every clip gets 5 ms fades so nothing clicks.
    /// </summary>
    public static class SfxSynth
    {
        public const int Rate = 44100;

        enum Wave { Sine, Square, Triangle, Noise }

        static uint noiseState = 0x1234567u;

        public static AudioClip[] BuildAll()
        {
            int n = Enum.GetValues(typeof(Sfx)).Length;
            var clips = new AudioClip[n];
            for (int i = 0; i < n; i++)
            {
                float[] data = Render((Sfx)i);
                Finish(data);
                var clip = AudioClip.Create("sfx_" + (Sfx)i, data.Length, 1, Rate, false);
                clip.SetData(data, 0);
                clips[i] = clip;
            }
            return clips;
        }

        /// <summary>Raw samples for one effect (exposed for tests).</summary>
        public static float[] Render(Sfx id)
        {
            float[] b;
            switch (id)
            {
                case Sfx.Eat:
                    b = Buf(0.12f);
                    Tone(b, 0f, 0.10f, 880f, 1320f, Wave.Sine, 0.55f, 0.5f, 3.5f);
                    Tone(b, 0f, 0.09f, 880f, 1320f, Wave.Square, 0.14f, 0.25f, 5f);
                    break;
                case Sfx.EatGolden:
                    b = Buf(0.36f);
                    float[] arp = { 784f, 988f, 1175f, 1568f, 1976f };
                    for (int i = 0; i < arp.Length; i++) Tone(b, i * 0.055f, 0.12f, arp[i], arp[i], Wave.Square, 0.22f, 0.5f, 4f);
                    Tone(b, 0f, 0.34f, 2349f, 2637f, Wave.Sine, 0.12f, 0.5f, 3f);
                    break;
                case Sfx.LevelUp:
                    b = Buf(0.62f);
                    Tone(b, 0.00f, 0.14f, 523.25f, 523.25f, Wave.Square, 0.22f, 0.5f, 2.5f);
                    Tone(b, 0.12f, 0.14f, 659.25f, 659.25f, Wave.Square, 0.22f, 0.5f, 2.5f);
                    Tone(b, 0.24f, 0.14f, 783.99f, 783.99f, Wave.Square, 0.22f, 0.5f, 2.5f);
                    Tone(b, 0.36f, 0.26f, 1046.5f, 1046.5f, Wave.Square, 0.24f, 0.5f, 2f);
                    Tone(b, 0.00f, 0.60f, 1046.5f, 2093f, Wave.Sine, 0.10f, 0.5f, 2f);
                    break;
                case Sfx.Die:
                    b = Buf(0.75f);
                    Tone(b, 0f, 0.70f, 440f, 55f, Wave.Square, 0.32f, 0.5f, 1.6f);
                    Tone(b, 0f, 0.30f, 0f, 0f, Wave.Noise, 0.38f, 0.5f, 4f);
                    Tone(b, 0.05f, 0.5f, 220f, 40f, Wave.Triangle, 0.3f, 0.5f, 2f);
                    break;
                case Sfx.Turn:
                    b = Buf(0.03f);
                    Tone(b, 0f, 0.022f, 0f, 0f, Wave.Noise, 0.10f, 0.5f, 9f);
                    Tone(b, 0f, 0.025f, 1600f, 1400f, Wave.Sine, 0.08f, 0.5f, 8f);
                    break;
                case Sfx.UiMove:
                    b = Buf(0.05f);
                    Tone(b, 0f, 0.04f, 660f, 700f, Wave.Square, 0.16f, 0.5f, 6f);
                    Tone(b, 0f, 0.015f, 0f, 0f, Wave.Noise, 0.08f, 0.5f, 10f);
                    break;
                case Sfx.UiSelect:
                    b = Buf(0.13f);
                    Tone(b, 0f, 0.06f, 660f, 660f, Wave.Square, 0.2f, 0.5f, 3f);
                    Tone(b, 0.055f, 0.07f, 990f, 990f, Wave.Square, 0.2f, 0.5f, 3f);
                    break;
                case Sfx.UiBack:
                    b = Buf(0.13f);
                    Tone(b, 0f, 0.06f, 990f, 990f, Wave.Square, 0.18f, 0.5f, 3f);
                    Tone(b, 0.055f, 0.07f, 660f, 660f, Wave.Square, 0.18f, 0.5f, 3f);
                    break;
                case Sfx.Tick:
                    b = Buf(0.1f);
                    Tone(b, 0f, 0.09f, 440f, 440f, Wave.Square, 0.24f, 0.5f, 3f);
                    break;
                case Sfx.Go:
                    b = Buf(0.28f);
                    Tone(b, 0f, 0.26f, 880f, 880f, Wave.Square, 0.24f, 0.5f, 2f);
                    Tone(b, 0f, 0.26f, 1760f, 1760f, Wave.Sine, 0.12f, 0.5f, 2f);
                    break;
                case Sfx.Glitch:
                    b = Buf(0.18f);
                    var r = new System.Random(7);
                    for (int i = 0; i < 6; i++)
                    {
                        float f = 200f + (float)r.NextDouble() * 1800f;
                        Tone(b, i * 0.028f, 0.03f, f, f * 0.7f, Wave.Square, 0.16f, 0.3f, 2f);
                    }
                    Tone(b, 0f, 0.16f, 0f, 0f, Wave.Noise, 0.08f, 0.5f, 6f);
                    break;
                case Sfx.Alarm:
                    b = Buf(0.12f);
                    Tone(b, 0f, 0.045f, 1200f, 1500f, Wave.Sine, 0.18f, 0.5f, 2f);
                    Tone(b, 0.06f, 0.045f, 1200f, 1500f, Wave.Sine, 0.18f, 0.5f, 2f);
                    break;
                case Sfx.Expire:
                    b = Buf(0.28f);
                    Tone(b, 0f, 0.26f, 620f, 180f, Wave.Square, 0.18f, 0.5f, 2.5f);
                    break;
                case Sfx.Spawn:
                    b = Buf(0.08f);
                    Tone(b, 0f, 0.07f, 500f, 900f, Wave.Sine, 0.12f, 0.5f, 4f);
                    break;
                default: // NewRecord
                    b = Buf(0.7f);
                    float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f, 1318.5f, 1568f };
                    for (int i = 0; i < notes.Length; i++) Tone(b, i * 0.07f, 0.2f, notes[i], notes[i], Wave.Square, 0.18f, 0.5f, 3f);
                    break;
            }
            return b;
        }

        static float[] Buf(float seconds)
        {
            return new float[Mathf.CeilToInt(seconds * Rate)];
        }

        static void Tone(float[] b, float start, float dur, float f0, float f1, Wave wave, float vol, float duty, float decay)
        {
            int s0 = Mathf.RoundToInt(start * Rate);
            int n = Mathf.RoundToInt(dur * Rate);
            double phase = 0.0;
            int fade = Mathf.Max(1, (int)(0.005f * Rate));
            for (int i = 0; i < n && s0 + i < b.Length; i++)
            {
                float t = i / (float)n;
                float f = f0 * Mathf.Pow(f1 / Mathf.Max(1f, f0), t);
                if (f0 <= 0f) f = 0f;
                phase += f / Rate;
                float ph = (float)(phase - Math.Floor(phase));
                float v;
                switch (wave)
                {
                    case Wave.Sine: v = Mathf.Sin(ph * Mathf.PI * 2f); break;
                    case Wave.Square: v = ph < duty ? 1f : -1f; break;
                    case Wave.Triangle: v = 1f - 4f * Mathf.Abs(ph - 0.5f); break;
                    default: v = NextNoise(); break;
                }
                float env = Mathf.Exp(-t * decay);
                if (i < fade) env *= i / (float)fade;
                if (n - i < fade) env *= (n - i) / (float)fade;
                b[s0 + i] += v * vol * env;
            }
        }

        static float NextNoise()
        {
            noiseState ^= noiseState << 13;
            noiseState ^= noiseState >> 17;
            noiseState ^= noiseState << 5;
            return (noiseState / (float)uint.MaxValue) * 2f - 1f;
        }

        /// <summary>Soft-clips and applies the global 5 ms fade-in/out.</summary>
        static void Finish(float[] b)
        {
            int fade = Mathf.Min(b.Length / 2, (int)(0.005f * Rate));
            for (int i = 0; i < b.Length; i++)
            {
                float v = (float)Math.Tanh(b[i] * 1.2f);
                if (i < fade) v *= i / (float)fade;
                if (b.Length - i <= fade) v *= (b.Length - i - 1) / (float)fade;
                b[i] = v;
            }
        }
    }
}
