using System;
using UnityEngine;

namespace BuppaFes.Combat
{
    [Serializable]
    public struct AutoAimSettings
    {
        [Tooltip("Half-angle of the assist cone in degrees. Targets outside are ignored.")]
        [Range(0f, 30f)] public float ConeAngle;

        [Tooltip("0 = no assist, 1 = snap straight at the chosen target.")]
        [Range(0f, 1f)] public float Strength;

        [Tooltip("Targets further away than this are ignored.")]
        public float MaxDistance;

        [Tooltip("How much distance matters when picking between targets (0 = angle only).")]
        [Range(0f, 1f)] public float DistanceWeight;

        public static AutoAimSettings Default => new AutoAimSettings
        {
            ConeAngle = 5f,
            Strength = 0.75f,
            MaxDistance = 60f,
            DistanceWeight = 0.25f,
        };
    }

    /// <summary>
    /// Weak "bullet magnetism": bends a shot toward the best target inside a small cone.
    /// Pure math so it can be tested without a scene.
    /// </summary>
    public static class AutoAim
    {
        /// <param name="origin">Shot origin (usually the camera).</param>
        /// <param name="direction">Desired shot direction (any length).</param>
        /// <param name="targets">Aim points to consider; only the first <paramref name="count"/> are read.</param>
        /// <param name="chosen">Index of the chosen target, or -1.</param>
        /// <returns>The adjusted, normalized direction.</returns>
        public static Vector3 Adjust(in AutoAimSettings settings, Vector3 origin, Vector3 direction,
            Vector3[] targets, int count, out int chosen)
        {
            chosen = -1;
            Vector3 dir = direction.sqrMagnitude > 1e-12f ? direction.normalized : Vector3.forward;
            if (targets == null || settings.Strength <= 0f || settings.ConeAngle <= 0f) return dir;

            count = Mathf.Min(count, targets.Length);
            float cosCone = Mathf.Cos(settings.ConeAngle * Mathf.Deg2Rad);
            float maxDistSq = settings.MaxDistance * settings.MaxDistance;
            float bestScore = float.PositiveInfinity;
            Vector3 bestDir = dir;

            for (int i = 0; i < count; i++)
            {
                Vector3 to = targets[i] - origin;
                float distSq = to.sqrMagnitude;
                if (distSq < 1e-6f || distSq > maxDistSq) continue;

                float dist = Mathf.Sqrt(distSq);
                Vector3 toN = to / dist;
                float cos = Vector3.Dot(dir, toN);
                if (cos < cosCone) continue;

                float angle01 = Mathf.Acos(Mathf.Clamp(cos, -1f, 1f)) * Mathf.Rad2Deg / settings.ConeAngle;
                float dist01 = settings.MaxDistance > 0f ? dist / settings.MaxDistance : 0f;
                float score = angle01 * (1f - settings.DistanceWeight) + dist01 * settings.DistanceWeight;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestDir = toN;
                    chosen = i;
                }
            }

            if (chosen < 0) return dir;
            return Vector3.Slerp(dir, bestDir, settings.Strength).normalized;
        }
    }
}
