using System;
using BuppaFes.Core;
using BuppaFes.Enemies;
using UnityEngine;

namespace BuppaFes.Waves
{
    /// <summary>
    /// Turns <see cref="WaveDirector"/> decisions into enemies: packs of robots that pour in from
    /// the four sides of the plaza.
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

        public WaveDirector Director { get; private set; }
        public int Wave => Director.Wave;

        public event Action<int> WaveStarted;
        public event Action<int> WaveCleared;

        float _packAngle;
        int _packLeft;

        void Awake()
        {
            if (enemies == null) enemies = FindAnyObjectByType<EnemySystem>();
            Director = new WaveDirector(settings);
            Director.WaveStarted += w => WaveStarted?.Invoke(w);
            Director.WaveCleared += w => WaveCleared?.Invoke(w);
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
            for (int i = 0; i < n; i++)
            {
                if (enemies.Spawn(NextSpawnPoint(), UnityEngine.Random.Range(0, enemies.VariantCount), DirectorTag) < 0)
                {
                    // Pool exhausted: report it so the wave can still finish.
                    Director.NotifyKilled();
                }
            }
        }

        /// <summary>
        /// Spawn <paramref name="count"/> extra robots in a ring right away, outside of wave pacing.
        /// Used by the stress benchmark and performance tests.
        /// </summary>
        public int SpawnBurst(int count)
        {
            if (enemies == null) return 0;
            int spawned = 0;
            for (int i = 0; i < count; i++)
            {
                float a = (i / (float)count) * Mathf.PI * 2f * 3f;
                float r = Mathf.Lerp(12f, spawnRadius, (i % 7) / 6f);
                var p = new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
                if (enemies.Spawn(p, i % enemies.VariantCount, 0, puff: false) >= 0) spawned++;
            }
            return spawned;
        }

        void OnEnemyKilled(EnemyKilledInfo info)
        {
            if (info.Tag == DirectorTag) Director.NotifyKilled();
        }

        Vector3 NextSpawnPoint()
        {
            if (_packLeft <= 0)
            {
                _packLeft = UnityEngine.Random.Range(packSize.x, packSize.y + 1);
                int gate = UnityEngine.Random.Range(0, 4);
                _packAngle = gate * 90f + UnityEngine.Random.Range(-gateJitter, gateJitter);

                Vector3 player = Game.Instance != null && Game.Instance.PlayerController != null
                    ? Game.Instance.PlayerController.transform.position
                    : Vector3.zero;
                Vector3 c = AngleToPoint(_packAngle, spawnRadius);
                if (Vector3.Distance(new Vector3(player.x, 0f, player.z), c) < minDistanceFromPlayer) _packAngle += 180f;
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
