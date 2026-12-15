using UnityEngine;

namespace BuppaFes.Feedback
{
    /// <summary>
    /// Effects for the crate weapons: rocket trails and blasts, firework bursts, the shotgun's
    /// blast cone, laser sparks, ejected shells and vent puffs, and the crate pickup burst.
    /// Same approach as <see cref="FxSystem"/>: a few shared world-space particle systems fed with
    /// <see cref="ParticleSystem.Emit(ParticleSystem.EmitParams,int)"/>, so nothing is instantiated and
    /// nothing allocates however many rockets are in the air. Kept apart from FxSystem so the
    /// robot explosions and the weapon effects can be tuned independently.
    /// </summary>
    public sealed class WeaponFx : MonoBehaviour
    {
        [Header("Materials")]
        [Tooltip("Additive, soft round texture.")]
        [SerializeField] Material additive;
        [Tooltip("Alpha-blended, soft round texture.")]
        [SerializeField] Material alphaBlended;
        [Tooltip("Additive ring texture (shockwaves).")]
        [SerializeField] Material ring;
        [Tooltip("Additive four-point star (firework glitter).")]
        [SerializeField] Material glitter;
        [Tooltip("Lit, vertex-colored, opaque (shells, ash).")]
        [SerializeField] Material litOpaque;

        [Header("Meshes")]
        [SerializeField] Mesh shellMesh;
        [SerializeField] Mesh flatQuad;

        [Header("Lights")]
        [SerializeField] int blastLights = 4;
        [SerializeField] float groundHeight;

        ParticleSystem _smoke;
        ParticleSystem _fire;
        ParticleSystem _stars;
        ParticleSystem _glitter;
        ParticleSystem _rings;
        ParticleSystem _groundRings;
        ParticleSystem _shells;
        ParticleSystem _flash;

        Transform _camera;

        Light[] _lights;
        float[] _lightTimers;
        float[] _lightDurations;
        float[] _lightPeaks;
        int _nextLight;

        static readonly Color SmokeColor = new Color(0.42f, 0.36f, 0.5f, 1f);
        static readonly Color SteamColor = new Color(0.85f, 0.8f, 1f, 0.7f);

