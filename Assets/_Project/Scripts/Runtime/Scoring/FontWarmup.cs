using UnityEngine;
using UnityEngine.UI;

namespace BuppaFes.Scoring
{
    /// <summary>
    /// Puts every glyph a HUD can show into the dynamic font's texture while the scene loads.
    /// Without this the first big banner ("170 KILL!!") makes the font rebuild its atlas and
    /// re-mesh every text on screen, a 15–20 ms hitch in the middle of the bomb.
    /// </summary>
    public static class FontWarmup
    {
        // Digits and the symbols counters use, plus every character of the text the HUD sets while
        // playing (combo / bomb banners, the bomb prompt, weapon names, "time up", waves). Latin
        // letters are left out on purpose: the UI is Japanese, and each glyph is rasterised once
        // per font size, so the atlas stays small.
        const string Glyphs = "0123456789 !?/()+-.,:%x×！？／LTOK" +
                              "祭り爆弾準備右クリック最高新記録コンボ体撃破フィーバー" +
                              "マシンガンショットロケットレーザー花火砲時間切れウェーブ";

        public static void Warm(Component root)
        {
            if (root == null) return;
            Text[] texts = root.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                Text t = texts[i];
                if (t.font == null || !t.font.dynamic) continue;
                t.font.RequestCharactersInTexture(Glyphs, t.fontSize, t.fontStyle);
            }
        }
    }
}
