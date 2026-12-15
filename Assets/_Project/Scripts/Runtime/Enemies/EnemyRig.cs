using System;
using System.Collections.Generic;
using UnityEngine;

namespace BuppaFes.Enemies
{
    /// <summary>Which joint a model part is, so procedural animation can find it by meaning, not index.</summary>
    public enum PartRole : byte
    {
        Other,
        Body,
        Head,
        ArmL,
        ArmR,
        ForearmL,
        ForearmR,
        LegL,
        LegR,
        Key,
        Pinwheel,
        Wheel,
        Base,
        Jaw,
    }

    /// <summary>
    /// The part hierarchy of one enemy model, read once from the imported FBX (no GameObjects are
    /// instantiated). Every part is a separate mesh with its pivot on the joint and zero bind rotation,
    /// so posing is just "parent matrix x translate(pivot) x rotate(joint)".
    /// </summary>
    public sealed class EnemyRig
    {
        public const int MaxParts = 16;

        public readonly int PartCount;
        public readonly Mesh[] Meshes;
        /// <summary>Index of the parent part, or -1 for parts attached to the model root.</summary>
        public readonly int[] Parent;
        /// <summary>Pivot position relative to the parent part's pivot (or the model root).</summary>
        public readonly Vector3[] LocalPosition;
        /// <summary>Pivot position relative to the model root.</summary>
        public readonly Vector3[] ModelPosition;
        public readonly PartRole[] Roles;
        /// <summary>Rough radius of each part's mesh (debris ground contact).</summary>
        public readonly float[] Radius;

        EnemyRig(List<Transform> parts, Transform root)
        {
            PartCount = parts.Count;
            Meshes = new Mesh[PartCount];
            Parent = new int[PartCount];
            LocalPosition = new Vector3[PartCount];
            ModelPosition = new Vector3[PartCount];
            Roles = new PartRole[PartCount];
            Radius = new float[PartCount];

            for (int i = 0; i < PartCount; i++)
            {
                Transform t = parts[i];
                Meshes[i] = t.GetComponent<MeshFilter>().sharedMesh;
                ModelPosition[i] = root.InverseTransformPoint(t.position);
                Roles[i] = RoleFromName(t.name);
                Bounds b = Meshes[i].bounds;
                Radius[i] = Mathf.Max(0.03f, Mathf.Min(b.extents.x, Mathf.Min(b.extents.y, b.extents.z)) + 0.02f);

                Parent[i] = -1;
                for (Transform p = t.parent; p != null && p != root; p = p.parent)
                {
                    int idx = parts.IndexOf(p);
                    if (idx >= 0)
                    {
                        Parent[i] = idx;
                        break;
                    }
                }
                LocalPosition[i] = Parent[i] >= 0 ? ModelPosition[i] - ModelPosition[Parent[i]] : ModelPosition[i];
            }
        }

        /// <summary>Build from an imported model. Parts come out parent-first, so poses can be evaluated in order.</summary>
        public static EnemyRig FromModel(GameObject model)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            var parts = new List<Transform>();
            Collect(model.transform, parts);
            if (parts.Count == 0) throw new ArgumentException($"{model.name} has no mesh parts", nameof(model));
            if (parts.Count > MaxParts) throw new ArgumentException($"{model.name} has more than {MaxParts} parts", nameof(model));
            return new EnemyRig(parts, model.transform);
        }

