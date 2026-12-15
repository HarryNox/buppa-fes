using System;
using BuppaFes.Core;
using BuppaFes.Enemies;
using BuppaFes.Feedback;
using UnityEngine;

namespace BuppaFes.Combat
{
    public enum ProjectileKind : byte
    {
        Rocket,
        HanabiShell,
        HanabiStar,
    }

    /// <summary>
    /// Every rocket and firework in flight: a fixed pool of structs stepped each frame, swept
    /// against the swarm's hit spheres and the arena colliders. It lives outside the guns, so
    /// shots already in the air still land after the crate weapon runs out. Payloads (blast,
    /// firework burst, star pops) are applied with <see cref="AreaAttack"/>.
    /// </summary>
    [DefaultExecutionOrder(-5)]
    public sealed class ProjectileSystem : MonoBehaviour
    {
        [SerializeField] int capacity = 160;
        [SerializeField] LayerMask worldMask = 1;
        [SerializeField] WeaponFx fx;
        [SerializeField] WeaponAudio audioSet;

        [Header("Views (pooled)")]
        [SerializeField] Transform[] rocketViews = Array.Empty<Transform>();
        [SerializeField] Transform[] shellViews = Array.Empty<Transform>();

        [Header("Rocket")]
        [SerializeField] BlastSettings rocketBlast = new BlastSettings { Radius = 5.5f, CenterDamage = 10f, EdgeDamage = 3f, Push = 22f };
        [SerializeField] float rocketShake = 0.55f;
        [SerializeField] float rocketHitStop = 0.08f;

        [Header("Hanabi")]
        [SerializeField] BlastSettings hanabiBlast = new BlastSettings { Radius = 4f, CenterDamage = 6f, EdgeDamage = 2.5f, Push = 12f };
        [SerializeField] BlastSettings starBlast = new BlastSettings { Radius = 2.8f, CenterDamage = 2.5f, EdgeDamage = 2f, Push = 8f };
        [SerializeField] int starsPerBurst = 8;
        [SerializeField] float starSpeed = 13f;
        [SerializeField] Vector2 starFuse = new Vector2(0.35f, 0.5f);
        [SerializeField] float hanabiShake = 0.35f;
        [Tooltip("Stars ignore robots this long after the burst, so they fly out of the robot that was hit.")]
        [SerializeField] float starArmTime = 0.12f;

        struct Projectile
        {
            public Vector3 Position;
            public Vector3 Velocity;
            public float Age;
            public float Life;
            public float Gravity;
            public float Drag;
            public int View;
            public Color ColorA;
            public Color ColorB;
            public ProjectileKind Kind;
            public bool Alive;
        }

        Projectile[] _p;
        int _alive;
        bool[] _rocketViewUsed;
        bool[] _shellViewUsed;

        public int ActiveCount => _alive;
        public int Capacity => capacity;
        public BlastSettings RocketBlastSettings => rocketBlast;
        public BlastSettings HanabiBlastSettings => hanabiBlast;
        public BlastSettings StarBlastSettings => starBlast;

        /// <summary>(kind, where, result) after each payload goes off. Used by tests and HUD.</summary>
        public event Action<ProjectileKind, Vector3, AttackResult> Detonated;

        void Awake()
        {
            _p = new Projectile[capacity];
            _rocketViewUsed = new bool[rocketViews.Length];
            _shellViewUsed = new bool[shellViews.Length];
            foreach (Transform t in rocketViews) t.gameObject.SetActive(false);
            foreach (Transform t in shellViews) t.gameObject.SetActive(false);
        }

        /// <returns>False when the pool is full (the shot is dropped).</returns>
        public bool LaunchRocket(Vector3 position, Vector3 velocity, float life)
        {
            return Launch(ProjectileKind.Rocket, position, velocity, life, 0f, 0f, Color.white, Color.white);
        }

        public bool LaunchHanabi(Vector3 position, Vector3 velocity, float life, float gravity, Color a, Color b)
        {
            return Launch(ProjectileKind.HanabiShell, position, velocity, life, gravity, 0f, a, b);
        }

        /// <summary>Remove everything in flight without effects (restart / tests).</summary>
        public void ClearAll()
        {
            for (int i = 0; i < _p.Length; i++)
                if (_p[i].Alive) Kill(i);
        }

