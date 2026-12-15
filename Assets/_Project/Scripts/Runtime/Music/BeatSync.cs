using System;

namespace BuppaFes.Music
{
    /// <summary>Beat grid of one looping track, in the clip's own samples.</summary>
    public readonly struct TrackTiming
    {
        public readonly int SampleRate;
        public readonly double SamplesPerBeat;
        public readonly int BeatsPerBar;
        public readonly long LoopSamples;

        public TrackTiming(int sampleRate, double bpm, int beatsPerBar, long loopSamples)
        {
            SampleRate = Math.Max(1, sampleRate);
            SamplesPerBeat = SampleRate * 60.0 / Math.Max(1.0, bpm);
            BeatsPerBar = Math.Max(1, beatsPerBar);
            LoopSamples = Math.Max(1, loopSamples);
        }

        public double SamplesPerBar => SamplesPerBeat * BeatsPerBar;
        public double Bars => LoopSamples / SamplesPerBar;
    }

    /// <summary>
    /// Sample math for switching between two arrangements of the same song at different tempos
    /// (docs/audio-loops.md): wait for the next beat of the playing track, then start the other one
    /// at the same bar position, pos_b = pos_a × bar_b / bar_a. Both tracks start bar 1 beat 1 at
    /// sample 0, so a beat boundary always maps onto a beat boundary.
    /// </summary>
    public static class BeatSync
    {
        public static long Wrap(long position, long loop)
        {
            if (loop <= 0) return 0;
            long p = position % loop;
            return p < 0 ? p + loop : p;
        }

        /// <summary>The first beat boundary at least <paramref name="minLead"/> samples after
        /// <paramref name="position"/>. Not wrapped: it may lie past the loop end.</summary>
        public static long NextBeat(long position, in TrackTiming t, long minLead)
        {
            double earliest = position + Math.Max(0L, minLead);
            double k = Math.Ceiling(earliest / t.SamplesPerBeat - 1e-9);
            return (long)Math.Round(k * t.SamplesPerBeat);
        }

        /// <summary>Same bar position in track <paramref name="b"/> as <paramref name="positionA"/> in <paramref name="a"/>.</summary>
        public static long MapPosition(long positionA, in TrackTiming a, in TrackTiming b)
        {
            double bars = Wrap(positionA, a.LoopSamples) / a.SamplesPerBar;
            return Wrap((long)Math.Round(bars * b.SamplesPerBar), b.LoopSamples);
        }

        /// <summary>Both loops have the same number of bars, so positions map one to one.</summary>
        public static bool Compatible(in TrackTiming a, in TrackTiming b) => Math.Abs(a.Bars - b.Bars) < 1e-3;

        /// <summary>0 on a beat, rising to 1 just before the next.</summary>
        public static double BeatPhase(long position, in TrackTiming t)
        {
            double beats = Wrap(position, t.LoopSamples) / t.SamplesPerBeat;
            return beats - Math.Floor(beats);
        }

        public static long BeatIndex(long position, in TrackTiming t) =>
            (long)Math.Floor(Wrap(position, t.LoopSamples) / t.SamplesPerBeat + 1e-9);
    }
}
