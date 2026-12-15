using System;
using UnityEditor;
using UnityEngine;

namespace BuppaFes.Editor
{
    /// <summary>
    /// The Japanese UI fonts (SIL Open Font License, see Assets/_Project/Fonts/OFL-*.txt). Both are
    /// subsets cut by Tools/Fonts/subset_fonts.py to the characters the game's code uses, and are
    /// imported as dynamic fonts with no OS fallback, so a missing character shows up as a gap in
    /// the Editor too instead of silently borrowing a system font (which WebGL doesn't have).
    /// </summary>
    public static class UiFonts
    {
        public const string Dir = AssetFactory.Root + "/Fonts";
        public const string BodyPath = Dir + "/MPLUSRounded1c-ExtraBold-Subset.ttf";
        public const string DisplayPath = Dir + "/DelaGothicOne-Subset.ttf";

        /// <summary>Every HUD and menu text: M PLUS Rounded 1c ExtraBold.</summary>
        public static Font Body => Load(BodyPath);

        /// <summary>The logo and menu headings: Dela Gothic One.</summary>
        public static Font Display => Load(DisplayPath);

        static Font Load(string path)
        {
            Configure(path);
            Font font = AssetDatabase.LoadAssetAtPath<Font>(path);
            if (font == null) throw new InvalidOperationException($"Missing font {path}. Run Tools/Fonts/subset_fonts.py.");
            return font;
        }

        static void Configure(string path)
        {
            if (!(AssetImporter.GetAtPath(path) is TrueTypeFontImporter importer)) return;
            string family = importer.fontTTFName;
            bool ok = importer.fontTextureCase == FontTextureCase.Dynamic
                      && importer.includeFontData
                      && importer.fontRenderingMode == FontRenderingMode.Smooth
                      && importer.fontNames != null && importer.fontNames.Length == 1 && importer.fontNames[0] == family
                      && (importer.fontReferences == null || importer.fontReferences.Length == 0);
            if (ok) return;
            importer.fontTextureCase = FontTextureCase.Dynamic;
            importer.includeFontData = true;
            importer.fontRenderingMode = FontRenderingMode.Smooth;
            importer.fontNames = new[] { family };
            importer.fontReferences = Array.Empty<Font>();
            importer.SaveAndReimport();
        }
    }
}
