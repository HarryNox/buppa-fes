using System;
using System.Collections.Generic;
using BuppaFes.Core;
using BuppaFes.Feedback;
using UnityEngine;
using UnityEngine.Rendering;

namespace BuppaFes.Enemies
{
    public readonly struct EnemyKilledInfo
    {
        public readonly Vector3 Position;
        public readonly int Variant;
        public readonly int Tag;
        public readonly EnemyKind Kind;

        public EnemyKilledInfo(Vector3 position, int variant, int tag, EnemyKind kind = EnemyKind.Zako)
        {
            Position = position;
            Variant = variant;
            Tag = tag;
            Kind = kind;
        }
    }

    /// <summary>Result of an area attack: how many enemies were hit, and how many of those died.</summary>
    public readonly struct AreaHit
    {
        public readonly int Hit;
        public readonly int Killed;

        public AreaHit(int hit, int killed)
        {
            Hit = hit;
            Killed = killed;
        }
    }

    [Serializable]
    public struct EnemyKindVisual
    {
        public string Name;
        [Tooltip("Imported FBX with one mesh per joint (Enemy_*.fbx).")]
        public GameObject Model;
        [Tooltip("Imported FBX with the debris pieces (Enemy_*_Debris.fbx).")]
        public GameObject Debris;
        [Tooltip("One material per colour variant (GPU instancing on).")]
        public Material[] Materials;
        [Tooltip("Explosion colour per variant.")]
        public Color[] ExplosionColors;
        public float ExplosionScale;
    }

