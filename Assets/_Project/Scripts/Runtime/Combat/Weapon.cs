using System;
using BuppaFes.Core;
using BuppaFes.Enemies;
using UnityEngine;

namespace BuppaFes.Combat
{
    /// <summary>
    /// Base for every gun. Ammo is infinite and there is no reload: holding the trigger fires at
    /// <see cref="FireRate"/>. Each gun only implements <see cref="Fire"/>; the rig references
    /// (aim camera, muzzle, ejection port, flash, viewmodel) and the aim helpers live here.
    /// </summary>
    public abstract class Weapon : MonoBehaviour
    {
        [Tooltip("Shots per second while the trigger is held.")]
        [SerializeField] protected float fireRate = 12f;

        [Tooltip("Max shots fired in a single frame (protects against huge frame spikes).")]
        [SerializeField] int maxShotsPerFrame = 3;

        [Header("Rig")]
        [Tooltip("Shots originate from this camera's center.")]
        [SerializeField] protected Transform aimOrigin;
        [Tooltip("The model's Muzzle empty (+Z = shot direction).")]
        [SerializeField] protected Transform muzzle;
        [Tooltip("The model's Eject empty (+X = ejection direction).")]
        [SerializeField] protected Transform ejectionPort;
        [SerializeField] protected MuzzleFlash muzzleFlash;
        [SerializeField] protected ViewmodelMotion viewmodel;
        [SerializeField] protected LayerMask worldMask = 1; // Default layer

        [Header("Auto-aim")]
        [SerializeField] protected AutoAimSettings mouseAssist = new AutoAimSettings { ConeAngle = 6f, Strength = 0.7f, MaxDistance = 60f, DistanceWeight = 0.25f };
        [SerializeField] protected AutoAimSettings gamepadAssist = new AutoAimSettings { ConeAngle = 9f, Strength = 0.85f, MaxDistance = 60f, DistanceWeight = 0.25f };

        /// <summary>Set every frame by the player controller (or by tests).</summary>
        public bool TriggerHeld { get; set; }

        /// <summary>Use the stronger gamepad aim assist.</summary>
        public bool UseGamepadAssist { get; set; }

        public float FireRate
        {
            get => fireRate;
            set => fireRate = Mathf.Max(0.1f, value);
        }

        /// <summary>Festival fever speeds every gun up (1 = normal).</summary>
        public float FireRateMultiplier { get; set; } = 1f;

        public int ShotsFired { get; private set; }

        public Transform Muzzle => muzzle;
        public Transform EjectionPort => ejectionPort;

        /// <summary>Raised after each shot.</summary>
        public event Action Fired;

        float _cooldown;

        static Vector3[] s_aimPoints = new Vector3[512];
        static int[] s_aimIds = new int[512];

        protected virtual void Update()
        {
            _cooldown -= Time.deltaTime;

            if (!TriggerHeld)
            {
                // Releasing never banks shots; the next press fires immediately.
                if (_cooldown < 0f) _cooldown = 0f;
                return;
            }

            int shots = 0;
            while (_cooldown <= 0f && shots < maxShotsPerFrame)
            {
                Fire();
                ShotsFired++;
                shots++;
                Fired?.Invoke();
                _cooldown += 1f / Mathf.Max(0.1f, fireRate * FireRateMultiplier);
            }
            if (_cooldown < 0f) _cooldown = 0f;
        }

        protected virtual void OnDisable()
        {
            TriggerHeld = false;
        }

        protected abstract void Fire();

        // ------------------------------------------------------------------ helpers for subclasses

        protected static EnemySystem Enemies => Game.Instance != null ? Game.Instance.Enemies : null;

        protected Transform AimTransform => aimOrigin != null ? aimOrigin : transform;

        protected Vector3 MuzzlePosition => muzzle != null ? muzzle.position : transform.position;

        /// <summary><paramref name="direction"/> bent toward the best enemy in the aim-assist cone.</summary>
        protected Vector3 AssistedDirection(Vector3 from, Vector3 direction)
        {
            EnemySystem enemies = Enemies;
            if (enemies == null) return direction.normalized;

            EnemySwarm swarm = enemies.Swarm;
            if (s_aimPoints.Length < swarm.AliveCount)
            {
                int size = Mathf.NextPowerOfTwo(swarm.AliveCount);
                s_aimPoints = new Vector3[size];
                s_aimIds = new int[size];
            }
            int n = swarm.FillAimPoints(s_aimPoints, s_aimIds);
            return AutoAim.Adjust(UseGamepadAssist ? gamepadAssist : mouseAssist, from, direction, s_aimPoints, n, out _);
        }

        /// <summary>Random direction inside a cone of <paramref name="halfAngleDeg"/> around <paramref name="forward"/>.</summary>
        protected static Vector3 Spread(Vector3 forward, Vector3 up, Vector3 right, float halfAngleDeg)
        {
            if (halfAngleDeg <= 0f) return forward;
            Vector2 r = UnityEngine.Random.insideUnitCircle * Mathf.Tan(halfAngleDeg * Mathf.Deg2Rad);
            return (forward + right * r.x + up * r.y).normalized;
        }

        /// <summary>First thing a ray hits: an enemy (id &gt;= 0) or the arena.</summary>
        /// <returns>False when nothing is hit within <paramref name="range"/>; <paramref name="end"/> is then the far point.</returns>
        protected bool Trace(Vector3 from, Vector3 dir, float range, out Vector3 end, out Vector3 normal, out int enemyId)
        {
            enemyId = -1;
            normal = -dir;
            float enemyDist = float.PositiveInfinity;
            EnemySystem enemies = Enemies;
            if (enemies != null && enemies.Swarm.Raycast(from, dir, range, out int id, out float d))
            {
                enemyId = id;
                enemyDist = d;
            }

            bool worldHit = Physics.Raycast(from, dir, out RaycastHit hit, range, worldMask, QueryTriggerInteraction.Ignore);
            if (enemyId >= 0 && (!worldHit || enemyDist <= hit.distance))
            {
                end = from + dir * enemyDist;
                return true;
            }

            enemyId = -1;
            if (worldHit)
            {
                end = hit.point;
                normal = hit.normal;
                return true;
            }

            end = from + dir * range;
            return false;
        }

        /// <summary>Where the crosshair (with aim assist) points: used so projectiles leaving the
        /// muzzle still land on what the camera is aiming at.</summary>
        protected Vector3 AimPoint(float range, out bool hitSomething)
        {
            Transform origin = AimTransform;
            Vector3 from = origin.position;
            Vector3 dir = AssistedDirection(from, origin.forward);
            hitSomething = Trace(from, dir, range, out Vector3 end, out _, out _);
            return end;
        }
    }
}
