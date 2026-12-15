using BuppaFes.Core;
using BuppaFes.Enemies;
using BuppaFes.Feedback;
using UnityEngine;

namespace BuppaFes.Combat
{
    /// <summary>
    /// Starting weapon: hitscan, infinite ammo, light spread, weak auto-aim. Every shot is sold
    /// with muzzle flash, a tracer, an ejected casing, camera kick, viewmodel recoil and a heavy
    /// report.
    /// </summary>
    public sealed class MachineGun : Weapon
    {
        [Header("References")]
        [Tooltip("Shots originate from this camera's center.")]
        [SerializeField] Transform aimOrigin;
        [SerializeField] Transform muzzle;
        [SerializeField] Transform ejectionPort;
        [SerializeField] MuzzleFlash muzzleFlash;
        [SerializeField] ViewmodelMotion viewmodel;

        [Header("Ballistics")]
        [SerializeField] float damage = 1f;
        [SerializeField] float range = 120f;
        [Tooltip("Random spread half-angle in degrees.")]
        [SerializeField] float spread = 0.9f;
        [Tooltip("Knockback speed given to enemies that survive a hit.")]
        [SerializeField] float knockback = 2.2f;
        [SerializeField] LayerMask worldMask = 1; // Default layer

        [Header("Auto-aim")]
        [SerializeField] AutoAimSettings mouseAssist = new AutoAimSettings { ConeAngle = 6f, Strength = 0.7f, MaxDistance = 60f, DistanceWeight = 0.25f };
        [SerializeField] AutoAimSettings gamepadAssist = new AutoAimSettings { ConeAngle = 9f, Strength = 0.85f, MaxDistance = 60f, DistanceWeight = 0.25f };

        [Header("Feel")]
        [SerializeField] float shakePerShot = 0.07f;
        [SerializeField] float cameraKickPitch = 0.55f;
        [SerializeField] float viewmodelKick = 1f;

        Vector3[] _aimPoints = new Vector3[512];
        int[] _aimIds = new int[512];

        protected override void Fire()
        {
            Game game = Game.Instance;
            EnemySystem enemies = game != null ? game.Enemies : null;
            Transform origin = aimOrigin != null ? aimOrigin : transform;

            Vector3 from = origin.position;
            Vector3 dir = Spread(origin.forward, origin.up, origin.right);

            if (enemies != null)
            {
                EnsureAimBuffer(enemies.Swarm.AliveCount);
                int n = enemies.Swarm.FillAimPoints(_aimPoints, _aimIds);
                dir = AutoAim.Adjust(UseGamepadAssist ? gamepadAssist : mouseAssist, from, dir, _aimPoints, n, out _);
            }

            float enemyDist = float.PositiveInfinity;
            int enemyId = -1;
            if (enemies != null && enemies.Swarm.Raycast(from, dir, range, out int id, out float d))
            {
                enemyId = id;
                enemyDist = d;
            }

            bool worldHit = Physics.Raycast(from, dir, out RaycastHit hit, range, worldMask, QueryTriggerInteraction.Ignore);
            Vector3 end;

            if (enemyId >= 0 && (!worldHit || enemyDist <= hit.distance))
            {
                end = from + dir * enemyDist;
                enemies.ApplyHit(enemyId, damage, dir * knockback, end, -dir);
            }
            else if (worldHit)
            {
                end = hit.point;
                if (game != null && game.Fx != null) game.Fx.Impact(hit.point, hit.normal);
            }
            else
            {
                end = from + dir * range;
            }

            PlayShotFeedback(game, end);
        }

        void PlayShotFeedback(Game game, Vector3 end)
        {
            Vector3 muzzlePos = muzzle != null ? muzzle.position : transform.position;
            if (muzzleFlash != null) muzzleFlash.Flash();
            if (viewmodel != null) viewmodel.Kick(viewmodelKick);
            if (game == null) return;

            if (game.Fx != null)
            {
                game.Fx.Tracer(muzzlePos, end);
                if (ejectionPort != null)
                {
                    // Flick casings out to the right so they clear the view in a few frames.
                    Vector3 eject = ejectionPort.right * Random.Range(3.2f, 4.4f) + ejectionPort.up * Random.Range(1.4f, 2.2f)
                                    + ejectionPort.forward * Random.Range(-0.3f, 0.4f);
                    game.Fx.Shell(ejectionPort.position, eject);
                }
            }
            if (game.Sfx != null)
            {
                game.Sfx.PlayShot();
                game.Sfx.PlayShellDelayed(Random.Range(0.28f, 0.45f));
            }
            if (game.Shake != null)
            {
                game.Shake.AddTrauma(shakePerShot);
                game.Shake.Kick(cameraKickPitch);
            }
        }

        Vector3 Spread(Vector3 forward, Vector3 up, Vector3 right)
        {
            if (spread <= 0f) return forward;
            Vector2 r = Random.insideUnitCircle * Mathf.Tan(spread * Mathf.Deg2Rad);
            return (forward + right * r.x + up * r.y).normalized;
        }

        void EnsureAimBuffer(int count)
        {
            if (_aimPoints.Length >= count) return;
            int size = Mathf.NextPowerOfTwo(count);
            _aimPoints = new Vector3[size];
            _aimIds = new int[size];
        }
    }
}
