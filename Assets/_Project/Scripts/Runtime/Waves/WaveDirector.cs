using System;
using BuppaFes.Enemies;
using UnityEngine;

namespace BuppaFes.Waves
{
    [Serializable]
    public struct WaveSettings
    {
        [Tooltip("Delay before wave 1 and between waves (seconds). Covers the WAVE CLEAR! beat.")]
        public float Intermission;

        [Header("Grunts")]
        [Tooltip("Grunts in wave 1.")] public int BaseCount;
        [Tooltip("Extra grunts per wave.")] public int CountPerWave;

        [Header("Dash")]
        public int DashFromWave;
        public int DashBase;
        public int DashPerWave;

        [Header("Deka")]
        public int DekaFromWave;
        public int DekaBase;
        public int DekaPerWave;
        public int MaxDeka;

        [Header("Boss")]
        [Tooltip("Every Nth wave is a boss wave (0 = never).")]
        public int BossEvery;
        [Tooltip("Escort size on boss waves, as a fraction of a normal wave.")]
        [Range(0f, 1f)] public float BossEscortScale;
        [Tooltip("Seconds into a boss wave before the boss drops in.")]
        public float BossDelay;
        [Tooltip("Extra boss hit points per previous boss (0.5 = +50% each time).")]
        public float BossHpPerBoss;
        [Tooltip("Share of the escort's chargers left out on a boss wave (1 = none come: dodging the boss and a charger at once is where early runs died).")]
        [Range(0f, 1f)] public float BossWaveDashCut;

        [Header("Pacing")]
        [Tooltip("Max simultaneously alive enemies in wave 1.")] public int BaseConcurrent;
        [Tooltip("Extra concurrent enemies per wave.")] public int ConcurrentPerWave;
        [Tooltip("Hard cap on simultaneously alive enemies.")] public int MaxConcurrent;

        [Tooltip("Spawns per second in wave 1.")] public float BaseSpawnRate;
        [Tooltip("Extra spawns per second per wave.")] public float SpawnRatePerWave;
        [Tooltip("Hard cap on spawns per second.")] public float MaxSpawnRate;

        [Tooltip("Enemy walking speed grows by this fraction per wave.")] public float SpeedPerWave;
        public float MaxSpeedScale;

        [Tooltip("Body-slam damage grows by this fraction per wave (outpaces healing from kills).")] public float DamagePerWave;
        public float MaxDamageScale;
        [Tooltip("The first waves hit softer while the player finds their feet: wave 1 takes EarlyDamageScale, rising evenly to full strength at wave EarlyWaves + 1.")]
        public int EarlyWaves;
        [Range(0f, 1f)] public float EarlyDamageScale;
        [Tooltip("From this wave on, damage grows by LateDamagePerWave more per wave, so a long run ends instead of dragging on (0 = off).")]
        public int LateFromWave;
        public float LateDamagePerWave;
        [Tooltip("From LateFromWave on, the health a kill gives back shrinks by this fraction per wave (down to MinHealScale). Bombs and fever kill by the hundred late on, and full healing kept the best runs going forever.")]
        public float LateHealCutPerWave;
        [Range(0f, 1f)] public float MinHealScale;

        public static WaveSettings Default => new WaveSettings
        {
            Intermission = 3.5f,
            BaseCount = 26,
            CountPerWave = 16,
            DashFromWave = 2,
            DashBase = 4,
            DashPerWave = 4,
            DekaFromWave = 3,
            DekaBase = 1,
            DekaPerWave = 1,
            MaxDeka = 10,
            BossEvery = 4,
            BossEscortScale = 0.5f,
            BossDelay = 2.5f,
            BossHpPerBoss = 0.6f,
            BossWaveDashCut = 1f,
            BaseConcurrent = 45,
            ConcurrentPerWave = 18,
            MaxConcurrent = 240,
            BaseSpawnRate = 9f,
            SpawnRatePerWave = 5f,
            MaxSpawnRate = 45f,
            SpeedPerWave = 0.04f,
            MaxSpeedScale = 1.6f,
            DamagePerWave = 0.05f,
            MaxDamageScale = 4f,
            EarlyWaves = 3,
            EarlyDamageScale = 0.35f,
            LateFromWave = 12,
            LateDamagePerWave = 0.15f,
            LateHealCutPerWave = 0.12f,
            MinHealScale = 0.25f,
        };
    }

