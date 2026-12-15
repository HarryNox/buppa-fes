using BuppaFes.Core;
using UnityEngine;

namespace BuppaFes.Combat
{
    /// <summary>
    /// Starting weapon: hitscan, infinite ammo, light spread, weak auto-aim. Every shot is sold
    /// with muzzle flash, a tracer, an ejected casing, camera kick, viewmodel recoil and a heavy
    /// report. The six barrels spin up while the trigger is held.
    /// </summary>
    public sealed class MachineGun : Weapon
    {
        [Header("Ballistics")]
        [SerializeField] float damage = 1f;
        [SerializeField] float range = 120f;
        [Tooltip("Random spread half-angle in degrees.")]
        [SerializeField] float spread = 0.9f;
        [Tooltip("Knockback speed given to enemies that survive a hit.")]
        [SerializeField] float knockback = 2.2f;

        [Header("Feel")]
        [SerializeField] float shakePerShot = 0.07f;
        [SerializeField] float cameraKickPitch = 0.55f;
        [SerializeField] float viewmodelKick = 1f;

        [Header("Model")]
        [Tooltip("Rotating barrel cluster (spins around its local Z).")]
        [SerializeField] Transform barrels;
        [SerializeField] float barrelSpinSpeed = 1440f;

        float _spin;
        float _spinAngle;

        protected override void Update()
        {
            base.Update();

            // Spin up fast, coast down slowly.
            float dt = Time.deltaTime;
            _spin = TriggerHeld ? Mathf.MoveTowards(_spin, 1f, dt * 6f) : Mathf.MoveTowards(_spin, 0f, dt * 1.6f);
            if (barrels != null && _spin > 0f)
            {
                _spinAngle = Mathf.Repeat(_spinAngle + barrelSpinSpeed * _spin * dt, 360f);
                barrels.localRotation = Quaternion.Euler(0f, 0f, _spinAngle);
            }
        }

        protected override void Fire()
        {
            Game game = Game.Instance;
            Transform origin = AimTransform;

            Vector3 from = origin.position;
            Vector3 dir = AssistedDirection(from, Spread(origin.forward, origin.up, origin.right, spread));

            bool hit = Trace(from, dir, range, out Vector3 end, out Vector3 normal, out int enemyId);
            if (enemyId >= 0)
            {
                Enemies.ApplyHit(enemyId, damage, dir * knockback, end, -dir);
            }
            else if (hit && game != null && game.Fx != null)
            {
                game.Fx.Impact(end, normal);
            }

            PlayShotFeedback(game, end);
        }

        void PlayShotFeedback(Game game, Vector3 end)
        {
            if (muzzleFlash != null) muzzleFlash.Flash();
            if (viewmodel != null) viewmodel.Kick(viewmodelKick);
            if (game == null) return;

            if (game.Fx != null)
            {
                game.Fx.Tracer(MuzzlePosition, end);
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
    }
}
