using System;
using System.Collections.Generic;
using UnityEngine;

namespace BuppaFes.UI.Menus
{
    public enum GraphicsQuality
    {
        Low = 0,
        Medium = 1,
        High = 2,
    }

    /// <summary>Key-value persistence for <see cref="GameSettings"/> (PlayerPrefs in the game,
    /// <see cref="MemorySettingsStorage"/> in tests).</summary>
    public interface ISettingsStorage
    {
        bool HasKey(string key);
        float GetFloat(string key, float fallback);
        int GetInt(string key, int fallback);
        void SetFloat(string key, float value);
        void SetInt(string key, int value);
        /// <summary>Flush to disk (on WebGL: to the browser's IndexedDB).</summary>
        void Save();
    }

    /// <summary>
    /// PlayerPrefs storage. On WebGL, PlayerPrefs live in the browser's IndexedDB and
    /// <see cref="PlayerPrefs.Save"/> syncs them right away, so settings survive a reload.
    /// </summary>
    public sealed class PlayerPrefsSettingsStorage : ISettingsStorage
    {
        public bool HasKey(string key) => PlayerPrefs.HasKey(key);
        public float GetFloat(string key, float fallback) => PlayerPrefs.GetFloat(key, fallback);
        public int GetInt(string key, int fallback) => PlayerPrefs.GetInt(key, fallback);
        public void SetFloat(string key, float value) => PlayerPrefs.SetFloat(key, value);
        public void SetInt(string key, int value) => PlayerPrefs.SetInt(key, value);
        public void Save() => PlayerPrefs.Save();
    }

    /// <summary>In-memory storage for tests (and a stand-in "disk" that survives new instances).</summary>
    public sealed class MemorySettingsStorage : ISettingsStorage
    {
        readonly Dictionary<string, float> _floats = new Dictionary<string, float>();
        readonly Dictionary<string, int> _ints = new Dictionary<string, int>();
        public int SaveCount { get; private set; }

        public bool HasKey(string key) => _floats.ContainsKey(key) || _ints.ContainsKey(key);
        public float GetFloat(string key, float fallback) => _floats.TryGetValue(key, out float v) ? v : fallback;
        public int GetInt(string key, int fallback) => _ints.TryGetValue(key, out int v) ? v : fallback;
        public void SetFloat(string key, float value) => _floats[key] = value;
        public void SetInt(string key, int value) => _ints[key] = value;
        public void Save() => SaveCount++;
    }

    /// <summary>
    /// The player's options: look sensitivity and inversion, three volumes, graphics quality,
    /// screen shake and the FPS counter. Every value is clamped on the way in and on load, so a
    /// hand-edited or corrupt preference can never break the game. Pure C# (no scene access);
    /// <see cref="SettingsApplier"/> pushes the values into the running systems.
    /// </summary>
    public sealed class GameSettings
    {
        public const string Prefix = "BuppaFes.Settings.v1.";
        public const string MouseSensitivityKey = Prefix + "MouseSensitivity";
        public const string StickSensitivityKey = Prefix + "StickSensitivity";
        public const string InvertYKey = Prefix + "InvertY";
        public const string MasterVolumeKey = Prefix + "MasterVolume";
        public const string MusicVolumeKey = Prefix + "MusicVolume";
        public const string SfxVolumeKey = Prefix + "SfxVolume";
        public const string QualityKey = Prefix + "Quality";
        public const string ShakeKey = Prefix + "Shake";
        public const string ShowFpsKey = Prefix + "ShowFps";

        public const float MinSensitivity = 0.2f;
        public const float MaxSensitivity = 3f;
        public const float SensitivityStep = 0.1f;
        public const float VolumeStep = 0.1f;
        public const float ShakeStep = 0.1f;

        readonly ISettingsStorage _storage;
        readonly GraphicsQuality _defaultQuality;

        float _mouse = 1f;
        float _stick = 1f;
        float _master = 1f;
        float _music = 0.8f;
        float _sfx = 1f;
        float _shake = 1f;

        /// <summary>Raised after any value changes (also after <see cref="ResetToDefaults"/> and <see cref="Load"/>).</summary>
        public event Action Changed;

        /// <param name="defaultQuality">The quality used until the player picks one
        /// (see <see cref="QualityPresets.DefaultFor"/>: medium on high-resolution screens).</param>
        public GameSettings(ISettingsStorage storage, GraphicsQuality defaultQuality = GraphicsQuality.High)
        {
            _storage = storage;
            _defaultQuality = defaultQuality;
            Quality = defaultQuality;
            Load();
        }