    /// <summary>How many of each kind a wave holds.</summary>
    public struct WaveComposition
    {
        public int Zako;
        public int Dash;
        public int Deka;
        public int Boss;

        public readonly int Total => Zako + Dash + Deka + Boss;

        public readonly int Of(EnemyKind kind) => kind switch
        {
            EnemyKind.Dash => Dash,
            EnemyKind.Deka => Deka,
            EnemyKind.Boss => Boss,
            _ => Zako,
        };
    }

    public enum WavePhase
    {
        Idle,
        Intermission,
        Active,
    }

    /// <summary>
    /// Endless wave pacing: decides how many enemies of which kind to spawn each tick, and when the
    /// boss drops in. Knows nothing about positions or GameObjects, so it can be tested in EditMode.
    /// A wave ends once every enemy it spawned (boss included) has been killed.
    /// </summary>
    public sealed class WaveDirector
    {
        public WaveSettings Settings { get; }
        public int Wave { get; private set; }
        public WavePhase Phase { get; private set; } = WavePhase.Idle;
        public WaveComposition Composition { get; private set; }
        public int SpawnedThisWave { get; private set; }
        public int KilledThisWave { get; private set; }
        public int TotalThisWave { get; private set; }
        public int RemainingThisWave => TotalThisWave - KilledThisWave;
        public float IntermissionRemaining => Phase == WavePhase.Intermission ? _timer : 0f;
        /// <summary>Seconds since the current wave started.</summary>
        public float WaveTime { get; private set; }
        /// <summary>Bosses spawned so far this run.</summary>
        public int BossesSpawned { get; private set; }

        public bool IsBossWave => Composition.Boss > 0;
        /// <summary>True when the boss of this wave should be spawned now (call <see cref="TakeBoss"/>).</summary>
        public bool BossDue => Phase == WavePhase.Active && _left[(int)EnemyKind.Boss] > 0 && WaveTime >= Settings.BossDelay;
        /// <summary>Walking-speed multiplier for enemies spawned in the current wave.</summary>
        public float SpeedScale => SpeedScaleForWave(Settings, Wave);
        /// <summary>Body-slam damage multiplier for the current wave.</summary>
        public float DamageScale => DamageScaleForWave(Settings, Wave);
        /// <summary>Multiplier on the health a kill gives back in the current wave.</summary>
        public float HealScale => HealScaleForWave(Settings, Wave);
        /// <summary>Hit-point multiplier for the next boss.</summary>
        public float BossHpScale => 1f + Settings.BossHpPerBoss * BossesSpawned;

        public event Action<int> WaveStarted;
        public event Action<int> WaveCleared;

        readonly int[] _left = new int[EnemyKinds.Count];
        float _timer;
        float _spawnBudget;

        public WaveDirector(WaveSettings settings)
        {
            Settings = settings;
        }

        public static bool IsBossWaveNumber(in WaveSettings s, int wave) => s.BossEvery > 0 && wave > 0 && wave % s.BossEvery == 0;

        public static WaveComposition CompositionForWave(in WaveSettings s, int wave)
        {
            wave = Mathf.Max(1, wave);
            var c = new WaveComposition
            {
                Zako = Mathf.Max(0, s.BaseCount + s.CountPerWave * (wave - 1)),
                Dash = s.DashFromWave > 0 && wave >= s.DashFromWave ? Mathf.Max(0, s.DashBase + s.DashPerWave * (wave - s.DashFromWave)) : 0,
                Deka = s.DekaFromWave > 0 && wave >= s.DekaFromWave
                    ? Mathf.Clamp(s.DekaBase + s.DekaPerWave * (wave - s.DekaFromWave), 0, Mathf.Max(0, s.MaxDeka))
                    : 0,
            };

            if (IsBossWaveNumber(s, wave))
            {
                c.Zako = Mathf.RoundToInt(c.Zako * s.BossEscortScale);
                c.Dash = Mathf.RoundToInt(c.Dash * s.BossEscortScale * (1f - Mathf.Clamp01(s.BossWaveDashCut)));
                c.Deka = Mathf.RoundToInt(c.Deka * s.BossEscortScale);
                c.Boss = 1;
            }

            if (c.Total == 0) c.Zako = 1;
            return c;
        }

