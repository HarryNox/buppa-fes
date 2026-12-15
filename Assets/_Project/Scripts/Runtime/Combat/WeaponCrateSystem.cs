using System;
using BuppaFes.Core;
using BuppaFes.Enemies;
using BuppaFes.Feedback;
using UnityEngine;

namespace BuppaFes.Combat
{
    /// <summary>
    /// Weapon crates: now and then a destroyed robot drops a festival gift box. It pops up, lands,
    /// spins under a light beam so it can be seen across the plaza, and drifts to the player once
    /// they are close. Touching it hands over a random crate weapon (never the one already held).
    /// Uncollected crates blink and vanish. Fixed pool of crate views; nothing is instantiated.
    /// </summary>
    public sealed class WeaponCrateSystem : MonoBehaviour
    {
        [SerializeField] CrateDropSettings drops = CrateDropSettings.Default;
        [SerializeField] WeaponArsenal arsenal;
        [SerializeField] WeaponFx fx;
        [Tooltip("Pooled crate views (root transforms). Their child renderers blink before a crate vanishes.")]
        [SerializeField] Transform[] crateViews = Array.Empty<Transform>();

        [Header("Behaviour")]
        [SerializeField] float lifetime = 16f;
        [SerializeField] float blinkTime = 4f;
        [Tooltip("Horizontal distance at which the player collects a crate.")]
        [SerializeField] float pickupRadius = 1.4f;
        [Tooltip("Within this distance the crate slides toward the player.")]
        [SerializeField] float magnetRadius = 6f;
        [SerializeField] float magnetSpeed = 9f;
        [SerializeField] float keepInsideRadius = 25.5f;
        [Tooltip("A crate from a far kill lands at most this far from the player, on the line to the kill (0 = where the robot fell). Far kills are deep in the crowd, where nobody can walk to.")]
        [SerializeField] float maxDropDistance = 9f;
        [SerializeField] float gravity = 22f;
        [SerializeField] float hoverHeight = 0.55f;

        struct Crate
        {
            public Vector3 Position;
            public Vector3 Velocity;
            public float Age;
            public bool Landed;
            public bool Alive;
        }

        Crate[] _crates;
        Renderer[][] _renderers;
        bool[] _visible;
        CrateDropRule _rule;
        EnemySystem _enemies;
        float _sparkleTimer;

        public int ActiveCount { get; private set; }

        /// <summary>Seconds an uncollected crate stays (the last <c>blinkTime</c> of them blinking).</summary>
        public float Lifetime
        {
            get => lifetime;
            set => lifetime = Mathf.Max(0.1f, value);
        }
        public CrateDropRule Rule => _rule;

        /// <summary>(position, weapon received)</summary>
        public event Action<Vector3, WeaponKind> Collected;

        void Awake()
        {
            _rule = new CrateDropRule(drops, Environment.TickCount);
            _crates = new Crate[crateViews.Length];
            _renderers = new Renderer[crateViews.Length][];
            _visible = new bool[crateViews.Length];
            for (int i = 0; i < crateViews.Length; i++)
            {
                _renderers[i] = crateViews[i].GetComponentsInChildren<Renderer>(true);
                crateViews[i].gameObject.SetActive(false);
            }
        }

        void Start()
        {
            Game game = Game.Instance;
            _enemies = game != null ? game.Enemies : null;
            if (_enemies != null) _enemies.EnemyKilled += OnEnemyKilled;
            if (arsenal == null) arsenal = FindAnyObjectByType<WeaponArsenal>();
        }

        void OnDestroy()
        {
            if (_enemies != null) _enemies.EnemyKilled -= OnEnemyKilled;
        }

        void OnEnemyKilled(EnemyKilledInfo info)
        {
            Game game = Game.Instance;
            if (game != null && game.State != GameState.Playing) return;
            if (_rule.OnKill(Time.time, ActiveCount)) Spawn(NearPlayer(game, info.Position));
        }

        /// <summary>Drop a crate at <paramref name="position"/> (kills, tests).</summary>
        /// <returns>The crate slot, or -1 when every crate is already out.</returns>
        public int Spawn(Vector3 position)
        {
            for (int i = 0; i < _crates.Length; i++)
            {
                if (_crates[i].Alive) continue;

                position.y = 0.8f;
                Vector2 kick = UnityEngine.Random.insideUnitCircle * 1.6f;
                _crates[i] = new Crate
                {
                    Position = KeepInside(position),
                    Velocity = new Vector3(kick.x, 6.5f, kick.y),
                    Alive = true,
                };
                ActiveCount++;
                crateViews[i].gameObject.SetActive(true);
                SetVisible(i, true);
                Sync(i);
                return i;
            }
            return -1;
        }

