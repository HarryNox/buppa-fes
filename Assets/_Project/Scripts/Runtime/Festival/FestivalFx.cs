using UnityEngine;

namespace BuppaFes.Festival
{
    /// <summary>
    /// Effects for the matsuri bomb and fever: the rising shell, the giant sky fireworks, the ground
    /// shockwave, per-robot confetti blow-outs, gold fever glitter and a sky/fog flash. Like the
    /// other effect systems, everything is emitted from a few shared world-space particle systems
    /// (no objects created during play, no GC).
    /// </summary>
    public sealed class FestivalFx : MonoBehaviour
    {
        [Header("Materials")]
        [Tooltip("Additive, soft round texture.")]
        [SerializeField] Material additive;
        [Tooltip("Additive ring texture.")]
        [SerializeField] Material ring;
        [Tooltip("Additive four-point star.")]
        [SerializeField] Material glitter;
        [Tooltip("Lit, vertex-colored, opaque (confetti).")]
        [SerializeField] Material litOpaque;

        [Header("Meshes")]
        [SerializeField] Mesh confettiMesh;
        [SerializeField] Mesh flatQuad;

        [Header("Sky light")]
        [SerializeField] float skyLightRange = 140f;
        [SerializeField] float groundHeight;

        public static readonly Color[] ShellColors =
        {
            new Color(1f, 0.3f, 0.5f),
            new Color(1f, 0.8f, 0.2f),
            new Color(0.25f, 0.85f, 1f),
            new Color(0.6f, 1f, 0.35f),
            new Color(0.8f, 0.45f, 1f),
            new Color(1f, 0.5f, 0.2f),
        };

        static readonly Color Gold = new Color(1f, 0.78f, 0.3f);

        ParticleSystem _stars;
        ParticleSystem _glitter;
        ParticleSystem _flash;
        ParticleSystem _rings;
        ParticleSystem _groundRings;
        ParticleSystem _confetti;

        Light _skyLight;
        float _lightTimer;
        float _lightDuration = 1f;
        float _lightPeak;

        Color _fogBase;
        Color _fogFlash;
        float _fogTimer;
        float _fogDuration = 1f;
        Camera _cam;
        Color _camBase;

        float _feverCarry;

        void Awake()
        {
            Transform ground = new GameObject("FestivalFxGround").transform;
            ground.SetParent(transform, false);
            ground.position = new Vector3(0f, groundHeight, 0f);

            _stars = Create("FStars", additive, 9000, ParticleSystemRenderMode.Stretch, gravity: 0.32f);
            SetStretch(_stars, 2.2f, 0.06f);
            Drag(_stars, 1.5f);
            Gradient(_stars,
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            SizeCurve(_stars, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.7f, 0.85f), new Keyframe(1f, 0.15f)));

            _glitter = Create("FGlitter", glitter, 6000, ParticleSystemRenderMode.Billboard, gravity: 0.1f);
            Drag(_glitter, 1.1f);
            SizeCurve(_glitter, new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(0.08f, 1f), new Keyframe(0.5f, 0.6f), new Keyframe(0.6f, 1f), new Keyframe(1f, 0f)));
            Rotation(_glitter);

