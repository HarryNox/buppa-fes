using System;
using System.Linq;
using BuppaFes.Combat;
using BuppaFes.Core;
using BuppaFes.Enemies;
using BuppaFes.Feedback;
using BuppaFes.Player;
using BuppaFes.UI;
using BuppaFes.Waves;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BuppaFes.Editor
{
    /// <summary>
    /// Builds the M0 game scene from code: night-festival arena, player + toy machine gun, the
    /// game systems and the HUD. Run from the menu (BuppaFes > Rebuild Game Scene) or in batch mode
    /// with -executeMethod BuppaFes.Editor.SceneBuilder.Build.
    /// Re-running overwrites Assets/_Project/Scenes/Game.unity.
    /// </summary>
    public static class SceneBuilder
    {
        public const string ScenePath = AssetFactory.Root + "/Scenes/Game.unity";

        const float ArenaRadius = 28.6f;
        const int IgnoreRaycastLayer = 2;

        static readonly Color NightFog = new Color(0.1f, 0.06f, 0.2f);

        [MenuItem("BuppaFes/Rebuild Game Scene")]
        public static void Build()
        {
            AssetFactory.EnsureFolder(AssetFactory.Root + "/Scenes");
            AssetFactory.Palette p = AssetFactory.BuildAll();
            ConfigureProject();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            BuildLighting(p);
            BuildArena(p);
            BuildPlayer(p);
            BuildSystems(p);
            BuildHud(p);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log($"[SceneBuilder] Built {ScenePath}");
        }

        // ------------------------------------------------------------------ project

        static void ConfigureProject()
        {
            PlayerSettings.companyName = "HarryNox";
            PlayerSettings.productName = "BuppaFes";
            PlayerSettings.runInBackground = true;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;

            foreach (string guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset"))
            {
                var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (urp == null) continue;
                urp.supportsHDR = true;
                urp.msaaSampleCount = 4;
                urp.shadowDistance = 45f;
                urp.useSRPBatcher = true;
                EditorUtility.SetDirty(urp);
            }
        }

        // ------------------------------------------------------------------ lighting

        static void BuildLighting(AssetFactory.Palette p)
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.32f, 0.3f, 0.62f);
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.28f, 0.45f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.14f, 0.16f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.013f;
            RenderSettings.fogColor = NightFog;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = 0.4f;

            var moon = new GameObject("Moonlight");
            Light ml = moon.AddComponent<Light>();
            ml.type = LightType.Directional;
            ml.color = new Color(0.66f, 0.72f, 1f);
            ml.intensity = 0.7f;
            ml.shadows = LightShadows.Soft;
            ml.shadowStrength = 0.55f;
            moon.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            RenderSettings.sun = ml;

            var lights = new GameObject("FestivalLights").transform;
            // URP point lights fall off with inverse-square, so festival "pools" need real intensity.
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI * 2f / 6f + 0.3f;
                AddPointLight(lights, $"Warm{i}", new Vector3(Mathf.Sin(a) * 17f, 5f, Mathf.Cos(a) * 17f),
                    new Color(1f, 0.6f, 0.32f), 20f, 45f);
            }
            AddPointLight(lights, "AccentPink", new Vector3(0f, 8f, 0f), new Color(1f, 0.45f, 0.75f), 24f, 40f);

            var volume = new GameObject("GlobalVolume");
            Volume v = volume.AddComponent<Volume>();
            v.isGlobal = true;
            v.sharedProfile = p.Volume;
        }

        static void AddPointLight(Transform parent, string name, Vector3 pos, Color color, float range, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
        }

        // ------------------------------------------------------------------ arena

        static void BuildArena(AssetFactory.Palette p)
        {
            Transform arena = new GameObject("Arena").transform;

            Transform floor = Prim(PrimitiveType.Cylinder, "PlazaFloor", arena, new Vector3(0f, -0.1f, 0f), new Vector3(64f, 0.1f, 64f), p.Ground);
            floor.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            Prim(PrimitiveType.Cylinder, "OuterGround", arena, new Vector3(0f, -0.13f, 0f), new Vector3(140f, 0.1f, 140f), p.OuterGround)
                .GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            var groundCollider = new GameObject("GroundCollider");
            groundCollider.transform.SetParent(arena, false);
            groundCollider.transform.position = new Vector3(0f, -0.5f, 0f);
            groundCollider.AddComponent<BoxCollider>().size = new Vector3(200f, 1f, 200f);

            BuildFence(p, arena);
            BuildPolesAndLights(p, arena);
            BuildStalls(p, arena);

            foreach (Transform t in arena.GetComponentsInChildren<Transform>())
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        }

        static void BuildFence(AssetFactory.Palette p, Transform arena)
        {
            Transform fence = new GameObject("Fence").transform;
            fence.SetParent(arena, false);
            const int segments = 36;
            float segLen = 2f * Mathf.PI * ArenaRadius / segments;

            for (int i = 0; i < segments; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / segments;
                Vector3 pos = new Vector3(Mathf.Sin(a) * ArenaRadius, 0f, Mathf.Cos(a) * ArenaRadius);
                Quaternion rot = Quaternion.LookRotation(-pos.normalized);

                var seg = new GameObject($"Segment{i:00}").transform;
                seg.SetParent(fence, false);
                seg.SetPositionAndRotation(pos, rot);

                Prim(PrimitiveType.Cube, "Rail", seg, new Vector3(0f, 0.55f, 0f), new Vector3(segLen * 0.94f, 0.16f, 0.14f), p.Fence, local: true);
                Prim(PrimitiveType.Cube, "Board", seg, new Vector3(0f, 0.28f, 0f), new Vector3(segLen * 0.94f, 0.36f, 0.08f), p.FenceCap, local: true);

                float pa = i * Mathf.PI * 2f / segments;
                Vector3 postPos = new Vector3(Mathf.Sin(pa) * ArenaRadius, 0.45f, Mathf.Cos(pa) * ArenaRadius);
                Prim(PrimitiveType.Cube, $"Post{i:00}", fence, postPos, new Vector3(0.22f, 0.9f, 0.22f), p.Fence)
                    .rotation = Quaternion.LookRotation(-new Vector3(postPos.x, 0f, postPos.z));

                // Tall invisible wall so the player can't jump out.
                var wall = new GameObject("Wall");
                wall.transform.SetParent(seg, false);
                BoxCollider bc = wall.AddComponent<BoxCollider>();
                bc.center = new Vector3(0f, 2.5f, 0.2f);
                bc.size = new Vector3(segLen * 1.05f, 5f, 0.6f);
            }
        }

        static void BuildPolesAndLights(AssetFactory.Palette p, Transform arena)
        {
            Transform root = new GameObject("PolesAndLanterns").transform;
            root.SetParent(arena, false);
            const int poles = 12;
            const float r = 30.5f;
            const float top = 5.2f;
            var tops = new Vector3[poles];

            for (int i = 0; i < poles; i++)
            {
                float a = i * Mathf.PI * 2f / poles;
                Vector3 basePos = new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
                tops[i] = basePos + Vector3.up * top;

                Prim(PrimitiveType.Cylinder, $"Pole{i:00}", root, basePos + Vector3.up * (top * 0.5f), new Vector3(0.2f, top * 0.5f, 0.2f), p.Pole);
                Prim(PrimitiveType.Cylinder, $"Lantern{i:00}", root, basePos + Vector3.up * (top - 0.75f), new Vector3(0.62f, 0.38f, 0.62f), p.Lantern)
                    .GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                Prim(PrimitiveType.Cylinder, $"LanternTop{i:00}", root, basePos + Vector3.up * (top - 0.33f), new Vector3(0.42f, 0.05f, 0.42f), p.LanternCap);
                Prim(PrimitiveType.Cylinder, $"LanternBottom{i:00}", root, basePos + Vector3.up * (top - 1.17f), new Vector3(0.42f, 0.05f, 0.42f), p.LanternCap);
            }

            // Strings of festival bulbs sagging between neighbouring poles.
            int bulb = 0;
            for (int i = 0; i < poles; i++)
            {
                Vector3 a = tops[i];
                Vector3 b = tops[(i + 1) % poles];
                const int count = 9;
                for (int k = 1; k <= count; k++)
                {
                    float t = k / (count + 1f);
                    Vector3 pos = Vector3.Lerp(a, b, t) + Vector3.down * (Mathf.Sin(t * Mathf.PI) * 0.9f);
                    Prim(PrimitiveType.Sphere, $"Bulb{bulb:000}", root, pos, Vector3.one * 0.17f, p.Bulbs[bulb % p.Bulbs.Length])
                        .GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                    bulb++;
                }
            }
        }

        static void BuildStalls(AssetFactory.Palette p, Transform arena)
        {
            Transform root = new GameObject("Stalls").transform;
            root.SetParent(arena, false);
            const int stalls = 10;
            for (int i = 0; i < stalls; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / stalls;
                float r = 36f + (i % 2) * 1.5f;
                Vector3 pos = new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
                Quaternion face = Quaternion.LookRotation(-new Vector3(pos.x, 0f, pos.z));

                var stall = new GameObject($"Stall{i:00}").transform;
                stall.SetParent(root, false);
                stall.SetPositionAndRotation(pos, face);

                Prim(PrimitiveType.Cube, "Counter", stall, new Vector3(0f, 0.55f, 0.6f), new Vector3(3.4f, 1.1f, 0.9f), p.StallBody, local: true);
                Prim(PrimitiveType.Cube, "Back", stall, new Vector3(0f, 1.4f, -0.6f), new Vector3(3.4f, 2.8f, 0.3f), p.StallBody, local: true);
                Prim(PrimitiveType.Cube, "Roof", stall, new Vector3(0f, 2.95f, 0.15f), new Vector3(3.9f, 0.18f, 2.5f), p.StallRoofs[i % p.StallRoofs.Length], local: true)
                    .localRotation = Quaternion.Euler(-12f, 0f, 0f);
                Prim(PrimitiveType.Cube, "Sign", stall, new Vector3(0f, 2.45f, 1.25f), new Vector3(2.4f, 0.5f, 0.08f), p.StallSign, local: true)
                    .GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                Prim(PrimitiveType.Cylinder, "PostL", stall, new Vector3(-1.6f, 1.4f, 1.1f), new Vector3(0.12f, 1.4f, 0.12f), p.Pole, local: true);
                Prim(PrimitiveType.Cylinder, "PostR", stall, new Vector3(1.6f, 1.4f, 1.1f), new Vector3(0.12f, 1.4f, 0.12f), p.Pole, local: true);
            }
        }

        // ------------------------------------------------------------------ player

        static void BuildPlayer(AssetFactory.Palette p)
        {
            var player = new GameObject("Player");
            player.layer = IgnoreRaycastLayer;
            player.transform.position = new Vector3(0f, 0.05f, -2f);

            CharacterController cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.4f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.35f;
            cc.slopeLimit = 50f;
            cc.skinWidth = 0.04f;

            PlayerInputReader input = player.AddComponent<PlayerInputReader>();
            FpsController controller = player.AddComponent<FpsController>();
            player.AddComponent<PlayerHealth>();

            Transform pivot = Child(player.transform, "CameraPivot", new Vector3(0f, 1.5f, 0f));
            Transform shakeT = Child(pivot, "CameraShake", Vector3.zero);
            shakeT.gameObject.AddComponent<CameraShake>();

            Transform camT = Child(shakeT, "Main Camera", Vector3.zero);
            camT.tag = "MainCamera";
            Camera cam = camT.gameObject.AddComponent<Camera>();
            cam.fieldOfView = 78f;
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 260f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = NightFog;
            cam.allowMSAA = true;
            cam.allowHDR = true;
            camT.gameObject.AddComponent<AudioListener>();
            UniversalAdditionalCameraData camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = true;
            camData.renderShadows = true;

            Transform vm = Child(camT, "Viewmodel", new Vector3(0.18f, -0.17f, 0.32f));
            ViewmodelMotion motion = vm.gameObject.AddComponent<ViewmodelMotion>();
            Transform gunT = Child(vm, "MachineGun", Vector3.zero);
            gunT.localScale = Vector3.one * 0.8f;
            BuildGunModel(p, gunT, out Transform muzzle, out Transform eject, out MuzzleFlash flash);
            MachineGun gun = gunT.gameObject.AddComponent<MachineGun>();

            Set(controller, "input", input);
            Set(controller, "cameraPivot", pivot);
            Set(controller, "weapon", gun);
            Set(motion, "controller", controller);
            Set(motion, "input", input);
            Set(gun, "aimOrigin", camT);
            Set(gun, "muzzle", muzzle);
            Set(gun, "ejectionPort", eject);
            Set(gun, "muzzleFlash", flash);
            Set(gun, "viewmodel", motion);
        }

        static void BuildGunModel(AssetFactory.Palette p, Transform gun, out Transform muzzle, out Transform eject, out MuzzleFlash flash)
        {
            void Part(PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material m, Vector3 euler = default)
            {
                Transform t = Prim(type, name, gun, pos, scale, m, local: true);
                t.localRotation = Quaternion.Euler(euler);
                MeshRenderer r = t.GetComponent<MeshRenderer>();
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }

            Part(PrimitiveType.Cube, "Body", new Vector3(0f, 0f, 0.04f), new Vector3(0.09f, 0.11f, 0.36f), p.GunBody);
            Part(PrimitiveType.Cube, "TopRail", new Vector3(0f, 0.068f, 0.02f), new Vector3(0.035f, 0.03f, 0.22f), p.GunAccent);
            Part(PrimitiveType.Cube, "Shroud", new Vector3(0f, 0.012f, 0.3f), new Vector3(0.075f, 0.075f, 0.2f), p.GunDark);
            Part(PrimitiveType.Cylinder, "Barrel", new Vector3(0f, 0.012f, 0.47f), new Vector3(0.034f, 0.1f, 0.034f), p.GunDark, new Vector3(90f, 0f, 0f));
            Part(PrimitiveType.Cylinder, "MuzzleRing", new Vector3(0f, 0.012f, 0.57f), new Vector3(0.052f, 0.018f, 0.052f), p.GunAccent, new Vector3(90f, 0f, 0f));
            Part(PrimitiveType.Cube, "Magazine", new Vector3(0f, -0.1f, 0.1f), new Vector3(0.055f, 0.14f, 0.08f), p.GunAccent, new Vector3(12f, 0f, 0f));
            Part(PrimitiveType.Cube, "Grip", new Vector3(0f, -0.09f, -0.09f), new Vector3(0.055f, 0.12f, 0.065f), p.GunDark, new Vector3(-16f, 0f, 0f));
            Part(PrimitiveType.Cube, "Stock", new Vector3(0f, -0.01f, -0.2f), new Vector3(0.07f, 0.09f, 0.12f), p.GunBody);
            Part(PrimitiveType.Cube, "Sight", new Vector3(0f, 0.095f, 0.12f), new Vector3(0.02f, 0.03f, 0.02f), p.GunDark);

            muzzle = Child(gun, "Muzzle", new Vector3(0f, 0.012f, 0.6f));
            eject = Child(gun, "EjectionPort", new Vector3(0.05f, 0.04f, 0.16f));

            Transform flashRoot = Child(muzzle, "MuzzleFlash", Vector3.zero);
            var front = FlashSprite(p, flashRoot, "Front", new Vector3(0f, 0f, 0.06f), Quaternion.identity, new Vector3(0.32f, 0.32f, 1f));
            var side = FlashSprite(p, flashRoot, "Side", new Vector3(0f, 0f, 0.14f), Quaternion.Euler(0f, 90f, 0f), new Vector3(0.42f, 0.16f, 1f));

            var lightGo = new GameObject("FlashLight");
            lightGo.transform.SetParent(flashRoot, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.05f, 0.1f);
            Light l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.72f, 0.4f);
            l.range = 7f;
            l.intensity = 0f;
            l.shadows = LightShadows.None;

            flash = flashRoot.gameObject.AddComponent<MuzzleFlash>();
            SetArray(flash, "sprites", new Object[] { front, side });
            Set(flash, "flashLight", l);
        }

        static Renderer FlashSprite(AssetFactory.Palette p, Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = p.FlashQuad;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = p.MuzzleFlash;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        // ------------------------------------------------------------------ systems

        static void BuildSystems(AssetFactory.Palette p)
        {
            var game = new GameObject("Game");
            game.AddComponent<Game>();
            game.AddComponent<HitStopController>();

            var enemiesGo = new GameObject("Enemies");
            EnemySystem enemies = enemiesGo.AddComponent<EnemySystem>();
            Set(enemies, "robotMesh", p.Robot);
            Set(enemies, "flashMaterial", p.RobotFlash);
            string[] names = { "Pink", "Aqua", "Yellow", "Lime" };
            var so = new SerializedObject(enemies);
            SerializedProperty variants = so.FindProperty("variants");
            variants.arraySize = p.RobotVariants.Length;
            for (int i = 0; i < p.RobotVariants.Length; i++)
            {
                SerializedProperty v = variants.GetArrayElementAtIndex(i);
                v.FindPropertyRelative("Name").stringValue = names[i];
                v.FindPropertyRelative("DebrisColor").colorValue = p.RobotColors[i];
                SerializedProperty mats = v.FindPropertyRelative("Materials");
                mats.arraySize = p.RobotVariants[i].Length;
                for (int k = 0; k < p.RobotVariants[i].Length; k++)
                    mats.GetArrayElementAtIndex(k).objectReferenceValue = p.RobotVariants[i][k];
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            var wavesGo = new GameObject("Waves");
            WaveSpawner spawner = wavesGo.AddComponent<WaveSpawner>();
            Set(spawner, "enemies", enemies);

            var fxGo = new GameObject("Fx");
            FxSystem fx = fxGo.AddComponent<FxSystem>();
            Set(fx, "additive", p.FxAdditive);
            Set(fx, "alphaBlended", p.FxAlpha);
            Set(fx, "litOpaque", p.FxLit);
            Set(fx, "debrisMesh", Resources.GetBuiltinResource<Mesh>("Cube.fbx"));
            Set(fx, "shellMesh", Resources.GetBuiltinResource<Mesh>("Cylinder.fbx"));
            Set(fx, "confettiMesh", Resources.GetBuiltinResource<Mesh>("Quad.fbx"));

            var audioGo = new GameObject("Audio");
            SfxPlayer sfx = audioGo.AddComponent<SfxPlayer>();
            sfx.Shot.Clips = Clips("sfx_shot_0", "sfx_shot_1", "sfx_shot_2");
            sfx.Hit.Clips = Clips("sfx_hit_0", "sfx_hit_1", "sfx_hit_2");
            sfx.Explode.Clips = Clips("sfx_explode_0", "sfx_explode_1", "sfx_explode_2");
            sfx.KillPop.Clips = Clips("sfx_kill_pop");
            sfx.Shell.Clips = Clips("sfx_shell_0", "sfx_shell_1", "sfx_shell_2");
            sfx.Hurt.Clips = Clips("sfx_hurt");
            sfx.WaveStart.Clips = Clips("sfx_wave_start");
            sfx.GameOver.Clips = Clips("sfx_game_over");
            EditorUtility.SetDirty(sfx);
        }

        static AudioClip[] Clips(params string[] names)
        {
            return names.Select(n =>
            {
                string path = $"{AssetFactory.AudioDir}/{n}.wav";
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) throw new InvalidOperationException($"Missing audio clip {path}. Run Tools/Audio/generate_sfx.py.");
                return clip;
            }).ToArray();
        }

        // ------------------------------------------------------------------ HUD

        static void BuildHud(AssetFactory.Palette p)
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var canvasGo = new GameObject("HUD");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            Hud hud = canvasGo.AddComponent<Hud>();
            RectTransform root = (RectTransform)canvasGo.transform;

            // Damage vignette (full screen, under everything else).
            Image vignette = Img(root, "DamageVignette", p.VignetteSprite, new Color(1f, 1f, 1f, 0f));
            Stretch(vignette.rectTransform);

            // Crosshair.
            RectTransform cross = UiRect(root, "Crosshair", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var bars = new RectTransform[4];
            Vector2[] sizes = { new Vector2(3f, 11f), new Vector2(3f, 11f), new Vector2(11f, 3f), new Vector2(11f, 3f) };
            string[] barNames = { "Up", "Down", "Left", "Right" };
            for (int i = 0; i < 4; i++)
            {
                Image bar = Img(cross, barNames[i], p.WhiteSprite, Color.white);
                bar.rectTransform.sizeDelta = sizes[i];
                AddOutline(bar.gameObject, 1f);
                bars[i] = bar.rectTransform;
            }
            Image dot = Img(cross, "Dot", p.WhiteSprite, Color.white);
            dot.rectTransform.sizeDelta = new Vector2(3f, 3f);
            AddOutline(dot.gameObject, 1f);

            RectTransform hitRoot = UiRect(cross, "HitMarker", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CanvasGroup hitGroup = hitRoot.gameObject.AddComponent<CanvasGroup>();
            var hitImages = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                float sx = i % 2 == 0 ? 1f : -1f;
                float sy = i < 2 ? 1f : -1f;
                Image h = Img(hitRoot, $"Tick{i}", p.WhiteSprite, Color.white);
                h.rectTransform.sizeDelta = new Vector2(3f, 13f);
                h.rectTransform.anchoredPosition = new Vector2(12f * sx, 12f * sy);
                h.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f * sx * sy);
                AddOutline(h.gameObject, 1f);
                hitImages[i] = h;
            }

            // Health (bottom-left).
            RectTransform hp = UiRect(root, "Health", new Vector2(0f, 0f), new Vector2(60f, 56f), new Vector2(460f, 30f), new Vector2(0f, 0f));
            Image hpBack = Img(hp, "Back", p.WhiteSprite, new Color(0.05f, 0.02f, 0.1f, 0.6f));
            Stretch(hpBack.rectTransform, -4f);
            Image ghost = Img(hp, "Ghost", p.WhiteSprite, new Color(1f, 1f, 1f, 0.55f));
            Stretch(ghost.rectTransform);
            Filled(ghost);
            Image fill = Img(hp, "Fill", p.WhiteSprite, new Color(0.5f, 0.95f, 0.4f));
            Stretch(fill.rectTransform);
            Filled(fill);
            Text hpLabel = Txt(hp, "Label", font, "HP", 30, TextAnchor.LowerLeft, Color.white);
            hpLabel.rectTransform.anchorMin = hpLabel.rectTransform.anchorMax = new Vector2(0f, 1f);
            hpLabel.rectTransform.pivot = new Vector2(0f, 0f);
            hpLabel.rectTransform.anchoredPosition = new Vector2(0f, 8f);
            hpLabel.rectTransform.sizeDelta = new Vector2(120f, 40f);
            Text hpValue = Txt(hp, "Value", font, "100", 26, TextAnchor.MiddleRight, Color.white);
            Stretch(hpValue.rectTransform, -10f);

            // Kills (top-right).
            RectTransform kills = UiRect(root, "Kills", new Vector2(1f, 1f), new Vector2(-160f, -130f), new Vector2(260f, 110f));
            Text killsLabel = Txt(kills, "Label", font, "KILLS", 28, TextAnchor.UpperCenter, new Color(1f, 0.85f, 0.3f));
            killsLabel.rectTransform.anchoredPosition = new Vector2(0f, 62f);
            killsLabel.rectTransform.sizeDelta = new Vector2(260f, 40f);
            Text killsValue = Txt(kills, "Value", font, "0", 84, TextAnchor.MiddleCenter, Color.white);
            killsValue.rectTransform.sizeDelta = new Vector2(260f, 110f);

            // Wave label (top-center) and banner.
            Text wave = Txt(root, "Wave", font, "", 34, TextAnchor.UpperCenter, Color.white);
            wave.rectTransform.anchorMin = wave.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            wave.rectTransform.pivot = new Vector2(0.5f, 1f);
            wave.rectTransform.anchoredPosition = new Vector2(0f, -36f);
            wave.rectTransform.sizeDelta = new Vector2(400f, 50f);

            RectTransform bannerRoot = UiRect(root, "WaveBanner", new Vector2(0.5f, 0.5f), new Vector2(0f, 220f), new Vector2(1000f, 160f));
            CanvasGroup bannerGroup = bannerRoot.gameObject.AddComponent<CanvasGroup>();
            Text banner = Txt(bannerRoot, "Text", font, "WAVE 1", 120, TextAnchor.MiddleCenter, new Color(1f, 0.86f, 0.3f));
            Stretch(banner.rectTransform);
            AddOutline(banner.gameObject, 4f, new Color(0.45f, 0.08f, 0.25f, 1f));

            // Message overlay (start / pause / game over).
            RectTransform msg = UiRect(root, "Message", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Stretch(msg);
            CanvasGroup msgGroup = msg.gameObject.AddComponent<CanvasGroup>();
            Image dim = Img(msg, "Dim", p.WhiteSprite, new Color(0.05f, 0.02f, 0.12f, 0.6f));
            Stretch(dim.rectTransform);
            Text title = Txt(msg, "Title", font, "BUPPA FES", 150, TextAnchor.MiddleCenter, new Color(1f, 0.86f, 0.3f));
            title.rectTransform.sizeDelta = new Vector2(1600f, 200f);
            title.rectTransform.anchoredPosition = new Vector2(0f, 110f);
            AddOutline(title.gameObject, 5f, new Color(0.55f, 0.1f, 0.3f, 1f));
            Text body = Txt(msg, "Body", font, "", 34, TextAnchor.UpperCenter, Color.white);
            body.rectTransform.sizeDelta = new Vector2(1600f, 300f);
            body.rectTransform.anchoredPosition = new Vector2(0f, -110f);
            body.lineSpacing = 1.15f;

            Text fps = Txt(root, "Fps", font, "", 22, TextAnchor.UpperLeft, new Color(0.8f, 1f, 0.8f));
            fps.rectTransform.anchorMin = fps.rectTransform.anchorMax = new Vector2(0f, 1f);
            fps.rectTransform.pivot = new Vector2(0f, 1f);
            fps.rectTransform.anchoredPosition = new Vector2(16f, -12f);
            fps.rectTransform.sizeDelta = new Vector2(600f, 30f);

            SetArray(hud, "crosshairBars", bars.Cast<Object>().ToArray());
            Set(hud, "hitMarker", hitGroup);
            SetArray(hud, "hitMarkerImages", hitImages.Cast<Object>().ToArray());
            Set(hud, "healthFill", fill);
            Set(hud, "healthGhost", ghost);
            Set(hud, "healthText", hpValue);
            Set(hud, "damageVignette", vignette);
            Set(hud, "killsText", killsValue);
            Set(hud, "killsPunch", kills);
            Set(hud, "waveText", wave);
            Set(hud, "bannerText", banner);
            Set(hud, "bannerGroup", bannerGroup);
            Set(hud, "messageGroup", msgGroup);
            Set(hud, "messageTitle", title);
            Set(hud, "messageBody", body);
            Set(hud, "fpsText", fps);

            var hpGradient = new Gradient();
            hpGradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.25f, 0.3f), 0f), new GradientColorKey(new Color(1f, 0.8f, 0.25f), 0.4f), new GradientColorKey(new Color(0.5f, 0.95f, 0.4f), 0.75f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            var hso = new SerializedObject(hud);
            hso.FindProperty("healthColors").gradientValue = hpGradient;
            hso.ApplyModifiedPropertiesWithoutUndo();
        }

        // ------------------------------------------------------------------ helpers

        static Transform Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool local = false)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            if (local) go.transform.localPosition = pos;
            else go.transform.position = pos;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        static Transform Child(Transform parent, string name, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        static RectTransform UiRect(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot ?? new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        static Image Img(Transform parent, string name, Sprite sprite, Color color)
        {
            RectTransform rt = UiRect(parent, name, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f));
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        static Text Txt(Transform parent, string name, Font font, string text, int size, TextAnchor align, Color color)
        {
            RectTransform rt = UiRect(parent, name, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300f, 60f));
            Text t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = FontStyle.Bold;
            t.alignment = align;
            t.color = color;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            AddOutline(rt.gameObject, 2f);
            return t;
        }

        static void AddOutline(GameObject go, float distance, Color? color = null)
        {
            Outline o = go.GetComponent<Outline>();
            if (o == null) o = go.AddComponent<Outline>();
            o.effectColor = color ?? new Color(0.05f, 0.02f, 0.1f, 0.85f);
            o.effectDistance = new Vector2(distance, -distance);
        }

        static void Stretch(RectTransform rt, float inset = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            // Positive inset shrinks, negative grows.
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }

        static void Filled(Image img)
        {
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillOrigin = (int)Image.OriginHorizontal.Left;
            img.fillAmount = 1f;
        }

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null) throw new InvalidOperationException($"{target.GetType().Name}.{field} not found");
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null || !prop.isArray) throw new InvalidOperationException($"{target.GetType().Name}.{field} is not an array");
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
