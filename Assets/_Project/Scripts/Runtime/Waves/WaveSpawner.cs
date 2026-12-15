using System;
using BuppaFes.Arena;
using BuppaFes.Core;
using BuppaFes.Enemies;
using UnityEngine;

namespace BuppaFes.Waves
{
    /// <summary>
    /// Turns <see cref="WaveDirector"/> decisions into enemies: packs of robots that appear at the
    /// spawn points outside the arena's eight gates (<see cref="ArenaLayout"/>) and march in along the
    /// paths, and a boss that drops out of the sky every few waves (it is far too tall for the gates).
    /// Without an arena in the scene, packs appear on a ring inside the plaza instead.
    /// </summary>
    public sealed class WaveSpawner : MonoBehaviour
    {
        public const int DirectorTag = 1;

        [SerializeField] WaveSettings settings = WaveSettings.Default;
        [SerializeField] EnemySystem enemies;

        [Header("Placement")]
        [Tooltip("Ring the packs appear on when the scene has no ArenaLayout (and for SpawnBurst).")]
        [SerializeField] float spawnRadius = 25.5f;
        [SerializeField] float packSpread = 3.2f;
        [Tooltip("Sideways scatter of a pack on its path outside a gate (m).")]
        [SerializeField] float laneSpread = 1.8f;
        [SerializeField] Vector2Int packSize = new Vector2Int(5, 10);
        [Tooltip("Without an arena: random angle (degrees) added to the four sides.")]
        [SerializeField] float gateJitter = 35f;
        [Tooltip("A gate this close to the player is skipped, so robots never pop out right beside them.")]
        [SerializeField] float minDistanceFromPlayer = 9f;

        [Header("Boss drop")]
        [Tooltip("How far from the player the boss lands (towards the middle of the plaza).")]
        [SerializeField] float bossLandingDistance = 12f;
        [SerializeField] float bossLandingMaxRadius = 17f;

        [Header("Banners")]
        [SerializeField] string waveClearText = "ウェーブクリア！";
        [SerializeField] string bossWarningText = "！！ボス襲来！！";

        public WaveDirector Director { get; private set; }
        public int Wave => Director.Wave;

        public event Action<int> WaveStarted;
        public event Action<int> WaveCleared;
        /// <summary>A boss has been launched (it is still in the sky).</summary>
        public event Action<int> BossIncoming;

        float _packAngle;
        int _packGate;
        int _packLeft;

        void Awake()
        {
            if (enemies == null) enemies = FindAnyObjectByType<EnemySystem>();
            Director = new WaveDirector(settings);
            Director.WaveStarted += w => WaveStarted?.Invoke(w);
            Director.WaveCleared += OnDirectorWaveCleared;
        }

        void Start()
        {
            Game game = Game.Instance;
            if (game != null && game.Hud != null) game.Hud.WarmBanner(waveClearText + bossWarningText + "ウェーブ 0123456789");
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
                Vector3 p = NextSpawnPoint(out Vector3 lane);
                if (enemies.Spawn(kind, p, lane, variant, DirectorTag, true, speed) < 0)
                {
                    // Pool exhausted: report it so the wave can still finish.
                    Director.NotifyKilled();
                }
            }

            float bossHp = Director.BossHpScale;
            if (Director.BossDue && Director.TakeBoss() && LaunchBoss(bossHp, DirectorTag) < 0) Director.NotifyKilled();
        }

        /// <summary>
        /// Drop a boss from the sky in front of the player (warning banner, <see cref="BossIncoming"/>).
        /// The wave director calls this on boss waves; tests and debug tools may call it directly.
        /// </summary>
        /// <returns>The boss's enemy id, or -1 if the pool is full.</returns>
        public int LaunchBoss(float hpScale = 1f, int tag = 0)
        {
            if (enemies == null) return -1;
            int id = enemies.Spawn(EnemyKind.Boss, BossLandingPoint(), 0, tag, false, 1f, hpScale);
            if (id < 0) return -1;
            Game game = Game.Instance;
            if (game != null && game.Hud != null) game.Hud.ShowBanner(bossWarningText);
            BossIncoming?.Invoke(Director != null ? Director.Wave : 0);
            return id;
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

        Vector3 NextSpawnPoint(out Vector3 lane)
        {
            ArenaLayout arena = ArenaLayout.Instance;
            if (arena != null && arena.SpawnCount > 0)
            {
                if (_packLeft <= 0)
                {
                    _packLeft = UnityEngine.Random.Range(packSize.x, packSize.y + 1);
                    _packGate = UnityEngine.Random.Range(0, arena.SpawnCount);
                    // Never out of the gate the player is standing in: take the one across the plaza.
                    if (arena.GateCount > 0 && Vector3.Distance(PlayerPosition(), Flat(arena.Gate(_packGate).position)) < minDistanceFromPlayer)
                    {
                        Vector3 sp = arena.Spawn(_packGate).position;
                        _packGate = arena.NearestSpawn(Mathf.Atan2(-sp.x, -sp.z) * Mathf.Rad2Deg);
                    }
                }
                _packLeft--;

                Vector3 spawn = Flat(arena.Spawn(_packGate).position);
                lane = spawn.sqrMagnitude > 1e-4f ? spawn.normalized : Vector3.forward;
                Vector3 side = new Vector3(lane.z, 0f, -lane.x);
                // Strung out down the path, most of the pack behind the first robot.
                return spawn + lane * UnityEngine.Random.Range(0f, packSpread * 2f) + side * UnityEngine.Random.Range(-laneSpread, laneSpread);
            }

            lane = Vector3.zero;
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

        static Vector3 Flat(Vector3 p) => new Vector3(p.x, 0f, p.z);

        static Vector3 AngleToPoint(float degrees, float radius)
        {
            float rad = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(rad) * radius, 0f, Mathf.Cos(rad) * radius);
        }
    }
}
