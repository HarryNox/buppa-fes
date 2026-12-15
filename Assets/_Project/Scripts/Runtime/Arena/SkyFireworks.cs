using BuppaFes.Core;
using UnityEngine;

namespace BuppaFes.Arena
{
    /// <summary>
    /// Now and then a small firework goes up far behind the mountains: a rising spark, a soft flash and
    /// a round burst, with a muffled pop arriving a moment later. Background atmosphere only, kept
    /// small and sparse so it never competes with the fight. One particle system fed by Emit
    /// (no allocation while playing); it pauses with the game.
    /// </summary>
    public sealed class SkyFireworks : MonoBehaviour
    {
        [SerializeField] Material additive;
        [SerializeField] AudioClip[] pops = new AudioClip[0];

        [Header("Timing (seconds)")]
        [SerializeField] Vector2 interval = new Vector2(3.5f, 8f);
        [Tooltip("Chance that a second shell follows right after.")]
        [SerializeField, Range(0f, 1f)] float doubleChance = 0.3f;
        [SerializeField] float riseTime = 1.4f;

        [Header("Placement (m)")]
        [SerializeField] Vector2 distance = new Vector2(150f, 200f);
        [SerializeField] Vector2 burstHeight = new Vector2(55f, 85f);
        [SerializeField] Vector2 burstRadius = new Vector2(9f, 15f);

        [Header("Look")]
        [Tooltip("Particle colours are 8-bit: the HDR brightness for bloom comes from the material's intensity.")]
        [SerializeField] int starsPerBurst = 110;

        [Header("Sound")]
        [SerializeField, Range(0f, 1f)] float popVolume = 0.16f;

        static readonly Color[] Colors =
        {
            new Color(1f, 0.42f, 0.62f), new Color(0.45f, 0.85f, 1f), new Color(1f, 0.82f, 0.35f),
            new Color(0.6f, 1f, 0.55f), new Color(0.8f, 0.55f, 1f), new Color(1f, 0.55f, 0.3f),
        };

        ParticleSystem _ps;
        AudioSource _audio;
        float _nextLaunch;
        float _pendingSecond = -1f;

        // In-flight shell (at most one rising at a time; a double waits for the first to burst).
        bool _rising;
        float _riseT;
        Vector3 _from;
        Vector3 _to;
        Color _color;
        Color _color2;
        float _trailCarry;

        public int Launched { get; private set; }

        void Awake()
        {
            _ps = CreateParticles();
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0f;
            _audio.dopplerLevel = 0f;
            _audio.priority = 200;
            AudioLowPassFilter lp = gameObject.AddComponent<AudioLowPassFilter>();
            lp.cutoffFrequency = 1400f;
            _nextLaunch = Random.Range(1.5f, 3f);
        }

        void Update()
        {
            // Hold still while paused; keep going through hit-stop and slow-mo.
            bool paused = Game.Instance != null && Game.Instance.State == GameState.Paused;
            if (paused != _ps.isPaused)
            {
                if (paused) _ps.Pause(); else _ps.Play();
            }
            if (paused) return;
            float dt = Time.unscaledDeltaTime;

            if (_rising)
            {
                _riseT += dt / riseTime;
                float k = Mathf.Min(1f, _riseT);
                float eased = 1f - (1f - k) * (1f - k);
                Vector3 p = Vector3.Lerp(_from, _to, eased);
                _trailCarry += dt * 40f;
                while (_trailCarry >= 1f)
                {
                    _trailCarry -= 1f;
                    Emit(p + Random.insideUnitSphere * 0.3f, Vector3.down * 2f, Random.Range(0.3f, 0.5f), new Color(1f, 0.8f, 0.5f), 0.7f);
                }
                if (k >= 1f)
                {
                    _rising = false;
                    Burst(_to, _color, _color2);
                }
                return;
            }

            if (_pendingSecond >= 0f)
            {
                _pendingSecond -= dt;
                if (_pendingSecond < 0f) Launch();
                return;
            }

            _nextLaunch -= dt;
            if (_nextLaunch <= 0f)
            {
                _nextLaunch = Random.Range(interval.x, interval.y);
                Launch();
                if (Random.value < doubleChance) _pendingSecond = Random.Range(0.2f, 0.6f);
            }
        }

        /// <summary>Send one shell up now (also used by tests and screenshots).</summary>
        public void Launch()
        {
            float a = Random.Range(0f, Mathf.PI * 2f);
            float d = Random.Range(distance.x, distance.y);
            var ground = new Vector3(Mathf.Sin(a) * d, 0f, Mathf.Cos(a) * d);
            _from = ground + Vector3.up * 10f;
            _to = ground + Vector3.up * Random.Range(burstHeight.x, burstHeight.y) + Random.insideUnitSphere * 6f;
            int c = Random.Range(0, Colors.Length);
            _color = Colors[c];
            _color2 = Colors[(c + Random.Range(1, Colors.Length)) % Colors.Length];
            _riseT = 0f;
            _rising = true;
            Launched++;
        }

        void Burst(Vector3 center, Color a, Color b)
        {
            float radius = Random.Range(burstRadius.x, burstRadius.y);
            Emit(center, Vector3.up * 0.5f, 0.25f, Color.Lerp(a, Color.white, 0.6f), radius * 2.2f);

            float speed = radius * 1.6f;
            int n = starsPerBurst;
            for (int i = 0; i < n; i++)
            {
                // Golden-angle spiral: an even sphere of stars.
                float y = 1f - (i + 0.5f) / n * 2f;
                float r = Mathf.Sqrt(1f - y * y);
                float phi = i * 2.39996323f;
                var dir = new Vector3(Mathf.Cos(phi) * r, y, Mathf.Sin(phi) * r);
                Color col = (i & 1) == 0 ? a : b;
                Emit(center, dir * speed * Random.Range(0.9f, 1.1f), Random.Range(1.3f, 1.9f), col, Random.Range(0.9f, 1.3f));
            }

            if (pops.Length > 0 && _audio != null)
            {
                _audio.clip = pops[Random.Range(0, pops.Length)];
                _audio.volume = popVolume;
                _audio.pitch = Random.Range(0.75f, 0.9f);
                // Sound takes a while to come from that far away.
                float dist = center.magnitude;
                _audio.PlayDelayed(Mathf.Min(0.7f, dist / 343f));
            }
        }

        void Emit(Vector3 position, Vector3 velocity, float lifetime, Color color, float size)
        {
            _ps.Emit(new ParticleSystem.EmitParams
            {
                position = position, velocity = velocity, startLifetime = lifetime, startColor = color, startSize = size,
            }, 1);
        }

        ParticleSystem CreateParticles()
        {
            var go = new GameObject("SkyFireworkParticles");
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 1200;
            main.gravityModifier = 0.25f;
            main.startSpeed = 0f;
            main.useUnscaledTime = true;
            // Far beyond the arena: bounds culling must not hide them.
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;

            ParticleSystem.LimitVelocityOverLifetimeModule drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.limit = 100f;
            drag.drag = 1.2f;
            drag.multiplyDragByParticleSize = false;
            drag.multiplyDragByParticleVelocity = false;

            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.55f), new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(fade);

            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.7f, 0.8f), new Keyframe(1f, 0.2f)));

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = additive;
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 1.6f;
            r.velocityScale = 0.06f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

            ps.Play();
            return ps;
        }
    }
}
