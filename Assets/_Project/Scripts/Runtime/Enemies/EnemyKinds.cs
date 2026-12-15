using System;
using UnityEngine;

namespace BuppaFes.Enemies
{
    /// <summary>The four robot types. Values index per-kind tables, so keep them dense.</summary>
    public enum EnemyKind
    {
        /// <summary>Grunt: walks straight in. 1-2 shots.</summary>
        Zako = 0,
        /// <summary>Unicycle charger: closes in, winds up, then rams in a straight line.</summary>
        Dash = 1,
        /// <summary>Drum tank: slow and tough, blows up everything around it when it dies.</summary>
        Deka = 2,
        /// <summary>Festival float (dashi) robot. Drops from the sky every few waves.</summary>
        Boss = 3,
    }

    public static class EnemyKinds
    {
        public const int Count = 4;

        /// <summary>Big enemies push the crowd out of their way instead of taking part in normal separation.</summary>
        public static bool IsBig(EnemyKind kind) => kind == EnemyKind.Deka || kind == EnemyKind.Boss;
    }

    [Serializable]
    public struct EnemyKindStats
    {
        public float MaxHp;
        public float MoveSpeed;
        [Tooltip("Generous hit sphere radius used by shots.")]
        public float HitRadius;
        [Tooltip("Height of the hit sphere centre / aim point above the feet.")]
        public float AimHeight;
        [Tooltip("Physical radius used for crowd separation and the arena wall.")]
        public float BodyRadius;
        [Tooltip("Horizontal distance from the player at which a body slam lands.")]
        public float ContactRange;
        public float ContactDamage;
        [Tooltip("Speed the enemy bounces back with after a slam.")]
        public float ContactBounce;
        [Tooltip("Multiplier on knockback impulses (0 = immovable).")]
        public float KnockbackScale;

        public static EnemyKindStats Zako => new EnemyKindStats
        {
            MaxHp = 2f, MoveSpeed = 3.4f, HitRadius = 0.9f, AimHeight = 0.75f, BodyRadius = 0.62f,
            ContactRange = 1.4f, ContactDamage = 8f, ContactBounce = 7f, KnockbackScale = 1f,
        };

        public static EnemyKindStats Dash => new EnemyKindStats
        {
            MaxHp = 3f, MoveSpeed = 4.6f, HitRadius = 0.95f, AimHeight = 0.75f, BodyRadius = 0.65f,
            ContactRange = 1.5f, ContactDamage = 11f, ContactBounce = 9f, KnockbackScale = 0.8f,
        };

        public static EnemyKindStats Deka => new EnemyKindStats
        {
            MaxHp = 18f, MoveSpeed = 1.9f, HitRadius = 1.55f, AimHeight = 1.35f, BodyRadius = 1.25f,
            ContactRange = 2.3f, ContactDamage = 15f, ContactBounce = 3f, KnockbackScale = 0.2f,
        };

        public static EnemyKindStats Boss => new EnemyKindStats
        {
            MaxHp = 150f, MoveSpeed = 1.5f, HitRadius = 3.7f, AimHeight = 3.6f, BodyRadius = 3.5f,
            ContactRange = 4.7f, ContactDamage = 22f, ContactBounce = 0f, KnockbackScale = 0f,
        };
    }

    /// <summary>What an enemy is doing right now (drives movement and animation).</summary>
    public enum EnemyMode : byte
    {
        Walk,
        /// <summary>Dash: braking and revving before a charge.</summary>
        Windup,
        /// <summary>Dash: ramming in a straight line.</summary>
        Charge,
        /// <summary>Dash: wobbling after a charge.</summary>
        Recover,
        /// <summary>Boss: falling out of the sky (not yet on the ground).</summary>
        Drop,
    }
}