        /// <summary>Multiplier on mouse look (1 = the tuned default).</summary>
        public float MouseSensitivity { get => _mouse; set => Set(ref _mouse, ClampSensitivity(value)); }
        /// <summary>Multiplier on stick look.</summary>
        public float StickSensitivity { get => _stick; set => Set(ref _stick, ClampSensitivity(value)); }
        public bool InvertY { get; private set; }
        public float MasterVolume { get => _master; set => Set(ref _master, Clamp01(value)); }
        public float MusicVolume { get => _music; set => Set(ref _music, Clamp01(value)); }
        public float SfxVolume { get => _sfx; set => Set(ref _sfx, Clamp01(value)); }
        public GraphicsQuality Quality { get; private set; }
        /// <summary>Screen-shake strength, 0 (off) .. 1 (full).</summary>
        public float Shake { get => _shake; set => Set(ref _shake, Clamp01(value)); }
        public bool ShowFps { get; private set; }

        /// <summary>Music level after the master volume.</summary>
        public float EffectiveMusic => _master * _music;
        /// <summary>Effects level after the master volume.</summary>
        public float EffectiveSfx => _master * _sfx;

        public void SetInvertY(bool on)
        {
            if (InvertY == on) return;
            InvertY = on;
            Changed?.Invoke();
        }

        public void SetQuality(GraphicsQuality q)
        {
            q = ClampQuality((int)q);
            if (Quality == q) return;
            Quality = q;
            Changed?.Invoke();
        }

        public void SetShowFps(bool on)
        {
            if (ShowFps == on) return;
            ShowFps = on;
            Changed?.Invoke();
        }

        public void ResetToDefaults()
        {
            _mouse = 1f;
            _stick = 1f;
            InvertY = false;
            _master = 1f;
            _music = 0.8f;
            _sfx = 1f;
            Quality = _defaultQuality;
            _shake = 1f;
            ShowFps = false;
            Changed?.Invoke();
        }

        public void Load()
        {
            _mouse = ClampSensitivity(_storage.GetFloat(MouseSensitivityKey, 1f));
            _stick = ClampSensitivity(_storage.GetFloat(StickSensitivityKey, 1f));
            InvertY = _storage.GetInt(InvertYKey, 0) != 0;
            _master = Clamp01(_storage.GetFloat(MasterVolumeKey, 1f));
            _music = Clamp01(_storage.GetFloat(MusicVolumeKey, 0.8f));
            _sfx = Clamp01(_storage.GetFloat(SfxVolumeKey, 1f));
            Quality = _storage.HasKey(QualityKey) ? ClampQuality(_storage.GetInt(QualityKey, (int)_defaultQuality)) : _defaultQuality;
            _shake = Clamp01(_storage.GetFloat(ShakeKey, 1f));
            ShowFps = _storage.GetInt(ShowFpsKey, 0) != 0;
            Changed?.Invoke();
        }

        /// <summary>Write every value and flush (on WebGL this syncs to IndexedDB).</summary>
        public void Save()
        {
            _storage.SetFloat(MouseSensitivityKey, _mouse);
            _storage.SetFloat(StickSensitivityKey, _stick);
            _storage.SetInt(InvertYKey, InvertY ? 1 : 0);
            _storage.SetFloat(MasterVolumeKey, _master);
            _storage.SetFloat(MusicVolumeKey, _music);
            _storage.SetFloat(SfxVolumeKey, _sfx);
            _storage.SetInt(QualityKey, (int)Quality);
            _storage.SetFloat(ShakeKey, _shake);
            _storage.SetInt(ShowFpsKey, ShowFps ? 1 : 0);
            _storage.Save();
        }

        void Set(ref float field, float value)
        {
            if (Mathf.Approximately(field, value)) return;
            field = value;
            Changed?.Invoke();
        }

        /// <summary>Snap to the slider step so repeated left/right presses land on round numbers.</summary>
        public static float Snap(float value, float step) => Mathf.Round(value / step) * step;

        static float ClampSensitivity(float v) => float.IsNaN(v) ? 1f : Mathf.Clamp(v, MinSensitivity, MaxSensitivity);
        static float Clamp01(float v) => float.IsNaN(v) ? 1f : Mathf.Clamp01(v);
        static GraphicsQuality ClampQuality(int q) => (GraphicsQuality)Mathf.Clamp(q, 0, 2);
    }
}
