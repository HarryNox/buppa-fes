using UnityEngine;
using UnityEngine.Rendering;

namespace BuppaFes.Enemies
{
    /// <summary>A preallocated list of instance matrices for one mesh + material.</summary>
    public sealed class InstanceBatch
    {
        public readonly Matrix4x4[] Matrices;
        public int Count;

        public InstanceBatch(int capacity) => Matrices = new Matrix4x4[capacity];

        public void Add(in Matrix4x4 m)
        {
            if (Count < Matrices.Length) Matrices[Count++] = m;
        }
    }

    /// <summary>
    /// Draws every enemy with GPU instancing, one draw per (part, material) that is in use this frame.
    /// No GameObjects, no per-enemy renderers: a few dozen draw calls cover hundreds of robots.
    /// Material slots: the colour variants first, then one "hit flash" slot.
    /// </summary>
    public sealed class EnemyRenderer
    {
        const int MaxPerCall = 1023;

        readonly EnemyRig[] _rigs = new EnemyRig[EnemyKinds.Count];
        readonly int[] _slotCount = new int[EnemyKinds.Count];
        readonly InstanceBatch[][] _batches = new InstanceBatch[EnemyKinds.Count][]; // [kind][part * slots + slot]
        readonly RenderParams[][] _params = new RenderParams[EnemyKinds.Count][];
        readonly Matrix4x4[] _world = new Matrix4x4[EnemyRig.MaxParts];

        public EnemyRig Rig(EnemyKind kind) => _rigs[(int)kind];

        /// <summary>Number of colour variants for a kind (the flash slot not included).</summary>
        public int VariantCount(EnemyKind kind) => Mathf.Max(1, _slotCount[(int)kind] - 1);

        /// <param name="variants">Materials for each colour variant (instancing must be enabled).</param>
        /// <param name="flash">Material used while an enemy flashes from a hit.</param>
        public void SetKind(EnemyKind kind, EnemyRig rig, Material[] variants, Material flash, int capacity, Bounds worldBounds)
        {
            int k = (int)kind;
            int slots = variants.Length + 1;
            _rigs[k] = rig;
            _slotCount[k] = slots;
            _batches[k] = new InstanceBatch[rig.PartCount * slots];
            for (int i = 0; i < _batches[k].Length; i++) _batches[k][i] = new InstanceBatch(capacity);

            _params[k] = new RenderParams[slots];
            for (int s = 0; s < slots; s++)
            {
                Material m = s < variants.Length ? variants[s] : flash;
                _params[k][s] = new RenderParams(m)
                {
                    worldBounds = worldBounds,
                    // A lit flash material (the boss's) keeps the shadow while it blinks; the unlit
                    // white one has no shadow pass, so this costs it nothing.
                    shadowCastingMode = ShadowCastingMode.On,
                    receiveShadows = true,
                    lightProbeUsage = LightProbeUsage.Off,
                    reflectionProbeUsage = ReflectionProbeUsage.Off,
                };
            }
        }

        public bool HasKind(EnemyKind kind) => _rigs[(int)kind] != null;

        public void BeginFrame()
        {
            for (int k = 0; k < EnemyKinds.Count; k++)
            {
                if (_batches[k] == null) continue;
                foreach (InstanceBatch b in _batches[k]) b.Count = 0;
            }
        }

        public void Add(EnemyKind kind, int variant, bool flash, in Matrix4x4 root, in EnemyState s, int id)
        {
            int k = (int)kind;
            EnemyRig rig = _rigs[k];
            if (rig == null) return;

            int slots = _slotCount[k];
            int slot = flash ? slots - 1 : Mathf.Clamp(variant, 0, slots - 2);
            rig.Pose(root, kind, s, id, _world);
            InstanceBatch[] batches = _batches[k];
            for (int p = 0; p < rig.PartCount; p++) batches[p * slots + slot].Add(_world[p]);
        }

        public void Draw()
        {
            for (int k = 0; k < EnemyKinds.Count; k++)
            {
                EnemyRig rig = _rigs[k];
                if (rig == null) continue;
                int slots = _slotCount[k];
                for (int p = 0; p < rig.PartCount; p++)
                {
                    for (int s = 0; s < slots; s++)
                    {
                        InstanceBatch b = _batches[k][p * slots + s];
                        DrawBatch(_params[k][s], rig.Meshes[p], b);
                    }
                }
            }
        }

        public static void DrawBatch(in RenderParams rp, Mesh mesh, InstanceBatch b)
        {
            for (int start = 0; start < b.Count; start += MaxPerCall)
                Graphics.RenderMeshInstanced(rp, mesh, 0, b.Matrices, Mathf.Min(MaxPerCall, b.Count - start), start);
        }
    }
}
