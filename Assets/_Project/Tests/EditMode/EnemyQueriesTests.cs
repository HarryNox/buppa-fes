using BuppaFes.Combat;
using BuppaFes.Enemies;
using NUnit.Framework;
using UnityEngine;

namespace BuppaFes.Tests
{
    /// <summary>Shape queries behind the area weapons (rocket / hanabi blast, shotgun cone, laser beam).</summary>
    public class EnemyQueriesTests
    {
        EnemySwarm _swarm;
        readonly int[] _ids = new int[256];
        readonly float[] _vals = new float[256];

        [SetUp]
        public void Make()
        {
            _swarm = new EnemySwarm(256, SwarmSettings.Default, seed: 4);
        }

        float HitR => _swarm.Settings.HitRadius;
        float AimH => _swarm.Settings.AimHeight;

        bool Contains(int n, int id)
        {
            for (int i = 0; i < n; i++) if (_ids[i] == id) return true;
            return false;
        }

        float ValueOf(int n, int id)
        {
            for (int i = 0; i < n; i++) if (_ids[i] == id) return _vals[i];
            return float.NaN;
        }

        // ------------------------------------------------------------------ sphere

        [Test]
        public void SphereCatchesEveryBodyTouchingTheBlast()
        {
            Vector3 c = new Vector3(0f, AimH, 10f);
            int center = _swarm.Spawn(new Vector3(0f, 0f, 10f));
            int mid = _swarm.Spawn(new Vector3(3f, 0f, 10f));
            int edge = _swarm.Spawn(new Vector3(0f, 0f, 10f + 5f + HitR * 0.9f)); // body overlaps the 5 m edge
            int outside = _swarm.Spawn(new Vector3(-5f - HitR - 0.2f, 0f, 10f));

            int n = EnemyQueries.Sphere(_swarm, c, 5f, _ids, _vals);

            Assert.AreEqual(3, n);
            Assert.IsTrue(Contains(n, center));
            Assert.IsTrue(Contains(n, mid));
            Assert.IsTrue(Contains(n, edge));
            Assert.IsFalse(Contains(n, outside));
            Assert.AreEqual(0f, ValueOf(n, center), 1e-4f, "center is t = 0");
            Assert.That(ValueOf(n, mid), Is.InRange(0.3f, 0.5f));
            Assert.Greater(ValueOf(n, edge), ValueOf(n, mid), "falloff grows with distance");
        }

        [Test]
        public void SphereWithNoEnemiesOrZeroRadiusFindsNothing()
        {
            Assert.AreEqual(0, EnemyQueries.Sphere(_swarm, Vector3.zero, 5f, _ids, _vals));
            _swarm.Spawn(Vector3.zero);
            Assert.AreEqual(0, EnemyQueries.Sphere(_swarm, Vector3.zero, 0f, _ids, _vals));
        }

        [Test]
        public void SphereNeverWritesPastTheBuffer()
        {
            for (int i = 0; i < 40; i++) _swarm.Spawn(new Vector3((i % 8) * 0.5f, 0f, (i / 8) * 0.5f));
            var ids = new int[10];
            var vals = new float[10];
            Assert.AreEqual(10, EnemyQueries.Sphere(_swarm, new Vector3(2f, AimH, 1f), 20f, ids, vals));
        }

        // ------------------------------------------------------------------ cone

        [Test]
        public void ConeHitsTheCrowdInFrontOnly()
        {
            Vector3 eye = new Vector3(0f, AimH, 0f);
            int near = _swarm.Spawn(new Vector3(0.5f, 0f, 3f));
            int far = _swarm.Spawn(new Vector3(-2f, 0f, 15f));       // ~7.6 deg off axis
            int wide = _swarm.Spawn(new Vector3(10f, 0f, 10f));      // 45 deg off axis
            int behind = _swarm.Spawn(new Vector3(0f, 0f, -4f));
            int tooFar = _swarm.Spawn(new Vector3(0f, 0f, 25f));

            int n = EnemyQueries.Cone(_swarm, eye, Vector3.forward, 20f, 12f, _ids, _vals);

            Assert.IsTrue(Contains(n, near));
            Assert.IsTrue(Contains(n, far));
            Assert.IsFalse(Contains(n, wide));
            Assert.IsFalse(Contains(n, behind));
            Assert.IsFalse(Contains(n, tooFar));
            Assert.AreEqual(3f, ValueOf(n, near), 1e-3f, "distance along the axis");
            Assert.AreEqual(15f, ValueOf(n, far), 1e-3f);
        }

        [Test]
        public void ConeCountsARowSideBySide()
        {
            // A whole rank 8 m ahead, 1.4 m apart: a 12 deg cone covers ~1.7 m either side plus the bodies.
            int inside = 0;
            for (int x = -5; x <= 5; x++)
            {
                _swarm.Spawn(new Vector3(x * 1.4f, 0f, 8f));
                if (Mathf.Abs(x * 1.4f) <= 8f * Mathf.Tan(12f * Mathf.Deg2Rad) + HitR) inside++;
            }
            int n = EnemyQueries.Cone(_swarm, new Vector3(0f, AimH, 0f), Vector3.forward, 20f, 12f, _ids, _vals);
            Assert.AreEqual(inside, n);
            Assert.GreaterOrEqual(n, 3);
        }

        // ------------------------------------------------------------------ beam

        [Test]
        public void BeamPiercesEveryRobotOnTheLine()
        {
            var row = new int[8];
            for (int i = 0; i < row.Length; i++) row[i] = _swarm.Spawn(new Vector3(0.3f * (i % 2), 0f, 4f + i * 2.5f));
            int side = _swarm.Spawn(new Vector3(3f, 0f, 10f));
            int behind = _swarm.Spawn(new Vector3(0f, 0f, -3f));

            int n = EnemyQueries.Beam(_swarm, new Vector3(0f, AimH, 0f), Vector3.forward, 60f, 0.45f, _ids, _vals);

            Assert.AreEqual(row.Length, n, "a beam goes through all of them, not just the first");
            foreach (int id in row) Assert.IsTrue(Contains(n, id));
            Assert.IsFalse(Contains(n, side));
            Assert.IsFalse(Contains(n, behind));
        }

        [Test]
        public void BeamStopsWhereItIsBlocked()
        {
            int nearer = _swarm.Spawn(new Vector3(0f, 0f, 5f));
            int beyond = _swarm.Spawn(new Vector3(0f, 0f, 20f));
            int n = EnemyQueries.Beam(_swarm, new Vector3(0f, AimH, 0f), Vector3.forward, 12f, 0.45f, _ids, _vals);
            Assert.AreEqual(1, n);
            Assert.IsTrue(Contains(n, nearer));
            Assert.IsFalse(Contains(n, beyond));
        }

        [Test]
        public void FalloffIsLinearAndClamped()
        {
            Assert.AreEqual(10f, EnemyQueries.Falloff(0f, 10f, 3f), 1e-5f);
            Assert.AreEqual(6.5f, EnemyQueries.Falloff(0.5f, 10f, 3f), 1e-5f);
            Assert.AreEqual(3f, EnemyQueries.Falloff(1f, 10f, 3f), 1e-5f);
            Assert.AreEqual(3f, EnemyQueries.Falloff(7f, 10f, 3f), 1e-5f);
            Assert.AreEqual(10f, EnemyQueries.Falloff(-1f, 10f, 3f), 1e-5f);
        }
    }
}
