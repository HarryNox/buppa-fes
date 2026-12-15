using System;
using System.Collections.Generic;
using UnityEngine;

namespace BuppaFes.Enemies
{
    public enum HitResult
    {
        None,
        Damaged,
        Killed,
    }

    [Serializable]
    public struct SwarmSettings
    {
        [Header("Arena")]
        [Tooltip("Enemy centres are kept inside this radius around the origin (big enemies a bit further in).")]
        public float ArenaRadius;
        [Tooltip("Enemies may start this far out (the spawn points outside the gates) and walk in along a lane.")]
        public float OuterRadius;
        [Tooltip("Half width of the path an entering enemy keeps to until it is inside the arena (clears the stalls).")]
        public float LaneHalfWidth;
        [Tooltip("Speed multiplier while walking in along the path outside the arena, so a new wave reaches the plaza quickly.")]
        public float EnterSpeedScale;

        [Header("Movement")]
        [Range(0f, 0.9f)] public float SpeedJitter;
        public float Acceleration;
        [Tooltip("Seconds an enemy stays put while it pops into existence.")]
        public float SpawnTime;

        [Header("Crowd")]
        [Tooltip("Separation distance between small enemies; also the spatial hash cell size.")]
        public float SeparationRadius;
        public float SeparationStrength;
        public float KnockbackDecay;

        [Header("Body slam")]
        public float ContactCooldown;

        [Header("Kinds")]
        public EnemyKindStats Zako;
        public EnemyKindStats Dash;
        public EnemyKindStats Deka;
        public EnemyKindStats Boss;

        [Header("Dash charge")]
        [Tooltip("A Dash robot starts winding up once it is this close.")]
        public float DashTriggerRange;
        public float DashWindup;
        public float DashSpeed;
        public float DashDuration;
        public float DashRecover;
        [Tooltip("Seconds of walking before the next charge.")]
        public float DashCooldown;

        [Header("Boss slam")]
        [Tooltip("The boss stops and raises its arms once the player is this much beyond its contact range.")]
        public float BossSlamReach;
        [Tooltip("Seconds of wind-up (arms raised, warning ring) before the slam comes down.")]
        public float BossSlamWindup;
        [Tooltip("The slam hits if the player is still within contact range plus this when it lands (more than the reach, so standing still is always hit and only stepping back avoids it).")]
        public float BossSlamRange;
        [Tooltip("Seconds the boss stands after a slam before it walks again.")]
        public float BossSlamRecover;

        [Header("Boss entrance")]
        public float DropHeight;
        [Tooltip("Seconds the landing spot is telegraphed before the boss starts falling.")]
        public float DropWarning;
        public float DropGravity;

        public static SwarmSettings Default => new SwarmSettings
        {
            ArenaRadius = 27f,
            OuterRadius = 50f,
            LaneHalfWidth = 2.2f,
            EnterSpeedScale = 1.8f,
            SpeedJitter = 0.3f,
            Acceleration = 9f,
            SpawnTime = 0.35f,
            SeparationRadius = 1.25f,
            SeparationStrength = 5.5f,
            KnockbackDecay = 9f,
            ContactCooldown = 1.0f,
            Zako = EnemyKindStats.Zako,
            Dash = EnemyKindStats.Dash,
            Deka = EnemyKindStats.Deka,
            Boss = EnemyKindStats.Boss,
            DashTriggerRange = 12f,
            DashWindup = 0.6f,
            DashSpeed = 15f,
            DashDuration = 1.0f,
            DashRecover = 0.8f,
            DashCooldown = 2.2f,
            BossSlamReach = 0.6f,
            BossSlamWindup = 0.75f,
            BossSlamRange = 1.2f,
            BossSlamRecover = 0.6f,
            DropHeight = 42f,
            DropWarning = 1.7f,
            DropGravity = 48f,
        };

        public readonly EnemyKindStats Stats(EnemyKind kind) => kind switch
        {
            EnemyKind.Dash => Dash,
            EnemyKind.Deka => Deka,
            EnemyKind.Boss => Boss,
            _ => Zako,
        };
    }

    public struct EnemyState
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public Vector3 Knockback;
        public float Hp;
        public float MaxHp;
        public float Speed;
        public float ContactCooldown;
        public float Age;
        /// <summary>Facing yaw in degrees.</summary>
        public float Heading;
        /// <summary>Colour variant (palette) index.</summary>
        public int Variant;
        /// <summary>Free-form owner tag (e.g. 1 = spawned by the wave director).</summary>
        public int Tag;
        public bool Alive;

