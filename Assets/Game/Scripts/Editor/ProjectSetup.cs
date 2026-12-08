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

        /// <summary>The build's scene list. The first one opens on launch.</summary>
        public static readonly string[] Scenes =
        {
            "Assets/Game/Scenes/MainMenu.unity",
            "Assets/Game/Scenes/Junction.unity",
            "Assets/Game/Scenes/CarLab.unity",
        };

        /// <summary>Physics rate. 60 Hz keeps a browser at one step per frame; the car substeps its wheels inside each step.</summary>
        public const float FixedTimestep = 1f / 60f;

        /// <summary>
        /// Most physics time one slow frame may catch up on, so a hitch cannot snowball into more
        /// hitches. Above 4 frames per second the game keeps real time; only below it does it slow down.
        /// </summary>
        public const float MaximumAllowedTimestep = 0.25f;

        [MenuItem("Tools/Racing/Apply Project Settings")]
        public static void Apply()
        {
            PlayerSettings.companyName = "Hancharou";
            // The name on the title screen, so the window and the browser tab say the same.
            PlayerSettings.productName = "Scrapyard Rallycross";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.runInBackground = true;

            // itch.io serves files without Content-Encoding headers, so the loader must be
            // able to decompress on its own.
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            // Assets/WebGLTemplates/Itch: the canvas fills the page, so one build fits itch.io's
            // 1280 x 720 frame and its fullscreen button.
            PlayerSettings.WebGL.template = BuildScript.WebGLTemplate;
            PlayerSettings.defaultWebScreenWidth = 1280;
            PlayerSettings.defaultWebScreenHeight = 720;

            UseInputSystemOnly();
            UseGameControlsProjectWide();
            SetPhysicsRate();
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

        static void SetPhysicsRate()
        {
            var time = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TimeManager.asset").FirstOrDefault();
            if (time == null) return;

            var so = new SerializedObject(time);
            var step = so.FindProperty("Fixed Timestep");

            // Unity 6 stores the step as a rational: count / rate seconds.
            var count = step.FindPropertyRelative("m_Count");
            var rate = step.FindPropertyRelative("m_Rate.m_Numerator");
            var denominator = step.FindPropertyRelative("m_Rate.m_Denominator");
            if (count != null && rate != null && denominator != null)
                count.longValue = (long)System.Math.Round(rate.longValue / (double)denominator.longValue * FixedTimestep);
            else
                step.floatValue = FixedTimestep;

            so.FindProperty("Maximum Allowed Timestep").floatValue = MaximumAllowedTimestep;
            so.ApplyModifiedPropertiesWithoutUndo();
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
