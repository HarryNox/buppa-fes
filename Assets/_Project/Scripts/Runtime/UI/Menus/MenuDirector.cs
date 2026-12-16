using BuppaFes.Core;
using BuppaFes.Festival;
using BuppaFes.Music;
using BuppaFes.Scoring;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BuppaFes.UI.Menus
{
    /// <summary>
    /// The way in and out of a run: title → play, pause menu (resume / retry / settings / title),
    /// the settings screen (from the title or the pause menu), the result screen's "again / title",
    /// "ゲーム終了" on the title (desktop players only, with a yes/no question) and the first run's
    /// controls card. Owns the input of every state but Playing (the game itself only listens for
    /// pause during play), and stops all game audio, music included, while paused.
    ///
    /// Controls: keyboard and mouse or gamepad everywhere. Title: click / Enter / Space / A / Start /
    /// RT starts, Tab / Y (or clicking "設定") opens settings, Esc / B (or clicking "ゲーム終了") asks
    /// whether to quit; in the browser, where there is no quit, Esc / B opens settings instead.
    /// Quit question: up/down + Enter / A / click, Esc / B goes back. Pause: Esc / P / Start / B
    /// resumes. Result: A / Enter / click / R / Start plays again, Esc / B returns to the title.
    /// </summary>
    [DefaultExecutionOrder(10)]
    public sealed class MenuDirector : MonoBehaviour
    {
        public const string ResumeId = "resume";
        public const string RetryId = "retry";
        public const string SettingsId = "settings";
        public const string TitleId = "title";
        public const string AgainId = "again";
        public const string QuitId = "quit";
        public const string StayId = "stay";

        [SerializeField] TitleScreen title;
        [SerializeField] MenuPanel pausePanel;
        [SerializeField] SettingsMenu settings;
        [SerializeField] MenuPanel resultPanel;
        [SerializeField] MenuPanel quitPanel;
        [SerializeField] ResultScreen resultScreen;
        [SerializeField] HowToPlay howToPlay;
        [SerializeField] MenuSounds sounds;
        [SerializeField] MusicPlayer music;

        [Tooltip("Real seconds after the scene loads before the title takes a start press (no accidental double-click start).")]
        [SerializeField] float titleInputDelay = 0.25f;
        [SerializeField] float titleMusicFade = 0.6f;

        public enum Screen { None, Title, Pause, Settings, Result, QuitConfirm }

        Game _game;
        MenuInput _input;
        Screen _screen = Screen.None;
        Screen _settingsReturn = Screen.None;
        int _stateFrame = -1;
        float _loadedAt;
        bool _howToChecked;

        public static MenuDirector Instance { get; private set; }
        public Screen Current => _screen;
        public TitleScreen Title => title;
        public MenuPanel PausePanel => pausePanel;
        public SettingsMenu Settings => settings;
        public MenuPanel ResultPanel => resultPanel;
        public MenuPanel QuitPanel => quitPanel;
        public HowToPlay HowToPlay => howToPlay;
        /// <summary>Real seconds from the start press to the Playing state (−1 before a start).</summary>
        public float LastStartSeconds { get; private set; } = -1f;

        void Awake()
        {
            Instance = this;
            _input = new MenuInput();
            _input.Enable();
        }

        void Start()
        {
            _game = Game.Instance;
            _loadedAt = Time.realtimeSinceStartup;
            AudioListener.pause = false;
            if (_game == null) return;

            _game.StateChanged += OnState;

            if (pausePanel != null)
            {
                pausePanel.Chosen += OnPauseChosen;
                if (sounds != null) pausePanel.Moved += sounds.Cursor;
            }
            if (resultPanel != null)
            {
                resultPanel.Chosen += OnResultChosen;
                if (sounds != null) resultPanel.Moved += sounds.Cursor;
            }
            if (quitPanel != null)
            {
                quitPanel.Chosen += OnQuitChosen;
                if (sounds != null) quitPanel.Moved += sounds.Cursor;
            }

            // A retry already started the run in Game.Start.
            if (_game.State == GameState.Ready) ShowTitle();
            else OnState(_game.State);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_game != null)
            {
                _game.StateChanged -= OnState;
            }
            if (pausePanel != null)
            {
                pausePanel.Chosen -= OnPauseChosen;
                if (sounds != null) pausePanel.Moved -= sounds.Cursor;
            }
            if (resultPanel != null)
            {
                resultPanel.Chosen -= OnResultChosen;
                if (sounds != null) resultPanel.Moved -= sounds.Cursor;
            }
            if (quitPanel != null)
            {
                quitPanel.Chosen -= OnQuitChosen;
                if (sounds != null) quitPanel.Moved -= sounds.Cursor;
            }
            _input.Dispose();
            AudioListener.pause = false;
        }

        // ------------------------------------------------------------------ state

        void ShowTitle()
        {
            _screen = Screen.Title;
            int best = FestivalDirector.Instance != null ? FestivalDirector.Instance.HighScores.Best : 0;
            if (title != null) title.Show(music, best);
            if (music != null) music.Play(MusicCue.Title, titleMusicFade);
        }

        void OnState(GameState state)
        {
            _stateFrame = Time.frameCount;
            SetGameAudioPaused(state == GameState.Paused);

            switch (state)
            {
                case GameState.Playing:
                    if (title != null) title.Leave();
                    if (pausePanel != null) pausePanel.Close();
                    if (settings != null && settings.IsOpen) settings.Close();
                    _screen = Screen.None;
                    if (!_howToChecked && howToPlay != null)
                    {
                        _howToChecked = true;
                        howToPlay.ShowIfFirstTime(_game.Input);
                    }
                    break;

                case GameState.Paused:
                    _screen = Screen.Pause;
                    if (pausePanel != null) pausePanel.Open(0);
                    break;

                case GameState.GameOver:
                    _screen = Screen.Result;
                    break;
            }
        }

        void SetGameAudioPaused(bool paused)
        {
            // Effects (guns, robots, festival jingles) pause with the listener; the menu sounds and
            // the music decks ignore that, and the music keeps its beat clock through SetPaused.
            AudioListener.pause = paused;
            if (music != null) music.SetPaused(paused);
        }

        // ------------------------------------------------------------------ input

        void Update()
        {
            _input.Update(Time.unscaledTime);
            if (_game == null) return;
            bool sameFrame = Time.frameCount == _stateFrame; // the press that changed state is used up

            switch (_screen)
            {
                case Screen.Title:
                    UpdateTitle();
                    break;
                case Screen.Pause:
                    if (!sameFrame) UpdatePause();
                    break;
                case Screen.Settings:
                    if (settings != null && settings.HandleInput(_input)) CloseSettings();
                    break;
                case Screen.Result:
                    if (!sameFrame) UpdateResult();
                    break;
                case Screen.QuitConfirm:
                    UpdateQuitConfirm();
                    break;
            }
        }

        void UpdateTitle()
        {
            if (title == null || !title.IsShowing) return;
            if (Time.realtimeSinceStartup - _loadedAt < titleInputDelay) return;

            bool canQuit = AppQuit.Available;
            if ((canQuit && _input.Cancel) || (_input.Click && title.IsOverQuit(_input.MousePosition)))
            {
                OpenQuitConfirm();
                return;
            }
            if ((!canQuit && _input.Cancel) || _input.Other || (_input.Click && title.IsOverSettings(_input.MousePosition)))
            {
                OpenSettings(Screen.Title);
                return;
            }
            bool otherConfirm = _game.Input != null && _game.Input.ConfirmPressed && !_game.Input.ConfirmFromMouse; // RT, Enter, Space, A
            if (_input.Click) StartRun(true);
            else if (_input.Submit || _input.StartButton || otherConfirm) StartRun(false);
        }

        /// <summary>Title → play. The click is the user gesture a browser needs for the pointer lock.</summary>
        public void StartRun(bool fromMouse)
        {
            if (_game == null || _game.State != GameState.Ready) return;
            float t0 = Time.realtimeSinceStartup;
            if (fromMouse) CursorLock.Acquire();
            if (sounds != null) sounds.Select();
            _game.BeginPlay();
            LastStartSeconds = Time.realtimeSinceStartup - t0;
        }

        void UpdatePause()
        {
            if (_input.Cancel || _input.StartButton)
            {
                Resume(false);
                return;
            }
            if (pausePanel != null) pausePanel.HandleInput(_input);
        }

        void OnPauseChosen(MenuRow row) => ChoosePause(row.Id, _input.Click);

        /// <summary>Act on a pause-menu item (also used by tests).</summary>
        public void ChoosePause(string id, bool fromMouse = false)
        {
            if (_game == null || _game.State != GameState.Paused) return;
            switch (id)
            {
                case ResumeId:
                    Resume(fromMouse);
                    break;
                case RetryId:
                    if (sounds != null) sounds.Select();
                    if (fromMouse) CursorLock.Acquire();
                    _game.Restart();
                    break;
                case SettingsId:
                    if (sounds != null) sounds.Select();
                    OpenSettings(Screen.Pause);
                    break;
                case TitleId:
                    if (sounds != null) sounds.Back();
                    _game.ReturnToTitle();
                    break;
            }
        }

        void Resume(bool fromMouse)
        {
            if (sounds != null) sounds.Back();
            if (fromMouse) CursorLock.Acquire();
            _game.Resume();
        }

        public void OpenSettings(Screen returnTo)
        {
            if (settings == null) return;
            _settingsReturn = returnTo;
            _screen = Screen.Settings;
            _input.ResetRepeat();
            if (returnTo == Screen.Pause && pausePanel != null) pausePanel.Close();
            if (returnTo == Screen.Title && title != null) title.SetDimmed(true);
            if (returnTo == Screen.Title && sounds != null) sounds.Select();
            settings.Open();
        }

        public void CloseSettings()
        {
            if (settings != null) settings.Close();
            _screen = _settingsReturn;
            _input.ResetRepeat();
            _stateFrame = Time.frameCount; // the Esc that closed settings must not also resume
            if (_screen == Screen.Title && title != null) title.SetDimmed(false);
            if (_screen == Screen.Pause && pausePanel != null) pausePanel.Open(pausePanel.IndexOf(SettingsId));
        }

        // ------------------------------------------------------------------ quit (desktop players)

        /// <summary>Title → "ゲームを終了しますか？" with "やめる" selected (no quitting by a double press).</summary>
        public void OpenQuitConfirm()
        {
            if (quitPanel == null || !AppQuit.Available || _screen != Screen.Title) return;
            _screen = Screen.QuitConfirm;
            _input.ResetRepeat();
            if (title != null) title.SetDimmed(true);
            if (sounds != null) sounds.Select();
            quitPanel.Open(Mathf.Max(0, quitPanel.IndexOf(StayId)));
        }

        void CloseQuitConfirm()
        {
            if (sounds != null) sounds.Back();
            quitPanel.Close();
            _screen = Screen.Title;
            _input.ResetRepeat();
            if (title != null) title.SetDimmed(false);
        }

        void UpdateQuitConfirm()
        {
            if (_input.Cancel)
            {
                CloseQuitConfirm();
                return;
            }
            quitPanel.HandleInput(_input);
        }

        void OnQuitChosen(MenuRow row) => ChooseQuit(row.Id);

        /// <summary>Act on the quit question (also used by tests).</summary>
        public void ChooseQuit(string id)
        {
            if (_screen != Screen.QuitConfirm) return;
            if (id == QuitId) AppQuit.Quit();
            else if (id == StayId) CloseQuitConfirm();
        }

        void UpdateResult()
        {
            bool ready = _game.CanRestart && (resultScreen == null || resultScreen.VisibleFor >= 0f);
            if (!ready) return;
            if (resultPanel != null && !resultPanel.IsOpen) resultPanel.Open(0);

            if (_input.Cancel)
            {
                ChooseResult(TitleId);
                return;
            }
            Keyboard kb = Keyboard.current;
            if (_input.StartButton || (kb != null && kb.rKey.wasPressedThisFrame))
            {
                ChooseResult(AgainId);
                return;
            }
            // A click that misses both buttons still means "again" (the M1 one-click retry).
            if (_input.Click && (resultPanel == null || resultPanel.RowAt(_input.MousePosition) < 0))
            {
                ChooseResult(AgainId, true);
                return;
            }
            if (resultPanel != null) resultPanel.HandleInput(_input);
        }

        void OnResultChosen(MenuRow row) => ChooseResult(row.Id, _input.Click);

        /// <summary>Act on a result-screen item (also used by tests).</summary>
        public void ChooseResult(string id, bool fromMouse = false)
        {
            if (_game == null || !_game.CanRestart) return;
            if (id == AgainId)
            {
                if (sounds != null) sounds.Select();
                if (fromMouse) CursorLock.Acquire(); // the click is the user gesture WebGL needs
                _game.Restart();
            }
            else if (id == TitleId)
            {
                if (sounds != null) sounds.Back();
                _game.ReturnToTitle();
            }
        }
    }
}
