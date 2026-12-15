using System.Collections;
using BuppaFes.Combat;
using BuppaFes.Core;
using BuppaFes.Enemies;
using BuppaFes.Festival;
using BuppaFes.Music;
using BuppaFes.Scoring;
using BuppaFes.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BuppaFes.Tests
{
    /// <summary>
    /// Where the enemy side meets weapons, the festival bomb and the music: bomb vs. boss,
    /// wreckage thrown by area kills, boss theme priority.
    /// </summary>
    public class IntegrationTests
    {
        Game _game;
        EnemySystem _enemies;
        FestivalDirector _director;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            FestivalDirector.StorageOverride = new MemoryScores();
            SceneManager.LoadScene("Game");
            yield return null;
            yield return null;
            _game = Game.Instance;
            _director = FestivalDirector.Instance;
            Assert.IsNotNull(_game);
            Assert.IsNotNull(_director);
            _enemies = _game.Enemies;

            _game.BeginPlay();
            _game.Waves.Stop();
            _enemies.ClearAll();
            _game.PlayerController.enabled = false;
            _game.PlayerController.Warp(new Vector3(0f, 0f, -14f), 0f);
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            FestivalDirector.StorageOverride = null;
        }

        sealed class MemoryScores : IScoreStorage
        {
            readonly System.Collections.Generic.Dictionary<string, int> _values = new System.Collections.Generic.Dictionary<string, int>();
            public bool HasKey(string key) => _values.ContainsKey(key);
            public int GetInt(string key, int fallback) => _values.TryGetValue(key, out int v) ? v : fallback;
            public void SetInt(string key, int value) => _values[key] = value;
            public void Save() { }
        }

        static IEnumerator WaitFor(System.Func<bool> condition, float realSeconds)
        {
            float end = Time.realtimeSinceStartup + realSeconds;
            while (!condition() && Time.realtimeSinceStartup < end) yield return null;
        }

        IEnumerator LandBoss(System.Action<int> got)
        {
            bool landed = false;
            System.Action<Vector3> onLand = _ => landed = true;
            _enemies.BossLanded += onLand;
            int boss = _game.Waves.LaunchBoss();
            Assert.GreaterOrEqual(boss, 0);
            yield return WaitFor(() => landed, 6f);
            _enemies.BossLanded -= onLand;
            Assert.IsTrue(landed, "the boss lands");
            got(boss);
        }

        IEnumerator Bomb()
        {
            _game.PlayerHealth.Health.Heal(1000f);
            _director.Meter.FillGauge();
            Assert.IsTrue(_director.TryBomb());
            yield return WaitFor(() => _director.Bomb.State == MatsuriBomb.Phase.Idle, 8f);
            Assert.AreEqual(MatsuriBomb.Phase.Idle, _director.Bomb.State);
        }

        [UnityTest]
        public IEnumerator BombTakesAThirdOfABossButNeverFinishesAFreshOne()
        {
            int boss = -1;
            yield return LandBoss(id => boss = id);
            for (int i = 0; i < 20; i++)
                _enemies.Spawn(EnemyKind.Zako, new Vector3(-9f + i, 0f, 6f), i % 4, 0, false, 0f);
            _enemies.Spawn(EnemyKind.Deka, new Vector3(-14f, 0f, 14f), 0, 0, false, 0f); // its death blast must not reach the boss

            float max = _enemies.Swarm.Get(boss).MaxHp;
            float share = _enemies.BossMassDamageFraction;
            Assert.That(share, Is.InRange(0.3f, 0.4f), "spec: a bomb takes 30-40 % of a boss");

            yield return Bomb();
            Assert.IsTrue(_enemies.Swarm.IsAlive(boss), "one bomb never kills a fresh boss");
            Assert.AreEqual(max * (1f - share), _enemies.Swarm.Get(boss).Hp, max * 0.01f);
            Assert.AreEqual(1, _enemies.AliveCount, "every other robot is gone");

            yield return Bomb();
            Assert.IsTrue(_enemies.Swarm.IsAlive(boss), "two bombs still leave it standing");
            Assert.AreEqual(max * (1f - 2f * share), _enemies.Swarm.Get(boss).Hp, max * 0.01f);

            bool defeated = false;
            _enemies.BossDefeated += _ => defeated = true;
            yield return Bomb();
            Assert.IsFalse(_enemies.Swarm.IsAlive(boss), "a third bomb finishes it");
            Assert.IsTrue(defeated);
        }

        [UnityTest]
        public IEnumerator HitFlashRunsOnRealTimeSoAFreezeCannotHoldItWhite()
        {
            int boss = -1;
            yield return LandBoss(id => boss = id);
            _game.HitStop.Request(0.6f, force: true); // a long freeze, like the bomb's burst
            yield return null;
            Assert.Less(Time.timeScale, 0.1f, "frozen");
            _enemies.ApplyHit(boss, 1f, Vector3.zero, _enemies.Swarm.AimPoint(boss), Vector3.back);
            Assert.IsTrue(_enemies.IsFlashing(boss), "the hit flashes");
            float until = Time.realtimeSinceStartup + 0.15f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Assert.Less(Time.timeScale, 0.1f, "still frozen");
            Assert.IsFalse(_enemies.IsFlashing(boss), "but the flash is over: the boss blinks instead of standing there white");
        }

        [UnityTest]
        public IEnumerator BossBarShowsWhatTheBombTook()
        {
            BossBar bar = Object.FindAnyObjectByType<BossBar>();
            Assert.IsNotNull(bar, "the HUD has a boss bar");
            Assert.IsFalse(bar.IsShowing, "hidden without a boss");

            int boss = -1;
            yield return LandBoss(id => boss = id);
            yield return null;
            Assert.IsTrue(bar.IsShowing, "shown once the boss is down");
            Assert.AreEqual(1f, bar.Health01, 1e-3f);

            yield return Bomb();
            Assert.AreEqual(1f - _enemies.BossMassDamageFraction, bar.Health01, 0.01f, "the bar follows the boss");

            _enemies.ApplyHit(boss, 10000f, Vector3.zero, _enemies.Swarm.AimPoint(boss), Vector3.back);
            yield return null;
            Assert.IsFalse(bar.IsShowing, "and hides when it falls");
        }

        [UnityTest]
        public IEnumerator BombSkipsABossStillInTheSky()
        {
            int boss = _game.Waves.LaunchBoss();
            Assert.AreEqual(EnemyMode.Drop, _enemies.Swarm.Get(boss).Mode);
            Assert.AreEqual(0, BombStrike.CountTargets(_enemies));
            AreaHit r = BombStrike.Advance(_enemies, BombStrike.Begin(_enemies), Vector3.zero, 500f, 1000f, 10f);
            Assert.AreEqual(0, r.Hit);
            Assert.AreEqual(_enemies.Swarm.Get(boss).MaxHp, _enemies.Swarm.Get(boss).Hp);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SweepHitsEachRobotOncePerStrike()
        {
            int a = _enemies.Spawn(EnemyKind.Zako, new Vector3(0f, 0f, 3f), 0, 0, false, 0f, 1000f);
            int b = _enemies.Spawn(EnemyKind.Zako, new Vector3(0f, 0f, 9f), 0, 0, false, 0f, 1000f);
            yield return null;
            int strike = _enemies.BeginStrike();
            Vector3 c = new Vector3(0f, 0f, 0f);
            Assert.AreEqual(1, _enemies.Sweep(strike, c, 5f, 10f).Hit, "only the near one is inside the front");
            Assert.AreEqual(0, _enemies.Sweep(strike, c, 5f, 10f).Hit, "already hit by this strike");
            Assert.AreEqual(1, _enemies.Sweep(strike, c, 12f, 10f).Hit, "the front reaches the far one");
            Assert.AreEqual(_enemies.Swarm.Get(a).MaxHp - 10f, _enemies.Swarm.Get(a).Hp, 1e-3f);
            Assert.AreEqual(_enemies.Swarm.Get(b).MaxHp - 10f, _enemies.Swarm.Get(b).Hp, 1e-3f);
            Assert.AreEqual(2, _enemies.Sweep(_enemies.BeginStrike(), c, 12f, 10f).Hit, "a new strike hits again");
        }

        [UnityTest]
        public IEnumerator AreaKillsThrowTheWreckageAway()
        {
            // Plain kill: debris scatters around the robot.
            int still = _enemies.Spawn(EnemyKind.Zako, new Vector3(0f, 0f, 8f), 0, 0, false, 0f);
            yield return null;
            _enemies.ApplyHit(still, 99f, Vector3.zero, _enemies.Swarm.AimPoint(still), Vector3.back);
            float plain = _enemies.Debris.AverageVelocity().z;
            _enemies.ClearAll();

            // Rocket-style blast just in front (player side): the wreck is thrown away from it.
            int hit = _enemies.Spawn(EnemyKind.Zako, new Vector3(0f, 0f, 8f), 0, 0, false, 0f);
            yield return null;
            AreaHit r = _enemies.DamageInRadius(new Vector3(0f, 0.75f, 6.5f), 4f, 99f, knockback: 22f);
            Assert.AreEqual(1, r.Killed);
            Vector3 v = _enemies.Debris.AverageVelocity();
            Assert.Greater(v.z, plain + 8f, "debris carries the blast's push");
            Assert.Greater(v.y, 0f, "and is lifted off the ground");

            // Shotgun cone and laser line kill and throw along the shot as well.
            _enemies.ClearAll();
            _enemies.Spawn(EnemyKind.Zako, new Vector3(0.5f, 0f, 5f), 0, 0, false, 0f);
            yield return null;
            Assert.AreEqual(1, _enemies.DamageInCone(new Vector3(0f, 1.2f, 0f), Vector3.forward, 12f, 18f, 9f, 3f, 20f, 8f).Killed);
            Assert.Greater(_enemies.Debris.AverageVelocity().z, plain + 6f);

            _enemies.ClearAll();
            _enemies.Spawn(EnemyKind.Zako, new Vector3(0f, 0f, 10f), 0, 0, false, 0f);
            yield return null;
            Assert.AreEqual(1, _enemies.DamageAlongLine(new Vector3(0f, 0.75f, 0f), Vector3.forward, 30f, 0.3f, 9f, 18f).Killed);
            Assert.Greater(_enemies.Debris.AverageVelocity().z, plain + 6f);
        }

        [UnityTest]
        public IEnumerator BossThemeOutranksFeverAndHandsBackWhenTheBossFalls()
        {
            MusicPlayer music = _director.Music;
            Assert.IsNotNull(music);
            yield return WaitFor(() => music.Current == MusicCue.Battle, 2f);
            Assert.AreEqual(MusicCue.Battle, music.Current);

            int boss = -1;
            yield return LandBoss(id => boss = id);
            Assert.AreEqual(MusicCue.Boss, music.Current, "boss theme while it is up");

            // Fever during the fight: guns speed up, the boss theme keeps playing.
            for (int i = 0; i < _director.Meter.Settings.FeverThreshold; i++)
            {
                int id = _enemies.Spawn(EnemyKind.Zako, new Vector3(-6f + i % 12, 0f, -2f), 0, 0, false, 0f);
                _enemies.ApplyHit(id, 99f, Vector3.zero, _enemies.Swarm.AimPoint(id), Vector3.back);
            }
            Assert.IsTrue(_director.Meter.IsFever);
            yield return null;
            Assert.AreEqual(MusicCue.Boss, music.Current, "boss theme outranks the fever arrangement");

            _enemies.ApplyHit(boss, 99999f, Vector3.zero, _enemies.Swarm.AimPoint(boss), Vector3.back);
            Assert.IsFalse(_enemies.Swarm.IsAlive(boss));
            Assert.AreEqual(0, _director.BossesUp);
            Assert.AreEqual(MusicCue.Fever, music.Current, "back to the fever arrangement while fever lasts");

            _director.Meter.EndFever();
            yield return WaitFor(() => music.Current == MusicCue.Battle, 2f);
            Assert.AreEqual(MusicCue.Battle, music.Current, "then the battle theme");
            yield return new WaitForSecondsRealtime(1.5f); // boss finale blasts run clean
            LogAssert.NoUnexpectedReceived();
        }
    }
}
