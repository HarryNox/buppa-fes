using System.Collections;
using BuppaFes.Combat;
using BuppaFes.Core;
using BuppaFes.Festival;
using BuppaFes.Music;
using BuppaFes.Scoring;
using BuppaFes.UI.Menus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BuppaFes.Tests
{
    /// <summary>
    /// The way in and out of a run against the real Game scene: title → play, every pause-menu
    /// item, the settings screen (applied, saved, still there after a reload), the result screen's
    /// buttons, the first-run controls card, quitting from the title (desktop only), and that nothing
    /// fires or moves while a menu is up.
    /// </summary>
    public class MenuTests
    {
        sealed class ScoreMemory : IScoreStorage
        {
            readonly System.Collections.Generic.Dictionary<string, int> _v = new System.Collections.Generic.Dictionary<string, int>();
            public bool HasKey(string key) => _v.ContainsKey(key);
            public int GetInt(string key, int fallback) => _v.TryGetValue(key, out int v) ? v : fallback;
            public void SetInt(string key, int value) => _v[key] = value;
            public void Save() { }
        }

        MemorySettingsStorage _settingsDisk;
        Game _game;
        MenuDirector _menus;
        InputSettings.EditorInputBehaviorInPlayMode _inputBehavior;
        InputSettings.BackgroundBehavior _background;
        Gamepad _pad;
        Keyboard _keyboard;
        int _quits;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            _settingsDisk = new MemorySettingsStorage();
            SettingsApplier.StorageOverride = _settingsDisk;
            SettingsApplier.ResetSession();
            FestivalDirector.StorageOverride = new ScoreMemory();
            _quits = 0;
            AppQuit.QuitOverride = () => _quits++;
            yield return Load();
        }

        IEnumerator Load()
        {
            SceneManager.LoadScene("Game");
            yield return null;
            yield return null;
            Bind();
        }

        void Bind()
        {
            _game = Game.Instance;
            _menus = MenuDirector.Instance;
            Assert.IsNotNull(_game);
            Assert.IsNotNull(_menus, "the Game scene must contain the menus");
        }

        [TearDown]
        public void TearDown()
        {
            if (_pad != null)
            {
                InputSystem.RemoveDevice(_pad);
                InputSystem.RemoveDevice(_keyboard);
                _pad = null;
                _keyboard = null;
                InputSettings st = InputSystem.settings;
                st.editorInputBehaviorInPlayMode = _inputBehavior;
                st.backgroundBehavior = _background;
            }
            Time.timeScale = 1f;
            AudioListener.pause = false;
            SettingsApplier.StorageOverride = null;
            SettingsApplier.ResetSession();
            FestivalDirector.StorageOverride = null;
            AppQuit.QuitOverride = null;
            AppQuit.AvailableOverride = null;
        }

        static IEnumerator WaitFor(System.Func<bool> condition, float realSeconds)
        {
            float end = Time.realtimeSinceStartup + realSeconds;
            while (!condition() && Time.realtimeSinceStartup < end) yield return null;
        }

        /// <summary>Wait for a scene reload (retry / title) and rebind.</summary>
        IEnumerator WaitForReload()
        {
            Game old = _game;
            yield return WaitFor(() => Game.Instance != null && Game.Instance != old && MenuDirector.Instance != null, 5f);
            yield return null;
            Bind();
        }

        IEnumerator StartAndPause()
        {
            _menus.StartRun(false);
            yield return null;
            _game.Pause();
            yield return null;
            Assert.AreEqual(GameState.Paused, _game.State);
            Assert.AreEqual(MenuDirector.Screen.Pause, _menus.Current);
        }

        // ------------------------------------------------------------------ title

        [UnityTest]
        public IEnumerator TheGameOpensOnTheTitleWithItsMusic()
        {
            Assert.AreEqual(GameState.Ready, _game.State);
            Assert.AreEqual(MenuDirector.Screen.Title, _menus.Current);
            Assert.IsTrue(_menus.Title.IsShowing);
            MusicPlayer music = Object.FindAnyObjectByType<MusicPlayer>();
            Assert.AreEqual(MusicCue.Title, music.Current);
            Assert.IsFalse(_game.Hud.GetComponent<Canvas>().enabled, "HUD hidden behind the title");
            yield return null;
        }

        [UnityTest]
        public IEnumerator StartingFromTheTitleIsImmediateAndSwitchesToBattleMusic()
        {
            yield return new WaitForSecondsRealtime(0.3f); // past the double-click guard
            float t0 = Time.realtimeSinceStartup;
            _menus.StartRun(false);
            Assert.AreEqual(GameState.Playing, _game.State, "the run starts on the press itself");
            Assert.Less(Time.realtimeSinceStartup - t0, 0.2f);
            Assert.GreaterOrEqual(_menus.LastStartSeconds, 0f);

            MusicPlayer music = Object.FindAnyObjectByType<MusicPlayer>();
            Assert.AreEqual(MusicCue.Battle, music.Current);
            Assert.IsTrue(_game.Hud.GetComponent<Canvas>().enabled);

            // The camera is in the player's eyes from the start press (shots come from it).
            Transform cam = Camera.main.transform;
            Assert.Less(cam.localPosition.magnitude, 1e-3f);
            Assert.Less(Quaternion.Angle(cam.localRotation, Quaternion.identity), 0.01f);
            yield return null;
            Assert.Less(cam.localPosition.magnitude, 1e-3f);
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.IsFalse(_menus.Title.IsShowing || _menus.Title.IsLeaving, "the logo has faded out");
        }

        // ------------------------------------------------------------------ pause menu

        [UnityTest]
        public IEnumerator PauseStopsTimeMusicAndEffects()
        {
            yield return StartAndPause();
            MusicPlayer music = Object.FindAnyObjectByType<MusicPlayer>();
            Assert.AreEqual(0f, Time.timeScale);
            Assert.IsTrue(AudioListener.pause, "effects are paused");
            Assert.IsTrue(music.IsPaused, "the music is paused, not just quieter");

            float playTime = _game.PlayTime;
            long musicPos = music.PositionSamples;
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.AreEqual(playTime, _game.PlayTime, "game time stands still");
            Assert.AreEqual(musicPos, music.PositionSamples, "the music clock stands still");

            _menus.ChoosePause(MenuDirector.ResumeId);
            yield return null;
            Assert.AreEqual(GameState.Playing, _game.State);
            Assert.IsFalse(AudioListener.pause);
            Assert.IsFalse(music.IsPaused);
            Assert.AreEqual(1f, Time.timeScale, 0.001f);
        }

        [UnityTest]
        public IEnumerator PauseMenuRetryStartsAFreshRun()
        {
            yield return StartAndPause();
            _menus.ChoosePause(MenuDirector.RetryId);
            yield return WaitForReload();
            Assert.AreEqual(GameState.Playing, _game.State, "retry skips the title");
            Assert.AreEqual(MenuDirector.Screen.None, _menus.Current);
            Assert.IsFalse(AudioListener.pause);
        }

        [UnityTest]
        public IEnumerator PauseMenuSettingsOpensAndComesBackToThePause()
        {
            yield return StartAndPause();
            _menus.ChoosePause(MenuDirector.SettingsId);
            yield return null;
            Assert.AreEqual(MenuDirector.Screen.Settings, _menus.Current);
            Assert.IsTrue(_menus.Settings.IsOpen);
            Assert.IsFalse(_menus.PausePanel.IsOpen);

            _menus.CloseSettings();
            yield return null;
            Assert.AreEqual(MenuDirector.Screen.Pause, _menus.Current);
            Assert.AreEqual(GameState.Paused, _game.State, "backing out of settings doesn't resume");
            Assert.AreEqual(MenuDirector.SettingsId, _menus.PausePanel.SelectedRow.Id);
        }

        [UnityTest]
        public IEnumerator PauseMenuTitleGoesBackToTheTitle()
        {
            yield return StartAndPause();
            _menus.ChoosePause(MenuDirector.TitleId);
            yield return WaitForReload();
            Assert.AreEqual(GameState.Ready, _game.State);
            Assert.AreEqual(MenuDirector.Screen.Title, _menus.Current);
            Assert.IsFalse(AudioListener.pause);
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest]
        public IEnumerator KeysDriveThePauseMenu()
        {
            UseInjectedInput();
            yield return StartAndPause();
            yield return null;

            yield return Press(Key.DownArrow);
            Assert.AreEqual(MenuDirector.RetryId, _menus.PausePanel.SelectedRow.Id);
            yield return Press(Key.DownArrow);
            yield return Press(Key.Enter);
            Assert.AreEqual(MenuDirector.Screen.Settings, _menus.Current, "Enter on 設定");
            yield return Press(Key.Escape);
            Assert.AreEqual(MenuDirector.Screen.Pause, _menus.Current, "Esc leaves settings");
            Assert.AreEqual(GameState.Paused, _game.State);
            yield return Press(Key.Escape);
            Assert.AreEqual(GameState.Playing, _game.State, "Esc resumes");
        }

        // ------------------------------------------------------------------ quitting

        [UnityTest]
        public IEnumerator EscOnTheTitleAsksBeforeQuitting()
        {
            UseInjectedInput();
            yield return new WaitForSecondsRealtime(0.3f); // past the double-click guard
            Assert.IsTrue(_menus.Title.HasQuitButton, "the desktop title shows ゲーム終了");

            yield return Press(Key.Escape);
            Assert.AreEqual(MenuDirector.Screen.QuitConfirm, _menus.Current);
            Assert.AreEqual(MenuDirector.StayId, _menus.QuitPanel.SelectedRow.Id, "やめる is selected first");
            yield return Press(Key.Enter);
            Assert.AreEqual(MenuDirector.Screen.Title, _menus.Current, "やめる goes back to the title");
            Assert.AreEqual(GameState.Ready, _game.State, "and doesn't start a run");
            Assert.AreEqual(0, _quits);

            yield return Press(Key.Escape);
            yield return Press(Key.Escape);
            Assert.AreEqual(MenuDirector.Screen.Title, _menus.Current, "Esc backs out of the question");
            Assert.AreEqual(0, _quits);

            yield return Press(Key.Tab);
            Assert.AreEqual(MenuDirector.Screen.Settings, _menus.Current, "Tab still opens settings");
            yield return Press(Key.Escape);
            Assert.AreEqual(MenuDirector.Screen.Title, _menus.Current);

            yield return Press(Key.Escape);
            yield return Press(Key.UpArrow);
            Assert.AreEqual(MenuDirector.QuitId, _menus.QuitPanel.SelectedRow.Id);
            yield return Press(Key.Enter);
            Assert.AreEqual(1, _quits, "終了する quits");
        }

        [UnityTest]
        public IEnumerator AGamepadGoesFromPlayThroughPauseAndTitleToQuit()
        {
            UseInjectedInput();
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Press(GamepadButton.South);
            Assert.AreEqual(GameState.Playing, _game.State, "A starts");

            yield return Press(GamepadButton.Start);
            Assert.AreEqual(GameState.Paused, _game.State, "Start pauses");
            for (int i = 0; i < 3; i++) yield return Press(GamepadButton.DpadDown);
            Assert.AreEqual(MenuDirector.TitleId, _menus.PausePanel.SelectedRow.Id);
            yield return Press(GamepadButton.South);
            yield return WaitForReload();
            Assert.AreEqual(MenuDirector.Screen.Title, _menus.Current, "タイトルへ");

            yield return new WaitForSecondsRealtime(0.3f);
            yield return Press(GamepadButton.East);
            Assert.AreEqual(MenuDirector.Screen.QuitConfirm, _menus.Current, "B asks whether to quit");
            yield return Press(GamepadButton.DpadUp);
            Assert.AreEqual(MenuDirector.QuitId, _menus.QuitPanel.SelectedRow.Id);
            yield return Press(GamepadButton.South);
            Assert.AreEqual(1, _quits);
        }

        [UnityTest]
        public IEnumerator TheBrowserBuildHasNoQuitAndEscOpensSettings()
        {
            AppQuit.AvailableOverride = false;
            yield return Load();
            UseInjectedInput();
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.IsFalse(_menus.Title.HasQuitButton);

            _menus.OpenQuitConfirm();
            Assert.AreEqual(MenuDirector.Screen.Title, _menus.Current, "no quit question in the browser");
            yield return Press(Key.Escape);
            Assert.AreEqual(MenuDirector.Screen.Settings, _menus.Current, "Esc opens settings as in 1.0.0");
            yield return Press(Key.Escape);
            yield return Press(GamepadButton.East);
            Assert.AreEqual(MenuDirector.Screen.Settings, _menus.Current, "so does B");
            AppQuit.Quit();
            Assert.AreEqual(0, _quits);
        }

        // ------------------------------------------------------------------ no firing in menus

        [UnityTest]
        public IEnumerator HoldingTheTriggerInTheSettingsFiresNothing()
        {
            UseInjectedInput();
            yield return StartAndPause();
            _menus.ChoosePause(MenuDirector.SettingsId);
            yield return null;

            WeaponArsenal arsenal = Object.FindAnyObjectByType<WeaponArsenal>();
            Weapon gun = arsenal.CurrentWeapon;
            int shots = gun.ShotsFired;
            InputSystem.QueueStateEvent(_pad, new GamepadState { rightTrigger = 1f });
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.AreEqual(shots, gun.ShotsFired, "no shot while the settings are open");
            Assert.IsFalse(gun.TriggerHeld);

            // Back out and resume with the trigger still held: it must be released first.
            _menus.CloseSettings();
            yield return null;
            _menus.ChoosePause(MenuDirector.ResumeId);
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.AreEqual(shots, gun.ShotsFired, "the press that resumed doesn't shoot");

            InputSystem.QueueStateEvent(_pad, new GamepadState());
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_pad, new GamepadState { rightTrigger = 1f });
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.Greater(gun.ShotsFired, shots, "a fresh press fires again");
            InputSystem.QueueStateEvent(_pad, new GamepadState());
        }

        // ------------------------------------------------------------------ settings

        [UnityTest]
        public IEnumerator SettingsApplyToTheGame()
        {
            GameSettings s = SettingsApplier.Settings;
            s.MouseSensitivity = 2f;
            s.StickSensitivity = 0.5f;
            s.SetInvertY(true);
            s.MasterVolume = 0.5f;
            s.MusicVolume = 0.4f;
            s.SfxVolume = 0.6f;
            s.Shake = 0.3f;
            s.SetShowFps(true);
            s.SetQuality(GraphicsQuality.Low);
            yield return null;

            Assert.AreEqual(2f, _game.PlayerController.MouseSensitivityScale, 1e-5f);
            Assert.AreEqual(0.5f, _game.PlayerController.StickSensitivityScale, 1e-5f);
            Assert.IsTrue(_game.PlayerController.InvertY);
            Assert.AreEqual(0.3f, AudioListener.volume, 1e-4f, "effects = master × effects");
            Assert.AreEqual(0.2f, Object.FindAnyObjectByType<MusicPlayer>().SettingsVolume, 1e-4f, "music = master × BGM");
            Assert.AreEqual(0.3f, _game.Shake.Intensity, 1e-5f);
            Assert.IsTrue(_game.Hud.ShowFps);

            // 揺れ 0% also keeps the recoil kick (guns, the bomb's launch) from moving the view.
            s.Shake = 0f;
            yield return null;
            _game.Shake.Kick(3f);
            yield return null;
            yield return null;
            Assert.AreEqual(0f, _game.Shake.KickAngle, 1e-5f, "no kick at 0% shake");
            s.Shake = 1f;
            yield return null;
            _game.Shake.Kick(3f);
            yield return null;
            yield return null;
            Assert.Greater(_game.Shake.KickAngle, 0.1f, "the kick is back at 100%");
            s.Shake = 0.3f;

            QualityPreset low = QualityPresets.For(GraphicsQuality.Low, Screen.width, Screen.height);
            Assert.AreEqual(1, SettingsApplier.ActiveMsaa);
            Assert.AreEqual(0, QualitySettings.antiAliasing, "the back buffer follows (0 = off)");
            Assert.AreEqual(low.RenderScale, SettingsApplier.ActiveRenderScale, 1e-4f);

            // 中 is the one that went black on macOS: 2x MSAA into a back buffer still at 4x.
            s.SetQuality(GraphicsQuality.Medium);
            yield return null;
            Assert.AreEqual(2, SettingsApplier.ActiveMsaa);
            Assert.AreEqual(2, QualitySettings.antiAliasing, "the back buffer follows the camera's MSAA");

            s.SetQuality(GraphicsQuality.High);
            yield return null;
            Assert.AreEqual(4, SettingsApplier.ActiveMsaa);
            Assert.AreEqual(4, QualitySettings.antiAliasing);
            Assert.AreEqual(1f, SettingsApplier.ActiveRenderScale, 1e-4f);
        }

        [UnityTest]
        public IEnumerator SettingsAreSavedAndSurviveAReloadAndANewSession()
        {
            _menus.OpenSettings(MenuDirector.Screen.Title);
            yield return null;
            GameSettings s = SettingsApplier.Settings;
            s.MouseSensitivity = 1.7f;
            s.SfxVolume = 0.4f;
            s.SetQuality(GraphicsQuality.Low);
            s.SetInvertY(true);
            _menus.CloseSettings(); // closing saves
            yield return null;
            Assert.AreEqual(1.7f, _settingsDisk.GetFloat(GameSettings.MouseSensitivityKey, -1f), 1e-5f);
            Assert.AreEqual((int)GraphicsQuality.Low, _settingsDisk.GetInt(GameSettings.QualityKey, -1));
            Assert.Greater(_settingsDisk.SaveCount, 0, "flushed (WebGL: IndexedDB)");

            // Scene reload (retry / title): same session, still applied.
            _game.ReturnToTitle();
            yield return WaitForReload();
            Assert.AreEqual(1.7f, _game.PlayerController.MouseSensitivityScale, 1e-5f);
            Assert.IsTrue(_game.PlayerController.InvertY);

            // New session (game restarted / page reloaded): read back from storage.
            SettingsApplier.ResetSession();
            _game.ReturnToTitle();
            yield return WaitForReload();
            Assert.AreEqual(1.7f, SettingsApplier.Settings.MouseSensitivity, 1e-5f);
            Assert.AreEqual(0.4f, SettingsApplier.Settings.SfxVolume, 1e-5f);
            Assert.AreEqual(GraphicsQuality.Low, SettingsApplier.Settings.Quality);
            Assert.AreEqual(1.7f, _game.PlayerController.MouseSensitivityScale, 1e-5f);
            Assert.AreEqual(0.4f, AudioListener.volume, 1e-4f);
        }

        [UnityTest]
        public IEnumerator SettingsRowsStepAndClamp()
        {
            _menus.OpenSettings(MenuDirector.Screen.Title);
            yield return null;
            UseInjectedInput();
            MenuPanel panel = _menus.Settings.Panel;
            panel.Select(panel.IndexOf(SettingsMenu.QualityId), true);
            SettingsApplier.Settings.SetQuality(GraphicsQuality.Medium);

            yield return Press(Key.RightArrow);
            Assert.AreEqual(GraphicsQuality.High, SettingsApplier.Settings.Quality);
            yield return Press(Key.RightArrow);
            Assert.AreEqual(GraphicsQuality.High, SettingsApplier.Settings.Quality, "→ stops at high (no wrap)");

            panel.Select(panel.IndexOf(SettingsMenu.MasterId), true);
            yield return Press(Key.LeftArrow);
            Assert.AreEqual(0.9f, SettingsApplier.Settings.MasterVolume, 1e-5f);
            Assert.AreEqual("90%", panel.Find(SettingsMenu.MasterId).Value.text);

            panel.Select(panel.IndexOf(SettingsMenu.ResetId), true);
            yield return Press(Key.Enter);
            Assert.AreEqual(1f, SettingsApplier.Settings.MasterVolume);
        }

        // ------------------------------------------------------------------ result screen

        IEnumerator Die()
        {
            _menus.StartRun(false);
            yield return null;
            _game.Waves.Stop();
            _game.PlayerHealth.Health.TakeDamage(10000f);
            yield return WaitFor(() => _game.CanRestart && _menus.ResultPanel.IsOpen, 6f);
            Assert.AreEqual(GameState.GameOver, _game.State);
            Assert.IsTrue(_menus.ResultPanel.IsOpen, "the result buttons come up");
            Assert.AreEqual(MenuDirector.AgainId, _menus.ResultPanel.SelectedRow.Id, "もう一度 is the default");
        }

        [UnityTest]
        public IEnumerator ResultAgainStartsANewRunAtOnce()
        {
            yield return Die();
            _menus.ChooseResult(MenuDirector.AgainId);
            yield return WaitForReload();
            Assert.AreEqual(GameState.Playing, _game.State);
            Assert.Less(Game.LastRetrySeconds, 2f);
        }

        [UnityTest]
        public IEnumerator ResultTitleGoesBackToTheTitle()
        {
            yield return Die();
            _menus.ChooseResult(MenuDirector.TitleId);
            yield return WaitForReload();
            Assert.AreEqual(GameState.Ready, _game.State);
            Assert.AreEqual(MenuDirector.Screen.Title, _menus.Current);
        }

        [UnityTest]
        public IEnumerator EscOnTheResultGoesToTheTitle()
        {
            yield return Die();
            UseInjectedInput();
            yield return Press(Key.Escape);
            yield return WaitForReload();
            Assert.AreEqual(GameState.Ready, _game.State);
        }

        [UnityTest]
        public IEnumerator EscDuringTheGameOverSlowMotionDoesNothing()
        {
            _menus.StartRun(false);
            yield return null;
            UseInjectedInput();
            _game.Waves.Stop();
            _game.PlayerHealth.Health.TakeDamage(10000f);
            yield return null;
            Assert.IsFalse(_game.CanRestart);
            Game before = _game;
            yield return Press(Key.Escape);
            yield return null;
            Assert.AreSame(before, Game.Instance, "no reload before the result screen is ready");
            Assert.AreEqual(GameState.GameOver, _game.State);
        }

        // ------------------------------------------------------------------ first-run card

        [UnityTest]
        public IEnumerator TheControlsCardShowsOnTheFirstRunOnly()
        {
            Assert.IsFalse(HowToPlay.Seen);
            _menus.StartRun(false);
            yield return null;
            Assert.IsTrue(_menus.HowToPlay.IsShowing);
            Assert.IsTrue(HowToPlay.Seen);
            Assert.AreEqual(GameState.Playing, _game.State, "the card never stops play");

            _game.ReturnToTitle();
            yield return WaitForReload();
            _menus.StartRun(false);
            yield return null;
            Assert.IsFalse(_menus.HowToPlay.IsShowing);
        }

        // ------------------------------------------------------------------ helpers

        void UseInjectedInput()
        {
            if (_pad != null) return;
            InputSettings st = InputSystem.settings;
            _inputBehavior = st.editorInputBehaviorInPlayMode;
            _background = st.backgroundBehavior;
            st.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            st.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            // Devices of their own, added after the settings change: the editor's keyboard was disabled
            // when play mode started without focus (batch mode, an unfocused Editor), and switching to
            // IgnoreFocus afterwards doesn't enable it again, so events queued on it would be dropped.
            _pad = InputSystem.AddDevice<Gamepad>();
            _keyboard = InputSystem.AddDevice<Keyboard>();
        }

        IEnumerator Press(Key key)
        {
            Assert.IsNotNull(_keyboard, "call UseInjectedInput() first");
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            yield return null;
        }

        IEnumerator Press(GamepadButton button)
        {
            Assert.IsNotNull(_pad, "call UseInjectedInput() first");
            InputSystem.QueueStateEvent(_pad, new GamepadState().WithButton(button));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_pad, new GamepadState());
            yield return null;
            yield return null;
        }
    }
}
