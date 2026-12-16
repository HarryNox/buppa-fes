using System;
using BuppaFes.Combat;
using BuppaFes.Core;
using BuppaFes.Enemies;
using BuppaFes.Music;
using BuppaFes.Scoring;
using UnityEngine;

namespace BuppaFes.Festival
{
    /// <summary>What a finished run is shown and saved as.</summary>
    public struct RunResult
    {
        public int Score;
        public int Kills;
        public int Wave;
        public int MaxCombo;
        public int Best;
        public int PreviousBest;
        public bool IsNewRecord;
        public int Fevers;
        public int Bombs;
    }

    /// <summary>
    /// Runs the festival layer of a play: feeds kills and body slams into the
    /// <see cref="FestivalMeter"/> and the score, fires the matsuri bomb, and turns fever on and off
    /// (faster guns, gold grade, fever arrangement of the music on the beat). At game over it saves
    /// the high score and hands the result screen a <see cref="RunResult"/>. Everything is reset by
    /// the retry's scene reload.
    /// </summary>
    [DefaultExecutionOrder(-5)]
    public sealed class FestivalDirector : MonoBehaviour
    {
        [SerializeField] FestivalSettings settings = FestivalSettings.Default;

        [Header("Parts")]
        [SerializeField] MatsuriBomb bomb;
        [SerializeField] FestivalAudio festivalAudio;
        [SerializeField] FestivalFx fx;
        [SerializeField] FeverLook feverLook;
        [SerializeField] MusicPlayer music;
        [SerializeField] WeaponArsenal arsenal;

        [Header("Fever")]
        [Tooltip("Fire-rate multiplier for every gun during fever.")]
        [SerializeField] float feverFireRate = 1.5f;
        [SerializeField] float feverSparklesPerSecond = 45f;

        [Header("Music")]
        [SerializeField] float pauseDuck = 0.35f;
        [SerializeField] float bombDuck = 0.45f;
        [SerializeField] float gameOverFade = 1.5f;
        [Tooltip("Seconds after the fall before the result theme starts (lets the game-over sting play).")]
        [SerializeField] float resultDelay = 2.6f;
        [SerializeField] float resultFadeIn = 1.2f;

        /// <summary>Tests swap in an in-memory store so they never touch the player's real record.</summary>
        public static IScoreStorage StorageOverride;

        public static FestivalDirector Instance { get; private set; }

        public FestivalMeter Meter { get; private set; }
        public ScoreKeeper Score { get; private set; }
        public HighScoreStore HighScores { get; private set; }
        public MatsuriBomb Bomb => bomb;
        public MusicPlayer Music => music;
        public FestivalAudio Audio => festivalAudio;
        public float FeverFireRate => feverFireRate;
        public RunResult LastResult { get; private set; }
        public bool HasResult { get; private set; }

        /// <summary>The bomb button was pressed without a full gauge.</summary>
        public event Action BombDenied;
        public event Action<RunResult> RunEnded;

        Game _game;
        Transform _view;
        bool _musicStarted;
        int _bombs;
        int _bossesUp;
        bool _bombDucking; // between the bomb's burst and the end of its sweep

        /// <summary>Bosses launched and not yet destroyed (their theme plays meanwhile).</summary>
        public int BossesUp => _bossesUp;

        void Awake()
        {
            Instance = this;
            NumberText.Warm(); // counter strings are built while loading, never mid-run
            Meter = new FestivalMeter(settings);
            Score = new ScoreKeeper();
            HighScores = new HighScoreStore(StorageOverride ?? new PlayerPrefsScoreStorage());
        }

