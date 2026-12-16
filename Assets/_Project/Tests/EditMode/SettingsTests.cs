using System.IO;
using System.Text.RegularExpressions;
using BuppaFes.UI.Menus;
using NUnit.Framework;

namespace BuppaFes.Tests
{
    public class SettingsTests
    {
        [Test]
        public void FreshSettingsUseTheDefaults()
        {
            var s = new GameSettings(new MemorySettingsStorage(), GraphicsQuality.Medium);
            Assert.AreEqual(1f, s.MouseSensitivity);
            Assert.AreEqual(1f, s.StickSensitivity);
            Assert.IsFalse(s.InvertY);
            Assert.AreEqual(1f, s.MasterVolume);
            Assert.AreEqual(0.8f, s.MusicVolume, 1e-5f);
            Assert.AreEqual(1f, s.SfxVolume);
            Assert.AreEqual(GraphicsQuality.Medium, s.Quality, "the screen-dependent default");
            Assert.AreEqual(1f, s.Shake);
            Assert.IsFalse(s.ShowFps);
        }

        [Test]
        public void SavedValuesComeBackInANewSession()
        {
            var disk = new MemorySettingsStorage();
            var s = new GameSettings(disk);
            s.MouseSensitivity = 2.3f;
            s.StickSensitivity = 0.5f;
            s.SetInvertY(true);
            s.MasterVolume = 0.6f;
            s.MusicVolume = 0.3f;
            s.SfxVolume = 0.9f;
            s.SetQuality(GraphicsQuality.Low);
            s.Shake = 0.2f;
            s.SetShowFps(true);
            s.Save();
            Assert.AreEqual(1, disk.SaveCount, "Save flushes once (WebGL: IndexedDB sync)");

            var again = new GameSettings(disk, GraphicsQuality.High);
            Assert.AreEqual(2.3f, again.MouseSensitivity, 1e-5f);
            Assert.AreEqual(0.5f, again.StickSensitivity, 1e-5f);
            Assert.IsTrue(again.InvertY);
            Assert.AreEqual(0.6f, again.MasterVolume, 1e-5f);
            Assert.AreEqual(0.3f, again.MusicVolume, 1e-5f);
            Assert.AreEqual(0.9f, again.SfxVolume, 1e-5f);
            Assert.AreEqual(GraphicsQuality.Low, again.Quality, "a chosen quality beats the screen default");
            Assert.AreEqual(0.2f, again.Shake, 1e-5f);
            Assert.IsTrue(again.ShowFps);
        }

        [Test]
        public void OutOfRangeAndCorruptValuesAreClamped()
        {
            var disk = new MemorySettingsStorage();
            disk.SetFloat(GameSettings.MouseSensitivityKey, 99f);
            disk.SetFloat(GameSettings.StickSensitivityKey, -4f);
            disk.SetFloat(GameSettings.MasterVolumeKey, float.NaN);
            disk.SetFloat(GameSettings.MusicVolumeKey, 7f);
            disk.SetFloat(GameSettings.SfxVolumeKey, -1f);
            disk.SetInt(GameSettings.QualityKey, 42);
            var s = new GameSettings(disk);
            Assert.AreEqual(GameSettings.MaxSensitivity, s.MouseSensitivity);
            Assert.AreEqual(GameSettings.MinSensitivity, s.StickSensitivity);
            Assert.AreEqual(1f, s.MasterVolume, "NaN reads as full");
            Assert.AreEqual(1f, s.MusicVolume);
            Assert.AreEqual(0f, s.SfxVolume);
            Assert.AreEqual(GraphicsQuality.High, s.Quality);

            s.MouseSensitivity = 0f;
            Assert.AreEqual(GameSettings.MinSensitivity, s.MouseSensitivity);
            s.Shake = 5f;
            Assert.AreEqual(1f, s.Shake);
        }

        [Test]
        public void ChangesRaiseChangedAndResetRestoresDefaults()
        {
            var s = new GameSettings(new MemorySettingsStorage(), GraphicsQuality.High);
            int changes = 0;
            s.Changed += () => changes++;
            s.MasterVolume = 0.5f;
            s.MasterVolume = 0.5f; // same value: no event
            s.SetQuality(GraphicsQuality.Low);
            Assert.AreEqual(2, changes);

            s.ResetToDefaults();
            Assert.AreEqual(3, changes);
            Assert.AreEqual(1f, s.MasterVolume);
            Assert.AreEqual(GraphicsQuality.High, s.Quality);
        }

        [Test]
        public void EffectiveVolumesIncludeTheMaster()
        {
            var s = new GameSettings(new MemorySettingsStorage());
            s.MasterVolume = 0.5f;
            s.MusicVolume = 0.6f;
            s.SfxVolume = 0.8f;
            Assert.AreEqual(0.3f, s.EffectiveMusic, 1e-5f);
            Assert.AreEqual(0.4f, s.EffectiveSfx, 1e-5f);
        }

