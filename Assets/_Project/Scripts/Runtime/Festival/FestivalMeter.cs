using System;
using UnityEngine;

namespace BuppaFes.Festival
{
    [Serializable]
    public struct FestivalSettings
    {
        [Header("Matsuri gauge")]
        [Tooltip("Kills (outside fever) that fill the gauge from empty.")]
        public int KillsToFillGauge;
        [Tooltip("Gauge gain multiplier while in fever.")]
        public float FeverGaugeBoost;

        [Header("Combo")]
        [Tooltip("Seconds without a kill before the combo starts to drain.")]
        public float ComboGrace;
        [Tooltip("Share of the combo lost per second once draining.")]
        public float ComboDrainRate;
        [Tooltip("Minimum combo lost per second once draining.")]
        public float ComboDrainMin;
        [Tooltip("Share of the combo kept after a body slam (never drops below 1).")]
        [Range(0f, 1f)] public float HurtKeep;
        [Tooltip("A rising tone plays every this many combo.")]
        public int ComboStepEvery;

        [Header("Fever")]
        [Tooltip("Combo that starts the first fever.")]
        public int FeverThreshold;
        [Tooltip("After a fever ends, the combo must climb this much higher for the next one.")]
        public int FeverRearm;
        public float FeverDuration;
        [Tooltip("Seconds each kill adds to a running fever.")]
        public float FeverExtendPerKill;
        [Tooltip("Cap on the fever time left.")]
        public float FeverMaxRemaining;

        public static FestivalSettings Default => new FestivalSettings
        {
            KillsToFillGauge = 220,
            FeverGaugeBoost = 1.5f,
            ComboGrace = 3f,
            ComboDrainRate = 0.2f,
            ComboDrainMin = 2f,
            HurtKeep = 0.7f,
            ComboStepEvery = 5,
            FeverThreshold = 50,
            FeverRearm = 60,
            FeverDuration = 10f,
            FeverExtendPerKill = 0.05f,
            FeverMaxRemaining = 15f,
        };
    }

    /// <summary>
    /// The festival rules, free of Unity objects so they are unit-tested in EditMode:
    /// the matsuri gauge (kills fill it, a full gauge arms the matsuri bomb), the combo (kills add,
    /// a body slam only takes a share away, idling drains it), "N KILL!" milestones and fever.
    /// Bomb kills raise the combo (a bomb usually tips the player into fever) but never refill the
    /// gauge, and fever waits for the bomb's show to finish before it starts.
    /// </summary>
    public sealed class FestivalMeter
    {
        /// <summary>Combo milestones up to 100; after that every 50.</summary>
        static readonly int[] EarlyMilestones = { 10, 25, 50, 75, 100 };
        public const int MaxComboStep = 8;

        public FestivalSettings Settings;

        public float Gauge01 { get; private set; }
        public bool IsGaugeFull => Gauge01 >= 1f;
        public int Combo { get; private set; }
        public int MaxCombo { get; private set; }
        public bool IsFever { get; private set; }
        public float FeverRemaining { get; private set; }
        public float FeverRemaining01 => Settings.FeverDuration > 0f ? Mathf.Clamp01(FeverRemaining / Settings.FeverDuration) : 0f;
        public bool BombActive { get; private set; }
        public int NextFeverAt { get; private set; }
        public float SinceLastKill { get; private set; }
        /// <summary>1 right after a kill, 0 when the combo starts draining (HUD timer).</summary>
        public float ComboHold01
        {
            get
            {
                if (Combo <= 0) return 0f;
                if (IsFever || !(Settings.ComboGrace > 0f)) return 1f;
                return Mathf.Clamp01(1f - SinceLastKill / Settings.ComboGrace);
            }
        }
        public int FeverCount { get; private set; }

        public event Action GaugeFilled;
        /// <summary>(new combo, previous combo)</summary>
        public event Action<int, int> ComboChanged;
        /// <summary>Step 1..<see cref="MaxComboStep"/> of the rising combo tone.</summary>
        public event Action<int> ComboStep;
        /// <summary>(milestone combo, tier 0 small / 1 medium / 2 large)</summary>
        public event Action<int, int> Milestone;
        public event Action FeverStarted;
        public event Action FeverEnded;
        public event Action BombArmed;
        public event Action BombFinished;

        int _milestoneReached;
        float _drain;

        public FestivalMeter(FestivalSettings settings)
        {
            Settings = settings;
            Reset();
        }

        public void Reset()
        {
            Gauge01 = 0f;
            Combo = MaxCombo = 0;
            IsFever = false;
            FeverRemaining = 0f;
            BombActive = false;
            NextFeverAt = Mathf.Max(1, Settings.FeverThreshold);
            SinceLastKill = 0f;
            FeverCount = 0;
            IsClosed = false;
            _milestoneReached = 0;
            _drain = 0f;
        }

        /// <summary>The run is over: fever stops and no new one can start (not even one a bomb
        /// still on screen was holding back).</summary>
        public bool IsClosed { get; private set; }

        /// <summary>End the run (game over): stop the fever and never start another.</summary>
        public void Close()
        {
            EndFever();
            IsClosed = true;
        }

