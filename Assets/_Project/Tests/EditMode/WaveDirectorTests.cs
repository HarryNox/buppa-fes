using BuppaFes.Waves;
using NUnit.Framework;

namespace BuppaFes.Tests
{
    public class WaveDirectorTests
    {
        static WaveSettings Small => new WaveSettings
        {
            Intermission = 1f,
            BaseCount = 5,
            CountPerWave = 3,
            BaseConcurrent = 3,
            ConcurrentPerWave = 1,
            MaxConcurrent = 10,
            BaseSpawnRate = 10f,
            SpawnRatePerWave = 5f,
            MaxSpawnRate = 100f,
        };

        [Test]
        public void IdleUntilStarted()
        {
            var d = new WaveDirector(Small);
            Assert.AreEqual(WavePhase.Idle, d.Phase);
            Assert.AreEqual(0, d.Tick(10f, 0));
        }

        [Test]
        public void IntermissionThenWaveOne()
        {
            var d = new WaveDirector(Small);
            int started = 0;
            d.WaveStarted += w => started = w;
            d.Start();

            Assert.AreEqual(WavePhase.Intermission, d.Phase);
            Assert.AreEqual(0, d.Tick(0.5f, 0));
            Assert.AreEqual(0, started);
            d.Tick(0.6f, 0);
            Assert.AreEqual(WavePhase.Active, d.Phase);
            Assert.AreEqual(1, d.Wave);
            Assert.AreEqual(1, started);
            Assert.AreEqual(5, d.TotalThisWave);
        }

        [Test]
        public void RespectsConcurrentCapAndTotal()
        {
            var d = new WaveDirector(Small);
            d.Start();
            d.Tick(1.1f, 0);

            int alive = 0;
            alive += d.Tick(1f, alive);
            Assert.AreEqual(3, alive, "capped at BaseConcurrent");
            Assert.AreEqual(0, d.Tick(1f, alive), "arena full");

            d.NotifyKilled();
            d.NotifyKilled();
            alive -= 2;
            alive += d.Tick(1f, alive);
            Assert.AreEqual(3, alive);
            Assert.AreEqual(5, d.SpawnedThisWave, "never exceeds the wave total");
            Assert.AreEqual(0, d.Tick(1f, 0));
        }

        [Test]
        public void SpawnRateLimitsBursts()
        {
            WaveSettings s = Small;
            s.BaseConcurrent = 100;
            s.BaseCount = 100;
            s.BaseSpawnRate = 4f;
            var d = new WaveDirector(s);
            d.Start();
            d.Tick(1.1f, 0); // wave 1 begins, 1 spawn banked
            int spawned = d.Tick(0.5f, 0);
            Assert.AreEqual(3, spawned, "1 banked + 4/s * 0.5s");
        }

        [Test]
        public void ClearingAWaveAdvancesAfterIntermission()
        {
            var d = new WaveDirector(Small);
            int cleared = 0;
            d.WaveCleared += w => cleared = w;
            d.Start();
            d.Tick(1.1f, 0);

            int alive = 0;
            int killed = 0;
            while (killed < 5)
            {
                alive += d.Tick(1f, alive);
                while (alive > 0)
                {
                    d.NotifyKilled();
                    alive--;
                    killed++;
                }
            }

            Assert.AreEqual(1, cleared);
            Assert.AreEqual(WavePhase.Intermission, d.Phase);
            d.Tick(1.1f, 0);
            Assert.AreEqual(2, d.Wave);
            Assert.AreEqual(8, d.TotalThisWave);
        }

        [Test]
        public void KillsBeyondSpawnedAreIgnored()
        {
            var d = new WaveDirector(Small);
            d.Start();
            d.Tick(1.1f, 0);
            d.NotifyKilled();
            Assert.AreEqual(0, d.KilledThisWave);
        }

        [Test]
        public void DifficultyGrowsAndCaps()
        {
            WaveSettings s = WaveSettings.Default;
            for (int w = 1; w < 30; w++)
            {
                Assert.GreaterOrEqual(WaveDirector.CountForWave(s, w + 1), WaveDirector.CountForWave(s, w));
                Assert.GreaterOrEqual(WaveDirector.ConcurrentForWave(s, w + 1), WaveDirector.ConcurrentForWave(s, w));
                Assert.LessOrEqual(WaveDirector.ConcurrentForWave(s, w), s.MaxConcurrent);
                Assert.LessOrEqual(WaveDirector.SpawnRateForWave(s, w), s.MaxSpawnRate);
            }
            Assert.GreaterOrEqual(WaveDirector.ConcurrentForWave(s, 5), 100, "100+ robots on screen by wave 5");
        }
    }
}