        bool Launch(ProjectileKind kind, Vector3 position, Vector3 velocity, float life, float gravity, float drag, Color a, Color b)
        {
            for (int i = 0; i < _p.Length; i++)
            {
                if (_p[i].Alive) continue;
                _p[i] = new Projectile
                {
                    Kind = kind,
                    Position = position,
                    Velocity = velocity,
                    Life = Mathf.Max(0.02f, life),
                    Gravity = gravity,
                    Drag = drag,
                    ColorA = a,
                    ColorB = b,
                    View = TakeView(kind),
                    Alive = true,
                };
                _alive++;
                SyncView(ref _p[i]);
                return true;
            }
            return false;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || _alive == 0) return;

            EnemySystem enemies = Game.Instance != null ? Game.Instance.Enemies : null;
            EnemySwarm swarm = enemies != null ? enemies.Swarm : null;

            // Payloads can launch stars into free slots while we iterate; that is safe (a star in a
            // later slot just takes its first step this same frame).
            int count = _p.Length;
            for (int i = 0; i < count; i++)
            {
                if (!_p[i].Alive) continue;
                ref Projectile p = ref _p[i];

                p.Age += dt;
                p.Velocity += Vector3.down * (p.Gravity * dt);
                if (p.Drag > 0f) p.Velocity *= Mathf.Exp(-p.Drag * dt);

                Vector3 from = p.Position;
                Vector3 step = p.Velocity * dt;
                float len = step.magnitude;
                Vector3 dir = len > 1e-6f ? step / len : Vector3.forward;

                bool hit = false;
                Vector3 at = from + step;

                if (len > 1e-6f)
                {
                    float best = len;
                    bool armed = p.Kind != ProjectileKind.HanabiStar || p.Age >= starArmTime;
                    if (armed && swarm != null && swarm.Raycast(from, dir, len, out _, out float ed))
                    {
                        best = ed;
                        hit = true;
                    }
                    if (Physics.Raycast(from, dir, out RaycastHit wh, best, worldMask, QueryTriggerInteraction.Ignore))
                    {
                        best = wh.distance;
                        hit = true;
                    }
                    if (hit) at = from + dir * best;
                }

                Trail(ref p, from, at, dir);
                p.Position = at;

                if (hit || p.Age >= p.Life)
                {
                    Vector3 where = p.Position;
                    ProjectileKind kind = p.Kind;
                    Color a = p.ColorA, b = p.ColorB;
                    Vector3 vel = p.Velocity;
                    Kill(i);
                    Detonate(enemies, kind, where, vel, a, b);
                }
                else
                {
                    SyncView(ref p);
                }
            }
        }

        void Trail(ref Projectile p, Vector3 from, Vector3 to, Vector3 dir)
        {
            if (fx == null) return;
            switch (p.Kind)
            {
                case ProjectileKind.Rocket: fx.RocketTrail(from, to, dir); break;
                case ProjectileKind.HanabiShell: fx.ShellTrail(from, to, p.ColorA); break;
                case ProjectileKind.HanabiStar: fx.StarTrail(to, p.ColorA); break;
            }
        }

        void Detonate(EnemySystem enemies, ProjectileKind kind, Vector3 where, Vector3 velocity, Color a, Color b)
        {
            Game game = Game.Instance;
            AttackResult result;

            switch (kind)
            {
                case ProjectileKind.Rocket:
                {
                    // Lift ground hits a little so the sphere catches the whole crowd standing there.
                    Vector3 center = where + Vector3.up * 0.35f;
                    result = AreaAttack.Blast(enemies, center, rocketBlast);
                    if (fx != null) fx.RocketBlast(center, rocketBlast.Radius);
                    if (game != null && game.Fx != null) game.Fx.Explosion(center, new Color(1f, 0.55f, 0.2f), 1.8f);
                    if (audioSet != null) audioSet.PlayAt(audioSet.RocketBlast, center);
                    ShakeAndStop(game, center, rocketShake, result.Kills > 0 ? rocketHitStop : 0f, 24f);
                    break;
                }
                case ProjectileKind.HanabiShell:
                {
                    Vector3 center = where + Vector3.up * 0.3f;
                    result = AreaAttack.Blast(enemies, center, hanabiBlast);
                    if (fx != null) fx.HanabiBurst(center, a, b, hanabiBlast.Radius);
                    if (audioSet != null) audioSet.PlayAt(audioSet.HanabiBurst, center);
                    ShakeAndStop(game, center, hanabiShake, 0f, 24f);
                    SpawnStars(center, velocity, a, b);
                    break;
                }
                default:
                {
                    result = AreaAttack.Blast(enemies, where, starBlast);
                    if (fx != null) fx.StarPop(where, a, starBlast.Radius);
                    if (audioSet != null) audioSet.PlayAt(audioSet.StarPop, where);
                    ShakeAndStop(game, where, 0.08f, 0f, 20f);
                    break;
                }
            }

            Detonated?.Invoke(kind, where, result);
        }

