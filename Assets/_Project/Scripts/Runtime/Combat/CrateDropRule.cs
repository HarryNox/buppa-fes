using System;
using UnityEngine;

namespace BuppaFes.Combat
{
    [Serializable]
    public struct CrateDropSettings
    {
        [Tooltip("Chance that a kill drops a crate.")]
        [Range(0f, 1f)] public float Chance;
        [Tooltip("A crate is guaranteed once this many kills pass without one (0 = off).")]
        public int PityKills;
        [Tooltip("Kills needed before the very first crate can drop.")]
        public int FirstDropKills;
        [Tooltip("Seconds between two drops at least.")]
        public float MinInterval;
        [Tooltip("Crates lying around at once at most.")]
        public int MaxOnField;

        public static CrateDropSettings Default => new CrateDropSettings
        {
            Chance = 0.05f,
            PityKills = 28,
            FirstDropKills = 6,
            MinInterval = 3.5f,
            MaxOnField = 2,
        };
    }

    /// <summary>
    /// Decides when a kill drops a weapon crate and what is inside. Random, with a pity counter so a
    /// dry spell never lasts long, a minimum interval so crates don't come in clumps, and a cap on
    /// crates lying around. The crate never holds the gun the player already has.
    /// </summary>
    public sealed class CrateDropRule
    {
        public CrateDropSettings Settings;

        readonly System.Random _rng;
        int _killsSinceDrop;
        int _totalKills;
        float _lastDropTime = float.NegativeInfinity;

        public CrateDropRule(CrateDropSettings settings, int seed)
        {
            Settings = settings;
            _rng = new System.Random(seed);
        }

        public int KillsSinceDrop => _killsSinceDrop;

        /// <summary>Call once per kill.</summary>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="cratesOnField">Crates currently lying around.</param>
        /// <returns>True when this kill drops a crate.</returns>
        public bool OnKill(float now, int cratesOnField)
        {
            _totalKills++;
            _killsSinceDrop++;

            if (_totalKills < Settings.FirstDropKills) return false;
            if (cratesOnField >= Settings.MaxOnField) return false;
            if (now - _lastDropTime < Settings.MinInterval) return false;

            bool pity = Settings.PityKills > 0 && _killsSinceDrop >= Settings.PityKills;
            if (!pity && _rng.NextDouble() >= Settings.Chance) return false;

            _killsSinceDrop = 0;
            _lastDropTime = now;
            return true;
        }

        /// <summary>Weapon for a crate: any crate weapon except the one in hand.</summary>
        public WeaponKind PickWeapon(WeaponKind current)
        {
            WeaponKind[] pool = WeaponKinds.CrateWeapons;
            int skip = Array.IndexOf(pool, current);
            int n = skip >= 0 ? pool.Length - 1 : pool.Length;
            int pick = _rng.Next(n);
            if (skip >= 0 && pick >= skip) pick++;
            return pool[pick];
        }
    }
}
