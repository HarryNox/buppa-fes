using System;
using System.IO;
using System.Linq;
using BuppaFes.Combat;
using BuppaFes.Festival;
using BuppaFes.Music;
using BuppaFes.Scoring;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BuppaFes.Editor
{
    /// <summary>
    /// The M1 festival layer of the generated scene: matsuri gauge / combo / fever / matsuri bomb
    /// (director, bomb, effects, sounds, fever grade), the music player, the festival HUD and the
    /// result screen. Called by <see cref="SceneBuilder.Build"/> after the weapons exist; kept in its
    /// own file so festival, weapon and enemy work touch different code.
    /// </summary>
    public static class FestivalSceneBuilder
    {
        const string LibraryAudio = AssetFactory.AudioDir + "/Library";
        static readonly Color Gold = new Color(1f, 0.82f, 0.3f);
        static readonly Color OutlineDark = new Color(0.3f, 0.05f, 0.2f, 1f);

        public static void Build(AssetFactory.Palette p)
        {
            ConfigureMusicImport();

            WeaponArsenal arsenal = Object.FindAnyObjectByType<WeaponArsenal>();
            if (arsenal == null) throw new InvalidOperationException("FestivalSceneBuilder needs the weapons built first");

            // ---------------------------------------------------------------- systems
            var root = new GameObject("Festival");
            FestivalDirector director = root.AddComponent<FestivalDirector>();
            MatsuriBomb bomb = root.AddComponent<MatsuriBomb>();
            FestivalAudio audio = root.AddComponent<FestivalAudio>();

            var fxGo = new GameObject("FestivalFx");
            fxGo.transform.SetParent(root.transform, false);
            FestivalFx fx = fxGo.AddComponent<FestivalFx>();
            Set(fx, "additive", p.FxAdditive);
            Set(fx, "ring", LoadMaterial("M_FxRing"));
            Set(fx, "glitter", LoadMaterial("M_FxSparkle"));
            Set(fx, "litOpaque", p.FxLit);
            Set(fx, "confettiMesh", Resources.GetBuiltinResource<Mesh>("Quad.fbx"));
            Set(fx, "flatQuad", p.FlashQuad);

            audio.ComboSteps = Clips("sfx_combo_step_01", "sfx_combo_step_02", "sfx_combo_step_03", "sfx_combo_step_04",
                "sfx_combo_step_05", "sfx_combo_step_06", "sfx_combo_step_07", "sfx_combo_step_08");
            audio.Jingles = Clips("sfx_jingle_kill_01", "sfx_jingle_kill_02", "sfx_jingle_kill_03");
            audio.GaugeFull = Clip("sfx_gauge_full_01");
            audio.Bomb = Clip("sfx_bomb_matsuri_01");
            audio.FeverStart = Clip("sfx_fever_start_01");
            audio.HighScore = Clip("sfx_event_highscore_01");
            audio.Deny = Clip("sfx_ui_back_01");
            audio.Tick = Clip("sfx_ui_cursor_01");
            audio.Confirm = Clip("sfx_ui_select_01");
            EditorUtility.SetDirty(audio);

            Set(bomb, "fx", fx);
            Set(bomb, "festivalAudio", audio);

            var feverGo = new GameObject("FeverVolume");
            feverGo.transform.SetParent(root.transform, false);
            Volume volume = feverGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            volume.weight = 0f;
            volume.sharedProfile = BuildFeverProfile();
            FeverLook look = feverGo.AddComponent<FeverLook>();

            var musicGo = new GameObject("Music");
            MusicPlayer music = musicGo.AddComponent<MusicPlayer>();
            SetTrack(music, "title", "bgm_title", 120f);
            SetTrack(music, "battle", "bgm_battle_normal", 150f);
            SetTrack(music, "fever", "bgm_battle_fever", 168f);
            SetTrack(music, "boss", "bgm_boss", 140f);
            SetTrack(music, "result", "bgm_result", 100f);

            Set(director, "bomb", bomb);
            Set(director, "festivalAudio", audio);
            Set(director, "fx", fx);
            Set(director, "feverLook", look);
            Set(director, "music", music);
            Set(director, "arsenal", arsenal);

            // ---------------------------------------------------------------- HUD + result
            Font font = UiFonts.Body;
            Sprite frame = BuildFeverFrameSprite();
            BuildHud(p, font, frame, director);
            BuildCenterBanners(font);
            BuildResult(p, font, director);
        }

        // ------------------------------------------------------------------ audio import

        /// <summary>BGM: compressed in memory (no long decode when the scene loads, sample-accurate
        /// seeking for the tempo switch) and preloaded with the scene.</summary>
        static void ConfigureMusicImport()
        {
            foreach (string name in new[] { "bgm_title", "bgm_battle_normal", "bgm_battle_fever", "bgm_boss", "bgm_result" })
            {
                string path = $"{LibraryAudio}/{name}.ogg";
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) throw new InvalidOperationException($"Missing music {path}");
                AudioImporterSampleSettings s = importer.defaultSampleSettings;
                bool battle = name.StartsWith("bgm_battle", StringComparison.Ordinal);
                if (s.loadType == AudioClipLoadType.CompressedInMemory && s.preloadAudioData == battle) continue;
                s.loadType = AudioClipLoadType.CompressedInMemory;
                s.preloadAudioData = battle; // the battle pair must be instant; the rest load on demand
                importer.defaultSampleSettings = s;
                importer.SaveAndReimport();
            }
        }

        static void SetTrack(MusicPlayer music, string field, string clip, float bpm)
        {
            var so = new SerializedObject(music);
            SerializedProperty t = so.FindProperty(field);
            if (t == null) throw new InvalidOperationException($"MusicPlayer.{field} not found");
            t.FindPropertyRelative("Clip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>($"{LibraryAudio}/{clip}.ogg");
            t.FindPropertyRelative("Bpm").floatValue = bpm;
            t.FindPropertyRelative("BeatsPerBar").intValue = 4;
            t.FindPropertyRelative("Volume").floatValue = 1f;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (t.FindPropertyRelative("Clip").objectReferenceValue == null) throw new InvalidOperationException($"Missing music {clip}");
        }

        // ------------------------------------------------------------------ fever grade

        static VolumeProfile BuildFeverProfile()
        {
            string path = $"{AssetFactory.SettingsDir}/FeverVolumeProfile.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            // Warm the picture towards gold but keep the night, the robots and the crosshair
            // readable: a strong gold filter or gold bloom turns the whole frame into one yellow
            // smear (M1 screenshot), so the gold is a light warm shift, a slightly hotter bloom on
            // what already glows, and a gold rim at the screen edges that leaves the centre clear.
            WhiteBalance white = profile.Add<WhiteBalance>(true);
            white.temperature.Override(14f);
            white.tint.Override(3f);

            ColorAdjustments color = profile.Add<ColorAdjustments>(true);
            color.colorFilter.Override(new Color(1f, 0.97f, 0.9f));
            color.postExposure.Override(0f);
            color.saturation.Override(14f);
            color.contrast.Override(12f);

            Bloom bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.95f);
            bloom.scatter.Override(0.55f);
            bloom.tint.Override(new Color(1f, 0.88f, 0.62f));

            Vignette vignette = profile.Add<Vignette>(true);
            vignette.color.Override(new Color(1f, 0.6f, 0.1f));
            vignette.intensity.Override(0.24f);
            vignette.smoothness.Override(0.42f);

            foreach (VolumeComponent c in profile.components)
            {
                c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(c, profile);
            }
            EditorUtility.SetDirty(profile);
            return profile;
        }

        /// <summary>White glow along the screen edges (tinted gold by the HUD).</summary>
        static Sprite BuildFeverFrameSprite()
        {
            string path = $"{AssetFactory.TexturesDir}/T_FeverFrame.png";
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                // Rounded-rectangle distance to the edge: bright rim, soft falloff inward.
                float edge = Mathf.Pow(Mathf.Pow(Mathf.Abs(u), 6f) + Mathf.Pow(Mathf.Abs(v), 6f), 1f / 6f);
                float a = Mathf.Clamp01((edge - 0.72f) / 0.28f);
                pixels[y * size + x] = new Color(1f, 1f, 1f, a * a);
            }
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            var spriteSettings = new TextureImporterSettings();
            importer.ReadTextureSettings(spriteSettings);
            spriteSettings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(spriteSettings);
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null) throw new System.InvalidOperationException($"{path} did not import as a sprite");
            return sprite;
        }

        // ------------------------------------------------------------------ HUD

        static void BuildHud(AssetFactory.Palette p, Font font, Sprite frame, FestivalDirector director)
        {
            RectTransform canvas = Canvas("FestivalHUD", 11);
            CanvasGroup rootGroup = canvas.gameObject.AddComponent<CanvasGroup>();
            rootGroup.blocksRaycasts = false;
            rootGroup.interactable = false;
            FestivalHud hud = canvas.gameObject.AddComponent<FestivalHud>();

            // Full-screen layers first (under the text).
            Image gold = Img(canvas, "FeverFrame", frame, new Color(Gold.r, Gold.g, Gold.b, 0f));
            Stretch(gold.rectTransform);
            Image flash = Img(canvas, "BombFlash", p.WhiteSprite, new Color(1f, 1f, 1f, 0f));
            Stretch(flash.rectTransform);

            // Score (top left).
            RectTransform score = Rect(canvas, "Score", new Vector2(0f, 1f), new Vector2(60f, -36f), new Vector2(460f, 150f), new Vector2(0f, 1f));
            Text scoreLabel = Txt(score, "Label", font, "スコア", 28, TextAnchor.UpperLeft, Gold);
            TopLeft(scoreLabel.rectTransform, new Vector2(0f, 0f), new Vector2(200f, 36f));
            RectTransform scoreRow = Rect(score, "Digits", new Vector2(0f, 1f), new Vector2(0f, -34f), new Vector2(8 * 46f, 76f), new Vector2(0f, 1f));
            ScoreDigits scoreDigits = Digits(scoreRow, font, 8, 46f, 68, Color.white);
            Text hiLabel = Txt(score, "HiLabel", font, "最高", 24, TextAnchor.MiddleLeft, Color.white);
            TopLeft(hiLabel.rectTransform, new Vector2(0f, -112f), new Vector2(120f, 30f));
            RectTransform hiRow = Rect(score, "HiDigits", new Vector2(0f, 1f), new Vector2(110f, -110f), new Vector2(8 * 20f, 34f), new Vector2(0f, 1f));
            ScoreDigits hiDigits = Digits(hiRow, font, 8, 20f, 28, Color.white);

            // Combo (right middle).
            RectTransform combo = Rect(canvas, "Combo", new Vector2(1f, 0.5f), new Vector2(-190f, 90f), new Vector2(300f, 260f));
            CanvasGroup comboGroup = combo.gameObject.AddComponent<CanvasGroup>();
            RectTransform comboPunch = Rect(combo, "Punch", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300f, 260f));
            Text comboLabel = Txt(comboPunch, "Label", font, "コンボ", 30, TextAnchor.MiddleCenter, Gold);
            Place(comboLabel.rectTransform, new Vector2(0f, 100f), new Vector2(300f, 40f));
            Text comboValue = Txt(comboPunch, "Value", font, "0", 118, TextAnchor.MiddleCenter, Color.white);
            Place(comboValue.rectTransform, new Vector2(0f, 22f), new Vector2(300f, 130f));
            Outline(comboValue.gameObject, 4f, OutlineDark);
            Text mult = Txt(comboPunch, "Multiplier", font, "×1", 54, TextAnchor.MiddleCenter, Color.white);
            Place(mult.rectTransform, new Vector2(0f, -66f), new Vector2(300f, 64f));
            Outline(mult.gameObject, 3f, OutlineDark);
            Image holdBack = Img(combo, "HoldBack", p.WhiteSprite, new Color(0.05f, 0.02f, 0.1f, 0.6f));
            Place(holdBack.rectTransform, new Vector2(0f, -112f), new Vector2(220f, 12f));
            Image hold = Img(holdBack.rectTransform, "Hold", p.WhiteSprite, Color.white);
            Inset(hold.rectTransform, 2f);
            Filled(hold);

            // Fever tag + timer (under the combo).
            RectTransform feverTag = Rect(canvas, "FeverTag", new Vector2(1f, 0.5f), new Vector2(-190f, -80f), new Vector2(300f, 80f));
            CanvasGroup feverTagGroup = feverTag.gameObject.AddComponent<CanvasGroup>();
            Text feverTagText = Txt(feverTag, "Text", font, "フィーバー ×2", 44, TextAnchor.MiddleCenter, Gold);
            Place(feverTagText.rectTransform, new Vector2(0f, 14f), new Vector2(300f, 50f));
            Outline(feverTagText.gameObject, 3f, new Color(0.55f, 0.2f, 0.02f, 1f));
            Image feverBack = Img(feverTag, "TimerBack", p.WhiteSprite, new Color(0.05f, 0.02f, 0.1f, 0.6f));
            Place(feverBack.rectTransform, new Vector2(0f, -22f), new Vector2(240f, 14f));
            Image feverFill = Img(feverBack.rectTransform, "Fill", p.WhiteSprite, Gold);
            Inset(feverFill.rectTransform, 2f);
            Filled(feverFill);

            // Matsuri gauge (bottom center).
            RectTransform gauge = Rect(canvas, "MatsuriGauge", new Vector2(0.5f, 0f), new Vector2(0f, 62f), new Vector2(720f, 30f));
            Image gaugeGlow = Img(gauge, "Glow", p.WhiteSprite, new Color(1f, 0.9f, 0.6f, 0f));
            Inset(gaugeGlow.rectTransform, -8f);
            Image gaugeBack = Img(gauge, "Back", p.WhiteSprite, new Color(0.05f, 0.02f, 0.1f, 0.75f));
            Inset(gaugeBack.rectTransform, -4f);
            Image gaugeFill = Img(gauge, "Fill", p.WhiteSprite, Color.white);
            Inset(gaugeFill.rectTransform, 0f);
            Filled(gaugeFill);
            for (int i = 1; i < 4; i++)
            {
                Image tick = Img(gauge, $"Tick{i}", p.WhiteSprite, new Color(0.05f, 0.02f, 0.1f, 0.6f));
                tick.rectTransform.anchorMin = tick.rectTransform.anchorMax = new Vector2(i / 4f, 0.5f);
                tick.rectTransform.sizeDelta = new Vector2(3f, 30f);
            }
            Text gaugeLabel = Txt(gauge, "Label", font, "祭りゲージ", 30, TextAnchor.LowerLeft, Color.white);
            gaugeLabel.rectTransform.anchorMin = gaugeLabel.rectTransform.anchorMax = new Vector2(0f, 1f);
            gaugeLabel.rectTransform.pivot = new Vector2(0f, 0f);
            gaugeLabel.rectTransform.anchoredPosition = new Vector2(0f, 8f);
            gaugeLabel.rectTransform.sizeDelta = new Vector2(240f, 38f);
            RectTransform ready = Rect(gauge, "Ready", new Vector2(0.5f, 1f), new Vector2(0f, 84f), new Vector2(900f, 50f));
            CanvasGroup readyGroup = ready.gameObject.AddComponent<CanvasGroup>();
            Text readyText = Txt(ready, "Text", font, "", 40, TextAnchor.MiddleCenter, Color.white);
            Stretch(readyText.rectTransform);
            Outline(readyText.gameObject, 3f, OutlineDark);

            Set(hud, "director", director);
            Set(hud, "root", rootGroup);
            Set(hud, "scoreDigits", scoreDigits);
            Set(hud, "scorePunch", scoreRow);
            Set(hud, "hiDigits", hiDigits);
            Set(hud, "hiLabel", hiLabel);
            Set(hud, "comboGroup", comboGroup);
            Set(hud, "comboPunch", comboPunch);
            Set(hud, "comboText", comboValue);
            Set(hud, "multiplierText", mult);
            Set(hud, "comboHold", hold);
            Set(hud, "gaugeRoot", gauge);
            Set(hud, "gaugeFill", gaugeFill);
            Set(hud, "gaugeGlow", gaugeGlow);
            Set(hud, "gaugeLabel", gaugeLabel);
            Set(hud, "readyGroup", readyGroup);
            Set(hud, "readyText", readyText);
            Set(hud, "feverTagGroup", feverTagGroup);
            Set(hud, "feverTimerFill", feverFill);
            Set(hud, "goldFrame", gold);
            Set(hud, "bombFlash", flash);
        }

        // ------------------------------------------------------------------ headlines

        /// <summary>
        /// The one place headlines go (wave, boss, fever, bomb, combo milestones, weapon pickups):
        /// a big line above the crosshair and a small one below it, clear of the 3-2-1 countdown.
        /// </summary>
        static void BuildCenterBanners(Font font)
        {
            RectTransform canvas = Canvas("CenterBanners", 12);
            BuppaFes.UI.CenterBanners banners = canvas.gameObject.AddComponent<BuppaFes.UI.CenterBanners>();

            RectTransform big = Rect(canvas, "Big", new Vector2(0.5f, 0.5f), new Vector2(0f, 210f), new Vector2(1600f, 220f));
            CanvasGroup bigGroup = big.gameObject.AddComponent<CanvasGroup>();
            bigGroup.blocksRaycasts = false;
            Text bigText = Txt(big, "Text", font, "", 130, TextAnchor.MiddleCenter, Color.white);
            Stretch(bigText.rectTransform);
            Outline(bigText.gameObject, 7f, OutlineDark);

            RectTransform small = Rect(canvas, "Small", new Vector2(0.5f, 0.5f), new Vector2(0f, -205f), new Vector2(1600f, 110f));
            CanvasGroup smallGroup = small.gameObject.AddComponent<CanvasGroup>();
            smallGroup.blocksRaycasts = false;
            Text smallText = Txt(small, "Text", font, "", 72, TextAnchor.MiddleCenter, Color.white);
            Stretch(smallText.rectTransform);
            Outline(smallText.gameObject, 5f, OutlineDark);

            Set(banners, "area", canvas);
            Set(banners, "bigGroup", bigGroup);
            Set(banners, "bigText", bigText);
            Set(banners, "bigOutline", bigText.GetComponent<UnityEngine.UI.Outline>());
            Set(banners, "smallGroup", smallGroup);
            Set(banners, "smallText", smallText);
            Set(banners, "smallOutline", smallText.GetComponent<UnityEngine.UI.Outline>());
        }

        // ------------------------------------------------------------------ result

        static void BuildResult(AssetFactory.Palette p, Font font, FestivalDirector director)
        {
            RectTransform canvas = Canvas("ResultHUD", 20);
            CanvasGroup rootGroup = canvas.gameObject.AddComponent<CanvasGroup>();
            rootGroup.alpha = 0f;
            rootGroup.blocksRaycasts = false;
            rootGroup.interactable = false;
            ResultScreen screen = canvas.gameObject.AddComponent<ResultScreen>();

            Image dim = Img(canvas, "Dim", p.WhiteSprite, new Color(0.05f, 0.02f, 0.12f, 0f));
            Stretch(dim.rectTransform);

            RectTransform panel = Rect(canvas, "Panel", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1200f, 860f));
            Image panelBack = Img(panel, "Back", p.WhiteSprite, new Color(0.1f, 0.04f, 0.2f, 0.85f));
            Stretch(panelBack.rectTransform);
            Image border = Img(panel, "Border", p.WhiteSprite, Gold);
            Place(border.rectTransform, new Vector2(0f, 285f), new Vector2(1080f, 4f));

            Text title = Txt(panel, "Title", font, "リザルト", 104, TextAnchor.MiddleCenter, Gold);
            Place(title.rectTransform, new Vector2(0f, 350f), new Vector2(1000f, 120f));
            Outline(title.gameObject, 5f, new Color(0.55f, 0.1f, 0.3f, 1f));

            Text scoreLabel = Txt(panel, "ScoreLabel", font, "スコア", 40, TextAnchor.MiddleCenter, Color.white);
            Place(scoreLabel.rectTransform, new Vector2(0f, 240f), new Vector2(400f, 50f));
            RectTransform scoreRow = Rect(panel, "ScoreDigits", new Vector2(0.5f, 0.5f), new Vector2(0f, 145f), new Vector2(8 * 92f, 150f));
            ScoreDigits scoreDigits = Digits(scoreRow, font, 8, 92f, 140, Color.white);

            RectTransform record = Rect(panel, "NewRecord", new Vector2(0.5f, 0.5f), new Vector2(0f, 35f), new Vector2(620f, 90f));
            record.localRotation = Quaternion.Euler(0f, 0f, -4f);
            CanvasGroup recordGroup = record.gameObject.AddComponent<CanvasGroup>();
            Text recordText = Txt(record, "Text", font, "新記録！", 68, TextAnchor.MiddleCenter, Gold);
            Stretch(recordText.rectTransform);
            Outline(recordText.gameObject, 5f, new Color(0.6f, 0.05f, 0.2f, 1f));

            // Two columns of label (left-aligned) and value (right-aligned).
            RectTransform stats = Rect(panel, "Stats", new Vector2(0.5f, 0.5f), new Vector2(0f, -120f), new Vector2(960f, 200f));
            CanvasGroup statsGroup = stats.gameObject.AddComponent<CanvasGroup>();
            Text kills = StatRow(stats, font, "撃破数", -260f, 45f);
            Text wave = StatRow(stats, font, "ウェーブ", 260f, 45f);
            Text combo = StatRow(stats, font, "最大コンボ", -260f, -45f);
            Text bestLabel = Txt(stats, "BestLabel", font, "最高", 40, TextAnchor.MiddleLeft, Gold);
            ColumnCell(bestLabel.rectTransform, 260f - 200f, -45f, 0f);
            RectTransform bestRow = Rect(stats, "BestDigits", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(8 * 30f, 56f));
            ColumnCell(bestRow, 260f + 200f, -45f, 1f);
            bestRow.sizeDelta = new Vector2(8 * 30f, 56f);
            ScoreDigits bestDigits = Digits(bestRow, font, 8, 30f, 44, Color.white);

            RectTransform prompt = Rect(panel, "Prompt", new Vector2(0.5f, 0.5f), new Vector2(0f, -330f), new Vector2(1100f, 70f));
            CanvasGroup promptGroup = prompt.gameObject.AddComponent<CanvasGroup>();
            Text promptText = Txt(prompt, "Text", font, "クリック／A ボタンでもう一度", 44, TextAnchor.MiddleCenter, Color.white);
            Stretch(promptText.rectTransform);

            Set(screen, "director", director);
            Set(screen, "root", rootGroup);
            Set(screen, "panel", panel);
            Set(screen, "dim", dim);
            Set(screen, "scoreDigits", scoreDigits);
            Set(screen, "newRecordGroup", recordGroup);
            Set(screen, "newRecordText", recordText);
            Set(screen, "statsGroup", statsGroup);
            Set(screen, "killsValue", kills);
            Set(screen, "waveValue", wave);
            Set(screen, "comboValue", combo);
            Set(screen, "bestDigits", bestDigits);
            Set(screen, "promptGroup", promptGroup);
        }

        /// <summary>A stat in a 400-wide column centered on <paramref name="column"/>.</summary>
        static Text StatRow(RectTransform parent, Font font, string label, float column, float y)
        {
            Text l = Txt(parent, label + "Label", font, label, 40, TextAnchor.MiddleLeft, Gold);
            ColumnCell(l.rectTransform, column - 200f, y, 0f);
            Text v = Txt(parent, label + "Value", font, "0", 56, TextAnchor.MiddleRight, Color.white);
            ColumnCell(v.rectTransform, column + 200f, y, 1f);
            return v;
        }

        /// <summary>A 240×64 cell whose left (pivotX 0) or right (pivotX 1) edge sits at <paramref name="x"/>.</summary>
        static void ColumnCell(RectTransform rt, float x, float y, float pivotX)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(pivotX, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(240f, 64f);
        }

        // ------------------------------------------------------------------ helpers

        static RectTransform Canvas(string name, int order)
        {
            var go = new GameObject(name);
            go.layer = 5;
            Canvas c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = order;
            CanvasScaler scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // at least 1920x1080 both ways, so nothing overlaps on 4:3, 21:9 or tall windows
            return (RectTransform)go.transform;
        }

        static ScoreDigits Digits(RectTransform row, Font font, int count, float width, int fontSize, Color color)
        {
            ScoreDigits digits = row.gameObject.AddComponent<ScoreDigits>();
            var texts = new Text[count];
            for (int i = 0; i < count; i++)
            {
                Text t = Txt(row, $"D{i}", font, "0", fontSize, TextAnchor.MiddleCenter, color);
                t.rectTransform.anchorMin = new Vector2(0f, 0f);
                t.rectTransform.anchorMax = new Vector2(0f, 1f);
                t.rectTransform.pivot = new Vector2(0f, 0.5f);
                t.rectTransform.anchoredPosition = new Vector2(i * width, 0f);
                t.rectTransform.sizeDelta = new Vector2(width, 0f);
                texts[i] = t;
            }
            SetArray(digits, "digits", texts.Cast<Object>().ToArray());
            return digits;
        }

        static AudioClip Clip(string name)
        {
            string path = $"{LibraryAudio}/{name}.wav";
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null) throw new InvalidOperationException($"Missing audio clip {path}");
            return clip;
        }

        static AudioClip[] Clips(params string[] names) => names.Select(Clip).ToArray();

        static Material LoadMaterial(string name)
        {
            string path = $"{AssetFactory.MaterialsDir}/{name}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) throw new InvalidOperationException($"Missing material {path} (built by WeaponRigBuilder)");
            return m;
        }

        static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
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
            RectTransform rt = Rect(parent, name, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f));
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        static Text Txt(Transform parent, string name, Font font, string text, int size, TextAnchor align, Color color)
        {
            RectTransform rt = Rect(parent, name, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300f, 60f));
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
            Outline(rt.gameObject, 2f, null);
            return t;
        }

        static void Outline(GameObject go, float distance, Color? color)
        {
            UnityEngine.UI.Outline o = go.GetComponent<UnityEngine.UI.Outline>();
            if (o == null) o = go.AddComponent<UnityEngine.UI.Outline>();
            o.effectColor = color ?? new Color(0.05f, 0.02f, 0.1f, 0.85f);
            o.effectDistance = new Vector2(distance, -distance);
        }

        static void Stretch(RectTransform rt) => Inset(rt, 0f);

        /// <summary>Fill the parent, shrunk by <paramref name="inset"/> (negative grows).</summary>
        static void Inset(RectTransform rt, float inset)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }

        static void Place(RectTransform rt, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        static void TopLeft(RectTransform rt, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        static void Filled(Image img)
        {
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillOrigin = (int)Image.OriginHorizontal.Left;
            img.fillAmount = 0f;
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
