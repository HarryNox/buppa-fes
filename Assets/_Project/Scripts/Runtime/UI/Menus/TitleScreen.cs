using BuppaFes.Core;
using BuppaFes.Music;
using UnityEngine;
using UnityEngine.UI;

namespace BuppaFes.UI.Menus
{
    /// <summary>
    /// The title: the logo over the night arena, a camera slowly circling the plaza, the high score
    /// and "click / A to start". It lives in the game scene (state Ready), so starting is instant:
    /// the start press cuts the camera to the player's eyes (guns aim and fire from the camera, so
    /// it must be there the moment the run is live) and the logo blows up and fades over
    /// <see cref="fadeOutTime"/>. Input is handled by <see cref="MenuDirector"/>.
    /// The desktop players also show "ゲーム終了" (Esc / B); the browser build has no quit button,
    /// so there Esc opens the settings as before.
    /// </summary>
    [DefaultExecutionOrder(1000)] // after CameraShake moves the camera's parent
    public sealed class TitleScreen : MonoBehaviour
    {
        [SerializeField] CanvasGroup root;
        [SerializeField] Canvas canvas;
        [SerializeField] RectTransform logo;
        [SerializeField] CanvasGroup promptGroup;
        [SerializeField] Text highScoreText;
        [SerializeField] RectTransform settingsButton;
        [SerializeField] Text settingsLabel;
        [Tooltip("Shown only where the game can close itself (not in the browser).")]
        [SerializeField] RectTransform quitButton;
        [Tooltip("HUD canvases hidden while the title is up.")]
        [SerializeField] Canvas[] hud;

        [Header("Camera")]
        [SerializeField] Camera viewCamera;
        [Tooltip("Layers the title camera leaves out (the player's own gun).")]
        [SerializeField] LayerMask hiddenLayers = 1 << 2;
        [SerializeField] Vector3 orbitCenter = new Vector3(0f, 0f, 0f);
        [SerializeField] float orbitRadius = 13f;
        [SerializeField] float orbitHeight = 3.2f;
        [SerializeField] float lookHeight = 6.5f;
        [Tooltip("Degrees per second.")]
        [SerializeField] float orbitSpeed = 3.5f;
        [SerializeField] float startAngle = 200f;
        [SerializeField] float fadeOutTime = 0.4f;

        enum Phase { Hidden, Showing, Leaving }

        Phase _phase = Phase.Hidden;
        float _angle;
        float _leaveT;
        float _alpha;
        float _dim;
        int _originalMask;
        MusicPlayer _music;

        public const string SettingsLabelWithQuit = "設定　Tab／Y";
        public const string SettingsLabelNoQuit = "設定　Esc／Y";

        public bool IsShowing => _phase == Phase.Showing;
        public bool HasQuitButton => quitButton != null && quitButton.gameObject.activeSelf;
        public bool IsLeaving => _phase == Phase.Leaving;

        void Awake()
        {
            SetAlpha(0f);
            if (canvas != null) canvas.enabled = false;
        }

        /// <summary>Put the title up (scene start in the Ready state).</summary>
        public void Show(MusicPlayer music, int highScore)
        {
            _music = music;
            _phase = Phase.Showing;
            _angle = startAngle;
            _dim = 0f;
            if (canvas != null) canvas.enabled = true;
            SetAlpha(1f);
            if (highScoreText != null)
                highScoreText.text = highScore > 0 ? "ハイスコア  " + highScore.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) : "ハイスコア  ─";
            bool quit = AppQuit.Available;
            if (quitButton != null) quitButton.gameObject.SetActive(quit);
            if (settingsLabel != null) settingsLabel.text = quit ? SettingsLabelWithQuit : SettingsLabelNoQuit;
            SetHud(false);
            if (viewCamera != null)
            {
                _originalMask = viewCamera.cullingMask;
                viewCamera.cullingMask = _originalMask & ~hiddenLayers.value;
            }
            PlaceCamera();
        }

        /// <summary>The run started: back to the player's eyes at once, and fade the title out.</summary>
        public void Leave()
        {
            if (_phase != Phase.Showing) return;
            _phase = Phase.Leaving;
            _leaveT = 0f;
            if (viewCamera != null)
            {
                Transform cam = viewCamera.transform;
                cam.localPosition = Vector3.zero;
                cam.localRotation = Quaternion.identity;
                viewCamera.cullingMask = _originalMask;
            }
            SetHud(true);
        }

        /// <summary>Settings or the quit question opened over the title: fade the logo back.</summary>
        public void SetDimmed(bool dimmed) => _dim = dimmed ? 1f : 0f;

        public bool IsOverSettings(Vector2 screenPoint) =>
            _phase == Phase.Showing && settingsButton != null &&
            RectTransformUtility.RectangleContainsScreenPoint(settingsButton, screenPoint, null);

        public bool IsOverQuit(Vector2 screenPoint) =>
            _phase == Phase.Showing && HasQuitButton &&
            RectTransformUtility.RectangleContainsScreenPoint(quitButton, screenPoint, null);

        void SetHud(bool on)
        {
            if (hud == null) return;
            for (int i = 0; i < hud.Length; i++) if (hud[i] != null) hud[i].enabled = on;
        }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            switch (_phase)
            {
                case Phase.Showing:
                    _angle += orbitSpeed * dt;
                    PlaceCamera();
                    Animate(dt);
                    break;

                case Phase.Leaving:
                    _leaveT += dt / Mathf.Max(0.01f, fadeOutTime);
                    float k = Mathf.Clamp01(_leaveT);
                    float ease = 1f - (1f - k) * (1f - k) * (1f - k);
                    SetAlpha(1f - ease);
                    if (logo != null)
                    {
                        float s = 1f + ease * 0.4f;
                        logo.localScale = new Vector3(s, s, 1f);
                    }
                    if (k >= 1f)
                    {
                        _phase = Phase.Hidden;
                        if (canvas != null) canvas.enabled = false;
                    }
                    break;
            }
        }

        void Animate(float dt)
        {
            // Logo bounces on the beat of the title music.
            float phase = _music != null && _music.Current == MusicCue.Title ? _music.BeatPhase01 : Mathf.Repeat(Time.unscaledTime * 2f, 1f);
            float kick = (1f - phase);
            kick = kick * kick * kick;
            if (logo != null)
            {
                float s = 1f + 0.035f * kick;
                logo.localScale = new Vector3(s, s, 1f);
                logo.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.unscaledTime * 0.9f) * 1.2f);
            }
            if (promptGroup != null) promptGroup.alpha = Mathf.Lerp(0.55f, 1f, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f)) * (1f - _dim);

            float target = 1f - 0.85f * _dim;
            if (!Mathf.Approximately(_alpha, target)) SetAlpha(Mathf.MoveTowards(_alpha, target, dt * 6f));
        }

        void PlaceCamera()
        {
            if (viewCamera == null) return;
            float rad = _angle * Mathf.Deg2Rad;
            Vector3 pos = orbitCenter + new Vector3(Mathf.Sin(rad) * orbitRadius, orbitHeight, Mathf.Cos(rad) * orbitRadius);
            Vector3 look = orbitCenter + Vector3.up * lookHeight;
            viewCamera.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos, Vector3.up));
        }

        void SetAlpha(float a)
        {
            _alpha = a;
            if (root != null) root.alpha = a;
        }
    }
}
