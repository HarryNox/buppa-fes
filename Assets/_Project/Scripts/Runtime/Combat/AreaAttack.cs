using System;
using BuppaFes.Enemies;
using UnityEngine;

namespace BuppaFes.Combat
{
    [Serializable]
    public struct BlastSettings
    {
        public float Radius;
        [Tooltip("Damage to an enemy at the center.")]
        public float CenterDamage;
        [Tooltip("Damage to an enemy at the very edge.")]
        public float EdgeDamage;
        [Tooltip("Outward knockback speed at the center (survivors only).")]
        public float Push;
    }

    public struct AttackResult
    {
        public int Hits;
        public int Kills;
    }

    /// <summary>
    /// Area damage for the crate weapons, built only on public EnemySystem API
    /// (<see cref="EnemySystem.ApplyHit"/> for each enemy, so every hit and kill gets the usual
    /// flash, sparks, explosion, sound and kill event). Targets are gathered first and damaged
    /// afterwards, because a kill reorders the swarm's active list.
    /// </summary>
    public static class AreaAttack
    {
        static int[] s_ids = new int[512];
        static float[] s_values = new float[512];

        static void Ensure(EnemySwarm swarm)
        {
            if (s_ids.Length >= swarm.Capacity) return;
            int size = Mathf.NextPowerOfTwo(swarm.Capacity);
            s_ids = new int[size];
            s_values = new float[size];
        }

        /// <summary>Radial blast: damage and outward push fall off linearly from center to edge.</summary>
        public static AttackResult Blast(EnemySystem enemies, Vector3 center, in BlastSettings s)
        {
            var result = new AttackResult();
            if (enemies == null) return result;
            EnemySwarm swarm = enemies.Swarm;
            Ensure(swarm);

            int n = EnemyQueries.Sphere(swarm, center, s.Radius, s_ids, s_values);
            for (int i = 0; i < n; i++)
            {
                int id = s_ids[i];
                if (!swarm.IsAlive(id)) continue;

                Vector3 aim = swarm.AimPoint(id);
                Vector3 away = aim - center;
                away.y = 0f;
                away = away.sqrMagnitude > 1e-6f ? away.normalized : RandomFlat();

                float t = s_values[i];
                float damage = EnemyQueries.Falloff(t, s.CenterDamage, s.EdgeDamage);
                Vector3 push = away * (s.Push * (1f - 0.6f * t));
                Tally(ref result, enemies.ApplyHit(id, damage, push, aim - away * 0.4f, -away));
            }
            return result;
        }

        /// <summary>Shotgun cone: everything in the cone is hit; damage and knockback fall off with distance.</summary>
        public static AttackResult Cone(EnemySystem enemies, Vector3 origin, Vector3 direction, float range, float halfAngleDeg,
            float nearDamage, float farDamage, float nearPush, float farPush)
        {
            var result = new AttackResult();
            if (enemies == null) return result;
            EnemySwarm swarm = enemies.Swarm;
            Ensure(swarm);

            Vector3 dir = direction.normalized;
            int n = EnemyQueries.Cone(swarm, origin, dir, range, halfAngleDeg, s_ids, s_values);
            for (int i = 0; i < n; i++)
            {
                int id = s_ids[i];
                if (!swarm.IsAlive(id)) continue;

                float t = Mathf.Clamp01(s_values[i] / range);
                Vector3 aim = swarm.AimPoint(id);
                // Push along the shot, fanned out a little from the axis so the crowd scatters.
                Vector3 side = aim - (origin + dir * s_values[i]);
                side.y = 0f;
                Vector3 pushDir = dir + side * 0.35f;
                pushDir.y = 0f;
                pushDir = pushDir.sqrMagnitude > 1e-6f ? pushDir.normalized : dir;

                float damage = EnemyQueries.Falloff(t, nearDamage, farDamage);
                Vector3 push = pushDir * EnemyQueries.Falloff(t, nearPush, farPush);
                Tally(ref result, enemies.ApplyHit(id, damage, push, aim - dir * 0.5f, -dir));
            }
            return result;
        }

        /// <summary>Piercing beam: every enemy on the line takes the same damage.</summary>
        public static AttackResult Beam(EnemySystem enemies, Vector3 origin, Vector3 direction, float length, float radius,
            float damage, float push)
        {
            var result = new AttackResult();
            if (enemies == null) return result;
            EnemySwarm swarm = enemies.Swarm;
            Ensure(swarm);

            Vector3 dir = direction.normalized;
            int n = EnemyQueries.Beam(swarm, origin, dir, length, radius, s_ids, s_values);
            for (int i = 0; i < n; i++)
            {
                int id = s_ids[i];
                if (!swarm.IsAlive(id)) continue;
                Vector3 point = origin + dir * s_values[i];
                Tally(ref result, enemies.ApplyHit(id, damage, dir * push, point, -dir));
            }
            return result;
        }

        static void Tally(ref AttackResult r, HitResult hit)
        {
            if (hit == HitResult.None) return;
            r.Hits++;
            if (hit == HitResult.Killed) r.Kills++;
        }

        static Vector3 RandomFlat()
        {
            float a = UnityEngine.Random.value * Mathf.PI * 2f;
            return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
        }
    }
}
