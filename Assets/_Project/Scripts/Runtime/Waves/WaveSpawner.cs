using System;
using BuppaFes.Core;
using BuppaFes.Enemies;
using UnityEngine;

namespace BuppaFes.Waves
{
    /// <summary>
    /// Turns <see cref="WaveDirector"/> decisions into enemies: packs of robots that pour in from
    /// the four sides of the plaza, and a boss that drops out of the sky every few waves (it is far
    /// too tall for the gates).
    /// </summary>
    public sealed class WaveSpawner : MonoBehaviour
    {
        public const int DirectorTag = 1;

        [SerializeField] WaveSettings settings = WaveSettings.Default;
        [SerializeField] EnemySystem enemies;

        [Header("Placement")]
        [SerializeField] float spawnRadius = 25.5f;
        [SerializeField] float packSpread = 3.2f;
        [SerializeField] Vector2Int packSize = new Vector2Int(5, 10);
        [Tooltip("Random angle (degrees) added to the four gate directions.")]
        [SerializeField] float gateJitter = 35f;
        [SerializeField] float minDistanceFromPlayer = 9f;

        [Header("Boss drop")]
        [Tooltip("How far from the player the boss lands (towards the middle of the plaza).")]
        [SerializeField] float bossLandingDistance = 12f;
        [SerializeField] float bossLandingMaxRadius = 17f;

        [Header("Banners")]
        [SerializeField] string waveClearText = "WAVE CLEAR!";
        [SerializeField] string bossWarningText = "!! BOSS !!";

        public WaveDirector Director { get; private set; }
        public int Wave => Director.Wave;

        public event Action<int> WaveStarted;
        public event Action<int> WaveCleared;
        /// <summary>A boss has been launched (it is still in the sky).</summary>
        public event Action<int> BossIncoming;

        float _packAngle;
        int _packLeft;

        void Awake()
        {
            if (enemies == null) enemies = FindAnyObjectByType<EnemySystem>();
            Director = new WaveDirector(settings);
            Director.WaveStarted += w => WaveStarted?.Invoke(w);
            Director.WaveCleared += OnDirectorWaveCleared;
        }

        void OnEnable()
        {
            if (enemies != null) enemies.EnemyKilled += OnEnemyKilled;
        }

        void OnDisable()
        {
            if (enemies != null) enemies.EnemyKilled -= OnEnemyKilled;
        }

        public void Begin() => Director.Start();

        public void Stop() => Director.Stop();

        void Update()
        {
            Game game = Game.Instance;
            if (enemies == null || (game != null && game.State != GameState.Playing)) return;

            int n = Director.Tick(Time.deltaTime, enemies.AliveCount);
            enemies.ContactDamageScale = Director.DamageScale;
            float speed = Director.SpeedScale;
            for (int i = 0; i < n; i++)
            {
                EnemyKind kind = Director.TakeKind(UnityEngine.Random.value);
                int variant = kind == EnemyKind.Zako ? UnityEngine.Random.Range(0, enemies.VariantCount) : 0;
                if (enemies.Spawn(kind, NextSpawnPoint(), variant, DirectorTag, true, speed) < 0)
                {
                    // Pool exhausted: report it so the wave can still finish.
                    Director.NotifyKilled();
                }
            }

            float bossHp = Director.BossHpScale;
            if (Director.BossDue && Director.TakeBoss())
            {
                if (enemies.Spawn(EnemyKind.Boss, BossLandingPoint(), 0, DirectorTag, false, 1f, bossHp) < 0) Director.NotifyKilled();
                else
                {
                    if (game != null && game.Hud != null) game.Hud.ShowBanner(bossWarningText);
                    BossIncoming?.Invoke(Director.Wave);
                }
            }
        }

        void OnDirectorWaveCleared(int wave)
        {
            Game game = Game.Instance;
            if (game != null && game.Hud != null) game.Hud.ShowBanner(waveClearText);
            WaveCleared?.Invoke(wave);
        }

        /// <summary>
        /// Spawn <paramref name="count"/> extra robots in a ring right away, outside of wave pacing.
        /// Used by the stress benchmark and performance tests.
        /// </summary>
        public int SpawnBurst(int count) => SpawnBurst(count, EnemyKind.Zako);

        public int SpawnBurst(int count, EnemyKind kind)
        {
            if (enemies == null) return 0;
            int spawned = 0;
            for (int i = 0; i < count; i++)
            {
                float a = (i / (float)count) * Mathf.PI * 2f * 3f;
                float r = Mathf.Lerp(12f, spawnRadius, (i % 7) / 6f);
                var p = new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
                if (enemies.Spawn(kind, p, i % enemies.VariantCount, 0, puff: false) >= 0) spawned++;
            }
            return spawned;
        }

        void OnEnemyKilled(EnemyKilledInfo info)
        {
            if (info.Tag == DirectorTag) Director.NotifyKilled();
        }

        Vector3 PlayerPosition()
        {
            Game game = Game.Instance;
            if (game == null || game.PlayerController == null) return Vector3.zero;
            Vector3 p = game.PlayerController.transform.position;
            return new Vector3(p.x, 0f, p.z);
        }

        /// <summary>In front of the player towards the middle of the plaza, so the drop is seen and has room.</summary>
        Vector3 BossLandingPoint()
        {
            Vector3 player = PlayerPosition();
            Vector3 dir = -player;
            if (dir.sqrMagnitude < 4f)
            {
                Game game = Game.Instance;
                dir = game != null && game.PlayerController != null ? game.PlayerController.transform.forward : Vector3.forward;
            }
            dir.y = 0f;
            dir.Normalize();
            Vector3 p = player + dir * bossLandingDistance;
            if (p.magnitude > bossLandingMaxRadius) p = p.normalized * bossLandingMaxRadius;
            return p;
        }

        Vector3 NextSpawnPoint()
        {
            if (_packLeft <= 0)
            {
                _packLeft = UnityEngine.Random.Range(packSize.x, packSize.y + 1);
                int gate = UnityEngine.Random.Range(0, 4);
                _packAngle = gate * 90f + UnityEngine.Random.Range(-gateJitter, gateJitter);

                Vector3 c = AngleToPoint(_packAngle, spawnRadius);
                if (Vector3.Distance(PlayerPosition(), c) < minDistanceFromPlayer) _packAngle += 180f;
            }
            _packLeft--;

            Vector2 jitter = UnityEngine.Random.insideUnitCircle * packSpread;
            return AngleToPoint(_packAngle, spawnRadius) + new Vector3(jitter.x, 0f, jitter.y);
        }

        static Vector3 AngleToPoint(float degrees, float radius)
        {
            float rad = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(rad) * radius, 0f, Mathf.Cos(rad) * radius);
        }
    }
}