        public EnemyKind Kind;
        public EnemyMode Mode;
        /// <summary>Countdown for the current mode (Dash: also the charge cooldown while walking).</summary>
        public float ModeTimer;
        public Vector3 ChargeDir;
        /// <summary>Height above the ground (boss drop).</summary>
        public float Lift;
        public float LiftSpeed;
        /// <summary>Distance travelled; drives walk cycles and wheel spin.</summary>
        public float Stride;
        /// <summary>Still outside the arena, walking in along <see cref="Lane"/> (unit vector from the centre out through the gate).</summary>
        public bool Entering;
        public Vector3 Lane;
    }

    /// <summary>
    /// Data-oriented simulation of every robot in the arena. Struct arrays, an index-swap active list,
    /// and a uniform-grid spatial hash keep it allocation-free and O(n) per frame, which is what lets
    /// hundreds of enemies run at 60 fps without per-enemy rigidbodies or colliders.
    /// Pure C# with no scene dependencies, so the combat rules are covered by EditMode tests.
    /// </summary>
    public sealed class EnemySwarm
    {
        public SwarmSettings Settings;
        public int Capacity { get; }
        public int AliveCount => _activeCount;

        readonly EnemyState[] _states;
        readonly int[] _active;      // active slot ids, densely packed
        readonly int[] _activeIndex; // slot id -> index in _active (or -1)
        readonly int[] _free;        // stack of free slot ids
        int _freeCount;
        int _activeCount;
        readonly System.Random _rng;
        readonly int[] _bigs;
        int _bigCount;
        readonly int[] _kindCounts = new int[EnemyKinds.Count];

        // Spatial hash (rebuilt every Step).
        readonly float _cellSize;
        readonly int _gridDim;
        readonly float _gridOrigin;
        readonly int[] _cellStart;
        readonly int[] _cellCount;
        readonly int[] _cellOf;
        readonly int[] _sorted;

        public EnemySwarm(int capacity, SwarmSettings settings, int seed = 12345)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));

            Capacity = capacity;
            Settings = settings;
            _states = new EnemyState[capacity];
            _active = new int[capacity];
            _activeIndex = new int[capacity];
            _free = new int[capacity];
            _bigs = new int[capacity];
            for (int i = 0; i < capacity; i++)
            {
                _free[i] = capacity - 1 - i; // pop yields 0,1,2...
                _activeIndex[i] = -1;
            }
            _freeCount = capacity;
            _rng = new System.Random(seed);

            _cellSize = Mathf.Max(0.5f, settings.SeparationRadius);
            float extent = Mathf.Max(1f, Mathf.Max(settings.ArenaRadius, settings.OuterRadius)) + 2f;
            _gridDim = Mathf.CeilToInt(extent * 2f / _cellSize) + 1;
            _gridOrigin = -extent;
            _cellStart = new int[_gridDim * _gridDim];
            _cellCount = new int[_gridDim * _gridDim];
            _cellOf = new int[capacity];
            _sorted = new int[capacity];
        }

        public ref readonly EnemyState Get(int id) => ref _states[id];

        public bool IsAlive(int id) => id >= 0 && id < Capacity && _states[id].Alive;

        /// <summary>Slot id of the i-th alive enemy (0 &lt;= i &lt; AliveCount).</summary>
        public int ActiveId(int index) => _active[index];

        /// <summary>Alive enemies of one kind.</summary>
        public int CountOf(EnemyKind kind) => _kindCounts[(int)kind];

        public Vector3 AimPoint(int id)
        {
            ref readonly EnemyState s = ref _states[id];
            return s.Position + new Vector3(0f, Settings.Stats(s.Kind).AimHeight + s.Lift, 0f);
        }

        public float HitRadius(int id) => Settings.Stats(_states[id].Kind).HitRadius;

        /// <returns>The slot id, or -1 when the swarm is full.</returns>
        public int Spawn(Vector3 position, int variant = 0, int tag = 0, EnemyKind kind = EnemyKind.Zako,
            float speedScale = 1f, float hpScale = 1f) =>
            Spawn(position, Vector3.zero, variant, tag, kind, speedScale, hpScale);

        /// <summary>
        /// Spawn, possibly outside the arena: with a non-zero <paramref name="lane"/> (the direction from the
        /// centre out through an entrance) the enemy starts where it is put, up to <see cref="SwarmSettings.OuterRadius"/>,
        /// and walks in along that lane before it joins the fight. Bosses ignore the lane.
        /// </summary>
        public int Spawn(Vector3 position, Vector3 lane, int variant = 0, int tag = 0, EnemyKind kind = EnemyKind.Zako,
            float speedScale = 1f, float hpScale = 1f)
        {
            if (_freeCount == 0) return -1;

            int id = _free[--_freeCount];
            EnemyKindStats stats = Settings.Stats(kind);
            float jitter = 1f + ((float)_rng.NextDouble() * 2f - 1f) * Settings.SpeedJitter;
            position.y = 0f;
            Vector3 toCenter = -position;
            float heading = toCenter.sqrMagnitude > 1e-4f ? Mathf.Atan2(toCenter.x, toCenter.z) * Mathf.Rad2Deg : 0f;
            float hp = Mathf.Max(0.01f, stats.MaxHp * Mathf.Max(0.01f, hpScale));
            lane.y = 0f;
            bool entering = kind != EnemyKind.Boss && lane.sqrMagnitude > 1e-4f &&
                            position.sqrMagnitude > ArenaLimit(stats.BodyRadius) * ArenaLimit(stats.BodyRadius);

            _states[id] = new EnemyState
            {
                Position = entering ? ClampToLane(ClampToOuter(position), lane.normalized) : ClampToArena(position, stats.BodyRadius),
                Entering = entering,
                Lane = entering ? lane.normalized : Vector3.zero,
                Hp = hp,
                MaxHp = hp,
                Speed = stats.MoveSpeed * jitter * Mathf.Max(0f, speedScale),
                Heading = heading,
                Variant = variant,
                Tag = tag,
                Alive = true,
                Kind = kind,
                Mode = kind == EnemyKind.Boss ? EnemyMode.Drop : EnemyMode.Walk,
                ModeTimer = kind == EnemyKind.Boss ? Settings.DropWarning
                    : kind == EnemyKind.Dash ? Settings.DashCooldown * 0.5f : 0f,
                Lift = kind == EnemyKind.Boss ? Settings.DropHeight : 0f,
            };
            _activeIndex[id] = _activeCount;
            _active[_activeCount++] = id;
            _kindCounts[(int)kind]++;
            return id;
        }

        /// <param name="push">Knockback impulse (velocity) applied on a non-lethal hit; scaled per kind.</param>
        public HitResult ApplyDamage(int id, float damage, Vector3 push)
        {
            if (!IsAlive(id) || !(damage > 0f)) return HitResult.None;

            ref EnemyState s = ref _states[id];
            s.Hp -= damage;
            if (s.Hp <= 1e-4f)
            {
                s.Hp = 0f;
                Despawn(id);
                return HitResult.Killed;
            }

            Push(id, push);
            return HitResult.Damaged;
        }

        /// <summary>Add a knockback impulse without damage (scaled by the kind's knockback resistance).</summary>
        public void Push(int id, Vector3 push)
        {
            if (!IsAlive(id)) return;
            ref EnemyState s = ref _states[id];
            push.y = 0f;
            s.Knockback += push * Settings.Stats(s.Kind).KnockbackScale;
        }

        /// <summary>Remove an enemy without it counting as damage (e.g. arena reset).</summary>
        public void Despawn(int id)
        {
            if (!IsAlive(id)) return;

            _states[id].Alive = false;
            _kindCounts[(int)_states[id].Kind]--;
            int idx = _activeIndex[id];
            int last = _active[--_activeCount];
            _active[idx] = last;
            _activeIndex[last] = idx;
            _activeIndex[id] = -1;
            _free[_freeCount++] = id;
        }

        public void Clear()
        {
            while (_activeCount > 0) Despawn(_active[_activeCount - 1]);
        }

        /// <summary>Closest enemy hit sphere intersected by the ray.</summary>
        public bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out int hitId, out float hitDistance)
        {
            hitId = -1;
            hitDistance = maxDistance;
            if (direction.sqrMagnitude < 1e-12f) return false;
            direction.Normalize();

            for (int i = 0; i < _activeCount; i++)
            {
                int id = _active[i];
                if (!RaySphere(origin, direction, AimPoint(id), HitRadius(id), out float t) || t >= hitDistance) continue;
                hitDistance = t;
                hitId = id;
            }
            return hitId >= 0;
        }

        /// <summary>Distance along a normalized ray to a sphere (entry point, or exit point when starting inside).</summary>
        public static bool RaySphere(Vector3 origin, Vector3 dirNormalized, Vector3 center, float radius, out float t)
        {
            Vector3 oc = center - origin;
            float tca = Vector3.Dot(oc, dirNormalized);
            float d2 = oc.sqrMagnitude - tca * tca;
            float r2 = radius * radius;
            t = 0f;
            if (d2 > r2) return false;

            float thc = Mathf.Sqrt(r2 - d2);
            t = tca - thc;
            if (t < 0f) t = tca + thc; // origin inside the sphere
            return t >= 0f;
        }

        /// <summary>
        /// Copy aim points of alive enemies that can be aimed at (for auto-aim; a boss still in the sky is skipped).
        /// Returns the count written.
        /// </summary>
        public int FillAimPoints(Vector3[] points, int[] ids)
        {
            int max = Mathf.Min(points.Length, ids.Length);
            int n = 0;
            for (int i = 0; i < _activeCount && n < max; i++)
            {
                int id = _active[i];
                if (_states[id].Mode == EnemyMode.Drop) continue;
                ids[n] = id;
                points[n] = AimPoint(id);
                n++;
            }
            return n;
        }

        /// <summary>
        /// Advance the swarm. Ids of enemies that body-slammed the player are appended to <paramref name="contacts"/>;
        /// ids of bosses that touched down this step are appended to <paramref name="landed"/>, and of
        /// bosses whose slam came down (hit or miss) to <paramref name="slams"/>.
        /// </summary>
        public void Step(float dt, Vector3 playerPosition, List<int> contacts, List<int> landed = null, List<int> slams = null)
        {
            if (dt <= 0f || _activeCount == 0) return;

            BuildGrid();
            _bigCount = 0;

            float sepR = Settings.SeparationRadius;
            float sepR2 = sepR * sepR;
            float knockDecay = Mathf.Exp(-Settings.KnockbackDecay * dt);
            float maxDelta = Settings.Acceleration * dt;
            Vector3 playerFlat = new Vector3(playerPosition.x, 0f, playerPosition.z);
            // The player can walk out past the robots' fence (up a gate path, or onto the strip in
            // front of the stalls). Then the robots may follow along the player's line, so standing
            // out there is never safe.
            float playerOut = playerFlat.magnitude;
            Vector3 playerOutDir = playerOut > 1e-3f ? playerFlat / playerOut : Vector3.zero;

            for (int i = 0; i < _activeCount; i++)
            {
                int id = _active[i];
                ref EnemyState s = ref _states[id];
                EnemyKindStats stats = Settings.Stats(s.Kind);
                s.Age += dt;
                s.ContactCooldown -= dt;

                Vector3 to = playerFlat - s.Position;
                float dist = to.magnitude;
                Vector3 toN = dist > 1e-4f ? to / dist : Vector3.zero;
                bool spawning = s.Kind != EnemyKind.Boss && s.Age < Settings.SpawnTime;

                if (s.Mode == EnemyMode.Drop)
                {
                    StepDrop(ref s, id, dt, dist, stats, toN, contacts, landed);
                    continue;
                }

                Vector3 desired = Vector3.zero;
                switch (s.Mode)
                {
                    case EnemyMode.Walk:
                        if (spawning) break;
                        // Outside the arena: follow the lane inwards, not a beeline through the stalls.
                        desired = s.Entering ? -s.Lane * s.Speed * Mathf.Max(1f, Settings.EnterSpeedScale) : toN * s.Speed;
                        if (!EnemyKinds.IsBig(s.Kind)) desired += Separation(id, s.Position, sepR, sepR2) * Settings.SeparationStrength;
                        if (s.Kind == EnemyKind.Boss && s.ContactCooldown <= 0f && dist <= stats.ContactRange + Settings.BossSlamReach)
                        {
                            // Telegraphed: stop, raise both arms (ring on the ground), then slam.
                            s.Mode = EnemyMode.Windup;
                            s.ModeTimer = Settings.BossSlamWindup;
                            s.ChargeDir = toN;
                        }
                        if (s.Kind == EnemyKind.Dash && !s.Entering)
                        {
                            s.ModeTimer -= dt;
                            if (s.ModeTimer <= 0f && dist < Settings.DashTriggerRange && dist > stats.ContactRange)
                            {
                                s.Mode = EnemyMode.Windup;
                                s.ModeTimer = Settings.DashWindup;
                                s.ChargeDir = toN;
                            }
                        }
                        break;

                    case EnemyMode.Windup:
                        // Keep tracking the player while revving so the charge is aimed at where they are now.
                        if (dist > 1e-3f) s.ChargeDir = toN;
                        s.ModeTimer -= dt;
                        if (s.Kind == EnemyKind.Boss)
                        {
                            if (s.ModeTimer > 0f) break;
                            // The slam lands only on a player who stayed close.
                            s.Mode = EnemyMode.Recover;
                            s.ModeTimer = Settings.BossSlamRecover;
                            s.ContactCooldown = Settings.ContactCooldown;
                            if (dist <= stats.ContactRange + Settings.BossSlamRange) contacts?.Add(id);
                            slams?.Add(id);
                            break;
                        }
                        if (s.ModeTimer <= 0f)
                        {
                            s.Mode = EnemyMode.Charge;
                            s.ModeTimer = Settings.DashDuration;
                        }
                        break;

                    case EnemyMode.Charge:
                        desired = s.ChargeDir * Settings.DashSpeed;
                        s.ModeTimer -= dt;
                        if (s.ModeTimer <= 0f) BeginRecover(ref s);
                        break;

                    case EnemyMode.Recover:
                        s.ModeTimer -= dt;
                        if (s.ModeTimer <= 0f)
                        {
                            s.Mode = EnemyMode.Walk;
                            s.ModeTimer = Settings.DashCooldown;
                        }
                        break;
                }

                s.Velocity = s.Mode == EnemyMode.Charge ? desired : Vector3.MoveTowards(s.Velocity, desired, maxDelta);
                Vector3 step = (s.Velocity + s.Knockback) * dt;
                s.Position += step;
                s.Stride += new Vector2(step.x, step.z).magnitude;
                s.Knockback *= knockDecay;

                // Never stand inside the player.
                Vector3 fromPlayer = s.Position - playerFlat;
                fromPlayer.y = 0f;
                float minDist = stats.ContactRange * 0.85f;
                float fpLen = fromPlayer.magnitude;
                if (fpLen < minDist && fpLen > 1e-4f) s.Position = playerFlat + fromPlayer / fpLen * minDist;

                if (s.Entering)
                {
                    // In through the gate; from then on the arena fence holds as usual.
                    float limit = ArenaLimit(stats.BodyRadius);
                    if (s.Position.x * s.Position.x + s.Position.z * s.Position.z <= limit * limit) s.Entering = false;
                    else s.Position = ClampToLane(ClampToOuter(s.Position), s.Lane);
                }
                Vector3 clamped = s.Entering ? s.Position : ClampToArena(s.Position, stats.BodyRadius, playerOut, playerOutDir);
                if (s.Mode == EnemyMode.Charge && (clamped - s.Position).sqrMagnitude > 1e-6f) BeginRecover(ref s); // hit the fence
                s.Position = clamped;

                Vector3 face = s.Mode == EnemyMode.Windup || s.Mode == EnemyMode.Charge ? s.ChargeDir : s.Entering ? -s.Lane : toN;
                if (face.sqrMagnitude > 1e-6f)
                {
                    float targetHeading = Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg;
                    float turnRate = s.Kind == EnemyKind.Boss ? 70f : s.Kind == EnemyKind.Deka ? 200f : 540f;
                    s.Heading = Mathf.MoveTowardsAngle(s.Heading, targetHeading, turnRate * dt);
                }

                if (!spawning && s.Kind != EnemyKind.Boss && dist <= stats.ContactRange && s.ContactCooldown <= 0f)
                {
                    s.ContactCooldown = Settings.ContactCooldown;
                    s.Knockback = -toN * stats.ContactBounce;
                    s.Velocity = Vector3.zero;
                    if (s.Mode == EnemyMode.Charge) BeginRecover(ref s);
                    contacts?.Add(id);
                }

                if (EnemyKinds.IsBig(s.Kind)) _bigs[_bigCount++] = id;
            }

            ResolveBigBodies();
        }

        void StepDrop(ref EnemyState s, int id, float dt, float dist, in EnemyKindStats stats, Vector3 toN,
            List<int> contacts, List<int> landed)
        {
            s.Velocity = Vector3.zero;
            s.Knockback = Vector3.zero;
            if (toN.sqrMagnitude > 1e-6f) s.Heading = Mathf.Atan2(toN.x, toN.z) * Mathf.Rad2Deg;

            if (s.ModeTimer > 0f)
            {
                s.ModeTimer -= dt;
                return;
            }

            s.LiftSpeed -= Settings.DropGravity * dt;
            s.Lift += s.LiftSpeed * dt;
            if (s.Lift > 0f) return;

            s.Lift = 0f;
            s.LiftSpeed = 0f;
            s.Mode = EnemyMode.Walk;
            landed?.Add(id);
            if (dist <= stats.ContactRange + 1f)
            {
                s.ContactCooldown = Settings.ContactCooldown;
                contacts?.Add(id);
            }
        }

        void BeginRecover(ref EnemyState s)
        {
            s.Mode = EnemyMode.Recover;
            s.ModeTimer = Settings.DashRecover;
        }

        Vector3 Separation(int id, Vector3 position, float sepR, float sepR2)
        {
            Vector3 sep = Vector3.zero;
            int cx = CellCoord(position.x), cz = CellCoord(position.z);
            for (int gz = cz - 1; gz <= cz + 1; gz++)
            {
                if (gz < 0 || gz >= _gridDim) continue;
                for (int gx = cx - 1; gx <= cx + 1; gx++)
                {
                    if (gx < 0 || gx >= _gridDim) continue;
                    int cell = gz * _gridDim + gx;
                    int start = _cellStart[cell], end = start + _cellCount[cell];
                    for (int k = start; k < end; k++)
                    {
                        int other = _sorted[k];
                        if (other == id || EnemyKinds.IsBig(_states[other].Kind)) continue;
                        Vector3 d = position - _states[other].Position;
                        d.y = 0f;
                        float dsq = d.sqrMagnitude;
                        if (dsq >= sepR2) continue;
                        if (dsq < 1e-6f)
                        {
                            // Exactly overlapping: nudge apart deterministically.
                            d = new Vector3((id - other) * 0.01f, 0f, 0.01f);
                            dsq = d.sqrMagnitude;
                        }
                        float dl = Mathf.Sqrt(dsq);
                        sep += d / dl * (1f - dl / sepR);
                    }
                }
            }
            return sep;
        }

        /// <summary>
        /// Big robots shove small ones out of their footprint (positional, so the crowd parts around them)
        /// and keep apart from each other. There are only ever a handful of big robots, so this stays cheap.
        /// </summary>
        void ResolveBigBodies()
        {
            if (_bigCount == 0) return;

            float smallR = Mathf.Max(Settings.Zako.BodyRadius, Settings.Dash.BodyRadius);
            for (int b = 0; b < _bigCount; b++)
            {
                int bid = _bigs[b];
                ref EnemyState big = ref _states[bid];
                float rb = Settings.Stats(big.Kind).BodyRadius;
                int range = Mathf.CeilToInt((rb + smallR) / _cellSize) + 1;
                int cx = CellCoord(big.Position.x), cz = CellCoord(big.Position.z);

                for (int gz = Mathf.Max(0, cz - range); gz <= Mathf.Min(_gridDim - 1, cz + range); gz++)
                for (int gx = Mathf.Max(0, cx - range); gx <= Mathf.Min(_gridDim - 1, cx + range); gx++)
                {
                    int cell = gz * _gridDim + gx;
                    int start = _cellStart[cell], end = start + _cellCount[cell];
                    for (int k = start; k < end; k++)
                    {
                        int other = _sorted[k];
                        ref EnemyState s = ref _states[other];
                        if (!s.Alive || EnemyKinds.IsBig(s.Kind) || s.Mode == EnemyMode.Drop) continue;
                        float minD = rb + Settings.Stats(s.Kind).BodyRadius;
                        Vector3 d = s.Position - big.Position;
                        d.y = 0f;
                        float dsq = d.sqrMagnitude;
                        if (dsq >= minD * minD) continue;
                        if (dsq < 1e-6f) d = new Vector3(0.01f * (other % 7 - 3), 0f, 0.01f);
                        s.Position = ClampToArena(big.Position + d.normalized * minD, Settings.Stats(s.Kind).BodyRadius);
                    }
                }

                for (int c = b + 1; c < _bigCount; c++)
                {
                    ref EnemyState other = ref _states[_bigs[c]];
                    if (big.Mode == EnemyMode.Drop || other.Mode == EnemyMode.Drop) continue;
                    float minD = rb + Settings.Stats(other.Kind).BodyRadius;
                    Vector3 d = other.Position - big.Position;
                    d.y = 0f;
                    float dsq = d.sqrMagnitude;
                    if (dsq >= minD * minD) continue;
                    if (dsq < 1e-6f) d = new Vector3(0.01f, 0f, 0f);
                    float dl = Mathf.Sqrt(Mathf.Max(dsq, 1e-6f));
                    Vector3 fix = d / dl * (minD - dl);
                    // Bosses don't budge; two Deka split the difference.
                    float shareOther = big.Kind == EnemyKind.Boss ? 1f : other.Kind == EnemyKind.Boss ? 0f : 0.5f;
                    other.Position += fix * shareOther;
                    big.Position -= fix * (1f - shareOther);
                }
            }
        }

        float ArenaLimit(float bodyRadius) => Settings.ArenaRadius - Mathf.Max(0f, bodyRadius - 0.7f);

        Vector3 ClampToOuter(Vector3 p)
        {
            p.y = 0f;
            float r = Mathf.Max(Settings.ArenaRadius, Settings.OuterRadius);
            float m2 = p.x * p.x + p.z * p.z;
            if (m2 > r * r) p *= r / Mathf.Sqrt(m2);
            return p;
        }

        /// <summary>Keep an entering enemy within <see cref="SwarmSettings.LaneHalfWidth"/> of its lane's centre line.</summary>
        Vector3 ClampToLane(Vector3 p, Vector3 lane)
        {
            float along = p.x * lane.x + p.z * lane.z;
            Vector3 side = p - lane * along;
            side.y = 0f;
            float w = Settings.LaneHalfWidth;
            if (w > 0f && side.sqrMagnitude > w * w) side *= w / side.magnitude;
            return lane * along + side;
        }

        /// <summary>
        /// Inside the arena fence, except on the player's own line when the player stands out past it:
        /// there the robots may go as far out as the player, within <see cref="SwarmSettings.LaneHalfWidth"/> of the line.
        /// </summary>
        Vector3 ClampToArena(Vector3 p, float bodyRadius, float playerOut, Vector3 playerOutDir)
        {
            float limit = ArenaLimit(bodyRadius);
            if (playerOut <= limit) return ClampToArena(p, bodyRadius);
            float along = p.x * playerOutDir.x + p.z * playerOutDir.z;
            float sideX = p.x - playerOutDir.x * along, sideZ = p.z - playerOutDir.z * along;
            float w = Settings.LaneHalfWidth;
            if (along <= 0f || sideX * sideX + sideZ * sideZ > w * w) return ClampToArena(p, bodyRadius);
            p.y = 0f;
            float m2 = p.x * p.x + p.z * p.z;
            if (m2 > playerOut * playerOut) p *= playerOut / Mathf.Sqrt(m2);
            return p;
        }

        Vector3 ClampToArena(Vector3 p, float bodyRadius)
        {
            p.y = 0f;
            float r = ArenaLimit(bodyRadius);
            float m2 = p.x * p.x + p.z * p.z;
            if (m2 > r * r)
            {
                float k = r / Mathf.Sqrt(m2);
                p.x *= k;
                p.z *= k;
            }
            return p;
        }

        int CellCoord(float v) => Mathf.Clamp((int)((v - _gridOrigin) / _cellSize), 0, _gridDim - 1);

        void BuildGrid()
        {
            Array.Clear(_cellCount, 0, _cellCount.Length);
            for (int i = 0; i < _activeCount; i++)
            {
                int id = _active[i];
                int cell = CellCoord(_states[id].Position.z) * _gridDim + CellCoord(_states[id].Position.x);
                _cellOf[i] = cell;
                _cellCount[cell]++;
            }

            int run = 0;
            for (int c = 0; c < _cellStart.Length; c++)
            {
                _cellStart[c] = run;
                run += _cellCount[c];
            }

            // Fill using _cellCount as a cursor, then restore it.
            Array.Clear(_cellCount, 0, _cellCount.Length);
            for (int i = 0; i < _activeCount; i++)
            {
                int cell = _cellOf[i];
                _sorted[_cellStart[cell] + _cellCount[cell]++] = _active[i];
            }
        }
    }
}
