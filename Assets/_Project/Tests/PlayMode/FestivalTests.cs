using System.Collections;
using System.Collections.Generic;
using BuppaFes.Combat;
using BuppaFes.Core;
using BuppaFes.Enemies;
using BuppaFes.Festival;
using BuppaFes.Music;
using BuppaFes.Player;
using BuppaFes.Scoring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BuppaFes.Tests
{
    /// <summary>
    /// The festival layer against the real Game scene: kills feed combo, gauge and score, body
    /// slams only dent the combo, the matsuri bomb clears the arena (and refuses without a full
    /// gauge), fever speeds the guns up and swaps the music on the beat, and death → result →
    /// retry saves the record and starts a clean run within two seconds.
    /// </summary>
    public class FestivalTests
    {
        sealed class MemoryStorage : IScoreStorage
        {
            public readonly Dictionary<string, int> Values = new Dictionary<string, int>();
            public bool HasKey(string key) => Values.ContainsKey(key);
            public int GetInt(string key, int fallback) => Values.TryGetValue(key, out int v) ? v : fallback;
            public void SetInt(string key, int value) => Values[key] = value;
            public void Save() { }
        }

        Game _game;
        FestivalDirector _director;
        EnemySystem _enemies;
        FpsController _controller;
        WeaponArsenal _arsenal;
        MemoryStorage _storage;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            // Never touch the player's real high score.
            _storage = new MemoryStorage();
            FestivalDirector.StorageOverride = _storage;
            SceneManager.LoadScene("Game");
            yield return null;
            yield return null;
            Bind();
        }

        void Bind()
        {
            _game = Game.Instance;
            _director = FestivalDirector.Instance;
            Assert.IsNotNull(_game);
            Assert.IsNotNull(_director, "Game scene must contain the festival layer");
            _enemies = _game.Enemies;
            _controller = _game.PlayerController;
            _arsenal = Object.FindAnyObjectByType<WeaponArsenal>();
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            FestivalDirector.StorageOverride = null;
        }

        /// <summary>Run started, no waves, no device input, enemies frozen in place.</summary>
        void StartIsolated()
        {
            _game.BeginPlay();
            _game.Waves.Stop();
            _enemies.ClearAll();
            _controller.enabled = false;
            _controller.Warp(Vector3.zero, 0f);
            SwarmSettings s = _enemies.Swarm.Settings;
            s.Zako.MoveSpeed = 0f;
            s.SpeedJitter = 0f;
            _enemies.Swarm.Settings = s;
        }

        int Spawn(float x, float z) => _enemies.Spawn(new Vector3(x, 0f, z), 0, 0, puff: false);

        void KillOne(float x = 0f, float z = 12f)
        {
            int id = Spawn(x, z);
            Assert.GreaterOrEqual(id, 0);
            Assert.AreEqual(HitResult.Killed, _enemies.ApplyHit(id, 9999f, Vector3.zero, new Vector3(x, 1f, z), Vector3.back));
        }

        void Kill(int n)
        {
            for (int i = 0; i < n; i++) KillOne(i % 10 - 5f, 12f + i % 3);
        }

        static IEnumerator WaitFor(System.Func<bool> condition, float realSeconds)
        {
            float end = Time.realtimeSinceStartup + realSeconds;
            while (!condition() && Time.realtimeSinceStartup < end) yield return null;
        }

        static IEnumerator WaitReal(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        // ------------------------------------------------------------------ combo, gauge, score

        [UnityTest]
        public IEnumerator KillsRaiseComboGaugeAndScore()
        {
            StartIsolated();
            yield return null;

            Kill(12);
            FestivalMeter m = _director.Meter;
            Assert.AreEqual(12, m.Combo);
            Assert.AreEqual(12f / m.Settings.KillsToFillGauge, m.Gauge01, 1e-4f);
            // 9 kills at x1, then x2 from combo 10.
            Assert.AreEqual(9 * 100 + 3 * 200, _director.Score.Score);
            Assert.AreEqual(12, _director.Score.Kills);
        }

        [UnityTest]
        public IEnumerator ABodySlamDentsTheComboButDoesNotBreakIt()
        {
            StartIsolated();
            yield return null;
            Kill(20);

            float taken = _game.PlayerHealth.TakeContactHit(new Vector3(0f, 0f, 1f));
            Assert.Greater(taken, 0f);
            Assert.AreEqual(14, _director.Meter.Combo, "keeps 70%");
            Assert.AreEqual(20, _director.Meter.MaxCombo);
        }

        [UnityTest]
        public IEnumerator TenKillsShowsTheMilestoneBanner()
        {
            StartIsolated();
            yield return null;
            int tier = -1;
            _director.Meter.Milestone += (c, t) => tier = t;

            Kill(10);
            yield return null;
            yield return null;

            Assert.AreEqual(0, tier, "small jingle");
            Text text = GameObject.Find("FestivalHUD/Milestone/Text").GetComponent<Text>();
            CanvasGroup group = GameObject.Find("FestivalHUD/Milestone").GetComponent<CanvasGroup>();
            Assert.AreEqual("10 KILL!", text.text);
            Assert.Greater(group.alpha, 0.5f);
        }

        // ------------------------------------------------------------------ matsuri bomb

        [UnityTest]
        public IEnumerator BombIsRefusedWithoutAFullGauge()
        {
            StartIsolated();
            yield return null;
            Kill(5);
            for (int i = 0; i < 10; i++) Spawn(i - 5f, 10f);
            float gauge = _director.Meter.Gauge01;
            int denied = 0;
            _director.BombDenied += () => denied++;

            Assert.IsFalse(_director.TryBomb());
            yield return WaitReal(0.3f);

            Assert.AreEqual(1, denied);
            Assert.AreEqual(gauge, _director.Meter.Gauge01, "a refused bomb costs nothing");
            Assert.AreEqual(MatsuriBomb.Phase.Idle, _director.Bomb.State);
            Assert.AreEqual(10, _enemies.AliveCount);
        }

        [UnityTest]
        public IEnumerator BombWipesOutEveryEnemyInTheArena()
        {
            StartIsolated();
            yield return null;
            int spawned = _game.Waves.SpawnBurst(150);
            Assert.AreEqual(150, spawned);
            int killsBefore = _game.Kills;
            int swept = -1;
            _director.Bomb.Swept += k => swept = k;

            _director.Meter.FillGauge();
            Assert.IsTrue(_director.TryBomb());
            Assert.AreEqual(0f, _director.Meter.Gauge01, "the bomb spends the gauge");
            Assert.IsFalse(_director.TryBomb(), "no second bomb while one is in the air");

            yield return WaitFor(() => _director.Bomb.State == MatsuriBomb.Phase.Idle, 8f);

            Assert.AreEqual(MatsuriBomb.Phase.Idle, _director.Bomb.State, "the show finishes");
            Assert.AreEqual(150, _director.Bomb.TargetsAtBurst);
            Assert.AreEqual(150, swept);
            Assert.AreEqual(0, _enemies.AliveCount, "every enemy in the arena is gone");
            Assert.AreEqual(killsBefore + 150, _game.Kills);
            Assert.AreEqual(0f, _director.Meter.Gauge01, "bomb kills never refill the gauge");
            Assert.GreaterOrEqual(_director.Meter.Combo, 150);
            Assert.IsFalse(_director.Meter.BombActive);
            Assert.IsTrue(_director.Meter.IsFever, "150 combo earns fever once the show is over");
            Assert.AreEqual(1f, Time.timeScale, 1e-4f, "hit-stop hands time back");
        }

        [UnityTest]
        public IEnumerator BombWithNoEnemiesStillPlaysAndEnds()
        {
            StartIsolated();
            yield return null;
            _director.Meter.FillGauge();
            Assert.IsTrue(_director.TryBomb());
            yield return WaitFor(() => _director.Bomb.State == MatsuriBomb.Phase.Idle, 8f);

            Assert.AreEqual(MatsuriBomb.Phase.Idle, _director.Bomb.State);
            Assert.AreEqual(0, _director.Bomb.TargetsAtBurst);
            Assert.AreEqual(0, _director.Bomb.KillsThisBomb);
            Assert.IsFalse(_director.Meter.BombActive);
            Assert.AreEqual(GameState.Playing, _game.State);
        }

        // ------------------------------------------------------------------ fever

        [UnityTest]
        public IEnumerator FeverSpeedsUpTheGunsTurnsGoldAndSwitchesMusicOnTheBeat()
        {
            StartIsolated();
            MusicPlayer music = _director.Music;
            yield return WaitFor(() => music.IsSourcePlaying, 2f);
            Assert.AreEqual(MusicCue.Battle, music.Current);
            yield return WaitReal(0.8f); // somewhere inside the song

            MachineGun gun = Object.FindAnyObjectByType<MachineGun>();
            gun.TriggerHeld = true;
            yield return WaitReal(1f);
            int normalShots = gun.ShotsFired;

            Kill(_director.Meter.Settings.FeverThreshold);
            Assert.IsTrue(_director.Meter.IsFever);
            Assert.AreEqual(_director.FeverFireRate, _arsenal.FireRateMultiplier);
            Assert.AreEqual(_director.FeverFireRate, gun.FireRateMultiplier);

            MusicSwitchReport r = music.LastSwitch;
            Assert.AreEqual(MusicCue.Battle, r.From);
            Assert.AreEqual(MusicCue.Fever, r.To);
            Assert.AreEqual(0.0, r.FromBeatPhase, 1e-9, "leaves battle exactly on a beat");
            Assert.AreEqual(0.0, r.ToBeatPhase, 1e-9, "enters fever exactly on a beat");
            Assert.AreEqual(r.FromBeat, r.ToBeat, "same beat of the same bar");
            Debug.Log($"[FestivalTests] battle→fever at dsp {r.Dsp:F4}: battle sample {r.FromSample} (beat {r.FromBeat}) → fever sample {r.ToSample} (beat {r.ToBeat})");

            int shotsAtFever = gun.ShotsFired;
            yield return WaitReal(1f);
            int feverShots = gun.ShotsFired - shotsAtFever;
            gun.TriggerHeld = false;
            Assert.Greater(feverShots, normalShots * 1.2f, $"fever fires faster ({normalShots} → {feverShots} shots/s)");

            yield return WaitFor(() => AudioSettings.dspTime > r.Dsp + 0.3, 2f);
            Assert.AreEqual(MusicCue.Fever, music.Current);
            Assert.IsTrue(music.IsSourcePlaying);
            double drift = music.MeasureDriftMs();
            Debug.Log($"[FestivalTests] fever track drift after the switch: {drift:F2} ms");
            Assert.Less(System.Math.Abs(drift), 25.0, "the fever track plays where it was scheduled");

            FeverLook look = Object.FindAnyObjectByType<FeverLook>();
            Assert.IsTrue(look.Active);
            yield return WaitReal(0.5f);
            Assert.Greater(look.Weight, 0.9f, "the gold grade fades in");

            _director.Meter.EndFever();
            Assert.AreEqual(1f, _arsenal.FireRateMultiplier);
            Assert.IsFalse(look.Active);
            Assert.AreEqual(MusicCue.Battle, music.Current, "back to the battle arrangement");
            Assert.AreEqual(0.0, music.LastSwitch.ToBeatPhase, 1e-9);
        }

        // ------------------------------------------------------------------ result and retry

        [UnityTest]
        public IEnumerator DeathDuringFeverShowsTheResultAndSavesTheRecord()
        {
            StartIsolated();
            yield return null;
            Kill(60);
            Assert.IsTrue(_director.Meter.IsFever);
            int score = _director.Score.Score;

            _game.PlayerHealth.Health.TakeDamage(9999f);
            Assert.AreEqual(GameState.GameOver, _game.State);
            Assert.IsFalse(_director.Meter.IsFever, "fever ends with the run");
            Assert.AreEqual(1f, _arsenal.FireRateMultiplier);

            RunResult r = _director.LastResult;
            Assert.IsTrue(_director.HasResult);
            Assert.AreEqual(score, r.Score);
            Assert.AreEqual(60, r.Kills);
            Assert.AreEqual(60, r.MaxCombo);
            Assert.IsTrue(r.IsNewRecord);
            Assert.AreEqual(score, _storage.Values[HighScoreStore.BestKey], "saved at once");

            ResultScreen screen = Object.FindAnyObjectByType<ResultScreen>();
            yield return WaitFor(() => screen.VisibleFor > 0.3f, 3f);
            Assert.IsTrue(screen.IsShowing);
            Assert.AreEqual(MusicCue.Result, _director.Music.Current, "the result theme takes over from the battle music");
            yield return WaitFor(() => _director.Music.IsSourcePlaying && _director.Music.PositionSamples > 0, 4f);
            Assert.IsTrue(_director.Music.IsSourcePlaying, "the result theme is audible");
        }

        [UnityTest]
        public IEnumerator RetryStartsACleanRunWithinTwoSeconds()
        {
            StartIsolated();
            yield return null;
            Kill(60);
            _director.Meter.FillGauge();
            int score = _director.Score.Score;
            _game.PlayerHealth.Health.TakeDamage(9999f);

            yield return WaitFor(() => _game.CanRestart, 3f);
            Assert.IsTrue(_game.CanRestart);
            Game before = _game;
            float pressed = Time.realtimeSinceStartup;
            _game.Restart();
            yield return WaitFor(() => Game.Instance != null && Game.Instance != before && Game.Instance.State == GameState.Playing, 5f);
            float waited = Time.realtimeSinceStartup - pressed;
            Bind();

            Assert.AreEqual(GameState.Playing, _game.State, "straight back into play, no start screen");
            Debug.Log($"[FestivalTests] retry: button → playing in {Game.LastRetrySeconds * 1000f:F0} ms (test saw {waited * 1000f:F0} ms)");
            Assert.Less(Game.LastRetrySeconds, 2f);
            Assert.Less(waited, 2f);

            yield return null;
            FestivalMeter m = _director.Meter;
            Assert.AreEqual(0, m.Combo);
            Assert.AreEqual(0f, m.Gauge01);
            Assert.IsFalse(m.IsFever);
            Assert.AreEqual(0, _director.Score.Score);
            Assert.AreEqual(score, _director.HighScores.Best, "the record carries over");
            Assert.AreEqual(1f, _arsenal.FireRateMultiplier);
            yield return WaitFor(() => _director.Music.IsSourcePlaying, 2f);
            Assert.AreEqual(MusicCue.Battle, _director.Music.Current);
            Assert.AreEqual(0, _game.Kills);
        }
    }
}
