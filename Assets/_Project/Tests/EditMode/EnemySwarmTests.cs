using System.Collections.Generic;
using System.Diagnostics;
using BuppaFes.Enemies;
using NUnit.Framework;
using UnityEngine;

namespace BuppaFes.Tests
{
    public class EnemySwarmTests
    {
        static SwarmSettings Settings
        {
            get
            {
                SwarmSettings s = SwarmSettings.Default;
                s.SpeedJitter = 0f;
                s.SpawnTime = 0f;
                return s;
            }
        }

        [Test]
        public void SpawnAndCapacity()
        {
            var swarm = new EnemySwarm(2, Settings);
            Assert.AreEqual(0, swarm.Spawn(new Vector3(5f, 3f, 0f)));
            Assert.AreEqual(1, swarm.Spawn(Vector3.forward * 5f));
            Assert.AreEqual(-1, swarm.Spawn(Vector3.back * 5f), "pool full");
            Assert.AreEqual(2, swarm.AliveCount);
            Assert.AreEqual(0f, swarm.Get(0).Position.y, "enemies live on the ground");
        }

        [Test]
        public void TwoShotsKillAGrunt()
        {
            var swarm = new EnemySwarm(4, Settings);
            int id = swarm.Spawn(Vector3.forward * 10f);

            Assert.AreEqual(HitResult.Damaged, swarm.ApplyDamage(id, 1f, Vector3.forward));
            Assert.Greater(swarm.Get(id).Knockback.magnitude, 0f, "hit pushes back");
            Assert.AreEqual(HitResult.Killed, swarm.ApplyDamage(id, 1f, Vector3.forward));
            Assert.AreEqual(0, swarm.AliveCount);
            Assert.AreEqual(HitResult.None, swarm.ApplyDamage(id, 1f, Vector3.forward), "dead enemies can't be hit");
            Assert.AreEqual(HitResult.None, swarm.ApplyDamage(99, 1f, Vector3.forward), "invalid id");
        }

        [Test]
        public void SlotsAreRecycledAfterDeath()
        {
            var swarm = new EnemySwarm(1, Settings);
            int a = swarm.Spawn(Vector3.forward * 5f);
            swarm.ApplyDamage(a, 99f, Vector3.zero);
            int b = swarm.Spawn(Vector3.forward * 6f);
            Assert.AreEqual(a, b);
            Assert.AreEqual(Settings.MaxHp, swarm.Get(b).Hp, "fresh hit points");
        }

        [Test]
        public void RaycastHitsTheNearestEnemyOnly()
        {
            var swarm = new EnemySwarm(8, Settings);
            int far = swarm.Spawn(new Vector3(0f, 0f, 20f));
            int near = swarm.Spawn(new Vector3(0f, 0f, 10f));
            swarm.Spawn(new Vector3(5f, 0f, 10f)); // off to the side

            Vector3 eye = new Vector3(0f, 1.5f, 0f);
            Assert.IsTrue(swarm.Raycast(eye, Vector3.forward, 100f, out int hit, out float dist), "level shot still connects (big hitbox)");
            Assert.AreEqual(near, hit);
            Assert.That(dist, Is.InRange(8.5f, 10f));

            Assert.IsFalse(swarm.Raycast(eye, Vector3.back, 100f, out _, out _));
            Assert.IsFalse(swarm.Raycast(eye, Vector3.forward, 5f, out _, out _), "out of range");

            swarm.ApplyDamage(near, 99f, Vector3.zero);
            Assert.IsTrue(swarm.Raycast(eye, Vector3.forward, 100f, out hit, out _));
            Assert.AreEqual(far, hit);
        }

        [Test]
        public void EnemiesWalkTowardThePlayerAndStayInTheArena()
        {
            SwarmSettings s = Settings;
            var swarm = new EnemySwarm(4, s);
            int id = swarm.Spawn(new Vector3(0f, 0f, 20f));
            int outside = swarm.Spawn(new Vector3(100f, 0f, 0f));
            Assert.LessOrEqual(swarm.Get(outside).Position.magnitude, s.ArenaRadius + 1e-3f, "spawn clamped to arena");

            float before = swarm.Get(id).Position.z;
            for (int i = 0; i < 60; i++) swarm.Step(1f / 60f, Vector3.zero, null);
            Assert.Less(swarm.Get(id).Position.z, before);
        }

        [Test]
        public void BodySlamReportsContactThenRespectsCooldown()
        {
            var swarm = new EnemySwarm(4, Settings);
            int id = swarm.Spawn(new Vector3(0f, 0f, 3f));
            var contacts = new List<int>();

            for (int i = 0; i < 120 && contacts.Count == 0; i++) swarm.Step(1f / 60f, Vector3.zero, contacts);
            Assert.AreEqual(1, contacts.Count);
            Assert.AreEqual(id, contacts[0]);
            Assert.Greater(swarm.Get(id).Knockback.magnitude, 1f, "bounces back after the slam");

            contacts.Clear();
            for (int i = 0; i < 20; i++) swarm.Step(1f / 60f, Vector3.zero, contacts);
            Assert.AreEqual(0, contacts.Count, "cooldown prevents a second slam right away");
        }

        [Test]
        public void SeparationSpreadsOverlappingEnemies()
        {
            var swarm = new EnemySwarm(8, Settings);
            int a = swarm.Spawn(new Vector3(0f, 0f, 15f));
            int b = swarm.Spawn(new Vector3(0f, 0f, 15f));
            for (int i = 0; i < 30; i++) swarm.Step(1f / 60f, new Vector3(0f, 0f, -50f), null);
            float d = Vector3.Distance(swarm.Get(a).Position, swarm.Get(b).Position);
            Assert.Greater(d, 0.4f);
        }

        [Test]
        public void ClearRemovesEverything()
        {
            var swarm = new EnemySwarm(16, Settings);
            for (int i = 0; i < 10; i++) swarm.Spawn(new Vector3(i, 0f, 10f));
            swarm.Clear();
            Assert.AreEqual(0, swarm.AliveCount);
            Assert.IsFalse(swarm.Raycast(Vector3.up, Vector3.forward, 100f, out _, out _));
        }

        [Test]
        public void StepFor300EnemiesIsCheap()
        {
            var swarm = new EnemySwarm(300, SwarmSettings.Default, 7);
            for (int i = 0; i < 300; i++)
            {
                float a = i * 0.37f;
                swarm.Spawn(new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * (8f + i % 18));
            }
            var contacts = new List<int>(64);
            for (int i = 0; i < 30; i++) swarm.Step(1f / 60f, Vector3.zero, contacts); // warm-up

            var sw = Stopwatch.StartNew();
            const int frames = 120;
            for (int i = 0; i < frames; i++)
            {
                contacts.Clear();
                swarm.Step(1f / 60f, Vector3.zero, contacts);
            }
            sw.Stop();
            double ms = sw.Elapsed.TotalMilliseconds / frames;
            UnityEngine.Debug.Log($"EnemySwarm.Step(300 enemies): {ms:0.000} ms/frame");
            Assert.Less(ms, 2.0, "simulation must leave plenty of a 16.6 ms frame");
        }
    }
}
