using System;
using System.Collections.Generic;
using BuppaFes.Core;
using BuppaFes.Feedback;
using UnityEngine;

namespace BuppaFes.Enemies
{
    public readonly struct EnemyKilledInfo
    {
        public readonly Vector3 Position;
        public readonly int Variant;
        public readonly int Tag;

        public EnemyKilledInfo(Vector3 position, int variant, int tag)
        {
            Position = position;
            Variant = variant;
            Tag = tag;
        }
    }

    [Serializable]
    public struct EnemyVariant
    {
        public string Name;
        [Tooltip("Shared materials for the robot mesh's sub-meshes (body, dark parts, eyes).")]
        public Material[] Materials;
        [Tooltip("Main color used for debris when it explodes.")]
        public Color DebrisColor;
    }

    /// <summary>
    /// Bridges the pure <see cref="EnemySwarm"/> simulation to the scene: a fixed pool of robot
    /// renderers (no Instantiate/Destroy during play), hit flash, kill effects and body-slam damage.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class EnemySystem : MonoBehaviour
    {
        [SerializeField] int capacity = 320;
        [SerializeField] SwarmSettings settings = SwarmSettings.Default;

        [Header("Visuals")]
        [SerializeField] Mesh robotMesh;
        [SerializeField] EnemyVariant[] variants = Array.Empty<EnemyVariant>();
        [Tooltip("Replaces every sub-mesh material for a frame or two when hit.")]
        [SerializeField] Material flashMaterial;
        [SerializeField] float flashDuration = 0.07f;
        [SerializeField] float visualScale = 0.85f;

        [Header("Kill feel")]
        [SerializeField] float hitStopOnKill = 0.045f;
        [SerializeField] float shakeOnKill = 0.18f;
        [Tooltip("Kills further away than this give less shake.")]
        [SerializeField] float shakeFalloffDistance = 18f;

        public EnemySwarm Swarm { get; private set; }
        public int AliveCount => Swarm.AliveCount;
        public int Capacity => capacity;

        public event Action<EnemyKilledInfo> EnemyKilled;
        public event Action<int, HitResult> EnemyHit;

        Transform[] _views;
        MeshRenderer[] _renderers;
        float[] _flashUntil;
        float[] _hitPunch;
        bool[] _flashing;
        Material[][] _variantMats;
        Material[] _flashMats;
        readonly List<int> _contacts = new List<int>(32);

        void Awake()
        {
            Swarm = new EnemySwarm(capacity, settings, Environment.TickCount);

            int subMeshes = robotMesh != null ? robotMesh.subMeshCount : 1;
            _flashMats = new Material[subMeshes];
            for (int i = 0; i < subMeshes; i++) _flashMats[i] = flashMaterial;

            _variantMats = new Material[Mathf.Max(1, variants.Length)][];
            for (int v = 0; v < _variantMats.Length; v++)
                _variantMats[v] = v < variants.Length ? variants[v].Materials : _flashMats;

            var root = new GameObject("EnemyViews").transform;
            root.SetParent(transform, false);
            _views = new Transform[capacity];
            _renderers = new MeshRenderer[capacity];
            _flashUntil = new float[capacity];
            _hitPunch = new float[capacity];
            _flashing = new bool[capacity];

            for (int i = 0; i < capacity; i++)
            {
                var go = new GameObject($"Robot{i:000}");
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = robotMesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = _variantMats[0];
                mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                mr.enabled = false;
                _views[i] = go.transform;
                _renderers[i] = mr;
            }
        }

        public int VariantCount => Mathf.Max(1, variants.Length);

        /// <returns>The enemy id, or -1 if the pool is full.</returns>
        public int Spawn(Vector3 position, int variant, int tag = 0, bool puff = true)
        {
            variant = Mathf.Clamp(variant, 0, VariantCount - 1);
            int id = Swarm.Spawn(position, variant, tag);
            if (id < 0) return -1;

            _renderers[id].sharedMaterials = _variantMats[variant];
            _renderers[id].enabled = true;
            _flashing[id] = false;
            _flashUntil[id] = 0f;
            _hitPunch[id] = 0f;
            SyncView(id);

            if (puff)
            {
                Game game = Game.Instance;
                if (game != null && game.Fx != null) game.Fx.SpawnPuff(Swarm.Get(id).Position);
            }
            return id;
        }

        /// <summary>Apply a bullet hit and play all hit / kill feedback.</summary>
        public HitResult ApplyHit(int id, float damage, Vector3 push, Vector3 point, Vector3 normal)
        {
            if (!Swarm.IsAlive(id)) return HitResult.None;

            EnemyState before = Swarm.Get(id);
            HitResult result = Swarm.ApplyDamage(id, damage, push);
            Game game = Game.Instance;

            if (result == HitResult.Damaged)
            {
                _flashUntil[id] = Time.time + flashDuration;
                _hitPunch[id] = 1f;
                if (game != null)
                {
                    if (game.Fx != null) game.Fx.EnemyHit(point, normal);
                    if (game.Sfx != null) game.Sfx.PlayHit(point);
                }
            }
            else if (result == HitResult.Killed)
            {
                _renderers[id].enabled = false;
                Vector3 center = before.Position + Vector3.up * (settings.AimHeight * visualScale);
                if (game != null)
                {
                    Color debris = before.Variant < variants.Length ? variants[before.Variant].DebrisColor : Color.white;
                    if (game.Fx != null)
                    {
                        game.Fx.EnemyHit(point, normal);
                        game.Fx.Explosion(center, debris);
                    }
                    if (game.Sfx != null) game.Sfx.PlayKill(center);
                    if (game.HitStop != null) game.HitStop.Request(hitStopOnKill);
                    if (game.Shake != null && game.PlayerController != null)
                    {
                        float dist = Vector3.Distance(game.PlayerController.transform.position, center);
                        game.Shake.AddTrauma(shakeOnKill * Mathf.Lerp(1f, 0.35f, dist / shakeFalloffDistance));
                    }
                }
                EnemyKilled?.Invoke(new EnemyKilledInfo(before.Position, before.Variant, before.Tag));
            }

            if (result != HitResult.None) EnemyHit?.Invoke(id, result);
            return result;
        }

        /// <summary>Remove every enemy without effects (restart / tests).</summary>
        public void ClearAll()
        {
            for (int i = Swarm.AliveCount - 1; i >= 0; i--)
            {
                int id = Swarm.ActiveId(i);
                _renderers[id].enabled = false;
            }
            Swarm.Clear();
        }

        void Update()
        {
            Game game = Game.Instance;
            if (game != null && game.State == GameState.Paused) return;

            Vector3 player = game != null && game.PlayerController != null
                ? game.PlayerController.transform.position
                : new Vector3(0f, 0f, 0f);

            _contacts.Clear();
            Swarm.Step(Time.deltaTime, player, _contacts);

            if (game != null && game.State == GameState.Playing && game.PlayerHealth != null)
            {
                for (int i = 0; i < _contacts.Count; i++)
                {
                    float taken = game.PlayerHealth.TakeContactHit(Swarm.Get(_contacts[i]).Position);
                    if (taken > 0f) break; // one slam per invulnerability window
                }
            }
        }

        void LateUpdate()
        {
            float now = Time.time;
            float dt = Time.deltaTime;
            for (int i = 0; i < Swarm.AliveCount; i++)
            {
                int id = Swarm.ActiveId(i);

                bool flash = now < _flashUntil[id];
                if (flash != _flashing[id])
                {
                    _flashing[id] = flash;
                    _renderers[id].sharedMaterials = flash ? _flashMats : _variantMats[Swarm.Get(id).Variant];
                }
                if (_hitPunch[id] > 0f) _hitPunch[id] = Mathf.Max(0f, _hitPunch[id] - dt * 9f);

                SyncView(id);
            }
        }

        void SyncView(int id)
        {
            ref readonly EnemyState s = ref Swarm.Get(id);

            // Pop-in: elastic overshoot while spawning.
            float spawn01 = Mathf.Clamp01(s.Age / Mathf.Max(0.01f, settings.SpawnTime));
            float pop = spawn01 >= 1f ? 1f : ElasticOut(spawn01);

            // Waddle: hop + side-to-side roll, phase-offset per enemy so the crowd isn't in sync.
            float speed = new Vector2(s.Velocity.x, s.Velocity.z).magnitude;
            float phase = s.Age * 11f + id * 1.7f;
            float hop = Mathf.Abs(Mathf.Sin(phase)) * 0.09f * Mathf.Clamp01(speed / 2f);
            float roll = Mathf.Sin(phase) * 7f * Mathf.Clamp01(speed / 2f);

            // Hit punch: squash, and lean back away from the shot.
            float punch = _hitPunch[id];
            float lean = Mathf.Clamp(s.Knockback.magnitude * 6f, 0f, 25f);
            Vector3 scale = new Vector3(1f + punch * 0.18f, 1f - punch * 0.22f, 1f + punch * 0.18f) * (visualScale * pop);

            Transform t = _views[id];
            t.SetPositionAndRotation(
                s.Position + new Vector3(0f, hop, 0f),
                Quaternion.Euler(-lean, s.Heading, roll));
            t.localScale = scale;
        }

        static float ElasticOut(float x)
        {
            const float c4 = 2f * Mathf.PI / 3f;
            return x <= 0f ? 0f : Mathf.Pow(2f, -10f * x) * Mathf.Sin((x * 10f - 0.75f) * c4) + 1f;
        }
    }
}
