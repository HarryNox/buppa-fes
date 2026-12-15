using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BuppaFes.Editor
{
    /// <summary>
    /// Generates the M0 placeholder art (textures, materials, meshes, post-processing profile)
    /// procedurally, so the look is fully reproducible from code and carries no third-party license.
    /// All generation is deterministic: re-running it produces identical files.
    /// </summary>
    public static class AssetFactory
    {
        public const string Root = "Assets/_Project";
        public const string TexturesDir = Root + "/Textures";
        public const string MaterialsDir = Root + "/Materials";
        public const string MeshesDir = Root + "/Meshes";
        public const string SettingsDir = Root + "/Settings";
        public const string AudioDir = Root + "/Audio";

        public sealed class Palette
        {
            public Texture2D SoftDot, Star, GroundTexture, Vignette;
            public Sprite WhiteSprite, VignetteSprite;

            public Material Ground, OuterGround, Fence, FenceCap, Pole, Lantern, LanternCap;
            public Material[] Bulbs;
            public Material StallBody;
            public Material[] StallRoofs;
            public Material StallSign;

            public Material[][] RobotVariants;
            public Color[] RobotColors;
            public Material RobotFlash;

            public Material GunBody, GunDark, GunAccent, MuzzleFlash;
            public Material FxAdditive, FxAlpha, FxLit;

            public Mesh Robot, FlashQuad;
            public VolumeProfile Volume;
        }

        public static Palette BuildAll()
        {
            EnsureFolder(TexturesDir);
            EnsureFolder(MaterialsDir);
            EnsureFolder(MeshesDir);
            EnsureFolder(SettingsDir);

            var p = new Palette();
            BuildTextures(p);
            BuildMaterials(p);
            p.Robot = BuildRobotMesh();
            p.FlashQuad = BuildFlashQuad();
            p.Volume = BuildVolumeProfile();
            AssetDatabase.SaveAssets();
            return p;
        }

        // ------------------------------------------------------------------ textures

        static void BuildTextures(Palette p)
        {
            p.SoftDot = SaveTexture("T_SoftDot", 128, (u, v) =>
            {
                float r = Mathf.Clamp01(Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f);
                float a = Mathf.Pow(1f - Smooth(0f, 1f, r), 1.6f);
                return new Color(1f, 1f, 1f, a);
            }, TextureImporterType.Default, mips: true);

            p.Star = SaveTexture("T_MuzzleStar", 256, (u, v) =>
            {
                Vector2 d = new Vector2(u - 0.5f, v - 0.5f) * 2f;
                float r = d.magnitude;
                float core = Mathf.Exp(-r * r * 28f);
                float rays = 0f;
                for (int i = 0; i < 6; i++)
                {
                    float ang = i * Mathf.PI / 6f;
                    Vector2 axis = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    float along = Mathf.Abs(Vector2.Dot(d, axis));
                    float perp = Mathf.Abs(d.x * axis.y - d.y * axis.x);
                    float len = i % 2 == 0 ? 1f : 0.6f;
                    rays = Mathf.Max(rays, Mathf.Exp(-perp * 26f / Mathf.Max(0.15f, 1f - along / len)) * Mathf.Clamp01(1f - along / len));
                }
                float a = Mathf.Clamp01(core + rays * 0.9f);
                Color c = Color.Lerp(new Color(1f, 0.55f, 0.15f), new Color(1f, 0.97f, 0.85f), Mathf.Clamp01(core * 1.5f + 0.25f));
                c.a = a;
                return c;
            }, TextureImporterType.Default, mips: true);

            p.GroundTexture = SaveTexture("T_PlazaGround", 2048, Supersample(GroundPixel, 2048), TextureImporterType.Default, mips: true, wrap: TextureWrapMode.Clamp, alpha: false);

            p.Vignette = SaveTexture("T_DamageVignette", 256, (u, v) =>
            {
                Vector2 d = new Vector2(u - 0.5f, v - 0.5f) * 2f;
                float a = Smooth(0.5f, 1.3f, d.magnitude);
                return new Color(0.95f, 0.08f, 0.15f, a);
            }, TextureImporterType.Sprite, mips: false);
            p.VignetteSprite = LoadSprite(TexturesDir + "/T_DamageVignette.png");

            SaveTexture("T_White", 8, (u, v) => Color.white, TextureImporterType.Sprite, mips: false);
            p.WhiteSprite = LoadSprite(TexturesDir + "/T_White.png");
        }

        /// <summary>GLSL-style smoothstep (Mathf.SmoothStep is an interpolation, not this).</summary>
        static float Smooth(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        /// <summary>2x2 supersampling so hard-edged procedural patterns don't alias.</summary>
        static Func<float, float, Color> Supersample(Func<float, float, Color> f, int size)
        {
            float q = 0.25f / size;
            return (u, v) => (f(u - q, v - q) + f(u + q, v - q) + f(u - q, v + q) + f(u + q, v + q)) * 0.25f;
        }

        /// <summary>Plaza floor, mapped onto the cylinder's top cap (radius 32 m).</summary>
        static Color GroundPixel(float u, float v)
        {
            const float radius = 32f;
            float x = (u * 2f - 1f) * radius;
            float y = (v * 2f - 1f) * radius;
            float r = Mathf.Sqrt(x * x + y * y);
            float ang = Mathf.Atan2(y, x) * Mathf.Rad2Deg + 180f;

            var stoneA = new Color(0.66f, 0.54f, 0.46f);
            var stoneB = new Color(0.58f, 0.46f, 0.41f);
            var seam = new Color(0.36f, 0.28f, 0.27f);

            if (r > 28.9f) return new Color(0.3f, 0.24f, 0.27f);

            // Center stage disc.
            if (r < 3.0f) return Mathf.Repeat(ang, 30f) < 15f ? new Color(0.92f, 0.36f, 0.42f) : new Color(0.98f, 0.55f, 0.45f);
            if (r < 3.35f) return new Color(0.98f, 0.93f, 0.82f);

            // Painted festival dots ring.
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI * 2f / 24f;
                float dx = x - Mathf.Cos(a) * 20f, dy = y - Mathf.Sin(a) * 20f;
                if (dx * dx + dy * dy < 0.75f * 0.75f)
                {
                    Color[] dots =
                    {
                        new Color(1f, 0.4f, 0.55f), new Color(1f, 0.82f, 0.3f),
                        new Color(0.3f, 0.82f, 0.9f), new Color(0.6f, 0.9f, 0.4f),
                    };
                    return dots[i % dots.Length];
                }
            }

            float ringWidth = 3.2f;
            int ring = Mathf.FloorToInt((r - 3.35f) / ringWidth);
            float inRing = (r - 3.35f) - ring * ringWidth;
            float ringSeam = Mathf.Min(inRing, ringWidth - inRing);

            float tileArc = 2.4f;
            float circumference = 2f * Mathf.PI * Mathf.Max(r, 1f);
            int tiles = Mathf.Max(8, Mathf.RoundToInt(circumference / tileArc));
            float tileDeg = 360f / tiles;
            float off = (ring % 2) * tileDeg * 0.5f;
            float inTile = Mathf.Repeat(ang + off, tileDeg);
            float tileSeamDeg = Mathf.Min(inTile, tileDeg - inTile);
            float tileSeam = tileSeamDeg * Mathf.Deg2Rad * r;

            int tileIndex = Mathf.FloorToInt((ang + off) / tileDeg);
            Color baseColor = ((tileIndex + ring) % 2 == 0) ? stoneA : stoneB;
            float noise = Mathf.PerlinNoise(x * 0.35f, y * 0.35f) * 0.08f - 0.04f;
            baseColor += new Color(noise, noise, noise);

            float s = Mathf.Min(ringSeam, tileSeam);
            return s < 0.06f ? seam : baseColor;
        }

        static Texture2D SaveTexture(string name, int size, Func<float, float, Color> pixel, TextureImporterType type,
            bool mips, TextureWrapMode wrap = TextureWrapMode.Clamp, bool alpha = true)
        {
            string path = $"{TexturesDir}/{name}.png";
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                pixels[y * size + x] = pixel((x + 0.5f) / size, (y + 0.5f) / size);
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = type;
            if (type == TextureImporterType.Sprite) importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = alpha;
            importer.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.mipmapEnabled = mips;
            importer.wrapMode = wrap;
            importer.filterMode = FilterMode.Bilinear;
            importer.anisoLevel = name == "T_PlazaGround" ? 4 : 1;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Sprite LoadSprite(string path) => AssetDatabase.LoadAssetAtPath<Sprite>(path);

        // ------------------------------------------------------------------ materials

        static void BuildMaterials(Palette p)
        {
            p.Ground = Lit("M_PlazaGround", Color.white, 0.12f, tex: p.GroundTexture);
            p.OuterGround = Lit("M_OuterGround", new Color(0.2f, 0.17f, 0.22f), 0.05f);
            p.Fence = Lit("M_FenceRed", new Color(0.86f, 0.2f, 0.16f), 0.45f);
            p.FenceCap = Lit("M_FenceCap", new Color(0.97f, 0.9f, 0.78f), 0.3f);
            p.Pole = Lit("M_PoleWood", new Color(0.32f, 0.21f, 0.16f), 0.2f);
            p.Lantern = Glow("M_LanternGlow", new Color(1f, 0.32f, 0.16f), 2.4f);
            p.LanternCap = Lit("M_LanternCap", new Color(0.12f, 0.1f, 0.12f), 0.4f);
            p.Bulbs = new[]
            {
                Glow("M_BulbWarm", new Color(1f, 0.75f, 0.35f), 3.2f),
                Glow("M_BulbPink", new Color(1f, 0.35f, 0.6f), 3.2f),
                Glow("M_BulbCyan", new Color(0.3f, 0.9f, 1f), 3.2f),
                Glow("M_BulbLime", new Color(0.6f, 1f, 0.35f), 3f),
            };
            p.StallBody = Lit("M_StallBody", new Color(0.85f, 0.75f, 0.6f), 0.2f);
            p.StallRoofs = new[]
            {
                Lit("M_StallRoofRed", new Color(0.88f, 0.22f, 0.25f), 0.35f),
                Lit("M_StallRoofBlue", new Color(0.2f, 0.45f, 0.9f), 0.35f),
                Lit("M_StallRoofWhite", new Color(0.95f, 0.93f, 0.9f), 0.35f),
            };
            p.StallSign = Glow("M_StallSign", new Color(1f, 0.85f, 0.55f), 1.6f);

            p.RobotColors = new[]
            {
                new Color(1f, 0.38f, 0.62f),
                new Color(0.2f, 0.78f, 0.86f),
                new Color(1f, 0.8f, 0.22f),
                new Color(0.52f, 0.86f, 0.3f),
            };
            string[] names = { "Pink", "Aqua", "Yellow", "Lime" };
            Material dark = Lit("M_RobotDark", new Color(0.17f, 0.18f, 0.26f), 0.35f);
            Material eyes = Glow("M_RobotEyes", new Color(0.55f, 1f, 1f), 4f);
            p.RobotVariants = new Material[p.RobotColors.Length][];
            for (int i = 0; i < p.RobotColors.Length; i++)
            {
                Material body = Lit($"M_RobotBody_{names[i]}", p.RobotColors[i], 0.6f);
                p.RobotVariants[i] = new[] { body, dark, eyes };
            }
            p.RobotFlash = Glow("M_RobotFlash", Color.white, 2.2f);

            p.GunBody = Lit("M_GunBody", new Color(1f, 0.52f, 0.14f), 0.55f);
            p.GunDark = Lit("M_GunDark", new Color(0.14f, 0.15f, 0.2f), 0.5f);
            p.GunAccent = Lit("M_GunAccent", new Color(0.18f, 0.78f, 0.85f), 0.6f);

            p.MuzzleFlash = Particle("M_MuzzleFlash", "BuppaFes/ParticleAdditive", p.Star, 3.2f);
            p.FxAdditive = Particle("M_FxAdditive", "BuppaFes/ParticleAdditive", p.SoftDot, 2.6f);
            p.FxAlpha = Particle("M_FxAlpha", "BuppaFes/ParticleAlpha", p.SoftDot, 1f);

            p.FxLit = LoadOrCreate("M_FxLit", "Universal Render Pipeline/Particles/Simple Lit");
            p.FxLit.SetColor("_BaseColor", Color.white);
            p.FxLit.SetFloat("_Cull", (float)CullMode.Off);
            p.FxLit.SetFloat("_Smoothness", 0.5f);
            p.FxLit.enableInstancing = true;
            Persist(p.FxLit);
        }

        static Material Lit(string name, Color color, float smoothness, Texture2D tex = null)
        {
            Material m = LoadOrCreate(name, "Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);
            m.SetTexture("_BaseMap", tex);
            m.DisableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Color.black);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            m.enableInstancing = false; // SRP Batcher handles these
            return Persist(m);
        }

        /// <summary>Self-lit HDR color for glowing parts (see BuppaFes/UnlitGlow).</summary>
        static Material Glow(string name, Color color, float intensity)
        {
            Material m = LoadOrCreate(name, "BuppaFes/UnlitGlow");
            m.SetColor("_Color", color);
            m.SetFloat("_Intensity", intensity);
            return Persist(m);
        }

        static Material Particle(string name, string shader, Texture2D tex, float intensity)
        {
            Material m = LoadOrCreate(name, shader);
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_Color", Color.white);
            m.SetFloat("_Intensity", intensity);
            return Persist(m);
        }

        static Material LoadOrCreate(string name, string shaderName)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException($"Shader not found: {shaderName}");

            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) return new Material(shader) { name = name };
            if (m.shader != shader) m.shader = shader;
            return m;
        }

        /// <summary>
        /// Save a fully configured material. New materials are created only after every property
        /// and keyword is set: creating first lets URP's import postprocessor run its keyword setup
        /// against default values (e.g. black emission), which silently drops _EMISSION in memory.
        /// </summary>
        static Material Persist(Material m)
        {
            if (!AssetDatabase.Contains(m))
            {
                AssetDatabase.CreateAsset(m, $"{MaterialsDir}/{m.name}.mat");
                return m;
            }
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssetIfDirty(m);
            return m;
        }

        // ------------------------------------------------------------------ meshes

        /// <summary>
        /// Chunky toy robot built from cubes, merged into one mesh with three sub-meshes
        /// (0 = body color, 1 = dark parts, 2 = glowing eyes) so each enemy is one renderer.
        /// Pivot at the feet, facing +Z.
        /// </summary>
        static Mesh BuildRobotMesh()
        {
            Mesh cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            Mesh cyl = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            Mesh sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");

            var body = new List<CombineInstance>();
            var dark = new List<CombineInstance>();
            var glow = new List<CombineInstance>();

            void Add(List<CombineInstance> list, Mesh m, Vector3 pos, Vector3 scale, Vector3 euler = default) =>
                list.Add(new CombineInstance { mesh = m, transform = Matrix4x4.TRS(pos, Quaternion.Euler(euler), scale) });

            // Torso + head.
            Add(body, cube, new Vector3(0f, 0.64f, 0f), new Vector3(0.8f, 0.62f, 0.6f));
            Add(body, cube, new Vector3(0f, 1.18f, 0.02f), new Vector3(0.64f, 0.44f, 0.54f));
            // Hands.
            Add(body, cube, new Vector3(0.48f, 0.4f, 0.08f), new Vector3(0.2f, 0.17f, 0.24f));
            Add(body, cube, new Vector3(-0.48f, 0.4f, 0.08f), new Vector3(0.2f, 0.17f, 0.24f));

            // Visor, chest plate, arms, legs, feet, antenna stalk.
            Add(dark, cube, new Vector3(0f, 1.2f, 0.27f), new Vector3(0.52f, 0.26f, 0.05f));
            Add(dark, cube, new Vector3(0f, 0.66f, 0.3f), new Vector3(0.44f, 0.3f, 0.03f));
            Add(dark, cube, new Vector3(0.48f, 0.68f, 0.02f), new Vector3(0.16f, 0.42f, 0.2f), new Vector3(-12f, 0f, 0f));
            Add(dark, cube, new Vector3(-0.48f, 0.68f, 0.02f), new Vector3(0.16f, 0.42f, 0.2f), new Vector3(-12f, 0f, 0f));
            Add(dark, cube, new Vector3(0.2f, 0.18f, 0f), new Vector3(0.22f, 0.34f, 0.3f));
            Add(dark, cube, new Vector3(-0.2f, 0.18f, 0f), new Vector3(0.22f, 0.34f, 0.3f));
            Add(dark, cube, new Vector3(0.2f, 0.04f, 0.07f), new Vector3(0.27f, 0.08f, 0.42f));
            Add(dark, cube, new Vector3(-0.2f, 0.04f, 0.07f), new Vector3(0.27f, 0.08f, 0.42f));
            Add(dark, cyl, new Vector3(0f, 1.52f, 0f), new Vector3(0.045f, 0.12f, 0.045f));

            // Glowing eyes, chest light, antenna ball.
            Add(glow, cube, new Vector3(0.13f, 1.21f, 0.3f), new Vector3(0.13f, 0.11f, 0.02f));
            Add(glow, cube, new Vector3(-0.13f, 1.21f, 0.3f), new Vector3(0.13f, 0.11f, 0.02f));
            Add(glow, cube, new Vector3(0f, 0.7f, 0.32f), new Vector3(0.13f, 0.13f, 0.02f));
            Add(glow, sphere, new Vector3(0f, 1.68f, 0f), new Vector3(0.14f, 0.14f, 0.14f));

            Mesh Merge(List<CombineInstance> parts)
            {
                var m = new Mesh();
                m.CombineMeshes(parts.ToArray(), true, true);
                return m;
            }

            Mesh mb = Merge(body), md = Merge(dark), mg = Merge(glow);
            var robot = new Mesh { name = "RobotGrunt" };
            robot.CombineMeshes(new[]
            {
                new CombineInstance { mesh = mb, transform = Matrix4x4.identity },
                new CombineInstance { mesh = md, transform = Matrix4x4.identity },
                new CombineInstance { mesh = mg, transform = Matrix4x4.identity },
            }, false, true);
            robot.RecalculateBounds();
            robot.Optimize();
            UnityEngine.Object.DestroyImmediate(mb);
            UnityEngine.Object.DestroyImmediate(md);
            UnityEngine.Object.DestroyImmediate(mg);

            return SaveMesh(robot, "RobotGrunt");
        }

        /// <summary>Quad with explicit white vertex colors (the particle shaders multiply by them).</summary>
        static Mesh BuildFlashQuad()
        {
            var m = new Mesh { name = "FlashQuad" };
            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f),
            };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            m.normals = new[] { -Vector3.forward, -Vector3.forward, -Vector3.forward, -Vector3.forward };
            m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            m.RecalculateBounds();
            return SaveMesh(m, "FlashQuad");
        }

        static Mesh SaveMesh(Mesh mesh, string name)
        {
            string path = $"{MeshesDir}/{name}.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            EditorUtility.CopySerialized(mesh, existing);
            existing.name = name;
            UnityEngine.Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        // ------------------------------------------------------------------ post processing

        static VolumeProfile BuildVolumeProfile()
        {
            string path = $"{SettingsDir}/GameVolumeProfile.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            Bloom bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(1.1f);
            bloom.scatter.Override(0.65f);

            Tonemapping tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.Neutral);

            ColorAdjustments color = profile.Add<ColorAdjustments>(true);
            color.postExposure.Override(0.2f);
            color.contrast.Override(8f);
            color.saturation.Override(14f);

            Vignette vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.24f);
            vignette.smoothness.Override(0.45f);
            vignette.color.Override(new Color(0.08f, 0.02f, 0.15f));

            foreach (VolumeComponent c in profile.components)
            {
                c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(c, profile);
            }
            EditorUtility.SetDirty(profile);
            return profile;
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