            _flash = Create("FFlash", additive, 128, ParticleSystemRenderMode.Billboard);
            SizeCurve(_flash, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 1.5f)));
            FadeOut(_flash, 0.1f);

            _rings = Create("FRings", ring, 64, ParticleSystemRenderMode.Billboard);
            SizeCurve(_rings, new AnimationCurve(new Keyframe(0f, 0.1f, 0f, 3f), new Keyframe(1f, 1f)));
            Gradient(_rings,
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) });

            _groundRings = Create("FGroundRings", ring, 16, ParticleSystemRenderMode.Mesh, mesh: flatQuad, rotation3D: true);
            SizeCurve(_groundRings, new AnimationCurve(new Keyframe(0f, 0.05f, 0f, 2.5f), new Keyframe(1f, 1f)));
            Gradient(_groundRings,
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });

            _confetti = Create("FConfetti", litOpaque, 5000, ParticleSystemRenderMode.Mesh, gravity: 0.3f, mesh: confettiMesh, rotation3D: true);
            Drag(_confetti, 1.4f);
            Collide(_confetti, ground, 0.05f, 0.9f, 0.2f);
            SizeCurve(_confetti, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.85f, 1f), new Keyframe(1f, 0f)));

            var lightGo = new GameObject("SkyLight");
            lightGo.transform.SetParent(transform, false);
            _skyLight = lightGo.AddComponent<Light>();
            _skyLight.type = LightType.Point;
            _skyLight.range = skyLightRange;
            _skyLight.intensity = 0f;
            _skyLight.shadows = LightShadows.None;
            _skyLight.enabled = false;

            _fogBase = RenderSettings.fogColor;
        }

        void Start()
        {
            _cam = Camera.main;
            if (_cam != null) _camBase = _cam.backgroundColor;
        }

        void OnDestroy()
        {
            RenderSettings.fogColor = _fogBase;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_lightTimer > 0f)
            {
                _lightTimer -= dt;
                float k = Mathf.Clamp01(_lightTimer / _lightDuration);
                _skyLight.intensity = _lightPeak * k * k;
                if (_lightTimer <= 0f) _skyLight.enabled = false;
            }
            if (_fogTimer > 0f)
            {
                _fogTimer = Mathf.Max(0f, _fogTimer - dt);
                float k = _fogTimer / _fogDuration;
                Color c = Color.Lerp(_fogBase, _fogFlash, k * k);
                RenderSettings.fogColor = c;
                if (_cam != null) _cam.backgroundColor = Color.Lerp(_camBase, _fogFlash, k * k);
            }
        }

        // ------------------------------------------------------------------ bomb

        /// <summary>The bomb shell climbing: a gold glitter trail and a bright head. Call once per
        /// frame with the segment the shell covered.</summary>
        public void ShellTrail(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            float len = d.magnitude;
            int n = Mathf.Clamp(Mathf.CeilToInt(len / 0.25f), 1, 24);
            for (int i = 0; i < n; i++)
            {
                Vector3 p = Vector3.Lerp(from, to, (i + Random.value) / n);
                EmitGlitter(p, Random.insideUnitSphere * 0.6f + Vector3.down * 0.4f, Random.Range(0.5f, 0.9f),
                    Color.Lerp(Gold, Color.white, Random.value * 0.5f), Random.Range(0.25f, 0.45f));
            }
            for (int i = 0; i < 3; i++)
                EmitStar(to, (Random.insideUnitSphere + Vector3.down * 1.5f) * Random.Range(2f, 5f), Random.Range(0.25f, 0.45f), Gold, 0.07f);
            EmitFlash(to, Random.Range(1.4f, 1.9f), 0.06f, new Color(1f, 0.9f, 0.6f));
        }

        /// <summary>The main burst: a huge three-color double-shell chrysanthemum that fills the sky.</summary>
        public void GrandBurst(Vector3 center)
        {
            EmitFlash(center, 40f, 0.35f, new Color(1f, 0.95f, 0.85f));
            EmitFlash(center, 18f, 0.6f, new Color(1f, 0.7f, 0.85f));
            _rings.Emit(new ParticleSystem.EmitParams { position = center, startSize = 90f, startLifetime = 0.6f, startColor = new Color(1f, 0.85f, 0.6f) }, 1);
            _rings.Emit(new ParticleSystem.EmitParams { position = center, startSize = 60f, startLifetime = 0.9f, startColor = new Color(1f, 0.45f, 0.7f) }, 1);

            int c0 = Random.Range(0, ShellColors.Length);
            Color a = ShellColors[c0];
            Color b = ShellColors[(c0 + 2) % ShellColors.Length];
            Color c = ShellColors[(c0 + 4) % ShellColors.Length];

            // Outer shell: evenly spread stars (golden-angle spiral) in three color bands.
            const int outer = 900;
            for (int i = 0; i < outer; i++)
            {
                Vector3 dir = SpiralDirection(i, outer);
                Color col = (i / 30) % 3 == 0 ? a : ((i / 30) % 3 == 1 ? b : c);
                EmitStar(center, dir * 30f * Random.Range(0.92f, 1.08f), Random.Range(1.8f, 2.6f), col, Random.Range(0.22f, 0.32f));
            }
            // Inner pistil: white-gold, faster fade.
            const int inner = 300;
            for (int i = 0; i < inner; i++)
            {
                Vector3 dir = SpiralDirection(i, inner);
                EmitStar(center, dir * 15f * Random.Range(0.9f, 1.1f), Random.Range(1f, 1.4f), Color.Lerp(Gold, Color.white, 0.5f), 0.2f);
            }
            for (int i = 0; i < 260; i++)
            {
                EmitGlitter(center + Random.insideUnitSphere * 14f, Random.insideUnitSphere * 5f, Random.Range(1.2f, 2.4f),
                    Color.Lerp(Gold, Color.white, Random.value * 0.6f), Random.Range(0.4f, 0.8f));
            }
            SkyLight(center, new Color(1f, 0.82f, 0.7f), 45f, 1.6f);
            SkyFlash(new Color(0.75f, 0.42f, 0.62f), 1.4f);
        }

        /// <summary>A secondary shell of the finale.</summary>
        public void Shell(Vector3 center, Color a, Color b, float radius)
        {
            EmitFlash(center, radius * 1.8f, 0.18f, Color.Lerp(a, Color.white, 0.6f));
            _rings.Emit(new ParticleSystem.EmitParams { position = center, startSize = radius * 3.2f, startLifetime = 0.45f, startColor = Color.Lerp(a, Color.white, 0.3f) }, 1);
            const int stars = 260;
            float speed = radius * 2.8f;
            for (int i = 0; i < stars; i++)
            {
                Vector3 dir = SpiralDirection(i, stars);
                EmitStar(center, dir * speed * Random.Range(0.9f, 1.1f), Random.Range(1.1f, 1.6f), (i / 13) % 2 == 0 ? a : b, Random.Range(0.16f, 0.24f));
            }
            for (int i = 0; i < 50; i++)
            {
                EmitGlitter(center + Random.insideUnitSphere * radius * 0.7f, Random.insideUnitSphere * 3f,
                    Random.Range(0.6f, 1.2f), Color.Lerp(b, Color.white, 0.5f), Random.Range(0.3f, 0.5f));
            }
            SkyLight(center, Color.Lerp(a, Color.white, 0.3f), 20f, 0.6f);
        }

        /// <summary>Weeping-willow gold that drifts down over the arena.</summary>
        public void Willow(Vector3 center, float radius)
        {
            for (int i = 0; i < 360; i++)
            {
                Vector3 dir = SpiralDirection(i, 360);
                dir.y = dir.y * 0.5f + 0.25f;
                EmitGlitter(center, dir * radius * Random.Range(0.6f, 1f), Random.Range(2.2f, 3.4f),
                    Color.Lerp(Gold, new Color(1f, 0.55f, 0.2f), Random.value * 0.5f), Random.Range(0.35f, 0.6f));
            }
        }

        /// <summary>The blast front sweeping out over the ground from the player.</summary>
        public void Shockwave(Vector3 feet, float reach)
        {
            Vector3 p = new Vector3(feet.x, groundHeight + 0.08f, feet.z);
            _groundRings.Emit(new ParticleSystem.EmitParams
            {
                position = p, startSize = reach * 2.2f, startLifetime = 0.9f, startColor = new Color(1f, 0.85f, 0.55f),
                rotation3D = new Vector3(90f, 0f, 0f),
            }, 1);
            _groundRings.Emit(new ParticleSystem.EmitParams
            {
                position = p + Vector3.up * 0.02f, startSize = reach * 1.6f, startLifetime = 1.1f, startColor = new Color(1f, 0.45f, 0.75f),
                rotation3D = new Vector3(90f, 0f, 0f),
            }, 1);
            const int sparks = 240;
            for (int i = 0; i < sparks; i++)
            {
                float a = i * Mathf.PI * 2f / sparks + Random.value * 0.03f;
                Vector3 dir = new Vector3(Mathf.Cos(a), Random.Range(0.02f, 0.12f), Mathf.Sin(a));
                EmitStar(p + Vector3.up * 0.4f, dir * Random.Range(30f, 40f), Random.Range(0.6f, 0.9f),
                    ShellColors[i % ShellColors.Length], 0.16f);
            }
        }

        /// <summary>One robot caught by the blast: blown apart into confetti and glitter.</summary>
        public void BlowAway(Vector3 center, Vector3 away)
        {
            for (int i = 0; i < 12; i++)
            {
                Vector3 v = (away * Random.Range(3f, 8f) + Vector3.up * Random.Range(5f, 10f) + Random.insideUnitSphere * 3f);
                _confetti.Emit(new ParticleSystem.EmitParams
                {
                    position = center + Random.insideUnitSphere * 0.4f,
                    velocity = v,
                    startSize = Random.Range(0.12f, 0.2f),
                    startLifetime = Random.Range(2.2f, 3.2f),
                    startColor = ShellColors[Random.Range(0, ShellColors.Length)],
                    rotation3D = Random.insideUnitSphere * 180f,
                    angularVelocity3D = Random.insideUnitSphere * 720f,
                }, 1);
            }
            for (int i = 0; i < 6; i++)
            {
                EmitStar(center, (away + Vector3.up * 1.2f + Random.insideUnitSphere * 0.6f) * Random.Range(6f, 12f),
                    Random.Range(0.4f, 0.7f), ShellColors[Random.Range(0, ShellColors.Length)], 0.12f);
            }
        }

        // ------------------------------------------------------------------ fever

        /// <summary>Gold glitter drifting through the view during fever (call every frame).</summary>
        public void FeverSparkle(Transform view, float perSecond, float dt)
        {
            if (view == null) return;
            _feverCarry += perSecond * dt;
            int n = Mathf.Min(16, (int)_feverCarry);
            _feverCarry -= n;
            for (int i = 0; i < n; i++)
            {
                Vector2 r = Random.insideUnitCircle;
                Vector3 p = view.position + view.forward * Random.Range(2.5f, 9f) + view.right * r.x * 6f + view.up * (r.y * 3.5f + 1.5f);
                EmitGlitter(p, new Vector3(Random.Range(-0.3f, 0.3f), Random.Range(-1.2f, -0.4f), Random.Range(-0.3f, 0.3f)),
                    Random.Range(0.8f, 1.4f), Color.Lerp(Gold, Color.white, Random.value * 0.4f), Random.Range(0.06f, 0.14f));
            }
        }

        /// <summary>Burst of gold confetti and stars around the player as fever kicks in.</summary>
        public void FeverBurst(Vector3 feet)
        {
            for (int i = 0; i < 120; i++)
            {
                float a = Random.value * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                _confetti.Emit(new ParticleSystem.EmitParams
                {
                    position = feet + dir * Random.Range(1.5f, 4f) + Vector3.up * Random.Range(2.5f, 4.5f),
                    velocity = dir * Random.Range(1f, 3f) + Vector3.up * Random.Range(2f, 5f),
                    startSize = Random.Range(0.1f, 0.18f),
                    startLifetime = Random.Range(2f, 3f),
                    startColor = i % 3 == 0 ? Color.white : Gold,
                    rotation3D = Random.insideUnitSphere * 180f,
                    angularVelocity3D = Random.insideUnitSphere * 720f,
                }, 1);
            }
            for (int i = 0; i < 80; i++)
            {
                float a = i * Mathf.PI * 2f / 80f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0.6f, Mathf.Sin(a));
                EmitStar(feet + Vector3.up * 0.3f, dir * Random.Range(8f, 12f), Random.Range(0.5f, 0.8f), Gold, 0.12f);
            }
        }

        // ------------------------------------------------------------------ helpers

        static Vector3 SpiralDirection(int i, int count)
        {
            float y = 1f - (i + 0.5f) / count * 2f;
            float r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
            float phi = i * 2.39996f;
            return new Vector3(Mathf.Cos(phi) * r, y, Mathf.Sin(phi) * r);
        }

        void SkyLight(Vector3 position, Color color, float intensity, float duration)
        {
            if (_lightTimer > 0f && _lightPeak * (_lightTimer / _lightDuration) > intensity) return; // a brighter flash is still on
            _skyLight.transform.position = position;
            _skyLight.color = color;
            _skyLight.enabled = true;
            _skyLight.intensity = intensity;
            _lightPeak = intensity;
            _lightDuration = duration;
            _lightTimer = duration;
        }

        void SkyFlash(Color color, float duration)
        {
            _fogFlash = color;
            _fogDuration = duration;
            _fogTimer = duration;
        }

        void EmitStar(Vector3 position, Vector3 velocity, float lifetime, Color color, float size)
        {
            _stars.Emit(new ParticleSystem.EmitParams
            {
                position = position, velocity = velocity, startSize = size, startLifetime = lifetime, startColor = color,
            }, 1);
        }

        void EmitGlitter(Vector3 position, Vector3 velocity, float lifetime, Color color, float size)
        {
            _glitter.Emit(new ParticleSystem.EmitParams
            {
                position = position, velocity = velocity, startSize = size, startLifetime = lifetime, startColor = color,
                rotation = Random.Range(0f, 360f),
            }, 1);
        }

        void EmitFlash(Vector3 position, float size, float lifetime, Color color)
        {
            _flash.Emit(new ParticleSystem.EmitParams
            {
                position = position, startSize = size, startLifetime = lifetime, startColor = color, rotation = Random.Range(0f, 360f),
            }, 1);
        }

        ParticleSystem Create(string name, Material material, int maxParticles, ParticleSystemRenderMode mode,
            float gravity = 0f, Mesh mesh = null, bool rotation3D = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = maxParticles;
            main.gravityModifier = gravity;
            main.startRotation3D = rotation3D;
            main.startSpeed = 0f;
            // Fireworks keep going through hit-stop and the game-over slow-mo.
            main.useUnscaledTime = true;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.renderMode = mode;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            if (mode == ParticleSystemRenderMode.Mesh)
            {
                r.mesh = mesh;
                r.alignment = ParticleSystemRenderSpace.World;
            }
            else
            {
                r.alignment = ParticleSystemRenderSpace.View;
            }

            ps.Play();
            return ps;
        }

        static void SetStretch(ParticleSystem ps, float lengthScale, float velocityScale)
        {
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.lengthScale = lengthScale;
            r.velocityScale = velocityScale;
        }

        static void SizeCurve(ParticleSystem ps, AnimationCurve curve)
        {
            ParticleSystem.SizeOverLifetimeModule m = ps.sizeOverLifetime;
            m.enabled = true;
            m.size = new ParticleSystem.MinMaxCurve(1f, curve);
        }

        static void FadeOut(ParticleSystem ps, float holdUntil)
        {
            Gradient(ps,
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, holdUntil), new GradientAlphaKey(0f, 1f) });
        }

        static void Gradient(ParticleSystem ps, GradientColorKey[] colors, GradientAlphaKey[] alphas)
        {
            var g = new Gradient();
            g.SetKeys(colors, alphas);
            ParticleSystem.ColorOverLifetimeModule m = ps.colorOverLifetime;
            m.enabled = true;
            m.color = new ParticleSystem.MinMaxGradient(g);
        }

        static void Rotation(ParticleSystem ps)
        {
            ParticleSystem.RotationOverLifetimeModule m = ps.rotationOverLifetime;
            m.enabled = true;
            m.z = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);
        }

        static void Drag(ParticleSystem ps, float drag)
        {
            ParticleSystem.LimitVelocityOverLifetimeModule m = ps.limitVelocityOverLifetime;
            m.enabled = true;
            m.limit = 100f;
            m.drag = drag;
            m.multiplyDragByParticleSize = false;
            m.multiplyDragByParticleVelocity = false;
        }

        static void Collide(ParticleSystem ps, Transform plane, float bounce, float dampen, float radiusScale)
        {
            ParticleSystem.CollisionModule m = ps.collision;
            m.enabled = true;
            m.type = ParticleSystemCollisionType.Planes;
            m.AddPlane(plane);
            m.bounce = bounce;
            m.dampen = dampen;
            m.lifetimeLoss = 0f;
            m.radiusScale = radiusScale;
        }
    }
}
