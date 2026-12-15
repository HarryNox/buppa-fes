using BuppaFes.Player;
using UnityEngine;

namespace BuppaFes.Combat
{
    /// <summary>
    /// Procedural first-person gun motion: recoil kick (spring), look sway, walk bob and landing dip.
    /// Sits between the camera and the gun model.
    /// </summary>
    public sealed class ViewmodelMotion : MonoBehaviour
    {
        [SerializeField] FpsController controller;
        [SerializeField] PlayerInputReader input;

        [Header("Recoil")]
        [SerializeField] float kickBack = 0.075f;
        [SerializeField] float kickPitch = 5f;
        [SerializeField] float kickRollRandom = 2.5f;
        [SerializeField] float recoilStiffness = 260f;
        [SerializeField] float recoilDamping = 22f;

        [Header("Sway / bob")]
        [SerializeField] float swayAmount = 0.0018f;
        [SerializeField] float swayMax = 0.06f;
        [SerializeField] float swaySmoothing = 12f;
        [SerializeField] float bobAmount = 0.018f;
        [SerializeField] float bobFrequency = 9f;
        [SerializeField] float landDip = 0.06f;

        // Converts the authored peak offsets into spring impulses (~2x the spring's natural frequency).
        const float ImpulseScale = 22f;

        Vector3 _basePos;
        Quaternion _baseRot;

        // Recoil spring state: x = back offset, y = pitch, z = roll.
        Vector3 _recoil;
        Vector3 _recoilVel;
        Vector2 _sway;
        float _bobPhase;
        float _bobWeight;
        float _dip;
        float _dipVel;

        void Awake()
        {
            _basePos = transform.localPosition;
            _baseRot = transform.localRotation;
        }

        void OnEnable()
        {
            if (controller != null) controller.Landed += OnLanded;
        }

        void OnDisable()
        {
            if (controller != null) controller.Landed -= OnLanded;
        }

        public void Kick(float strength)
        {
            _recoilVel += new Vector3(
                kickBack * strength * ImpulseScale,
                kickPitch * strength * ImpulseScale,
                Random.Range(-kickRollRandom, kickRollRandom) * strength * ImpulseScale);
        }

        void OnLanded(float impactSpeed)
        {
            _dipVel -= Mathf.Clamp(impactSpeed, 0f, 20f) * landDip;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // Recoil spring (semi-implicit Euler).
            _recoilVel += (-_recoil * recoilStiffness - _recoilVel * recoilDamping) * dt;
            _recoil += _recoilVel * dt;

            _dipVel += (-_dip * 180f - _dipVel * 16f) * dt;
            _dip += _dipVel * dt;

            // Sway opposite to look direction.
            Vector2 look = Vector2.zero;
            if (input != null) look = input.LookPointerDelta * swayAmount + input.LookStick * (swayAmount * 12f);
            Vector2 targetSway = Vector2.ClampMagnitude(-look, swayMax);
            _sway = Vector2.Lerp(_sway, targetSway, 1f - Mathf.Exp(-swaySmoothing * dt));

            // Walk bob.
            float speed = 0f;
            bool grounded = true;
            if (controller != null)
            {
                Vector3 v = controller.Velocity;
                speed = new Vector2(v.x, v.z).magnitude;
                grounded = controller.IsGrounded;
            }
            float targetWeight = grounded ? Mathf.Clamp01(speed / 8f) : 0f;
            _bobWeight = Mathf.Lerp(_bobWeight, targetWeight, 1f - Mathf.Exp(-10f * dt));
            _bobPhase += dt * bobFrequency * Mathf.Lerp(0.6f, 1f, _bobWeight);
            Vector3 bob = new Vector3(Mathf.Cos(_bobPhase) * bobAmount, Mathf.Abs(Mathf.Sin(_bobPhase)) * bobAmount, 0f) * _bobWeight;

            transform.localPosition = _basePos + bob
                                      + new Vector3(_sway.x, _sway.y + _dip, -_recoil.x);
            transform.localRotation = _baseRot * Quaternion.Euler(-_recoil.y, _sway.x * 60f, _recoil.z - _sway.x * 40f);
        }
    }
}
