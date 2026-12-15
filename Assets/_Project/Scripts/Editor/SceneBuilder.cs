using System;
using System.Linq;
using BuppaFes.Arena;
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
    /// Builds the game scene from code: the night-festival arena (<see cref="ArenaSceneBuilder"/>),
    /// the player, the game systems and the HUD, then the weapons and the festival layer. Run from the menu (BuppaFes > Rebuild Game Scene) or in batch mode
    /// with -executeMethod BuppaFes.Editor.SceneBuilder.Build.
    /// Re-running overwrites Assets/_Project/Scenes/Game.unity.
    /// </summary>
    public static class SceneBuilder
    {
        public const string ScenePath = AssetFactory.Root + "/Scenes/Game.unity";

        const int IgnoreRaycastLayer = 2;

        [MenuItem("BuppaFes/Rebuild Game Scene")]
        public static void Build()
        {
            AssetFactory.EnsureFolder(AssetFactory.Root + "/Scenes");
            AssetFactory.Palette p = AssetFactory.BuildAll();
            ConfigureProject();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            ArenaLayout arena = ArenaSceneBuilder.Build(p);
            BuildVolume(p);
            BuildPlayer(p, arena.PlayerStart);
            BuildSystems(p);
            BuildHud(p);
            WeaponRigBuilder.Build(p);
            FestivalSceneBuilder.Build(p);
            MenuSceneBuilder.Build(p);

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

        // ------------------------------------------------------------------ post processing

        static void BuildVolume(AssetFactory.Palette p)
        {
            var volume = new GameObject("GlobalVolume");
            Volume v = volume.AddComponent<Volume>();
            v.isGlobal = true;
            v.sharedProfile = p.Volume;
        }

        // ------------------------------------------------------------------ player

        static void BuildPlayer(AssetFactory.Palette p, Pose start)
        {
            var player = new GameObject("Player");
            player.layer = IgnoreRaycastLayer;
            player.transform.SetPositionAndRotation(start.position + Vector3.up * 0.05f, start.rotation);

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
            // The backdrop reaches 244 m; the sky dome draws itself on the far plane.
            cam.farClipPlane = 300f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = ArenaSceneBuilder.NightFog;
            cam.allowMSAA = true;
            cam.allowHDR = true;
            camT.gameObject.AddComponent<AudioListener>();
            UniversalAdditionalCameraData camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = true;
            camData.renderShadows = true;

            // The guns themselves are added under the viewmodel by WeaponRigBuilder.
            Transform vm = Child(camT, "Viewmodel", new Vector3(0.18f, -0.17f, 0.32f));
            ViewmodelMotion motion = vm.gameObject.AddComponent<ViewmodelMotion>();

            Set(controller, "input", input);
            Set(controller, "cameraPivot", pivot);
            Set(motion, "controller", controller);
            Set(motion, "input", input);
        }

        // ------------------------------------------------------------------ systems

        static void BuildSystems(AssetFactory.Palette p)
        {
            var game = new GameObject("Game");
            game.AddComponent<Game>();
            game.AddComponent<HitStopController>();

            var enemiesGo = new GameObject("Enemies");
            EnemySystem enemies = enemiesGo.AddComponent<EnemySystem>();
            EnemyAssets.Configure(enemies, p.FlashQuad, p.SoftDot);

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
            sfx.Shot.Clips = Clips("Library/sfx_weapon_mg_01", "Library/sfx_weapon_mg_02", "Library/sfx_weapon_mg_03", "Library/sfx_weapon_mg_04", "Library/sfx_weapon_mg_05");
            sfx.Shot.Volume = 0.8f;
            sfx.Hit.Clips = Clips("sfx_hit_0", "sfx_hit_1", "sfx_hit_2");
            sfx.Explode.Clips = Clips("sfx_explode_0", "sfx_explode_1", "sfx_explode_2");
            sfx.KillPop.Clips = Clips("sfx_kill_pop");
            sfx.Shell.Clips = Clips("Library/sfx_shell_01", "Library/sfx_shell_02", "Library/sfx_shell_03", "Library/sfx_shell_04");
            sfx.Shell.Volume = 0.45f;
            sfx.Hurt.Clips = Clips("sfx_hurt");
            sfx.WaveStart.Clips = Clips("sfx_wave_start");
            sfx.GameOver.Clips = Clips("Library/sfx_event_gameover_01");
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
            Font font = UiFonts.Body;

            var canvasGo = new GameObject("HUD");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // at least 1920x1080 both ways, so nothing overlaps on 4:3, 21:9 or tall windows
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
            Text hpLabel = Txt(hp, "Label", font, "体力", 30, TextAnchor.LowerLeft, Color.white);
            hpLabel.rectTransform.anchorMin = hpLabel.rectTransform.anchorMax = new Vector2(0f, 1f);
            hpLabel.rectTransform.pivot = new Vector2(0f, 0f);
            hpLabel.rectTransform.anchoredPosition = new Vector2(0f, 8f);
            hpLabel.rectTransform.sizeDelta = new Vector2(120f, 40f);
            Text hpValue = Txt(hp, "Value", font, "100", 26, TextAnchor.MiddleRight, Color.white);
            Stretch(hpValue.rectTransform, -10f);

            // Kills (top-right).
            RectTransform kills = UiRect(root, "Kills", new Vector2(1f, 1f), new Vector2(-160f, -130f), new Vector2(260f, 110f));
            Text killsLabel = Txt(kills, "Label", font, "撃破数", 28, TextAnchor.UpperCenter, new Color(1f, 0.85f, 0.3f));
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

            // Boss health (top-center, under the wave label; hidden while no boss is on the ground).
            RectTransform bossRoot = UiRect(root, "BossBar", new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(760f, 24f));
            CanvasGroup bossGroup = bossRoot.gameObject.AddComponent<CanvasGroup>();
            bossGroup.alpha = 0f;
            bossGroup.interactable = bossGroup.blocksRaycasts = false;
            RectTransform bossShake = UiRect(bossRoot, "Shake", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Stretch(bossShake);
            Image bossBack = Img(bossShake, "Back", p.WhiteSprite, new Color(0.05f, 0.02f, 0.1f, 0.7f));
            Stretch(bossBack.rectTransform, -4f);
            Image bossGhost = Img(bossShake, "Ghost", p.WhiteSprite, new Color(1f, 0.92f, 0.75f, 0.9f));
            Stretch(bossGhost.rectTransform);
            Filled(bossGhost);
            Image bossFill = Img(bossShake, "Fill", p.WhiteSprite, new Color(1f, 0.3f, 0.25f));
            Stretch(bossFill.rectTransform);
            Filled(bossFill);
            for (int i = 1; i < 4; i++)
            {
                Image tick = Img(bossShake, $"Tick{i}", p.WhiteSprite, new Color(0.05f, 0.02f, 0.1f, 0.55f));
                tick.rectTransform.anchorMin = tick.rectTransform.anchorMax = new Vector2(i / 4f, 0.5f);
                tick.rectTransform.sizeDelta = new Vector2(3f, 24f);
            }
            Text bossLabel = Txt(bossShake, "Label", font, "ボス", 28, TextAnchor.LowerLeft, new Color(1f, 0.55f, 0.45f));
            bossLabel.rectTransform.anchorMin = bossLabel.rectTransform.anchorMax = new Vector2(0f, 1f);
            bossLabel.rectTransform.pivot = new Vector2(0f, 0f);
            bossLabel.rectTransform.anchoredPosition = new Vector2(0f, 6f);
            bossLabel.rectTransform.sizeDelta = new Vector2(200f, 38f);
            BossBar bossBar = bossRoot.gameObject.AddComponent<BossBar>();
            Set(bossBar, "group", bossGroup);
            Set(bossBar, "shakeRoot", bossShake);
            Set(bossBar, "fill", bossFill);
            Set(bossBar, "ghost", bossGhost);

            RectTransform bannerRoot = UiRect(root, "WaveBanner", new Vector2(0.5f, 0.5f), new Vector2(0f, 220f), new Vector2(1000f, 160f));
            CanvasGroup bannerGroup = bannerRoot.gameObject.AddComponent<CanvasGroup>();
            Text banner = Txt(bannerRoot, "Text", font, "ウェーブ 1", 120, TextAnchor.MiddleCenter, new Color(1f, 0.86f, 0.3f));
            Stretch(banner.rectTransform);
            AddOutline(banner.gameObject, 4f, new Color(0.45f, 0.08f, 0.25f, 1f));

            // Message overlay (start / pause / game over).
            RectTransform msg = UiRect(root, "Message", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Stretch(msg);
            CanvasGroup msgGroup = msg.gameObject.AddComponent<CanvasGroup>();
            Image dim = Img(msg, "Dim", p.WhiteSprite, new Color(0.05f, 0.02f, 0.12f, 0.6f));
            Stretch(dim.rectTransform);
            Text title = Txt(msg, "Title", font, "ぶっぱフェス", 150, TextAnchor.MiddleCenter, new Color(1f, 0.86f, 0.3f));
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