        [Test]
        public void SnapLandsOnRoundSteps()
        {
            Assert.AreEqual(0.7f, GameSettings.Snap(0.6999999f + 0f, 0.1f), 1e-5f);
            Assert.AreEqual(1.1f, GameSettings.Snap(1f + 0.1f, 0.1f), 1e-5f);
            Assert.AreEqual(0.5f, GameSettings.Snap(0.53f, 0.1f), 1e-5f);
        }

        [Test]
        public void HighQualityIsFullResolutionWith4xMsaa()
        {
            QualityPreset p = QualityPresets.For(GraphicsQuality.High, 3200, 1800);
            Assert.AreEqual(4, p.Msaa);
            Assert.AreEqual(1f, p.RenderScale);
        }

        [Test]
        public void LowerQualityDrawsFewerPixelsAndLessMsaa()
        {
            foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (2560, 1440), (3200, 1800), (3840, 2160) })
            {
                QualityPreset hi = QualityPresets.For(GraphicsQuality.High, w, h);
                QualityPreset mid = QualityPresets.For(GraphicsQuality.Medium, w, h);
                QualityPreset lo = QualityPresets.For(GraphicsQuality.Low, w, h);
                Assert.Less(mid.Msaa, hi.Msaa);
                Assert.Less(lo.Msaa, mid.Msaa);
                Assert.LessOrEqual(mid.RenderScale, hi.RenderScale);
                Assert.Less(lo.RenderScale, mid.RenderScale + 1e-5f, $"{w}x{h}");
                Assert.GreaterOrEqual(lo.RenderScale, QualityPresets.MinScale);
            }
        }

        [Test]
        public void MediumIsFullResolutionAt1080pAndAbout1080pOnRetina()
        {
            Assert.AreEqual(1f, QualityPresets.For(GraphicsQuality.Medium, 1920, 1080).RenderScale);
            QualityPreset retina = QualityPresets.For(GraphicsQuality.Medium, 3200, 1800);
            float pixels = 3200f * retina.RenderScale * 1800f * retina.RenderScale;
            Assert.AreEqual(1920f * 1080f, pixels, 1920f * 1080f * 0.12f);
        }

        [Test]
        public void RetinaAndLargeScreensDefaultToMedium()
        {
            Assert.AreEqual(GraphicsQuality.High, QualityPresets.DefaultFor(1920, 1080, 96f));
            Assert.AreEqual(GraphicsQuality.High, QualityPresets.DefaultFor(1600, 900, 110f));
            Assert.AreEqual(GraphicsQuality.Medium, QualityPresets.DefaultFor(3200, 1800, 220f), "Retina MacBook");
            Assert.AreEqual(GraphicsQuality.Medium, QualityPresets.DefaultFor(1440, 900, 220f), "small window on a Retina screen");
            Assert.AreEqual(GraphicsQuality.Medium, QualityPresets.DefaultFor(3840, 2160, 96f), "4K");
        }

        /// <summary>
        /// The URP pipeline must start at 中's MSAA. In the macOS player, a pipeline created at 4x and
        /// then set to 2x (中, the default on Retina screens) drew nothing at all: a black screen.
        /// Created at 2x, every preset and every switch between them renders.
        /// </summary>
        [Test]
        public void ThePipelineStartsAtTheMediumMsaa()
        {
            int medium = QualityPresets.For(GraphicsQuality.Medium, 1920, 1080).Msaa;
            string asset = File.ReadAllText("Assets/Settings/PC_RPAsset.asset");
            Assert.AreEqual(medium.ToString(), Regex.Match(asset, @"\n  m_MSAA: (\d+)").Groups[1].Value, "PC_RPAsset MSAA");

            string quality = File.ReadAllText("ProjectSettings/QualitySettings.asset");
            Match pc = Regex.Match(quality, @"name: PC\n(?:    .*\n)*?    antiAliasing: (\d+)");
            Assert.IsTrue(pc.Success, "the PC quality level");
            Assert.AreEqual(medium.ToString(), pc.Groups[1].Value, "PC quality level anti-aliasing");
        }

        /// <summary>The release stamp BuildScript.ApplyIdentity sets (and every build re-applies).</summary>
        [Test]
        public void TheProjectCarriesTheReleaseNameVersionAndIcon()
        {
            Assert.AreEqual("HarryNox", UnityEditor.PlayerSettings.companyName);
            Assert.AreEqual("BuppaFes", UnityEditor.PlayerSettings.productName);
            Assert.AreEqual("1.0.0", UnityEditor.PlayerSettings.bundleVersion);
            UnityEngine.Texture2D[] icons = UnityEditor.PlayerSettings.GetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, UnityEditor.IconKind.Any);
            Assert.AreEqual(1, icons.Length, "one default icon");
            Assert.AreEqual("Assets/_Project/Art/Icon/AppIcon.png", UnityEditor.AssetDatabase.GetAssetPath(icons[0]));
        }
}
}
