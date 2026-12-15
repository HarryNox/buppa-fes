using BuppaFes.Feedback;
using NUnit.Framework;

namespace BuppaFes.Tests
{
    public class HitStopTimerTests
    {
        static HitStopTimer NewTimer() => new HitStopTimer { FrozenScale = 0.02f, MinInterval = 0.1f };

        [Test]
        public void IdleRunsAtNormalSpeed()
        {
            Assert.AreEqual(1f, NewTimer().Tick(0.016f));
        }

        [Test]
        public void FreezesForTheRequestedDurationThenResumes()
        {
            HitStopTimer t = NewTimer();
            Assert.IsTrue(t.Request(0.05f));
            Assert.AreEqual(0.02f, t.Tick(0.02f), 1e-6f);
            Assert.AreEqual(0.02f, t.Tick(0.02f), 1e-6f);
            Assert.AreEqual(0.02f, t.Tick(0.02f), 1e-6f, "frame that consumes the last 10 ms");
            Assert.IsFalse(t.IsActive);
            Assert.AreEqual(1f, t.Tick(0.02f));
        }

        [Test]
        public void LongFrameStillGetsOneFrozenFrame()
        {
            HitStopTimer t = NewTimer();
            t.Request(0.04f);
            Assert.AreEqual(0.02f, t.Tick(0.2f), 1e-6f);
            Assert.AreEqual(1f, t.Tick(0.016f));
        }

        [Test]
        public void RequestsDoNotStackButCanExtend()
        {
            HitStopTimer t = NewTimer();
            t.Request(0.05f);
            Assert.IsFalse(t.Request(0.03f), "shorter than remaining");
            Assert.AreEqual(0.05f, t.Remaining, 1e-6f);
            Assert.IsTrue(t.Request(0.08f));
            Assert.AreEqual(0.08f, t.Remaining, 1e-6f);
        }

        [Test]
        public void MinIntervalPreventsSlideshowDuringRapidKills()
        {
            HitStopTimer t = NewTimer();
            t.Request(0.04f);
            t.Tick(0.05f); // freeze over, 50 ms since start
            Assert.IsFalse(t.Request(0.04f), "too soon after the previous freeze");
            t.Tick(0.06f); // 110 ms since start
            Assert.IsTrue(t.Request(0.04f));
        }

        [Test]
        public void ForceBypassesMinInterval()
        {
            HitStopTimer t = NewTimer();
            t.Request(0.04f);
            t.Tick(0.05f);
            Assert.IsTrue(t.Request(0.04f, force: true));
        }

        [Test]
        public void CancelAndInvalidInput()
        {
            HitStopTimer t = NewTimer();
            Assert.IsFalse(t.Request(0f));
            Assert.IsFalse(t.Request(-1f));
            t.Request(1f);
            t.Cancel();
            Assert.AreEqual(1f, t.Tick(0.01f));
            Assert.AreEqual(1f, t.Tick(-5f), "negative dt is treated as zero");
        }
    }
}
