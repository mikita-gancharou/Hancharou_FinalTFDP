using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Racing.EditorTools
{
    /// <summary>
    /// Builds the itch.io WebGL player into Builds/WebGL, and the local Linux playtest build
    /// (which records telemetry next to itself) into Builds/Playtest.
    /// Batch: Unity -batchmode -projectPath . -buildTarget WebGL -executeMethod Racing.EditorTools.BuildScript.BuildWebGL
    ///        Unity -batchmode -projectPath . -buildTarget Linux64 -executeMethod Racing.EditorTools.BuildScript.BuildPlaytest
    /// (no -quit: the methods exit themselves with 0 on success and 1 on failure).
    /// </summary>
    public static class BuildScript
    {
        public const string WebGLOutput = "Builds/WebGL";
        public const string PlaytestOutput = "Builds/Playtest/TFDPRacing.x86_64";
        public const string ProfileOutput = "Builds/Profile/TFDPRacing.x86_64";
        public const string WebGLTemplate = "PROJECT:Itch";

        [MenuItem("Tools/Racing/Build Linux Playtest")]
        public static void BuildPlaytest() => Build(PlaytestOutput, BuildTarget.StandaloneLinux64, "Linux playtest");

        /// <summary>Development Linux player for the benchmark's profiler capture (Docs/Performance.md).</summary>
        [MenuItem("Tools/Racing/Build Profiling Player")]
        public static void BuildProfile() => Build(ProfileOutput, BuildTarget.StandaloneLinux64, "Profiling", BuildOptions.Development);

        [MenuItem("Tools/Racing/Build WebGL")]
        public static void BuildWebGL()
        {
            PlayerSettings.WebGL.template = WebGLTemplate;
            Build(WebGLOutput, BuildTarget.WebGL, "WebGL");
        }

        static void Build(string output, BuildTarget target, string label, BuildOptions extra = BuildOptions.None)
        {
            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = output,
                target = target,
                options = extra,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            bool ok = summary.result == BuildResult.Succeeded;

            Debug.Log($"{label} build {summary.result}: {summary.totalSize / (1024f * 1024f):F1} MB in {summary.totalTime}, {summary.totalErrors} errors, {summary.totalWarnings} warnings.");

            if (Application.isBatchMode)
                EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
