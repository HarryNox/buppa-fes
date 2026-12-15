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
                // Boss waves trade escorts for the boss, so compare regular waves with regular waves.
                int next = w + 1;
                while (WaveDirector.IsBossWaveNumber(s, next)) next++;
                if (!WaveDirector.IsBossWaveNumber(s, w))
                    Assert.GreaterOrEqual(WaveDirector.CountForWave(s, next), WaveDirector.CountForWave(s, w));
                Assert.GreaterOrEqual(WaveDirector.ConcurrentForWave(s, w + 1), WaveDirector.ConcurrentForWave(s, w));
                Assert.LessOrEqual(WaveDirector.ConcurrentForWave(s, w), s.MaxConcurrent);
                Assert.LessOrEqual(WaveDirector.SpawnRateForWave(s, w), s.MaxSpawnRate);
                Assert.GreaterOrEqual(WaveDirector.SpeedScaleForWave(s, w + 1), WaveDirector.SpeedScaleForWave(s, w));
                Assert.LessOrEqual(WaveDirector.SpeedScaleForWave(s, w), s.MaxSpeedScale);
                Assert.GreaterOrEqual(WaveDirector.DamageScaleForWave(s, w + 1), WaveDirector.DamageScaleForWave(s, w));
                Assert.LessOrEqual(WaveDirector.DamageScaleForWave(s, w), s.MaxDamageScale);
            }
            Assert.GreaterOrEqual(WaveDirector.ConcurrentForWave(s, 5), 100, "100+ robots on screen by wave 5");
        }

        [Test]
        public void KindsArriveOnSchedule()
        {
            WaveSettings s = WaveSettings.Default;
            WaveComposition w1 = WaveDirector.CompositionForWave(s, 1);
            Assert.Greater(w1.Zako, 0);
            Assert.AreEqual(0, w1.Dash + w1.Deka + w1.Boss, "wave 1 is grunts only");

            WaveComposition dash = WaveDirector.CompositionForWave(s, s.DashFromWave);
            Assert.Greater(dash.Dash, 0, "chargers join");
            WaveComposition deka = WaveDirector.CompositionForWave(s, s.DekaFromWave);
            Assert.Greater(deka.Deka, 0, "drum tanks join");

            for (int w = 1; w <= 12; w++)
            {
                WaveComposition c = WaveDirector.CompositionForWave(s, w);
                Assert.AreEqual(w % s.BossEvery == 0 ? 1 : 0, c.Boss, $"wave {w}");
                Assert.LessOrEqual(c.Deka, s.MaxDeka);
            }
        }

        [Test]
        public void FirstWavesHitSofterThenRampAsBefore()
        {
            WaveSettings s = WaveSettings.Default;
            s.EarlyWaves = 2;
            s.EarlyDamageScale = 0.6f;
            Assert.AreEqual(0.6f, WaveDirector.DamageScaleForWave(s, 1), 1e-4f, "wave 1");
            Assert.AreEqual((1f + s.DamagePerWave) * 0.8f, WaveDirector.DamageScaleForWave(s, 2), 1e-4f, "wave 2 is halfway back");
            Assert.AreEqual(1f + s.DamagePerWave * 2f, WaveDirector.DamageScaleForWave(s, 3), 1e-4f, "full ramp from wave 3");

            s.EarlyWaves = 0;
            Assert.AreEqual(1f, WaveDirector.DamageScaleForWave(s, 1), 1e-4f, "off when EarlyWaves is 0");
        }

        [Test]
        public void LongRunsRampFasterFromTheLateWave()
        {
            WaveSettings s = WaveSettings.Default;
            s.MaxDamageScale = 100f;
            s.LateFromWave = 12;
            s.LateDamagePerWave = 0.1f;
            Assert.AreEqual(1f + s.DamagePerWave * 11f, WaveDirector.DamageScaleForWave(s, 12), 1e-4f, "unchanged up to the late wave");
            Assert.AreEqual(1f + s.DamagePerWave * 14f + 0.3f, WaveDirector.DamageScaleForWave(s, 15), 1e-4f, "then 0.1 more per wave");
            s.LateHealCutPerWave = 0.08f;
            s.MinHealScale = 0.25f;
            Assert.AreEqual(1f, WaveDirector.HealScaleForWave(s, 12), 1e-4f, "kills heal in full up to the late wave");
            Assert.AreEqual(1f - 0.24f, WaveDirector.HealScaleForWave(s, 15), 1e-4f, "then a little less each wave");
            Assert.AreEqual(0.25f, WaveDirector.HealScaleForWave(s, 40), 1e-4f, "never below MinHealScale");
            s.LateFromWave = 0;
            Assert.AreEqual(1f + s.DamagePerWave * 14f, WaveDirector.DamageScaleForWave(s, 15), 1e-4f, "off when LateFromWave is 0");
            Assert.AreEqual(1f, WaveDirector.HealScaleForWave(s, 40), 1e-4f);
        }

        [Test]
        public void BossWavesCanLeaveTheChargersOut()
        {
            WaveSettings s = WaveSettings.Default;
            int bossWave = s.BossEvery;
            s.BossWaveDashCut = 1f;
            WaveComposition c = WaveDirector.CompositionForWave(s, bossWave);
            Assert.AreEqual(1, c.Boss);
            Assert.AreEqual(0, c.Dash, "no chargers alongside the boss");
            Assert.Greater(c.Zako, 0, "the escort is still there");

            s.BossWaveDashCut = 0f;
            Assert.Greater(WaveDirector.CompositionForWave(s, bossWave).Dash, 0);
        }

        [Test]
        public void TakeKindHandsOutExactlyTheComposition()
        {
            WaveSettings s = Small;
            s.BaseConcurrent = 1000;
            s.MaxConcurrent = 1000;
            s.BaseCount = 20;
            s.DashFromWave = 1;
            s.DashBase = 7;
            s.DekaFromWave = 1;
            s.DekaBase = 3;
            s.MaxDeka = 10;
            var d = new WaveDirector(s);
            d.Start();
            d.Tick(1.1f, 0);

            WaveComposition c = d.Composition;
            Assert.AreEqual(30, c.Total);
            var counts = new int[4];
            var rng = new System.Random(3);
            int spawned = 0;
            for (int guard = 0; guard < 100 && spawned < c.Total; guard++)
            {
                int n = d.Tick(1f, 0);
                for (int i = 0; i < n; i++) counts[(int)d.TakeKind((float)rng.NextDouble())]++;
                spawned += n;
            }
            Assert.AreEqual(c.Zako, counts[0]);
            Assert.AreEqual(c.Dash, counts[1]);
            Assert.AreEqual(c.Deka, counts[2]);
            Assert.AreEqual(0, d.Tick(1f, 0), "no regular spawns beyond the composition");
        }

        [Test]
        public void BossWaveDropsTheBossAfterTheDelayAndNeedsItKilled()
        {
            WaveSettings s = Small;
            s.BossEvery = 1;
            s.BossEscortScale = 0f; // boss only (composition keeps it non-empty)
            s.BossDelay = 2f;
            s.BossHpPerBoss = 0.5f;
            var d = new WaveDirector(s);
            int cleared = 0;
            d.WaveCleared += w => cleared = w;
            d.Start();
            d.Tick(1.1f, 0);

            Assert.IsTrue(d.IsBossWave);
            Assert.AreEqual(1, d.TotalThisWave);
            Assert.IsFalse(d.BossDue, "telegraphed after a delay");
            Assert.IsFalse(d.TakeBoss());
            d.Tick(2.1f, 0);
            Assert.IsTrue(d.BossDue);
            Assert.AreEqual(1f, d.BossHpScale);
            Assert.IsTrue(d.TakeBoss());
            Assert.IsFalse(d.BossDue, "only one boss");
            Assert.AreEqual(1.5f, d.BossHpScale, 1e-4f, "the next boss is tougher");

            d.NotifyKilled();
            Assert.AreEqual(1, cleared, "killing the boss clears its wave");
        }
    }
}
