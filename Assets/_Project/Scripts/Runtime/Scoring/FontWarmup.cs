using UnityEngine;
using UnityEngine.UI;

namespace BuppaFes.Scoring
{
    /// <summary>
    /// Puts every glyph a HUD can show into the dynamic font's texture while the scene loads.
    /// Without this the first big banner ("170 コンボ！") makes the font rebuild its atlas and
    /// re-mesh every text on screen, a 15–20 ms hitch in the middle of the bomb.
    /// </summary>
    /// <remarks>
    /// Each glyph is rasterised once per font size, and the HUD uses some 25 sizes up to 150 px,
    /// so only what a text can actually show is requested: digits everywhere, the text's own label,
    /// and runtime strings (banners, prompts, "×") on the texts that show them.
    /// </remarks>
    public static class FontWarmup
    {
        const string Numbers = "0123456789";

        /// <summary>Digits and each text's current label, at that text's size.</summary>
        public static void Warm(Component root)
        {
            if (root == null) return;
            Text[] texts = root.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                Text t = texts[i];
                if (t.font == null || !t.font.dynamic) continue;
                t.font.RequestCharactersInTexture(Numbers, t.fontSize, t.fontStyle);
                if (!string.IsNullOrEmpty(t.text)) t.font.RequestCharactersInTexture(t.text, t.fontSize, t.fontStyle);
            }
        }

        /// <summary>Also the characters of a string this text will show later.</summary>
        public static void Warm(Text t, string characters)
        {
            if (t == null || t.font == null || !t.font.dynamic || string.IsNullOrEmpty(characters)) return;
            t.font.RequestCharactersInTexture(characters, t.fontSize, t.fontStyle);
            if (t.resizeTextForBestFit && t.resizeTextMaxSize != t.fontSize)
                t.font.RequestCharactersInTexture(characters, t.resizeTextMaxSize, t.fontStyle);
        }
    }
}
