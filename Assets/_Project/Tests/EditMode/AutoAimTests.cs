using BuppaFes.Combat;
using NUnit.Framework;
using UnityEngine;

namespace BuppaFes.Tests
{
    public class AutoAimTests
    {
        static readonly AutoAimSettings Settings = new AutoAimSettings
        {
            ConeAngle = 6f,
            Strength = 1f,
            MaxDistance = 50f,
            DistanceWeight = 0f,
        };

        static Vector3 PointAtAngle(float degrees, float distance) =>
            Quaternion.Euler(0f, degrees, 0f) * Vector3.forward * distance;

        [Test]
        public void NoTargetsLeavesDirectionUnchanged()
        {
            Vector3 dir = AutoAim.Adjust(Settings, Vector3.zero, Vector3.forward * 3f, new Vector3[0], 0, out int chosen);
            Assert.AreEqual(-1, chosen);
            Assert.That(Vector3.Angle(dir, Vector3.forward), Is.LessThan(1e-3f));
            Assert.AreEqual(1f, dir.magnitude, 1e-5f, "result is normalized");
        }

        [Test]
        public void TargetInsideConeBendsTheShot()
        {
            var targets = new[] { PointAtAngle(4f, 10f) };
            Vector3 dir = AutoAim.Adjust(Settings, Vector3.zero, Vector3.forward, targets, 1, out int chosen);
            Assert.AreEqual(0, chosen);
            Assert.That(Vector3.Angle(dir, targets[0]), Is.LessThan(0.01f));
        }

        [Test]
        public void TargetOutsideConeIsIgnored()
        {
            var targets = new[] { PointAtAngle(9f, 10f) };
            Vector3 dir = AutoAim.Adjust(Settings, Vector3.zero, Vector3.forward, targets, 1, out int chosen);
            Assert.AreEqual(-1, chosen);
            Assert.That(Vector3.Angle(dir, Vector3.forward), Is.LessThan(1e-3f));
        }

        [Test]
        public void TargetsBehindOrTooFarAreIgnored()
        {
            var targets = new[] { new Vector3(0f, 0f, -10f), PointAtAngle(1f, 80f) };
            AutoAim.Adjust(Settings, Vector3.zero, Vector3.forward, targets, 2, out int chosen);
            Assert.AreEqual(-1, chosen);
        }

        [Test]
        public void PicksTheTargetClosestToTheCrosshair()
        {
            var targets = new[] { PointAtAngle(5f, 10f), PointAtAngle(-2f, 20f), PointAtAngle(3f, 5f) };
            AutoAim.Adjust(Settings, Vector3.zero, Vector3.forward, targets, 3, out int chosen);
            Assert.AreEqual(1, chosen);
        }

        [Test]
        public void DistanceWeightPrefersNearerTargets()
        {
            AutoAimSettings s = Settings;
            s.DistanceWeight = 0.9f;
            var targets = new[] { PointAtAngle(1f, 45f), PointAtAngle(4f, 5f) };
            AutoAim.Adjust(s, Vector3.zero, Vector3.forward, targets, 2, out int chosen);
            Assert.AreEqual(1, chosen);
        }

        [Test]
        public void StrengthIsAWeakPull()
        {
            AutoAimSettings s = Settings;
            s.Strength = 0.5f;
            var targets = new[] { PointAtAngle(4f, 10f) };
            Vector3 dir = AutoAim.Adjust(s, Vector3.zero, Vector3.forward, targets, 1, out _);
            Assert.AreEqual(2f, Vector3.Angle(Vector3.forward, dir), 0.05f);

            s.Strength = 0f;
            dir = AutoAim.Adjust(s, Vector3.zero, Vector3.forward, targets, 1, out int chosen);
            Assert.AreEqual(-1, chosen, "zero strength disables assist");
            Assert.That(Vector3.Angle(dir, Vector3.forward), Is.LessThan(1e-3f));
        }

        [Test]
        public void CountLimitsWhichTargetsAreRead()
        {
            var targets = new[] { PointAtAngle(20f, 10f), PointAtAngle(1f, 10f) };
            AutoAim.Adjust(Settings, Vector3.zero, Vector3.forward, targets, 1, out int chosen);
            Assert.AreEqual(-1, chosen, "second target lies beyond count");
        }
    }
}
