using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BuppaFes.Editor
{
    /// <summary>
    /// Player builds for CI / command line. Output goes to Builds/ (git-ignored).
    ///   Unity -batchmode -quit -projectPath . -executeMethod BuppaFes.Editor.BuildScript.BuildWebGL
    ///   Unity -batchmode -quit -projectPath . -executeMethod BuppaFes.Editor.BuildScript.BuildMac
    ///   Unity -batchmode -quit -projectPath . -executeMethod BuppaFes.Editor.BuildScript.BuildWindows
    /// </summary>
    public static class BuildScript
    {
        [MenuItem("BuppaFes/Build/WebGL")]
        public static void BuildWebGL()
        {
            ConfigureWebGL();
            Build(BuildTarget.WebGL, BuildTargetGroup.WebGL, WebGLLocation);
        }

        const string WebGLLocation = "Builds/WebGL";
        public const string WebGLTemplate = "PROJECT:BuppaFes";

        [MenuItem("BuppaFes/Build/macOS")]
        public static void BuildMac() => Build(BuildTarget.StandaloneOSX, BuildTargetGroup.Standalone, "Builds/macOS/BuppaFes.app");

        [MenuItem("BuppaFes/Build/Windows")]
        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, BuildTargetGroup.Standalone, "Builds/Windows/BuppaFes.exe");

        /// <summary>The release every build is stamped with (window title, the .app's Info.plist, the .exe's properties, the WebGL loader).</summary>
        public const string Version = "1.0.0";
        public const string ProductName = "BuppaFes"; // also the .app / .exe name in the README; saves live under company + product
        public const string CompanyName = "HarryNox";
        /// <summary>Made from the title logo by <c>Tools/Icon/make_icon.py</c>.</summary>
        public const string IconPath = "Assets/_Project/Art/Icon/AppIcon.png";

        /// <summary>
        /// Name, version and icon, set here so every build carries them whatever the settings
        /// window says. The icon is the default for all platforms (the Dock / the taskbar and the
        /// .exe). Uncompressed so its edges stay clean when the OS scales it down.
        /// </summary>
        [MenuItem("BuppaFes/Build/Apply Name, Version And Icon")]
        public static void ApplyIdentity()
        {
            PlayerSettings.companyName = CompanyName;
            PlayerSettings.productName = ProductName;
            PlayerSettings.bundleVersion = Version;

            if (AssetImporter.GetAtPath(IconPath) is TextureImporter importer &&
                (importer.mipmapEnabled || importer.textureCompression != TextureImporterCompression.Uncompressed ||
                 !importer.alphaIsTransparency || importer.npotScale != TextureImporterNPOTScale.None))
            {
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.alphaIsTransparency = true;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.maxTextureSize = 1024;
                importer.SaveAndReimport();
            }
            Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (icon == null) throw new Exception($"App icon missing: {IconPath} (python3 Tools/Icon/make_icon.py)");
            Texture2D[] current = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
            if (current.Length != 1 || current[0] != icon)
                PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            AssetDatabase.SaveAssets();
        }

        static void Build(BuildTarget target, BuildTargetGroup group, string location)
        {
            ApplyIdentity();
            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) scenes = new[] { SceneBuilder.ScenePath };

            string dir = Path.GetDirectoryName(location);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            // The WebGL folder is uploaded as-is: start empty so files a previous build or
            // template left behind (old images, renamed bundles) don't ship.
            if (target == BuildTarget.WebGL && Directory.Exists(location)) Directory.Delete(location, true);

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = location,
                target = target,
                targetGroup = group,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            if (summary.result == BuildResult.Succeeded)
            {
                CopyLicenses(location);
                if (target == BuildTarget.WebGL) MoveBurstDebugInfoOut(location);
            }
            Debug.Log($"[BuildScript] {target}: {summary.result}, {summary.totalSize / (1024f * 1024f):0.0} MB, " +
                      $"{summary.totalErrors} errors, {summary.totalWarnings} warnings, {summary.totalTime.TotalSeconds:0}s -> {location}");

            // Only a one-shot `-executeMethod` run should quit; a long-lived batch editor driven by tools must survive.
            if (Application.isBatchMode && Array.IndexOf(Environment.GetCommandLineArgs(), "-executeMethod") >= 0)
                EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
            else if (summary.result != BuildResult.Succeeded)
                throw new Exception($"Build {target} failed: {summary.result}");
        }

        /// <summary>
        /// Browser settings that must hold for every hosting option (itch.io, GitHub Pages, a plain
        /// static server): gzip with the decompression fallback, so the build starts even where the
        /// server can't send <c>Content-Encoding: gzip</c> (GitHub Pages can't); the page template
        /// with the title, loading screen and full-screen button; WebGL 2 only (URP needs it).
        /// </summary>
        public static void ConfigureWebGL()
        {
            PlayerSettings.WebGL.template = WebGLTemplate;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.powerPreference = WebGLPowerPreference.HighPerformance;
            PlayerSettings.WebGL.showDiagnostics = false;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new[] { UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3 });
            SetDefaultQuality("WebGL", WebGLQualityLevel);
        }

        /// <summary>
        /// The quality level (and so the URP asset) the browser runs on: the same as the desktop
        /// builds. The URP template's "Mobile" level strips the shader variants differently, and on
        /// WebGL that left lit materials with a live additional-light shadow sampler bound to a
        /// colour texture, so WebGL refused those draws (GL_INVALID_OPERATION, objects missing).
        /// </summary>
        public const string WebGLQualityLevel = "PC";

        /// <summary>Sets a platform's default quality level (no public API for this one).</summary>
        static void SetDefaultQuality(string platform, string levelName)
        {
            int level = Array.IndexOf(QualitySettings.names, levelName);
            if (level < 0) throw new Exception($"No quality level named {levelName}");
            var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0];
            var so = new SerializedObject(asset);
            SerializedProperty map = so.FindProperty("m_PerPlatformDefaultQuality");
            for (int i = 0; i < map.arraySize; i++)
            {
                SerializedProperty entry = map.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("first").stringValue != platform) continue;
                SerializedProperty value = entry.FindPropertyRelative("second");
                if (value.intValue == level) return;
                value.intValue = level;
                so.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
                return;
            }
            throw new Exception($"No default quality entry for {platform}");
        }

        /// <summary>Burst writes its debug info inside the output folder; it must not be uploaded.</summary>
        static void MoveBurstDebugInfoOut(string location)
        {
            foreach (string debugDir in Directory.GetDirectories(location, "*_BurstDebugInformation_DoNotShip"))
            {
                string dest = location.TrimEnd('/') + "_BurstDebugInformation_DoNotShip";
                if (Directory.Exists(dest)) Directory.Delete(dest, true);
                Directory.Move(debugDir, dest);
            }
        }

        /// <summary>
        /// The OFL requires the font licence to travel with the fonts: copy every licence file into
        /// Licenses/ next to the game (inside the WebGL folder; beside the .app / .exe, so the
        /// signed macOS bundle is left untouched).
        /// </summary>
        static void CopyLicenses(string location)
        {
            string root = Path.HasExtension(location) ? Path.GetDirectoryName(location) : location;
            string dest = Path.Combine(root ?? ".", "Licenses");
            Directory.CreateDirectory(dest);
            foreach (string file in Directory.GetFiles("Assets/_Project/Fonts", "OFL-*.txt"))
                File.Copy(file, Path.Combine(dest, Path.GetFileName(file)), true);
        }
    }
}
