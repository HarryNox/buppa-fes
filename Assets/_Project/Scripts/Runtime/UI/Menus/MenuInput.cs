using UnityEngine;
using UnityEngine.InputSystem;

namespace BuppaFes.UI.Menus
{
    /// <summary>
    /// Menu controls for keyboard, mouse and gamepad, read once per frame by <see cref="MenuDirector"/>:
    /// up/down/left/right with key repeat (arrows, WASD, d-pad, left stick), submit (Enter, Space,
    /// A), cancel (Esc, Backspace, B), Start, the "other" button (Tab, Y) and the mouse.
    /// Separate from the gameplay bindings so the menus never depend on what the player reader does.
    /// </summary>
    public sealed class MenuInput
    {
        const float RepeatDelay = 0.38f;
        const float RepeatInterval = 0.085f;

        readonly InputAction _up;
        readonly InputAction _down;
        readonly InputAction _left;
        readonly InputAction _right;
        readonly InputAction _submit;
        readonly InputAction _cancel;
        readonly InputAction _start;
        readonly InputAction _other;
        readonly InputAction _click;
        readonly InputAction[] _all;

        float _vHeld;
        float _hHeld;
        float _vNext;
        float _hNext;
        Vector2 _lastMouse;
        bool _mouseInit;

        /// <summary>-1 up, +1 down, 0 none (with repeat while held).</summary>
        public int Vertical { get; private set; }
        /// <summary>-1 left, +1 right, 0 none (with repeat while held).</summary>
        public int Horizontal { get; private set; }
        public bool Submit { get; private set; }
        public bool Cancel { get; private set; }
        public bool StartButton { get; private set; }
        public bool Other { get; private set; }
        public bool Click { get; private set; }
        public bool ClickHeld { get; private set; }
        public bool MouseMoved { get; private set; }
        /// <summary>Mouse position in screen pixels (valid when a mouse exists).</summary>
        public Vector2 MousePosition { get; private set; }
        public bool HasMouse { get; private set; }
        /// <summary>The last menu input came from a gamepad.</summary>
        public bool UsingGamepad { get; private set; }

        public MenuInput()
        {
            _up = Button("<Keyboard>/upArrow", "<Keyboard>/w", "<Gamepad>/dpad/up", "<Gamepad>/leftStick/up");
            _down = Button("<Keyboard>/downArrow", "<Keyboard>/s", "<Gamepad>/dpad/down", "<Gamepad>/leftStick/down");
            _left = Button("<Keyboard>/leftArrow", "<Keyboard>/a", "<Gamepad>/dpad/left", "<Gamepad>/leftStick/left");
            _right = Button("<Keyboard>/rightArrow", "<Keyboard>/d", "<Gamepad>/dpad/right", "<Gamepad>/leftStick/right");
            _submit = Button("<Keyboard>/enter", "<Keyboard>/numpadEnter", "<Keyboard>/space", "<Gamepad>/buttonSouth");
            _cancel = Button("<Keyboard>/escape", "<Keyboard>/backspace", "<Gamepad>/buttonEast");
            _start = Button("<Gamepad>/start", "<Keyboard>/p");
            _other = Button("<Keyboard>/tab", "<Gamepad>/buttonNorth");
            _click = Button("<Mouse>/leftButton");
            _all = new[] { _up, _down, _left, _right, _submit, _cancel, _start, _other, _click };
        }

        static InputAction Button(params string[] paths)
        {
            var a = new InputAction(type: InputActionType.Button);
            foreach (string p in paths)
            {
                // Stick directions count as pressed past half deflection.
                if (p.Contains("Stick")) a.AddBinding(p).WithInteraction("press(pressPoint=0.5)");
                else a.AddBinding(p);
            }
            return a;
        }

        public void Enable()
        {
            foreach (InputAction a in _all) a.Enable();
        }

        public void Disable()
        {
            foreach (InputAction a in _all) a.Disable();
        }

        public void Dispose()
        {
            foreach (InputAction a in _all) a.Dispose();
        }

        /// <summary>Read this frame's input (call once per frame, on unscaled time).</summary>
        public void Update(float now)
        {
            Vertical = Repeat(_up, _down, now, ref _vHeld, ref _vNext);
            Horizontal = Repeat(_left, _right, now, ref _hHeld, ref _hNext);
            Submit = _submit.WasPressedThisFrame();
            Cancel = _cancel.WasPressedThisFrame();
            StartButton = _start.WasPressedThisFrame();
            Other = _other.WasPressedThisFrame();
            Click = _click.WasPressedThisFrame();
            ClickHeld = _click.IsPressed();

            Mouse mouse = Mouse.current;
            HasMouse = mouse != null;
            MouseMoved = false;
            if (mouse != null)
            {
                Vector2 pos = mouse.position.ReadValue();
                MouseMoved = _mouseInit && (pos - _lastMouse).sqrMagnitude > 0.25f;
                _lastMouse = pos;
                _mouseInit = true;
                MousePosition = pos;
            }

            if (Vertical != 0 || Horizontal != 0 || Submit || Cancel || StartButton || Other)
                UsingGamepad = LastFromGamepad();
            else if (Click || MouseMoved) UsingGamepad = false;
        }

        bool LastFromGamepad()
        {
            for (int i = 0; i < _all.Length; i++)
            {
                InputControl c = _all[i].activeControl;
                if (c != null && _all[i].IsPressed()) return c.device is Gamepad;
            }
            return UsingGamepad;
        }

        /// <summary>Clear the held-direction repeat (e.g. when a different panel opens).</summary>
        public void ResetRepeat()
        {
            _vHeld = _hHeld = 0f;
        }

        static int Repeat(InputAction negative, InputAction positive, float now, ref float heldSince, ref float next)
        {
            int dir = (positive.IsPressed() ? 1 : 0) - (negative.IsPressed() ? 1 : 0);
            bool pressed = negative.WasPressedThisFrame() || positive.WasPressedThisFrame();
            if (dir == 0)
            {
                heldSince = 0f;
                return 0;
            }
            if (pressed || heldSince <= 0f)
            {
                heldSince = now;
                next = now + RepeatDelay;
                return dir;
            }
            if (now >= next)
            {
                next = now + RepeatInterval;
                return dir;
            }
            return 0;
        }
    }
}
