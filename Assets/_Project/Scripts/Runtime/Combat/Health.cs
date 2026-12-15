using System;

namespace BuppaFes.Combat
{
    /// <summary>
    /// Plain hit-point model shared by anything that can take damage.
    /// Has no Unity dependencies so it can be unit-tested in EditMode.
    /// </summary>
    public sealed class Health
    {
        public float Max { get; private set; }
        public float Current { get; private set; }
        public bool IsDead => Current <= 0f;
        public float Normalized => Max > 0f ? Current / Max : 0f;

        /// <summary>Raised with the amount actually removed.</summary>
        public event Action<float> Damaged;

        /// <summary>Raised with the amount actually restored.</summary>
        public event Action<float> Healed;

        /// <summary>Raised exactly once when hit points reach zero.</summary>
        public event Action Died;

        public Health(float max)
        {
            Reset(max);
        }

        public void Reset(float max)
        {
            if (max <= 0f) throw new ArgumentOutOfRangeException(nameof(max), "Max health must be positive.");
            Max = max;
            Current = max;
        }

        /// <returns>The damage actually applied (0 when already dead or amount is not positive).</returns>
        public float TakeDamage(float amount)
        {
            if (IsDead || !(amount > 0f)) return 0f;

            float applied = Math.Min(amount, Current);
            Current -= applied;
            if (Current < 1e-4f) Current = 0f;

            Damaged?.Invoke(applied);
            if (IsDead) Died?.Invoke();
            return applied;
        }

        /// <returns>The amount actually restored. Dead targets cannot be healed.</returns>
        public float Heal(float amount)
        {
            if (IsDead || !(amount > 0f)) return 0f;

            float applied = Math.Min(amount, Max - Current);
            if (applied <= 0f) return 0f;

            Current += applied;
            Healed?.Invoke(applied);
            return applied;
        }
    }
}
