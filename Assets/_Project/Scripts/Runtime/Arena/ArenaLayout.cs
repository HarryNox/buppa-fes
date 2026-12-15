using UnityEngine;

namespace BuppaFes.Arena
{
    /// <summary>
    /// Where things are in the night-festival arena, read from the markers in SM_Arena_Full.fbx by
    /// the scene builder: the player start, the eight entrances and the eight enemy spawn points
    /// outside them (about 46 m out, on the paths). Every pose faces the plaza centre.
    /// Data only: the spawn logic lives in Waves/ and reads it from here.
    /// </summary>
    public sealed class ArenaLayout : MonoBehaviour
    {
        [Tooltip("Open, flat plaza radius (m): nothing stands inside it.")]
        [SerializeField] float plazaRadius = 28f;
        [Tooltip("Radius of the invisible wall that keeps the player in (m).")]
        [SerializeField] float boundaryRadius = 33.2f;
        [SerializeField] Pose playerStart = new Pose(Vector3.zero, Quaternion.identity);
        [Tooltip("Entrances in marker order (Gate_00 … Gate_07): ±X/±Z are torii, the diagonals arches.")]
        [SerializeField] Pose[] gates = new Pose[0];
        [Tooltip("Enemy spawn points in marker order (Spawn_00 … Spawn_07), one outside each gate.")]
        [SerializeField] Pose[] spawns = new Pose[0];
        [SerializeField] Pose yagura = new Pose(Vector3.zero, Quaternion.identity);

        static ArenaLayout _instance;

        /// <summary>The arena in the loaded scene (null when there is none).</summary>
        public static ArenaLayout Instance
        {
            get
            {
                if (_instance == null) _instance = FindAnyObjectByType<ArenaLayout>();
                return _instance;
            }
        }

        public float PlazaRadius => plazaRadius;
        public float BoundaryRadius => boundaryRadius;
        public Pose PlayerStart => playerStart;
        public Pose Yagura => yagura;
        public int GateCount => gates.Length;
        public int SpawnCount => spawns.Length;

        /// <summary>Entrance <paramref name="index"/> (wraps around).</summary>
        public Pose Gate(int index) => gates[Wrap(index, gates.Length)];

        /// <summary>Spawn point <paramref name="index"/> (wraps around). Spawn i lies outside gate i.</summary>
        public Pose Spawn(int index) => spawns[Wrap(index, spawns.Length)];

        /// <summary>The spawn point whose direction from the centre is closest to <paramref name="degrees"/>
        /// (0 = +Z, clockwise seen from above, like <see cref="Mathf.Atan2"/>(x, z)).</summary>
        public int NearestSpawn(float degrees)
        {
            int best = 0;
            float bestDelta = float.MaxValue;
            for (int i = 0; i < spawns.Length; i++)
            {
                Vector3 p = spawns[i].position;
                float a = Mathf.Atan2(p.x, p.z) * Mathf.Rad2Deg;
                float d = Mathf.Abs(Mathf.DeltaAngle(a, degrees));
                if (d < bestDelta)
                {
                    bestDelta = d;
                    best = i;
                }
            }
            return best;
        }

        void Awake()
        {
            if (_instance == null) _instance = this;
        }

        void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        static int Wrap(int i, int n) => ((i % n) + n) % n;

#if UNITY_EDITOR
        /// <summary>Filled in by the scene builder from the FBX markers.</summary>
        public void EditorSet(float plaza, float boundary, Pose start, Pose[] gatePoses, Pose[] spawnPoses, Pose yaguraPose)
        {
            plazaRadius = plaza;
            boundaryRadius = boundary;
            playerStart = start;
            gates = gatePoses;
            spawns = spawnPoses;
            yagura = yaguraPose;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.3f);
            foreach (Pose s in spawns)
            {
                Gizmos.DrawWireSphere(s.position + Vector3.up, 1f);
                Gizmos.DrawLine(s.position + Vector3.up, s.position + Vector3.up + s.forward * 3f);
            }
            Gizmos.color = new Color(1f, 0.85f, 0.3f);
            foreach (Pose g in gates) Gizmos.DrawWireCube(g.position + Vector3.up, new Vector3(1f, 2f, 1f));
        }
#endif
    }
}
