using BuppaFes.Core;
using BuppaFes.Feedback;
using UnityEngine;

namespace BuppaFes.Combat
{
    /// <summary>
    /// Crate weapon: a bamboo hand-held firework. It lobs a glittering shell at the crosshair
    /// target; the shell bursts into a two-colored chrysanthemum that damages everything around
    /// it and throws out stars that pop a moment later, catching the robots around the burst too.
    /// Fired at the sky it bursts overhead like a real firework. The three-shell drum turns a
    /// third per shot.
    /// </summary>
    public sealed class HanabiCannon : Weapon
    {
        [Header("Shell")]
        [SerializeField] ProjectileSystem projectiles;
        [SerializeField] float speed = 34f;
        [SerializeField] float gravity = 6f;
        [Tooltip("Shells burst after this long in the air if they hit nothing.")]
        [SerializeField] float airburstTime = 0.9f;
        [SerializeField] float maxRange = 70f;

        [Header("Feel")]
        [SerializeField] float shake = 0.16f;
        [SerializeField] float cameraKick = 1.8f;
        [SerializeField] float viewmodelKick = 1.1f;

        [Header("Model")]
        [Tooltip("Three-shell drum, turned 120 degrees around local Z per shot.")]
        [SerializeField] Transform shellDrum;
        [SerializeField] float drumTurnTime = 0.14f;
        [SerializeField] WeaponFx fx;
        [SerializeField] WeaponAudio audioSet;

        float _drumFrom;
        float _drumTo;
        float _drumT = 1f;
        int _colorIndex;

        public float Speed => speed;

        protected override void Update()
        {
            base.Update();
            if (shellDrum != null && _drumT < 1f)
            {
                _drumT = Mathf.Min(1f, _drumT + Time.deltaTime / drumTurnTime);
                float k = 1f - (1f - _drumT) * (1f - _drumT);
                shellDrum.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(_drumFrom, _drumTo, k));
            }
        }

        protected override void Fire()
        {
            Game game = Game.Instance;
            Vector3 start = MuzzlePosition;
            Vector3 target = AimPoint(maxRange, out bool hasTarget);

            Vector3 to = target - start;
            if (Vector3.Dot(to, AimTransform.forward) <= 0.05f)
            {
                to = AimTransform.forward * 2f;
                hasTarget = true;
            }
            float dist = to.magnitude;

            // Ballistic aim: arrive at the target in dist / speed seconds despite gravity.
            // With nothing under the crosshair, fly a fixed time and burst in the air.
            float flight = hasTarget ? Mathf.Max(0.04f, dist / speed) : airburstTime;
            Vector3 aimDir = hasTarget ? to / dist : AimTransform.forward;
            Vector3 velocity = hasTarget
                ? to / flight + Vector3.up * (0.5f * gravity * flight)
                : aimDir * speed + Vector3.up * (0.5f * gravity * flight);
            float life = hasTarget ? flight + 0.25f : airburstTime;

            Color[] palette = FxSystem.FestivalPalette;
            Color a = palette[_colorIndex % (palette.Length - 1)];
            Color b = palette[(_colorIndex + 3) % (palette.Length - 1)];
            _colorIndex++;

            if (projectiles != null) projectiles.LaunchHanabi(start, velocity, life, gravity, a, b);

            if (muzzleFlash != null) muzzleFlash.Flash();
            if (viewmodel != null) viewmodel.Kick(viewmodelKick);
            if (fx != null)
            {
                fx.HanabiMuzzle(start, muzzle != null ? muzzle.forward : aimDir, a);
                if (ejectionPort != null) fx.Embers(ejectionPort.position, ejectionPort.right);
            }
            if (audioSet != null) audioSet.Play(audioSet.HanabiLaunch);
            if (game != null && game.Shake != null)
            {
                game.Shake.AddTrauma(shake);
                game.Shake.Kick(cameraKick);
            }

            if (shellDrum != null)
            {
                _drumFrom = _drumTo;
                _drumTo = _drumFrom + 120f;
                if (_drumTo >= 360f)
                {
                    _drumFrom -= 360f;
                    _drumTo -= 360f;
                }
                _drumT = 0f;
            }
        }
    }
}