        public static int CountForWave(in WaveSettings s, int wave) => CompositionForWave(s, wave).Total;

        public static int ConcurrentForWave(in WaveSettings s, int wave) =>
            Mathf.Clamp(s.BaseConcurrent + s.ConcurrentPerWave * (Mathf.Max(1, wave) - 1), 1, Mathf.Max(1, s.MaxConcurrent));

        public static float SpawnRateForWave(in WaveSettings s, int wave) =>
            Mathf.Min(s.BaseSpawnRate + s.SpawnRatePerWave * (Mathf.Max(1, wave) - 1), s.MaxSpawnRate);

        public static float SpeedScaleForWave(in WaveSettings s, int wave) =>
            Mathf.Clamp(1f + s.SpeedPerWave * (Mathf.Max(1, wave) - 1), 0.1f, Mathf.Max(1f, s.MaxSpeedScale));

        public static float DamageScaleForWave(in WaveSettings s, int wave)
        {
            wave = Mathf.Max(1, wave);
            float late = s.LateFromWave > 0 ? s.LateDamagePerWave * Mathf.Max(0, wave - s.LateFromWave) : 0f;
            float ramp = Mathf.Clamp(1f + s.DamagePerWave * (wave - 1) + late, 0.1f, Mathf.Max(1f, s.MaxDamageScale));
            if (s.EarlyWaves > 0 && wave <= s.EarlyWaves)
                ramp *= Mathf.Lerp(Mathf.Clamp01(s.EarlyDamageScale), 1f, (wave - 1) / (float)s.EarlyWaves);
            return ramp;
        }

        public static float HealScaleForWave(in WaveSettings s, int wave)
        {
            if (s.LateFromWave <= 0 || wave <= s.LateFromWave) return 1f;
            return Mathf.Max(Mathf.Clamp01(s.MinHealScale), 1f - s.LateHealCutPerWave * (wave - s.LateFromWave));
        }

        /// <summary>Begin from wave 1 after the intermission.</summary>
        public void Start()
        {
            Wave = 0;
            BossesSpawned = 0;
            SpawnedThisWave = KilledThisWave = TotalThisWave = 0;
            Array.Clear(_left, 0, _left.Length);
            BeginIntermission();
        }

        public void Stop()
        {
            Phase = WavePhase.Idle;
        }

        /// <param name="aliveCount">Enemies currently alive in the arena.</param>
        /// <returns>How many regular (non-boss) enemies to spawn this tick. Ask <see cref="TakeKind"/> for each.</returns>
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
                    WaveTime += deltaTime;
                    int left = TotalThisWave - Composition.Boss - (SpawnedThisWave - (Composition.Boss - _left[(int)EnemyKind.Boss]));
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

        /// <summary>
        /// Pick the kind of the next regular spawn, weighted by how many of each are still to come.
        /// </summary>
        /// <param name="random01">A random number in [0, 1).</param>
        public EnemyKind TakeKind(float random01)
        {
            int total = _left[0] + _left[1] + _left[2];
            if (total <= 0) return EnemyKind.Zako;

            int pick = Mathf.Clamp((int)(random01 * total), 0, total - 1);
            for (int k = 0; k < 3; k++)
            {
                if (pick < _left[k])
                {
                    _left[k]--;
                    return (EnemyKind)k;
                }
                pick -= _left[k];
            }
            _left[0] = Mathf.Max(0, _left[0] - 1);
            return EnemyKind.Zako;
        }

        /// <summary>Mark this wave's boss as spawned. Returns false if there is no boss due.</summary>
        public bool TakeBoss()
        {
            if (!BossDue) return false;
            _left[(int)EnemyKind.Boss]--;
            SpawnedThisWave++;
            BossesSpawned++;
            return true;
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
            WaveTime = 0f;
            SpawnedThisWave = 0;
            KilledThisWave = 0;
            Composition = CompositionForWave(Settings, Wave);
            TotalThisWave = Composition.Total;
            for (int k = 0; k < EnemyKinds.Count; k++) _left[k] = Composition.Of((EnemyKind)k);
            _spawnBudget = 1f; // first enemy appears immediately
            WaveStarted?.Invoke(Wave);
        }
    }
}