        public void ClearAll()
        {
            for (int i = 0; i < _crates.Length; i++)
                if (_crates[i].Alive) Despawn(i);
        }

        public bool IsAlive(int slot) => slot >= 0 && slot < _crates.Length && _crates[slot].Alive;

        public Vector3 CratePosition(int slot) => _crates[slot].Position;

        void Update()
        {
            if (ActiveCount == 0) return;

            float dt = Time.deltaTime;
            Game game = Game.Instance;
            bool canCollect = game == null || game.State == GameState.Playing;
            Transform player = game != null && game.PlayerController != null ? game.PlayerController.transform : null;

            _sparkleTimer -= dt;
            bool sparkle = _sparkleTimer <= 0f;
            if (sparkle) _sparkleTimer = 0.12f;

            for (int i = 0; i < _crates.Length; i++)
            {
                if (!_crates[i].Alive) continue;
                ref Crate c = ref _crates[i];
                c.Age += dt;

                if (c.Age >= lifetime)
                {
                    if (fx != null) fx.CrateLand(c.Position);
                    Despawn(i);
                    continue;
                }

                if (!c.Landed)
                {
                    c.Velocity += Vector3.down * (gravity * dt);
                    c.Position += c.Velocity * dt;
                    if (c.Position.y <= hoverHeight && c.Velocity.y < 0f)
                    {
                        c.Position.y = hoverHeight;
                        c.Landed = true;
                        c.Velocity = Vector3.zero;
                        if (fx != null) fx.CrateLand(new Vector3(c.Position.x, 0f, c.Position.z));
                    }
                    c.Position = KeepInside(c.Position);
                }

                if (player != null && canCollect)
                {
                    Vector3 to = player.position - c.Position;
                    to.y = 0f;
                    float dist = to.magnitude;
                    if (dist <= pickupRadius)
                    {
                        Collect(i);
                        continue;
                    }
                    if (c.Landed && dist < magnetRadius)
                    {
                        float pull = magnetSpeed * (1f - dist / magnetRadius) + 2f;
                        c.Position += to / dist * Mathf.Min(dist, pull * dt);
                    }
                }

                // Blink faster and faster as it is about to vanish.
                float left = lifetime - c.Age;
                float blink = Mathf.Min(blinkTime, lifetime * 0.5f);
                bool visible = left > blink || Mathf.Repeat(c.Age * Mathf.Lerp(10f, 4f, left / blink), 1f) < 0.6f;
                SetVisible(i, visible);

                if (sparkle && c.Landed && fx != null) fx.CrateSparkle(c.Position + Vector3.up * 0.3f, new Color(1f, 0.85f, 0.4f));
                Sync(i);
            }
        }

        void Collect(int i)
        {
            Vector3 at = _crates[i].Position;
            Despawn(i);

            WeaponKind kind = _rule.PickWeapon(arsenal != null ? arsenal.Current : WeaponKind.MachineGun);
            if (arsenal != null) arsenal.Give(kind);
            if (fx != null) fx.PickupBurst(at);

            Game game = Game.Instance;
            if (game != null && game.Shake != null) game.Shake.AddTrauma(0.25f);
            Collected?.Invoke(at, kind);
        }

        void Despawn(int i)
        {
            _crates[i].Alive = false;
            ActiveCount--;
            crateViews[i].gameObject.SetActive(false);
        }

        void Sync(int i)
        {
            ref Crate c = ref _crates[i];
            float bob = c.Landed ? Mathf.Sin(c.Age * 3.2f) * 0.12f : 0f;
            float spin = c.Age * (c.Landed ? 110f : 600f);
            crateViews[i].SetPositionAndRotation(c.Position + Vector3.up * bob, Quaternion.Euler(0f, spin, c.Landed ? 0f : c.Age * 400f));
        }

        void SetVisible(int i, bool visible)
        {
            if (_visible[i] == visible) return;
            _visible[i] = visible;
            foreach (Renderer r in _renderers[i]) r.enabled = visible;
        }

        Vector3 NearPlayer(Game game, Vector3 p)
        {
            if (maxDropDistance <= 0f || game == null || game.PlayerController == null) return p;
            Vector3 player = game.PlayerController.transform.position;
            Vector3 d = p - player;
            d.y = 0f;
            float m = d.magnitude;
            if (m <= maxDropDistance) return p;
            Vector3 q = player + d * (maxDropDistance / m);
            q.y = p.y;
            return q;
        }

        Vector3 KeepInside(Vector3 p)
        {
            float m2 = p.x * p.x + p.z * p.z;
            float r = keepInsideRadius;
            if (m2 > r * r)
            {
                float k = r / Mathf.Sqrt(m2);
                p.x *= k;
                p.z *= k;
            }
            return p;
        }
    }
}
