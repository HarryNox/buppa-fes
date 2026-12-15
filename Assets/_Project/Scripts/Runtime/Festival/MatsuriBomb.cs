using System;
using BuppaFes.Core;
using BuppaFes.Enemies;
using UnityEngine;

namespace BuppaFes.Festival
{
    /// <summary>
    /// The matsuri bomb show. A firework shell whistles up from the player into the sky ahead
    /// (<see cref="burstDelay"/> seconds, timed to the burst in the bomb sound), bursts into a
    /// sky-filling chrysanthemum with a white flash and a hit-stop, then a blast front sweeps out
    /// over the ground from the player: every enemy on the ground is blown apart as the front
    /// reaches it, nearest first (a boss only loses a big share of its health, see <see cref="BombStrike"/>). A finale of smaller shells and a gold
    /// willow closes the show. The timeline runs on real time (hit-stop never knocks it off the
    /// sound) and waits while the game is paused.
    /// </summary>
    public sealed class MatsuriBomb : MonoBehaviour
    {
        public enum Phase
        {
            Idle,
            Rising,
            Sweeping,
            Finale,
        }

        [SerializeField] FestivalFx fx;
        [SerializeField] FestivalAudio festivalAudio;

        [Header("Launch")]
        [Tooltip("Seconds from launch to burst (the burst in the bomb sound lands at 1.35 s).")]
        [SerializeField] float burstDelay = 1.35f;
        [Tooltip("Burst point: this far ahead of the player (flat) …")]
        [SerializeField] float burstDistance = 30f;
        [Tooltip("… and this high.")]
        [SerializeField] float burstHeight = 19f;

        [Header("Strike")]
        [Tooltip("Damage to every enemy caught (regular robots die, a boss takes a big chunk).")]
        [SerializeField] float damage = 1000f;
        [Tooltip("Reach of the blast from the player: past the arena fence, i.e. everything.")]
        [SerializeField] float reach = 200f;
        [Tooltip("Speed of the blast front over the ground (m/s).")]
        [SerializeField] float sweepSpeed = 36f;
        [Tooltip("Knockback for anything that survives.")]
        [SerializeField] float push = 16f;
        [Tooltip("Real seconds the world freezes on the burst before the blast front moves.")]
        [SerializeField] float burstFreeze = 0.22f;

        [Header("Finale")]
        [SerializeField] float finaleLength = 2.4f;
        [SerializeField] float[] finaleShells = { 0.35f, 0.6f, 0.85f, 1.15f, 1.45f };
        [SerializeField] float willowAt = 0.95f;

        public Phase State { get; private set; } = Phase.Idle;
        public bool IsActive => State != Phase.Idle;
        /// <summary>True only while the bomb itself is damaging enemies (kills seen now are bomb kills).</summary>
        public bool IsStriking { get; private set; }
        public int TargetsAtBurst { get; private set; }
        public int KillsThisBomb { get; private set; }
        public int Launches { get; private set; }
        public Vector3 BurstPoint => _burst;

        public float BurstDelay => burstDelay;

        public event Action Launched;
        /// <summary>The shell burst (flash, hit-stop, blast front starts).</summary>
        public event Action Burst;
        /// <summary>The blast front reached the last target: (kills).</summary>
        public event Action<int> Swept;
        public event Action Finished;

        int _strike;
        float _maxDist;

        Vector3 _origin;
        Vector3 _burst;
        Vector3 _head;
        Vector3 _center;
        float _t;
        float _sweepRadius;
        int _nextShell;
        bool _willowDone;

        EnemySystem _enemies;

        void Start()
        {
            _enemies = Game.Instance != null ? Game.Instance.Enemies : null;
            if (_enemies != null) _enemies.EnemyKilled += OnEnemyKilled;
        }

        void OnDestroy()
        {
            if (_enemies != null) _enemies.EnemyKilled -= OnEnemyKilled;
        }

        void OnEnemyKilled(EnemyKilledInfo info)
        {
            if (!IsStriking) return;
            KillsThisBomb++;
            if (fx == null) return;
            Vector3 away = info.Position - _center;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.forward;
            fx.BlowAway(info.Position + Vector3.up, away);
        }

        /// <summary>Fire the shell from <paramref name="from"/> (the player's eyes) towards <paramref name="forward"/>.</summary>
        public bool Launch(Vector3 from, Vector3 forward)
        {
            if (IsActive) return false;
            Vector3 flat = new Vector3(forward.x, 0f, forward.z);
            flat = flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.forward;

            _origin = from + flat * 0.8f - Vector3.up * 0.25f;
            _burst = new Vector3(from.x, 0f, from.z) + flat * burstDistance + Vector3.up * burstHeight;
            _head = _origin;
            _t = 0f;
            _strike = 0;
            KillsThisBomb = 0;
            TargetsAtBurst = 0;
            _nextShell = 0;
            _willowDone = false;
            State = Phase.Rising;
            Launches++;

            if (festivalAudio != null) festivalAudio.PlayBomb();
            Game game = Game.Instance;
            if (game != null && game.Shake != null) game.Shake.Kick(2.5f);
            Launched?.Invoke();
            return true;
        }

