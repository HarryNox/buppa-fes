using UnityEngine;
using UnityEngine.Rendering;

namespace BuppaFes.Enemies
{
    /// <summary>
    /// Model debris thrown when a robot is destroyed: each kind has its own set of pieces (from
    /// <c>Enemy_*_Debris.fbx</c>) that start where they sat on the body and fly outward. Fixed ring
    /// buffer (oldest piece is recycled), simple ground bounce, drawn with GPU instancing.
    /// </summary>
    public sealed class DebrisSystem
    {
        struct Piece
        {
            public Vector3 Position;
            public Vector3 Velocity;
            public Quaternion Rotation;
            public Vector3 Spin; // axis * degrees/second
            public float Age;
            public float Life;
            public float Scale;
            public float Radius;
            public int Batch;
            public bool Alive;
        }

        const float Gravity = 22f;
        const float ShrinkTime = 0.45f;

        readonly Piece[] _pieces;
        int _next;
        readonly EnemyRig[] _rigs = new EnemyRig[EnemyKinds.Count];
        readonly int[] _slots = new int[EnemyKinds.Count];
        readonly int[] _firstBatch = new int[EnemyKinds.Count];
        readonly InstanceBatch[] _batches;
        readonly Mesh[] _batchMesh;
        readonly int[] _batchParams;
        readonly RenderParams[] _params;
        int _batchCount;
        int _paramCount;

        public int Capacity => _pieces.Length;
        public int ActiveCount { get; private set; }

        public DebrisSystem(int capacity, int maxBatches = 64, int maxMaterials = 16)
        {
            _pieces = new Piece[capacity];
            _batches = new InstanceBatch[maxBatches];
            _batchMesh = new Mesh[maxBatches];
            _batchParams = new int[maxBatches];
            _params = new RenderParams[maxMaterials];
        }

        /// <param name="variants">One material per colour variant of the enemy kind.</param>
        public void SetKind(EnemyKind kind, EnemyRig rig, Material[] variants, Bounds worldBounds)
        {
            int k = (int)kind;
            _rigs[k] = rig;
            _slots[k] = variants.Length;
            _firstBatch[k] = _batchCount;

            int firstParam = _paramCount;
            for (int s = 0; s < variants.Length; s++)
            {
                _params[_paramCount++] = new RenderParams(variants[s])
                {
                    worldBounds = worldBounds,
                    shadowCastingMode = ShadowCastingMode.On,
                    receiveShadows = true,
                    lightProbeUsage = LightProbeUsage.Off,
                    reflectionProbeUsage = ReflectionProbeUsage.Off,
                };
            }

            for (int p = 0; p < rig.PartCount; p++)
            {
                for (int s = 0; s < variants.Length; s++)
                {
                    _batches[_batchCount] = new InstanceBatch(_pieces.Length);
                    _batchMesh[_batchCount] = rig.Meshes[p];
                    _batchParams[_batchCount] = firstParam + s;
                    _batchCount++;
                }
            }
        }

