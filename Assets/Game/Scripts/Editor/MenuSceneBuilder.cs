using Racing.Race;
using Racing.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Racing.EditorTools
{
    /// <summary>
    /// Builds the main menu scene: a dim garage with three lit spots on the floor where the car
    /// previews turn, a camera, lights and the menu component. Safe to run again.
    /// </summary>
    public static class MenuSceneBuilder
    {
        public const string ScenePath = "Assets/Game/Scenes/MainMenu.unity";

        [MenuItem("Tools/Racing/Build Main Menu")]
        public static void Build()
        {
            var assets = AssetDatabase.LoadAssetAtPath<RaceAssets>(RaceContentBuilder.AssetsPath);
            if (assets == null)
                assets = RaceContentBuilder.Build();

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var floorTexture = ContentKit.Texture("Garage_Floor", 256, (x, y, s) =>
            {
                var c = Color.Lerp(new Color(0.3f, 0.3f, 0.3f), new Color(0.42f, 0.41f, 0.4f), ContentKit.Fractal(x, y, s, 201));
                if (x % 128 < 2 || y % 128 < 2)
                    c *= 0.6f;
                return c;
            });
            var floor = ContentKit.Lit("Garage_Floor", Color.white, floorTexture, new Vector2(8f, 8f), 0.35f);
            var wall = ContentKit.Lit("Garage_Wall", new Color(0.55f, 0.55f, 0.55f), AssetDatabase.LoadAssetAtPath<Texture2D>(ContentKit.ArtRoot + "/Corrugated.png"), new Vector2(10f, 2f), 0.3f, 0.3f);
            var hazard = ContentKit.Texture("Hazard", 64, (x, y, s) => ((x + y) / 16 % 2 == 0) ? new Color(0.95f, 0.7f, 0.05f) : new Color(0.08f, 0.08f, 0.08f));
            var stripe = ContentKit.Lit("Hazard", Color.white, hazard, new Vector2(12f, 1f), 0.3f);

            var root = new GameObject("Garage").transform;
            Box("Floor", root, new Vector3(0f, -0.5f, 0f), new Vector3(60f, 1f, 60f), floor);
            Box("Back Wall", root, new Vector3(0f, 6f, 9f), new Vector3(60f, 14f, 0.5f), wall);
            Box("Left Wall", root, new Vector3(-14f, 6f, 0f), new Vector3(0.5f, 14f, 40f), wall);
            Box("Right Wall", root, new Vector3(14f, 6f, 0f), new Vector3(0.5f, 14f, 40f), wall);
            Box("Hazard Stripe", root, new Vector3(0f, 0.6f, 8.7f), new Vector3(28f, 0.5f, 0.1f), stripe);

            var pedestals = new Transform[3];
            // One player: the car stands right of the garage panel. Two: one car behind each panel.
            // The pedestals are bare pivots at floor height: the menu turns them and sets each car's
            // wheels on the floor; no disc under the car.
            var spots = new[] { new Vector3(1.9f, 0f, 1.2f), new Vector3(-3.4f, 0f, 1.6f), new Vector3(3.4f, 0f, 1.6f) };
            for (int i = 0; i < pedestals.Length; i++)
            {
                var pedestal = new GameObject("Pedestal " + i).transform;
                pedestal.SetParent(root, false);
                pedestal.localPosition = spots[i];
                pedestal.localRotation = Quaternion.Euler(0f, 210f, 0f);
                pedestals[i] = pedestal;
            }

            var cameraGo = new GameObject("Menu Camera");
            var camera = cameraGo.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.05f, 0.05f, 0.06f);
            camera.fieldOfView = 40f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 200f;
            cameraGo.transform.position = new Vector3(0f, 2.6f, -11.5f);
            cameraGo.transform.LookAt(new Vector3(0f, 0.5f, 1.4f));
            cameraGo.AddComponent<AudioListener>();
            cameraGo.tag = "MainCamera";

            var key = new GameObject("Key Light").AddComponent<Light>();
            key.type = LightType.Directional;
            key.color = new Color(1f, 0.9f, 0.8f);
            key.intensity = 0.5f;
            key.shadows = LightShadows.Soft;
            key.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            for (int i = 0; i < spots.Length; i++)
            {
                var spot = new GameObject("Spot " + i).AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.color = new Color(1f, 0.85f, 0.65f);
                spot.intensity = 60f;
                spot.range = 14f;
                spot.spotAngle = 50f;
                spot.shadows = LightShadows.Soft;
                spot.transform.position = spots[i] + new Vector3(0f, 7f, -2f);
                spot.transform.LookAt(spots[i]);
            }

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.22f, 0.22f, 0.25f);
            RenderSettings.fog = false;

            var menu = new GameObject("Main Menu").AddComponent<MainMenu>();
            menu.assets = assets;
            menu.pedestals = pedestals;

            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath);
            Debug.Log("MenuSceneBuilder: main menu built.");
        }

        static void Box(string name, Transform parent, Vector3 position, Vector3 size, Material material)
        {
            ContentKit.Primitive(PrimitiveType.Cube, name, parent, position, size, material);
        }
    }
}
