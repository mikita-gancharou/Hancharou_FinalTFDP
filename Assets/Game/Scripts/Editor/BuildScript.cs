using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Racing.EditorTools
{
    /// <summary>
    /// Builds the itch.io WebGL player into Builds/WebGL.
    /// Batch: Unity -batchmode -projectPath . -buildTarget WebGL -executeMethod Racing.EditorTools.BuildScript.BuildWebGL
    /// (no -quit: the method exits itself with 0 on success and 1 on failure).
    /// </summary>
    public static class BuildScript
    {
        public const string WebGLOutput = "Builds/WebGL";

        [MenuItem("Tools/Racing/Build WebGL")]
        public static void BuildWebGL()
        {
            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = WebGLOutput,
                target = BuildTarget.WebGL,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            bool ok = summary.result == BuildResult.Succeeded;

            Debug.Log($"WebGL build {summary.result}: {summary.totalSize / (1024f * 1024f):F1} MB in {summary.totalTime}, {summary.totalErrors} errors, {summary.totalWarnings} warnings.");

            if (Application.isBatchMode)
                EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
