using System;

namespace BuppaFes.Scoring
{
    /// <summary>
    /// How a kill turns into points: <see cref="BasePoints"/> × the combo multiplier
    /// (×1 … ×8 by combo tier), doubled during fever.
    /// </summary>
    public static class ScoreRules
    {
        public const int BasePoints = 100;
        public const int FeverMultiplier = 2;

        /// <summary>Combo at which each multiplier starts: index + 1 is the multiplier.</summary>
        static readonly int[] ComboTiers = { 0, 10, 25, 50, 100, 200, 350, 500 };

        public static int MaxMultiplier => ComboTiers.Length;

        /// <summary>×1 below 10 combo, ×2 from 10, ×3 from 25, ×4 from 50, ×5 from 100, ×6 from 200,
        /// ×7 from 350, ×8 from 500.</summary>
        public static int Multiplier(int combo)
        {
            int m = 1;
            for (int i = 1; i < ComboTiers.Length; i++)
                if (combo >= ComboTiers[i]) m = i + 1;
            return m;
        }

        /// <summary>Combo needed for the next multiplier, or -1 at the top tier.</summary>
        public static int NextTierAt(int combo)
        {
            for (int i = 1; i < ComboTiers.Length; i++)
                if (combo < ComboTiers[i]) return ComboTiers[i];
            return -1;
        }

        /// <param name="combo">The combo including this kill.</param>
        public static int PointsForKill(int combo, bool fever, int basePoints = BasePoints)
        {
            long p = (long)Math.Max(0, basePoints) * Multiplier(combo) * (fever ? FeverMultiplier : 1);
            return p > int.MaxValue ? int.MaxValue : (int)p;
        }

        /// <summary>Addition that sticks at int.MaxValue instead of wrapping.</summary>
        public static int SaturatingAdd(int a, int b)
        {
            long s = (long)a + b;
            if (s > int.MaxValue) return int.MaxValue;
            if (s < 0) return 0;
            return (int)s;
        }
    }

    /// <summary>The running score of one play (pure; reset by reloading the scene).</summary>
    public sealed class ScoreKeeper
    {
        public int Score { get; private set; }
        public int Kills { get; private set; }
        public int LastPoints { get; private set; }

        /// <summary>(new score, points just added)</summary>
        public event Action<int, int> ScoreChanged;

        public int AddKill(int combo, bool fever, int basePoints = ScoreRules.BasePoints)
        {
            int points = ScoreRules.PointsForKill(combo, fever, basePoints);
            Kills++;
            LastPoints = points;
            Score = ScoreRules.SaturatingAdd(Score, points);
            ScoreChanged?.Invoke(Score, points);
            return points;
        }

        public void Reset()
        {
            Score = Kills = LastPoints = 0;
            ScoreChanged?.Invoke(0, 0);
        }
    }
}
