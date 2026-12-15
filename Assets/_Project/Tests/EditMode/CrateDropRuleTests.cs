using System.Collections.Generic;
using BuppaFes.Combat;
using NUnit.Framework;

namespace BuppaFes.Tests
{
    public class CrateDropRuleTests
    {
        static CrateDropSettings Always => new CrateDropSettings
        {
            Chance = 1f,
            PityKills = 0,
            FirstDropKills = 0,
            MinInterval = 0f,
            MaxOnField = 5,
        };

        [Test]
        public void NothingDropsBeforeTheFirstFewKills()
        {
            CrateDropSettings s = Always;
            s.FirstDropKills = 6;
            var rule = new CrateDropRule(s, 1);
            for (int i = 0; i < 5; i++) Assert.IsFalse(rule.OnKill(i, 0), $"kill {i + 1}");
            Assert.IsTrue(rule.OnKill(10f, 0), "sixth kill can drop");
        }

        [Test]
        public void PityGuaranteesACrateAfterADrySpell()
        {
            var s = new CrateDropSettings { Chance = 0f, PityKills = 20, FirstDropKills = 0, MinInterval = 0f, MaxOnField = 2 };
            var rule = new CrateDropRule(s, 7);
            for (int i = 0; i < 19; i++) Assert.IsFalse(rule.OnKill(i, 0));
            Assert.IsTrue(rule.OnKill(19f, 0));
            Assert.AreEqual(0, rule.KillsSinceDrop);
        }

        [Test]
        public void MinIntervalAndFieldCapHoldCratesBack()
        {
            CrateDropSettings s = Always;
            s.MinInterval = 3f;
            s.MaxOnField = 2;
            var rule = new CrateDropRule(s, 3);

            Assert.IsTrue(rule.OnKill(0f, 0));
            Assert.IsFalse(rule.OnKill(1f, 1), "too soon after the last crate");
            Assert.IsTrue(rule.OnKill(3.5f, 1));
            Assert.IsFalse(rule.OnKill(10f, 2), "two crates already lying around");
            Assert.IsTrue(rule.OnKill(10f, 1));
        }

        [Test]
        public void DropRateIsRoughlyTheChance()
        {
            var s = new CrateDropSettings { Chance = 0.05f, PityKills = 0, FirstDropKills = 0, MinInterval = 0f, MaxOnField = 99 };
            var rule = new CrateDropRule(s, 12345);
            int drops = 0;
            for (int i = 0; i < 20000; i++) if (rule.OnKill(i, 0)) drops++;
            Assert.That(drops, Is.InRange(800, 1200));
        }

        [Test]
        public void CrateNeverHoldsTheGunInHandOrTheMachineGun()
        {
            var rule = new CrateDropRule(Always, 99);
            foreach (WeaponKind current in new[] { WeaponKind.MachineGun, WeaponKind.Shotgun, WeaponKind.Rocket, WeaponKind.Laser, WeaponKind.Hanabi })
            {
                var seen = new HashSet<WeaponKind>();
                for (int i = 0; i < 400; i++)
                {
                    WeaponKind k = rule.PickWeapon(current);
                    Assert.AreNotEqual(current, k);
                    Assert.AreNotEqual(WeaponKind.MachineGun, k);
                    seen.Add(k);
                }
                int expected = current == WeaponKind.MachineGun ? 4 : 3;
                Assert.AreEqual(expected, seen.Count, $"every other crate weapon comes up while holding {current}");
            }
        }
    }
}
