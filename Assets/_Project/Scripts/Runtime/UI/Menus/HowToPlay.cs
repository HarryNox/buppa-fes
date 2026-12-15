using BuppaFes.Core;
using BuppaFes.Player;
using UnityEngine;
using UnityEngine.UI;

namespace BuppaFes.UI.Menus
{
    /// <summary>
    /// The first run's controls card: four short lines (move, shoot, matsuri bomb, weapon crates)
    /// at the left edge for a few seconds after the run starts. It never stops play and never
    /// covers the crosshair. Lines follow the device in use (keyboard and mouse or gamepad).
    /// Shown once per player (a flag in the settings storage); the timer stops while paused.
    /// </summary>
    public sealed class HowToPlay : MonoBehaviour
    {
        public const string SeenKey = "BuppaFes.HowToPlay.v1.Seen";

        [SerializeField] CanvasGroup group;
        [SerializeField] Canvas canvas;
        [SerializeField] RectTransform panel;
        [Tooltip("The key/button column of each line.")]
        [SerializeField] Text[] keys = new Text[4];
        [SerializeField] string[] keyboardKeys = new string[4];
        [SerializeField] string[] gamepadKeys = new string[4];
        [SerializeField] float showFor = 8f;
        [SerializeField] float fadeIn = 0.35f;
        [SerializeField] float fadeOut = 0.7f;

        float _t = -1f;
        int _device = -1;
        PlayerInputReader _input;

        public bool IsShowing => _t >= 0f;
        public float ShowFor => showFor;

        void Awake()
        {
            SetAlpha(0f);
        }

        public static bool Seen => SettingsApplier.Storage.GetInt(SeenKey, 0) != 0;

        /// <summary>Show the card if this player has never seen it. Returns true if it is shown.</summary>
        public bool ShowIfFirstTime(PlayerInputReader input)
        {
            if (Seen) return false;
            ISettingsStorage storage = SettingsApplier.Storage;
            storage.SetInt(SeenKey, 1);
            storage.Save();
            Show(input);
            return true;
        }

        public void Show(PlayerInputReader input)
        {
            _input = input;
            _t = 0f;
            _device = -1;
            RefreshDevice();
            if (canvas != null) canvas.enabled = true;
        }

        public void Hide()
        {
            _t = -1f;
            SetAlpha(0f);
        }

        void Update()
        {
            if (_t < 0f) return;
            Game game = Game.Instance;
            if (game != null && game.State == GameState.GameOver)
            {
                Hide();
                return;
            }
            _t += Time.deltaTime; // stops with the game while paused
            RefreshDevice();

            float a = _t < fadeIn ? _t / fadeIn : _t > showFor - fadeOut ? (showFor - _t) / fadeOut : 1f;
            SetAlpha(Mathf.Clamp01(a));
            if (panel != null)
            {
                float k = Mathf.Clamp01(_t / fadeIn);
                float ease = 1f - (1f - k) * (1f - k);
                panel.anchoredPosition = new Vector2(Mathf.Lerp(-80f, 0f, ease), panel.anchoredPosition.y);
            }
            if (_t >= showFor) Hide();
        }

        void RefreshDevice()
        {
            int device = _input != null && _input.UsingGamepad ? 1 : 0;
            if (device == _device) return;
            _device = device;
            string[] src = device == 1 ? gamepadKeys : keyboardKeys;
            for (int i = 0; i < keys.Length && i < src.Length; i++)
                if (keys[i] != null) keys[i].text = src[i];
        }

        void SetAlpha(float a)
        {
            if (group != null) group.alpha = a;
            if (canvas != null && canvas.enabled != a > 0f) canvas.enabled = a > 0f;
        }
    }
}
