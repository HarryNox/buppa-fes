using BuppaFes.Core;
using BuppaFes.Feedback;
using UnityEngine;

namespace BuppaFes.Combat
{
    /// <summary>
    /// Crate weapon: a festival firework tube that fires rockets. Each rocket flies straight to
    /// whatever the crosshair (with aim assist) is on and blows everything around the impact
    /// away in one big blast (<see cref="ProjectileSystem"/> applies it). The loaded rocket in the
    /// tube leaves with the shot and the next one slides in from the back.
    /// </summary>
    public sealed class RocketLauncher : Weapon
    {
        [Header("Rocket")]
        [SerializeField] ProjectileSystem projectiles;
        [SerializeField] float speed = 42f;
        [SerializeField] float maxRange = 90f;

        [Header("Feel")]
        [SerializeField] float shake = 0.22f;
        [SerializeField] float cameraKick = 2f;
        [SerializeField] float viewmodelKick = 1.3f;

        [Header("Model")]
        [Tooltip("The rocket sitting in the tube (hidden on fire, slides back in to reload).")]
        [SerializeField] Transform loadedRocket;
        [SerializeField] float reloadDelay = 0.12f;
        [SerializeField] float reloadTime = 0.3f;
        [SerializeField] float reloadTravel = 0.22f;
        [SerializeField] WeaponFx fx;
        [SerializeField] WeaponAudio audioSet;

        Vector3 _rocketRest;
        float _reload = -1f;

        public float Speed => speed;

        void Awake()
        {
            if (loadedRocket != null) _rocketRest = loadedRocket.localPosition;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            _reload = -1f;
            if (loadedRocket != null)
            {
                loadedRocket.localPosition = _rocketRest;
                loadedRocket.gameObject.SetActive(true);
            }
        }

        protected override void Update()
        {
            base.Update();
            AnimateReload(Time.deltaTime);
        }

        protected override void Fire()
        {
            Game game = Game.Instance;
            Vector3 start = MuzzlePosition;
            Vector3 target = AimPoint(maxRange, out _);
            Vector3 dir = target - start;
            // Point-blank target behind the muzzle (enemy hugging the player): fly along the view instead.
            if (Vector3.Dot(dir, AimTransform.forward) <= 0.05f) dir = AimTransform.forward;
            dir.Normalize();

            if (projectiles != null) projectiles.LaunchRocket(start, dir * speed, maxRange / speed);

            if (muzzleFlash != null) muzzleFlash.Flash();
            if (viewmodel != null) viewmodel.Kick(viewmodelKick);
            if (fx != null && ejectionPort != null)
                fx.Backblast(ejectionPort.position, ejectionPort.right, -AimTransform.forward);
            if (audioSet != null) audioSet.Play(audioSet.RocketLaunch);
            if (game != null && game.Shake != null)
            {
                game.Shake.AddTrauma(shake);
                game.Shake.Kick(cameraKick);
            }

            if (loadedRocket != null) loadedRocket.gameObject.SetActive(false);
            _reload = 0f;
        }

        void AnimateReload(float dt)
        {
            if (_reload < 0f || loadedRocket == null) return;
            _reload += dt;
            float t = (_reload - reloadDelay) / reloadTime;
            if (t < 0f) return;

            loadedRocket.gameObject.SetActive(true);
            float k = 1f - Mathf.Clamp01(t);
            k *= k;
            loadedRocket.localPosition = _rocketRest + Vector3.back * (reloadTravel * k);
            if (t >= 1f) _reload = -1f;
        }
    }
}