        /// <summary>The burst throws stars outward in a flat ring (tilted up a little) so they spread
        /// over the crowd around the impact and pop there.</summary>
        void SpawnStars(Vector3 center, Vector3 incoming, Color a, Color b)
        {
            float phase = UnityEngine.Random.value * Mathf.PI * 2f;
            bool grounded = center.y < 1.6f;
            for (int k = 0; k < starsPerBurst; k++)
            {
                float ang = phase + k * Mathf.PI * 2f / starsPerBurst;
                Vector3 flat = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                Vector3 v = (flat + Vector3.up * (grounded ? 0.45f : 0.1f)).normalized * starSpeed * UnityEngine.Random.Range(0.85f, 1.15f);
                float fuse = UnityEngine.Random.Range(starFuse.x, starFuse.y);
                Color c = k % 2 == 0 ? a : b;
                Launch(ProjectileKind.HanabiStar, center + flat * 0.4f, v, fuse, 9f, 2.2f, c, c);
            }
        }

        static void ShakeAndStop(Game game, Vector3 center, float shake, float hitStop, float falloff)
        {
            if (game == null) return;
            if (game.Shake != null)
            {
                float k = 1f;
                if (game.PlayerController != null)
                    k = Mathf.Lerp(1f, 0.3f, Vector3.Distance(game.PlayerController.transform.position, center) / falloff);
                game.Shake.AddTrauma(shake * k);
            }
            if (hitStop > 0f && game.HitStop != null) game.HitStop.Request(hitStop);
        }

        void Kill(int i)
        {
            ref Projectile p = ref _p[i];
            if (!p.Alive) return;
            p.Alive = false;
            _alive--;
            ReleaseView(p.Kind, p.View);
            p.View = -1;
        }

        int TakeView(ProjectileKind kind)
        {
            Transform[] views = kind == ProjectileKind.Rocket ? rocketViews : kind == ProjectileKind.HanabiShell ? shellViews : null;
            bool[] used = kind == ProjectileKind.Rocket ? _rocketViewUsed : kind == ProjectileKind.HanabiShell ? _shellViewUsed : null;
            if (views == null) return -1;
            for (int v = 0; v < views.Length; v++)
            {
                if (used[v]) continue;
                used[v] = true;
                views[v].gameObject.SetActive(true);
                return v;
            }
            return -1; // out of views: still simulated, the trail shows where it is
        }

        void ReleaseView(ProjectileKind kind, int v)
        {
            if (v < 0) return;
            if (kind == ProjectileKind.Rocket)
            {
                _rocketViewUsed[v] = false;
                rocketViews[v].gameObject.SetActive(false);
            }
            else if (kind == ProjectileKind.HanabiShell)
            {
                _shellViewUsed[v] = false;
                shellViews[v].gameObject.SetActive(false);
            }
        }

        void SyncView(ref Projectile p)
        {
            if (p.View < 0) return;
            Transform t = p.Kind == ProjectileKind.Rocket ? rocketViews[p.View] : shellViews[p.View];
            Quaternion rot = p.Velocity.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(p.Velocity) : t.rotation;
            if (p.Kind == ProjectileKind.Rocket) rot *= Quaternion.Euler(0f, 0f, p.Age * 900f); // spin
            t.SetPositionAndRotation(p.Position, rot);
        }
    }
}
