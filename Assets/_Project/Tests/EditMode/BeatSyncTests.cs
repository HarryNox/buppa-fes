using BuppaFes.Music;
using NUnit.Framework;

namespace BuppaFes.Tests
{
    /// <summary>The battle ⇄ fever switch math against the real track data in docs/audio-loops.md.</summary>
    public class BeatSyncTests
    {
        // bgm_battle_normal: 150 BPM, 40 bars, 2822400 samples. bgm_battle_fever: 168 BPM, 40 bars, 2520000.
        static readonly TrackTiming Normal = new TrackTiming(44100, 150, 4, 2822400);
        static readonly TrackTiming Fever = new TrackTiming(44100, 168, 4, 2520000);
        static readonly TrackTiming Boss = new TrackTiming(44100, 140, 4, 2419200);

        [Test]
        public void TrackGridsMatchTheDocs()
        {
            Assert.AreEqual(17640.0, Normal.SamplesPerBeat, 1e-9);
            Assert.AreEqual(15750.0, Fever.SamplesPerBeat, 1e-9);
            Assert.AreEqual(70560.0, Normal.SamplesPerBar, 1e-9);
            Assert.AreEqual(63000.0, Fever.SamplesPerBar, 1e-9);
            Assert.AreEqual(40.0, Normal.Bars, 1e-9);
            Assert.AreEqual(40.0, Fever.Bars, 1e-9);
            Assert.IsTrue(BeatSync.Compatible(Normal, Fever));
            Assert.IsFalse(BeatSync.Compatible(Normal, Boss), "boss is another song: crossfade instead");
        }

        [Test]
        public void EveryBeatOfNormalLandsExactlyOnTheSameBeatOfFever()
        {
            for (long beat = 0; beat < 160; beat++)
            {
                long a = beat * 17640;
                long b = BeatSync.MapPosition(a, Normal, Fever);
                Assert.AreEqual(beat * 15750, b, $"beat {beat}");
                Assert.AreEqual(0.0, BeatSync.BeatPhase(b, Fever), 1e-9);
                Assert.AreEqual(beat, BeatSync.BeatIndex(b, Fever));
                Assert.AreEqual(a, BeatSync.MapPosition(b, Fever, Normal), "and back");
            }
        }

        [Test]
        public void MappingFollowsTheDocFormula()
        {
            // pos_fever = round(pos_normal × 63000 / 70560)
            foreach (long pos in new long[] { 1, 12345, 70559, 1000000, 2822399 })
                Assert.AreEqual((long)System.Math.Round(pos * 63000.0 / 70560.0), BeatSync.MapPosition(pos, Normal, Fever), $"pos {pos}");
        }

        [Test]
        public void NextBeatRespectsTheSchedulingLead()
        {
            long lead = 4410; // 0.1 s
            Assert.AreEqual(17640, BeatSync.NextBeat(0, Normal, lead), "beat 0 is too close: take beat 1");
            Assert.AreEqual(17640, BeatSync.NextBeat(13230, Normal, lead), "exactly lead away is fine");
            Assert.AreEqual(35280, BeatSync.NextBeat(13231, Normal, lead));
            Assert.AreEqual(17640, BeatSync.NextBeat(10000, Normal, 0));
            Assert.AreEqual(17640, BeatSync.NextBeat(17640, Normal, 0), "already on a beat");
        }

        [Test]
        public void SwitchNearTheLoopEndWrapsToBarOne()
        {
            long pos = 2822400 - 5000; // inside the last beat of the loop
            Assert.AreEqual(2822400, BeatSync.NextBeat(pos, Normal, 4410), "the loop point itself is a beat");
            Assert.AreEqual(0, BeatSync.MapPosition(2822400, Normal, Fever));

            pos = 2822400 - 2000; // too close to the loop point to make it
            long boundary = BeatSync.NextBeat(pos, Normal, 4410);
            Assert.AreEqual(2822400 + 17640, boundary, "next beat after the lead is beat 1 of the next lap");
            long wrapped = BeatSync.Wrap(boundary, Normal.LoopSamples);
            Assert.AreEqual(17640, wrapped);
            Assert.AreEqual(15750, BeatSync.MapPosition(wrapped, Normal, Fever));
        }

        [Test]
        public void WrapHandlesNegativesAndLoopMultiples()
        {
            Assert.AreEqual(0, BeatSync.Wrap(2822400, 2822400));
            Assert.AreEqual(2822399, BeatSync.Wrap(-1, 2822400));
            Assert.AreEqual(5, BeatSync.Wrap(2822405, 2822400));
        }
    }
}
