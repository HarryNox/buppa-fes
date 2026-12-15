using System;

namespace BuppaFes.Combat
{
    /// <summary>
    /// Which gun the player holds and for how long. A crate weapon lasts <see cref="Duration"/>
    /// seconds, then the machine gun comes back. Picking up another crate while a crate weapon is
    /// out swaps to the new gun with a full timer. The last <see cref="WarningTime"/> seconds tick
    /// once per second so the HUD and audio can count down.
    /// Pure C# so the rules are covered by EditMode tests.
    /// </summary>
    public sealed class WeaponLoadout
    {
        public float Duration { get; set; }
        public float WarningTime { get; set; }

        public WeaponKind Current { get; private set; } = WeaponKind.MachineGun;
        public float Remaining { get; private set; }

        public bool IsTimed => Current != WeaponKind.MachineGun;
        /// <summary>1 right after a pickup, 0 when the gun runs out (always 0 for the machine gun).</summary>
        public float Remaining01 => IsTimed && Duration > 0f ? Math.Clamp(Remaining / Duration, 0f, 1f) : 0f;
        public bool IsWarning => IsTimed && Remaining <= WarningTime;

        /// <summary>(new weapon, true when it changed because the timer ran out)</summary>
        public event Action<WeaponKind, bool> Changed;
        /// <summary>Whole seconds left (WarningTime..1), raised once each as the timer crosses them.</summary>
        public event Action<int> WarningTick;

        int _nextWarnSecond;

        public WeaponLoadout(float duration = 12f, float warningTime = 3f)
        {
            Duration = duration;
            WarningTime = warningTime;
        }

        /// <summary>Equip <paramref name="kind"/>. Crate weapons (re)start the full timer.</summary>
        public void Pickup(WeaponKind kind)
        {
            WeaponKind before = Current;
            Current = kind;
            Remaining = kind == WeaponKind.MachineGun ? 0f : Duration;
            _nextWarnSecond = (int)Math.Floor(WarningTime);
            if (kind != before) Changed?.Invoke(kind, false);
        }

        /// <summary>Back to the machine gun right away (restart / tests).</summary>
        public void Reset()
        {
            if (Current == WeaponKind.MachineGun) return;
            Current = WeaponKind.MachineGun;
            Remaining = 0f;
            Changed?.Invoke(Current, false);
        }

        public void Tick(float dt)
        {
            if (!IsTimed || !(dt > 0f)) return;

            Remaining -= dt;

            // Count down 3, 2, 1. A long frame can cross several marks; raise each one once.
            while (_nextWarnSecond >= 1 && Remaining <= _nextWarnSecond && Remaining > 0f)
            {
                WarningTick?.Invoke(_nextWarnSecond);
                _nextWarnSecond--;
            }

            if (Remaining <= 0f)
            {
                Remaining = 0f;
                Current = WeaponKind.MachineGun;
                Changed?.Invoke(Current, true);
            }
        }
    }
}