        void Start()
        {
            _game = Game.Instance;
            if (_game == null) return;
            if (Camera.main != null) _view = Camera.main.transform;

            if (_game.Enemies != null)
            {
                _game.Enemies.EnemyKilled += OnEnemyKilled;
                _game.Enemies.BossDefeated += OnBossDefeated;
            }
            if (_game.Waves != null) _game.Waves.BossIncoming += OnBossIncoming;
            if (_game.PlayerHealth != null) _game.PlayerHealth.Hurt += OnHurt;
            _game.StateChanged += OnState;

            Meter.GaugeFilled += OnGaugeFilled;
            Meter.ComboStep += OnComboStep;
            Meter.Milestone += OnMilestone;
            Meter.FeverStarted += OnFeverStarted;
            Meter.FeverEnded += OnFeverEnded;

            if (bomb != null)
            {
                bomb.Burst += OnBombBurst;
                bomb.Swept += OnBombSwept;
                bomb.Finished += OnBombFinished;
            }
            if (music != null && feverLook != null) music.Beat += OnBeat;

            // A retry starts playing in Game.Start, before this subscribed.
            if (_game.State != GameState.Ready) OnState(_game.State);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_game != null)
            {
                if (_game.Enemies != null)
                {
                    _game.Enemies.EnemyKilled -= OnEnemyKilled;
                    _game.Enemies.BossDefeated -= OnBossDefeated;
                }
                if (_game.Waves != null) _game.Waves.BossIncoming -= OnBossIncoming;
                if (_game.PlayerHealth != null) _game.PlayerHealth.Hurt -= OnHurt;
                _game.StateChanged -= OnState;
            }
            if (bomb != null)
            {
                bomb.Burst -= OnBombBurst;
                bomb.Swept -= OnBombSwept;
                bomb.Finished -= OnBombFinished;
            }
            if (music != null) music.Beat -= OnBeat;
        }

        void Update()
        {
            if (_game == null) return;

            if (_game.State == GameState.Playing)
            {
                Meter.Tick(Time.deltaTime);
                if (_game.Input != null && _game.Input.BombPressed) TryBomb();
            }

            if (Meter.IsFever && fx != null && _game.State != GameState.Paused)
                fx.FeverSparkle(_view, feverSparklesPerSecond, Time.unscaledDeltaTime);
        }

        /// <summary>The bomb button: launches the matsuri bomb when the gauge is full.</summary>
        /// <returns>True if a bomb was launched.</returns>
        public bool TryBomb()
        {
            if (_game == null || _game.State != GameState.Playing || bomb == null) return false;
            if (bomb.IsActive) return false; // one show at a time; the press is simply absorbed

            if (!Meter.TryUseBomb())
            {
                if (festivalAudio != null) festivalAudio.PlayDeny();
                BombDenied?.Invoke();
                return false;
            }

            Transform view = _view != null ? _view : _game.PlayerController != null ? _game.PlayerController.transform : transform;
            bomb.Launch(view.position, view.forward);
            _bombs++;
            return true;
        }

        // ------------------------------------------------------------------ game events

        void OnEnemyKilled(EnemyKilledInfo info)
        {
            if (_game.State != GameState.Playing) return;
            bool fromBomb = bomb != null && bomb.IsStriking;
            Meter.RegisterKill(fromBomb);
            Score.AddKill(Meter.Combo, Meter.IsFever);
        }

        void OnHurt(float damage, Vector3 direction)
        {
            if (_game.State == GameState.Playing) Meter.RegisterHurt();
        }

        void OnState(GameState state)
        {
            switch (state)
            {
                case GameState.Playing:
                    if (!_musicStarted && music != null)
                    {
                        _musicStarted = true;
                        music.Play(MusicCue.Battle);
                    }
                    if (music != null) music.Duck(_bombDucking ? bombDuck : 1f);
                    if (festivalAudio != null) festivalAudio.SetPaused(false);
                    break;

                case GameState.Paused:
                    if (music != null) music.Duck(pauseDuck);
                    if (festivalAudio != null) festivalAudio.SetPaused(true);
                    break;

                case GameState.GameOver:
                    if (festivalAudio != null) festivalAudio.SetPaused(false);
                    // A bomb still on screen finishes its show, but its fever never starts and
                    // its duck must not hold the result theme down.
                    Meter.Close();
                    _bombDucking = false;
                    if (music != null) music.Duck(1f);
                    // Battle music fades under the game-over sting; the result theme comes in
                    // as the result panel lands.
                    if (music != null) music.Play(MusicCue.Result, resultFadeIn, resultDelay, gameOverFade);
                    EndRun();
                    break;
            }
        }

