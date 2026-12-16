using System;
using System.IO;
using System.Linq;
using BuppaFes.Festival;
using BuppaFes.Music;
using BuppaFes.Scoring;
using BuppaFes.UI;
using BuppaFes.UI.Menus;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BuppaFes.Editor
{
    /// <summary>
    /// The M2 way in and out of a run, added to the generated scene after the festival layer: title
    /// screen (with "ゲーム終了" and its yes/no question), first-run controls card, pause menu,
    /// settings screen, the result screen's "again / title" buttons, and the menu director with its sounds and the settings applier.
    /// Kept in its own file so menu work doesn't touch the other builders. Called by
    /// <see cref="SceneBuilder.Build"/>.
    /// </summary>
    public static class MenuSceneBuilder
    {
        static readonly Color Gold = new Color(1f, 0.82f, 0.3f);
        static readonly Color Ink = new Color(0.05f, 0.02f, 0.1f, 0.85f);
        static readonly Color DeepRed = new Color(0.55f, 0.08f, 0.22f, 1f);
        static readonly Color PanelColor = new Color(0.1f, 0.04f, 0.2f, 0.93f);
        static readonly Color DimColor = new Color(0.04f, 0.01f, 0.1f, 0.62f);
        static readonly Color Soft = new Color(0.82f, 0.78f, 0.92f);

        const int TitleOrder = 25;
        const int HowToOrder = 12;
        const int PauseOrder = 30;
        const int SettingsOrder = 31;
        const int QuitOrder = 32;

        public static void Build(AssetFactory.Palette p)
        {
            Font body = UiFonts.Body;
            Font display = UiFonts.Display;
            Sprite round = BuildRoundSprite();
            Sprite fade = BuildFadeSprite();

            UseFontWeightInsteadOfBold(body);

            var root = new GameObject("Menus");
            MenuDirector director = root.AddComponent<MenuDirector>();
            MenuSounds sounds = root.AddComponent<MenuSounds>();
            root.AddComponent<SettingsApplier>();
            SettingsMenu settingsMenu = root.AddComponent<SettingsMenu>();
            Set(sounds, "cursor", Clip("sfx_ui_cursor_01"));
            Set(sounds, "select", Clip("sfx_ui_select_01"));
            Set(sounds, "back", Clip("sfx_ui_back_01"));

            TitleScreen title = BuildTitle(p, body, display, round, fade);
            HowToPlay howTo = BuildHowToPlay(body, round);
            MenuPanel pause = BuildPause(p, body, display, round);
            MenuPanel settings = BuildSettings(p, body, display, round);
            MenuPanel quit = BuildQuitConfirm(p, body, display, round);
            ResultScreen result = Object.FindAnyObjectByType<ResultScreen>();
            if (result == null) throw new InvalidOperationException("MenuSceneBuilder needs the result screen built first");
            MenuPanel resultPanel = BuildResultButtons(result, body, round);

            Set(settingsMenu, "panel", settings);
            Set(settingsMenu, "sounds", sounds);
            Set(director, "title", title);
            Set(director, "pausePanel", pause);
            Set(director, "settings", settingsMenu);
            Set(director, "resultPanel", resultPanel);
            Set(director, "quitPanel", quit);
            Set(director, "resultScreen", result);
            Set(director, "howToPlay", howTo);
            Set(director, "sounds", sounds);
            Set(director, "music", Object.FindAnyObjectByType<MusicPlayer>());
        }

        /// <summary>
        /// The other builders ask for bold text (it was needed with the thin legacy font). The UI
        /// font is already ExtraBold, and Unity's synthetic bold on top of it smears small kana, so
        /// every text in that font is set back to the regular style.
        /// </summary>
        static void UseFontWeightInsteadOfBold(Font body)
        {
            foreach (Text t in Object.FindObjectsByType<Text>(FindObjectsInactive.Include))
            {
                if (t.font != body || t.fontStyle == FontStyle.Normal) continue;
                t.fontStyle = FontStyle.Normal;
                EditorUtility.SetDirty(t);
            }
        }

        // ------------------------------------------------------------------ title

        static TitleScreen BuildTitle(AssetFactory.Palette p, Font body, Font display, Sprite round, Sprite fade)
        {
            RectTransform canvas = Canvas("TitleUI", TitleOrder, out Canvas c);
            CanvasGroup group = canvas.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            TitleScreen title = canvas.gameObject.AddComponent<TitleScreen>();

            // Darken the bottom and the top a little so the text reads over the lanterns.
            Image bottom = Img(canvas, "ShadeBottom", fade, new Color(0.03f, 0.0f, 0.08f, 0.8f));
            bottom.rectTransform.anchorMin = new Vector2(0f, 0f);
            bottom.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            bottom.rectTransform.offsetMin = bottom.rectTransform.offsetMax = Vector2.zero;
            Image top = Img(canvas, "ShadeTop", fade, new Color(0.03f, 0.0f, 0.08f, 0.45f));
            top.rectTransform.anchorMin = new Vector2(0f, 0.7f);
            top.rectTransform.anchorMax = new Vector2(1f, 1f);
            top.rectTransform.offsetMin = top.rectTransform.offsetMax = Vector2.zero;
            top.rectTransform.localScale = new Vector3(1f, -1f, 1f);

            RectTransform logo = Rect(canvas, "Logo", new Vector2(0.5f, 0.5f), new Vector2(0f, 190f), new Vector2(1500f, 300f));
            Text logoText = Txt(logo, "Text", display, "ぶっぱフェス", 196, TextAnchor.MiddleCenter, Gold);
            Stretch(logoText.rectTransform);
            logoText.fontStyle = FontStyle.Normal;
            Outline(logoText.gameObject, 8f, DeepRed);
            Shadow shadow = logoText.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.08f, 0.01f, 0.12f, 0.9f);
            shadow.effectDistance = new Vector2(10f, -12f);
            Text latin = Txt(logo, "Latin", body, "B U P P A   F E S", 34, TextAnchor.MiddleCenter, new Color(1f, 0.93f, 0.7f));
            Place(latin.rectTransform, new Vector2(0f, -150f), new Vector2(900f, 50f));

            Text tagline = Txt(canvas, "Tagline", body, "考えるな、撃て。", 52, TextAnchor.MiddleCenter, Color.white);
            Place(tagline.rectTransform, new Vector2(0f, -20f), new Vector2(1200f, 70f));
            Outline(tagline.gameObject, 3f, Ink);

            RectTransform prompt = Rect(canvas, "Prompt", new Vector2(0.5f, 0.5f), new Vector2(0f, -235f), new Vector2(1100f, 90f));
            CanvasGroup promptGroup = prompt.gameObject.AddComponent<CanvasGroup>();
            Image promptBack = Img(prompt, "Back", round, new Color(0.05f, 0.02f, 0.12f, 0.72f));
            Sliced(promptBack);
            Inset(promptBack.rectTransform, 0f);
            Text promptText = Txt(prompt, "Text", body, "クリック／A ボタンでスタート", 54, TextAnchor.MiddleCenter, Color.white);
            Stretch(promptText.rectTransform);
            Outline(promptText.gameObject, 3f, Ink);

            Text hi = Txt(canvas, "HighScore", body, "ハイスコア  ─", 40, TextAnchor.MiddleCenter, Gold);
            Place(hi.rectTransform, new Vector2(0f, -340f), new Vector2(1000f, 56f));
            Outline(hi.gameObject, 3f, Ink);

            RectTransform settingsButton = Rect(canvas, "SettingsButton", new Vector2(1f, 0f), new Vector2(-48f, 44f), new Vector2(330f, 70f), new Vector2(1f, 0f));
            Image sBack = Img(settingsButton, "Back", round, new Color(0.05f, 0.02f, 0.12f, 0.7f));
            Sliced(sBack);
            Inset(sBack.rectTransform, 0f);
            Text sText = Txt(settingsButton, "Text", body, TitleScreen.SettingsLabelWithQuit, 34, TextAnchor.MiddleCenter, Color.white);
            Stretch(sText.rectTransform);

            // Above the settings button; TitleScreen hides it in the browser build (no quitting a tab).
            RectTransform quitButton = Rect(canvas, "QuitButton", new Vector2(1f, 0f), new Vector2(-48f, 130f), new Vector2(330f, 70f), new Vector2(1f, 0f));
            Image qBack = Img(quitButton, "Back", round, new Color(0.05f, 0.02f, 0.12f, 0.7f));
            Sliced(qBack);
            Inset(qBack.rectTransform, 0f);
            Text qText = Txt(quitButton, "Text", body, "ゲーム終了　Esc／B", 34, TextAnchor.MiddleCenter, Color.white);
            Stretch(qText.rectTransform);

            Text controls = Txt(canvas, "Controls", body, "移動 WASD・左スティック　　撃つ 左クリック・RT　　祭り爆弾 右クリック・LT", 26, TextAnchor.MiddleLeft, Soft);
            controls.rectTransform.anchorMin = controls.rectTransform.anchorMax = new Vector2(0f, 0f);
            controls.rectTransform.pivot = new Vector2(0f, 0f);
            controls.rectTransform.anchoredPosition = new Vector2(48f, 56f);
            controls.rectTransform.sizeDelta = new Vector2(1300f, 44f);

            Camera cam = Camera.main;
            if (cam == null) throw new InvalidOperationException("MenuSceneBuilder needs the player camera");
            Canvas[] hud =
            {
                Object.FindAnyObjectByType<Hud>()?.GetComponent<Canvas>(),
                Object.FindAnyObjectByType<FestivalHud>()?.GetComponent<Canvas>(),
            };

            Set(title, "root", group);
            Set(title, "canvas", c);
            Set(title, "logo", logo);
            Set(title, "promptGroup", promptGroup);
            Set(title, "highScoreText", hi);
            Set(title, "settingsButton", settingsButton);
            Set(title, "settingsLabel", sText);
            Set(title, "quitButton", quitButton);
            SetArray(title, "hud", hud.Where(h => h != null).Cast<Object>().ToArray());
            Set(title, "viewCamera", cam);
            return title;
        }

        // ------------------------------------------------------------------ how to play

        static HowToPlay BuildHowToPlay(Font body, Sprite round)
        {
            RectTransform canvas = Canvas("HowToPlayUI", HowToOrder, out Canvas c);
            CanvasGroup group = canvas.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            HowToPlay how = canvas.gameObject.AddComponent<HowToPlay>();

            RectTransform panel = Rect(canvas, "Panel", new Vector2(0f, 0.5f), new Vector2(0f, 40f), new Vector2(720f, 330f), new Vector2(0f, 0.5f));
            RectTransform inner = Rect(panel, "Inner", new Vector2(0f, 0.5f), new Vector2(44f, 0f), new Vector2(680f, 330f), new Vector2(0f, 0.5f));
            Image back = Img(inner, "Back", round, new Color(0.06f, 0.02f, 0.14f, 0.78f));
            Sliced(back);
            Inset(back.rectTransform, 0f);
            Image bar = Img(inner, "Accent", round, Gold);
            Sliced(bar);
            bar.rectTransform.anchorMin = new Vector2(0f, 0f);
            bar.rectTransform.anchorMax = new Vector2(0f, 1f);
            bar.rectTransform.pivot = new Vector2(0f, 0.5f);
            bar.rectTransform.offsetMin = new Vector2(0f, 14f);
            bar.rectTransform.offsetMax = new Vector2(10f, -14f);

            Text head = Txt(inner, "Title", body, "遊び方", 36, TextAnchor.MiddleLeft, Gold);
            TopLeft(head.rectTransform, new Vector2(36f, -18f), new Vector2(400f, 50f));

            string[] actions = { "移動", "撃つ", "祭り爆弾", "武器箱" };
            string[] keyboard = { "WASD", "左クリック（押しっぱなし）", "右クリック（ゲージ満タンで）", "触れると武器が変わる" };
            string[] gamepad = { "左スティック", "RT（押しっぱなし）", "LT（ゲージ満タンで）", "触れると武器が変わる" };
            var keys = new Text[4];
            for (int i = 0; i < 4; i++)
            {
                float y = -86f - i * 58f;
                Text a = Txt(inner, $"Action{i}", body, actions[i], 32, TextAnchor.MiddleLeft, Color.white);
                TopLeft(a.rectTransform, new Vector2(36f, y), new Vector2(170f, 50f));
                Text k = Txt(inner, $"Key{i}", body, keyboard[i], 30, TextAnchor.MiddleLeft, new Color(1f, 0.93f, 0.65f));
                TopLeft(k.rectTransform, new Vector2(196f, y), new Vector2(470f, 50f));
                keys[i] = k;
            }

            Set(how, "group", group);
            Set(how, "canvas", c);
            Set(how, "panel", panel);
            SetArray(how, "keys", keys.Cast<Object>().ToArray());
            SetStrings(how, "keyboardKeys", keyboard);
            SetStrings(how, "gamepadKeys", gamepad);
            c.enabled = false;
            return how;
        }

        // ------------------------------------------------------------------ pause

        static MenuPanel BuildPause(AssetFactory.Palette p, Font body, Font display, Sprite round)
        {
            RectTransform canvas = Canvas("PauseUI", PauseOrder, out Canvas c);
            CanvasGroup group = canvas.gameObject.AddComponent<CanvasGroup>();
            MenuPanel panel = canvas.gameObject.AddComponent<MenuPanel>();

            Image dim = Img(canvas, "Dim", p.WhiteSprite, DimColor);
            Stretch(dim.rectTransform);

            RectTransform box = Rect(canvas, "Box", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(700f, 640f));
            Image back = Img(box, "Back", round, PanelColor);
            Sliced(back);
            Inset(back.rectTransform, 0f);

            Text head = Txt(box, "Title", display, "一時停止", 92, TextAnchor.MiddleCenter, Gold);
            head.fontStyle = FontStyle.Normal;
            Place(head.rectTransform, new Vector2(0f, 222f), new Vector2(680f, 120f));
            Outline(head.gameObject, 5f, DeepRed);

            string[] ids = { MenuDirector.ResumeId, MenuDirector.RetryId, MenuDirector.SettingsId, MenuDirector.TitleId };
            string[] labels = { "再開", "やり直し", "設定", "タイトルへ" };
            var rows = new MenuRow[ids.Length];
            for (int i = 0; i < ids.Length; i++)
                rows[i] = ButtonRow(box, ids[i], labels[i], new Vector2(0f, 90f - i * 92f), new Vector2(520f, 80f), 46, body, round);

            Text hint = Txt(box, "Hint", body, "Esc／Start で再開", 28, TextAnchor.MiddleCenter, Soft);
            Place(hint.rectTransform, new Vector2(0f, -280f), new Vector2(680f, 44f));

            Set(panel, "group", group);
            Set(panel, "canvas", c);
            Set(panel, "body", box);
            SetArray(panel, "rows", rows.Cast<Object>().ToArray());
            group.alpha = 0f;
            c.enabled = false;
            return panel;
        }

        // ------------------------------------------------------------------ quit

        static MenuPanel BuildQuitConfirm(AssetFactory.Palette p, Font body, Font display, Sprite round)
        {
            RectTransform canvas = Canvas("QuitUI", QuitOrder, out Canvas c);
            CanvasGroup group = canvas.gameObject.AddComponent<CanvasGroup>();
            MenuPanel panel = canvas.gameObject.AddComponent<MenuPanel>();

            Image dim = Img(canvas, "Dim", p.WhiteSprite, DimColor);
            Stretch(dim.rectTransform);

            RectTransform box = Rect(canvas, "Box", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, 470f));
            Image back = Img(box, "Back", round, PanelColor);
            Sliced(back);
            Inset(back.rectTransform, 0f);

            Text head = Txt(box, "Title", body, "ゲームを終了しますか？", 56, TextAnchor.MiddleCenter, Gold);
            head.fontStyle = FontStyle.Normal;
            Place(head.rectTransform, new Vector2(0f, 150f), new Vector2(740f, 90f));
            Outline(head.gameObject, 4f, DeepRed);

            string[] ids = { MenuDirector.QuitId, MenuDirector.StayId };
            string[] labels = { "終了する", "やめる" };
            var rows = new MenuRow[ids.Length];
            for (int i = 0; i < ids.Length; i++)
                rows[i] = ButtonRow(box, ids[i], labels[i], new Vector2(0f, 30f - i * 92f), new Vector2(520f, 80f), 46, body, round);

            Text hint = Txt(box, "Hint", body, "Esc／B でもどる", 28, TextAnchor.MiddleCenter, Soft);
            Place(hint.rectTransform, new Vector2(0f, -190f), new Vector2(740f, 44f));

            Set(panel, "group", group);
            Set(panel, "canvas", c);
            Set(panel, "body", box);
            SetArray(panel, "rows", rows.Cast<Object>().ToArray());
            group.alpha = 0f;
            c.enabled = false;
            return panel;
        }

        // ------------------------------------------------------------------ settings

        static MenuPanel BuildSettings(AssetFactory.Palette p, Font body, Font display, Sprite round)
        {
            RectTransform canvas = Canvas("SettingsUI", SettingsOrder, out Canvas c);
            CanvasGroup group = canvas.gameObject.AddComponent<CanvasGroup>();
            MenuPanel panel = canvas.gameObject.AddComponent<MenuPanel>();

            Image dim = Img(canvas, "Dim", p.WhiteSprite, DimColor);
            Stretch(dim.rectTransform);

            RectTransform box = Rect(canvas, "Box", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1200f, 1000f));
            Image back = Img(box, "Back", round, PanelColor);
            Sliced(back);
            Inset(back.rectTransform, 0f);

            Text head = Txt(box, "Title", display, "設定", 76, TextAnchor.MiddleCenter, Gold);
            head.fontStyle = FontStyle.Normal;
            Place(head.rectTransform, new Vector2(0f, 425f), new Vector2(1000f, 100f));
            Outline(head.gameObject, 5f, DeepRed);

            var rows = new[]
            {
                SettingRow(box, SettingsMenu.MouseId, "マウス感度", MenuRowKind.Slider, 0, body, round, p.WhiteSprite),
                SettingRow(box, SettingsMenu.StickId, "パッド感度", MenuRowKind.Slider, 1, body, round, p.WhiteSprite),
                SettingRow(box, SettingsMenu.InvertId, "上下の視点反転", MenuRowKind.Choice, 2, body, round, p.WhiteSprite),
                SettingRow(box, SettingsMenu.MasterId, "全体の音量", MenuRowKind.Slider, 3, body, round, p.WhiteSprite),
                SettingRow(box, SettingsMenu.MusicId, "BGM の音量", MenuRowKind.Slider, 4, body, round, p.WhiteSprite),
                SettingRow(box, SettingsMenu.SfxId, "効果音の音量", MenuRowKind.Slider, 5, body, round, p.WhiteSprite),
                SettingRow(box, SettingsMenu.QualityId, "画質", MenuRowKind.Choice, 6, body, round, p.WhiteSprite),
                SettingRow(box, SettingsMenu.ShakeId, "画面の揺れ", MenuRowKind.Slider, 7, body, round, p.WhiteSprite),
                SettingRow(box, SettingsMenu.FpsId, "FPS 表示", MenuRowKind.Choice, 8, body, round, p.WhiteSprite),
                ButtonRow(box, SettingsMenu.ResetId, "初期設定に戻す", RowPos(9), new Vector2(520f, 58f), 34, body, round),
                ButtonRow(box, SettingsMenu.BackId, "もどる", RowPos(10), new Vector2(520f, 58f), 38, body, round),
            };

            Image rule = Img(box, "Rule", p.WhiteSprite, new Color(Gold.r, Gold.g, Gold.b, 0.5f));
            Place(rule.rectTransform, new Vector2(0f, -374f), new Vector2(1080f, 2f));
            Text help = Txt(box, "Help", body, "", 30, TextAnchor.MiddleCenter, Color.white);
            Place(help.rectTransform, new Vector2(0f, -408f), new Vector2(1120f, 46f));
            Text keys = Txt(box, "Keys", body, "↑↓ 選ぶ　←→ 変える　Enter／A 決定　Esc／B もどる　（マウスでも操作できます）", 24, TextAnchor.MiddleCenter, Soft);
            Place(keys.rectTransform, new Vector2(0f, -458f), new Vector2(1120f, 36f));

            Set(panel, "group", group);
            Set(panel, "canvas", c);
            Set(panel, "body", box);
            Set(panel, "help", help);
            SetArray(panel, "rows", rows.Cast<Object>().ToArray());
            group.alpha = 0f;
            c.enabled = false;
            return panel;
        }

        static Vector2 RowPos(int index) => new Vector2(0f, 340f - index * 64f);

        /// <summary>A settings line: label on the left; a bar + number, or ◀ value ▶, on the right.</summary>
        static MenuRow SettingRow(RectTransform parent, string id, string label, MenuRowKind kind, int index, Font body, Sprite round, Sprite white)
        {
            RectTransform rt = Rect(parent, $"Row_{id}", new Vector2(0.5f, 0.5f), RowPos(index), new Vector2(1080f, 58f));
            MenuRow row = rt.gameObject.AddComponent<MenuRow>();
            Image hl = Img(rt, "Highlight", round, new Color(Gold.r, Gold.g, Gold.b, 0f));
            Sliced(hl);
            Inset(hl.rectTransform, 0f);

            Text l = Txt(rt, "Label", body, label, 34, TextAnchor.MiddleLeft, Color.white);
            l.rectTransform.anchorMin = l.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            l.rectTransform.pivot = new Vector2(0f, 0.5f);
            l.rectTransform.anchoredPosition = new Vector2(36f, 0f);
            l.rectTransform.sizeDelta = new Vector2(460f, 54f);
            NoOutline(l.gameObject);

            Text v;
            RectTransform track = null;
            Image fill = null;
            Graphic[] arrows = Array.Empty<Graphic>();
            if (kind == MenuRowKind.Slider)
            {
                // The track is the full row height (easy to grab with the mouse); the bar inside is thin.
                track = Rect(rt, "Track", new Vector2(0.5f, 0.5f), new Vector2(150f, 0f), new Vector2(380f, 54f));
                RectTransform bar = Rect(track, "Bar", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 18f));
                bar.anchorMin = new Vector2(0f, 0.5f);
                bar.anchorMax = new Vector2(1f, 0.5f);
                bar.sizeDelta = new Vector2(0f, 18f);
                Image trackBack = Img(bar, "Back", round, new Color(0.02f, 0.0f, 0.06f, 0.65f));
                Sliced(trackBack);
                Inset(trackBack.rectTransform, -3f);
                fill = Img(bar, "Fill", white, Color.white);
                Inset(fill.rectTransform, 2f);
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Horizontal;
                fill.fillOrigin = (int)Image.OriginHorizontal.Left;
                fill.fillAmount = 0.5f;
                v = Txt(rt, "Value", body, "100%", 32, TextAnchor.MiddleRight, Color.white);
                v.rectTransform.anchorMin = v.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                v.rectTransform.pivot = new Vector2(1f, 0.5f);
                v.rectTransform.anchoredPosition = new Vector2(-30f, 0f);
                v.rectTransform.sizeDelta = new Vector2(130f, 54f);
            }
            else
            {
                v = Txt(rt, "Value", body, "", 34, TextAnchor.MiddleCenter, Color.white);
                Place(v.rectTransform, new Vector2(220f, 0f), new Vector2(420f, 54f));
                Text left = Txt(rt, "Prev", body, "◀", 26, TextAnchor.MiddleCenter, Color.white);
                Place(left.rectTransform, new Vector2(40f, 0f), new Vector2(50f, 54f));
                Text right = Txt(rt, "Next", body, "▶", 26, TextAnchor.MiddleCenter, Color.white);
                Place(right.rectTransform, new Vector2(400f, 0f), new Vector2(50f, 54f));
                NoOutline(left.gameObject);
                NoOutline(right.gameObject);
                arrows = new Graphic[] { left, right };
            }
            NoOutline(v.gameObject);

            SetString(row, "id", id);
            SetEnum(row, "kind", (int)kind);
            Set(row, "label", l);
            Set(row, "value", v);
            Set(row, "highlight", hl);
            if (track != null) Set(row, "sliderTrack", track);
            if (fill != null) Set(row, "sliderFill", fill);
            SetArray(row, "arrows", arrows.Cast<Object>().ToArray());
            return row;
        }

        static MenuRow ButtonRow(RectTransform parent, string id, string label, Vector2 pos, Vector2 size, int fontSize, Font body, Sprite round)
        {
            RectTransform rt = Rect(parent, $"Row_{id}", new Vector2(0.5f, 0.5f), pos, size);
            MenuRow row = rt.gameObject.AddComponent<MenuRow>();
            Image hl = Img(rt, "Highlight", round, new Color(Gold.r, Gold.g, Gold.b, 0f));
            Sliced(hl);
            Inset(hl.rectTransform, 0f);
            Text l = Txt(rt, "Label", body, label, fontSize, TextAnchor.MiddleCenter, Color.white);
            Stretch(l.rectTransform);
            NoOutline(l.gameObject);

            SetString(row, "id", id);
            SetEnum(row, "kind", (int)MenuRowKind.Button);
            Set(row, "label", l);
            Set(row, "highlight", hl);
            return row;
        }

        // ------------------------------------------------------------------ result

        static MenuPanel BuildResultButtons(ResultScreen result, Font body, Sprite round)
        {
            Transform prompt = result.transform.Find("Panel/Prompt");
            if (prompt == null) throw new InvalidOperationException("ResultHUD/Panel/Prompt not found");
            Transform oldText = prompt.Find("Text");
            if (oldText != null) Object.DestroyImmediate(oldText.gameObject);

            // The buttons take the prompt's place but not its parent: ResultScreen pulses the
            // prompt's alpha ("click to retry"), and the menu panel fades itself in when it opens.
            var promptRect = (RectTransform)prompt;
            RectTransform rows = Rect(prompt.parent, "Buttons", promptRect.anchorMin, promptRect.anchoredPosition, new Vector2(1100f, 70f));
            CanvasGroup group = rows.gameObject.AddComponent<CanvasGroup>();
            MenuPanel panel = rows.gameObject.AddComponent<MenuPanel>();
            MenuRow again = ButtonRow(rows, MenuDirector.AgainId, "もう一度", new Vector2(0f, 30f), new Vector2(520f, 72f), 44, body, round);
            MenuRow title = ButtonRow(rows, MenuDirector.TitleId, "タイトルへ", new Vector2(0f, -50f), new Vector2(520f, 60f), 34, body, round);

            Set(panel, "group", group);
            Set(panel, "body", rows);
            SetArray(panel, "rows", new Object[] { again, title });
            return panel;
        }

        // ------------------------------------------------------------------ sprites

        /// <summary>A white rounded rectangle, 9-sliced, for panels, rows and pills.</summary>
        static Sprite BuildRoundSprite()
        {
            const int size = 64;
            const float radius = 22f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float dx = Mathf.Max(radius - px, 0f, px - (size - radius));
                float dy = Mathf.Max(radius - py, 0f, py - (size - radius));
                float d = Mathf.Sqrt(dx * dx + dy * dy) - radius; // < 0 inside
                pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d));
            }
            return SaveSprite("T_UiRound", size, size, pixels, new Vector4(24f, 24f, 24f, 24f));
        }

        /// <summary>Vertical fade: opaque at the bottom, clear at the top (smoothstep).</summary>
        static Sprite BuildFadeSprite()
        {
            const int w = 4, h = 128;
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float t = 1f - (y + 0.5f) / h;
                float a = t * t * (3f - 2f * t);
                for (int x = 0; x < w; x++) pixels[y * w + x] = new Color(1f, 1f, 1f, a);
            }
            return SaveSprite("T_UiFade", w, h, pixels, Vector4.zero);
        }

        static Sprite SaveSprite(string name, int w, int h, Color[] pixels, Vector4 border)
        {
            string path = $"{AssetFactory.TexturesDir}/{name}.png";
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spriteBorder = border;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null) throw new InvalidOperationException($"{path} did not import as a sprite");
            return sprite;
        }

        // ------------------------------------------------------------------ helpers

        static AudioClip Clip(string name)
        {
            string path = $"{AssetFactory.AudioDir}/Library/{name}.wav";
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null) throw new InvalidOperationException($"Missing audio clip {path}");
            return clip;
        }

        static RectTransform Canvas(string name, int order, out Canvas canvas)
        {
            var go = new GameObject(name);
            go.layer = 5;
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            CanvasScaler scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // at least 1920x1080 both ways, so nothing overlaps on 4:3, 21:9 or tall windows
            return (RectTransform)go.transform;
        }

        static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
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

        static void Sliced(Image img)
        {
            img.type = Image.Type.Sliced;
            img.fillCenter = true;
            img.pixelsPerUnitMultiplier = 1.4f;
        }

        static Text Txt(Transform parent, string name, Font font, string text, int size, TextAnchor align, Color color)
        {
            RectTransform rt = Rect(parent, name, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300f, 60f));
            Text t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = FontStyle.Normal;
            t.alignment = align;
            t.color = color;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            Outline(rt.gameObject, 2f, Ink);
            return t;
        }

        static void Outline(GameObject go, float distance, Color color)
        {
            UnityEngine.UI.Outline o = go.GetComponent<UnityEngine.UI.Outline>();
            if (o == null) o = go.AddComponent<UnityEngine.UI.Outline>();
            o.effectColor = color;
            o.effectDistance = new Vector2(distance, -distance);
        }

        static void NoOutline(GameObject go)
        {
            UnityEngine.UI.Outline o = go.GetComponent<UnityEngine.UI.Outline>();
            if (o != null) Object.DestroyImmediate(o);
        }

        static void Stretch(RectTransform rt) => Inset(rt, 0f);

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

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null) throw new InvalidOperationException($"{target.GetType().Name}.{field} not found");
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetString(Object target, string field, string value)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null) throw new InvalidOperationException($"{target.GetType().Name}.{field} not found");
            prop.stringValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetEnum(Object target, string field, int value)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null) throw new InvalidOperationException($"{target.GetType().Name}.{field} not found");
            prop.enumValueIndex = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetStrings(Object target, string field, string[] values)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null || !prop.isArray) throw new InvalidOperationException($"{target.GetType().Name}.{field} is not an array");
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).stringValue = values[i];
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