        void Update()
        {
            if (State == Phase.Idle) return;
            Game game = Game.Instance;
            if (game != null && game.State == GameState.Paused) return;

            float dt = Time.unscaledDeltaTime;
            _t += dt;

            switch (State)
            {
                case Phase.Rising:
                    UpdateRise();
                    if (_t >= burstDelay) DoBurst(game);
                    break;
                case Phase.Sweeping:
                    UpdateSweep(game, dt);
                    UpdateFinale();
                    break;
                case Phase.Finale:
                    UpdateFinale();
                    if (_t >= burstDelay + finaleLength)
                    {
                        State = Phase.Idle;
                        Finished?.Invoke();
                    }
                    break;
            }
        }

        void UpdateRise()
        {
            // Ease-out climb with a slight arc, like a shell slowing near its apex.
            float k = Mathf.Clamp01(_t / burstDelay);
            float e = 1f - (1f - k) * (1f - k);
            Vector3 p = Vector3.Lerp(_origin, _burst, e);
            p.y = Mathf.Lerp(_origin.y, _burst.y, 1f - (1f - k) * (1f - k) * (1f - k));
            if (fx != null) fx.ShellTrail(_head, p);
            _head = p;
        }

        void DoBurst(Game game)
        {
            State = Phase.Sweeping;
            _sweepRadius = 0f;
            if (fx != null) fx.GrandBurst(_burst);

            Vector3 player = game != null && game.PlayerController != null ? game.PlayerController.transform.position : Vector3.zero;
            _center = player;
            EnemySystem enemies = game != null ? game.Enemies : null;
            _strike = BombStrike.Begin(enemies);
            TargetsAtBurst = BombStrike.CountTargets(enemies);
            // The front runs until it has crossed the whole plaza (or the reach, if smaller).
            float arena = enemies != null ? Mathf.Max(enemies.Settings.ArenaRadius, enemies.Settings.OuterRadius) : 50f; // robots still on the paths too
            _maxDist = Mathf.Min(reach, arena + new Vector2(player.x, player.z).magnitude + 2f);

            if (fx != null) fx.Shockwave(player, Mathf.Max(_maxDist, 26f));
            if (game != null)
            {
                if (game.HitStop != null) game.HitStop.Request(burstFreeze, force: true);
                if (game.Shake != null) game.Shake.AddTrauma(1f);
            }
            Burst?.Invoke();
        }

        void UpdateSweep(Game game, float dt)
        {
            // The front holds still through the burst freeze, then races outward.
            if (_t >= burstDelay + burstFreeze) _sweepRadius += sweepSpeed * dt;

            EnemySystem enemies = game != null ? game.Enemies : null;
            if (enemies != null)
            {
                IsStriking = true;
                BombStrike.Advance(enemies, _strike, _center, Mathf.Min(_sweepRadius, _maxDist), damage, push);
                IsStriking = false;
            }

            if (_sweepRadius >= _maxDist || enemies == null)
            {
                State = Phase.Finale;
                Swept?.Invoke(KillsThisBomb);
            }
        }

        void UpdateFinale()
        {
            if (fx == null) return;
            float since = _t - burstDelay;
            while (_nextShell < finaleShells.Length && since >= finaleShells[_nextShell])
            {
                int i = _nextShell++;
                float side = (i % 2 == 0 ? -1f : 1f) * (8f + 4f * (i / 2));
                Vector3 right = Vector3.Cross(Vector3.up, (_burst - _origin).WithY(0f).normalized);
                Vector3 at = _burst + right * side + Vector3.up * UnityEngine.Random.Range(-5f, 6f) - (_burst - _origin).WithY(0f).normalized * UnityEngine.Random.Range(-4f, 6f);
                Color a = FestivalFx.ShellColors[(i * 2 + 1) % FestivalFx.ShellColors.Length];
                Color b = FestivalFx.ShellColors[(i * 2 + 4) % FestivalFx.ShellColors.Length];
                fx.Shell(at, a, b, UnityEngine.Random.Range(5f, 7.5f));
            }
            if (!_willowDone && since >= willowAt)
            {
                _willowDone = true;
                fx.Willow(_burst + Vector3.up * 3f, 9f);
            }
        }
    }

    static class VectorExtensions
    {
        public static Vector3 WithY(this Vector3 v, float y) => new Vector3(v.x, y, v.z);
    }
}
