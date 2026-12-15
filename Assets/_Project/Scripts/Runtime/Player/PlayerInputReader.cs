using UnityEngine;
using UnityEngine.InputSystem;

namespace BuppaFes.Player
{
    /// <summary>
    /// All player bindings in one place (Input System). Keyboard+mouse and gamepad are bound to the
    /// same actions, so every control works on both. Bindings follow the design doc:
    /// WASD / left stick, mouse / right stick, LMB / RT (hold), Space / A.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class PlayerInputReader : MonoBehaviour
    {
        InputAction _move;
        InputAction _lookPointer;
        InputAction _lookStick;
        InputAction _fire;
        InputAction _jump;
        InputAction _pause;
        InputAction _confirmMouse;
        InputAction _confirmOther;
        InputAction _restart;
        InputAction _bomb;
        InputAction[] _all;
        InputAction[] _deviceProbe; // actions whose last device decides UsingGamepad

        public Vector2 Move { get; private set; }
        /// <summary>Mouse movement this frame, in pixels.</summary>
        public Vector2 LookPointerDelta { get; private set; }
        /// <summary>Right stick deflection (-1..1).</summary>
        public Vector2 LookStick { get; private set; }
        public bool FireHeld { get; private set; }
        public bool JumpPressed { get; private set; }
        public bool JumpHeld { get; private set; }
        public bool PausePressed { get; private set; }
        /// <summary>"Start / resume" (click, Enter, A, Start).</summary>
        public bool ConfirmPressed { get; private set; }
        public bool ConfirmFromMouse { get; private set; }
        public bool RestartPressed { get; private set; }
        /// <summary>Matsuri bomb (right click / left trigger).</summary>
        public bool BombPressed { get; private set; }
        /// <summary>True when the most recent input came from a gamepad (used for aim-assist tuning).</summary>
        public bool UsingGamepad { get; private set; }

        void Awake()
        {
            _move = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            _move.AddBinding("<Gamepad>/leftStick");

            _lookPointer = new InputAction("LookPointer", InputActionType.Value, "<Pointer>/delta", expectedControlType: "Vector2");
            _lookStick = new InputAction("LookStick", InputActionType.Value, "<Gamepad>/rightStick", expectedControlType: "Vector2");

            _fire = new InputAction("Fire", InputActionType.Button);
            _fire.AddBinding("<Mouse>/leftButton");
            _fire.AddBinding("<Gamepad>/rightTrigger");

            _jump = new InputAction("Jump", InputActionType.Button);
            _jump.AddBinding("<Keyboard>/space");
            _jump.AddBinding("<Gamepad>/buttonSouth");

            _pause = new InputAction("Pause", InputActionType.Button);
            _pause.AddBinding("<Keyboard>/escape");
            _pause.AddBinding("<Keyboard>/p");
            _pause.AddBinding("<Gamepad>/start");

            _confirmMouse = new InputAction("ConfirmMouse", InputActionType.Button, "<Mouse>/leftButton");
            _confirmOther = new InputAction("Confirm", InputActionType.Button);
            _confirmOther.AddBinding("<Keyboard>/enter");
            _confirmOther.AddBinding("<Keyboard>/space");
            _confirmOther.AddBinding("<Gamepad>/buttonSouth");
            _confirmOther.AddBinding("<Gamepad>/rightTrigger");

            _restart = new InputAction("Restart", InputActionType.Button);
            _restart.AddBinding("<Keyboard>/r");
            _restart.AddBinding("<Keyboard>/enter");
            _restart.AddBinding("<Mouse>/leftButton");
            _restart.AddBinding("<Gamepad>/buttonSouth");
            _restart.AddBinding("<Gamepad>/start");

            _bomb = new InputAction("Bomb", InputActionType.Button);
            _bomb.AddBinding("<Mouse>/rightButton");
            _bomb.AddBinding("<Gamepad>/leftTrigger");

            // Built once: a params array or a new[] here would allocate every frame.
            _all = new[] { _move, _lookPointer, _lookStick, _fire, _jump, _pause, _confirmMouse, _confirmOther, _restart, _bomb };
            _deviceProbe = new[] { _move, _fire, _lookStick, _lookPointer, _jump };
        }

        void OnEnable()
        {
            foreach (InputAction a in _all) a.Enable();
        }

        void OnDisable()
        {
            foreach (InputAction a in _all) a.Disable();
            Move = LookPointerDelta = LookStick = Vector2.zero;
            FireHeld = JumpPressed = JumpHeld = PausePressed = ConfirmPressed = ConfirmFromMouse = RestartPressed = BombPressed = false;
        }

        void OnDestroy()
        {
            foreach (InputAction a in _all) a.Dispose();
        }

        void Update()
        {
            Move = Vector2.ClampMagnitude(_move.ReadValue<Vector2>(), 1f);
            LookPointerDelta = _lookPointer.ReadValue<Vector2>();
            LookStick = _lookStick.ReadValue<Vector2>();
            FireHeld = _fire.IsPressed();
            JumpPressed = _jump.WasPressedThisFrame();
            JumpHeld = _jump.IsPressed();
            PausePressed = _pause.WasPressedThisFrame();
            ConfirmFromMouse = _confirmMouse.WasPressedThisFrame();
            ConfirmPressed = ConfirmFromMouse || _confirmOther.WasPressedThisFrame();
            RestartPressed = _restart.WasPressedThisFrame();
            BombPressed = _bomb.WasPressedThisFrame();

            InputDevice last = LastDevice(_deviceProbe);
            if (last is Gamepad) UsingGamepad = true;
            else if (last is Mouse || last is Keyboard) UsingGamepad = false;
        }

        static InputDevice LastDevice(InputAction[] actions)
        {
            InputDevice best = null;
            double bestTime = double.NegativeInfinity;
            for (int i = 0; i < actions.Length; i++)
            {
                InputControl c = actions[i].activeControl;
                if (c == null || c.device == null) continue;
                if (c.device.lastUpdateTime > bestTime)
                {
                    bestTime = c.device.lastUpdateTime;
                    best = c.device;
                }
            }
            return best;
        }
    }
}