        void EndRun()
        {
            int wave = _game.Waves != null ? _game.Waves.Wave : 0;
            int previous = HighScores.Best;
            bool isNew = HighScores.Submit(Score.Score, _game.Kills, wave);
            LastResult = new RunResult
            {
                Score = Score.Score,
                Kills = _game.Kills,
                Wave = wave,
                MaxCombo = Meter.MaxCombo,
                Best = HighScores.Best,
                PreviousBest = previous,
                IsNewRecord = isNew,
                Fevers = Meter.FeverCount,
                Bombs = _bombs,
            };
            HasResult = true;
            RunEnded?.Invoke(LastResult);
        }

        // ------------------------------------------------------------------ festival events

        void OnGaugeFilled()
        {
            if (festivalAudio != null) festivalAudio.PlayGaugeFull();
        }

        void OnComboStep(int step)
        {
            if (festivalAudio != null) festivalAudio.PlayComboStep(step);
        }

        void OnMilestone(int combo, int tier)
        {
            if (festivalAudio != null) festivalAudio.PlayJingle(tier);
        }

        void OnFeverStarted()
        {
            if (arsenal != null) arsenal.FireRateMultiplier = feverFireRate;
            if (feverLook != null) feverLook.Active = true;
            if (music != null && _bossesUp == 0) music.SwitchInTempo(MusicCue.Fever);
            if (festivalAudio != null) festivalAudio.PlayFeverStart();
            if (fx != null && _game.PlayerController != null) fx.FeverBurst(_game.PlayerController.transform.position);
            if (_game.Shake != null) _game.Shake.AddTrauma(0.45f);
        }

        void OnFeverEnded()
        {
            if (arsenal != null) arsenal.FireRateMultiplier = 1f;
            if (feverLook != null) feverLook.Active = false;
            if (music != null && _game.State == GameState.Playing && _bossesUp == 0) music.SwitchInTempo(MusicCue.Battle);
        }

        // ------------------------------------------------------------------ boss music
        // Priority: boss theme > fever > battle. Fever still speeds up the guns and gilds the
        // screen during a boss fight; only the music stays on the boss theme until it falls.

        void OnBossIncoming(int wave)
        {
            _bossesUp++;
            if (music != null && _game.State == GameState.Playing) music.Play(MusicCue.Boss);
        }

        void OnBossDefeated(Vector3 where)
        {
            if (_bossesUp == 0) return;
            _bossesUp--;
            if (_bossesUp > 0 || music == null || _game.State != GameState.Playing) return;
            music.Play(Meter.IsFever ? MusicCue.Fever : MusicCue.Battle);
        }

        void OnBeat(long beat)
        {
            if (Meter.IsFever) feverLook.OnBeat();
        }

        void OnBombBurst()
        {
            if (_game.State == GameState.GameOver) return;
            _bombDucking = true;
            if (music != null && _game.State == GameState.Playing) music.Duck(bombDuck);
        }

        void OnBombSwept(int kills)
        {
            EndBombDuck();
            if (kills > 0 && festivalAudio != null && _game.State != GameState.GameOver) festivalAudio.PlayJingle(2);
        }

        void OnBombFinished()
        {
            EndBombDuck();
            Meter.FinishBomb();
        }

        void EndBombDuck()
        {
            if (!_bombDucking) return;
            _bombDucking = false;
            if (music != null && _game.State == GameState.Playing) music.Duck(1f);
        }
    }
}
