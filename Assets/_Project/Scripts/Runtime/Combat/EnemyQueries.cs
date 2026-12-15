using BuppaFes.Enemies;
using UnityEngine;

namespace BuppaFes.Combat
{
    /// <summary>
    /// Shape queries over the swarm for area weapons: sphere (blasts), cone (shotgun) and capsule
    /// (laser). They only read <see cref="EnemySwarm"/>, write matching ids into caller-owned
    /// buffers and never allocate. Each enemy is its aim-point sphere (<see cref="SwarmSettings.HitRadius"/>),
    /// the same body the bullets hit.
    /// The enemy-side owner plans its own radius / pierce APIs on EnemySystem; these can be
    /// re-pointed at them later without changing any weapon.
    /// </summary>
    public static class EnemyQueries
    {
        /// <summary>Enemies whose hit sphere touches the blast sphere.</summary>
        /// <param name="ids">Matching enemy ids.</param>
        /// <param name="t01">0 = at the center, 1 = at the edge (for damage falloff).</param>
        /// <returns>Number of matches written.</returns>
        public static int Sphere(EnemySwarm swarm, Vector3 center, float radius, int[] ids, float[] t01)
        {
            if (swarm == null || !(radius > 0f)) return 0;

            float hitR = swarm.Settings.HitRadius;
            float reach = radius + hitR;
            float reach2 = reach * reach;
            int max = Mathf.Min(ids.Length, t01.Length);
            int n = 0;

            for (int i = 0; i < swarm.AliveCount && n < max; i++)
            {
                int id = swarm.ActiveId(i);
                Vector3 d = swarm.AimPoint(id) - center;
                float d2 = d.sqrMagnitude;
                if (d2 > reach2) continue;

                float surface = Mathf.Max(0f, Mathf.Sqrt(d2) - hitR);
                ids[n] = id;
                t01[n] = Mathf.Clamp01(surface / radius);
                n++;
            }
            return n;
        }

        /// <summary>Enemies inside a cone (shotgun blast). The cone is widened by the hit radius so a
        /// body half inside still counts.</summary>
        /// <param name="along">Distance along the cone axis of each match.</param>
        public static int Cone(EnemySwarm swarm, Vector3 origin, Vector3 direction, float range, float halfAngleDeg,
            int[] ids, float[] along)
        {
            if (swarm == null || !(range > 0f) || direction.sqrMagnitude < 1e-12f) return 0;
            Vector3 dir = direction.normalized;

            float hitR = swarm.Settings.HitRadius;
            float tan = Mathf.Tan(Mathf.Clamp(halfAngleDeg, 0f, 89f) * Mathf.Deg2Rad);
            int max = Mathf.Min(ids.Length, along.Length);
            int n = 0;

            for (int i = 0; i < swarm.AliveCount && n < max; i++)
            {
                int id = swarm.ActiveId(i);
                Vector3 v = swarm.AimPoint(id) - origin;
                float a = Vector3.Dot(v, dir);
                if (a < -hitR || a > range + hitR) continue;

                float perp2 = (v - dir * a).sqrMagnitude;
                float allowed = Mathf.Max(0f, a) * tan + hitR;
                if (perp2 > allowed * allowed) continue;

                ids[n] = id;
                along[n] = Mathf.Max(0f, a);
                n++;
            }
            return n;
        }

        /// <summary>Enemies a straight beam passes through (capsule from origin, <paramref name="length"/> long).
        /// Every enemy on the line counts: beams pierce.</summary>
        /// <param name="along">Distance along the beam of each match.</param>
        public static int Beam(EnemySwarm swarm, Vector3 origin, Vector3 direction, float length, float radius,
            int[] ids, float[] along)
        {
            if (swarm == null || !(length > 0f) || direction.sqrMagnitude < 1e-12f) return 0;
            Vector3 dir = direction.normalized;

            float reach = Mathf.Max(0f, radius) + swarm.Settings.HitRadius;
            float reach2 = reach * reach;
            int max = Mathf.Min(ids.Length, along.Length);
            int n = 0;

            for (int i = 0; i < swarm.AliveCount && n < max; i++)
            {
                int id = swarm.ActiveId(i);
                Vector3 v = swarm.AimPoint(id) - origin;
                float raw = Vector3.Dot(v, dir);
                if (raw < 0f) continue; // nothing behind the muzzle
                float a = Mathf.Min(raw, length);
                if ((v - dir * a).sqrMagnitude > reach2) continue;

                ids[n] = id;
                along[n] = a;
                n++;
            }
            return n;
        }

        /// <summary>Linear damage falloff: <paramref name="near"/> at t = 0, <paramref name="far"/> at t = 1.</summary>
        public static float Falloff(float t01, float near, float far) => Mathf.Lerp(near, far, Mathf.Clamp01(t01));
    }
}
