using System.Globalization;
using UnityEngine;

namespace BuppaFes.UI.Menus
{
    /// <summary>
    /// The settings screen: binds the rows of a <see cref="MenuPanel"/> to <see cref="GameSettings"/>.
    /// Changes apply at once (the <see cref="SettingsApplier"/> listens) and are saved when the
    /// screen closes, and every second while it stays open. Opened from the title and the pause
    /// menu by <see cref="MenuDirector"/>.
    /// </summary>
    public sealed class SettingsMenu : MonoBehaviour
    {
        public const string MouseId = "mouse";
        public const string StickId = "stick";
        public const string InvertId = "invert";
        public const string MasterId = "master";
        public const string MusicId = "music";
        public const string SfxId = "sfx";
        public const string QualityId = "quality";
        public const string ShakeId = "shake";
        public const string FpsId = "fps";
        public const string ResetId = "reset";
        public const string BackId = "back";

        static readonly string[] QualityNames = { "低", "中", "高" };
        const string On = "オン";
        const string Off = "オフ";

        [SerializeField] MenuPanel panel;
        [SerializeField] MenuSounds sounds;

        // Every value a row can show is built once, so changing settings never allocates.
        static readonly string[] Sensitivities = BuildSensitivities();
        static readonly string[] Percents = BuildPercents();

        readonly string[] _help = new string[11];
        string[] _qualityHelp;
        bool _dirty;
        float _saveTimer;
        bool _closeRequested;

        public MenuPanel Panel => panel;
        public bool IsOpen => panel != null && panel.IsOpen;
        GameSettings Settings => SettingsApplier.Settings;

        void Start()
        {
            if (panel == null) return;
            panel.Chosen += OnChosen;
            panel.Stepped += OnStepped;
            panel.Dragged += OnDragged;
            if (sounds != null) panel.Moved += sounds.Cursor;
            Settings.Changed += OnSettingsChanged;
        }

        void OnDestroy()
        {
            if (panel != null)
            {
                panel.Chosen -= OnChosen;
                panel.Stepped -= OnStepped;
                panel.Dragged -= OnDragged;
                if (sounds != null) panel.Moved -= sounds.Cursor;
            }
            SettingsApplier.Settings.Changed -= OnSettingsChanged;
            if (_dirty) SettingsApplier.Settings.Save();
        }

        public void Open()
        {
            BuildHelp();
            RefreshAll();
            _closeRequested = false;
            panel.Open(0);
        }

        /// <summary>Close (and save). Returns to whoever opened it via <see cref="MenuDirector"/>.</summary>
        public void Close()
        {
            panel.Close();
            SaveNow();
        }

        /// <summary>One frame of input. Returns true when the player backed out (Esc / B / "もどる").</summary>
        public bool HandleInput(MenuInput input)
        {
            if (!IsOpen) return false;
            if (input.Cancel || input.StartButton)
            {
                if (sounds != null) sounds.Back();
                return true;
            }
            panel.HandleInput(input);
            if (_dirty)
            {
                _saveTimer += Time.unscaledDeltaTime;
                if (_saveTimer >= 1f) SaveNow();
            }
            bool close = _closeRequested;
            _closeRequested = false;
            return close;
        }

        void SaveNow()
        {
            Settings.Save();
            _dirty = false;
            _saveTimer = 0f;
        }

        // ------------------------------------------------------------------ row events

        void OnChosen(MenuRow row)
        {
            switch (row.Id)
            {
                case ResetId:
                    Settings.ResetToDefaults();
                    if (sounds != null) sounds.Select();
                    break;
                case BackId:
                    if (sounds != null) sounds.Back();
                    _closeRequested = true;
                    break;
                // Choosing a choice row cycles it (left/right clamp instead, so holding a direction
                // never wraps from high to low).
                case InvertId:
                    Settings.SetInvertY(!Settings.InvertY);
                    if (sounds != null) sounds.Cursor();
                    break;
                case FpsId:
                    Settings.SetShowFps(!Settings.ShowFps);
                    if (sounds != null) sounds.Cursor();
                    break;
                case QualityId:
                    Settings.SetQuality((GraphicsQuality)(((int)Settings.Quality + 1) % 3));
                    if (sounds != null) sounds.Cursor();
                    break;
            }
        }

        void OnStepped(MenuRow row, int dir)
        {
            GameSettings s = Settings;
            switch (row.Id)
            {
                case MouseId: s.MouseSensitivity = GameSettings.Snap(s.MouseSensitivity + dir * GameSettings.SensitivityStep, GameSettings.SensitivityStep); break;
                case StickId: s.StickSensitivity = GameSettings.Snap(s.StickSensitivity + dir * GameSettings.SensitivityStep, GameSettings.SensitivityStep); break;
                case MasterId: s.MasterVolume = GameSettings.Snap(s.MasterVolume + dir * GameSettings.VolumeStep, GameSettings.VolumeStep); break;
                case MusicId: s.MusicVolume = GameSettings.Snap(s.MusicVolume + dir * GameSettings.VolumeStep, GameSettings.VolumeStep); break;
                case SfxId: s.SfxVolume = GameSettings.Snap(s.SfxVolume + dir * GameSettings.VolumeStep, GameSettings.VolumeStep); break;
                case ShakeId: s.Shake = GameSettings.Snap(s.Shake + dir * GameSettings.ShakeStep, GameSettings.ShakeStep); break;
                case InvertId: s.SetInvertY(dir > 0); break;   // ◀ off, ▶ on
                case FpsId: s.SetShowFps(dir > 0); break;
                case QualityId: s.SetQuality((GraphicsQuality)Mathf.Clamp((int)s.Quality + dir, 0, 2)); break;
                default: return;
            }
            if (sounds != null) sounds.Cursor();
        }

