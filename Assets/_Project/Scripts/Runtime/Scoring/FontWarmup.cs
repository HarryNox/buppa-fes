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
        const string Glyphs = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz !?/()+-.,:x";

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
