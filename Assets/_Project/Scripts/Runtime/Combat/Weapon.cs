using System;
using UnityEngine;

namespace BuppaFes.Combat
{
    /// <summary>
    /// Base for every gun. Ammo is infinite and there is no reload: holding the trigger fires at
    /// <see cref="FireRate"/>. M1 weapons (shotgun, rocket, laser, fireworks) derive from this and
    /// only implement <see cref="Fire"/>.
    /// </summary>
    public abstract class Weapon : MonoBehaviour
    {
        [Tooltip("Shots per second while the trigger is held.")]
        [SerializeField] protected float fireRate = 12f;

        [Tooltip("Max shots fired in a single frame (protects against huge frame spikes).")]
        [SerializeField] int maxShotsPerFrame = 3;

        /// <summary>Set every frame by the player controller (or by tests).</summary>
        public bool TriggerHeld { get; set; }

        /// <summary>Use the stronger gamepad aim assist.</summary>
        public bool UseGamepadAssist { get; set; }

        public float FireRate
        {
            get => fireRate;
            set => fireRate = Mathf.Max(0.1f, value);
        }

        public int ShotsFired { get; private set; }

        /// <summary>Raised after each shot.</summary>
        public event Action Fired;

        float _cooldown;

        protected virtual void Update()
        {
            _cooldown -= Time.deltaTime;

            if (!TriggerHeld)
            {
                // Releasing never banks shots; the next press fires immediately.
                if (_cooldown < 0f) _cooldown = 0f;
                return;
            }

            int shots = 0;
            while (_cooldown <= 0f && shots < maxShotsPerFrame)
            {
                Fire();
                ShotsFired++;
                shots++;
                Fired?.Invoke();
                _cooldown += 1f / Mathf.Max(0.1f, fireRate);
            }
            if (_cooldown < 0f) _cooldown = 0f;
        }

        protected abstract void Fire();
    }
}
