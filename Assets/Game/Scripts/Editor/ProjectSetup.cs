using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Racing.EditorTools
{
    /// <summary>
    /// Project-wide settings in one place, so they are reproducible and reviewable instead of
    /// living only in clicks. Safe to run any number of times.
    /// Batch: Unity -batchmode -quit -projectPath . -executeMethod Racing.EditorTools.ProjectSetup.Apply
    /// </summary>
    public static class ProjectSetup
    {
        public const string ControlsPath = "Assets/Game/Input/GameControls.inputactions";

        public static readonly string[] Scenes =
        {
            "Assets/Game/Scenes/MainMenu.unity",
            "Assets/Game/Scenes/Junction.unity",
            "Assets/Game/Scenes/CarLab.unity",
        };

        [MenuItem("Tools/Racing/Apply Project Settings")]
        public static void Apply()
        {
            PlayerSettings.companyName = "Hancharou";
            PlayerSettings.productName = "TFDP Racing";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.runInBackground = true;

            // itch.io serves files without Content-Encoding headers, so the loader must be
            // able to decompress on its own.
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;

            UseInputSystemOnly();
            UseGameControlsProjectWide();
            EnsureScenes();

            AssetDatabase.SaveAssets();
            Debug.Log("ProjectSetup: settings applied.");
        }

        static void UseInputSystemOnly()
        {
            // No public API for "Active Input Handling"; 1 = Input System package only.
            var settings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset").FirstOrDefault();
            if (settings == null) return;

            var so = new SerializedObject(settings);
            var handler = so.FindProperty("activeInputHandler");
            if (handler == null || handler.intValue == 1) return;

            handler.intValue = 1;
            so.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log("ProjectSetup: active input handling set to Input System. Restart the editor.");
        }

        static void UseGameControlsProjectWide()
        {
            var controls = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath);
            if (controls == null)
            {
                Debug.LogError($"ProjectSetup: {ControlsPath} not found.");
                return;
            }

            if (InputSystem.actions != controls)
                InputSystem.actions = controls;
        }

        static void EnsureScenes()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Scenes[0])!);

            foreach (var path in Scenes)
            {
                if (File.Exists(path)) continue;
                var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, path);
            }

            EditorBuildSettings.scenes = Scenes.Select(p => new EditorBuildSettingsScene(p, true)).ToArray();
        }
    }
}
