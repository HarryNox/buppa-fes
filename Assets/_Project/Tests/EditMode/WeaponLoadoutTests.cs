using System.Collections.Generic;
using BuppaFes.Combat;
using NUnit.Framework;

namespace BuppaFes.Tests
{
    public class WeaponLoadoutTests
    {
        [Test]
        public void StartsWithTheMachineGunAndNoTimer()
        {
            var l = new WeaponLoadout(12f, 3f);
            Assert.AreEqual(WeaponKind.MachineGun, l.Current);
            Assert.IsFalse(l.IsTimed);
            l.Tick(100f);
            Assert.AreEqual(WeaponKind.MachineGun, l.Current, "the starting gun never runs out");
        }

        [Test]
        public void CrateWeaponLastsTheDurationThenTheMachineGunReturns()
        {
            var l = new WeaponLoadout(12f, 3f);
            var changes = new List<(WeaponKind, bool)>();
            l.Changed += (k, expired) => changes.Add((k, expired));

            l.Pickup(WeaponKind.Rocket);
            Assert.AreEqual(WeaponKind.Rocket, l.Current);
            Assert.AreEqual(12f, l.Remaining, 1e-5f);
            Assert.AreEqual(1f, l.Remaining01, 1e-5f);

            for (int i = 0; i < 119; i++) l.Tick(0.1f);
            Assert.AreEqual(WeaponKind.Rocket, l.Current, "still held just before 12 s");

            l.Tick(0.2f);
            Assert.AreEqual(WeaponKind.MachineGun, l.Current);
            Assert.AreEqual(0f, l.Remaining);
            CollectionAssert.AreEqual(new[] { (WeaponKind.Rocket, false), (WeaponKind.MachineGun, true) }, changes);
        }

        [Test]
        public void WarningCountsDownThreeTwoOneExactlyOnce()
        {
            var l = new WeaponLoadout(12f, 3f);
            var ticks = new List<int>();
            l.WarningTick += s => ticks.Add(s);
            l.Pickup(WeaponKind.Laser);

            for (int i = 0; i < 8; i++) l.Tick(1f);
            Assert.IsEmpty(ticks, "no warning while more than 3 s remain");
            Assert.IsFalse(l.IsWarning);

            for (int i = 0; i < 41; i++) l.Tick(0.1f); // 41: float steps of 0.1 do not add up to exactly 4
            CollectionAssert.AreEqual(new[] { 3, 2, 1 }, ticks);
            Assert.AreEqual(WeaponKind.MachineGun, l.Current);
        }

        [Test]
        public void ALongFrameStillRaisesEveryWarning()
        {
            var l = new WeaponLoadout(12f, 3f);
            var ticks = new List<int>();
            l.WarningTick += s => ticks.Add(s);
            l.Pickup(WeaponKind.Shotgun);

            l.Tick(10.5f); // 1.5 s left: crossed 3 and 2 in one frame
            CollectionAssert.AreEqual(new[] { 3, 2 }, ticks);
            Assert.IsTrue(l.IsWarning);
        }

        [Test]
        public void PickingUpAnotherCrateSwapsWithAFullTimer()
        {
            var l = new WeaponLoadout(12f, 3f);
            l.Pickup(WeaponKind.Shotgun);
            l.Tick(10f);
            Assert.IsTrue(l.IsWarning);

            var ticks = new List<int>();
            l.WarningTick += s => ticks.Add(s);
            l.Pickup(WeaponKind.Hanabi);
            Assert.AreEqual(WeaponKind.Hanabi, l.Current);
            Assert.AreEqual(12f, l.Remaining, 1e-5f);
            Assert.IsFalse(l.IsWarning);

            l.Tick(11.9f);
            CollectionAssert.AreEqual(new[] { 3, 2, 1 }, ticks, "countdown re-arms for the new gun");
        }

        [Test]
        public void SameWeaponAgainRefreshesTheTimerWithoutAChangeEvent()
        {
            var l = new WeaponLoadout(12f, 3f);
            int changes = 0;
            l.Pickup(WeaponKind.Laser);
            l.Changed += (k, e) => changes++;
            l.Tick(7f);

            l.Pickup(WeaponKind.Laser);
            Assert.AreEqual(12f, l.Remaining, 1e-5f);
            Assert.AreEqual(0, changes);
        }

        [Test]
        public void ResetGoesBackToTheMachineGun()
        {
            var l = new WeaponLoadout(12f, 3f);
            l.Pickup(WeaponKind.Rocket);
            bool expired = true;
            l.Changed += (k, e) => expired = e;
            l.Reset();
            Assert.AreEqual(WeaponKind.MachineGun, l.Current);
            Assert.IsFalse(expired, "a reset is not a time-out");
        }

        [Test]
        public void ZeroOrNegativeFramesAreIgnored()
        {
            var l = new WeaponLoadout(12f, 3f);
            l.Pickup(WeaponKind.Rocket);
            l.Tick(0f);
            l.Tick(-5f);
            l.Tick(float.NaN);
            Assert.AreEqual(12f, l.Remaining, 1e-5f);
        }
    }
}
