using System;
using System.IO;
using System.Linq;
using UnityEditor;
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
        public static void BuildWebGL() => Build(BuildTarget.WebGL, BuildTargetGroup.WebGL, "Builds/WebGL");

        [MenuItem("BuppaFes/Build/macOS")]
        public static void BuildMac() => Build(BuildTarget.StandaloneOSX, BuildTargetGroup.Standalone, "Builds/macOS/BuppaFes.app");

        [MenuItem("BuppaFes/Build/Windows")]
        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, BuildTargetGroup.Standalone, "Builds/Windows/BuppaFes.exe");

        static void Build(BuildTarget target, BuildTargetGroup group, string location)
        {
            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) scenes = new[] { SceneBuilder.ScenePath };

            string dir = Path.GetDirectoryName(location);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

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
            if (summary.result == BuildResult.Succeeded) CopyLicenses(location);
            Debug.Log($"[BuildScript] {target}: {summary.result}, {summary.totalSize / (1024f * 1024f):0.0} MB, " +
                      $"{summary.totalErrors} errors, {summary.totalWarnings} warnings, {summary.totalTime.TotalSeconds:0}s -> {location}");

            // Only a one-shot `-executeMethod` run should quit; a long-lived batch editor driven by tools must survive.
            if (Application.isBatchMode && Array.IndexOf(Environment.GetCommandLineArgs(), "-executeMethod") >= 0)
                EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
            else if (summary.result != BuildResult.Succeeded)
                throw new Exception($"Build {target} failed: {summary.result}");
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
