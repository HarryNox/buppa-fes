using System;
using BuppaFes.Core;
using BuppaFes.Feedback;
using BuppaFes.Player;
using UnityEngine;

namespace BuppaFes.Combat
{
    /// <summary>
    /// The player's five guns (one viewmodel each, only the held one active) and the
    /// <see cref="WeaponLoadout"/> timer that decides which is held. A crate hands over a gun for
    /// <see cref="WeaponLoadout.Duration"/> seconds; it is swapped in instantly (no lowering
    /// delay, so the trigger never goes dead) with a quick raise animation. In the last seconds
    /// the gun sputters and a warning beep counts down, then the machine gun comes back.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public sealed class WeaponArsenal : MonoBehaviour
    {
        [Tooltip("Indexed by WeaponKind: MachineGun, Shotgun, Rocket, Laser, Hanabi.")]
        [SerializeField] Weapon[] weapons = new Weapon[WeaponKinds.Count];
        [SerializeField] FpsController controller;
        [SerializeField] WeaponAudio audioSet;

        [Header("Timer")]
        [SerializeField] float duration = 12f;
        [SerializeField] float warningTime = 3f;

        [Header("Swap animation")]
        [SerializeField] float raiseTime = 0.28f;
        [SerializeField] Vector3 raiseFrom = new Vector3(0.02f, -0.22f, -0.05f);
        [SerializeField] Vector3 raiseTilt = new Vector3(35f, -12f, 20f);

        [Header("Running-out sputter")]
        [SerializeField] float sputterAmount = 0.006f;

        public WeaponLoadout Loadout { get; private set; }
        public WeaponKind Current => Loadout.Current;
        public Weapon CurrentWeapon => weapons[(int)Loadout.Current];
        public float Remaining => Loadout.Remaining;
        public float Remaining01 => Loadout.Remaining01;
        public bool IsWarning => Loadout.IsWarning;

        /// <summary>Any held gun fired (HUD crosshair kick).</summary>
        public event Action Fired;
        /// <summary>(new weapon, true when the old one ran out)</summary>
        public event Action<WeaponKind, bool> WeaponChanged;
        /// <summary>Seconds left when the countdown beeps (3, 2, 1).</summary>
        public event Action<int> WarningTick;

        Vector3[] _restPos;
        Quaternion[] _restRot;
        float _raise = 1f;
        float _pulse;

        public Weapon Get(WeaponKind kind) => weapons[(int)kind];

        /// <summary>Fire-rate multiplier for every gun (fever).</summary>
        public float FireRateMultiplier
        {
            get => _fireRateMultiplier;
            set
            {
                _fireRateMultiplier = Mathf.Max(0.1f, value);
                foreach (Weapon w in weapons)
                    if (w != null) w.FireRateMultiplier = _fireRateMultiplier;
            }
        }

        float _fireRateMultiplier = 1f;

        void Awake()
        {
            Loadout = new WeaponLoadout(duration, warningTime);
            _restPos = new Vector3[weapons.Length];
            _restRot = new Quaternion[weapons.Length];
            for (int i = 0; i < weapons.Length; i++)
            {
                Weapon w = weapons[i];
                if (w == null) continue;
                _restPos[i] = w.transform.localPosition;
                _restRot[i] = w.transform.localRotation;
                w.Fired += OnWeaponFired;
                w.gameObject.SetActive(i == (int)WeaponKind.MachineGun);
            }
            Loadout.Changed += OnLoadoutChanged;
            Loadout.WarningTick += OnWarningTick;
            if (controller != null) controller.Weapon = weapons[(int)WeaponKind.MachineGun];
        }

        void OnDestroy()
        {
            foreach (Weapon w in weapons)
                if (w != null) w.Fired -= OnWeaponFired;
        }

        /// <summary>Hand the player a gun (from a crate). A crate gun restarts the full timer.</summary>
        public void Give(WeaponKind kind)
        {
            WeaponKind before = Loadout.Current;
            Loadout.Pickup(kind);
            if (audioSet != null) audioSet.Play(audioSet.Pickup);
            // Same gun again: no swap, but still show it was topped up.
            if (kind == before) StartRaise(0.35f);
        }

        /// <summary>Crate-weapon duration in seconds (tests shorten it).</summary>
        public float Duration
        {
            get => Loadout.Duration;
            set => Loadout.Duration = Mathf.Max(0.1f, value);
        }

        void Update()
        {
            Loadout.Tick(Time.deltaTime);
            Animate();
        }

        void OnLoadoutChanged(WeaponKind kind, bool expired)
        {
            for (int i = 0; i < weapons.Length; i++)
            {
                Weapon w = weapons[i];
                if (w == null) continue;
                bool active = i == (int)kind;
                if (!active && w.gameObject.activeSelf)
                {
                    w.TriggerHeld = false;
                    w.transform.localPosition = _restPos[i];
                    w.transform.localRotation = _restRot[i];
                    w.gameObject.SetActive(false);
                }
            }

            Weapon next = weapons[(int)kind];
            if (next != null)
            {
                next.gameObject.SetActive(true);
                // Keep shooting through the swap: the controller hands the held trigger to the new gun.
                if (controller != null) controller.Weapon = next;
            }
            StartRaise(1f);

            if (expired && audioSet != null) audioSet.Play(audioSet.Expire);
            WeaponChanged?.Invoke(kind, expired);
        }

        void OnWarningTick(int secondsLeft)
        {
            if (audioSet != null) audioSet.Play(audioSet.ExpireWarn, 1f + (warningTime - secondsLeft) * 0.06f);
            _pulse = 1f;
            WarningTick?.Invoke(secondsLeft);
        }

        void OnWeaponFired() => Fired?.Invoke();

        void StartRaise(float amount)
        {
            _raise = 1f - Mathf.Clamp01(amount);
        }

        void Animate()
        {
            int i = (int)Loadout.Current;
            Weapon w = weapons[i];
            if (w == null) return;

            // Raise: unscaled so a kill's hit-stop never freezes the swap.
            _raise = Mathf.MoveTowards(_raise, 1f, Time.unscaledDeltaTime / raiseTime);
            float k = 1f - _raise;
            float ease = k * k * k; // fast at the start, settles softly
            _pulse = Mathf.MoveTowards(_pulse, 0f, Time.unscaledDeltaTime * 5f);

            Vector3 pos = _restPos[i] + raiseFrom * ease;
            Quaternion rot = _restRot[i] * Quaternion.Euler(raiseTilt * ease);

            if (Loadout.IsWarning)
            {
                // Sputter: a nervous shake that grows as the timer runs out.
                float urgency = 1f - Loadout.Remaining / Mathf.Max(0.01f, warningTime);
                float s = sputterAmount * (0.4f + urgency) + _pulse * 0.012f;
                float t = Time.unscaledTime * 41f;
                pos += new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, 0f) * (2f * s);
                rot *= Quaternion.Euler(0f, 0f, (Mathf.PerlinNoise(t, t) - 0.5f) * 6f * s / sputterAmount);
            }

            w.transform.localPosition = pos;
            w.transform.localRotation = rot;
        }
    }
}
