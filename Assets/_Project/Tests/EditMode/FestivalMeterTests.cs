using System.Collections.Generic;
using BuppaFes.Festival;
using NUnit.Framework;

namespace BuppaFes.Tests
{
    public class FestivalMeterTests
    {
        static FestivalMeter NewMeter()
        {
            FestivalSettings s = FestivalSettings.Default;
            s.KillsToFillGauge = 10;
            s.FeverThreshold = 20;
            s.FeverRearm = 15;
            s.FeverDuration = 5f;
            s.FeverExtendPerKill = 0.1f;
            s.FeverMaxRemaining = 6f;
            s.ComboGrace = 2f;
            s.ComboDrainRate = 0.25f;
            s.ComboDrainMin = 2f;
            s.HurtKeep = 0.7f;
            s.ComboStepEvery = 5;
            return new FestivalMeter(s);
        }

        static void Kill(FestivalMeter m, int n, bool bomb = false)
        {
            for (int i = 0; i < n; i++) m.RegisterKill(bomb);
        }

        // ------------------------------------------------------------------ gauge

        [Test]
        public void KillsFillTheGaugeAndAnnounceItOnce()
        {
            FestivalMeter m = NewMeter();
            int filled = 0;
            m.GaugeFilled += () => filled++;

            Kill(m, 5);
            Assert.AreEqual(0.5f, m.Gauge01, 1e-4f);
            Assert.IsFalse(m.IsGaugeFull);

            Kill(m, 5);
            Assert.IsTrue(m.IsGaugeFull);
            Kill(m, 10);
            Assert.AreEqual(1f, m.Gauge01);
            Assert.AreEqual(1, filled, "full is announced once, not on every kill after");
        }

        [Test]
        public void BombNeedsAFullGaugeAndEmptiesIt()
        {
            FestivalMeter m = NewMeter();
            Kill(m, 9);
            float before = m.Gauge01;
            Assert.IsFalse(m.TryUseBomb(), "not full yet");
            Assert.AreEqual(before, m.Gauge01, "a refused bomb costs nothing");
            Assert.IsFalse(m.BombActive);

            Kill(m, 1);
            Assert.IsTrue(m.TryUseBomb());
            Assert.AreEqual(0f, m.Gauge01);
            Assert.IsTrue(m.BombActive);

            m.FillGauge();
            Assert.IsFalse(m.TryUseBomb(), "only one bomb at a time");
            m.FinishBomb();
            Assert.IsTrue(m.TryUseBomb());
        }

        [Test]
        public void BombKillsRaiseTheComboButNeverRefillTheGauge()
        {
            FestivalMeter m = NewMeter();
            m.FillGauge();
            Assert.IsTrue(m.TryUseBomb());
            Kill(m, 15, bomb: true);
            Assert.AreEqual(0f, m.Gauge01);
            Assert.AreEqual(15, m.Combo);
        }

        [Test]
        public void FeverFillsTheGaugeFaster()
        {
            FestivalMeter m = NewMeter();
            Kill(m, 20); // reaches fever (threshold 20); the gauge filled on the way
            Assert.IsTrue(m.IsFever);
            Assert.IsTrue(m.TryUseBomb());
            m.FinishBomb();
            Kill(m, 1);
            Assert.AreEqual(0.1f * m.Settings.FeverGaugeBoost, m.Gauge01, 1e-4f);
        }

        // ------------------------------------------------------------------ combo

        [Test]
        public void HurtShrinksTheComboButNeverBreaksIt()
        {
            FestivalMeter m = NewMeter();
            Kill(m, 40);
            m.RegisterHurt();
            Assert.AreEqual(28, m.Combo, "keeps 70%");

            for (int i = 0; i < 30; i++) m.RegisterHurt();
            Assert.AreEqual(1, m.Combo, "a chain of slams still leaves the combo alive");
            Assert.AreEqual(40, m.MaxCombo);

            var fresh = NewMeter();
            fresh.RegisterHurt();
            Assert.AreEqual(0, fresh.Combo, "no combo, nothing to lose");
        }

