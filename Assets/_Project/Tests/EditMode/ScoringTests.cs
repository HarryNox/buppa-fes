using System.Collections.Generic;
using BuppaFes.Scoring;
using NUnit.Framework;

namespace BuppaFes.Tests
{
    public class ScoringTests
    {
        sealed class MemoryStorage : IScoreStorage
        {
            public readonly Dictionary<string, int> Values = new Dictionary<string, int>();
            public int Saves;
            public bool HasKey(string key) => Values.ContainsKey(key);
            public int GetInt(string key, int fallback) => Values.TryGetValue(key, out int v) ? v : fallback;
            public void SetInt(string key, int value) => Values[key] = value;
            public void Save() => Saves++;
        }

        // ------------------------------------------------------------------ rules

        [Test]
        public void MultiplierClimbsWithComboTiers()
        {
            var cases = new (int combo, int mult)[]
            {
                (0, 1), (9, 1), (10, 2), (24, 2), (25, 3), (49, 3), (50, 4), (99, 4),
                (100, 5), (199, 5), (200, 6), (350, 7), (500, 8), (100000, 8),
            };
            foreach (var (combo, mult) in cases)
                Assert.AreEqual(mult, ScoreRules.Multiplier(combo), $"combo {combo}");
            Assert.AreEqual(8, ScoreRules.MaxMultiplier);
        }

        [Test]
        public void NextTierIsReportedUntilTheTop()
        {
            Assert.AreEqual(10, ScoreRules.NextTierAt(0));
            Assert.AreEqual(25, ScoreRules.NextTierAt(10));
            Assert.AreEqual(500, ScoreRules.NextTierAt(499));
            Assert.AreEqual(-1, ScoreRules.NextTierAt(500));
        }

        [Test]
        public void PointsAreBaseTimesMultiplierDoubledInFever()
        {
            Assert.AreEqual(100, ScoreRules.PointsForKill(1, false));
            Assert.AreEqual(200, ScoreRules.PointsForKill(10, false));
            Assert.AreEqual(400, ScoreRules.PointsForKill(50, false));
            Assert.AreEqual(800, ScoreRules.PointsForKill(50, true));
            Assert.AreEqual(1600, ScoreRules.PointsForKill(500, true));
            Assert.AreEqual(1500, ScoreRules.PointsForKill(30, false, basePoints: 500), "heavier enemies can be worth more");
            Assert.AreEqual(0, ScoreRules.PointsForKill(30, false, basePoints: -5));
        }

        [Test]
        public void ScoreNeverWrapsAround()
        {
            Assert.AreEqual(int.MaxValue, ScoreRules.SaturatingAdd(int.MaxValue - 10, 100));
            Assert.AreEqual(int.MaxValue, ScoreRules.PointsForKill(500, true, basePoints: int.MaxValue));
        }

        [Test]
        public void KeeperAddsUpARun()
        {
            var keeper = new ScoreKeeper();
            int last = -1;
            keeper.ScoreChanged += (score, points) => last = points;

            int total = 0;
            for (int combo = 1; combo <= 30; combo++) total += keeper.AddKill(combo, fever: combo > 25);
            // 1-9: x1, 10-24: x2, 25: x3, 26-30: x3 in fever (x2).
            Assert.AreEqual(9 * 100 + 15 * 200 + 300 + 5 * 600, total);
            Assert.AreEqual(total, keeper.Score);
            Assert.AreEqual(30, keeper.Kills);
            Assert.AreEqual(600, last);

            keeper.Reset();
            Assert.AreEqual(0, keeper.Score);
            Assert.AreEqual(0, keeper.Kills);
        }

        // ------------------------------------------------------------------ high score

        [Test]
        public void NoRecordStartsAtZero()
        {
            var store = new HighScoreStore(new MemoryStorage());
            Assert.AreEqual(0, store.Best);
            Assert.IsFalse(store.Submit(0, 0, 1), "a zero score is not a record");
        }

        [Test]
        public void ABetterScoreIsSavedAndFlushedAtOnce()
        {
            var storage = new MemoryStorage();
            var store = new HighScoreStore(storage);

            Assert.IsTrue(store.Submit(12345, 80, 4));
            Assert.AreEqual(12345, store.Best);
            Assert.AreEqual(12345, storage.Values[HighScoreStore.BestKey]);
            Assert.AreEqual(80, storage.Values[HighScoreStore.BestKillsKey]);
            Assert.AreEqual(4, storage.Values[HighScoreStore.BestWaveKey]);
            Assert.AreEqual(1, storage.Saves, "flushed right away (WebGL: synced to IndexedDB)");
        }

        [Test]
        public void ALowerOrEqualScoreKeepsTheRecordAndWritesNothing()
        {
            var storage = new MemoryStorage();
            var store = new HighScoreStore(storage);
            store.Submit(5000, 30, 3);

            Assert.IsFalse(store.Submit(4999, 99, 9));
            Assert.IsFalse(store.Submit(5000, 99, 9));
            Assert.AreEqual(5000, store.Best);
            Assert.AreEqual(30, store.BestKills);
            Assert.AreEqual(1, storage.Saves);
        }

        [Test]
        public void TheRecordSurvivesARestart()
        {
            var storage = new MemoryStorage();
            new HighScoreStore(storage).Submit(777, 12, 2);

            var reloaded = new HighScoreStore(storage); // next launch reads the same prefs
            Assert.AreEqual(777, reloaded.Best);
            Assert.AreEqual(12, reloaded.BestKills);
            Assert.AreEqual(2, reloaded.BestWave);
            Assert.IsTrue(reloaded.Submit(778, 1, 1));
        }

        [Test]
        public void CorruptStoredValuesReadAsNoRecord()
        {
            var storage = new MemoryStorage();
            storage.Values[HighScoreStore.BestKey] = -42;
            var store = new HighScoreStore(storage);
            Assert.AreEqual(0, store.Best);
            Assert.IsTrue(store.Submit(1, 1, 1));
        }

        // ------------------------------------------------------------------ number text

        [Test]
        public void NumberTextIsCachedAndCorrect()
        {
            Assert.AreEqual("0", NumberText.Get(0));
            Assert.AreEqual("999", NumberText.Get(999));
            Assert.AreEqual("123456", NumberText.Get(123456));
            Assert.AreEqual("-3", NumberText.Get(-3));
            Assert.AreSame(NumberText.Get(42), NumberText.Get(42));
            Assert.AreSame(NumberText.Get(5000), NumberText.Get(5000));

            Assert.AreEqual("9999", NumberText.Get(9999));
            Assert.AreEqual("10000", NumberText.Get(10000));

            var banner = new FormattedNumbers("", " KILL!", 100);
            Assert.AreEqual("10 KILL!", banner.Get(10));
            Assert.AreSame(banner.Get(10), banner.Get(10));
            Assert.AreEqual("250 KILL!", banner.Get(250), "past the prebuilt range");
            Assert.AreSame(banner.Get(250), banner.Get(250));
        }

        [Test]
        public void WarmNumberTextDoesNotAllocateWhenShown()
        {
            NumberText.Warm();
            var banner = new FormattedNumbers("x", "", 32);
            NumberText.Get(1234);
            banner.Get(16);
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < NumberText.Prebuilt; i++) NumberText.Get(i);
            for (int i = 0; i <= 32; i++) banner.Get(i);
            Assert.AreEqual(0, System.GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }
}
