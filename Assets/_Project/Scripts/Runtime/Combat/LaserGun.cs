using BuppaFes.Core;
using BuppaFes.Enemies;
using BuppaFes.Feedback;
using UnityEngine;

namespace BuppaFes.Combat
{
    /// <summary>
    /// Crate weapon: a toy ray gun with a continuous beam. While the trigger is held the beam
    /// pierces every robot on the line up to the arena, ticking damage <see cref="Weapon.FireRate"/>
    /// times a second, so sweeping it across the crowd mows a whole row down. A loop sound plays
    /// while it is on and the neon coils spin.
    /// </summary>
    [DefaultExecutionOrder(100)] // after ViewmodelMotion so the beam starts at this frame's muzzle
    public sealed class LaserGun : Weapon
    {
        [Header("Beam")]
        [SerializeField] float range = 70f;
        [Tooltip("Beam thickness added to each robot's hit sphere.")]
        [SerializeField] float radius = 0.45f;
        [SerializeField] float damagePerTick = 0.6f;
        [SerializeField] float push = 1.2f;
        [SerializeField] Color beamColor = new Color(1f, 0.3f, 0.75f);
        [SerializeField] Color coreColor = new Color(0.85f, 1f, 1f);

        [Header("Visuals")]
        [SerializeField] LineRenderer glow;
        [SerializeField] LineRenderer core;
        [SerializeField] Light beamLight;
        [SerializeField] float glowWidth = 0.45f;
        [SerializeField] float coreWidth = 0.13f;
        [SerializeField] Transform coils;
        [SerializeField] float coilSpin = 720f;

        [Header("Audio / feel")]
        [SerializeField] AudioSource loop;
        [SerializeField] float loopVolume = 0.9f;
        [SerializeField] float shakePerSecond = 0.6f;
        [SerializeField] WeaponFx fx;
        [SerializeField] WeaponAudio audioSet;

        float _on;          // 0..1 beam intensity (ramps so it snaps on and fades off)
        bool _wasHeld;
        float _spin;
        float _coilAngle;
        float _ventTimer;
        Vector3 _end;
        Vector3 _endNormal;
        bool _endHit;

        public float Range => range;
        public float Radius => radius;
        public float DamagePerTick => damagePerTick;
        public bool BeamVisible => _on > 0.01f;

        void Awake()
        {
            SetBeamVisible(false);
            if (loop != null)
            {
                loop.loop = true;
                loop.playOnAwake = false;
                loop.volume = 0f;
            }
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            _on = 0f;
            _wasHeld = false;
            SetBeamVisible(false);
            if (loop != null) loop.Stop();
        }

        protected override void Update()
        {
            base.Update();

            float dt = Time.deltaTime;
            float udt = Time.unscaledDeltaTime;
            bool held = TriggerHeld;
            if (held && !_wasHeld)
            {
                if (audioSet != null) audioSet.Play(audioSet.LaserStart);
                if (loop != null && !loop.isPlaying) loop.Play();
            }
            _wasHeld = held;

            // Unscaled so the beam doesn't flicker out during hit-stop.
            _on = Mathf.MoveTowards(_on, held ? 1f : 0f, udt * (held ? 14f : 6f));
            if (loop != null)
            {
                loop.volume = loopVolume * _on;
                if (_on <= 0f && loop.isPlaying) loop.Stop();
            }

            _spin = Mathf.MoveTowards(_spin, held ? 1f : 0f, dt * (held ? 5f : 1.2f));
            if (coils != null && _spin > 0f)
            {
                _coilAngle = Mathf.Repeat(_coilAngle + coilSpin * _spin * dt, 360f);
                coils.localRotation = Quaternion.Euler(0f, 0f, _coilAngle);
            }

            if (held)
            {
                Game game = Game.Instance;
                if (game != null && game.Shake != null) game.Shake.AddTrauma(shakePerSecond * dt);
                _ventTimer -= dt;
                if (_ventTimer <= 0f && fx != null && ejectionPort != null)
                {
                    _ventTimer = 0.05f;
                    fx.Steam(ejectionPort.position, ejectionPort.right, beamColor);
                }
            }
        }

        protected override void Fire()
        {
            Transform origin = AimTransform;
            Vector3 from = origin.position;
            Vector3 dir = AssistedDirection(from, origin.forward);
            float length = BeamLength(from, dir, out _end, out _endNormal, out _endHit);

            AreaHit result = Enemies != null ? Enemies.DamageAlongLine(from, dir, length, radius, damagePerTick, push) : default;

            if (viewmodel != null) viewmodel.Kick(0.12f);
            if (fx != null)
            {
                if (_endHit) fx.LaserImpact(_end, _endNormal, beamColor);
                fx.LaserMuzzle(MuzzlePosition, dir, beamColor);
            }
            if (result.Killed > 0)
            {
                Game game = Game.Instance;
                if (game != null && game.Shake != null) game.Shake.AddTrauma(0.05f * result.Killed);
            }
        }

        /// <summary>The beam goes through robots and stops at the arena (ground, fence, stalls).</summary>
        float BeamLength(Vector3 from, Vector3 dir, out Vector3 end, out Vector3 normal, out bool hit)
        {
            if (Physics.Raycast(from, dir, out RaycastHit wh, range, worldMask, QueryTriggerInteraction.Ignore))
            {
                end = wh.point;
                normal = wh.normal;
                hit = true;
                return wh.distance;
            }
            end = from + dir * range;
            normal = -dir;
            hit = false;
            return range;
        }

        void LateUpdate()
        {
            if (_on <= 0.001f)
            {
                SetBeamVisible(false);
                return;
            }

            // Follow the camera every frame (damage ticks may be less frequent than frames).
            Transform origin = AimTransform;
            Vector3 from = origin.position;
            BeamLength(from, AssistedDirection(from, origin.forward), out Vector3 end, out _, out _);
            Vector3 start = MuzzlePosition;

            float wobble = 1f + 0.18f * Mathf.Sin(Time.unscaledTime * 55f) + 0.08f * Mathf.Sin(Time.unscaledTime * 131f);
            SetBeamVisible(true);
            if (glow != null)
            {
                glow.SetPosition(0, start);
                glow.SetPosition(1, end);
                glow.widthMultiplier = glowWidth * _on * wobble;
                glow.startColor = glow.endColor = beamColor;
            }
            if (core != null)
            {
                core.SetPosition(0, start);
                core.SetPosition(1, end);
                core.widthMultiplier = coreWidth * _on * (2f - wobble);
                core.startColor = core.endColor = coreColor;
            }
            if (beamLight != null) beamLight.intensity = 5f * _on * wobble;
        }

        void SetBeamVisible(bool visible)
        {
            if (glow != null && glow.enabled != visible) glow.enabled = visible;
            if (core != null && core.enabled != visible) core.enabled = visible;
            if (beamLight != null && beamLight.enabled != visible) beamLight.enabled = visible;
        }
    }
}