        [Test]
        public void IdleComboDrainsAfterTheGraceTime()
        {
            FestivalMeter m = NewMeter();
            Kill(m, 12);
            m.Tick(1.9f);
            Assert.AreEqual(12, m.Combo, "inside the grace time");

            m.Tick(0.2f);
            m.Tick(1f);
            Assert.Less(m.Combo, 12);
            Assert.Greater(m.Combo, 0, "drains gradually, not all at once");

            for (int i = 0; i < 100; i++) m.Tick(0.1f);
            Assert.AreEqual(0, m.Combo);
        }

        [Test]
        public void AKillRestartsTheGraceTime()
        {
            FestivalMeter m = NewMeter();
            Kill(m, 5);
            m.Tick(1.5f);
            Kill(m, 1);
            m.Tick(1.5f);
            Assert.AreEqual(6, m.Combo);
            Assert.Greater(m.ComboHold01, 0f);
        }

        [Test]
        public void ComboStepsRiseEveryFiveAndCapAtEight()
        {
            FestivalMeter m = NewMeter();
            m.Settings.FeverThreshold = 1000;
            m.Reset();
            var steps = new List<int>();
            var milestones = new List<int>();
            m.ComboStep += s => steps.Add(s);
            m.Milestone += (c, t) => milestones.Add(c);

            Kill(m, 60);
            // 5, 15, 20, 30, 35, 40, 45, 55, 60 step (10, 25, 50 are milestones instead).
            CollectionAssert.AreEqual(new[] { 1, 3, 4, 6, 7, 8, 8, 8, 8 }, steps);
            CollectionAssert.AreEqual(new[] { 10, 25, 50 }, milestones);
        }

        // ------------------------------------------------------------------ milestones

        [Test]
        public void MilestonesAndTheirJingleTier()
        {
            CollectionAssert.AreEqual(new[] { 0, 10, 10, 25, 50, 75, 100, 100, 150, 200, 250 },
                new[] { 9, 10, 24, 25, 50, 75, 100, 149, 150, 200, 299 }.ConvertAll(FestivalMeter.HighestMilestoneAtOrBelow));
            Assert.AreEqual(0, FestivalMeter.MilestoneTier(10));
            Assert.AreEqual(0, FestivalMeter.MilestoneTier(75));
            Assert.AreEqual(1, FestivalMeter.MilestoneTier(50));
            Assert.AreEqual(1, FestivalMeter.MilestoneTier(150));
            Assert.AreEqual(2, FestivalMeter.MilestoneTier(100));
            Assert.AreEqual(2, FestivalMeter.MilestoneTier(300));
        }

        [Test]
        public void AMilestoneRingsOncePerChainEvenIfTheComboDipsBelowIt()
        {
            FestivalMeter m = NewMeter();
            m.Settings.FeverThreshold = 1000;
            m.Reset();
            var hits = new List<int>();
            m.Milestone += (c, t) => hits.Add(c);

            Kill(m, 12);
            m.RegisterHurt(); // 12 -> 8
            Kill(m, 4);       // back past 10
            CollectionAssert.AreEqual(new[] { 10 }, hits);

            for (int i = 0; i < 100; i++) m.Tick(0.1f); // chain broken
            Kill(m, 10);
            CollectionAssert.AreEqual(new[] { 10, 10 }, hits, "a new chain rings it again");
        }

        [Test]
        public void BombKillsDoNotRingEveryMilestoneOnTheWay()
        {
            FestivalMeter m = NewMeter();
            m.Settings.FeverThreshold = 1000;
            m.Reset();
            int rings = 0;
            m.Milestone += (c, t) => rings++;
            m.ComboStep += s => rings++;
            Kill(m, 80, bomb: true);
            Assert.AreEqual(0, rings);
            Kill(m, 20); // 100 next
            Assert.AreEqual(1 + 3, rings, "100 milestone + steps at 85, 90, 95");
        }

        // ------------------------------------------------------------------ fever