        static void Collect(Transform t, List<Transform> parts)
        {
            MeshFilter mf = t.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) parts.Add(t);
            for (int i = 0; i < t.childCount; i++) Collect(t.GetChild(i), parts);
        }

        public static PartRole RoleFromName(string name)
        {
            if (name.StartsWith("Wheel", StringComparison.Ordinal)) return PartRole.Wheel;
            return name switch
            {
                "Body" => PartRole.Body,
                "Head" => PartRole.Head,
                "Arm_L" => PartRole.ArmL,
                "Arm_R" => PartRole.ArmR,
                "Forearm_L" => PartRole.ForearmL,
                "Forearm_R" => PartRole.ForearmR,
                "Leg_L" => PartRole.LegL,
                "Leg_R" => PartRole.LegR,
                "Key" => PartRole.Key,
                "Pinwheel" => PartRole.Pinwheel,
                "Base" => PartRole.Base,
                "Jaw" => PartRole.Jaw,
                _ => PartRole.Other,
            };
        }

        /// <summary>
        /// World matrices of every part for one enemy. <paramref name="world"/> must hold at least
        /// <see cref="PartCount"/> entries.
        /// </summary>
        public void Pose(in Matrix4x4 root, EnemyKind kind, in EnemyState s, int id, Matrix4x4[] world)
        {
            for (int i = 0; i < PartCount; i++)
            {
                Quaternion r = EnemyPose.Joint(kind, Roles[i], s, id);
                Matrix4x4 local = Matrix4x4.TRS(LocalPosition[i], r, Vector3.one);
                int p = Parent[i];
                world[i] = (p >= 0 ? world[p] : root) * local;
            }
        }
    }

    /// <summary>
    /// Procedural animation: joint rotations from walk distance, age and behaviour mode.
    /// Rotations are local Euler angles (degrees); +X swings a hanging limb backwards.
    /// </summary>
    public static class EnemyPose
    {
        public static Quaternion Joint(EnemyKind kind, PartRole role, in EnemyState s, int id)
        {
            if (role == PartRole.Other) return Quaternion.identity;
            float speed = new Vector2(s.Velocity.x, s.Velocity.z).magnitude;
            float t = s.Age;
            float seed = id * 1.37f;

            switch (kind)
            {
                case EnemyKind.Zako:
                {
                    float sf = Mathf.Clamp01(speed / 2f);
                    float sw = Mathf.Sin(s.Stride * 3.2f + seed);
                    switch (role)
                    {
                        case PartRole.LegL: return Quaternion.Euler(sw * 38f * sf, 0f, 0f);
                        case PartRole.LegR: return Quaternion.Euler(-sw * 38f * sf, 0f, 0f);
                        case PartRole.ArmL: return Quaternion.Euler(-sw * 32f * sf, 0f, -6f);
                        case PartRole.ArmR: return Quaternion.Euler(-25f + sw * 14f * sf, 0f, 8f);
                        case PartRole.Head: return Quaternion.Euler(Mathf.Sin(s.Stride * 6.4f + seed) * 5f * sf, 0f, Mathf.Sin(t * 2f + seed) * 4f);
                        case PartRole.Key: return Quaternion.Euler(0f, 0f, t * 300f + seed * 40f);
                        case PartRole.Pinwheel: return Quaternion.Euler(0f, 0f, t * 420f + s.Stride * 150f);
                    }
                    break;
                }

                case EnemyKind.Dash:
                {
                    switch (role)
                    {
                        case PartRole.Wheel: return Quaternion.Euler(s.Stride / 0.3f * Mathf.Rad2Deg, 0f, 0f);
                        case PartRole.Body:
                            return s.Mode switch
                            {
                                EnemyMode.Windup => Quaternion.Euler(-14f + Mathf.Sin(t * 70f) * 4f, 0f, Mathf.Sin(t * 53f) * 3f),
                                EnemyMode.Charge => Quaternion.Euler(22f, 0f, 0f),
                                EnemyMode.Recover => Quaternion.Euler(0f, 0f, Mathf.Sin(s.ModeTimer * 22f) * 12f * s.ModeTimer),
                                _ => Quaternion.Euler(5f + Mathf.Sin(t * 6f + seed) * 3f, 0f, Mathf.Sin(t * 3f + seed) * 6f),
                            };
                        case PartRole.ArmL:
                        case PartRole.ArmR:
                        {
                            float side = role == PartRole.ArmL ? -1f : 1f;
                            if (s.Mode == EnemyMode.Charge) return Quaternion.Euler(75f, 0f, side * 25f);
                            if (s.Mode == EnemyMode.Windup) return Quaternion.Euler(-50f + Mathf.Sin(t * 40f) * 10f, 0f, side * 10f);
                            return Quaternion.Euler(Mathf.Sin(t * 5f + seed + side) * 20f, 0f, side * 8f);
                        }
                        case PartRole.Head:
                            return Quaternion.Euler(s.Mode == EnemyMode.Charge ? -12f : Mathf.Sin(t * 4f + seed) * 5f, 0f, 0f);
                    }
                    break;
                }

                case EnemyKind.Deka:
                {
                    float sf = Mathf.Clamp01(speed / 1.2f);
                    float sw = Mathf.Sin(s.Stride * 1.6f + seed);
                    float drum = Mathf.Sin(t * 7f + seed);
                    switch (role)
                    {
                        case PartRole.LegL: return Quaternion.Euler(sw * 24f * sf, 0f, 0f);
                        case PartRole.LegR: return Quaternion.Euler(-sw * 24f * sf, 0f, 0f);
                        case PartRole.Body: return Quaternion.Euler(0f, 0f, sw * 5f * sf);
                        case PartRole.ArmL: return Quaternion.Euler(-35f - drum * 35f, 0f, 0f);
                        case PartRole.ArmR: return Quaternion.Euler(-35f + drum * 35f, 0f, 0f);
                        case PartRole.Head: return Quaternion.Euler(0f, 0f, Mathf.Sin(t * 3f + seed) * 6f);
                    }
                    break;
                }

                case EnemyKind.Boss:
                {
                    bool dropping = s.Mode == EnemyMode.Drop;
                    float slam = Mathf.Max(0f, Mathf.Sin(t * 1.7f));
                    if (s.Mode == EnemyMode.Windup || s.Mode == EnemyMode.Recover)
                    {
                        // Slam: both arms up and shaking (the tell), then down hard in front.
                        bool up = s.Mode == EnemyMode.Windup;
                        float shake = up ? Mathf.Sin(t * 38f) * 6f : 0f;
                        switch (role)
                        {
                            case PartRole.Body: return Quaternion.Euler(up ? -9f : 10f, 0f, shake * 0.3f);
                            case PartRole.Head: return Quaternion.Euler(up ? -12f : 8f, 0f, shake * 0.5f);
                            case PartRole.Jaw: return Quaternion.Euler(up ? 30f : 8f, 0f, 0f);
                            case PartRole.ArmL: return Quaternion.Euler(up ? -150f + shake : 15f, 0f, 0f);
                            case PartRole.ArmR: return Quaternion.Euler(up ? -150f - shake : 15f, 0f, 0f);
                            case PartRole.ForearmL:
                            case PartRole.ForearmR: return Quaternion.Euler(up ? -25f : 0f, 0f, 0f);
                        }
                    }
                    switch (role)
                    {
                        case PartRole.Wheel: return Quaternion.Euler(s.Stride * Mathf.Rad2Deg, 0f, 0f);
                        case PartRole.Body: return Quaternion.Euler(Mathf.Sin(t * 0.8f) * 2f, 0f, Mathf.Sin(t * 1.6f) * 4f);
                        case PartRole.Head: return Quaternion.Euler(Mathf.Sin(t * 2.3f) * 3f, Mathf.Sin(t * 0.9f) * 12f, 0f);
                        case PartRole.Jaw: return Quaternion.Euler(dropping ? 28f : (0.5f + 0.5f * Mathf.Sin(t * 3.4f)) * 22f, 0f, 0f);
                        case PartRole.ArmL: return Quaternion.Euler(dropping ? -70f : -20f + Mathf.Sin(t * 1.9f) * 18f, 0f, 0f);
                        case PartRole.ForearmL: return Quaternion.Euler(0f, 0f, Mathf.Sin(t * 5f) * 30f);
                        case PartRole.ArmR: return Quaternion.Euler(dropping ? -70f : -20f - slam * slam * slam * 50f, 0f, 0f);
                        case PartRole.ForearmR: return Quaternion.Euler(-40f * slam, 0f, 0f);
                    }
                    break;
                }
            }
            return Quaternion.identity;
        }
    }
}
