using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BuppaFes.Editor
{
    /// <summary>
    /// Generates the procedural effect art (textures, particle materials, the flash quad, post-processing profile)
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
            public Texture2D SoftDot, Star, Vignette;
            public Sprite WhiteSprite, VignetteSprite;

            public Material MuzzleFlash;
            public Material FxAdditive, FxAlpha, FxLit;

            public Mesh FlashQuad;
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
            importer.anisoLevel = 1;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Sprite LoadSprite(string path) => AssetDatabase.LoadAssetAtPath<Sprite>(path);

        // ------------------------------------------------------------------ materials

        static void BuildMaterials(Palette p)
        {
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
            // Lanterns, signs and robot eyes are HDR emission (about 2-4): a threshold of 1 keeps the
            // lit-but-not-glowing surfaces (floor, stall fronts) out of the bloom.
            bloom.threshold.Override(1f);
            bloom.intensity.Override(0.85f);
            bloom.scatter.Override(0.55f);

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
