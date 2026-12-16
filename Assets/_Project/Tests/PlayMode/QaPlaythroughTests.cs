using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BuppaFes.Combat;
using BuppaFes.Core;
using BuppaFes.Enemies;
using BuppaFes.Festival;
using BuppaFes.Music;
using BuppaFes.Player;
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
    /// Release QA, not a regular test: plays the whole game through injected gamepad and keyboard
    /// input only (title, aiming with the right stick, moving with the left, the trigger, the bomb on
    /// LT, pause on Start / Esc, the menus, retry) and records every warning and error the console
    /// sees, with screenshots of the moments that matter.
    /// <list type="number">
    /// <item>Run 1 (pad): A on the title, a full run to the boss and past it with a pause during the
    /// boss fight, the bomb, fever and all five weapons; dies on its own; A on the result retries.</item>
    /// <item>Run 2 (pad + keys): Esc pauses and resumes during fever and during the bomb show; then
    /// dies while the bomb show is still running; Esc on the result goes to the title.</item>
    /// <item>Run 3 (keys): Enter on the title; Esc during a hit-stop, then the pause menu's もう一度.</item>
    /// <item>Run 4 (pad): the fresh run plays on until it dies; the result menu's タイトルへ.</item>
    /// </list>
    /// The report goes to Logs/qa.txt. Screenshots (docs/screenshots/qa_*.png) need the editor's
    /// AspectCapture, so they are only taken when it is there.
    /// Run with: unity command test run --mode playmode --include-explicit true --filter QaPlaythrough
    /// </summary>
    [Explicit, Category("QA")]
    public class QaPlaythroughTests
    {
        const float RunCap = 720f;        // game seconds before a run is ended on purpose
        const float ViewHalfAngle = 50f;  // what the bot notices, as in DifficultyBotTests
        const float HearRadius = 5f;

        sealed class ScoreMemory : IScoreStorage
        {
            readonly Dictionary<string, int> _v = new Dictionary<string, int>();
            public bool HasKey(string key) => _v.ContainsKey(key);
            public int GetInt(string key, int fallback) => _v.TryGetValue(key, out int v) ? v : fallback;
            public void SetInt(string key, int value) => _v[key] = value;
            public void Save() { }
        }

        Gamepad _pad;
        Keyboard _keyboard;
        InputSettings.EditorInputBehaviorInPlayMode _inputBehavior;
        InputSettings.BackgroundBehavior _background;
        int _oldFrameRate, _oldVSync;
        readonly List<string> _problems = new List<string>();
        int _warnings, _errors;
        readonly StringBuilder _report = new StringBuilder();
        string _shotPrefix = "";

        Game _game;
        MenuDirector _menus;
        FestivalDirector _festival;
        WeaponArsenal _arsenal;
        WeaponCrateSystem _crates;
        FpsController _controller;
        Transform _pivot;

        // Per-run tallies.
        int _bossesMet, _bossesKilled, _bombs, _crateCount, _jumps;
        readonly HashSet<WeaponKind> _weaponsFired = new HashSet<WeaponKind>();
        readonly HashSet<WeaponKind> _weaponsGiven = new HashSet<WeaponKind>();
        float _clock;
        Vector3 _strafe = Vector3.right;
        float _strafeTimer;
        GamepadState _padState;

        [SetUp]
        public void SetUp()
        {
            _oldFrameRate = Application.targetFrameRate;
            _oldVSync = QualitySettings.vSyncCount;
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            SettingsApplier.StorageOverride = new MemorySettingsStorage();
            SettingsApplier.ResetSession();
            FestivalDirector.StorageOverride = new ScoreMemory();

            InputSettings st = InputSystem.settings;
            _inputBehavior = st.editorInputBehaviorInPlayMode;
            _background = st.backgroundBehavior;
            st.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            st.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _pad = InputSystem.AddDevice<Gamepad>();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            Application.logMessageReceived += OnLog;
        }

        [TearDown]
        public void TearDown()
        {
            Application.logMessageReceived -= OnLog;
            InputSystem.RemoveDevice(_pad);
            InputSystem.RemoveDevice(_keyboard);
            InputSettings st = InputSystem.settings;
            st.editorInputBehaviorInPlayMode = _inputBehavior;
            st.backgroundBehavior = _background;
            Application.targetFrameRate = _oldFrameRate;
            QualitySettings.vSyncCount = _oldVSync;
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            SettingsApplier.StorageOverride = null;
            SettingsApplier.ResetSession();
            FestivalDirector.StorageOverride = null;
        }

        void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Log) return;
            if (type == LogType.Warning) _warnings++;
            else _errors++;
            if (_problems.Count < 40) _problems.Add($"[{type}] t={_clock:0.0}s {message}\n{stack}");
        }

        [UnityTest]
        [Timeout(3600000)]
        public IEnumerator PlayTheGameThroughLikeAPlayer()
        {
            _report.AppendLine($"# QA playthrough  {System.DateTime.Now:yyyy-MM-dd HH:mm}");
            SceneManager.LoadScene("Game");
            yield return null;
            yield return null;
            Bind();
            Random.InitState(4242);

            // ---------------- run 1: the title, then everything the game has, all with the pad
            _shotPrefix = "qa_run1";
            Assert.AreEqual(MenuDirector.Screen.Title, _menus.Current);
            yield return Shot("title");
            yield return TapPad(GamepadButton.South);
            yield return WaitFor(() => _game.State == GameState.Playing, 3f);
            Assert.AreEqual(GameState.Playing, _game.State, "A on the title starts");
            Time.captureDeltaTime = 1f / 60f;

            bool pausedInBossFight = false, shotFever = false, shotBomb = false, shotBoss = false;
            while (_game.State == GameState.Playing)
            {
                bool bossUp = _festival.BossesUp > 0;
                if (bossUp && !shotBoss && _clock > 5f)
                {
                    shotBoss = true;
                    yield return Shot("boss");
                }
                if (bossUp && !pausedInBossFight && _bossesMet > 0 && Time.frameCount % 120 == 0)
                {
                    pausedInBossFight = true;
                    yield return PauseAndResume(GamepadButton.Start, "boss_pause");
                }
                if (_festival.Meter.IsFever && !shotFever)
                {
                    shotFever = true;
                    yield return WaitFor(() => false, 0.4f); // past the headline's pop-in
                    yield return Shot("fever");
                }
                if (_festival.Bomb.IsActive && !shotBomb && _festival.Bomb.State == MatsuriBomb.Phase.Sweeping)
                {
                    shotBomb = true;
                    yield return Shot("bomb");
                }
                // Crates hand weapons out at random; once the first boss is down, hand over what
                // the run has not had yet so this run sees all five.
                if (_bossesKilled > 0 && _arsenal.Current == WeaponKind.MachineGun)
                    foreach (WeaponKind k in System.Enum.GetValues(typeof(WeaponKind)))
                        if (!_weaponsFired.Contains(k) && k != WeaponKind.MachineGun)
                        {
                            _arsenal.Give(k);
                            _weaponsGiven.Add(k);
                            break;
                        }
                bool wantsBomb = _festival.Meter.Gauge01 >= 1f && !_festival.Bomb.IsActive &&
                                 (bossUp || _game.PlayerHealth.Current < 50f || BombStrike.CountTargets(_game.Enemies) >= 40);
                if (_clock > RunCap) _game.PlayerHealth.Health.TakeDamage(10000f);
                yield return PlayFrame(wantsBomb);
            }
            yield return EndOfRun("run 1 (pad: boss, fever, bomb, five weapons)");
            Assert.Greater(_bossesKilled, 0, "run 1 beats a boss");
            yield return WaitFor(() => _game.CanRestart && _menus.ResultPanel.IsOpen, 8f);
            yield return WaitFor(() => false, 2.5f); // the numbers count up
            yield return Shot("result");
            Game old = _game;
            yield return TapPad(GamepadButton.South); // もう一度 is the default
            yield return WaitForReload(old);
            Assert.AreEqual(GameState.Playing, _game.State, "A on the result retries");
            _report.AppendLine($"  retry: {Game.LastRetrySeconds:0.00} s from the button to play");

            // ---------------- run 2: pause in fever and in the bomb show, then die mid-show
            _shotPrefix = "qa_run2";
            Time.captureDeltaTime = 1f / 60f;
            bool pausedInFever = false, pausedInBomb = false, diedInBomb = false;
            while (_game.State == GameState.Playing)
            {
                if (_festival.Meter.IsFever && !pausedInFever)
                {
                    pausedInFever = true;
                    yield return PauseAndResumeWithEsc("fever_pause");
                }
                if (_festival.Bomb.IsActive && _festival.Bomb.State == MatsuriBomb.Phase.Sweeping)
                {
                    if (!pausedInBomb)
                    {
                        pausedInBomb = true;
                        yield return PauseAndResumeWithEsc("bomb_pause");
                        Assert.Less(_festival.Music.DuckTarget, 1f, "the bomb's duck comes back after the pause");
                    }
                    else if (!diedInBomb)
                    {
                        diedInBomb = true;
                        _game.PlayerHealth.Health.TakeDamage(10000f); // the run ends in the middle of the show
                    }
                }
                // Make the gauge fill sooner so this run gets to its bomb (play speed only).
                bool wantsBomb = _festival.Meter.Gauge01 >= 1f && !_festival.Bomb.IsActive && pausedInFever;
                if (_clock > RunCap) _game.PlayerHealth.Health.TakeDamage(10000f);
                yield return PlayFrame(wantsBomb);
            }
            yield return EndOfRun("run 2 (pause in fever and in the bomb show, death during the show)");
            yield return WaitFor(() => _game.CanRestart && _menus.ResultPanel.IsOpen && !_festival.Bomb.IsActive, 10f);
            if (diedInBomb)
            {
                Assert.IsFalse(_festival.Meter.IsFever, "no fever after the run");
                Assert.AreEqual(1f, _festival.Music.DuckTarget, "no duck left on the result music");
                Assert.AreEqual(MusicCue.Result, _festival.Music.Current);
                yield return WaitFor(() => false, 2.5f);
                yield return Shot("result_after_bomb");
            }
            _report.AppendLine($"  paused in fever {pausedInFever}, paused in the bomb show {pausedInBomb}, died during the show {diedInBomb}");
            old = _game;
            yield return TapKey(Key.Escape);
            yield return WaitForReload(old);
            Assert.AreEqual(MenuDirector.Screen.Title, _menus.Current, "Esc on the result goes to the title");

            // ---------------- run 3: keys only; Esc during a hit-stop, then もう一度 from the pause menu
            _shotPrefix = "qa_run3";
            // The title ignores input for a moment after it loads (a held button must not skip it).
            yield return WaitFor(() => false, 1.2f);
            yield return TapKey(Key.Enter);
            yield return WaitFor(() => _game.State == GameState.Playing, 3f);
            Assert.AreEqual(GameState.Playing, _game.State, "Enter on the title starts");
            Time.captureDeltaTime = 1f / 60f;
            bool pausedInHitStop = false;
            while (_game.State == GameState.Playing && !pausedInHitStop && _clock < RunCap)
            {
                if (_game.HitStop != null && _game.HitStop.Timer.IsActive && _clock > 10f)
                {
                    pausedInHitStop = true;
                    yield return TapKey(Key.Escape);
                    Assert.AreEqual(GameState.Paused, _game.State, "Esc pauses during a hit-stop");
                    Assert.AreEqual(0f, Time.timeScale);
                    yield return WaitFor(() => false, 0.6f);
                    yield return Shot("hitstop_pause");
                    for (int i = 0; i < 4 && _menus.PausePanel.SelectedRow.Id != MenuDirector.RetryId; i++)
                        yield return TapKey(Key.DownArrow);
                    Assert.AreEqual(MenuDirector.RetryId, _menus.PausePanel.SelectedRow.Id);
                    old = _game;
                    yield return EndOfRun("run 3 (keys; pause in a hit-stop, retry from the pause menu)");
                    yield return TapKey(Key.Enter);
                    yield return WaitForReload(old);
                    break;
                }
                yield return PlayFrame(false, keys: true);
            }
            Assert.IsTrue(pausedInHitStop, "run 3 met a hit-stop");
            Assert.AreEqual(GameState.Playing, _game.State, "もう一度 from the pause starts a fresh run");
            Assert.AreEqual(1f, Time.timeScale, "the hit-stop does not follow into the new run");
            Assert.AreEqual(0, _game.Kills);

            // ---------------- run 4: play to the end; タイトルへ on the result
            _shotPrefix = "qa_run4";
            Time.captureDeltaTime = 1f / 60f;
            while (_game.State == GameState.Playing)
            {
                bool wantsBomb = _festival.Meter.Gauge01 >= 1f && !_festival.Bomb.IsActive &&
                                 (_game.PlayerHealth.Current < 50f || BombStrike.CountTargets(_game.Enemies) >= 40);
                if (_clock > RunCap) _game.PlayerHealth.Health.TakeDamage(10000f);
                yield return PlayFrame(wantsBomb);
            }
            yield return EndOfRun("run 4 (pad; played to the end)");
            yield return WaitFor(() => _game.CanRestart && _menus.ResultPanel.IsOpen, 8f);
            yield return WaitFor(() => false, 2.5f); // the numbers count up
            yield return Shot("result");
            for (int i = 0; i < 3 && _menus.ResultPanel.SelectedRow.Id != MenuDirector.TitleId; i++)
                yield return TapPad(GamepadButton.DpadDown);
            Assert.AreEqual(MenuDirector.TitleId, _menus.ResultPanel.SelectedRow.Id);
            old = _game;
            yield return TapPad(GamepadButton.South);
            yield return WaitForReload(old);
            Assert.AreEqual(MenuDirector.Screen.Title, _menus.Current);
            Assert.IsFalse(AudioListener.pause);
            Assert.AreEqual(1f, Time.timeScale);

            _report.AppendLine($"console: {_errors} errors / exceptions, {_warnings} warnings");
            foreach (string p in _problems) _report.AppendLine(p);
            Debug.Log("[QA] " + _report);
            Directory.CreateDirectory("Logs");
            File.WriteAllText(Path.Combine("Logs", "qa.txt"), _report.ToString());
            Assert.AreEqual(0, _errors, _report.ToString());
            Assert.AreEqual(0, _warnings, _report.ToString());
        }

        // ------------------------------------------------------------------ run bookkeeping

        void Bind()
        {
            _game = Game.Instance;
            _menus = MenuDirector.Instance;
            _festival = FestivalDirector.Instance;
            _arsenal = Object.FindAnyObjectByType<WeaponArsenal>();
            _crates = Object.FindAnyObjectByType<WeaponCrateSystem>();
            _controller = _game.PlayerController;
            _pivot = _controller.transform.Find("CameraPivot");
            _bossesMet = _bossesKilled = _bombs = _crateCount = _jumps = 0;
            _weaponsFired.Clear();
            _weaponsGiven.Clear();
            _clock = 0f;
            _game.Waves.BossIncoming += _ => _bossesMet++;
            _game.Enemies.BossDefeated += _ => _bossesKilled++;
            _arsenal.Fired += () => _weaponsFired.Add(_arsenal.Current);
            if (_crates != null) _crates.Collected += (_, __) => _crateCount++;
            _controller.Jumped += () => _jumps++;
        }

        IEnumerator EndOfRun(string name)
        {
            Time.captureDeltaTime = 0f;
            _padState = new GamepadState();
            InputSystem.QueueStateEvent(_pad, _padState);
            yield return null;
            var fired = new List<string>();
            foreach (WeaponKind k in _weaponsFired) fired.Add(_weaponsGiven.Contains(k) ? k + "(given)" : k.ToString());
            _report.AppendLine($"{name}: {(_game.State == GameState.GameOver ? "died" : _game.State.ToString())} at {_clock / 60f:0.00} min, " +
                               $"wave {_game.Waves.Wave}, kills {_game.Kills}, score {_festival.Score.Score}, bosses {_bossesKilled}/{_bossesMet}, " +
                               $"fevers {_festival.Meter.FeverCount}, bombs {_bombs}, crates {_crateCount}, jumps {_jumps}, " +
                               $"weapons fired [{string.Join(", ", fired)}], console so far {_errors} err / {_warnings} warn");
        }

        // ------------------------------------------------------------------ the player

        /// <summary>One frame of play through the pad (or the keyboard for moving when <paramref name="keys"/>).</summary>
        IEnumerator PlayFrame(bool bomb, bool keys = false)
        {
            float dt = Time.captureDeltaTime;
            _clock += dt;
            Aim(out Vector2 look, out Vector3 moveWorld, dt);
            Vector3 local = Quaternion.Euler(0f, -_controller.Yaw, 0f) * moveWorld;
            bool jump = Random.value < 0.004f;
            bool firedBomb = bomb && _padState.leftTrigger < 0.5f;
            if (firedBomb) _bombs++;
            _padState = new GamepadState
            {
                leftStick = keys ? Vector2.zero : new Vector2(local.x, local.z),
                rightStick = look,
                rightTrigger = 1f,
                leftTrigger = firedBomb ? 1f : 0f,
            };
            if (jump && !keys) _padState = _padState.WithButton(GamepadButton.South);
            InputSystem.QueueStateEvent(_pad, _padState);
            if (keys)
            {
                var ks = new KeyboardState();
                if (local.z > 0.3f) ks.Set(Key.W, true);
                if (local.z < -0.3f) ks.Set(Key.S, true);
                if (local.x > 0.3f) ks.Set(Key.D, true);
                if (local.x < -0.3f) ks.Set(Key.A, true);
                if (jump) ks.Set(Key.Space, true);
                InputSystem.QueueStateEvent(_keyboard, ks);
            }
            yield return null;
        }

        /// <summary>
        /// Right-stick deflection that turns toward the nearest robot it can see (proportional
        /// control through the controller's response curve), and a move away from what is close,
        /// toward crates when it is safe.
        /// </summary>
        void Aim(out Vector2 stick, out Vector3 move, float dt)
        {
            EnemySwarm swarm = _game.Enemies.Swarm;
            Vector3 me = _controller.transform.position;
            Vector3 eye = _pivot.position;
            Vector3 facing = Quaternion.Euler(0f, _controller.Yaw, 0f) * Vector3.forward;
            int target = -1, unseen = -1;
            float best = float.MaxValue, bestUnseen = float.MaxValue;
            Vector3 flee = Vector3.zero;
            for (int i = 0; i < swarm.AliveCount; i++)
            {
                int id = swarm.ActiveId(i);
                EnemyState s = swarm.Get(id);
                if (s.Mode == EnemyMode.Drop) continue;
                Vector3 d = s.Position - me;
                d.y = 0f;
                float dist = d.magnitude;
                float radius = swarm.Settings.Stats(s.Kind).BodyRadius;
                bool noticed = dist < HearRadius + radius || Vector3.Angle(facing, d) < ViewHalfAngle;
                if (!noticed)
                {
                    if (dist < bestUnseen) { bestUnseen = dist; unseen = id; }
                    continue;
                }
                float reach = 7f + radius;
                if (dist < reach && dist > 1e-3f) flee -= d / dist * (reach - dist) / reach;
                float score = dist - radius - (s.Mode == EnemyMode.Charge ? 4f : 0f);
                if (score < best) { best = score; target = id; }
            }

            float wantYaw = _controller.Yaw, wantPitch = _controller.Pitch;
            if (target >= 0)
            {
                Vector3 to = swarm.AimPoint(target) - eye;
                wantYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                wantPitch = -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
            }
            else if (unseen >= 0)
            {
                Vector3 to = swarm.Get(unseen).Position - me;
                wantYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                wantPitch = 0f;
            }
            float sens = Mathf.Max(0.05f, _controller.StickSensitivityScale);
            // Degrees per second wanted on each axis, as a fraction of the stick's full speed (230, 150).
            float cx = Mathf.Clamp(Mathf.DeltaAngle(_controller.Yaw, wantYaw) * 10f / (230f * sens), -1f, 1f);
            float cy = Mathf.Clamp(-(wantPitch - _controller.Pitch) * 10f / (150f * sens), -1f, 1f);
            var c = new Vector2(cx, cy);
            if (c.magnitude > 1f) c.Normalize();
            float m = Mathf.Sqrt(c.magnitude); // the controller squares the deflection
            stick = m > 1e-4f ? c / m : Vector2.zero;

            _strafeTimer -= dt;
            if (_strafeTimer <= 0f)
            {
                _strafeTimer = Random.Range(1.5f, 3.5f);
                _strafe = Random.value < 0.5f ? Vector3.right : Vector3.left;
            }
            move = flee * 2f + Quaternion.Euler(0f, _controller.Yaw, 0f) * _strafe * 0.35f;
            if (_crates != null && flee.sqrMagnitude < 0.15f)
            {
                float bestCrate = 14f * 14f;
                for (int c2 = 0; c2 < 64; c2++)
                {
                    if (!_crates.IsAlive(c2)) continue;
                    Vector3 d = _crates.CratePosition(c2) - me;
                    d.y = 0f;
                    if (d.sqrMagnitude < bestCrate)
                    {
                        bestCrate = d.sqrMagnitude;
                        move = d.normalized + flee * 2f;
                    }
                }
            }
            Vector3 flat = new Vector3(me.x, 0f, me.z);
            float r = flat.magnitude;
            if (r > 17f) move -= flat / r * (r - 17f) * 0.5f;
            if (move.sqrMagnitude > 1f) move.Normalize();
        }

        // ------------------------------------------------------------------ menus and input

        IEnumerator PauseAndResume(GamepadButton button, string shot)
        {
            float scale = Time.timeScale;
            yield return TapPad(button);
            Assert.AreEqual(GameState.Paused, _game.State, $"{button} pauses");
            Assert.AreEqual(0f, Time.timeScale);
            Assert.IsTrue(AudioListener.pause);
            yield return WaitFor(() => false, 0.6f); // let the menu fade in for the picture
            yield return Shot(shot);
            yield return TapPad(button);
            Assert.AreEqual(GameState.Playing, _game.State, $"{button} resumes");
            Assert.IsFalse(AudioListener.pause);
            Time.captureDeltaTime = 1f / 60f;
            _report.AppendLine($"  {shot}: paused and resumed (time scale before {scale:0.00}, after {Time.timeScale:0.00})");
        }

        IEnumerator PauseAndResumeWithEsc(string shot)
        {
            yield return TapKey(Key.Escape);
            Assert.AreEqual(GameState.Paused, _game.State, "Esc pauses");
            Assert.AreEqual(0f, Time.timeScale);
            yield return WaitFor(() => false, 0.6f);
            yield return Shot(shot);
            yield return TapKey(Key.Escape);
            Assert.AreEqual(GameState.Playing, _game.State, "Esc resumes");
            Time.captureDeltaTime = 1f / 60f;
            _report.AppendLine($"  {shot}: paused and resumed with Esc");
        }

        IEnumerator TapPad(GamepadButton button)
        {
            Time.captureDeltaTime = 0f;
            InputSystem.QueueStateEvent(_pad, new GamepadState().WithButton(button));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_pad, new GamepadState());
            yield return null;
            yield return null;
        }

        IEnumerator TapKey(Key key)
        {
            Time.captureDeltaTime = 0f;
            InputSystem.QueueStateEvent(_pad, new GamepadState());
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            yield return null;
        }

        IEnumerator WaitForReload(Game old)
        {
            yield return WaitFor(() => Game.Instance != null && Game.Instance != old && MenuDirector.Instance != null, 6f);
            yield return null;
            Bind();
        }

        static IEnumerator WaitFor(System.Func<bool> condition, float realSeconds)
        {
            float end = Time.realtimeSinceStartup + realSeconds;
            while (!condition() && Time.realtimeSinceStartup < end) yield return null;
        }

        /// <summary>Screenshot with the HUD through the editor's AspectCapture, when it is there.</summary>
        IEnumerator Shot(string name)
        {
            System.Type capture = System.Type.GetType("BuppaFes.Editor.AspectCapture, BuppaFes.Editor");
            if (capture == null) yield break;
            float step = Time.captureDeltaTime;
            Time.captureDeltaTime = 0f;
            string path = $"docs/screenshots/{_shotPrefix}_{name}.png";
            capture.GetMethod("Capture").Invoke(null, new object[] { path, 1600, 900 });
            var busy = capture.GetProperty("Busy");
            float end = Time.realtimeSinceStartup + 5f;
            while ((bool)busy.GetValue(null) && Time.realtimeSinceStartup < end) yield return null;
            Time.captureDeltaTime = step;
        }
    }
}
