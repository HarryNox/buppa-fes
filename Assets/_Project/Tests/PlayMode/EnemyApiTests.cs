using System.Collections;
using BuppaFes.Combat;
using BuppaFes.Core;
using BuppaFes.Enemies;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BuppaFes.Tests
{
    /// <summary>
    /// The enemy-side API other systems build on (weapons, festival bomb) and the big-enemy
    /// set pieces, checked against the real Game scene.
    /// </summary>
    public class EnemyApiTests
    {
        Game _game;
        EnemySystem _enemies;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            SceneManager.LoadScene("Game");
            yield return null;
            yield return null;
            _game = Game.Instance;
            Assert.IsNotNull(_game);
            _enemies = _game.Enemies;

            _game.BeginPlay();
            _game.Waves.Stop();
            _enemies.ClearAll();
            _game.PlayerController.enabled = false;
            _game.PlayerController.Warp(new Vector3(0f, 0f, -20f), 0f);
            yield return null;
        }

        [TearDown]
        public void ResetTime()
        {
            Time.timeScale = 1f;
        }

        /// <summary>A robot that stands still (speed 0) with plenty of health.</summary>
        int Dummy(Vector3 position, EnemyKind kind = EnemyKind.Zako, float hpScale = 50f) =>
            _enemies.Spawn(kind, position, 0, 0, false, 0f, hpScale);

        float Hp(int id) => _enemies.Swarm.Get(id).Hp;
        float MaxHp(int id) => _enemies.Swarm.Get(id).MaxHp;

        static IEnumerator WaitFor(System.Func<bool> condition, float realSeconds)
        {
            float end = Time.realtimeSinceStartup + realSeconds;
            while (!condition() && Time.realtimeSinceStartup < end) yield return null;
        }

        [Test]
        public void DamageInRadiusHitsInsideAndFallsOffTowardTheEdge()
        {
            Vector3 c = new Vector3(0f, 0.75f, 0f);
            int near = Dummy(new Vector3(0f, 0f, 0f));
            int edge = Dummy(new Vector3(5f, 0f, 0f));
            int outside = Dummy(new Vector3(0f, 0f, 12f));

            AreaHit r = _enemies.DamageInRadius(c, 5f, 10f, knockback: 6f, edgeScale: 0.5f);

            Assert.AreEqual(2, r.Hit);
            Assert.AreEqual(0, r.Killed);
            float nearDmg = MaxHp(near) - Hp(near);
            float edgeDmg = MaxHp(edge) - Hp(edge);
            Assert.AreEqual(10f, nearDmg, 1e-3f, "the centre takes full damage");
            Assert.Less(edgeDmg, nearDmg, "damage falls off toward the edge");
            Assert.GreaterOrEqual(edgeDmg, 5f - 1e-3f, "never below edgeScale");
            Assert.AreEqual(MaxHp(outside), Hp(outside), "outside the radius is untouched");
            Assert.Greater(_enemies.Swarm.Get(edge).Knockback.x, 0f, "pushed away from the centre");
        }

        [Test]
        public void DamageInRadiusReportsKills()
        {
            for (int i = 0; i < 5; i++) _enemies.Spawn(EnemyKind.Zako, new Vector3(i * 1.4f - 2.8f, 0f, 0f), 0, 0, false, 0f);
            AreaHit r = _enemies.DamageInRadius(new Vector3(0f, 0.75f, 0f), 6f, 99f);
            Assert.AreEqual(5, r.Hit);
            Assert.AreEqual(5, r.Killed);
            Assert.AreEqual(0, _enemies.AliveCount);
            Assert.AreEqual(5, _game.Kills);
        }

        [Test]
        public void KnockbackInRadiusPushesOutwardWithoutDamage()
        {
            int east = Dummy(new Vector3(3f, 0f, 0f));
            int north = Dummy(new Vector3(0f, 0f, 3f));
            int far = Dummy(new Vector3(-15f, 0f, 0f));
            int deka = Dummy(new Vector3(-3f, 0f, -1f), EnemyKind.Deka, 1f);

            int pushed = _enemies.KnockbackInRadius(Vector3.zero, 6f, 10f);

            Assert.AreEqual(3, pushed);
            Assert.Greater(_enemies.Swarm.Get(east).Knockback.x, 1f);
            Assert.Greater(_enemies.Swarm.Get(north).Knockback.z, 1f);
            Assert.AreEqual(Vector3.zero, _enemies.Swarm.Get(far).Knockback);
            Assert.Less(_enemies.Swarm.Get(deka).Knockback.magnitude, _enemies.Swarm.Get(east).Knockback.magnitude,
                "heavy robots barely budge");
            Assert.AreEqual(MaxHp(east), Hp(east), "knockback alone does no damage");
        }

        [Test]
        public void DamageAlongLinePiercesEveryoneOnTheLineOnly()
        {
            Vector3 origin = new Vector3(0f, 0.75f, 0f);
            int a = Dummy(new Vector3(0f, 0f, 4f));
            int b = Dummy(new Vector3(0.6f, 0f, 9f));
            int c = Dummy(new Vector3(0f, 0f, 14f), EnemyKind.Deka, 5f);
            int beside = Dummy(new Vector3(4f, 0f, 8f));
            int behind = Dummy(new Vector3(0f, 0f, -4f));
            int beyond = Dummy(new Vector3(0f, 0f, 24f));

            AreaHit r = _enemies.DamageAlongLine(origin, Vector3.forward, 18f, 0.3f, 7f, knockback: 4f);

            Assert.AreEqual(3, r.Hit);
            Assert.AreEqual(7f, MaxHp(a) - Hp(a), 1e-3f);
            Assert.AreEqual(7f, MaxHp(b) - Hp(b), 1e-3f, "pierces through to the second robot");
            Assert.AreEqual(7f, MaxHp(c) - Hp(c), 1e-3f, "and the third, behind them");
            Assert.AreEqual(MaxHp(beside), Hp(beside));
            Assert.AreEqual(MaxHp(behind), Hp(behind));
            Assert.AreEqual(MaxHp(beyond), Hp(beyond));
            Assert.Greater(_enemies.Swarm.Get(a).Knockback.z, 0f, "pushed along the beam");

            Assert.AreEqual(0, _enemies.DamageAlongLine(origin, Vector3.zero, 10f, 1f, 5f).Hit, "zero direction is a no-op");
        }

        [UnityTest]
        public IEnumerator DamageAllHitsEveryGroundedEnemyButNotAFallingBoss()
        {
            for (int i = 0; i < 12; i++)
                _enemies.Spawn(EnemyKind.Zako, new Vector3(Mathf.Cos(i) * 10f, 0f, Mathf.Sin(i) * 10f), i % 4, 0, false, 0f);
            _enemies.Spawn(EnemyKind.Dash, new Vector3(4f, 0f, 4f), 0, 0, false, 0f);
            int deka = Dummy(new Vector3(-6f, 0f, -2f), EnemyKind.Deka, 10f);
            int boss = _enemies.Spawn(EnemyKind.Boss, new Vector3(6f, 0f, -8f), 0, 0, false, 0f);
            Assert.AreEqual(EnemyMode.Drop, _enemies.Swarm.Get(boss).Mode);

            AreaHit r = _enemies.DamageAll(50f, Vector3.zero, knockback: 5f);

            Assert.AreEqual(14, r.Hit, "12 grunts, a dash and a deka; the boss is still in the sky");
            Assert.AreEqual(13, r.Killed);
            Assert.IsTrue(_enemies.Swarm.IsAlive(deka));
            Assert.AreEqual(_enemies.Swarm.Get(boss).MaxHp, _enemies.Swarm.Get(boss).Hp);

            yield return WaitFor(() => _enemies.Swarm.Get(boss).Mode != EnemyMode.Drop, 6f);
            AreaHit after = _enemies.DamageAll(1f, Vector3.zero);
            Assert.AreEqual(2, after.Hit, "once landed the boss is fair game");
        }

        [UnityTest]
        public IEnumerator DekaExplodesAndTakesItsNeighboursWithIt()
        {
            int deka = _enemies.Spawn(EnemyKind.Deka, new Vector3(0f, 0f, 0f), 0, 0, false, 0f);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 0.25f;
                _enemies.Spawn(EnemyKind.Zako, new Vector3(Mathf.Cos(a) * 3.2f, 0f, Mathf.Sin(a) * 3.2f), i % 4, 0, false, 0f);
            }
            int distant = Dummy(new Vector3(0f, 0f, 14f));
            yield return null;

            Vector3 aim = _enemies.Swarm.AimPoint(deka);
            Assert.AreEqual(HitResult.Killed, _enemies.ApplyHit(deka, 999f, Vector3.zero, aim, Vector3.back));

            yield return WaitFor(() => _enemies.AliveCount == 1, 3f);
            Assert.AreEqual(1, _enemies.AliveCount, "the blast clears the ring of grunts");
            Assert.IsTrue(_enemies.Swarm.IsAlive(distant));
            Assert.AreEqual(9, _game.Kills);
        }

        [UnityTest]
        public IEnumerator BossDropsInLandsAndFallsToSustainedFire()
        {
            MachineGun gun = Object.FindAnyObjectByType<MachineGun>();
            Vector3 landed = Vector3.positiveInfinity;
            Vector3 defeated = Vector3.positiveInfinity;
            _enemies.BossLanded += p => landed = p;
            _enemies.BossDefeated += p => defeated = p;

            _game.PlayerController.Warp(new Vector3(0f, 0f, -14f), 0f);
            int boss = _enemies.Spawn(EnemyKind.Boss, Vector3.zero, 0, 0, true, 0f);
            Assert.Greater(_enemies.Swarm.Get(boss).Lift, 10f, "starts high in the sky");

            yield return WaitFor(() => !float.IsInfinity(landed.x), 6f);
            Assert.IsFalse(float.IsInfinity(landed.x), "BossLanded fires");
            Assert.AreEqual(0f, _enemies.Swarm.Get(boss).Lift, 1e-3f);

            gun.TriggerHeld = true;
            yield return WaitFor(() =>
            {
                _game.PlayerHealth.Health.Heal(100f);
                return !_enemies.Swarm.IsAlive(boss);
            }, 40f);
            gun.TriggerHeld = false;

            Assert.IsFalse(_enemies.Swarm.IsAlive(boss), "the machine gun alone brings the boss down");
            Assert.IsFalse(float.IsInfinity(defeated.x), "BossDefeated fires");
            yield return new WaitForSecondsRealtime(1.6f); // finale blasts run without errors
            LogAssert.NoUnexpectedReceived();
        }
    }
}
