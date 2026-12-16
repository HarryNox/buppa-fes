using BuppaFes.Combat;
using BuppaFes.Core;
using UnityEngine;

namespace BuppaFes.Player
{
    /// <summary>
    /// First-person movement and look. Snappy acceleration, coyote time and jump buffering so it
    /// never feels sticky; nothing to learn beyond move / look / jump.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class FpsController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] PlayerInputReader input;
        [Tooltip("Pitches up/down; the camera lives under it.")]
        [SerializeField] Transform cameraPivot;
        [SerializeField] Weapon weapon;

        [Header("Move")]
        [SerializeField] float moveSpeed = 8f;
        [SerializeField] float groundAcceleration = 70f;
        [SerializeField] float airAcceleration = 28f;
        [SerializeField] float jumpHeight = 1.4f;
        [SerializeField] float gravity = 26f;
        [SerializeField] float coyoteTime = 0.1f;
        [SerializeField] float jumpBuffer = 0.12f;

        [Header("Look")]
        [Tooltip("Degrees per pixel of mouse movement.")]
        [SerializeField] float mouseSensitivity = 0.11f;
        [Tooltip("Degrees per second at full stick deflection (yaw, pitch).")]
        [SerializeField] Vector2 stickSpeed = new Vector2(230f, 150f);
        [Tooltip("Response curve exponent for the stick (higher = finer near center).")]
        [SerializeField] float stickExponent = 2f;
        [SerializeField] float pitchLimit = 85f;

        /// <summary>Player settings: multipliers on the tuned mouse / stick speeds, and inverted pitch.</summary>
        [System.NonSerialized] public float MouseSensitivityScale = 1f;
        [System.NonSerialized] public float StickSensitivityScale = 1f;
        [System.NonSerialized] public bool InvertY;

        CharacterController _cc;
        Vector3 _velocity;
        float _yaw;
        float _pitch;
        float _lastGroundedTime = -10f;
        float _lastJumpPressTime = -10f;
        bool _fireNeedsRelease;

        /// <summary>The gun the trigger drives. Swapping releases the old gun's trigger.</summary>
        public Weapon Weapon
        {
            get => weapon;
            set
            {
                if (weapon == value) return;
                if (weapon != null) weapon.TriggerHeld = false;
                weapon = value;
            }
        }

        public Vector3 Velocity => _velocity;
        public bool IsGrounded { get; private set; }
        public float Yaw => _yaw;
        public float Pitch => _pitch;

        /// <summary>Raised on landing with the downward speed at impact.</summary>
        public event System.Action<float> Landed;
        /// <summary>Raised when a jump leaves the ground.</summary>
        public event System.Action Jumped;

        void Awake()
        {
            _cc = GetComponent<CharacterController>();
            if (input == null) input = GetComponent<PlayerInputReader>();
            _yaw = transform.eulerAngles.y;
        }

        void OnEnable()
        {
            if (Game.Instance != null) Game.Instance.StateChanged += OnStateChanged;
        }

        void Start()
        {
            // Game.Instance is set in Awake, which may run after our OnEnable.
            if (Game.Instance != null)
            {
                Game.Instance.StateChanged -= OnStateChanged;
                Game.Instance.StateChanged += OnStateChanged;
            }
        }

        void OnDisable()
        {
            if (Game.Instance != null) Game.Instance.StateChanged -= OnStateChanged;
            if (weapon != null) weapon.TriggerHeld = false;
        }

        void OnStateChanged(GameState state)
        {
            // The click that starts/resumes the game must not also fire a shot.
            _fireNeedsRelease = true;
            if (state != GameState.Playing && weapon != null) weapon.TriggerHeld = false;
        }

        void Update()
        {
            Game game = Game.Instance;
            bool playing = game == null || game.State == GameState.Playing;
            if (input == null) return;

            if (playing) Look();
            Move(playing ? input.Move : Vector2.zero, playing && input.JumpPressed);

            if (weapon != null)
            {
                if (!input.FireHeld) _fireNeedsRelease = false;
                weapon.TriggerHeld = playing && input.FireHeld && !_fireNeedsRelease;
                weapon.UseGamepadAssist = input.UsingGamepad;
            }
        }

        void Look()
        {
            Vector2 delta = Vector2.zero;
            if (CursorLock.IsLocked) delta += input.LookPointerDelta * (mouseSensitivity * MouseSensitivityScale);

            Vector2 stick = input.LookStick;
            float mag = stick.magnitude;
            if (mag > 0.0001f)
            {
                Vector2 curved = stick / mag * Mathf.Pow(Mathf.Clamp01(mag), stickExponent);
                // Unscaled so aiming stays responsive through hit-stop.
                delta += Vector2.Scale(curved, stickSpeed) * (StickSensitivityScale * Time.unscaledDeltaTime);
            }
            if (InvertY) delta.y = -delta.y;

            _yaw += delta.x;
            _pitch = Mathf.Clamp(_pitch - delta.y, -pitchLimit, pitchLimit);
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            if (cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
        }

        void Move(Vector2 moveInput, bool jumpPressed)
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            bool wasGrounded = IsGrounded;
            IsGrounded = _cc.isGrounded;
            if (IsGrounded) _lastGroundedTime = Time.time;
            if (jumpPressed) _lastJumpPressTime = Time.time;

            Vector3 wish = (transform.right * moveInput.x + transform.forward * moveInput.y) * moveSpeed;
            Vector3 horizontal = new Vector3(_velocity.x, 0f, _velocity.z);
            float accel = IsGrounded ? groundAcceleration : airAcceleration;
            horizontal = Vector3.MoveTowards(horizontal, wish, accel * dt);

            float vertical = _velocity.y;
            if (IsGrounded && vertical < 0f)
            {
                if (!wasGrounded) Landed?.Invoke(-vertical);
                vertical = -2f; // keep snapped to the ground
            }

            bool canJump = Time.time - _lastGroundedTime <= coyoteTime;
            bool wantsJump = Time.time - _lastJumpPressTime <= jumpBuffer;
            if (canJump && wantsJump)
            {
                vertical = Mathf.Sqrt(2f * gravity * jumpHeight);
                _lastGroundedTime = -10f;
                _lastJumpPressTime = -10f;
                Jumped?.Invoke();
            }

            vertical -= gravity * dt;
            _velocity = new Vector3(horizontal.x, vertical, horizontal.z);

            CollisionFlags flags = _cc.Move(_velocity * dt);
            if ((flags & CollisionFlags.Above) != 0 && _velocity.y > 0f) _velocity.y = 0f;
        }

        /// <summary>Teleport (used by tests and respawn).</summary>
        public void Warp(Vector3 position, float yaw)
        {
            _cc.enabled = false;
            transform.position = position;
            _cc.enabled = true;
            _yaw = yaw;
            _pitch = 0f;
            _velocity = Vector3.zero;
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            if (cameraPivot != null) cameraPivot.localRotation = Quaternion.identity;
        }
    }
}
