using System;
using BuppaFes.Combat;
using BuppaFes.Core;
using BuppaFes.Enemies;
using UnityEngine;

namespace BuppaFes.Player
{
    /// <summary>
    /// Player hit points. Enemies only body-slam; a short invulnerability window keeps a crowd
    /// from deleting the player in one frame, and kills heal a little so attacking is the best
    /// defence (design doc: "攻め続けるほど死ににくい").
    /// </summary>
    public sealed class PlayerHealth : MonoBehaviour
    {
        [SerializeField] float maxHealth = 100f;
        [Tooltip("Damage per body slam.")]
        [SerializeField] float contactDamage = 8f;
        [Tooltip("Seconds of invulnerability after taking a hit.")]
        [SerializeField] float invulnerability = 0.5f;
        [Tooltip("Health restored per kill.")]
        [SerializeField] float healPerKill = 0.5f;

        public Health Health { get; private set; }
        public float Current => Health.Current;
        public float Max => Health.Max;
        public bool IsDead => Health.IsDead;

        /// <summary>(damage, world direction the hit came from)</summary>
        public event Action<float, Vector3> Hurt;
        public event Action Died;

        float _invulnerableUntil = -1f;

        void Awake()
        {
            Health = new Health(maxHealth);
            Health.Died += () => Died?.Invoke();
        }

        void Start()
        {
            Game game = Game.Instance;
            if (game != null && game.Enemies != null) game.Enemies.EnemyKilled += OnEnemyKilled;
        }

        void OnDestroy()
        {
            Game game = Game.Instance;
            if (game != null && game.Enemies != null) game.Enemies.EnemyKilled -= OnEnemyKilled;
        }

        /// <summary>An enemy at <paramref name="source"/> slammed into the player.</summary>
        /// <returns>Damage actually taken.</returns>
        public float TakeContactHit(Vector3 source) => TakeContactHit(source, contactDamage);

        /// <summary>Same as <see cref="TakeContactHit(Vector3)"/> with an explicit damage (bigger enemies hit harder).</summary>
        public float TakeContactHit(Vector3 source, float damage)
        {
            if (Health.IsDead || Time.time < _invulnerableUntil) return 0f;

            float taken = Health.TakeDamage(damage);
            if (taken <= 0f) return 0f;

            _invulnerableUntil = Time.time + invulnerability;
            Vector3 dir = source - transform.position;
            dir.y = 0f;
            Hurt?.Invoke(taken, dir.sqrMagnitude > 1e-6f ? dir.normalized : transform.forward);
            return taken;
        }

        void OnEnemyKilled(EnemyKilledInfo info)
        {
            Game game = Game.Instance;
            float scale = game != null && game.Waves != null && game.Waves.Director != null ? game.Waves.Director.HealScale : 1f;
            Health.Heal(healPerKill * scale);
        }
    }
}
