using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BuppaFes.Arena;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BuppaFes.Editor
{
    /// <summary>
    /// The M2 night-festival arena of the generated scene: the production art from
    /// Art/Arena (SM_Arena_Full.fbx + SM_Arena_Collision.fbx), its URP materials, the night lighting
    /// (moon, ambient, fog), the plaza's light pools, the distant fireworks and the marker data for
    /// the waves (<see cref="ArenaLayout"/>). Called by <see cref="SceneBuilder.Build"/>.
    ///
    /// Lighting is built for WebGL: one real-time light (the moon). The glow of stalls, lanterns and
    /// gates is their emission + bloom; the warm light they throw on the floor is a top-down light map
    /// computed here from the arena's own emissive triangles and drawn as one multiplicative quad.
    /// </summary>
    public static class ArenaSceneBuilder
    {
        const string ArtDir = AssetFactory.Root + "/Art/Arena";
        const string FullModelPath = ArtDir + "/Models/SM_Arena_Full.fbx";
        const string CollisionModelPath = ArtDir + "/Models/SM_Arena_Collision.fbx";
        const string PalettePath = ArtDir + "/Textures/T_Arena_Palette.png";
        const string EmissionPath = ArtDir + "/Textures/T_Arena_Palette_Emission.png";
        const string MaterialsDir = AssetFactory.MaterialsDir + "/Arena";
        const string GlowMapPath = AssetFactory.TexturesDir + "/T_ArenaGroundGlow.png";

        const int IgnoreRaycastLayer = 2;
        const float PlazaRadius = 28f;
        const float BoundaryRadius = 33.2f;
        /// <summary>The boundary ring in the FBX is 6 m tall; stretched so no jump can clear it.</summary>
        const float BoundaryHeightScale = 5f;

        /// <summary>Haze colour of the horizon (the sky gradient's lower band, darkened).</summary>
        public static readonly Color NightFog = new Color(0.17f, 0.12f, 0.3f);

        // Light map of the plaza floor: a square of GlowExtent x GlowExtent metres around the centre.
        const float GlowExtent = 80f;
        const int GlowSize = 512;
        /// <summary>The lantern canopy over the plaza is the only light that reaches its middle: weigh
        /// it up so the whole floor reads warm, as under the real strings of lanterns.</summary>
        const float CanopyGain = 2.5f;
        static readonly Vector3 WarmLight = new Vector3(1f, 0.68f, 0.36f);
        const float LightWarmth = 0.75f;

        struct ArenaMaterials
        {
            public Material Palette, Emissive, Sky, GroundGlow, Fireworks;
        }

        public static ArenaLayout Build(AssetFactory.Palette p)
        {
            AssetFactory.EnsureFolder(MaterialsDir);
            ConfigureTextures();
            ArenaMaterials mats = BuildMaterials(p);
            ConfigureModels(mats);

            GameObject arena = InstantiateArena();
            ArenaLayout layout = ReadMarkers(arena);
            BuildCollision(arena.transform);
            BuildLighting(arena);
            BuildGroundGlow(arena, mats.GroundGlow);
            BuildFireworks(arena.transform, mats.Fireworks);
            return layout;
        }

        // ------------------------------------------------------------------ import

        static void ConfigureTextures()
        {
            foreach (string path in new[] { PalettePath, EmissionPath })
            {
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) throw new InvalidOperationException($"Missing arena texture {path}");
                // 16 px colour cells: no compression (it would bleed cells together), no mips (every
                // face samples one flat cell, so nothing shimmers), bilinear for the sky gradient rows.
                if (ti.sRGBTexture && ti.textureCompression == TextureImporterCompression.Uncompressed && !ti.mipmapEnabled
                    && ti.filterMode == FilterMode.Bilinear && ti.wrapMode == TextureWrapMode.Clamp) continue;
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.mipmapEnabled = false;
                ti.filterMode = FilterMode.Bilinear;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.SaveAndReimport();
            }
        }

        static void ConfigureModels(ArenaMaterials mats)
        {
            var full = (ModelImporter)AssetImporter.GetAtPath(FullModelPath);
            bool dirty = SetCommon(full, readable: false);
            dirty |= Remap(full, "M_Arena_Palette", mats.Palette);
            dirty |= Remap(full, "M_Arena_Emissive", mats.Emissive);
            dirty |= Remap(full, "M_Arena_Sky", mats.Sky);
            if (dirty) full.SaveAndReimport();

            var col = (ModelImporter)AssetImporter.GetAtPath(CollisionModelPath);
            dirty = SetCommon(col, readable: true); // MeshCollider cooking in the player
            if (col.materialImportMode != ModelImporterMaterialImportMode.None)
            {
                col.materialImportMode = ModelImporterMaterialImportMode.None;
                dirty = true;
            }
            if (dirty) col.SaveAndReimport();
        }

        /// <summary>Static scenery: no cameras, lights or animation; normals as authored (flat).</summary>
        static bool SetCommon(ModelImporter mi, bool readable)
        {
            bool dirty = false;
            if (mi.importCameras) { mi.importCameras = false; dirty = true; }
            if (mi.importLights) { mi.importLights = false; dirty = true; }
            if (mi.importAnimation) { mi.importAnimation = false; dirty = true; }
            if (mi.animationType != ModelImporterAnimationType.None) { mi.animationType = ModelImporterAnimationType.None; dirty = true; }
            if (mi.isReadable != readable) { mi.isReadable = readable; dirty = true; }
            if (mi.importNormals != ModelImporterNormals.Import) { mi.importNormals = ModelImporterNormals.Import; dirty = true; }
            if (mi.addCollider) { mi.addCollider = false; dirty = true; }
            if (!Mathf.Approximately(mi.globalScale, 1f)) { mi.globalScale = 1f; dirty = true; }
            return dirty;
        }

        static bool Remap(ModelImporter mi, string sourceName, Material target)
        {
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), sourceName);
            mi.GetExternalObjectMap().TryGetValue(id, out Object current);
            if (current == target) return false;
            mi.AddRemap(id, target);
            return true;
        }

        // ------------------------------------------------------------------ materials

        static ArenaMaterials BuildMaterials(AssetFactory.Palette p)
        {
            var palette = AssetDatabase.LoadAssetAtPath<Texture2D>(PalettePath);
            var emission = AssetDatabase.LoadAssetAtPath<Texture2D>(EmissionPath);

            var m = new ArenaMaterials();

            m.Palette = LoadOrCreate("M_Arena_Palette", "Universal Render Pipeline/Lit");
            m.Palette.SetTexture("_BaseMap", palette);
            m.Palette.SetColor("_BaseColor", Color.white);
            m.Palette.SetFloat("_Smoothness", 0.1f);
            m.Palette.SetFloat("_Metallic", 0f);
            m.Palette.SetFloat("_EnvironmentReflections", 0f);
            m.Palette.DisableKeyword("_EMISSION");
            m.Palette.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            m.Palette.SetColor("_EmissionColor", Color.black);
            m.Palette.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            m.Palette = Persist(m.Palette);

            // The glowing parts: palette colour as both albedo and emission, HDR for bloom.
            m.Emissive = LoadOrCreate("M_Arena_Emissive", "Universal Render Pipeline/Lit");
            m.Emissive.SetTexture("_BaseMap", palette);
            m.Emissive.SetColor("_BaseColor", Color.white);
            m.Emissive.SetFloat("_Smoothness", 0.1f);
            m.Emissive.SetFloat("_Metallic", 0f);
            m.Emissive.SetFloat("_EnvironmentReflections", 0f);
            m.Emissive.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            m.Emissive.SetTexture("_EmissionMap", emission);
            m.Emissive.SetColor("_EmissionColor", Color.white * 2.4f);
            m.Emissive.EnableKeyword("_EMISSION");
            m.Emissive.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; // (None makes URP drop _EMISSION on validation)
            m.Emissive = Persist(m.Emissive);

            m.Sky = LoadOrCreate("M_Arena_Sky", "BuppaFes/ArenaSky");
            m.Sky.SetTexture("_BaseMap", palette);
            m.Sky.SetFloat("_Exposure", 1f);
            m.Sky.SetFloat("_GlowThreshold", 0.62f);
            m.Sky.SetFloat("_Glow", 3f);
            m.Sky.SetColor("_FogBase", NightFog);
            m.Sky.SetFloat("_FlashGain", 1.1f);
            m.Sky = Persist(m.Sky);

            m.GroundGlow = LoadOrCreate("M_Arena_GroundGlow", "BuppaFes/GroundGlow");
            m.GroundGlow.SetFloat("_Intensity", 2.5f);
            m.GroundGlow = Persist(m.GroundGlow);

            m.Fireworks = LoadOrCreate("M_Arena_SkyFireworks", "BuppaFes/ParticleAdditive");
            m.Fireworks.SetTexture("_BaseMap", p.SoftDot);
            m.Fireworks.SetColor("_Color", Color.white);
            m.Fireworks.SetFloat("_Intensity", 3f);
            m.Fireworks = Persist(m.Fireworks);
            return m;
        }

        static Material LoadOrCreate(string name, string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException($"Shader not found: {shaderName}");
            Material m = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/{name}.mat");
            if (m == null) return new Material(shader) { name = name };
            if (m.shader != shader) m.shader = shader;
            return m;
        }

        /// <summary>Create only after every property and keyword is set (see AssetFactory.Persist:
        /// URP's material postprocessor would otherwise drop _EMISSION).</summary>
        static Material Persist(Material m)
        {
            string path = $"{MaterialsDir}/{m.name}.mat";
            bool emission = m.IsKeywordEnabled("_EMISSION");
            if (!AssetDatabase.Contains(m))
            {
                AssetDatabase.CreateAsset(m, path);
                m = AssetDatabase.LoadAssetAtPath<Material>(path);
            }
            // The import of a new material can still reset the keyword from defaults: set it again.
            if (emission) m.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssetIfDirty(m);
            if (emission && !m.IsKeywordEnabled("_EMISSION")) throw new InvalidOperationException($"{path} lost _EMISSION");
            return m;
        }

        // ------------------------------------------------------------------ scenery

        static GameObject InstantiateArena()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FullModelPath);
            if (model == null) throw new InvalidOperationException($"Missing {FullModelPath}");
            var arena = (GameObject)PrefabUtility.InstantiatePrefab(model);
            arena.name = "Arena";

            foreach (MeshRenderer r in arena.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n = r.gameObject.name;
                bool sky = n == "Arena_Sky";
                bool far = n == "Arena_Backdrop";
                bool ground = n == "Arena_Ground";
                bool strings = n == "Arena_OverheadLanterns";
                // Moon shadows only from the stalls, gates and trees near the plaza; the floor only
                // receives. The lantern strings' wires would just alias in the shadow map.
                r.shadowCastingMode = sky || far || ground || strings ? ShadowCastingMode.Off : ShadowCastingMode.On;
                r.receiveShadows = !sky && !far;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                r.allowOcclusionWhenDynamic = false;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic);
            }
            return arena;
        }

        static ArenaLayout ReadMarkers(GameObject arena)
        {
            var markers = arena.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Marker_", StringComparison.Ordinal)).ToArray();
            Pose PoseOf(Transform t) => new Pose(t.position, Quaternion.Euler(0f, t.eulerAngles.y, 0f));
            Transform One(string name) => markers.FirstOrDefault(t => t.name == name)
                ?? throw new InvalidOperationException($"{FullModelPath} has no {name}");
            Pose[] Many(string prefix, int expected)
            {
                Pose[] poses = markers.Where(t => t.name.StartsWith(prefix, StringComparison.Ordinal))
                    .OrderBy(t => t.name, StringComparer.Ordinal).Select(PoseOf).ToArray();
                if (poses.Length != expected) throw new InvalidOperationException($"Expected {expected} {prefix}* markers, found {poses.Length}");
                return poses;
            }

            ArenaLayout layout = arena.AddComponent<ArenaLayout>();
            layout.EditorSet(PlazaRadius, BoundaryRadius, PoseOf(One("Marker_PlayerStart")),
                Many("Marker_Gate_", 8), Many("Marker_Spawn_", 8), PoseOf(One("Marker_Yagura")));
            return layout;
        }

        /// <summary>
        /// Invisible colliders from SM_Arena_Collision: the floor and the props (stalls, yagura,
        /// pillars, fences, trunks) on Default so shots spark off them, and the player-only ring wall
        /// on Ignore Raycast so it stops the player but never a bullet, a rocket or a laser.
        /// Enemies have no physics at all.
        /// </summary>
        static void BuildCollision(Transform arena)
        {
            Mesh[] meshes = AssetDatabase.LoadAllAssetsAtPath(CollisionModelPath).OfType<Mesh>().ToArray();
            Mesh Find(string name) => meshes.FirstOrDefault(m => m.name == name)
                ?? throw new InvalidOperationException($"{CollisionModelPath} has no mesh {name}");

            var root = new GameObject("ArenaCollision").transform;
            root.SetParent(arena, false);
            AddCollider(root, "COL_Ground", Find("COL_Ground"), 0, Vector3.one);
            AddCollider(root, "COL_Props", Find("COL_Props"), 0, Vector3.one);
            AddCollider(root, "COL_PlayerBoundary", Find("COL_PlayerBoundary"), IgnoreRaycastLayer, new Vector3(1f, BoundaryHeightScale, 1f));
        }

        static void AddCollider(Transform parent, string name, Mesh mesh, int layer, Vector3 scale)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            go.transform.localScale = scale;
            MeshCollider mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            mc.cookingOptions = MeshColliderCookingOptions.CookForFasterSimulation | MeshColliderCookingOptions.EnableMeshCleaning
                | MeshColliderCookingOptions.WeldColocatedVertices | MeshColliderCookingOptions.UseFastMidphase;
            GameObjectUtility.SetStaticEditorFlags(go, (StaticEditorFlags)0);
        }

        // ------------------------------------------------------------------ lighting

        static void BuildLighting(GameObject arena)
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            // Night sky above, the warm glow of the festival all around at eye level.
            RenderSettings.ambientSkyColor = new Color(0.3f, 0.24f, 0.36f);
            RenderSettings.ambientEquatorColor = new Color(0.72f, 0.52f, 0.5f); // robots and stall fronts face the player: keep them bright
            RenderSettings.ambientGroundColor = new Color(0.26f, 0.16f, 0.13f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 40f;
            RenderSettings.fogEndDistance = 330f;
            RenderSettings.fogColor = NightFog;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = 0.3f;

            var moon = new GameObject("Moonlight");
            Light ml = moon.AddComponent<Light>();
            ml.type = LightType.Directional;
            ml.color = new Color(0.64f, 0.72f, 1f);
            // Low: the moon draws shapes and shadows; the warm festival light owns the floor.
            ml.intensity = 0.22f;
            ml.shadows = LightShadows.Soft;
            ml.shadowStrength = 0.6f;
            ml.lightmapBakeType = LightmapBakeType.Realtime;
            moon.transform.rotation = Quaternion.LookRotation(-MoonDirection(arena));
            RenderSettings.sun = ml;
        }

        /// <summary>Direction to the moon painted on the sky dome (so the moonlight comes from it),
        /// lowered a little so the plaza still gets long, readable shadows.</summary>
        static Vector3 MoonDirection(GameObject arena)
        {
            var sky = arena.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.gameObject.name == "Arena_Sky");
            var moonUv = new Vector2(0.21875f, 0.21875f);
            Vector3 sum = Vector3.zero;
            int n = 0;
            if (sky != null)
            {
                Mesh mesh = sky.sharedMesh;
                Vector3[] v = mesh.vertices;
                Vector2[] uv = mesh.uv;
                for (int i = 0; i < v.Length; i++)
                {
                    if ((uv[i] - moonUv).sqrMagnitude > (1f / 64f) * (1f / 64f)) continue;
                    sum += sky.transform.TransformPoint(v[i]);
                    n++;
                }
            }
            Vector3 dir = n > 0 ? (sum / n).normalized : new Vector3(-0.45f, 0.55f, 0.7f).normalized;
            float az = Mathf.Atan2(dir.x, dir.z);
            float el = Mathf.Clamp(Mathf.Asin(dir.y), 25f * Mathf.Deg2Rad, 50f * Mathf.Deg2Rad);
            return new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el));
        }

        // ------------------------------------------------------------------ light pools on the floor

        struct Emitter
        {
            public Vector3 Position;
            public Vector3 Power; // linear RGB x area
        }

        static void BuildGroundGlow(GameObject arena, Material material)
        {
            List<Emitter> emitters = GatherEmitters(arena);
            Texture2D map = BakeGlowMap(emitters);
            File.WriteAllBytes(GlowMapPath, map.EncodeToPNG());
            Object.DestroyImmediate(map);
            AssetDatabase.ImportAsset(GlowMapPath, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(GlowMapPath);
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = false; // stores light, not colour
            ti.alphaSource = TextureImporterAlphaSource.None;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(GlowMapPath));
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);

            var quad = new GameObject("GroundLightPools");
            quad.transform.SetParent(arena.transform, false);
            quad.transform.SetPositionAndRotation(new Vector3(0f, 0.015f, 0f), Quaternion.Euler(90f, 0f, 0f));
            quad.transform.localScale = new Vector3(GlowExtent, GlowExtent, 1f);
            quad.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            MeshRenderer mr = quad.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            GameObjectUtility.SetStaticEditorFlags(quad, StaticEditorFlags.BatchingStatic);
        }

        /// <summary>Every emissive triangle near the plaza, merged into 0.75 m cells.</summary>
        static List<Emitter> GatherEmitters(GameObject arena)
        {
            Texture2D emission = ReadableCopy(EmissionPath);
            var cells = new Dictionary<Vector3Int, (Vector3 weighted, Vector3 power, float weight)>();
            const float cell = 0.75f;
            const float reach = GlowExtent * 0.5f + 8f;

            foreach (MeshFilter mf in arena.GetComponentsInChildren<MeshFilter>(true))
            {
                string n = mf.gameObject.name;
                if (!n.StartsWith("Arena_Sector_", StringComparison.Ordinal) && n != "Arena_OverheadLanterns") continue;
                var mr = mf.GetComponent<MeshRenderer>();
                Mesh mesh = mf.sharedMesh;
                Vector3[] v = mesh.vertices;
                Vector2[] uv = mesh.uv;
                Matrix4x4 m = mf.transform.localToWorldMatrix;
                float gain = n == "Arena_OverheadLanterns" ? CanopyGain : 1f;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    Material mat = s < mr.sharedMaterials.Length ? mr.sharedMaterials[s] : null;
                    if (mat == null || mat.name != "M_Arena_Emissive") continue;
                    int[] tris = mesh.GetTriangles(s);
                    for (int t = 0; t < tris.Length; t += 3)
                    {
                        Vector3 a = m.MultiplyPoint3x4(v[tris[t]]);
                        Vector3 b = m.MultiplyPoint3x4(v[tris[t + 1]]);
                        Vector3 c = m.MultiplyPoint3x4(v[tris[t + 2]]);
                        Vector3 centre = (a + b + c) / 3f;
                        if (new Vector2(centre.x, centre.z).magnitude > reach || centre.y > 14f) continue;
                        float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                        Vector2 tuv = (uv[tris[t]] + uv[tris[t + 1]] + uv[tris[t + 2]]) / 3f;
                        Color e = emission.GetPixelBilinear(tuv.x, tuv.y).linear;
                        Vector3 power = new Vector3(e.r, e.g, e.b) * (area * gain);
                        float w = power.x + power.y + power.z;
                        if (w <= 0f) continue;
                        var key = new Vector3Int(Mathf.FloorToInt(centre.x / cell), Mathf.FloorToInt(centre.y / cell), Mathf.FloorToInt(centre.z / cell));
                        cells.TryGetValue(key, out var acc);
                        cells[key] = (acc.weighted + centre * w, acc.power + power, acc.weight + w);
                    }
                }
            }
            Object.DestroyImmediate(emission);

            var list = new List<Emitter>(cells.Count);
            foreach (var kv in cells)
                list.Add(new Emitter { Position = kv.Value.weighted / kv.Value.weight, Power = kv.Value.power });
            if (list.Count == 0) throw new InvalidOperationException("No emissive geometry found for the ground light map");
            return list;
        }

        /// <summary>
        /// Light falling on the floor (y = 0) from every emitter: power x cos(incidence) / distance²,
        /// softened near the source. Normalised so the bright pools in front of the stalls reach 1.
        /// </summary>
        static Texture2D BakeGlowMap(List<Emitter> emitters)
        {
            int count = emitters.Count;
            var ex = new float[count];
            var ey = new float[count];
            var ez = new float[count];
            var pr = new float[count];
            var pg = new float[count];
            var pb = new float[count];
            for (int i = 0; i < count; i++)
            {
                ex[i] = emitters[i].Position.x;
                ey[i] = Mathf.Max(0.25f, emitters[i].Position.y);
                ez[i] = emitters[i].Position.z;
                pr[i] = emitters[i].Power.x;
                pg[i] = emitters[i].Power.y;
                pb[i] = emitters[i].Power.z;
            }

            const float soft = 0.8f * 0.8f;
            var light = new Vector3[GlowSize * GlowSize];
            var ring = new List<float>();
            for (int y = 0; y < GlowSize; y++)
            for (int x = 0; x < GlowSize; x++)
            {
                float gx = ((x + 0.5f) / GlowSize - 0.5f) * GlowExtent;
                float gz = ((y + 0.5f) / GlowSize - 0.5f) * GlowExtent;
                float r = 0f, g = 0f, b = 0f;
                for (int i = 0; i < count; i++)
                {
                    float dx = ex[i] - gx, dz = ez[i] - gz, h = ey[i];
                    float d2 = dx * dx + dz * dz + h * h + soft;
                    float k = h / (d2 * Mathf.Sqrt(d2)); // cos / d² with cos = h / d
                    r += pr[i] * k;
                    g += pg[i] * k;
                    b += pb[i] * k;
                }
                light[y * GlowSize + x] = new Vector3(r, g, b);
                float rad = Mathf.Sqrt(gx * gx + gz * gz);
                if (rad > 26f && rad < 30f) ring.Add(Mathf.Max(r, Mathf.Max(g, b)));
            }

            ring.Sort();
            float norm = ring.Count > 0 ? ring[(int)(ring.Count * 0.9f)] : 1f;
            var tex = new Texture2D(GlowSize, GlowSize, TextureFormat.RGB24, false, linear: true);
            var px = new Color[GlowSize * GlowSize];
            for (int i = 0; i < px.Length; i++)
            {
                Vector3 l = light[i] / norm;
                // Paper lanterns throw a warm, softer light than their saturated shades: keep a
                // third of the hue, the rest becomes warm white of the same brightness.
                float lum = 0.2126f * l.x + 0.7152f * l.y + 0.0722f * l.z;
                l = Vector3.Lerp(l, Vector3.Scale(WarmLight, new Vector3(lum, lum, lum)) * 1.6f, LightWarmth);
                // Soft shoulder instead of a hard clip where the floor is right under a lantern.
                px[i] = new Color(Shoulder(l.x), Shoulder(l.y), Shoulder(l.z));
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        static float Shoulder(float v) => v <= 0.8f ? v : 0.8f + 0.2f * (1f - Mathf.Exp(-(v - 0.8f) / 0.2f));

        static Texture2D ReadableCopy(string path)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, linear: false);
            tex.LoadImage(File.ReadAllBytes(path));
            return tex;
        }

        // ------------------------------------------------------------------ fireworks

        static void BuildFireworks(Transform arena, Material material)
        {
            var go = new GameObject("SkyFireworks");
            go.transform.SetParent(arena, false);
            SkyFireworks fw = go.AddComponent<SkyFireworks>();
            var so = new SerializedObject(fw);
            so.FindProperty("additive").objectReferenceValue = material;
            SerializedProperty pops = so.FindProperty("pops");
            string[] clips = { "sfx_weapon_hanabi_burst_01", "sfx_weapon_hanabi_burst_02", "sfx_weapon_hanabi_burst_03" };
            pops.arraySize = clips.Length;
            for (int i = 0; i < clips.Length; i++)
            {
                string path = $"{AssetFactory.AudioDir}/Library/{clips[i]}.wav";
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) throw new InvalidOperationException($"Missing audio clip {path}");
                pops.GetArrayElementAtIndex(i).objectReferenceValue = clip;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
