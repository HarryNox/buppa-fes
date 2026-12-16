using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace BuppaFes.Diagnostics
{
    /// <summary>
    /// Scripted key and gamepad presses for checking a built player unattended; nothing is created
    /// unless the player is started with <c>-qa-keys "…"</c> (never in the Editor or the browser).
    /// The presses go into a keyboard and a gamepad of its own through the Input System, so they
    /// arrive while the window has no focus or the screen is locked, when the OS sends it no keys.
    /// Steps, separated by <c>;</c>: <c>wait 1.5</c> (real seconds), <c>key Escape</c> (a
    /// <see cref="Key"/> name), <c>pad East</c> (a <see cref="GamepadButton"/> name), <c>shot a.png</c>
    /// (offscreen, HUD and menus included, as <c>-bench-shot</c>). Each step is logged as
    /// <c>[QaKeys] …</c>. Example:
    /// <c>BuppaFes.app/Contents/MacOS/BuppaFes -qa-keys "wait 4; key Enter; wait 2; key Escape; shot /tmp/pause.png"</c>.
    /// </summary>
    public sealed class QaKeys : MonoBehaviour
    {
        string[] _steps;
        Keyboard _keyboard;
        Gamepad _pad;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Application.isEditor || Application.platform == RuntimePlatform.WebGLPlayer) return;
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-qa-keys");
            if (i < 0 || i + 1 >= args.Length) return;
            var go = new GameObject("QaKeys");
            DontDestroyOnLoad(go);
            go.AddComponent<QaKeys>()._steps = args[i + 1].Split(';');
        }

        IEnumerator Start()
        {
            InputSettings st = InputSystem.settings;
            st.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _keyboard = InputSystem.AddDevice<Keyboard>("QaKeyboard");
            _pad = InputSystem.AddDevice<Gamepad>("QaGamepad");

            foreach (string raw in _steps)
            {
                string step = raw.Trim();
                if (step.Length == 0) continue;
                int space = step.IndexOf(' ');
                string verb = space < 0 ? step : step.Substring(0, space);
                string arg = space < 0 ? "" : step.Substring(space + 1).Trim();
                Debug.Log($"[QaKeys] {step}");
                switch (verb)
                {
                    case "wait":
                        yield return new WaitForSecondsRealtime(float.Parse(arg, System.Globalization.CultureInfo.InvariantCulture));
                        break;
                    case "key":
                        InputSystem.QueueStateEvent(_keyboard, new KeyboardState((Key)Enum.Parse(typeof(Key), arg, true)));
                        yield return Hold();
                        InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
                        yield return Hold();
                        break;
                    case "pad":
                        InputSystem.QueueStateEvent(_pad, new GamepadState().WithButton((GamepadButton)Enum.Parse(typeof(GamepadButton), arg, true)));
                        yield return Hold();
                        InputSystem.QueueStateEvent(_pad, new GamepadState());
                        yield return Hold();
                        break;
                    case "shot":
                        yield return WebBench.CaptureOffscreen(arg);
                        break;
                    default:
                        Debug.LogWarning($"[QaKeys] unknown step '{step}'");
                        break;
                }
            }
            Debug.Log("[QaKeys] done");
        }

        static IEnumerator Hold()
        {
            // A few frames, so the press is seen as down on one frame and up on a later one.
            for (int i = 0; i < 3; i++) yield return null;
        }
    }
}
