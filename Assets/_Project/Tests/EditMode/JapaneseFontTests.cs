using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BuppaFes.Tests
{
    /// <summary>
    /// The UI fonts are subsets (Tools/Fonts/subset_fonts.py). A string that uses a character the
    /// subset lacks would show as a gap or a box (□), and WebGL has no system font to fall back
    /// on, so every non-ASCII character in a string literal of the game's code must be in the
    /// body font. The check reads the font file's own character map: Unity's Font.HasCharacter
    /// answers yes for anything an OS font can draw, which hides exactly the gaps WebGL would show.
    /// </summary>
    public class JapaneseFontTests
    {
        const string BodyFont = "Assets/_Project/Fonts/MPLUSRounded1c-ExtraBold-Subset.ttf";
        const string DisplayFont = "Assets/_Project/Fonts/DelaGothicOne-Subset.ttf";
        static readonly Regex StringLiteral = new Regex("\"((?:[^\"\\\\\\n]|\\\\.)*)\"");

        static HashSet<char> CharactersInCode()
        {
            var chars = new HashSet<char>();
            foreach (string path in Directory.GetFiles("Assets/_Project/Scripts", "*.cs", SearchOption.AllDirectories))
            {
                IEnumerable<string> lines = File.ReadAllLines(path, Encoding.UTF8).Where(l => !l.TrimStart().StartsWith("//"));
                foreach (Match m in StringLiteral.Matches(string.Join("\n", lines)))
                    foreach (char c in m.Groups[1].Value)
                        if (c > 0x7E) chars.Add(c);
            }
            return chars;
        }

        [Test]
        public void TheCodeUsesJapaneseText()
        {
            HashSet<char> chars = CharactersInCode();
            Assert.Greater(chars.Count, 50, "HUD and menus are in Japanese");
            Assert.IsTrue(chars.Contains('撃'));
        }

        [Test]
        public void EveryCharacterInTheCodeIsInTheBodyFont()
        {
            HashSet<int> cmap = ReadCmap(BodyFont);
            string missing = new string(CharactersInCode().Where(c => !cmap.Contains(c)).OrderBy(c => c).ToArray());
            Assert.IsEmpty(missing, "Run python3 Tools/Fonts/subset_fonts.py: the UI font lacks these characters");
        }

        [Test]
        public void TheCharacterMapCheckSeesWhatTheSubsetLeftOut()
        {
            HashSet<int> cmap = ReadCmap(BodyFont);
            Assert.IsTrue(cmap.Contains('撃'));
            Assert.IsTrue(cmap.Contains('A'));
            Assert.IsFalse(cmap.Contains('鬱'), "a kanji no string uses is not in the subset");
        }

        [Test]
        public void TheLogoAndHeadingsAreInTheDisplayFont()
        {
            HashSet<int> cmap = ReadCmap(DisplayFont);
            foreach (char c in "ぶっぱフェス一時停止設定") Assert.IsTrue(cmap.Contains(c), c.ToString());
        }

        /// <summary>Code points in a TrueType font's Unicode cmap (formats 4 and 12).</summary>
        static HashSet<int> ReadCmap(string path)
        {
            byte[] b = File.ReadAllBytes(path);
            int U16(int o) => (b[o] << 8) | b[o + 1];
            long U32(int o) => ((long)b[o] << 24) | ((long)b[o + 1] << 16) | ((long)b[o + 2] << 8) | b[o + 3];

            int numTables = U16(4);
            int cmap = -1;
            for (int i = 0; i < numTables; i++)
            {
                int rec = 12 + i * 16;
                if (b[rec] == 'c' && b[rec + 1] == 'm' && b[rec + 2] == 'a' && b[rec + 3] == 'p') cmap = (int)U32(rec + 8);
            }
            Assert.GreaterOrEqual(cmap, 0, $"{path} has no cmap");

            var codes = new HashSet<int>();
            int subtables = U16(cmap + 2);
            for (int i = 0; i < subtables; i++)
            {
                int platform = U16(cmap + 4 + i * 8);
                int encoding = U16(cmap + 6 + i * 8);
                if (platform != 3 && platform != 0) continue; // Unicode / Windows Unicode only
                if (platform == 3 && encoding != 1 && encoding != 10) continue;
                int st = cmap + (int)U32(cmap + 8 + i * 8);
                int format = U16(st);
                if (format == 4)
                {
                    int segX2 = U16(st + 6);
                    int ends = st + 14, starts = ends + segX2 + 2, deltas = starts + segX2, ranges = deltas + segX2;
                    for (int s = 0; s < segX2 / 2; s++)
                    {
                        int end = U16(ends + s * 2), start = U16(starts + s * 2);
                        int delta = (short)U16(deltas + s * 2), rangeOffset = U16(ranges + s * 2);
                        for (int c = start; c <= end && c != 0xFFFF; c++)
                        {
                            int glyph;
                            if (rangeOffset == 0) glyph = (c + delta) & 0xFFFF;
                            else
                            {
                                int g = U16(ranges + s * 2 + rangeOffset + (c - start) * 2);
                                glyph = g == 0 ? 0 : (g + delta) & 0xFFFF;
                            }
                            if (glyph != 0) codes.Add(c);
                        }
                    }
                }
                else if (format == 12)
                {
                    long groups = U32(st + 12);
                    for (int g = 0; g < groups; g++)
                    {
                        int o = st + 16 + g * 12;
                        for (long c = U32(o); c <= U32(o + 4); c++) codes.Add((int)c);
                    }
                }
            }
            return codes;
        }

        [Test]
        public void FontsAreSmallSubsetsWithTheirLicenseAlongside()
        {
            Assert.Less(new FileInfo(BodyFont).Length, 400 * 1024, "the subset keeps the WebGL download small");
            Assert.Less(new FileInfo(DisplayFont).Length, 400 * 1024);
            Assert.IsTrue(File.Exists("Assets/_Project/Fonts/OFL-MPLUSRounded1c.txt"));
            Assert.IsTrue(File.Exists("Assets/_Project/Fonts/OFL-DelaGothicOne.txt"));
        }

        [Test]
        public void FontsDoNotFallBackToSystemFonts()
        {
            foreach (string path in new[] { BodyFont, DisplayFont })
            {
                var importer = (TrueTypeFontImporter)AssetImporter.GetAtPath(path);
                Assert.IsTrue(importer.includeFontData, path);
                Assert.AreEqual(FontTextureCase.Dynamic, importer.fontTextureCase, path);
                Assert.IsTrue(importer.fontReferences == null || importer.fontReferences.Length == 0, path);
            }
        }
    }
}
