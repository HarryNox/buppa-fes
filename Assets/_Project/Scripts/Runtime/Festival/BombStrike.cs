using BuppaFes.Combat;
using BuppaFes.Enemies;
using UnityEngine;

namespace BuppaFes.Festival
{
    /// <summary>
    /// The matsuri bomb's damage, in one place. Targets: <b>every enemy alive in the arena at the
    /// moment of the burst</b> (the sphere reaches past the fence), each takes
    /// <see cref="MatsuriBomb"/>'s damage (1000 by default: every regular robot dies; a boss with
    /// more health takes a big chunk). Built on the public <see cref="EnemySystem.ApplyHit"/> and
    /// <see cref="EnemyQueries.Sphere"/>, so each kill still gets the usual explosion, sound and
    /// kill event. When the enemy side ships its own mass-damage API, re-point these two methods
    /// at it; nothing else in the festival code touches enemies.
    /// </summary>
    public static class BombStrike
    {
        /// <summary>Collect every enemy within <paramref name="reach"/> of <paramref name="center"/>.</summary>
        /// <param name="ids">Enemy ids (caller-owned, at least EnemySystem.Capacity long).</param>
        /// <param name="distances">Flat distance of each from <paramref name="center"/>.</param>
        /// <returns>Number of targets written.</returns>
        public static int Gather(EnemySystem enemies, Vector3 center, float reach, int[] ids, float[] distances)
        {
            if (enemies == null) return 0;
            EnemySwarm swarm = enemies.Swarm;
            int n = EnemyQueries.Sphere(swarm, center, reach, ids, distances);
            for (int i = 0; i < n; i++)
            {
                Vector3 d = swarm.Get(ids[i]).Position - center;
                d.y = 0f;
                distances[i] = d.magnitude;
            }
            return n;
        }

        /// <summary>Blast one gathered enemy outward from <paramref name="center"/>.</summary>
        public static HitResult Hit(EnemySystem enemies, int id, Vector3 center, float damage, float push)
        {
            if (enemies == null || !enemies.Swarm.IsAlive(id)) return HitResult.None;
            EnemySwarm swarm = enemies.Swarm;
            Vector3 aim = swarm.AimPoint(id);
            Vector3 away = aim - center;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-6f ? away.normalized : Vector3.forward;
            return enemies.ApplyHit(id, damage, away * push, aim - away * 0.3f, -away);
        }
    }
}
