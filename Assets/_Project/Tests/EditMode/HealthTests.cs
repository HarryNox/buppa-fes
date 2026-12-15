using System;
using BuppaFes.Combat;
using NUnit.Framework;

namespace BuppaFes.Tests
{
    public class HealthTests
    {
        [Test]
        public void StartsFull()
        {
            var h = new Health(100f);
            Assert.AreEqual(100f, h.Current);
            Assert.AreEqual(1f, h.Normalized);
            Assert.IsFalse(h.IsDead);
        }

        [Test]
        public void DamageReducesHealthAndReportsAppliedAmount()
        {
            var h = new Health(100f);
            float reported = 0f;
            h.Damaged += d => reported = d;

            Assert.AreEqual(30f, h.TakeDamage(30f));
            Assert.AreEqual(70f, h.Current);
            Assert.AreEqual(30f, reported);
        }

        [Test]
        public void OverkillClampsToZeroAndDiesExactlyOnce()
        {
            var h = new Health(10f);
            int deaths = 0;
            h.Died += () => deaths++;

            Assert.AreEqual(10f, h.TakeDamage(999f));
            Assert.AreEqual(0f, h.Current);
            Assert.IsTrue(h.IsDead);
            Assert.AreEqual(0f, h.TakeDamage(5f), "dead targets take no more damage");
            Assert.AreEqual(1, deaths);
        }

        [TestCase(0f)]
        [TestCase(-5f)]
        [TestCase(float.NaN)]
        public void NonPositiveDamageIsIgnored(float amount)
        {
            var h = new Health(10f);
            Assert.AreEqual(0f, h.TakeDamage(amount));
            Assert.AreEqual(10f, h.Current);
        }

        [Test]
        public void HealClampsToMaxAndCannotReviveTheDead()
        {
            var h = new Health(100f);
            h.TakeDamage(10f);
            Assert.AreEqual(10f, h.Heal(50f));
            Assert.AreEqual(100f, h.Current);
            Assert.AreEqual(0f, h.Heal(5f), "already full");

            h.TakeDamage(100f);
            Assert.AreEqual(0f, h.Heal(50f));
            Assert.IsTrue(h.IsDead);
        }

        [Test]
        public void ResetRestoresAndValidates()
        {
            var h = new Health(10f);
            h.TakeDamage(10f);
            h.Reset(20f);
            Assert.AreEqual(20f, h.Current);
            Assert.IsFalse(h.IsDead);
            Assert.Throws<ArgumentOutOfRangeException>(() => h.Reset(0f));
        }
    }
}
