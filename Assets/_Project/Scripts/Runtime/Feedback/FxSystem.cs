using UnityEngine;

namespace BuppaFes.Feedback
{
    /// <summary>
    /// All transient VFX (tracers, sparks, explosions, debris, confetti, casings) are emitted from
    /// a handful of shared world-space particle systems via <see cref="ParticleSystem.Emit(ParticleSystem.EmitParams,int)"/>.
    /// No per-effect GameObjects means no instantiation, no pooling bookkeeping and no GC, however
    /// many robots blow up at once. The systems are configured in code so every tuning value is
    /// reviewable in one file.
    /// </summary>
    public sealed class FxSystem : MonoBehaviour
    {
        [Header("Materials")]
        [Tooltip("Additive, soft round texture.")]
        [SerializeField] Material additive;
        [Tooltip("Alpha-blended, soft round texture.")]
        [SerializeField] Material alphaBlended;
        [Tooltip("Lit, vertex-colored, opaque (debris / casings / confetti).")]
        [SerializeField] Material litOpaque;

        [Header("Meshes")]
        [SerializeField] Mesh debrisMesh;
        [SerializeField] Mesh shellMesh;
        [SerializeField] Mesh confettiMesh;

        [Header("Tuning")]
        [SerializeField] float tracerSpeed = 240f;
        [SerializeField] int explosionLights = 6;
        [SerializeField] float groundHeight;

        public static readonly Color[] FestivalPalette =
        {
            new Color(1f, 0.35f, 0.55f),
            new Color(1f, 0.82f, 0.2f),
            new Color(0.2f, 0.85f, 0.95f),
            new Color(0.55f, 0.95f, 0.35f),
            new Color(1f, 0.55f, 0.15f),
            new Color(0.75f, 0.5f, 1f),
            Color.white,
        };

        static readonly Color DarkPart = new Color(0.17f, 0.18f, 0.26f);

        ParticleSystem _tracers;
        ParticleSystem _sparks;
        ParticleSystem _flash;
        ParticleSystem _fire;
        ParticleSystem _smoke;
        ParticleSystem _debris;
        ParticleSystem _confetti;
        ParticleSystem _shells;
        ParticleSystem _dust;

        Light[] _lights;
        float[] _lightTimers;
        int _nextLight;
        const float LightDuration = 0.28f;
        const float LightIntensity = 9f;

        void Awake()
        {
            Transform ground = new GameObject("FxGroundPlane").transform;
            ground.SetParent(transform, false);
            ground.position = new Vector3(0f, groundHeight, 0f);

            _tracers = Create("Tracers", additive, 256, ParticleSystemRenderMode.Stretch);
            SetStretch(_tracers, 0.0f, 0.011f);

            _sparks = Create("Sparks", additive, 3000, ParticleSystemRenderMode.Stretch, gravity: 1.3f);
            SetStretch(_sparks, 1.2f, 0.035f);
            FadeOut(_sparks, 0.6f);

            _flash = Create("Flash", additive, 256, ParticleSystemRenderMode.Billboard);
            SizeCurve(_flash, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(1f, 1.35f)));
            FadeOut(_flash, 0.2f);

