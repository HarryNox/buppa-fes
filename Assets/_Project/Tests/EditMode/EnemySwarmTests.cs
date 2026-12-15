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
            Assert.AreEqual(Settings.Zako.MaxHp, swarm.Get(b).Hp, "fresh hit points");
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

        [Test]
        public void KindsHaveTheirOwnToughnessAndWeight()
        {
            SwarmSettings s = Settings;
            var swarm = new EnemySwarm(8, s);
            int zako = swarm.Spawn(new Vector3(0f, 0f, 10f), 0, 0, EnemyKind.Zako);
            int deka = swarm.Spawn(new Vector3(5f, 0f, 10f), 0, 0, EnemyKind.Deka);
            Assert.AreEqual(EnemyKind.Deka, swarm.Get(deka).Kind);
            Assert.AreEqual(1, swarm.CountOf(EnemyKind.Deka));
            Assert.Greater(swarm.Get(deka).MaxHp, swarm.Get(zako).MaxHp * 4f, "drum tank is tough");

            swarm.ApplyDamage(zako, 0.5f, Vector3.forward * 10f);
            swarm.ApplyDamage(deka, 0.5f, Vector3.forward * 10f);
            Assert.Less(swarm.Get(deka).Knockback.magnitude, swarm.Get(zako).Knockback.magnitude * 0.5f, "and hard to push");

            int boss = swarm.Spawn(new Vector3(-8f, 0f, 10f), 0, 0, EnemyKind.Boss, 1f, 2f);
            Assert.AreEqual(s.Boss.MaxHp * 2f, swarm.Get(boss).MaxHp, 1e-3f, "hp scale");
            swarm.ApplyDamage(boss, 1f, Vector3.forward * 50f);
            Assert.AreEqual(0f, swarm.Get(boss).Knockback.magnitude, 1e-4f, "boss can't be pushed");
        }

        [Test]
        public void DashWindsUpThenChargesInAStraightLine()
        {
            SwarmSettings s = Settings;
            var swarm = new EnemySwarm(4, s);
            int id = swarm.Spawn(new Vector3(0f, 0f, s.DashTriggerRange - 1f), 0, 0, EnemyKind.Dash);

            bool sawWindup = false, sawCharge = false;
            float topSpeed = 0f;
            var contacts = new List<int>();
            for (int i = 0; i < 400 && contacts.Count == 0; i++)
            {
                swarm.Step(1f / 60f, Vector3.zero, contacts);
                EnemyMode m = swarm.Get(id).Mode;
                sawWindup |= m == EnemyMode.Windup;
                if (m == EnemyMode.Charge)
                {
                    Assert.IsTrue(sawWindup, "always telegraphs before charging");
                    sawCharge = true;
                }
                topSpeed = Mathf.Max(topSpeed, swarm.Get(id).Velocity.magnitude);
            }
            Assert.IsTrue(sawCharge);
            Assert.That(topSpeed, Is.EqualTo(s.DashSpeed).Within(0.01f), "rams at charge speed");
            Assert.AreEqual(1, contacts.Count, "the charge lands a body slam");
            Assert.AreEqual(EnemyMode.Recover, swarm.Get(id).Mode, "and stops to recover");
        }

        [Test]
        public void BossDropsFromTheSkyThenLands()
        {
            SwarmSettings s = Settings;
            var swarm = new EnemySwarm(4, s);
            int id = swarm.Spawn(new Vector3(0f, 0f, 4f), 0, 0, EnemyKind.Boss);
            Assert.AreEqual(EnemyMode.Drop, swarm.Get(id).Mode);
            Assert.AreEqual(s.DropHeight, swarm.Get(id).Lift);

            var aim = new Vector3[4];
            var ids = new int[4];
            Assert.AreEqual(0, swarm.FillAimPoints(aim, ids), "auto-aim ignores a boss still in the sky");

            var contacts = new List<int>();
            var landed = new List<int>();
            float t = 0f;
            while (landed.Count == 0 && t < 10f)
            {
                swarm.Step(1f / 60f, Vector3.zero, contacts, landed);
                t += 1f / 60f;
                Assert.AreEqual(4f, swarm.Get(id).Position.z, 1e-4f, "doesn't drift while falling");
            }
            Assert.AreEqual(1, landed.Count);
            Assert.Greater(t, s.DropWarning, "warning time comes first");
            Assert.AreEqual(0f, swarm.Get(id).Lift);
            Assert.AreEqual(EnemyMode.Walk, swarm.Get(id).Mode);
            Assert.Contains(id, contacts, "landing on top of the player hurts");
            Assert.AreEqual(1, swarm.FillAimPoints(aim, ids));
        }

        static int LandBoss(EnemySwarm swarm, Vector3 at, Vector3 player)
        {
            int id = swarm.Spawn(at, 0, 0, EnemyKind.Boss);
            var landed = new List<int>();
            for (int i = 0; i < 1200 && landed.Count == 0; i++) swarm.Step(1f / 60f, player, null, landed);
            Assert.AreEqual(EnemyMode.Walk, swarm.Get(id).Mode, "landed");
            return id;
        }

        [Test]
        public void BossRaisesItsArmsBeforeTheSlamAndOnlyHitsWhoStayed()
        {
            SwarmSettings s = Settings;
            var swarm = new EnemySwarm(4, s);
            int id = LandBoss(swarm, new Vector3(0f, 0f, 9f), Vector3.zero);

            var contacts = new List<int>();
            var slams = new List<int>();
            for (int i = 0; i < 600 && swarm.Get(id).Mode != EnemyMode.Windup; i++) swarm.Step(1f / 60f, Vector3.zero, contacts, null, slams);
            Assert.AreEqual(EnemyMode.Windup, swarm.Get(id).Mode, "walks up, then the tell starts");
            Assert.IsEmpty(contacts, "walking up to the player does not hurt");
            float t = 0f;
            while (slams.Count == 0 && t < 3f)
            {
                Assert.IsEmpty(contacts, "no damage while the arms are up");
                swarm.Step(1f / 60f, Vector3.zero, contacts, null, slams);
                t += 1f / 60f;
            }
            Assert.That(t, Is.EqualTo(s.BossSlamWindup).Within(2f / 60f), "the slam comes after the wind-up");
            Assert.LessOrEqual(s.BossSlamReach, s.BossSlamRange, "a player who stands still is always in reach");
            Assert.Contains(id, contacts, "a player who stayed is hit");
            Assert.AreEqual(EnemyMode.Recover, swarm.Get(id).Mode);

            // Second boss: the player backs off during the wind-up and the slam misses.
            var swarm2 = new EnemySwarm(4, s);
            int id2 = LandBoss(swarm2, new Vector3(0f, 0f, 9f), Vector3.zero);
            contacts.Clear();
            slams.Clear();
            for (int i = 0; i < 600 && swarm2.Get(id2).Mode != EnemyMode.Windup; i++) swarm2.Step(1f / 60f, Vector3.zero, contacts, null, slams);
            Assert.AreEqual(EnemyMode.Windup, swarm2.Get(id2).Mode);
            Vector3 away = new Vector3(0f, 0f, -2f); // a couple of steps back
            for (int i = 0; i < 120 && slams.Count == 0; i++) swarm2.Step(1f / 60f, away, contacts, null, slams);
            Assert.Contains(id2, slams, "the slam still comes down");
            Assert.IsEmpty(contacts, "but misses a player who stepped back");
        }

        [Test]
        public void BossDoesNotHurtJustByWalkingIntoThePlayer()
        {
            SwarmSettings s = Settings;
            s.BossSlamWindup = 10f; // never finishes in this test
            var swarm = new EnemySwarm(4, s);
            int id = LandBoss(swarm, new Vector3(0f, 0f, 9f), Vector3.zero);
            var contacts = new List<int>();
            for (int i = 0; i < 600; i++) swarm.Step(1f / 60f, Vector3.zero, contacts);
            Assert.AreEqual(EnemyMode.Windup, swarm.Get(id).Mode, "it stops to wind up instead");
            Assert.IsEmpty(contacts);
        }

        [Test]
        public void BigRobotsShoveTheCrowdAside()
        {
            SwarmSettings s = Settings;
            var swarm = new EnemySwarm(8, s);
            int deka = swarm.Spawn(new Vector3(0f, 0f, 12f), 0, 0, EnemyKind.Deka);
            int zako = swarm.Spawn(new Vector3(0.2f, 0f, 12.1f), 0, 0, EnemyKind.Zako);
            swarm.Step(1f / 60f, new Vector3(0f, 0f, 40f), null);
            float d = Vector3.Distance(swarm.Get(deka).Position, swarm.Get(zako).Position);
            Assert.GreaterOrEqual(d, s.Deka.BodyRadius + s.Zako.BodyRadius - 0.05f);
        }

        [Test]
        public void RaycastUsesEachKindsHitSphere()
        {
            SwarmSettings s = Settings;
            var swarm = new EnemySwarm(4, s);
            int boss = swarm.Spawn(new Vector3(0f, 0f, 20f), 0, 0, EnemyKind.Boss);
            Vector3 eye = new Vector3(0f, 1.5f, 0f);
            Assert.IsFalse(swarm.Raycast(eye, Vector3.forward, 100f, out _, out _), "boss is still high up");
            Vector3 sky = swarm.AimPoint(boss) - eye;
            Assert.IsTrue(swarm.Raycast(eye, sky, 100f, out int hit, out _), "but can be shot up there");
            Assert.AreEqual(boss, hit);
            Assert.AreEqual(s.Boss.HitRadius, swarm.HitRadius(boss));
        }

        [Test]
        public void EnemiesFromOutsideWalkInAlongTheirLaneThenStayInTheArena()
        {
            SwarmSettings s = Settings;
            var swarm = new EnemySwarm(2, s);
            // Outside the north gate, off the path's centre line, player off to the east of the plaza.
            int id = swarm.Spawn(new Vector3(1.5f, 0f, 46f), Vector3.forward);
            int inside = swarm.Spawn(new Vector3(0f, 0f, 46f));
            Assert.IsTrue(swarm.Get(id).Entering);
            Assert.AreEqual(46f, swarm.Get(id).Position.z, 1e-3f, "starts where it was put, past the fence");
            Assert.LessOrEqual(swarm.Get(inside).Position.magnitude, s.ArenaRadius + 1e-3f, "no lane: clamped inside as before");

            var contacts = new List<int>();
            Vector3 player = new Vector3(20f, 0f, 0f);
            float maxSide = 0f;
            for (int i = 0; i < 600 && swarm.Get(id).Entering; i++)
            {
                swarm.Step(1f / 60f, player, contacts);
                maxSide = Mathf.Max(maxSide, Mathf.Abs(swarm.Get(id).Position.x));
            }
            Assert.IsFalse(swarm.Get(id).Entering, "made it through the gate");
            Assert.LessOrEqual(maxSide, s.LaneHalfWidth + 1e-3f, "kept to the path instead of cutting the corner through the stalls");

            for (int i = 0; i < 600; i++) swarm.Step(1f / 60f, player, contacts);
            Assert.LessOrEqual(new Vector2(swarm.Get(id).Position.x, swarm.Get(id).Position.z).magnitude, s.ArenaRadius + 1e-3f);
            Assert.Less(Vector3.Distance(swarm.Get(id).Position, player), 3f, "then chases the player like everyone else");
        }

        [Test]
        public void APlayerOutOnAGatePathIsStillReachable()
        {
            SwarmSettings s = Settings;
            var swarm = new EnemySwarm(2, s);
            int behind = swarm.Spawn(new Vector3(0f, 0f, 10f));
            int aside = swarm.Spawn(new Vector3(20f, 0f, 0f));
            var contacts = new List<int>();
            // Up the north gate path, past the robots' fence (stall fronts and gates are at 30-31 m).
            Vector3 player = new Vector3(0f, 0f, s.ArenaRadius + 4f);
            bool reached = false;
            float maxSideOut = 0f;
            for (int i = 0; i < 900 && !reached; i++)
            {
                contacts.Clear();
                swarm.Step(1f / 60f, player, contacts);
                reached = contacts.Contains(behind);
                Vector3 a = swarm.Get(aside).Position;
                if (new Vector2(a.x, a.z).magnitude > s.ArenaRadius + 1e-3f) maxSideOut = Mathf.Max(maxSideOut, Mathf.Abs(a.x));
            }
            Assert.IsTrue(reached, "followed the player up the path");
            Assert.LessOrEqual(maxSideOut, s.LaneHalfWidth + 1e-3f, "past the fence only on the player's line, never through the stalls");
        }

        [Test]
        public void KnockbackCannotThrowAnEnteringEnemyOffItsPath()
        {
            SwarmSettings s = Settings;
            var swarm = new EnemySwarm(1, s);
            int id = swarm.Spawn(new Vector3(0f, 0f, 44f), Vector3.forward);
            swarm.ApplyDamage(id, 0.1f, new Vector3(30f, 0f, 0f));
            var contacts = new List<int>();
            for (int i = 0; i < 30; i++) swarm.Step(1f / 60f, Vector3.zero, contacts);
            Assert.IsTrue(swarm.Get(id).Entering);
            Assert.LessOrEqual(Mathf.Abs(swarm.Get(id).Position.x), s.LaneHalfWidth + 1e-3f);
            Assert.LessOrEqual(swarm.Get(id).Position.magnitude, s.OuterRadius + 1e-3f);
        }
    }
}