        void OnDragged(MenuRow row, float v01)
        {
            GameSettings s = Settings;
            switch (row.Id)
            {
                case MouseId: s.MouseSensitivity = GameSettings.Snap(Mathf.Lerp(GameSettings.MinSensitivity, GameSettings.MaxSensitivity, v01), GameSettings.SensitivityStep); break;
                case StickId: s.StickSensitivity = GameSettings.Snap(Mathf.Lerp(GameSettings.MinSensitivity, GameSettings.MaxSensitivity, v01), GameSettings.SensitivityStep); break;
                case MasterId: s.MasterVolume = GameSettings.Snap(v01, GameSettings.VolumeStep); break;
                case MusicId: s.MusicVolume = GameSettings.Snap(v01, GameSettings.VolumeStep); break;
                case SfxId: s.SfxVolume = GameSettings.Snap(v01, GameSettings.VolumeStep); break;
                case ShakeId: s.Shake = GameSettings.Snap(v01, GameSettings.ShakeStep); break;
            }
        }

        void OnSettingsChanged()
        {
            _dirty = true;
            if (panel != null && panel.IsOpen) RefreshAll();
        }

        // ------------------------------------------------------------------ display

        void RefreshAll()
        {
            GameSettings s = Settings;
            Sensitivity(MouseId, s.MouseSensitivity);
            Sensitivity(StickId, s.StickSensitivity);
            Percent(MasterId, s.MasterVolume);
            Percent(MusicId, s.MusicVolume);
            Percent(SfxId, s.SfxVolume);
            Percent(ShakeId, s.Shake);
            Text(InvertId, s.InvertY ? On : Off);
            Text(FpsId, s.ShowFps ? On : Off);
            Text(QualityId, QualityNames[(int)s.Quality]);
            int q = panel.IndexOf(QualityId);
            if (q >= 0 && _qualityHelp != null) _help[q] = _qualityHelp[(int)s.Quality];
            panel.SetHelp(_help);
        }

        void Sensitivity(string id, float v)
        {
            MenuRow row = panel.Find(id);
            if (row == null) return;
            int i = Mathf.Clamp(Mathf.RoundToInt((v - GameSettings.MinSensitivity) / GameSettings.SensitivityStep), 0, Sensitivities.Length - 1);
            row.SetValueText(Sensitivities[i]);
            row.SetValue01(Mathf.InverseLerp(GameSettings.MinSensitivity, GameSettings.MaxSensitivity, v));
        }

        void Percent(string id, float v)
        {
            MenuRow row = panel.Find(id);
            if (row == null) return;
            row.SetValueText(Percents[Mathf.Clamp(Mathf.RoundToInt(v * 100f), 0, 100)]);
            row.SetValue01(v);
        }

        void Text(string id, string value)
        {
            MenuRow row = panel.Find(id);
            if (row != null) row.SetValueText(value);
        }

        void BuildHelp()
        {
            // Quality lines depend on the window size, so they are rebuilt each time the screen opens.
            _qualityHelp = new string[3];
            for (int i = 0; i < 3; i++)
            {
                QualityPreset p = QualityPresets.For((GraphicsQuality)i, Screen.width, Screen.height);
                string aa = p.Msaa > 1 ? $"アンチエイリアス {p.Msaa}x" : "アンチエイリアスなし";
                _qualityHelp[i] = $"{QualityNames[i]}：{aa}・描画 {Mathf.RoundToInt(p.RenderScale * 100f)}%（重いときは下げる）";
            }
            for (int i = 0; i < panel.Count; i++) _help[i] = HelpFor(panel[i].Id);
        }

        static string HelpFor(string id) => id switch
        {
            MouseId => "マウスで視点を動かす速さ",
            StickId => "右スティックで視点を動かす速さ",
            InvertId => "上下の視点の動きを逆にする",
            MasterId => "すべての音の大きさ",
            MusicId => "BGM の大きさ",
            SfxId => "効果音の大きさ",
            ShakeId => "撃ったときや爆発で画面が揺れる強さ。酔いやすい人は下げる",
            FpsId => "画面の左上にフレームレートを出す（F3 キーでも切り替え）",
            ResetId => "すべての設定を最初の値に戻す",
            BackId => "設定を保存して戻る",
            _ => "",
        };

        static string[] BuildSensitivities()
        {
            int n = Mathf.RoundToInt((GameSettings.MaxSensitivity - GameSettings.MinSensitivity) / GameSettings.SensitivityStep) + 1;
            var s = new string[n];
            for (int i = 0; i < n; i++) s[i] = (GameSettings.MinSensitivity + i * GameSettings.SensitivityStep).ToString("0.0", CultureInfo.InvariantCulture);
            return s;
        }

        static string[] BuildPercents()
        {
            var s = new string[101];
            for (int i = 0; i <= 100; i++) s[i] = i + "%";
            return s;
        }
    }
}