        void Awake()
        {
            Transform ground = new GameObject("WeaponFxGround").transform;
            ground.SetParent(transform, false);
            ground.position = new Vector3(0f, groundHeight, 0f);

            _smoke = Create("WSmoke", alphaBlended, 2500, ParticleSystemRenderMode.Billboard, gravity: -0.04f);
            SizeCurve(_smoke, new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(1f, 1.5f)));
            Gradient(_smoke,
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.6f, 0.1f), new GradientAlphaKey(0f, 1f) });
            Rotation(_smoke);

            _fire = Create("WFire", additive, 2000, ParticleSystemRenderMode.Billboard, gravity: -0.1f);
            SizeCurve(_fire, new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(0.15f, 1f), new Keyframe(1f, 0.1f)));
            Gradient(_fire,
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.85f, 0.4f), 0.2f),
                        new GradientColorKey(new Color(1f, 0.45f, 0.12f), 0.6f), new GradientColorKey(new Color(0.55f, 0.1f, 0.25f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.5f), new GradientAlphaKey(0f, 1f) });
            Rotation(_fire);

            _stars = Create("WStars", additive, 6000, ParticleSystemRenderMode.Stretch, gravity: 0.45f);
            SetStretch(_stars, 1.6f, 0.05f);
            Drag(_stars, 2.2f);
            Gradient(_stars,
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.55f), new GradientAlphaKey(0f, 1f) });
            SizeCurve(_stars, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.7f, 0.85f), new Keyframe(1f, 0.2f)));

            _glitter = Create("WGlitter", glitter, 3000, ParticleSystemRenderMode.Billboard, gravity: 0.12f);
            Drag(_glitter, 1.2f);
            SizeCurve(_glitter, new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(0.1f, 1f), new Keyframe(1f, 0f)));
            Rotation(_glitter);

            _rings = Create("WRings", ring, 96, ParticleSystemRenderMode.Billboard);
            SizeCurve(_rings, new AnimationCurve(new Keyframe(0f, 0.15f, 0f, 3f), new Keyframe(1f, 1f)));
            Gradient(_rings,
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) });

            _groundRings = Create("WGroundRings", ring, 64, ParticleSystemRenderMode.Mesh, mesh: flatQuad, rotation3D: true);
            SizeCurve(_groundRings, new AnimationCurve(new Keyframe(0f, 0.1f, 0f, 3f), new Keyframe(1f, 1f)));
            Gradient(_groundRings,
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.45f), new GradientAlphaKey(0f, 1f) });

            _shells = Create("WShells", litOpaque, 300, ParticleSystemRenderMode.Mesh, gravity: 2.6f, mesh: shellMesh, rotation3D: true, size3D: true);
            Collide(_shells, ground, 0.4f, 0.35f, 0.15f);
            SizeCurve(_shells, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.85f, 1f), new Keyframe(1f, 0f)));

            _flash = Create("WFlash", additive, 128, ParticleSystemRenderMode.Billboard);
            SizeCurve(_flash, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 1.4f)));
            FadeOut(_flash, 0.15f);

            _lights = new Light[blastLights];
            _lightTimers = new float[blastLights];
            _lightDurations = new float[blastLights];
            _lightPeaks = new float[blastLights];
            for (int i = 0; i < blastLights; i++)
            {
                var go = new GameObject($"WeaponLight{i}");
                go.transform.SetParent(transform, false);
                Light l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = 14f;
                l.intensity = 0f;
                l.shadows = LightShadows.None;
                l.enabled = false;
                _lights[i] = l;
            }
        }

        void Update()
        {
            if (_camera == null && Camera.main != null) _camera = Camera.main.transform;
            float dt = Time.deltaTime;
            for (int i = 0; i < _lights.Length; i++)
            {
                if (_lightTimers[i] <= 0f) continue;
                _lightTimers[i] -= dt;
                float k = Mathf.Clamp01(_lightTimers[i] / _lightDurations[i]);
                _lights[i].intensity = _lightPeaks[i] * k * k;
                if (_lightTimers[i] <= 0f) _lights[i].enabled = false;
            }
        }

        // ------------------------------------------------------------------ rocket

        /// <summary>Exhaust flame and smoke left behind a flying rocket. Call once per frame with the
        /// segment it covered, so the trail is continuous at any speed.</summary>
        public void RocketTrail(Vector3 from, Vector3 to, Vector3 forward)
        {
            float len = Vector3.Distance(from, to);
            int puffs = Mathf.Clamp(Mathf.CeilToInt(len / 0.3f), 1, 12);
            for (int i = 0; i < puffs; i++)
            {
                Vector3 p = Vector3.Lerp(from, to, (i + Random.value) / puffs);
                _smoke.Emit(new ParticleSystem.EmitParams
                {
                    position = p + Random.insideUnitSphere * 0.06f,
                    velocity = Random.insideUnitSphere * 0.35f + Vector3.up * 0.25f,
                    startSize = Random.Range(0.45f, 0.75f) * Near(p),
                    startLifetime = Random.Range(0.55f, 0.9f),
                    startColor = new Color(0.75f, 0.68f, 0.78f, 1f),
                    rotation = Random.Range(0f, 360f),
                }, 1);
            }
            _fire.Emit(new ParticleSystem.EmitParams
            {
                position = to - forward * 0.35f,
                velocity = -forward * 4f + Random.insideUnitSphere,
                startSize = Random.Range(0.45f, 0.65f) * Near(to),
                startLifetime = 0.08f,
                startColor = Color.white,
                rotation = Random.Range(0f, 360f),
            }, 1);
            if (Random.value < 0.6f)
                EmitStar(to - forward * 0.3f, -forward * Random.Range(3f, 7f) + Random.insideUnitSphere * 3f,
                    Random.Range(0.15f, 0.3f), new Color(1f, 0.75f, 0.35f), 0.05f);
        }

        /// <summary>The rocket's big blast: a fireball, two shockwaves (air and ground), a dust ring,
        /// a spark dome and a hot light pop.</summary>
        public void RocketBlast(Vector3 center, float radius)
        {
            Vector3 ground = new Vector3(center.x, groundHeight + 0.05f, center.z);
            EmitFlash(center, radius * 1.9f, 0.16f, new Color(1f, 0.92f, 0.75f));
            EmitFlash(center, radius * 1.1f, 0.3f, new Color(1f, 0.55f, 0.2f));

            _rings.Emit(new ParticleSystem.EmitParams
            {
                position = center, startSize = radius * 2.8f, startLifetime = 0.32f, startColor = new Color(1f, 0.8f, 0.55f, 1f),
            }, 1);
            _groundRings.Emit(new ParticleSystem.EmitParams
            {
                position = ground, startSize = radius * 3.2f, startLifetime = 0.45f, startColor = new Color(1f, 0.6f, 0.3f, 1f),
                rotation3D = new Vector3(90f, Random.Range(0f, 360f), 0f),
            }, 1);

            for (int i = 0; i < 26; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.8f;
                _fire.Emit(new ParticleSystem.EmitParams
                {
                    position = center + dir * Random.Range(0f, radius * 0.35f),
                    velocity = dir * Random.Range(3f, 9f) + Vector3.up * 2.2f,
                    startSize = Random.Range(1.6f, 2.8f),
                    startLifetime = Random.Range(0.35f, 0.7f),
                    startColor = Color.white,
                    rotation = Random.Range(0f, 360f),
                }, 1);
            }

            for (int i = 0; i < 18; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.6f + 0.15f;
                _smoke.Emit(new ParticleSystem.EmitParams
                {
                    position = center + dir * Random.Range(0.3f, radius * 0.4f),
                    velocity = dir * Random.Range(1.5f, 3.5f) + Vector3.up * 1.2f,
                    startSize = Random.Range(2f, 3.4f),
                    startLifetime = Random.Range(1.2f, 2f),
                    startColor = SmokeColor,
                    rotation = Random.Range(0f, 360f),
                }, 1);
            }

            // Dust skirt racing outward along the ground.
            for (int i = 0; i < 24; i++)
            {
                float a = i / 24f * Mathf.PI * 2f + Random.Range(-0.1f, 0.1f);
                Vector3 flat = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                _smoke.Emit(new ParticleSystem.EmitParams
                {
                    position = ground + flat * radius * 0.25f + Vector3.up * 0.3f,
                    velocity = flat * Random.Range(9f, 14f) + Vector3.up * 0.6f,
                    startSize = Random.Range(1.3f, 2f),
                    startLifetime = Random.Range(0.6f, 0.9f),
                    startColor = new Color(0.8f, 0.68f, 0.6f, 1f),
                    rotation = Random.Range(0f, 360f),
                }, 1);
            }

            for (int i = 0; i < 70; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.9f + 0.1f;
                EmitStar(center, dir * Random.Range(10f, 26f), Random.Range(0.35f, 0.8f),
                    i % 4 == 0 ? new Color(1f, 0.95f, 0.75f) : new Color(1f, 0.68f, 0.3f), Random.Range(0.05f, 0.09f));
            }

            FlashLight(center + Vector3.up * 0.8f, new Color(1f, 0.6f, 0.3f), 30f, 0.45f, radius * 3.2f);
        }

        /// <summary>Hot gas out of the launcher's exhaust port.</summary>
        public void Backblast(Vector3 port, Vector3 outward, Vector3 back)
        {
            for (int i = 0; i < 8; i++)
            {
                Vector3 v = (outward * 0.6f + back + Random.insideUnitSphere * 0.4f).normalized * Random.Range(1.5f, 4f);
                _smoke.Emit(new ParticleSystem.EmitParams
                {
                    position = port,
                    velocity = v,
                    startSize = Random.Range(0.25f, 0.5f),
                    startLifetime = Random.Range(0.4f, 0.75f),
                    startColor = new Color(0.8f, 0.75f, 0.82f, 1f),
                    rotation = Random.Range(0f, 360f),
                }, 1);
            }
            for (int i = 0; i < 3; i++)
            {
                _fire.Emit(new ParticleSystem.EmitParams
                {
                    position = port,
                    velocity = (back + outward * 0.4f) * Random.Range(2f, 4f),
                    startSize = Random.Range(0.12f, 0.22f),
                    startLifetime = 0.1f,
                    startColor = Color.white,
                    rotation = Random.Range(0f, 360f),
                }, 1);
            }
        }

        // ------------------------------------------------------------------ fireworks

        /// <summary>Glittering trail behind a firework shell.</summary>
        public void ShellTrail(Vector3 from, Vector3 to, Color color)
        {
            float len = Vector3.Distance(from, to);
            int n = Mathf.Clamp(Mathf.CeilToInt(len / 0.35f), 1, 10);
            for (int i = 0; i < n; i++)
            {
                Vector3 p = Vector3.Lerp(from, to, (i + Random.value) / n);
                EmitGlitter(p + Random.insideUnitSphere * 0.08f, Random.insideUnitSphere * 0.6f + Vector3.down * 0.4f,
                    Random.Range(0.25f, 0.5f), Random.value < 0.5f ? color : new Color(1f, 0.9f, 0.6f), Random.Range(0.12f, 0.22f));
            }
            _fire.Emit(new ParticleSystem.EmitParams
            {
                position = to,
                velocity = Vector3.zero,
                startSize = 0.55f * Near(to),
                startLifetime = 0.06f,
                startColor = color,
                rotation = Random.Range(0f, 360f),
            }, 1);
        }

        /// <summary>A chrysanthemum: a sphere of colored stars that droop and fade, a ring, glitter and a light pop.</summary>
        public void HanabiBurst(Vector3 center, Color a, Color b, float radius)
        {
            EmitFlash(center, radius * 1.6f, 0.14f, Color.Lerp(a, Color.white, 0.6f));
            _rings.Emit(new ParticleSystem.EmitParams
            {
                position = center, startSize = radius * 2.6f, startLifetime = 0.35f, startColor = Color.Lerp(a, Color.white, 0.3f),
            }, 1);

            // Evenly spread shell of stars (golden-angle spiral), two colors in bands.
            const int stars = 110;
            float speed = radius * 3.2f;
            for (int i = 0; i < stars; i++)
            {
                float y = 1f - (i + 0.5f) / stars * 2f;
                float r = Mathf.Sqrt(1f - y * y);
                float phi = i * 2.39996f;
                Vector3 dir = new Vector3(Mathf.Cos(phi) * r, y, Mathf.Sin(phi) * r);
                Color c = (i / 11) % 2 == 0 ? a : b;
                EmitStar(center, dir * speed * Random.Range(0.9f, 1.1f), Random.Range(0.75f, 1.1f), c, Random.Range(0.07f, 0.11f));
            }
            for (int i = 0; i < 40; i++)
            {
                EmitGlitter(center + Random.insideUnitSphere * radius * 0.6f, Random.insideUnitSphere * 3f,
                    Random.Range(0.5f, 1.1f), Color.Lerp(b, Color.white, 0.5f), Random.Range(0.18f, 0.32f));
            }
            FlashLight(center, Color.Lerp(a, Color.white, 0.25f), 22f, 0.5f, radius * 3.5f);
        }

        public void StarTrail(Vector3 position, Color color)
        {
            EmitGlitter(position, Random.insideUnitSphere * 0.3f, Random.Range(0.18f, 0.32f), color, Random.Range(0.12f, 0.2f));
        }

        /// <summary>Secondary crackle where a firework star pops.</summary>
        public void StarPop(Vector3 center, Color color, float radius)
        {
            EmitFlash(center, radius * 1.4f, 0.1f, Color.Lerp(color, Color.white, 0.5f));
            for (int i = 0; i < 16; i++)
            {
                EmitStar(center, Random.onUnitSphere * Random.Range(4f, 8f) * radius * 0.5f, Random.Range(0.25f, 0.45f), color, 0.06f);
            }
            for (int i = 0; i < 8; i++)
            {
                EmitGlitter(center + Random.insideUnitSphere * radius * 0.4f, Random.insideUnitSphere * 1.5f,
                    Random.Range(0.3f, 0.6f), Color.white, Random.Range(0.15f, 0.26f));
            }
        }

        /// <summary>Sparks spitting from the bamboo cannon's mouth and embers from its side port.</summary>
        public void HanabiMuzzle(Vector3 muzzle, Vector3 forward, Color color)
        {
            for (int i = 0; i < 18; i++)
            {
                Vector3 v = (forward + Random.insideUnitSphere * 0.45f).normalized * Random.Range(4f, 11f);
                EmitStar(muzzle, v, Random.Range(0.12f, 0.3f), i % 2 == 0 ? color : new Color(1f, 0.85f, 0.4f), 0.035f);
            }
            _smoke.Emit(new ParticleSystem.EmitParams
            {
                position = muzzle + forward * 0.15f,
                velocity = forward * 1.2f + Vector3.up * 0.4f,
                startSize = 0.5f * Near(muzzle),
                startLifetime = 0.6f,
                startColor = new Color(0.85f, 0.8f, 0.85f, 1f),
                rotation = Random.Range(0f, 360f),
            }, 1);
        }

        public void Embers(Vector3 port, Vector3 outward)
        {
            for (int i = 0; i < 5; i++)
            {
                Vector3 v = (outward + Vector3.up * 0.5f + Random.insideUnitSphere * 0.5f) * Random.Range(1f, 2.6f);
                EmitStar(port, v, Random.Range(0.25f, 0.5f), new Color(1f, 0.55f, 0.2f), 0.03f);
            }
            _smoke.Emit(new ParticleSystem.EmitParams
            {
                position = port,
                velocity = outward * 0.6f + Vector3.up * 0.5f,
                startSize = 0.18f,
                startLifetime = 0.5f,
                startColor = new Color(0.5f, 0.45f, 0.5f, 1f),
                rotation = Random.Range(0f, 360f),
            }, 1);
        }

        // ------------------------------------------------------------------ shotgun

        /// <summary>The cone of fire, sparks and smoke the shotgun spits out.</summary>
        public void ShotgunBlast(Vector3 muzzle, Vector3 forward)
        {
            for (int i = 0; i < 6; i++)
            {
                Vector3 v = (forward + Random.insideUnitSphere * 0.25f).normalized * Random.Range(5f, 14f);
                Vector3 at = muzzle + forward * 0.25f;
                _fire.Emit(new ParticleSystem.EmitParams
                {
                    position = at,
                    velocity = v,
                    startSize = Random.Range(0.35f, 0.7f) * Near(at),
                    startLifetime = Random.Range(0.06f, 0.12f),
                    startColor = Color.white,
                    rotation = Random.Range(0f, 360f),
                }, 1);
            }
            for (int i = 0; i < 26; i++)
            {
                Vector3 v = (forward + Random.insideUnitSphere * 0.3f).normalized * Random.Range(14f, 34f);
                EmitStar(muzzle, v, Random.Range(0.12f, 0.28f), new Color(1f, 0.8f, 0.4f), 0.04f);
            }
            for (int i = 0; i < 4; i++)
            {
                Vector3 at = muzzle + forward * Random.Range(0.3f, 0.9f);
                _smoke.Emit(new ParticleSystem.EmitParams
                {
                    position = at,
                    velocity = forward * Random.Range(1.5f, 3f) + Random.insideUnitSphere * 0.5f,
                    startSize = Random.Range(0.4f, 0.8f) * Near(at),
                    startLifetime = Random.Range(0.5f, 0.9f),
                    startColor = new Color(0.85f, 0.8f, 0.85f, 1f),
                    rotation = Random.Range(0f, 360f),
                }, 1);
            }
        }

        /// <summary>Pellet impact puff where the blast meets the arena.</summary>
        public void PelletImpact(Vector3 point, Vector3 normal)
        {
            for (int i = 0; i < 2; i++)
                EmitStar(point, (normal + Random.insideUnitSphere).normalized * Random.Range(2f, 6f), Random.Range(0.1f, 0.2f), new Color(1f, 0.8f, 0.45f), 0.03f);
        }

        // ------------------------------------------------------------------ laser

        public void LaserImpact(Vector3 point, Vector3 normal, Color color)
        {
            for (int i = 0; i < 3; i++)
            {
                Vector3 v = (normal + Random.insideUnitSphere * 0.9f).normalized * Random.Range(4f, 12f);
                EmitStar(point, v, Random.Range(0.12f, 0.3f), i == 0 ? Color.white : color, 0.04f);
            }
            if (Random.value < 0.35f)
            {
                _smoke.Emit(new ParticleSystem.EmitParams
                {
                    position = point,
                    velocity = normal * 0.8f + Vector3.up * 0.6f,
                    startSize = Random.Range(0.3f, 0.5f),
                    startLifetime = Random.Range(0.4f, 0.7f),
                    startColor = new Color(0.6f, 0.5f, 0.7f, 1f),
                    rotation = Random.Range(0f, 360f),
                }, 1);
            }
        }

        public void LaserMuzzle(Vector3 muzzle, Vector3 forward, Color color)
        {
            EmitGlitter(muzzle, forward * 0.5f + Random.insideUnitSphere * 0.4f, 0.12f, color, Random.Range(0.12f, 0.2f));
        }

        /// <summary>Heat shimmer and pink sparks out of the laser's vent.</summary>
        public void Steam(Vector3 port, Vector3 outward, Color sparkColor)
        {
            _smoke.Emit(new ParticleSystem.EmitParams
            {
                position = port,
                velocity = outward * Random.Range(0.8f, 1.6f) + Vector3.up * 0.6f,
                startSize = Random.Range(0.12f, 0.22f),
                startLifetime = Random.Range(0.35f, 0.6f),
                startColor = SteamColor,
                rotation = Random.Range(0f, 360f),
            }, 1);
            EmitStar(port, (outward + Random.insideUnitSphere * 0.4f) * Random.Range(1.5f, 3f), Random.Range(0.1f, 0.2f), sparkColor, 0.025f);
        }

        // ------------------------------------------------------------------ shells

        public void Shell(Vector3 position, Vector3 velocity, Color color, Vector3 size)
        {
            _shells.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize3D = size,
                startLifetime = 1.8f,
                startColor = color,
                rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), 90f),
                angularVelocity3D = new Vector3(Random.Range(-720f, 720f), Random.Range(-240f, 240f), Random.Range(-720f, 720f)),
            }, 1);
        }

        // ------------------------------------------------------------------ crates

        public void PickupBurst(Vector3 position)
        {
            EmitFlash(position, 3.5f, 0.18f, new Color(1f, 0.9f, 0.6f));
            _rings.Emit(new ParticleSystem.EmitParams
            {
                position = position, startSize = 5f, startLifetime = 0.35f, startColor = new Color(1f, 0.85f, 0.4f, 1f),
            }, 1);
            for (int i = 0; i < 40; i++)
            {
                Color c = FxSystem.FestivalPalette[i % FxSystem.FestivalPalette.Length];
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) + 0.3f;
                EmitStar(position, dir.normalized * Random.Range(5f, 11f), Random.Range(0.4f, 0.8f), c, 0.06f);
            }
            for (int i = 0; i < 18; i++)
            {
                EmitGlitter(position + Random.insideUnitSphere * 0.8f, Random.insideUnitSphere * 2f + Vector3.up * 2f,
                    Random.Range(0.5f, 0.9f), Color.white, Random.Range(0.2f, 0.35f));
            }
        }

        public void CrateSparkle(Vector3 position, Color color)
        {
            EmitGlitter(position + Random.insideUnitSphere * 0.5f, Vector3.up * Random.Range(0.5f, 1.5f),
                Random.Range(0.4f, 0.8f), color, Random.Range(0.12f, 0.22f));
        }

        public void CrateLand(Vector3 position)
        {
            for (int i = 0; i < 6; i++)
            {
                float a = i / 6f * Mathf.PI * 2f;
                _smoke.Emit(new ParticleSystem.EmitParams
                {
                    position = position + Vector3.up * 0.15f,
                    velocity = new Vector3(Mathf.Cos(a), 0.15f, Mathf.Sin(a)) * Random.Range(1.5f, 2.5f),
                    startSize = Random.Range(0.4f, 0.6f),
                    startLifetime = Random.Range(0.4f, 0.6f),
                    startColor = new Color(0.82f, 0.72f, 0.62f, 0.8f),
                    rotation = Random.Range(0f, 360f),
                }, 1);
            }
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>0.15 right at the lens .. 1 from 4 m away: big glows that start at the muzzle
        /// would otherwise blot out the screen for their first frames.</summary>
        float Near(Vector3 p)
        {
            if (_camera == null) return 1f;
            return Mathf.Lerp(0.15f, 1f, Mathf.InverseLerp(0.4f, 4f, Vector3.Distance(_camera.position, p)));
        }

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

        void EmitStar(Vector3 position, Vector3 velocity, float lifetime, Color color, float size)
        {
            _stars.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize = size,
                startLifetime = lifetime,
                startColor = color,
            }, 1);
        }

        void EmitGlitter(Vector3 position, Vector3 velocity, float lifetime, Color color, float size)
        {
            _glitter.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize = size,
                startLifetime = lifetime,
                startColor = color,
                rotation = Random.Range(0f, 360f),
            }, 1);
        }

        void FlashLight(Vector3 position, Color color, float intensity, float duration, float range)
        {
            if (_lights.Length == 0) return;
            int i = _nextLight;
            _nextLight = (_nextLight + 1) % _lights.Length;
            Light l = _lights[i];
            l.transform.position = position;
            l.color = color;
            l.range = range;
            l.enabled = true;
            l.intensity = intensity;
            _lightTimers[i] = duration;
            _lightDurations[i] = duration;
            _lightPeaks[i] = intensity;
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