        [Test]
        public void FeverStartsAtTheThresholdAndEndsAfterItsDuration()
        {
            FestivalMeter m = NewMeter();
            int started = 0, ended = 0;
            m.FeverStarted += () => started++;
            m.FeverEnded += () => ended++;

            Kill(m, 19);
            Assert.IsFalse(m.IsFever);
            Kill(m, 1);
            Assert.IsTrue(m.IsFever);
            Assert.AreEqual(1, started);
            Assert.AreEqual(5f, m.FeverRemaining, 1e-4f);

            m.Tick(4.9f);
            Assert.IsTrue(m.IsFever);
            Assert.AreEqual(20, m.Combo, "the combo holds during fever");
            m.Tick(0.2f);
            Assert.IsFalse(m.IsFever);
            Assert.AreEqual(1, ended);
        }

        [Test]
        public void KillsExtendFeverUpToTheCap()
        {
            FestivalMeter m = NewMeter();
            Kill(m, 20);
            Kill(m, 5);
            Assert.AreEqual(5.5f, m.FeverRemaining, 1e-4f);
            Kill(m, 50);
            Assert.AreEqual(6f, m.FeverRemaining, 1e-4f);
        }

        [Test]
        public void TheNextFeverNeedsTheComboToClimbAgain()
        {
            FestivalMeter m = NewMeter();
            int started = 0;
            m.FeverStarted += () => started++;
            Kill(m, 20);
            m.Tick(10f);
            Assert.IsFalse(m.IsFever);
            Assert.AreEqual(35, m.NextFeverAt, "combo 20 + rearm 15");

            Kill(m, 14);
            Assert.IsFalse(m.IsFever);
            Kill(m, 1);
            Assert.IsTrue(m.IsFever);
            Assert.AreEqual(2, started);
        }

        [Test]
        public void FeverWaitsForTheBombShowToFinish()
        {
            FestivalMeter m = NewMeter();
            m.FillGauge();
            Assert.IsTrue(m.TryUseBomb());
            Kill(m, 30, bomb: true);
            Assert.IsFalse(m.IsFever, "no fever banner on top of the bomb");
            m.FinishBomb();
            Assert.IsTrue(m.IsFever, "the bomb's kills earned it");
        }

        [Test]
        public void EndFeverStopsItAtOnce()
        {
            FestivalMeter m = NewMeter();
            Kill(m, 20);
            m.EndFever();
            Assert.IsFalse(m.IsFever);
            Assert.AreEqual(0f, m.FeverRemaining);
        }

        [Test]
        public void AClosedRunNeverStartsTheFeverABombWasHoldingBack()
        {
            // Game over in the middle of the bomb's show: its kills had earned a fever that was
            // waiting for the show to end. The show still finishes behind the result screen.
            FestivalMeter m = NewMeter();
            int started = 0;
            m.FeverStarted += () => started++;
            m.FillGauge();
            Assert.IsTrue(m.TryUseBomb());
            Kill(m, 30, bomb: true);
            m.Close();
            m.FinishBomb();
            Kill(m, 30);
            Assert.IsFalse(m.IsFever);
            Assert.AreEqual(0, started);
        }

        [Test]
        public void CloseEndsARunningFever()
        {
            FestivalMeter m = NewMeter();
            int ended = 0;
            m.FeverEnded += () => ended++;
            Kill(m, 20);
            Assert.IsTrue(m.IsFever);
            m.Close();
            Assert.IsFalse(m.IsFever);
            Assert.AreEqual(1, ended);
            Assert.IsTrue(m.IsClosed);
        }

        [Test]
        public void ResetClearsEverything()
        {
            FestivalMeter m = NewMeter();
            Kill(m, 25);
            m.FillGauge();
            m.TryUseBomb();
            m.Reset();
            Assert.AreEqual(0, m.Combo);
            Assert.AreEqual(0, m.MaxCombo);
            Assert.AreEqual(0f, m.Gauge01);
            Assert.IsFalse(m.IsFever);
            Assert.IsFalse(m.BombActive);
            Assert.AreEqual(20, m.NextFeverAt);
        }
    }

    static class ListExtensions
    {
        public static int[] ConvertAll(this int[] values, System.Func<int, int> f)
        {
            var r = new int[values.Length];
            for (int i = 0; i < values.Length; i++) r[i] = f(values[i]);
            return r;
        }
    }
}
