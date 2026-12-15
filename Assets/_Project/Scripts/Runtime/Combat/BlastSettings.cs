using System;
using BuppaFes.Enemies;
using UnityEngine;

namespace BuppaFes.Combat
{
    /// <summary>Tuning for a round blast (rocket, firework shell, firework star).</summary>
    [Serializable]
    public struct BlastSettings
    {
        public float Radius;
        [Tooltip("Damage to an enemy at the center.")]
        public float CenterDamage;
        [Tooltip("Damage to an enemy at the very edge.")]
        public float EdgeDamage;
        [Tooltip("Outward knockback speed at the center (falls off toward the edge; kills are thrown too).")]
        public float Push;

        /// <summary>Detonate at <paramref name="center"/> through <see cref="EnemySystem.DamageInRadius"/>.</summary>
        public readonly AreaHit Apply(EnemySystem enemies, Vector3 center)
        {
            if (enemies == null) return default;
            float edgeScale = CenterDamage > 0f ? EdgeDamage / CenterDamage : 1f;
            return enemies.DamageInRadius(center, Radius, CenterDamage, Push, edgeScale);
        }
    }
}
