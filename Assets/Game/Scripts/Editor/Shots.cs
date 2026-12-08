using System.IO;
using Racing.Track;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Racing.EditorTools
{
    /// <summary>
    /// Stills of the built content for review without a player build: the three cars on the
    /// start straight and a few views along the Junction lap, written to Logs/Shots. Needs a
    /// graphics device, so run it in batch mode without -nographics:
    /// Unity -batchmode -quit -projectPath . -executeMethod Racing.EditorTools.Shots.Take
    /// </summary>
    static class Shots
    {
        const string Folder = "Logs/Shots";
        const int Width = 1600, Height = 900;

        static readonly (string name, float from, float to, float height, float side)[] Views =
        {
            ("01_grid", -30f, 10f, 5f, 0f),
            ("02_t1", 60f, 120f, 4f, -3f),
            ("03_quarry_descent", 330f, 400f, 4f, 2f),
            ("04_berms", 395f, 460f, 3.5f, 0f),
            ("05_ford", 585f, 650f, 4f, 2f),
            ("06_bridge", 820f, 880f, 3f, 0f),
            ("06b_ford_corner", 735f, 790f, 4f, 0f),
            ("07_chicane", 960f, 1010f, 4f, 0f),
            ("07b_chicane_inside", 1000f, 1045f, 3f, 0f),
            ("08_joker_split", 1100f, 1180f, 4f, -2f),
            ("09_start_from_last_berm", 1380f, 1470f, 5f, 0f),
        };

        [MenuItem("Tools/Racing/Take Review Shots")]
        public static void Take()
        {
            Directory.CreateDirectory(Folder);
            EditorSceneManager.OpenScene("Assets/Game/Scenes/Junction.unity", OpenSceneMode.Single);
            var track = Object.FindAnyObjectByType<RaceTrack>();
            if (track == null)
            {
                Debug.LogError("Shots: no RaceTrack in Junction.");
                return;
            }

            var path = track.main;
            string[] cars = { "Stray", "Outlaw", "Mule" };
            Color[] paints = { new(0.95f, 0.6f, 0.1f), new(0.2f, 0.55f, 0.95f), new(0.85f, 0.15f, 0.15f) };
            var hoods = new Transform[cars.Length];
            for (int i = 0; i < cars.Length; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Game/Prefabs/Cars/{cars[i]}.prefab");
                if (prefab == null)
                    continue;
                var pose = track.RoadPose(path, 40f, (i - 1) * 3.2f);
                var car = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                car.transform.SetPositionAndRotation(pose.position + Vector3.up * 0.05f, pose.rotation);
                CarPaint.Apply(car, paints[i]);
                hoods[i] = car.transform.Find("HoodCamera");
            }

            var go = new GameObject("ShotCamera");
            var camera = go.AddComponent<Camera>();
            camera.fieldOfView = 55f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 1500f;

            // The cars from the front quarter, then the track views.
            Vector3 carsAt = path.PositionAt(40f);
            Vector3 ahead = path.TangentAt(40f), right = path.RightAt(40f);
            go.transform.position = carsAt + ahead * 9f + right * 6f + Vector3.up * 2.2f;
            go.transform.LookAt(carsAt + Vector3.up * 0.6f);
            Render(camera, "00_cars");

            go.transform.position = carsAt - ahead * 8f - right * 5f + Vector3.up * 2.5f;
            go.transform.LookAt(carsAt + Vector3.up * 0.6f);
            Render(camera, "00_cars_rear");

            foreach (var (name, from, to, height, side) in Views)
            {
                Vector3 eye = path.PositionAt(from) + path.RightAt(from) * side + Vector3.up * height;
                go.transform.position = eye;
                go.transform.LookAt(path.PositionAt(to) + Vector3.up * 1f);
                Render(camera, name);
            }

            // Hood view from each car's own mount, as ChaseCamera places it.
            camera.fieldOfView = 60f;
            for (int i = 0; i < cars.Length; i++)
            {
                if (hoods[i] == null)
                    continue;
                go.transform.SetPositionAndRotation(hoods[i].position, hoods[i].parent.rotation);
                Render(camera, $"11_hood_{cars[i]}");
            }

            EditorSceneManager.OpenScene("Assets/Game/Scenes/MainMenu.unity", OpenSceneMode.Single);
            var menuCamera = Camera.main;
            if (menuCamera != null)
                Render(menuCamera, "10_menu_backdrop");

            Debug.Log($"Shots: written to {Path.GetFullPath(Folder)}.");
        }

        static void Render(Camera camera, string name)
        {
            var target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
            var previous = camera.targetTexture;
            camera.targetTexture = target;
            var request = new RenderPipeline.StandardRequest { destination = target };
            if (RenderPipeline.SupportsRenderRequest(camera, request))
                RenderPipeline.SubmitRenderRequest(camera, request);
            else
                camera.Render();

            var active = RenderTexture.active;
            RenderTexture.active = target;
            var texture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            texture.Apply();
            RenderTexture.active = active;
            camera.targetTexture = previous;
            RenderTexture.ReleaseTemporary(target);

            File.WriteAllBytes(Path.Combine(Folder, name + ".jpg"), texture.EncodeToJPG(85));
            Object.DestroyImmediate(texture);
        }
    }
}