        /// <summary>
        /// Burst a debris set at an enemy's transform.
        /// </summary>
        /// <param name="root">The enemy's model root (feet, facing).</param>
        /// <param name="center">Blast centre; pieces fly away from it.</param>
        /// <param name="power">Speed multiplier (bigger blasts throw further).</param>
        /// <param name="sets">How many copies of the set to throw (bosses throw several).</param>
        public void Burst(EnemyKind kind, int variant, in Matrix4x4 root, Vector3 center, Vector3 inherit, float power = 1f,
            int sets = 1, float scale = 1f)
        {
            int k = (int)kind;
            EnemyRig rig = _rigs[k];
            if (rig == null) return;
            int slot = Mathf.Clamp(variant, 0, _slots[k] - 1);

            for (int set = 0; set < sets; set++)
            {
                for (int p = 0; p < rig.PartCount; p++)
                {
                    Vector3 pos = root.MultiplyPoint3x4(rig.ModelPosition[p] * scale);
                    if (set > 0) pos += Random.insideUnitSphere * (0.6f * scale);
                    Vector3 dir = pos - center;
                    dir.y = Mathf.Max(0f, dir.y);
                    dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Random.onUnitSphere;
                    dir = (dir + Random.insideUnitSphere * 0.45f).normalized;

                    ref Piece piece = ref _pieces[_next];
                    if (!piece.Alive) ActiveCount++;
                    _next = (_next + 1) % _pieces.Length;

                    piece.Alive = true;
                    piece.Position = pos;
                    piece.Velocity = (dir * Random.Range(4f, 9f) + Vector3.up * Random.Range(4f, 8.5f)) * power + inherit;
                    piece.Rotation = root.rotation;
                    piece.Spin = Random.onUnitSphere * Random.Range(360f, 1080f);
                    piece.Age = 0f;
                    piece.Life = Random.Range(2.4f, 3.2f) * (kind == EnemyKind.Boss ? 1.8f : 1f);
                    piece.Scale = scale;
                    piece.Radius = rig.Radius[p] * scale;
                    piece.Batch = _firstBatch[k] + p * _slots[k] + slot;
                }
            }
        }

        /// <summary>Mean velocity of the live pieces (zero when none): which way the wreckage is flying.</summary>
        public Vector3 AverageVelocity()
        {
            Vector3 sum = Vector3.zero;
            int n = 0;
            for (int i = 0; i < _pieces.Length; i++)
            {
                if (!_pieces[i].Alive) continue;
                sum += _pieces[i].Velocity;
                n++;
            }
            return n > 0 ? sum / n : Vector3.zero;
        }

        public void Clear()
        {
            for (int i = 0; i < _pieces.Length; i++) _pieces[i].Alive = false;
            ActiveCount = 0;
        }

        public void Step(float dt)
        {
            if (dt <= 0f) return;
            for (int i = 0; i < _pieces.Length; i++)
            {
                ref Piece p = ref _pieces[i];
                if (!p.Alive) continue;

                p.Age += dt;
                if (p.Age >= p.Life)
                {
                    p.Alive = false;
                    ActiveCount--;
                    continue;
                }

                p.Velocity.y -= Gravity * dt;
                p.Position += p.Velocity * dt;
                float spin = p.Spin.magnitude;
                if (spin > 1f) p.Rotation = Normalize(Quaternion.AngleAxis(spin * dt, p.Spin / spin) * p.Rotation);

                if (p.Position.y < p.Radius)
                {
                    p.Position.y = p.Radius;
                    if (p.Velocity.y < 0f)
                    {
                        p.Velocity.y = p.Velocity.y < -2.5f ? -p.Velocity.y * 0.38f : 0f;
                        p.Velocity.x *= 0.62f;
                        p.Velocity.z *= 0.62f;
                        p.Spin *= 0.55f;
                    }
                }
            }
        }

        /// <summary>Repeated multiplication drifts off unit length; TRS rejects that.</summary>
        static Quaternion Normalize(Quaternion q)
        {
            float m = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return m > 1e-6f ? new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m) : Quaternion.identity;
        }

        public void Draw()
        {
            for (int b = 0; b < _batchCount; b++) _batches[b].Count = 0;

            for (int i = 0; i < _pieces.Length; i++)
            {
                ref Piece p = ref _pieces[i];
                if (!p.Alive) continue;
                float left = p.Life - p.Age;
                float s = p.Scale * (left < ShrinkTime ? left / ShrinkTime : 1f);
                _batches[p.Batch].Add(Matrix4x4.TRS(p.Position, p.Rotation, new Vector3(s, s, s)));
            }

            for (int b = 0; b < _batchCount; b++)
                EnemyRenderer.DrawBatch(_params[_batchParams[b]], _batchMesh[b], _batches[b]);
        }
    }
}
