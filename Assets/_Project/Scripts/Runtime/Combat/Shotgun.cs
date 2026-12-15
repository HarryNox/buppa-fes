using BuppaFes.Core;
using BuppaFes.Enemies;
using BuppaFes.Feedback;
using UnityEngine;

namespace BuppaFes.Combat
{
    /// <summary>
    /// Crate weapon: one pump, one wall of lead. Everything inside a wide cone in front is hit at
    /// once and thrown back hard (enemies that survive slide away), so a single shot clears the
    /// crowd in front. Twelve pellet tracers sell the spread; the pump racks and spits a red shell
    /// between shots.
    /// </summary>
    public sealed class Shotgun : Weapon
    {
        [Header("Blast")]
        [SerializeField] float range = 20f;
        [Tooltip("Half-angle of the damage cone.")]
        [SerializeField] float coneAngle = 12f;
        [SerializeField] float nearDamage = 5f;
        [SerializeField] float farDamage = 2f;
        [Tooltip("Knockback speed at point blank / at max range (survivors slide roughly speed / 9 m).")]
        [SerializeField] float nearPush = 32f;
        [SerializeField] float farPush = 14f;
        [SerializeField] int pellets = 12;

        [Header("Feel")]
        [SerializeField] float shake = 0.38f;
        [SerializeField] float cameraKick = 2.4f;
        [SerializeField] float viewmodelKick = 1.5f;
        [SerializeField] float killHitStop = 0.06f;

        [Header("Model")]
        [Tooltip("Pump grip: slides back and forth along local Z after each shot.")]
        [SerializeField] Transform pump;
        [SerializeField] float pumpTravel = 0.09f;
        [SerializeField] float pumpDelay = 0.16f;
        [SerializeField] float pumpTime = 0.24f;
        [SerializeField] WeaponFx fx;
        [SerializeField] WeaponAudio audioSet;

        Vector3 _pumpRest;
        float _pumpTimer = -1f;
        bool _shellOut;

        public float Range => range;
        public float ConeAngle => coneAngle;

        void Awake()
        {
            if (pump != null) _pumpRest = pump.localPosition;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            _pumpTimer = -1f;
            if (pump != null) pump.localPosition = _pumpRest;
        }

        protected override void Update()
        {
            base.Update();
            AnimatePump(Time.deltaTime);
        }

        protected override void Fire()
        {
            Game game = Game.Instance;
            Transform origin = AimTransform;
            Vector3 from = origin.position;
            Vector3 dir = AssistedDirection(from, origin.forward);

            AreaHit result = Enemies != null ? Enemies.DamageInCone(from, dir, range, coneAngle, nearDamage, farDamage, nearPush, farPush) : default;

            // Pellet tracers: purely visual, spread over the cone and stopped by whatever they meet.
            Vector3 muzzlePos = MuzzlePosition;
            Vector3 up = origin.up, right = origin.right;
            if (game != null && game.Fx != null)
            {
                for (int i = 0; i < pellets; i++)
                {
                    Vector3 pd = Spread(dir, up, right, coneAngle * 0.8f);
                    bool hit = Trace(from, pd, range, out Vector3 end, out Vector3 normal, out int enemyId);
                    game.Fx.Tracer(muzzlePos, end);
                    if (hit && enemyId < 0 && fx != null) fx.PelletImpact(end, normal);
                }
            }

            if (muzzleFlash != null) muzzleFlash.Flash();
            if (viewmodel != null) viewmodel.Kick(viewmodelKick);
            if (fx != null) fx.ShotgunBlast(muzzlePos, muzzle != null ? muzzle.forward : dir);
            if (audioSet != null) audioSet.Play(audioSet.ShotgunShot);
            if (game != null)
            {
                if (game.Shake != null)
                {
                    game.Shake.AddTrauma(shake);
                    game.Shake.Kick(cameraKick);
                }
                if (result.Killed >= 3 && game.HitStop != null) game.HitStop.Request(killHitStop, force: true);
            }

            _pumpTimer = 0f;
            _shellOut = false;
        }

        void AnimatePump(float dt)
        {
            if (_pumpTimer < 0f || pump == null) return;
            _pumpTimer += dt;

            float t = (_pumpTimer - pumpDelay) / pumpTime;
            if (t < 0f) return;

            if (!_shellOut && t >= 0.35f)
            {
                _shellOut = true;
                EjectShell();
            }

            // Back fast, forward a bit slower: 0..0.4 back, 0.4..1 forward.
            float k = t < 0.4f ? t / 0.4f : 1f - Mathf.Clamp01((t - 0.4f) / 0.6f);
            k = k * k * (3f - 2f * k);
            pump.localPosition = _pumpRest + Vector3.back * (pumpTravel * k);
            if (t >= 1f)
            {
                pump.localPosition = _pumpRest;
                _pumpTimer = -1f;
            }
        }

        void EjectShell()
        {
            if (audioSet != null) audioSet.Play(audioSet.ShotgunPump);
            Game game = Game.Instance;
            if (game != null && game.Sfx != null) game.Sfx.PlayShellDelayed(Random.Range(0.35f, 0.5f));
            if (fx == null || ejectionPort == null) return;
            Vector3 v = ejectionPort.right * Random.Range(2.4f, 3.2f) + ejectionPort.up * Random.Range(1.8f, 2.6f)
                        + ejectionPort.forward * Random.Range(-0.4f, 0.2f);
            fx.Shell(ejectionPort.position, v, new Color(0.95f, 0.18f, 0.22f), new Vector3(0.022f, 0.032f, 0.022f));
        }
    }
}
