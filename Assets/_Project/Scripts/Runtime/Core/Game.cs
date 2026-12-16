using System;
using BuppaFes.Enemies;
using BuppaFes.Feedback;
using BuppaFes.Player;
using BuppaFes.UI;
using BuppaFes.Waves;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BuppaFes.Core
{
    public enum GameState
    {
        Ready,
        Playing,
        Paused,
        GameOver,
    }

    /// <summary>
    /// Root of a run: owns the game state machine, the kill counter and the global time scale,
    /// and gives systems a single place to find each other.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class Game : MonoBehaviour
    {
        public static Game Instance { get; private set; }

        [Tooltip("Skip the 'click to start' prompt (also enabled by the -autostart command-line flag).")]
        [SerializeField] bool autoStart;

        [Tooltip("Time scale while the game-over screen is up (slow-mo finish).")]
        [SerializeField] float gameOverTimeScale = 0.25f;

        [Tooltip("Real seconds the result screen ignores the retry button (a held trigger must not skip it).")]
        [SerializeField] float restartDelay = 1.2f;

        float _stateSince;

        // Retry reloads the scene and drops straight into play (no "click to start" again).
        static bool s_retryPending;
        static float s_retryRequestedAt;

        /// <summary>Real seconds from the retry button to the new run playing (-1 before any retry).</summary>
        public static float LastRetrySeconds { get; private set; } = -1f;

        public GameState State { get; private set; } = GameState.Ready;
        public int Kills { get; private set; }
        public float PlayTime { get; private set; }

        public PlayerInputReader Input { get; private set; }
        public FpsController PlayerController { get; private set; }
        public PlayerHealth PlayerHealth { get; private set; }
        public EnemySystem Enemies { get; private set; }
        public WaveSpawner Waves { get; private set; }
        public FxSystem Fx { get; private set; }
        public SfxPlayer Sfx { get; private set; }
        public CameraShake Shake { get; private set; }
        public HitStopController HitStop { get; private set; }
        public Hud Hud { get; private set; }

        public event Action<GameState> StateChanged;
        public event Action<int> KillsChanged;

        void Awake()
        {
            Instance = this;
            Time.timeScale = 1f;

            Input = FindAnyObjectByType<PlayerInputReader>();
            PlayerController = FindAnyObjectByType<FpsController>();
            PlayerHealth = FindAnyObjectByType<PlayerHealth>();
            Enemies = FindAnyObjectByType<EnemySystem>();
            Waves = FindAnyObjectByType<WaveSpawner>();
            Fx = FindAnyObjectByType<FxSystem>();
            Sfx = FindAnyObjectByType<SfxPlayer>();
            Shake = FindAnyObjectByType<CameraShake>();
            HitStop = FindAnyObjectByType<HitStopController>();
            Hud = FindAnyObjectByType<Hud>();
        }

        void Start()
        {
            if (PlayerHealth != null)
            {
                PlayerHealth.Died += OnPlayerDied;
                PlayerHealth.Hurt += OnPlayerHurt;
            }
            if (Enemies != null) Enemies.EnemyKilled += OnEnemyKilled;
            if (Waves != null)
            {
                Waves.WaveStarted += OnWaveStarted;
                Waves.BossIncoming += OnBossIncoming;
            }
            if (PlayerController != null)
            {
                PlayerController.Jumped += OnJumped;
                PlayerController.Landed += OnLanded;
            }

            StateChanged?.Invoke(State);
            bool retry = s_retryPending;
            s_retryPending = false;
            if (autoStart || retry || HasCommandLineFlag("-autostart")) BeginPlay();
            if (retry) LastRetrySeconds = Time.realtimeSinceStartup - s_retryRequestedAt;
        }

        void OnDestroy()
        {
            if (PlayerHealth != null)
            {
                PlayerHealth.Died -= OnPlayerDied;
                PlayerHealth.Hurt -= OnPlayerHurt;
            }
            if (Enemies != null) Enemies.EnemyKilled -= OnEnemyKilled;
            if (Waves != null)
            {
                Waves.WaveStarted -= OnWaveStarted;
                Waves.BossIncoming -= OnBossIncoming;
            }
            if (PlayerController != null)
            {
                PlayerController.Jumped -= OnJumped;
                PlayerController.Landed -= OnLanded;
            }
            if (Instance == this) Instance = null;
            Time.timeScale = 1f;
        }

        void Update()
        {
            if (State == GameState.Playing) PlayTime += Time.deltaTime;
            HandleMetaInput();
        }

        /// <summary>Time scale before hit-stop is applied.</summary>
        public float BaseTimeScale => State switch
        {
            GameState.Paused => 0f,
            GameState.GameOver => gameOverTimeScale,
            _ => 1f,
        };

        public void BeginPlay()
        {
            if (State != GameState.Ready) return;
            SetState(GameState.Playing);
            if (Waves != null) Waves.Begin();
        }

        public void Pause()
        {
            if (State != GameState.Playing) return;
            SetState(GameState.Paused);
            CursorLock.Release();
        }

        public void Resume()
        {
            if (State != GameState.Paused) return;
            SetState(GameState.Playing);
        }

        /// <summary>The result screen accepts the retry button.</summary>
        public bool CanRestart => State == GameState.GameOver && Time.unscaledTime - _stateSince > restartDelay;

        public void Restart()
        {
            s_retryPending = true;
            s_retryRequestedAt = Time.realtimeSinceStartup;
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        /// <summary>Reload the scene into the title screen (no retry shortcut).</summary>
        public void ReturnToTitle()
        {
            s_retryPending = false;
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        /// <summary>
        /// In play: Esc / P / Start (or the browser taking the mouse back) pauses, and a click
        /// re-locks the cursor. The title, pause and result screens (UI/Menus/MenuDirector) handle
        /// the input of every other state and call <see cref="BeginPlay"/>, <see cref="Resume"/>,
        /// <see cref="Restart"/> and <see cref="ReturnToTitle"/>.
        /// </summary>
        void HandleMetaInput()
        {
            if (Input == null || State != GameState.Playing) return;
            if (Input.PausePressed || CursorLock.WasLostOutsideEditor()) Pause();
            else if (Input.ConfirmFromMouse && !CursorLock.IsLocked) CursorLock.Acquire();
        }

        void OnEnemyKilled(EnemyKilledInfo info)
        {
            if (State == GameState.GameOver) return;
            Kills++;
            KillsChanged?.Invoke(Kills);
        }

        void OnPlayerHurt(float damage, Vector3 direction)
        {
            if (Sfx != null) Sfx.PlayHurt();
            if (Shake != null) Shake.AddTrauma(0.5f);
            if (HitStop != null) HitStop.Request(0.06f, force: true);
        }

        void OnWaveStarted(int wave)
        {
            if (Sfx != null) Sfx.PlayWaveStart();
        }

        void OnBossIncoming(int wave)
        {
            if (Sfx != null && State == GameState.Playing) Sfx.PlayBossAppear();
        }

        void OnJumped()
        {
            if (Sfx != null) Sfx.PlayJump();
        }

        void OnLanded(float impactSpeed)
        {
            if (Sfx != null) Sfx.PlayLand(impactSpeed);
        }

        void OnPlayerDied()
        {
            if (State == GameState.GameOver) return;
            SetState(GameState.GameOver);
            if (Waves != null) Waves.Stop();
            if (Sfx != null) Sfx.PlayGameOver();
            CursorLock.Release();
        }

        void SetState(GameState next)
        {
            if (State == next) return;
            State = next;
            _stateSince = Time.unscaledTime;
            StateChanged?.Invoke(next);
        }

        static bool HasCommandLineFlag(string flag)
        {
            foreach (string arg in Environment.GetCommandLineArgs())
                if (string.Equals(arg, flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
