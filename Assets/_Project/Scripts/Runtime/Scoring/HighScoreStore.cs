using UnityEngine;

namespace BuppaFes.Scoring
{
    /// <summary>Key-value persistence used by <see cref="HighScoreStore"/> (PlayerPrefs in the game,
    /// an in-memory dictionary in tests).</summary>
    public interface IScoreStorage
    {
        bool HasKey(string key);
        int GetInt(string key, int fallback);
        void SetInt(string key, int value);
        /// <summary>Flush to disk (on WebGL: to the browser's IndexedDB).</summary>
        void Save();
    }

    /// <summary>
    /// PlayerPrefs storage. Desktop builds write the OS preferences (macOS plist, Windows registry);
    /// WebGL writes a file in the browser's IndexedDB that <see cref="PlayerPrefs.Save"/> syncs right
    /// away, so the record survives a page reload or browser restart on the same site.
    /// </summary>
    public sealed class PlayerPrefsScoreStorage : IScoreStorage
    {
        public bool HasKey(string key) => PlayerPrefs.HasKey(key);
        public int GetInt(string key, int fallback) => PlayerPrefs.GetInt(key, fallback);
        public void SetInt(string key, int value) => PlayerPrefs.SetInt(key, value);
        public void Save() => PlayerPrefs.Save();
    }

    /// <summary>
    /// The local best score (and the run stats that came with it). Loaded once at start-up;
    /// <see cref="Submit"/> writes and flushes immediately when a run beats it, so closing the tab
    /// or quitting right after the result screen never loses a record.
    /// </summary>
    public sealed class HighScoreStore
    {
        public const string BestKey = "BuppaFes.HighScore.v1";
        public const string BestKillsKey = "BuppaFes.HighScore.v1.Kills";
        public const string BestWaveKey = "BuppaFes.HighScore.v1.Wave";

        readonly IScoreStorage _storage;

        public int Best { get; private set; }
        public int BestKills { get; private set; }
        public int BestWave { get; private set; }

        public HighScoreStore(IScoreStorage storage)
        {
            _storage = storage;
            Load();
        }

        public void Load()
        {
            // Never trust stored data blindly: a hand-edited or corrupt value reads as no record.
            Best = Mathf.Max(0, _storage.GetInt(BestKey, 0));
            BestKills = Mathf.Max(0, _storage.GetInt(BestKillsKey, 0));
            BestWave = Mathf.Max(0, _storage.GetInt(BestWaveKey, 0));
        }

        /// <returns>True when <paramref name="score"/> is a new record (strictly higher, and above 0).</returns>
        public bool Submit(int score, int kills, int wave)
        {
            if (score <= Best) return false;
            Best = score;
            BestKills = Mathf.Max(0, kills);
            BestWave = Mathf.Max(0, wave);
            _storage.SetInt(BestKey, Best);
            _storage.SetInt(BestKillsKey, BestKills);
            _storage.SetInt(BestWaveKey, BestWave);
            _storage.Save();
            return true;
        }
    }
}