        /// <summary>One enemy destroyed. Bomb kills count for the combo but not for the gauge,
        /// and do not ring every milestone on the way up (the bomb has its own fanfare).</summary>
        public void RegisterKill(bool fromBomb = false)
        {
            SinceLastKill = 0f;
            _drain = 0f;

            int before = Combo;
            Combo = before + 1;
            if (Combo > MaxCombo) MaxCombo = Combo;
            ComboChanged?.Invoke(Combo, before);

            int milestone = HighestMilestoneAtOrBelow(Combo);
            bool milestoneHit = milestone > _milestoneReached;
            if (milestoneHit) _milestoneReached = milestone;

            if (!fromBomb)
            {
                if (milestoneHit) Milestone?.Invoke(milestone, MilestoneTier(milestone));
                else if (Settings.ComboStepEvery > 0 && Combo % Settings.ComboStepEvery == 0)
                    ComboStep?.Invoke(Mathf.Min(Combo / Settings.ComboStepEvery, MaxComboStep));

                if (!IsGaugeFull)
                {
                    float gain = 1f / Mathf.Max(1, Settings.KillsToFillGauge);
                    if (IsFever) gain *= Settings.FeverGaugeBoost;
                    Gauge01 = Mathf.Min(1f, Gauge01 + gain);
                    if (Gauge01 >= 1f - 1e-4f)
                    {
                        Gauge01 = 1f;
                        GaugeFilled?.Invoke();
                    }
                }
            }

            if (IsFever)
                FeverRemaining = Mathf.Min(Settings.FeverMaxRemaining, FeverRemaining + Settings.FeverExtendPerKill);
            else
                TryStartFever();
        }

        /// <summary>A body slam: the combo shrinks but never breaks.</summary>
        public void RegisterHurt()
        {
            if (Combo <= 0) return;
            int before = Combo;
            Combo = Mathf.Max(1, Mathf.FloorToInt(before * Settings.HurtKeep));
            if (Combo != before) ComboChanged?.Invoke(Combo, before);
        }

        public void Tick(float dt)
        {
            if (!(dt > 0f)) return;
            SinceLastKill += dt;

            if (IsFever)
            {
                FeverRemaining -= dt;
                if (FeverRemaining <= 0f) EndFever();
                return; // the combo holds during fever
            }

            if (Combo <= 0 || SinceLastKill <= Settings.ComboGrace) return;

            _drain += Mathf.Max(Settings.ComboDrainMin, Combo * Settings.ComboDrainRate) * dt;
            if (_drain < 1f) return;

            int before = Combo;
            int lose = Mathf.Min(Combo, Mathf.FloorToInt(_drain));
            _drain -= lose;
            Combo -= lose;
            if (Combo == 0) _milestoneReached = 0; // a new chain rings the milestones again
            ComboChanged?.Invoke(Combo, before);
        }

        /// <summary>Spend a full gauge on the matsuri bomb.</summary>
        /// <returns>False (and nothing changes) unless the gauge is full and no bomb is running.</returns>
        public bool TryUseBomb()
        {
            if (!IsGaugeFull || BombActive) return false;
            Gauge01 = 0f;
            BombActive = true;
            BombArmed?.Invoke();
            return true;
        }

        /// <summary>The bomb's show is over: a fever earned by its kills starts now.</summary>
        public void FinishBomb()
        {
            if (!BombActive) return;
            BombActive = false;
            BombFinished?.Invoke();
            TryStartFever();
        }

        /// <summary>Fill the gauge at once (tests, screenshots).</summary>
        public void FillGauge()
        {
            if (IsGaugeFull) return;
            Gauge01 = 1f;
            GaugeFilled?.Invoke();
        }

        /// <summary>Stop a running fever right away (game over).</summary>
        public void EndFever()
        {
            if (!IsFever) return;
            IsFever = false;
            FeverRemaining = 0f;
            NextFeverAt = Mathf.Max(Settings.FeverThreshold, Combo + Settings.FeverRearm);
            FeverEnded?.Invoke();
        }

        void TryStartFever()
        {
            if (IsClosed || IsFever || BombActive || Combo < NextFeverAt) return;
            IsFever = true;
            FeverCount++;
            FeverRemaining = Settings.FeverDuration;
            FeverStarted?.Invoke();
        }

        public static int HighestMilestoneAtOrBelow(int combo)
        {
            int best = 0;
            foreach (int m in EarlyMilestones)
                if (combo >= m) best = m;
            if (combo > EarlyMilestones[EarlyMilestones.Length - 1]) best = combo / 50 * 50;
            return best;
        }

        public static bool IsMilestone(int combo) => combo > 0 && HighestMilestoneAtOrBelow(combo) == combo;

        /// <summary>0 = small jingle, 1 = medium (every 50), 2 = large (every 100).</summary>
        public static int MilestoneTier(int milestone)
        {
            if (milestone >= 100 && milestone % 100 == 0) return 2;
            if (milestone >= 50 && milestone % 50 == 0) return 1;
            return 0;
        }
    }
}
