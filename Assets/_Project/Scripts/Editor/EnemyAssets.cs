using BuppaFes.Enemies;
using UnityEditor;
using UnityEngine;

namespace BuppaFes.Editor
{
    /// <summary>
    /// Wires the production enemy models (Assets/_Project/Art/Enemies) into <see cref="EnemySystem"/>:
    /// palette materials (one per grunt colour variant), the hit-flash and boss-warning materials,
    /// and the per-kind model / debris / explosion settings. Called from <see cref="SceneBuilder"/>.
    /// </summary>
    public static class EnemyAssets
    {
        const string ArtDir = "Assets/_Project/Art/Enemies";
        const string TexDir = ArtDir + "/Textures";
        const string MaterialsDir = AssetFactory.MaterialsDir;

        static readonly string[] KindNames = { "Zako", "Dash", "Deka", "Boss" };

        public static void Configure(EnemySystem enemies, Mesh warningQuad, Texture2D softDot)
        {
            Texture2D emission = Tex("T_BuppaPalette_Emission");
            Material basePalette = Palette("M_Enemy_Palette", Tex("T_BuppaPalette"), emission);
            Material[] zako =
            {
                basePalette,
                Palette("M_Enemy_Palette_Pink", Tex("T_BuppaPalette_VarPink"), emission),
                Palette("M_Enemy_Palette_Cyan", Tex("T_BuppaPalette_VarCyan"), emission),
                Palette("M_Enemy_Palette_Lime", Tex("T_BuppaPalette_VarLime"), emission),
            };
            Color[] zakoColors =
            {
                new Color(1f, 0.55f, 0.18f),
                new Color(1f, 0.32f, 0.7f),
                new Color(0.25f, 0.85f, 1f),
                new Color(0.6f, 1f, 0.3f),
            };

            var so = new SerializedObject(enemies);
            SerializedProperty kinds = so.FindProperty("kinds");
            kinds.arraySize = EnemyKinds.Count;
            for (int k = 0; k < EnemyKinds.Count; k++)
            {
                SerializedProperty v = kinds.GetArrayElementAtIndex(k);
                v.FindPropertyRelative("Name").stringValue = KindNames[k];
                v.FindPropertyRelative("Model").objectReferenceValue = Model($"Enemy_{KindNames[k]}");
                v.FindPropertyRelative("Debris").objectReferenceValue = Model($"Enemy_{KindNames[k]}_Debris");

                Material[] mats = k == (int)EnemyKind.Zako ? zako : new[] { basePalette };
                SetArray(v.FindPropertyRelative("Materials"), mats);

                Color[] colors = (EnemyKind)k switch
                {
                    EnemyKind.Zako => zakoColors,
                    EnemyKind.Dash => new[] { new Color(1f, 0.3f, 0.25f) },
                    EnemyKind.Deka => new[] { new Color(1f, 0.42f, 0.2f) },
                    _ => new[] { new Color(1f, 0.78f, 0.3f) },
                };
                SerializedProperty colorsProp = v.FindPropertyRelative("ExplosionColors");
                colorsProp.arraySize = colors.Length;
                for (int i = 0; i < colors.Length; i++) colorsProp.GetArrayElementAtIndex(i).colorValue = colors[i];

                v.FindPropertyRelative("ExplosionScale").floatValue = (EnemyKind)k switch
                {
                    EnemyKind.Deka => 1.8f,
                    EnemyKind.Boss => 4f,
                    EnemyKind.Dash => 1.1f,
                    _ => 1f,
                };
            }

            so.FindProperty("flashMaterial").objectReferenceValue = Flash();
            so.FindProperty("bossFlashMaterial").objectReferenceValue = BossFlash();
            so.FindProperty("warningMesh").objectReferenceValue = warningQuad;
            so.FindProperty("warningMaterial").objectReferenceValue = Warning(softDot);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static Texture2D Tex(string name)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{name}.png");
            if (t == null) throw new System.IO.FileNotFoundException($"Missing enemy texture {TexDir}/{name}.png");
            return t;
        }

        static GameObject Model(string name)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>($"{ArtDir}/{name}.fbx");
            if (go == null) throw new System.IO.FileNotFoundException($"Missing enemy model {ArtDir}/{name}.fbx");
            return go;
        }

        /// <summary>URP Lit with the palette as base map and the glow cells as emission (lanterns, eyes).</summary>
        static Material Palette(string name, Texture2D baseMap, Texture2D emissionMap)
        {
            Material m = LoadOrNew(name, "Universal Render Pipeline/Lit");
            m.SetTexture("_BaseMap", baseMap);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Smoothness", 0.4f);
            m.SetFloat("_Metallic", 0f);
            m.SetTexture("_EmissionMap", emissionMap);
            m.SetColor("_EmissionColor", new Color(2.6f, 2.6f, 2.6f, 1f));
            // URP re-derives _EMISSION from these flags whenever it validates the material,
            // so an emissive GI flag (not just the keyword) is what keeps the glow on.
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            m.EnableKeyword("_EMISSION");
            m.enableInstancing = true;
            return Save(m);
        }

        static Material Flash()
        {
            Material m = LoadOrNew("M_Enemy_Flash", "BuppaFes/UnlitGlow");
            m.SetColor("_Color", Color.white);
            m.SetFloat("_Intensity", 2.2f);
            m.enableInstancing = true;
            return Save(m);
        }

        /// <summary>
        /// The boss's hit flash keeps its painted, lit look and glows red on top. A plain white
        /// flash on a model that fills half the screen (plus bloom) reads as a blank silhouette,
        /// especially under the festival bomb's flash.
        /// </summary>
        static Material BossFlash()
        {
            Material m = LoadOrNew("M_Enemy_BossFlash", "Universal Render Pipeline/Lit");
            m.SetTexture("_BaseMap", Tex("T_BuppaPalette"));
            m.SetColor("_BaseColor", new Color(1f, 0.7f, 0.62f));
            m.SetFloat("_Smoothness", 0.4f);
            m.SetFloat("_Metallic", 0f);
            m.SetTexture("_EmissionMap", null); // the whole body, not only the lamps
            m.SetColor("_EmissionColor", new Color(1.5f, 0.28f, 0.12f, 1f));
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            m.EnableKeyword("_EMISSION");
            m.enableInstancing = true;
            return Save(m);
        }

        static Material Warning(Texture2D softDot)
        {
            Material m = LoadOrNew("M_Enemy_BossWarning", "BuppaFes/ParticleAdditive");
            m.SetTexture("_BaseMap", softDot);
            m.SetColor("_Color", new Color(1f, 0.18f, 0.12f, 1f));
            m.SetFloat("_Intensity", 5f);
            return Save(m);
        }

        // Materials are configured fully before the asset is created: creating first lets URP's
        // import step run keyword setup on default values and silently drop _EMISSION.
        static Material LoadOrNew(string name, string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new System.InvalidOperationException($"Shader not found: {shaderName}");
            Material m = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/{name}.mat");
            if (m == null) return new Material(shader) { name = name };
            if (m.shader != shader) m.shader = shader;
            return m;
        }

        static Material Save(Material m)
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

        static void SetArray(SerializedProperty prop, Object[] values)
        {
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
