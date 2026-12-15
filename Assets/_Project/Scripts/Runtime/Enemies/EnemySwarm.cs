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
        [Tooltip("Enemies are kept inside this radius around the origin.")]
        public float ArenaRadius;

        [Header("Movement")]
        public float MoveSpeed;
        [Range(0f, 0.9f)] public float SpeedJitter;
        public float Acceleration;
        [Tooltip("Seconds an enemy stays put while it pops into existence.")]
        public float SpawnTime;

        [Header("Crowd")]
        public float SeparationRadius;
        public float SeparationStrength;

        [Header("Combat")]
        public float MaxHp;
        [Tooltip("Generous hit sphere radius (the design calls for big hitboxes).")]
        public float HitRadius;
        [Tooltip("Height of the hit sphere / aim point above the feet.")]
        public float AimHeight;
        public float KnockbackDecay;

        [Header("Body slam")]
        [Tooltip("Horizontal distance from the player at which a slam lands.")]
        public float ContactRange;
        public float ContactCooldown;
        [Tooltip("Speed the enemy bounces back with after a slam.")]
        public float ContactBounce;

        public static SwarmSettings Default => new SwarmSettings
        {
            ArenaRadius = 27f,
            MoveSpeed = 3.4f,
            SpeedJitter = 0.3f,
            Acceleration = 9f,
            SpawnTime = 0.35f,
            SeparationRadius = 1.25f,
            SeparationStrength = 5.5f,
            MaxHp = 2f,
            HitRadius = 0.9f,
            AimHeight = 0.85f,
            KnockbackDecay = 9f,
            ContactRange = 1.4f,
            ContactCooldown = 1.0f,
            ContactBounce = 7f,
        };
    }

    public struct EnemyState
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public Vector3 Knockback;
        public float Hp;
        public float Speed;
        public float ContactCooldown;
        public float Age;
        /// <summary>Facing yaw in degrees.</summary>
        public float Heading;
        public int Variant;
        /// <summary>Free-form owner tag (e.g. 1 = spawned by the wave director).</summary>
        public int Tag;
        public bool Alive;
    }

    /// <summary>
    /// Data-oriented simulation of the grunt swarm. Struct arrays, an index-swap active list, and a
    /// uniform-grid spatial hash keep it allocation-free and O(n) per frame, which is what lets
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
            for (int i = 0; i < capacity; i++)
            {
                _free[i] = capacity - 1 - i; // pop yields 0,1,2...
                _activeIndex[i] = -1;
            }
            _freeCount = capacity;
            _rng = new System.Random(seed);

            _cellSize = Mathf.Max(0.5f, settings.SeparationRadius);
            float extent = Mathf.Max(1f, settings.ArenaRadius) + 2f;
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

        public Vector3 AimPoint(int id) => _states[id].Position + new Vector3(0f, Settings.AimHeight, 0f);

        /// <returns>The slot id, or -1 when the swarm is full.</returns>
        public int Spawn(Vector3 position, int variant = 0, int tag = 0)
        {
            if (_freeCount == 0) return -1;

            int id = _free[--_freeCount];
            float jitter = 1f + ((float)_rng.NextDouble() * 2f - 1f) * Settings.SpeedJitter;
            position.y = 0f;
            Vector3 toCenter = -position;
            float heading = toCenter.sqrMagnitude > 1e-4f ? Mathf.Atan2(toCenter.x, toCenter.z) * Mathf.Rad2Deg : 0f;

            _states[id] = new EnemyState
            {
                Position = ClampToArena(position),
                Hp = Settings.MaxHp,
                Speed = Settings.MoveSpeed * jitter,
                Heading = heading,
                Variant = variant,
                Tag = tag,
                Alive = true,
            };
            _activeIndex[id] = _activeCount;
            _active[_activeCount++] = id;
            return id;
        }

        /// <param name="push">Knockback impulse (velocity) applied on a non-lethal hit.</param>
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

            push.y = 0f;
            s.Knockback += push;
            return HitResult.Damaged;
        }

        /// <summary>Remove an enemy without it counting as damage (e.g. arena reset).</summary>
        public void Despawn(int id)
        {
            if (!IsAlive(id)) return;

            _states[id].Alive = false;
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

            float r2 = Settings.HitRadius * Settings.HitRadius;
            for (int i = 0; i < _activeCount; i++)
            {
                int id = _active[i];
                Vector3 oc = AimPoint(id) - origin;
                float tca = Vector3.Dot(oc, direction);
                float d2 = oc.sqrMagnitude - tca * tca;
                if (d2 > r2) continue;

                float thc = Mathf.Sqrt(r2 - d2);
                float t = tca - thc;
                if (t < 0f) t = tca + thc; // origin inside the sphere
                if (t < 0f || t >= hitDistance) continue;

                hitDistance = t;
                hitId = id;
            }
            return hitId >= 0;
        }

        /// <summary>Copy aim points of all alive enemies (for auto-aim). Returns the count written.</summary>
        public int FillAimPoints(Vector3[] points, int[] ids)
        {
            int n = Mathf.Min(_activeCount, Mathf.Min(points.Length, ids.Length));
            for (int i = 0; i < n; i++)
            {
                int id = _active[i];
                ids[i] = id;
                points[i] = AimPoint(id);
            }
            return n;
        }

        /// <summary>Advance the swarm. Ids of enemies that body-slammed the player are appended to <paramref name="contacts"/>.</summary>
        public void Step(float dt, Vector3 playerPosition, List<int> contacts)
        {
            if (dt <= 0f || _activeCount == 0) return;

            BuildGrid();

            float sepR = Settings.SeparationRadius;
            float sepR2 = sepR * sepR;
            float knockDecay = Mathf.Exp(-Settings.KnockbackDecay * dt);
            float maxDelta = Settings.Acceleration * dt;

            for (int i = 0; i < _activeCount; i++)
            {
                int id = _active[i];
                ref EnemyState s = ref _states[id];
                s.Age += dt;
                s.ContactCooldown -= dt;

                Vector3 to = playerPosition - s.Position;
                to.y = 0f;
                float dist = to.magnitude;
                Vector3 toN = dist > 1e-4f ? to / dist : Vector3.zero;

                Vector3 desired = Vector3.zero;
                bool spawning = s.Age < Settings.SpawnTime;
                if (!spawning)
                {
                    desired = toN * s.Speed;

                    // Separation from neighbours so the horde reads as a crowd, not a blob.
                    Vector3 sep = Vector3.zero;
                    int cx = CellCoord(s.Position.x), cz = CellCoord(s.Position.z);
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
                                if (other == id) continue;
                                Vector3 d = s.Position - _states[other].Position;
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
                    desired += sep * Settings.SeparationStrength;
                }

                s.Velocity = Vector3.MoveTowards(s.Velocity, desired, maxDelta);
                s.Position += (s.Velocity + s.Knockback) * dt;
                s.Knockback *= knockDecay;

                // Never stand inside the player.
                Vector3 fromPlayer = s.Position - playerPosition;
                fromPlayer.y = 0f;
                float minDist = Settings.ContactRange * 0.85f;
                float fpLen = fromPlayer.magnitude;
                if (fpLen < minDist && fpLen > 1e-4f)
                    s.Position = new Vector3(playerPosition.x, 0f, playerPosition.z) + fromPlayer / fpLen * minDist;

                s.Position = ClampToArena(s.Position);

                if (dist > 1e-3f)
                {
                    float targetHeading = Mathf.Atan2(toN.x, toN.z) * Mathf.Rad2Deg;
                    s.Heading = Mathf.MoveTowardsAngle(s.Heading, targetHeading, 540f * dt);
                }

                if (!spawning && dist <= Settings.ContactRange && s.ContactCooldown <= 0f)
                {
                    s.ContactCooldown = Settings.ContactCooldown;
                    s.Knockback = -toN * Settings.ContactBounce;
                    s.Velocity = Vector3.zero;
                    contacts?.Add(id);
                }
            }
        }

        Vector3 ClampToArena(Vector3 p)
        {
            p.y = 0f;
            float r = Settings.ArenaRadius;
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
