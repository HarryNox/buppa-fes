using System.Collections;
using BuppaFes.Combat;
using BuppaFes.Core;
using BuppaFes.Enemies;
using BuppaFes.Player;
using BuppaFes.Waves;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BuppaFes.Tests
{
    /// <summary>
    /// End-to-end checks against the real Game scene: shooting kills, body slams hurt, waves
    /// progress, death ends the run, hit-stop always hands time back.
    /// </summary>
    public class GameplayTests
    {
        Game _game;
        MachineGun _gun;
        FpsController _controller;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            SceneManager.LoadScene("Game");
            yield return null;
            yield return null;
            _game = Game.Instance;
            Assert.IsNotNull(_game, "Game scene must contain a Game root");
            _gun = Object.FindAnyObjectByType<MachineGun>();
            _controller = _game.PlayerController;
            Assert.IsNotNull(_gun);
            Assert.IsNotNull(_controller);
        }

        [TearDown]
        public void ResetTime()
        {
            Time.timeScale = 1f;
        }

        /// <summary>Start the run but take manual control: no wave spawns, no device input.</summary>
        void StartIsolated()
        {
            _game.BeginPlay();
            _game.Waves.Stop();
            _game.Enemies.ClearAll();
            _controller.enabled = false; // stops the input reader from driving the trigger
            _controller.Warp(Vector3.zero, 0f);
        }

        static IEnumerator WaitFor(System.Func<bool> condition, float realSeconds)
        {
            float end = Time.realtimeSinceStartup + realSeconds;
            while (!condition() && Time.realtimeSinceStartup < end) yield return null;
        }

        [UnityTest]
        public IEnumerator HoldingTheTriggerKillsARobotInFront()
        {
            StartIsolated();
            yield return null;

            int id = _game.Enemies.Spawn(new Vector3(0f, 0f, 9f), 0);
            Assert.GreaterOrEqual(id, 0);
            int killsBefore = _game.Kills;

            _gun.TriggerHeld = true;
            yield return WaitFor(() => _game.Enemies.AliveCount == 0, 4f);
            _gun.TriggerHeld = false;

            Assert.AreEqual(0, _game.Enemies.AliveCount, "level aim at a robot 9 m ahead must connect");
            Assert.AreEqual(killsBefore + 1, _game.Kills);
            Assert.Greater(_gun.ShotsFired, 1, "machine gun fires repeatedly while held");
        }

        [UnityTest]
        public IEnumerator ReleasingTheTriggerStopsFiring()
        {
            StartIsolated();
            _gun.TriggerHeld = true;
            yield return new WaitForSeconds(0.3f);
            Assert.Greater(_gun.ShotsFired, 2);

            _gun.TriggerHeld = false;
            yield return null;
            int shots = _gun.ShotsFired;
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(shots, _gun.ShotsFired);
        }

        [UnityTest]
        public IEnumerator FiringWithNoEnemiesIsSafe()
        {
            StartIsolated();
            Assert.AreEqual(0, _game.Enemies.AliveCount);
            _gun.TriggerHeld = true;
            yield return new WaitForSeconds(0.5f);
            _gun.TriggerHeld = false;
            Assert.Greater(_gun.ShotsFired, 3, "no ammo limit, no reload");
            Assert.AreEqual(0, _game.Kills);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator BodySlamHurtsThePlayer()
        {
            StartIsolated();
            PlayerHealth health = _game.PlayerHealth;
            float before = health.Current;

            _game.Enemies.Spawn(new Vector3(0f, 0f, 3f), 1);
            yield return WaitFor(() => health.Current < before, 5f);
            Assert.Less(health.Current, before);
        }

        [UnityTest]
        public IEnumerator KillHitStopAlwaysRestoresTime()
        {
            StartIsolated();
            int id = _game.Enemies.Spawn(new Vector3(0f, 0f, 6f), 2, 0, puff: false);
            yield return new WaitForSeconds(0.5f);

            _game.Enemies.ApplyHit(id, 99f, Vector3.forward, new Vector3(0f, 0.85f, 6f), Vector3.back);
            yield return null;
            Assert.Less(Time.timeScale, 0.5f, "kill freezes time briefly");
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.AreEqual(1f, Time.timeScale, 1e-4f);
        }

        [UnityTest]
        public IEnumerator WavesSpawnAndAdvanceWhenCleared()
        {
            _game.BeginPlay();
            _controller.enabled = false;
            yield return WaitFor(() => _game.Waves.Wave == 1 && _game.Enemies.AliveCount > 0, 6f);
            Assert.AreEqual(1, _game.Waves.Wave);
            Assert.Greater(_game.Enemies.AliveCount, 0);

            // Keep the player alive and wipe every robot until wave 2 starts.
            yield return WaitFor(() =>
            {
                EnemySwarm swarm = _game.Enemies.Swarm;
                for (int i = swarm.AliveCount - 1; i >= 0; i--)
                {
                    int id = swarm.ActiveId(i);
                    _game.Enemies.ApplyHit(id, 99f, Vector3.zero, swarm.AimPoint(id), Vector3.up);
                }
                _game.PlayerHealth.Health.Heal(100f);
                return _game.Waves.Wave >= 2;
            }, 30f);

            Assert.AreEqual(2, _game.Waves.Wave);
            Assert.Greater(_game.Kills, 0);
        }

        [UnityTest]
        public IEnumerator ZeroHealthEndsTheRun()
        {
            StartIsolated();
            _game.PlayerHealth.Health.TakeDamage(10000f);
            yield return null;
            yield return null;

            Assert.AreEqual(GameState.GameOver, _game.State);
            Assert.AreEqual(WavePhase.Idle, _game.Waves.Director.Phase);
            Assert.Less(Time.timeScale, 1f, "slow-motion finish");

            // Further damage and enemy contact are harmless once dead.
            Assert.AreEqual(0f, _game.PlayerHealth.TakeContactHit(Vector3.forward));
        }
    }
}
