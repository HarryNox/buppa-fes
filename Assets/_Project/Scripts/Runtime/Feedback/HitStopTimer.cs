using System;

namespace BuppaFes.Feedback
{
    /// <summary>
    /// Time-freeze ("hit stop") bookkeeping, independent of Unity so it can be unit-tested.
    /// Requests never stack: a new request only extends the freeze if it is longer than what
    /// remains. A minimum interval between freezes keeps rapid multi-kills from turning the game
    /// into a slideshow.
    /// </summary>
    public sealed class HitStopTimer
    {
        /// <summary>Time scale applied while frozen (0 = full stop).</summary>
        public float FrozenScale { get; set; } = 0.02f;

        /// <summary>Minimum real time between the starts of two freezes.</summary>
        public float MinInterval { get; set; } = 0.25f;

        public float Remaining { get; private set; }
        public bool IsActive => Remaining > 0f;

        float _sinceLastStart = float.PositiveInfinity;

        /// <summary>Request a freeze lasting <paramref name="duration"/> seconds of real time.</summary>
        /// <param name="force">Ignore <see cref="MinInterval"/> (used for big events).</param>
        /// <returns>True when the request started or extended a freeze.</returns>
        public bool Request(float duration, bool force = false)
        {
            if (!(duration > 0f)) return false;

            if (IsActive)
            {
                if (duration <= Remaining) return false;
                Remaining = duration;
                return true;
            }

            if (!force && _sinceLastStart < MinInterval) return false;

            Remaining = duration;
            _sinceLastStart = 0f;
            return true;
        }

        /// <summary>Advance by real (unscaled) time.</summary>
        /// <returns>The time scale the game should use this frame.</returns>
        public float Tick(float unscaledDeltaTime)
        {
            unscaledDeltaTime = Math.Max(0f, unscaledDeltaTime);
            _sinceLastStart += unscaledDeltaTime;

            if (!IsActive) return 1f;

            // A request always yields at least one frozen frame, even after a long frame.
            Remaining -= unscaledDeltaTime;
            if (Remaining < 1e-5f) Remaining = 0f;
            return FrozenScale;
        }

        public void Cancel()
        {
            Remaining = 0f;
        }
    }
}
