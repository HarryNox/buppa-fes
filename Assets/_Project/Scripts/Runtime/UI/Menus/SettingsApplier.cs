using BuppaFes.Core;
using BuppaFes.Feedback;
using BuppaFes.Music;
using BuppaFes.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BuppaFes.UI.Menus
{
    /// <summary>
    /// Pushes the player's <see cref="GameSettings"/> into the running game: look sensitivity and
    /// inversion (<see cref="FpsController"/>), the effects volume (<see cref="AudioListener.volume"/>;
    /// the music decks ignore it), the music volume (<see cref="MusicPlayer.SettingsVolume"/>), screen
    /// shake (<see cref="CameraShake.Intensity"/>), the FPS counter (<see cref="Hud.ShowFps"/>) and the
    /// graphics quality (MSAA and render scale on the active URP asset, re-applied when the window
    /// size changes). The settings object lives for the whole session, so a retry or a return to the
    /// title reloads the scene without reading PlayerPrefs again.
    /// </summary>
    [DefaultExecutionOrder(50)] // after Hud.Start, which hides the FPS counter
    public sealed class SettingsApplier : MonoBehaviour
    {
        /// <summary>Tests swap in a memory store so they never touch the player's real settings.</summary>
        public static ISettingsStorage StorageOverride;

        static GameSettings s_settings;
        static ISettingsStorage s_storage;

        // The URP asset is a project asset: in the Editor, runtime changes to it would stick, so
        // the original values are put back when play stops.
        static UniversalRenderPipelineAsset s_urp;
        static int s_originalMsaa;
        static int s_originalAntiAliasing;
        static float s_originalScale;

        FpsController _controller;
        CameraShake _shake;
        MusicPlayer _music;
        Hud _hud;
        int _screenW;
        int _screenH;
        GraphicsQuality _appliedQuality = (GraphicsQuality)(-1);

        public static GameSettings Settings
        {
            get
            {
                if (s_settings == null)
                {
                    s_storage = StorageOverride ?? new PlayerPrefsSettingsStorage();
                    s_settings = new GameSettings(s_storage, QualityPresets.DefaultFor(Screen.width, Screen.height, Screen.dpi));
                }
                return s_settings;
            }
        }

        /// <summary>Where the settings (and the "seen the how-to" flag) are kept.</summary>
        public static ISettingsStorage Storage
        {
            get
            {
                _ = Settings;
                return s_storage;
            }
        }

        /// <summary>Drop the session's settings so the next access reads storage again (tests, "reload").</summary>
        public static void ResetSession()
        {
            s_settings = null;
            s_storage = null;
        }

        /// <summary>The MSAA / render scale in effect now (for the settings screen and tests).</summary>
        public static QualityPreset CurrentPreset => QualityPresets.For(Settings.Quality, Screen.width, Screen.height);

        /// <summary>MSAA samples on the active URP asset (0 without URP).</summary>
        public static int ActiveMsaa => ActiveUrp() != null ? s_urp.msaaSampleCount : 0;

        /// <summary>Render scale on the active URP asset (0 without URP).</summary>
        public static float ActiveRenderScale => ActiveUrp() != null ? s_urp.renderScale : 0f;

        void Start()
        {
            Game game = Game.Instance;
            _controller = game != null ? game.PlayerController : FindAnyObjectByType<FpsController>();
            _shake = game != null ? game.Shake : FindAnyObjectByType<CameraShake>();
            _music = FindAnyObjectByType<MusicPlayer>();
            _hud = game != null ? game.Hud : FindAnyObjectByType<Hud>();
            Settings.Changed += Apply;
            Apply();
        }

        void OnDestroy()
        {
            if (s_settings != null) s_settings.Changed -= Apply;
        }

        void Update()
        {
            if (Screen.width != _screenW || Screen.height != _screenH) ApplyQuality(true);
        }

        public void Apply()
        {
            GameSettings s = Settings;
            if (_controller != null)
            {
                _controller.MouseSensitivityScale = s.MouseSensitivity;
                _controller.StickSensitivityScale = s.StickSensitivity;
                _controller.InvertY = s.InvertY;
            }
            AudioListener.volume = s.EffectiveSfx;
            if (_music != null) _music.SettingsVolume = s.EffectiveMusic;
            if (_shake != null) _shake.Intensity = s.Shake;
            if (_hud != null) _hud.ShowFps = s.ShowFps;
            ApplyQuality(false);
        }

        void ApplyQuality(bool resized)
        {
            _screenW = Screen.width;
            _screenH = Screen.height;
            GraphicsQuality q = Settings.Quality;
            if (!resized && q == _appliedQuality) return;
            _appliedQuality = q;

            UniversalRenderPipelineAsset urp = ActiveUrp();
            if (urp == null) return;
            QualityPreset preset = QualityPresets.For(q, _screenW, _screenH);
            if (urp.msaaSampleCount != preset.Msaa) urp.msaaSampleCount = preset.Msaa;
            // The URP setter changes only the asset; QualitySettings.antiAliasing (the back buffer's
            // sample count) is synced only when the pipeline is created, so keep it in step.
            // The pipeline itself must be created at 中's MSAA (PC_RPAsset: 2), see SettingsTests.
            int backBuffer = BackBufferSamples(preset.Msaa);
            if (QualitySettings.antiAliasing != backBuffer) QualitySettings.antiAliasing = backBuffer;
            if (!Mathf.Approximately(urp.renderScale, preset.RenderScale)) urp.renderScale = preset.RenderScale;
        }

        /// <summary>QualitySettings counts "off" as 0 where URP counts it as 1.</summary>
        public static int BackBufferSamples(int msaa) => msaa > 1 ? msaa : 0;

        static UniversalRenderPipelineAsset ActiveUrp()
        {
            if (s_urp != null) return s_urp;
            s_urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (s_urp == null) return null;
            s_originalMsaa = s_urp.msaaSampleCount;
            s_originalAntiAliasing = QualitySettings.antiAliasing;
            s_originalScale = s_urp.renderScale;
            if (Application.isEditor) Application.quitting += RestoreUrp;
            return s_urp;
        }

        static void RestoreUrp()
        {
            Application.quitting -= RestoreUrp;
            if (s_urp == null) return;
            s_urp.msaaSampleCount = s_originalMsaa;
            QualitySettings.antiAliasing = s_originalAntiAliasing;
            s_urp.renderScale = s_originalScale;
            s_urp = null;
        }
    }
}
