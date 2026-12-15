using System;
using UnityEngine;

namespace BuppaFes.Waves
{
    [Serializable]
    public struct WaveSettings
    {
        [Tooltip("Delay before wave 1 and between waves (seconds).")]
        public float Intermission;

        [Tooltip("Enemies in wave 1.")] public int BaseCount;
        [Tooltip("Extra enemies per wave.")] public int CountPerWave;

        [Tooltip("Max simultaneously alive enemies in wave 1.")] public int BaseConcurrent;
        [Tooltip("Extra concurrent enemies per wave.")] public int ConcurrentPerWave;
        [Tooltip("Hard cap on simultaneously alive enemies.")] public int MaxConcurrent;

        [Tooltip("Spawns per second in wave 1.")] public float BaseSpawnRate;
        [Tooltip("Extra spawns per second per wave.")] public float SpawnRatePerWave;
        [Tooltip("Hard cap on spawns per second.")] public float MaxSpawnRate;

        public static WaveSettings Default => new WaveSettings
        {
            Intermission = 2.5f,
            BaseCount = 30,
            CountPerWave = 22,
            BaseConcurrent = 45,
            ConcurrentPerWave = 25,
            MaxConcurrent = 260,
            BaseSpawnRate = 9f,
            SpawnRatePerWave = 4f,
            MaxSpawnRate = 45f,
        };
    }

    public enum WavePhase
    {
        Idle,
        Intermission,
        Active,
    }

    /// <summary>
    /// Endless wave pacing: decides how many enemies to spawn each tick. Knows nothing about
    /// positions or GameObjects, so it can be tested in EditMode.
    /// A wave ends once every enemy it spawned has been killed.
    /// </summary>
    public sealed class WaveDirector
    {
        public WaveSettings Settings { get; }
        public int Wave { get; private set; }
        public WavePhase Phase { get; private set; } = WavePhase.Idle;
        public int SpawnedThisWave { get; private set; }
        public int KilledThisWave { get; private set; }
        public int TotalThisWave { get; private set; }
        public int RemainingThisWave => TotalThisWave - KilledThisWave;
        public float IntermissionRemaining => Phase == WavePhase.Intermission ? _timer : 0f;

        public event Action<int> WaveStarted;
        public event Action<int> WaveCleared;

        float _timer;
        float _spawnBudget;

        public WaveDirector(WaveSettings settings)
        {
            Settings = settings;
        }

        public static int CountForWave(in WaveSettings s, int wave) =>
            Mathf.Max(1, s.BaseCount + s.CountPerWave * (Mathf.Max(1, wave) - 1));

        public static int ConcurrentForWave(in WaveSettings s, int wave) =>
            Mathf.Clamp(s.BaseConcurrent + s.ConcurrentPerWave * (Mathf.Max(1, wave) - 1), 1, Mathf.Max(1, s.MaxConcurrent));

        public static float SpawnRateForWave(in WaveSettings s, int wave) =>
            Mathf.Min(s.BaseSpawnRate + s.SpawnRatePerWave * (Mathf.Max(1, wave) - 1), s.MaxSpawnRate);

        /// <summary>Begin from wave 1 after the intermission.</summary>
        public void Start()
        {
            Wave = 0;
            SpawnedThisWave = KilledThisWave = TotalThisWave = 0;
            BeginIntermission();
        }

        public void Stop()
        {
            Phase = WavePhase.Idle;
        }

        /// <param name="aliveCount">Enemies currently alive in the arena.</param>
        /// <returns>How many enemies to spawn this tick.</returns>
        public int Tick(float deltaTime, int aliveCount)
        {
            if (deltaTime < 0f) deltaTime = 0f;

            switch (Phase)
            {
                case WavePhase.Intermission:
                    _timer -= deltaTime;
                    if (_timer <= 0f) BeginWave();
                    return 0;

                case WavePhase.Active:
                    int left = TotalThisWave - SpawnedThisWave;
                    if (left <= 0) return 0;

                    _spawnBudget += SpawnRateForWave(Settings, Wave) * deltaTime;
                    int room = ConcurrentForWave(Settings, Wave) - aliveCount;
                    int n = Mathf.Min((int)_spawnBudget, Mathf.Min(left, Mathf.Max(0, room)));
                    if (n <= 0)
                    {
                        // Don't bank an unbounded burst while the arena is full.
                        _spawnBudget = Mathf.Min(_spawnBudget, 1f);
                        return 0;
                    }

                    _spawnBudget -= n;
                    SpawnedThisWave += n;
                    return n;

                default:
                    return 0;
            }
        }

        /// <summary>Report one enemy kill (only kills of enemies spawned by this director).</summary>
        public void NotifyKilled()
        {
            if (Phase != WavePhase.Active || KilledThisWave >= SpawnedThisWave) return;

            KilledThisWave++;
            if (KilledThisWave >= TotalThisWave)
            {
                WaveCleared?.Invoke(Wave);
                BeginIntermission();
            }
        }

        void BeginIntermission()
        {
            Phase = WavePhase.Intermission;
            _timer = Settings.Intermission;
        }

        void BeginWave()
        {
            Wave++;
            Phase = WavePhase.Active;
            SpawnedThisWave = 0;
            KilledThisWave = 0;
            TotalThisWave = CountForWave(Settings, Wave);
            _spawnBudget = 1f; // first enemy appears immediately
            WaveStarted?.Invoke(Wave);
        }
    }
}
