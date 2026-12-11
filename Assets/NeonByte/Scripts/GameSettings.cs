using UnityEngine;

namespace NeonByte
{
    /// <summary>Player options and best scores, persisted with PlayerPrefs.</summary>
    public sealed class GameSettings
    {
        public float Music = 0.8f;
        public float Sfx = 0.8f;
        public bool Crt = true;
        public bool Shake = true;
        public Difficulty Difficulty = Difficulty.Normal;

        readonly int[] best = new int[3];
        readonly bool persist;

        public GameSettings(bool persist)
        {
            this.persist = persist;
            if (persist) Load();
        }

        public int Best(Difficulty d) { return best[(int)d]; }

        /// <summary>Stores the score if it beats the best for that difficulty. Returns true on a new record.</summary>
        public bool SubmitScore(Difficulty d, int score)
        {
            if (score <= best[(int)d]) return false;
            best[(int)d] = score;
            Save();
            return true;
        }

        public void Load()
        {
            Music = Mathf.Clamp01(PlayerPrefs.GetFloat("nb.music", 0.8f));
            Sfx = Mathf.Clamp01(PlayerPrefs.GetFloat("nb.sfx", 0.8f));
            Crt = PlayerPrefs.GetInt("nb.crt", 1) == 1;
            Shake = PlayerPrefs.GetInt("nb.shake", 1) == 1;
            Difficulty = (Difficulty)Mathf.Clamp(PlayerPrefs.GetInt("nb.diff", 1), 0, 2);
            for (int i = 0; i < best.Length; i++) best[i] = PlayerPrefs.GetInt("nb.best." + i, 0);
        }

        public void Save()
        {
            if (!persist) return;
            PlayerPrefs.SetFloat("nb.music", Music);
            PlayerPrefs.SetFloat("nb.sfx", Sfx);
            PlayerPrefs.SetInt("nb.crt", Crt ? 1 : 0);
            PlayerPrefs.SetInt("nb.shake", Shake ? 1 : 0);
            PlayerPrefs.SetInt("nb.diff", (int)Difficulty);
            for (int i = 0; i < best.Length; i++) PlayerPrefs.SetInt("nb.best." + i, best[i]);
            PlayerPrefs.Save();
        }
    }
}