            _fire = Create("Fire", additive, 2000, ParticleSystemRenderMode.Billboard, gravity: -0.15f);
            SizeCurve(_fire, new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(0.18f, 1f), new Keyframe(1f, 0.15f)));
            Gradient(_fire,
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.85f, 0.35f), 0.2f),
                        new GradientColorKey(new Color(1f, 0.45f, 0.12f), 0.55f), new GradientColorKey(new Color(0.6f, 0.1f, 0.2f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.5f), new GradientAlphaKey(0f, 1f) });
            Rotation(_fire);

            _smoke = Create("Smoke", alphaBlended, 1000, ParticleSystemRenderMode.Billboard, gravity: -0.06f);
            SizeCurve(_smoke, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 1.6f)));
            Gradient(_smoke,
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.55f, 0.12f), new GradientAlphaKey(0f, 1f) });
            Rotation(_smoke);

            _debris = Create("Debris", litOpaque, 3000, ParticleSystemRenderMode.Mesh, gravity: 2.4f, mesh: debrisMesh, rotation3D: true);
            Collide(_debris, ground, 0.38f, 0.25f, 0.5f);
            SizeCurve(_debris, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.8f, 1f), new Keyframe(1f, 0f)));

            _confetti = Create("Confetti", litOpaque, 4000, ParticleSystemRenderMode.Mesh, gravity: 0.3f, mesh: confettiMesh, rotation3D: true);
            Drag(_confetti, 1.6f);
            Collide(_confetti, ground, 0.05f, 0.9f, 0.2f);
            SizeCurve(_confetti, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.85f, 1f), new Keyframe(1f, 0f)));

            _shells = Create("Shells", litOpaque, 200, ParticleSystemRenderMode.Mesh, gravity: 2.6f, mesh: shellMesh, rotation3D: true, size3D: true);
            Collide(_shells, ground, 0.45f, 0.35f, 0.15f);
            SizeCurve(_shells, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.85f, 1f), new Keyframe(1f, 0f)));

            _dust = Create("Dust", alphaBlended, 400, ParticleSystemRenderMode.Billboard, gravity: -0.05f);
            SizeCurve(_dust, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(1f, 1.3f)));
            FadeOut(_dust, 0.1f);

            _lights = new Light[explosionLights];
            _lightTimers = new float[explosionLights];
            for (int i = 0; i < explosionLights; i++)
            {
                var go = new GameObject($"BlastLight{i}");
                go.transform.SetParent(transform, false);
                Light l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1f, 0.62f, 0.3f);
                l.range = 9f;
                l.intensity = 0f;
                l.shadows = LightShadows.None;
                l.enabled = false;
                _lights[i] = l;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = 0; i < _lights.Length; i++)
            {
                if (_lightTimers[i] <= 0f) continue;
                _lightTimers[i] -= dt;
                float k = Mathf.Clamp01(_lightTimers[i] / LightDuration);
                _lights[i].intensity = LightIntensity * k * k;
                if (_lightTimers[i] <= 0f) _lights[i].enabled = false;
            }
        }

        // ------------------------------------------------------------------ effects

        public void Tracer(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            float dist = d.magnitude;
            if (dist < 0.5f) return;

            Vector3 dir = d / dist;
            var p = new ParticleSystem.EmitParams
            {
                position = from + dir * 0.3f,
                velocity = dir * tracerSpeed,
                startSize = Random.Range(0.045f, 0.065f),
                startLifetime = Mathf.Max(0.01f, (dist - 0.3f) / tracerSpeed),
                startColor = new Color(1f, 0.85f, 0.45f),
            };
            _tracers.Emit(p, 1);
        }

        public void Shell(Vector3 position, Vector3 velocity)
        {
            var p = new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize3D = new Vector3(0.011f, 0.017f, 0.011f),
                startLifetime = 1.6f,
                startColor = new Color(1f, 0.78f, 0.3f),
                rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), 90f),
                angularVelocity3D = new Vector3(Random.Range(-900f, 900f), Random.Range(-300f, 300f), Random.Range(-900f, 900f)),
            };
            _shells.Emit(p, 1);
        }

        /// <summary>A bullet hit a robot: small metallic spark spray off the armour.</summary>
        public void EnemyHit(Vector3 point, Vector3 normal)
        {
            EmitFlash(point, Random.Range(0.45f, 0.65f), 0.06f, new Color(1f, 0.95f, 0.8f));
            for (int i = 0; i < 6; i++)
            {
                Vector3 v = (normal + Random.insideUnitSphere * 0.8f).normalized * Random.Range(4f, 10f);
                EmitSpark(point, v, Random.Range(0.08f, 0.2f), new Color(1f, 0.9f, 0.55f));
            }
        }

        /// <summary>A bullet hit the arena: dust puff and a couple of sparks.</summary>
        public void Impact(Vector3 point, Vector3 normal)
        {
            for (int i = 0; i < 2; i++)
            {
                _dust.Emit(new ParticleSystem.EmitParams
                {
                    position = point + normal * 0.05f,
                    velocity = (normal + Random.insideUnitSphere * 0.5f) * Random.Range(0.4f, 1.2f),
                    startSize = Random.Range(0.25f, 0.45f),
                    startLifetime = Random.Range(0.35f, 0.6f),
                    startColor = new Color(0.82f, 0.72f, 0.62f, 0.8f),
                }, 1);
            }
            for (int i = 0; i < 3; i++)
            {
                Vector3 v = (normal + Random.insideUnitSphere * 0.9f).normalized * Random.Range(3f, 7f);
                EmitSpark(point, v, Random.Range(0.08f, 0.18f), new Color(1f, 0.8f, 0.45f));
            }
        }

        /// <summary>Robot destroyed: flash, fireball, sparks, body-colored debris, smoke and confetti.</summary>
        /// <param name="cubeDebris">False when the caller throws its own model debris.</param>
        public void Explosion(Vector3 center, Color bodyColor, float scale = 1f, bool cubeDebris = true)
        {
            // Point-blank blasts: shrink the chunky bits so they don't blot out the whole view.
            float near = 1f;
            Camera cam = Camera.main;
            if (cam != null) near = Mathf.Lerp(0.35f, 1f, Mathf.InverseLerp(1.5f, 5f, Vector3.Distance(cam.transform.position, center)));

            EmitFlash(center, 3.4f * scale * Mathf.Lerp(0.6f, 1f, near), 0.11f, new Color(1f, 0.95f, 0.8f));

            for (int i = 0; i < 10; i++)
            {
                _fire.Emit(new ParticleSystem.EmitParams
                {
                    position = center + Random.insideUnitSphere * 0.45f * scale,
                    velocity = Random.insideUnitSphere * 2.6f * scale + Vector3.up * 1.2f,
                    startSize = Random.Range(0.9f, 1.7f) * scale,
                    startLifetime = Random.Range(0.25f, 0.5f),
                    startColor = Color.white,
                    rotation = Random.Range(0f, 360f),
                }, 1);
            }

            for (int i = 0; i < 20; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.9f + 0.1f;
                EmitSpark(center, dir * Random.Range(6f, 15f) * scale, Random.Range(0.25f, 0.6f), new Color(1f, 0.78f, 0.35f));
            }

            for (int i = 0; i < (cubeDebris ? 10 : 0); i++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y);
                bool dark = i % 3 == 2;
                _debris.Emit(new ParticleSystem.EmitParams
                {
                    position = center + Random.insideUnitSphere * 0.3f,
                    velocity = (dir * Random.Range(4f, 9f) + Vector3.up * Random.Range(3f, 6.5f)) * scale,
                    startSize = Random.Range(0.07f, 0.2f) * scale * near,
                    startLifetime = Random.Range(1.4f, 2.2f),
                    startColor = dark ? DarkPart : bodyColor,
                    rotation3D = Random.insideUnitSphere * 180f,
                    angularVelocity3D = Random.insideUnitSphere * 900f,
                }, 1);
            }

            for (int i = 0; i < 4; i++)
            {
                _smoke.Emit(new ParticleSystem.EmitParams
                {
                    position = center + Random.insideUnitSphere * 0.4f,
                    velocity = Random.insideUnitSphere * 0.8f + Vector3.up * 0.7f,
                    startSize = Random.Range(1.1f, 1.7f) * scale,
                    startLifetime = Random.Range(0.8f, 1.3f),
                    startColor = new Color(0.36f, 0.3f, 0.45f, 1f),
                    rotation = Random.Range(0f, 360f),
                }, 1);
            }

            EmitConfetti(center, 14, scale, near);
            FlashLight(center + Vector3.up * 0.4f);
        }

        /// <summary>Little festive "pop" where a robot appears.</summary>
        public void SpawnPuff(Vector3 feet)
        {
            for (int i = 0; i < 3; i++)
            {
                _smoke.Emit(new ParticleSystem.EmitParams
                {
                    position = feet + new Vector3(Random.Range(-0.4f, 0.4f), 0.3f, Random.Range(-0.4f, 0.4f)),
                    velocity = new Vector3(Random.Range(-1f, 1f), Random.Range(0.4f, 1.2f), Random.Range(-1f, 1f)),
                    startSize = Random.Range(0.8f, 1.2f),
                    startLifetime = Random.Range(0.5f, 0.8f),
                    startColor = new Color(0.75f, 0.6f, 1f, 1f),
                    rotation = Random.Range(0f, 360f),
                }, 1);
            }
            for (int i = 0; i < 6; i++)
            {
                Color c = FestivalPalette[Random.Range(0, FestivalPalette.Length)];
                Vector3 v = new Vector3(Random.Range(-2f, 2f), Random.Range(3f, 6f), Random.Range(-2f, 2f));
                EmitSpark(feet + Vector3.up * 0.2f, v, Random.Range(0.3f, 0.5f), c);
            }
        }

        // ------------------------------------------------------------------ helpers

        void EmitFlash(Vector3 position, float size, float lifetime, Color color)
        {
            _flash.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                startSize = size,
                startLifetime = lifetime,
                startColor = color,
                rotation = Random.Range(0f, 360f),
            }, 1);
        }

        void EmitSpark(Vector3 position, Vector3 velocity, float lifetime, Color color)
        {
            _sparks.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize = Random.Range(0.035f, 0.07f),
                startLifetime = lifetime,
                startColor = color,
            }, 1);
        }

        void EmitConfetti(Vector3 center, int count, float scale, float sizeScale = 1f)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y);
                _confetti.Emit(new ParticleSystem.EmitParams
                {
                    position = center + Random.insideUnitSphere * 0.3f,
                    velocity = (dir * Random.Range(2.5f, 6f) + Vector3.up * Random.Range(3f, 6f)) * scale,
                    startSize = Random.Range(0.08f, 0.14f) * sizeScale,
                    startLifetime = Random.Range(1.8f, 2.8f),
                    startColor = FestivalPalette[Random.Range(0, FestivalPalette.Length)],
                    rotation3D = Random.insideUnitSphere * 180f,
                    angularVelocity3D = Random.insideUnitSphere * 720f,
                }, 1);
            }
        }

        void FlashLight(Vector3 position)
        {
            if (_lights.Length == 0) return;
            int i = _nextLight;
            _nextLight = (_nextLight + 1) % _lights.Length;
            _lights[i].transform.position = position;
            _lights[i].enabled = true;
            _lights[i].intensity = LightIntensity;
            _lightTimers[i] = LightDuration;
        }

        ParticleSystem Create(string name, Material material, int maxParticles, ParticleSystemRenderMode mode,
            float gravity = 0f, Mesh mesh = null, bool rotation3D = false, bool size3D = false)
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
            main.startSize3D = size3D;
            main.startSpeed = 0f;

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