    /// <summary>
    /// Bridges the pure <see cref="EnemySwarm"/> simulation to the scene: instanced drawing of the
    /// jointed robot models with procedural animation, hit flash, kill effects with model debris,
    /// chain explosions, the boss entrance, body-slam damage, and the area-damage API used by weapons
    /// and the festival bomb. Nothing is instantiated or allocated during play.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class EnemySystem : MonoBehaviour
    {
        [SerializeField] int capacity = 320;
        [SerializeField] SwarmSettings settings = SwarmSettings.Default;

        [Header("Visuals")]
        [Tooltip("Indexed by EnemyKind: Zako, Dash, Deka, Boss.")]
        [SerializeField] EnemyKindVisual[] kinds = new EnemyKindVisual[EnemyKinds.Count];
        [Tooltip("Replaces every part's material for a moment when hit.")]
        [SerializeField] Material flashMaterial;
        [Tooltip("The boss's hit flash: a warm red instead of white, so the huge model reads as 'hurt' rather than turning into a white silhouette.")]
        [SerializeField] Material bossFlashMaterial;
        [Tooltip("Real-time seconds (hit-stop does not stretch it).")]
        [SerializeField] float flashDuration = 0.07f;
        [Tooltip("Minimum dark time between two flashes, so a laser or a hail of bullets makes the robot blink instead of turning into a white silhouette.")]
        [SerializeField] float flashGap = 0.06f;
        [SerializeField] int debrisCapacity = 900;
        [Tooltip("How much of the killing blow's push the wreck keeps (area weapons throw it).")]
        [SerializeField] float killFling = 0.7f;
        [Tooltip("Mass damage (festival bomb) takes this share of a boss's full health instead of its raw damage.")]
        [SerializeField, Range(0f, 1f)] float bossMassDamageFraction = 0.35f;
        [Tooltip("Flat quad drawn on the ground where a boss is about to land.")]
        [SerializeField] Mesh warningMesh;
        [SerializeField] Material warningMaterial;

        [Header("Kill feel")]
        [SerializeField] float hitStopOnKill = 0.045f;
        [SerializeField] float shakeOnKill = 0.18f;
        [Tooltip("Kills further away than this give less shake.")]
        [SerializeField] float shakeFalloffDistance = 18f;
        [Tooltip("Full explosion effects per frame; further kills in the same frame only throw debris.")]
        [SerializeField] int maxKillFxPerFrame = 24;
        [SerializeField] int maxHitFxPerFrame = 24;

        [Header("Deka chain blast")]
        [SerializeField] float dekaBlastRadius = 5.5f;
        [SerializeField] float dekaBlastDamage = 6f;
        [SerializeField] float dekaBlastKnockback = 14f;
        [SerializeField] float dekaBlastDelay = 0.12f;

        [Header("Boss")]
        [SerializeField] float bossLandRadius = 11f;
        [SerializeField] float bossLandKnockback = 18f;
        [SerializeField] float bossDeathRadius = 11f;
        [SerializeField] float bossDeathDamage = 40f;

        public EnemySwarm Swarm { get; private set; }
        public int AliveCount => Swarm.AliveCount;
        /// <summary>Multiplier on every body slam (the wave spawner raises it as waves go on).</summary>
        public float ContactDamageScale { get; set; } = 1f;
        public int Capacity => capacity;
        public SwarmSettings Settings => settings;
        /// <summary>Flying wreckage of destroyed robots.</summary>
        public DebrisSystem Debris => _debris;

        /// <summary>Colour variants of the grunt (other kinds have one look).</summary>
        public int VariantCount => _renderer != null && _renderer.HasKind(EnemyKind.Zako) ? _renderer.VariantCount(EnemyKind.Zako) : 1;

        public event Action<EnemyKilledInfo> EnemyKilled;
        public event Action<int, HitResult> EnemyHit;
        /// <summary>A boss touched down (position on the ground).</summary>
        public event Action<Vector3> BossLanded;
        /// <summary>A boss was destroyed.</summary>
        public event Action<Vector3> BossDefeated;

        struct Blast
        {
            public Vector3 Center;
            public float Time;
            public float Radius;
            public float Damage;
            public float Knockback;
            public float FxScale;
            public Color Color;
        }

        EnemyRenderer _renderer;
        DebrisSystem _debris;
        float[] _flashUntil;
        float[] _hitPunch;
        int[] _strikeStamp;
        int _strikeCounter;
        /// <summary>Share of a boss's full health that one mass strike (festival bomb) takes.</summary>
        public float BossMassDamageFraction => bossMassDamageFraction;
        readonly List<int> _contacts = new List<int>(32);
        readonly List<int> _landed = new List<int>(4);
        readonly List<int> _slams = new List<int>(4);
        readonly Blast[] _blasts = new Blast[64];
        int _blastCount;
        int _fxFrame = -1;
        int _killFxThisFrame;
        int _hitFxThisFrame;
        RenderParams _warningParams;
        static readonly Bounds ArenaBounds = new Bounds(new Vector3(0f, 20f, 0f), new Vector3(90f, 60f, 90f));

        void Awake()
        {
            Swarm = new EnemySwarm(capacity, settings, Environment.TickCount);
            _flashUntil = new float[capacity];
            _hitPunch = new float[capacity];
            _strikeStamp = new int[capacity];
            _renderer = new EnemyRenderer();
            _debris = new DebrisSystem(debrisCapacity);

            for (int k = 0; k < EnemyKinds.Count && k < kinds.Length; k++)
            {
                EnemyKindVisual v = kinds[k];
                if (v.Model == null || v.Materials == null || v.Materials.Length == 0) continue;
                Material flash = (EnemyKind)k == EnemyKind.Boss && bossFlashMaterial != null ? bossFlashMaterial : flashMaterial;
                _renderer.SetKind((EnemyKind)k, EnemyRig.FromModel(v.Model), v.Materials, flash, capacity, ArenaBounds);
                if (v.Debris != null) _debris.SetKind((EnemyKind)k, EnemyRig.FromModel(v.Debris), v.Materials, ArenaBounds);
            }

            if (warningMaterial != null)
                _warningParams = new RenderParams(warningMaterial) { worldBounds = ArenaBounds, shadowCastingMode = ShadowCastingMode.Off };
        }

        // ------------------------------------------------------------------ spawning

        /// <summary>Spawn a grunt (kept for existing callers).</summary>
        /// <returns>The enemy id, or -1 if the pool is full.</returns>
        public int Spawn(Vector3 position, int variant, int tag = 0, bool puff = true) =>
            Spawn(EnemyKind.Zako, position, variant, tag, puff);

        /// <param name="speedScale">Difficulty multiplier on walking speed.</param>
        /// <param name="hpScale">Difficulty multiplier on hit points.</param>
        /// <returns>The enemy id, or -1 if the pool is full.</returns>
        public int Spawn(EnemyKind kind, Vector3 position, int variant = 0, int tag = 0, bool puff = true,
            float speedScale = 1f, float hpScale = 1f) =>
            Spawn(kind, position, Vector3.zero, variant, tag, puff, speedScale, hpScale);

        /// <param name="lane">Direction from the centre out through the entrance the enemy walks in by
        /// (zero: appear inside the arena). See <see cref="EnemySwarm.Spawn(Vector3, Vector3, int, int, EnemyKind, float, float)"/>.</param>
        public int Spawn(EnemyKind kind, Vector3 position, Vector3 lane, int variant = 0, int tag = 0, bool puff = true,
            float speedScale = 1f, float hpScale = 1f)
        {
            int variants = _renderer.HasKind(kind) ? _renderer.VariantCount(kind) : 1;
            variant = Mathf.Clamp(variant, 0, variants - 1);
            int id = Swarm.Spawn(position, lane, variant, tag, kind, speedScale, hpScale);
            if (id < 0) return -1;

            _flashUntil[id] = 0f;
            _hitPunch[id] = 0f;
            _strikeStamp[id] = 0;

            if (puff && kind != EnemyKind.Boss)
            {
                Game game = Game.Instance;
                if (game != null && game.Fx != null) game.Fx.SpawnPuff(Swarm.Get(id).Position);
            }
            return id;
        }

        /// <summary>Remove every enemy, debris piece and pending blast without effects (restart / tests).</summary>
        public void ClearAll()
        {
            Swarm.Clear();
            _debris.Clear();
            _blastCount = 0;
        }

        // ------------------------------------------------------------------ damage API

        /// <summary>Apply a bullet hit and play all hit / kill feedback.</summary>
        public HitResult ApplyHit(int id, float damage, Vector3 push, Vector3 point, Vector3 normal) =>
            Hit(id, damage, push, point, normal);

        /// <summary>
        /// Explosion-style damage: every enemy whose hit sphere overlaps the sphere takes damage
        /// (full at the centre, <paramref name="edgeScale"/> x at the rim) and is pushed outward.
        /// </summary>
        public AreaHit DamageInRadius(Vector3 center, float radius, float damage, float knockback = 0f, float edgeScale = 0.5f)
        {
            int hit = 0, killed = 0;
            if (!(radius > 0f)) return new AreaHit(0, 0);

            for (int i = Swarm.AliveCount - 1; i >= 0; i--)
            {
                int id = Swarm.ActiveId(i);
                Vector3 aim = Swarm.AimPoint(id);
                float r = Swarm.HitRadius(id);
                Vector3 d = aim - center;
                float dist = d.magnitude;
                if (dist > radius + r) continue;

                Vector3 dir = dist > 1e-4f ? d / dist : Vector3.up;
                Vector3 flat = Flat(d);
                float t = Mathf.Clamp01((dist - r) / radius);
                Vector3 push = (flat.sqrMagnitude > 0f ? flat : RandomFlat()) * (knockback * Mathf.Lerp(1f, 0.4f, t));
                HitResult res = Hit(id, damage * Mathf.Lerp(1f, edgeScale, t), push, aim - dir * r, -dir);
                Count(res, ref hit, ref killed);
            }
            return new AreaHit(hit, killed);
        }

        /// <summary>Push every enemy inside the sphere outward (no damage). Returns how many were pushed.</summary>
        public int KnockbackInRadius(Vector3 center, float radius, float speed)
        {
            int pushed = 0;
            if (!(radius > 0f)) return 0;
            for (int i = 0; i < Swarm.AliveCount; i++)
            {
                int id = Swarm.ActiveId(i);
                Vector3 d = Flat(Swarm.Get(id).Position - center, true);
                float dist = (Swarm.Get(id).Position - new Vector3(center.x, 0f, center.z)).magnitude;
                if (dist > radius + Swarm.HitRadius(id)) continue;
                Swarm.Push(id, d * speed * Mathf.Lerp(1f, 0.5f, dist / radius));
                pushed++;
            }
            return pushed;
        }

        /// <summary>
        /// Piercing line (laser): every enemy whose hit sphere, grown by <paramref name="halfWidth"/>,
        /// crosses the segment takes the full damage.
        /// </summary>
        public AreaHit DamageAlongLine(Vector3 origin, Vector3 direction, float length, float halfWidth, float damage, float knockback = 0f)
        {
            int hit = 0, killed = 0;
            if (direction.sqrMagnitude < 1e-12f || !(length > 0f)) return new AreaHit(0, 0);
            direction.Normalize();
            Vector3 push = Flat(direction) * knockback;

            for (int i = Swarm.AliveCount - 1; i >= 0; i--)
            {
                int id = Swarm.ActiveId(i);
                Vector3 aim = Swarm.AimPoint(id);
                if (!EnemySwarm.RaySphere(origin, direction, aim, Swarm.HitRadius(id) + Mathf.Max(0f, halfWidth), out float t) || t > length)
                    continue;
                Vector3 closest = origin + direction * Mathf.Clamp(Vector3.Dot(aim - origin, direction), 0f, length);
                HitResult res = Hit(id, damage, push, closest, -direction);
                Count(res, ref hit, ref killed);
            }
            return new AreaHit(hit, killed);
        }

        /// <summary>
        /// Shotgun cone: every enemy whose hit sphere reaches into the cone takes damage from
        /// <paramref name="nearDamage"/> (at the muzzle) to <paramref name="farDamage"/> (at
        /// <paramref name="range"/>) and is pushed along the shot, fanned out from the axis.
        /// </summary>
        public AreaHit DamageInCone(Vector3 origin, Vector3 direction, float range, float halfAngleDeg,
            float nearDamage, float farDamage, float nearPush = 0f, float farPush = 0f)
        {
            int hit = 0, killed = 0;
            if (direction.sqrMagnitude < 1e-12f || !(range > 0f)) return new AreaHit(0, 0);
            Vector3 dir = direction.normalized;
            float tan = Mathf.Tan(Mathf.Clamp(halfAngleDeg, 0f, 89f) * Mathf.Deg2Rad);

            for (int i = Swarm.AliveCount - 1; i >= 0; i--)
            {
                int id = Swarm.ActiveId(i);
                Vector3 aim = Swarm.AimPoint(id);
                float r = Swarm.HitRadius(id);
                Vector3 v = aim - origin;
                float a = Vector3.Dot(v, dir);
                if (a < -r || a > range + r) continue;
                Vector3 side = v - dir * a;
                float allowed = Mathf.Max(0f, a) * tan + r;
                if (side.sqrMagnitude > allowed * allowed) continue;

                float t = Mathf.Clamp01(a / range);
                Vector3 pushDir = Flat(dir + side * 0.35f);
                if (pushDir.sqrMagnitude < 0.5f) pushDir = Flat(dir, true);
                Vector3 push = pushDir * Mathf.Lerp(nearPush, farPush, t);
                HitResult res = Hit(id, Mathf.Lerp(nearDamage, farDamage, t), push, aim - dir * Mathf.Min(r, 0.5f), -dir);
                Count(res, ref hit, ref killed);
            }
            return new AreaHit(hit, killed);
        }

        /// <summary>
        /// Festival bomb, all at once: damage every enemy on the ground (a boss still falling from
        /// the sky is spared), pushing them away from <paramref name="from"/>. A boss takes
        /// <see cref="bossMassDamageFraction"/> of its health instead (see <see cref="Sweep"/>).
        /// </summary>
        public AreaHit DamageAll(float damage, Vector3 from, float knockback = 0f) =>
            Sweep(BeginStrike(), from, float.PositiveInfinity, damage, knockback);

        /// <summary>Start a new mass strike (see <see cref="Sweep"/>). Returns its id.</summary>
        public int BeginStrike()
        {
            _strikeCounter = _strikeCounter == int.MaxValue ? 1 : _strikeCounter + 1;
            return _strikeCounter;
        }

        /// <summary>
        /// Expanding blast front for <paramref name="strike"/>: every grounded enemy within
        /// <paramref name="radius"/> (flat distance from <paramref name="from"/>) that this strike
        /// has not hit yet takes the damage and is blown outward. Call it every frame with a growing
        /// radius; each enemy is hit at most once per strike. Bosses take
        /// <see cref="bossMassDamageFraction"/> of their full health rather than <paramref name="damage"/>.
        /// </summary>
        public AreaHit Sweep(int strike, Vector3 from, float radius, float damage, float knockback = 0f)
        {
            int hit = 0, killed = 0;
            float r2 = radius * radius;
            for (int i = Swarm.AliveCount - 1; i >= 0; i--)
            {
                int id = Swarm.ActiveId(i);
                if (_strikeStamp[id] == strike) continue;
                ref readonly EnemyState s = ref Swarm.Get(id);
                if (s.Mode == EnemyMode.Drop) continue;
                Vector3 d = s.Position - from;
                d.y = 0f;
                if (d.sqrMagnitude > r2) continue;

                _strikeStamp[id] = strike;
                float dmg = s.Kind == EnemyKind.Boss ? Mathf.Min(damage, s.MaxHp * bossMassDamageFraction) : damage;
                Vector3 aim = Swarm.AimPoint(id);
                Vector3 flat = Flat(d, true);
                if (d.sqrMagnitude < 1e-6f) flat = RandomFlat();
                HitResult res = Hit(id, dmg, flat * knockback, aim - flat * Swarm.HitRadius(id), -flat);
                Count(res, ref hit, ref killed);
            }
            return new AreaHit(hit, killed);
        }

        static void Count(HitResult res, ref int hit, ref int killed)
        {
            if (res == HitResult.None) return;
            hit++;
            if (res == HitResult.Killed) killed++;
        }

        static Vector3 RandomFlat()
        {
            float a = UnityEngine.Random.value * Mathf.PI * 2f;
            return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
        }

        static Vector3 Flat(Vector3 v, bool fallback = false)
        {
            v.y = 0f;
            float m = v.magnitude;
            if (m > 1e-4f) return v / m;
            return fallback ? Vector3.forward : Vector3.zero;
        }

        HitResult Hit(int id, float damage, Vector3 push, Vector3 point, Vector3 normal)
        {
            if (!Swarm.IsAlive(id)) return HitResult.None;

            EnemyState before = Swarm.Get(id);
            Matrix4x4 root = RootMatrix(id, before);
            HitResult result = Swarm.ApplyDamage(id, damage, push);
            Game game = Game.Instance;
            BeginFxFrame();

            if (result == HitResult.Damaged)
            {
                // Real time: during a hit-stop (time scale 0.02) game time would hold the flash for seconds.
                float now = Time.unscaledTime;
                if (now >= _flashUntil[id] + flashGap) _flashUntil[id] = now + flashDuration;
                _hitPunch[id] = 1f;
                if (game != null && _hitFxThisFrame++ < maxHitFxPerFrame)
                {
                    if (game.Fx != null) game.Fx.EnemyHit(point, normal);
                    if (game.Sfx != null) game.Sfx.PlayHit(point, EnemyKinds.IsBig(before.Kind));
                }
            }
            else if (result == HitResult.Killed)
            {
                OnKilled(before, root, point, normal, push);
            }

            if (result != HitResult.None) EnemyHit?.Invoke(id, result);
            return result;
        }

        void BeginFxFrame()
        {
            if (_fxFrame == Time.frameCount) return;
            _fxFrame = Time.frameCount;
            _killFxThisFrame = 0;
            _hitFxThisFrame = 0;
        }

        void OnKilled(in EnemyState before, in Matrix4x4 root, Vector3 point, Vector3 normal, Vector3 push)
        {
            Game game = Game.Instance;
            EnemyKindStats stats = settings.Stats(before.Kind);
            Vector3 center = before.Position + Vector3.up * (stats.AimHeight + before.Lift);
            // The killing blow throws the wreck: debris inherits the push (scaled by how heavy the
            // robot is) with some lift, and bursts from the side the blow came from.
            Vector3 blow = push * stats.KnockbackScale;
            float blowSpeed = blow.magnitude;
            Vector3 fling = before.Knockback * 0.3f + blow * killFling + Vector3.up * (blowSpeed * killFling * 0.35f);
            Vector3 burstFrom = blowSpeed > 1f ? center - blow / blowSpeed * 0.5f : center;
            EnemyKindVisual visual = (int)before.Kind < kinds.Length ? kinds[(int)before.Kind] : default;
            Color color = visual.ExplosionColors != null && visual.ExplosionColors.Length > 0
                ? visual.ExplosionColors[Mathf.Clamp(before.Variant, 0, visual.ExplosionColors.Length - 1)]
                : Color.white;
            float fxScale = visual.ExplosionScale > 0f ? visual.ExplosionScale : 1f;
            bool fullFx = _killFxThisFrame++ < maxKillFxPerFrame;

            switch (before.Kind)
            {
                case EnemyKind.Boss:
                    _debris.Burst(before.Kind, before.Variant, root, center, Vector3.zero, 1.5f, sets: 3);
                    QueueBossFinale(before.Position, color);
                    break;
                case EnemyKind.Deka:
                    _debris.Burst(before.Kind, before.Variant, root, burstFrom, fling, 1.2f);
                    QueueBlast(center, dekaBlastDelay, dekaBlastRadius, dekaBlastDamage, dekaBlastKnockback, 2.2f, new Color(1f, 0.55f, 0.2f));
                    break;
                default:
                    _debris.Burst(before.Kind, before.Variant, root, burstFrom, fling, before.Kind == EnemyKind.Dash ? 1.15f : 1f);
                    break;
            }

            if (game != null)
            {
                if (fullFx && game.Fx != null)
                {
                    game.Fx.EnemyHit(point, normal);
                    game.Fx.Explosion(center, color, fxScale, cubeDebris: false);
                }
                if (game.Sfx != null) game.Sfx.PlayKill(center, before.Kind == EnemyKind.Boss ? BlastSize.Huge : EnemyKinds.IsBig(before.Kind) ? BlastSize.Big : BlastSize.Small);
                if (game.HitStop != null)
                {
                    if (before.Kind == EnemyKind.Boss) game.HitStop.Request(0.28f, force: true);
                    else game.HitStop.Request(EnemyKinds.IsBig(before.Kind) ? hitStopOnKill * 1.8f : hitStopOnKill);
                }
                AddShake(game, center, before.Kind == EnemyKind.Boss ? 1f : EnemyKinds.IsBig(before.Kind) ? shakeOnKill * 2f : shakeOnKill);
            }

            EnemyKilled?.Invoke(new EnemyKilledInfo(before.Position, before.Variant, before.Tag, before.Kind));
            if (before.Kind == EnemyKind.Boss) BossDefeated?.Invoke(before.Position);
        }

        void AddShake(Game game, Vector3 at, float amount)
        {
            if (game.Shake == null) return;
            float k = 1f;
            if (game.PlayerController != null)
                k = Mathf.Lerp(1f, 0.35f, Vector3.Distance(game.PlayerController.transform.position, at) / shakeFalloffDistance);
            game.Shake.AddTrauma(amount * k);
        }

        void QueueBlast(Vector3 center, float delay, float radius, float damage, float knockback, float fxScale, Color color)
        {
            if (_blastCount >= _blasts.Length) return;
            _blasts[_blastCount++] = new Blast
            {
                Center = center,
                Time = Time.time + delay,
                Radius = radius,
                Damage = damage,
                Knockback = knockback,
                FxScale = fxScale,
                Color = color,
            };
        }

        void QueueBossFinale(Vector3 feet, Color color)
        {
            // A ripple of secondary blasts across the float, then one huge blast that clears the area.
            for (int i = 0; i < 6; i++)
            {
                Vector2 r = UnityEngine.Random.insideUnitCircle * 3.2f;
                Vector3 p = feet + new Vector3(r.x, UnityEngine.Random.Range(1.5f, 6.5f), r.y);
                QueueBlast(p, 0.12f + i * 0.16f, 0f, 0f, 0f, 2.6f, color);
            }
            QueueBlast(feet + Vector3.up * 3f, 1.15f, bossDeathRadius, bossDeathDamage, 22f, 5f, new Color(1f, 0.8f, 0.35f));
        }

        void RunBlasts()
        {
            float now = Time.time;
            for (int i = _blastCount - 1; i >= 0; i--)
            {
                if (_blasts[i].Time > now) continue;
                Blast b = _blasts[i];
                _blasts[i] = _blasts[--_blastCount];

                Game game = Game.Instance;
                if (game != null)
                {
                    if (game.Fx != null) game.Fx.Explosion(b.Center, b.Color, b.FxScale);
                    if (game.Sfx != null) game.Sfx.Play(b.FxScale >= 4f ? game.Sfx.ExplodeHuge : game.Sfx.ExplodeBig, b.Center);
                    if (game.HitStop != null && b.Radius > 0f) game.HitStop.Request(0.05f);
                    AddShake(game, b.Center, b.Radius > 0f ? 0.45f : 0.3f);
                }
                if (b.Radius > 0f) DamageInRadius(b.Center, b.Radius, b.Damage, b.Knockback);
            }
        }

        /// <summary>A boss brought its arms down (hit or miss): ground shock so the tell has a pay-off.</summary>
        void OnBossSlam(int id)
        {
            ref readonly EnemyState s = ref Swarm.Get(id);
            Vector3 front = s.Position + s.ChargeDir * (settings.Boss.BodyRadius + 0.6f);
            Game game = Game.Instance;
            if (game == null) return;
            if (game.Fx != null)
            {
                for (int i = 0; i < 6; i++)
                {
                    float a = i * Mathf.PI * 2f / 6f;
                    game.Fx.SpawnPuff(front + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 1.4f);
                }
            }
            if (game.Sfx != null) game.Sfx.Play(game.Sfx.ExplodeBig, front, 0.8f);
            AddShake(game, front, 0.55f);
        }

        void OnBossLanded(int id)
        {
            Vector3 feet = Swarm.Get(id).Position;
            KnockbackInRadius(feet, bossLandRadius, bossLandKnockback);

            Game game = Game.Instance;
            if (game != null)
            {
                if (game.Fx != null)
                {
                    game.Fx.Explosion(feet + Vector3.up * 0.5f, new Color(0.55f, 0.45f, 0.6f), 3.2f);
                    for (int i = 0; i < 12; i++)
                    {
                        float a = i * Mathf.PI * 2f / 12f;
                        game.Fx.SpawnPuff(feet + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 4.2f);
                    }
                }
                if (game.Sfx != null) game.Sfx.Play(game.Sfx.ExplodeHuge, feet, 0.85f);
                if (game.HitStop != null) game.HitStop.Request(0.12f, force: true);
                AddShake(game, feet, 1f);
            }
            BossLanded?.Invoke(feet);
        }

        // ------------------------------------------------------------------ frame

        void Update()
        {
            Game game = Game.Instance;
            if (game != null && game.State == GameState.Paused) return;

            Vector3 player = game != null && game.PlayerController != null
                ? game.PlayerController.transform.position
                : Vector3.zero;

            float dt = Time.deltaTime;
            _contacts.Clear();
            _landed.Clear();
            _slams.Clear();
            Swarm.Step(dt, player, _contacts, _landed, _slams);

            for (int i = 0; i < _landed.Count; i++) OnBossLanded(_landed[i]);
            for (int i = 0; i < _slams.Count; i++) OnBossSlam(_slams[i]);

            if (game != null && game.State == GameState.Playing && game.PlayerHealth != null)
            {
                for (int i = 0; i < _contacts.Count; i++)
                {
                    ref readonly EnemyState s = ref Swarm.Get(_contacts[i]);
                    // The wave ramp hardens the crowd; a boss always hits the same (it is a set piece, not a wall).
                    float scale = s.Kind == EnemyKind.Boss ? 1f : ContactDamageScale;
                    float taken = game.PlayerHealth.TakeContactHit(s.Position, settings.Stats(s.Kind).ContactDamage * scale);
                    if (taken > 0f) break; // one slam per invulnerability window
                }
            }

            RunBlasts();
            _debris.Step(dt);
        }

        void LateUpdate()
        {
            float now = Time.unscaledTime; // flashes run on real time (see Hit)
            float dt = Time.deltaTime;

            _renderer.BeginFrame();
            for (int i = 0; i < Swarm.AliveCount; i++)
            {
                int id = Swarm.ActiveId(i);
                if (_hitPunch[id] > 0f) _hitPunch[id] = Mathf.Max(0f, _hitPunch[id] - dt * 9f);
                ref readonly EnemyState s = ref Swarm.Get(id);
                _renderer.Add(s.Kind, s.Variant, now < _flashUntil[id], RootMatrix(id, s), s, id);

                if (s.Mode == EnemyMode.Drop && warningMesh != null && warningMaterial != null) DrawWarning(s);
                if (s.Kind == EnemyKind.Boss && s.Mode == EnemyMode.Windup && warningMesh != null && warningMaterial != null) DrawSlamWarning(s);
            }
            _renderer.Draw();
            _debris.Draw();
        }

        void DrawWarning(in EnemyState s)
        {
            float pulse = 1f + Mathf.Sin(Time.time * 14f) * 0.08f;
            float grow = s.ModeTimer > 0f ? Mathf.Lerp(1f, 0.55f, s.ModeTimer / Mathf.Max(0.01f, settings.DropWarning)) : 1f;
            float size = settings.Boss.BodyRadius * 2.6f * pulse * grow;
            Matrix4x4 m = Matrix4x4.TRS(s.Position + Vector3.up * 0.06f, Quaternion.Euler(90f, Time.time * 40f, 0f), new Vector3(size, size, 1f));
            Graphics.RenderMesh(_warningParams, warningMesh, 0, m);
        }

        /// <summary>Red glow on the ground over the slam's reach, swelling as the arms come up.</summary>
        void DrawSlamWarning(in EnemyState s)
        {
            float windup01 = 1f - Mathf.Clamp01(s.ModeTimer / Mathf.Max(0.01f, settings.BossSlamWindup));
            float pulse = 1f + Mathf.Sin(Time.unscaledTime * 22f) * 0.06f;
            float size = (settings.Boss.ContactRange + settings.BossSlamRange) * 2.3f * Mathf.Lerp(0.6f, 1f, windup01) * pulse;
            Vector3 center = s.Position + s.ChargeDir * (settings.Boss.BodyRadius * 0.5f) + Vector3.up * 0.07f;
            Matrix4x4 m = Matrix4x4.TRS(center, Quaternion.Euler(90f, 0f, 0f), new Vector3(size, size, 1f));
            Graphics.RenderMesh(_warningParams, warningMesh, 0, m);
        }

        /// <summary>True while the enemy shows its hit flash (real time).</summary>
        public bool IsFlashing(int id) => Swarm.IsAlive(id) && Time.unscaledTime < _flashUntil[id];

        /// <summary>
        /// Combined health of the bosses that have landed (for the boss bar). False when none is on the ground.
        /// </summary>
        public bool TryGetBossHealth(out float hp, out float maxHp)
        {
            hp = maxHp = 0f;
            if (Swarm.CountOf(EnemyKind.Boss) == 0) return false;
            for (int i = 0; i < Swarm.AliveCount; i++)
            {
                ref readonly EnemyState s = ref Swarm.Get(Swarm.ActiveId(i));
                if (s.Kind != EnemyKind.Boss || s.Mode == EnemyMode.Drop) continue;
                hp += s.Hp;
                maxHp += s.MaxHp;
            }
            return maxHp > 0f;
        }

        Matrix4x4 RootMatrix(int id, in EnemyState s)
        {
            float pop = 1f;
            if (s.Kind != EnemyKind.Boss)
            {
                float spawn01 = Mathf.Clamp01(s.Age / Mathf.Max(0.01f, settings.SpawnTime));
                pop = spawn01 >= 1f ? 1f : ElasticOut(spawn01);
            }

            float speed = new Vector2(s.Velocity.x, s.Velocity.z).magnitude;
            float hop = 0f, roll = 0f, lean = 0f;
            switch (s.Kind)
            {
                case EnemyKind.Zako:
                {
                    float sf = Mathf.Clamp01(speed / 2f);
                    float ph = s.Stride * 3.2f + id * 1.37f;
                    hop = Mathf.Abs(Mathf.Sin(ph)) * 0.07f * sf;
                    roll = Mathf.Sin(ph) * 6f * sf;
                    lean = Mathf.Clamp(s.Knockback.magnitude * 6f, 0f, 25f);
                    break;
                }
                case EnemyKind.Dash:
                    lean = Mathf.Clamp(s.Knockback.magnitude * 5f, 0f, 20f);
                    if (s.Mode == EnemyMode.Windup) hop = Mathf.Abs(Mathf.Sin(s.Age * 45f)) * 0.04f;
                    break;
                case EnemyKind.Deka:
                {
                    float sf = Mathf.Clamp01(speed / 1.2f);
                    hop = Mathf.Abs(Mathf.Sin(s.Stride * 1.6f + id)) * 0.08f * sf;
                    lean = Mathf.Clamp(s.Knockback.magnitude * 4f, 0f, 10f);
                    break;
                }
                case EnemyKind.Boss:
                    hop = Mathf.Abs(Mathf.Sin(s.Stride * 2f)) * 0.05f;
                    break;
            }

            float punch = _hitPunch[id] * (s.Kind == EnemyKind.Boss ? 0.25f : 1f);
            Vector3 scale = new Vector3(1f + punch * 0.15f, 1f - punch * 0.18f, 1f + punch * 0.15f) * pop;
            return Matrix4x4.TRS(
                s.Position + new Vector3(0f, hop + s.Lift, 0f),
                Quaternion.Euler(-lean, s.Heading, roll),
                scale);
        }

        static float ElasticOut(float x)
        {
            const float c4 = 2f * Mathf.PI / 3f;
            return x <= 0f ? 0f : Mathf.Pow(2f, -10f * x) * Mathf.Sin((x * 10f - 0.75f) * c4) + 1f;
        }
    }
}
