using System.Collections.Generic;
using System.IO;
using Racing.Cameras;
using Racing.Data;
using Racing.Driving;
using Racing.Lab;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Racing.EditorTools
{
    /// <summary>
    /// Builds the CarLab test ground from code: data assets, the car prefabs (Kenney Car Kit
    /// models on a box-collider rig, see <see cref="CarModels"/>) and the scene. Safe to run
    /// again; existing data assets keep their tuning unless reset.
    /// </summary>
    public static class CarLabBuilder
    {
        const string DataRoot = "Assets/Game/Data";
        const string ArtRoot = "Assets/Game/Art/Lab";
        const string PrefabRoot = "Assets/Game/Prefabs/Cars";
        const string ScenePath = "Assets/Game/Scenes/CarLab.unity";
        const float GridCell = 10f;

        [MenuItem("Tools/Racing/Build CarLab")]
        public static void Build() => Build(resetTuning: false);

        [MenuItem("Tools/Racing/Reset Car Tuning To Presets")]
        public static void ResetTuning()
        {
            if (Application.isBatchMode || EditorUtility.DisplayDialog("Reset car tuning",
                    "Write the preset values over the Stray, Outlaw and Mule stats, the assist profiles and the surfaces?",
                    "Reset", "Cancel"))
                Build(resetTuning: true);
        }

        static void Build(bool resetTuning)
        {
            foreach (var folder in new[] { DataRoot + "/Cars", DataRoot + "/Assists", DataRoot + "/Surfaces", ArtRoot, PrefabRoot })
                EnsureFolder(folder);

            var surfaces = BuildSurfaces(resetTuning);
            var assists = BuildAssists(resetTuning);

            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var grid = GridTexture();
            var prefabs = new List<CarController>();
            foreach (var chassis in CarPresets.AllChassis)
            {
                var stats = Asset<CarStats>($"{DataRoot}/Cars/{chassis.Name}.asset", resetTuning,
                    s => CarPresets.ApplyStats(s, chassis));
                prefabs.Add(CarPrefab(chassis, stats, surfaces["Asphalt"]));
            }

            BuildScene(prefabs.ToArray(), assists, surfaces, grid);
            AssetDatabase.SaveAssets();
            Debug.Log($"CarLabBuilder: CarLab built{(resetTuning ? " with preset tuning" : "")}.");
        }

        static Dictionary<string, SurfaceDefinition> BuildSurfaces(bool reset)
        {
            var result = new Dictionary<string, SurfaceDefinition>();
            foreach (var (name, grip, rolling, drag, dust, _) in CarPresets.Surfaces)
            {
                result[name] = Asset<SurfaceDefinition>($"{DataRoot}/Surfaces/{name}.asset", reset, s =>
                {
                    s.displayName = name;
                    s.gripMultiplier = grip;
                    s.rollingResistance = rolling;
                    s.drag = drag;
                    s.emitsDust = dust;
                    s.splashes = name == "Water";
                });
            }

            return result;
        }

        static AssistProfile[] BuildAssists(bool reset)
        {
            var result = new AssistProfile[CarPresets.AssistProfiles.Length];
            for (int i = 0; i < result.Length; i++)
            {
                string profile = CarPresets.AssistProfiles[i];
                result[i] = Asset<AssistProfile>($"{DataRoot}/Assists/{profile}.asset", reset,
                    a => CarPresets.ApplyAssists(a, profile));
            }

            return result;
        }

        /// <summary>Loads the asset, or creates it with the preset. With reset, writes the preset over it, keeping its GUID.</summary>
        static T Asset<T>(string path, bool reset, System.Action<T> preset) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null && !reset)
                return existing;

            var fresh = ScriptableObject.CreateInstance<T>();
            preset(fresh);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(fresh, path);
                return fresh;
            }

            EditorUtility.CopySerialized(fresh, existing);
            existing.name = Path.GetFileNameWithoutExtension(path);
            Object.DestroyImmediate(fresh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        static CarController CarPrefab(CarPresets.Chassis chassis, CarStats stats, SurfaceDefinition defaultSurface)
        {
            var root = new GameObject(chassis.Name);
            var bodyCollider = root.AddComponent<BoxCollider>();
            bodyCollider.size = chassis.Body;
            var cabinCollider = root.AddComponent<BoxCollider>();
            cabinCollider.size = chassis.Cabin;
            cabinCollider.center = new Vector3(0f, (chassis.Body.y + chassis.Cabin.y) * 0.5f, chassis.CabinZ);
            var bodyMaterial = PhysicsMaterialAsset();
            bodyCollider.sharedMaterial = bodyMaterial;
            cabinCollider.sharedMaterial = bodyMaterial;

            var controller = root.AddComponent<CarController>();
            var rigidbody = root.GetComponent<Rigidbody>();
            rigidbody.mass = stats.mass;
            rigidbody.interpolation = RigidbodyInterpolation.Interpolate;
            rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            controller.stats = stats;
            controller.defaultSurface = defaultSurface;

            var visual = new GameObject("Body").transform;
            visual.SetParent(root.transform, false);

            var wheelsRoot = new GameObject("Wheels").transform;
            wheelsRoot.SetParent(root.transform, false);

            float sag = stats.mass * 9.81f / 4f / stats.springStiffness;
            float anchorY = stats.wheelRadius + stats.restLength - sag - chassis.BodyCenterHeight;
            float frontZ = chassis.Wheelbase * 0.5f + chassis.AxleOffsetZ;
            float rearZ = -chassis.Wheelbase * 0.5f + chassis.AxleOffsetZ;

            var setups = new WheelSetup[4];
            int index = 0;
            foreach (var (label, axle, left) in new[] { ("FL", Axle.Front, true), ("FR", Axle.Front, false), ("RL", Axle.Rear, true), ("RR", Axle.Rear, false) })
            {
                var anchor = new GameObject($"Wheel_{label}").transform;
                anchor.SetParent(wheelsRoot, false);
                anchor.localPosition = new Vector3((left ? -0.5f : 0.5f) * chassis.Track, anchorY, axle == Axle.Front ? frontZ : rearZ);

                var pivot = new GameObject("Visual").transform;
                pivot.SetParent(anchor, false);
                pivot.localPosition = new Vector3(0f, -(stats.restLength - sag), 0f);

                setups[index++] = new WheelSetup { anchor = anchor, visual = pivot, axle = axle, left = left };
            }

            controller.wheels = setups;

            // The body mesh under "Body", a model wheel under each "Visual" pivot, paint data.
            CarModels.Dress(root.transform, visual, chassis, stats, setups);

            string path = $"{PrefabRoot}/{chassis.Name}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<CarController>();
        }

        static void BuildScene(CarController[] prefabs, AssistProfile[] assists, Dictionary<string, SurfaceDefinition> surfaces, Texture2D grid)
        {
            var environment = new GameObject("Environment").transform;

            Ground("Ground_Dirt", environment, new Vector3(0f, -0.02f, 400f), new Vector2(2400f, 2400f), surfaces["Dirt"], grid);
            Ground("Pad_Asphalt", environment, new Vector3(0f, 0f, 0f), new Vector2(260f, 260f), surfaces["Asphalt"], grid);
            Ground("Straight_Asphalt", environment, new Vector3(0f, 0f, 830f), new Vector2(30f, 1400f), surfaces["Asphalt"], grid);
            Ground("Field_Gravel", environment, new Vector3(270f, 0f, 0f), new Vector2(260f, 260f), surfaces["Gravel"], grid);
            Ground("Patch_Mud", environment, new Vector3(-210f, 0f, -60f), new Vector2(120f, 120f), surfaces["Mud"], grid);
            Ground("Ford_Water", environment, new Vector3(-210f, 0f, 40f), new Vector2(120f, 40f), surfaces["Water"], grid);

            var concrete = LabMaterial("Concrete", new Color(0.7f, 0.68f, 0.6f), grid, new Vector2(2f, 2f), 0.15f);
            var jump = new GameObject("Tabletop").transform;
            jump.SetParent(environment, false);
            Slope("Kicker", jump, new Vector3(-80f, 0f, -70f), new Vector3(-80f, 1.6f, -58f), 10f, concrete, surfaces["Asphalt"]);
            Solid("Table", jump, new Vector3(-80f, 0.8f, -50f), new Vector3(10f, 1.6f, 16f), concrete, surfaces["Asphalt"]);
            Slope("Landing", jump, new Vector3(-80f, 1.6f, -42f), new Vector3(-80f, 0f, -30f), 10f, concrete, surfaces["Asphalt"]);

            var cone = LabMaterial("Cone", new Color(1f, 0.45f, 0.05f), null, Vector2.one, 0.3f);
            var cones = new GameObject("Cones").transform;
            cones.SetParent(environment, false);
            for (int i = 0; i < 10; i++)
                Cone(cones, new Vector3(40f, 0f, -100f + i * 16f), cone);
            for (int i = 0; i < 24; i++)
            {
                float angle = i * Mathf.PI * 2f / 24f;
                Cone(cones, new Vector3(-60f + Mathf.Cos(angle) * 25f, 0f, 80f + Mathf.Sin(angle) * 25f), cone);
            }

            var bumps = new GameObject("Bumps").transform;
            bumps.SetParent(environment, false);
            var bumpMaterial = LabMaterial("Bump", new Color(0.5f, 0.48f, 0.42f), null, Vector2.one, 0.1f);
            for (int i = 0; i < 30; i++)
            {
                var bump = Primitive(PrimitiveType.Cylinder, $"Bump_{i:00}", bumps, new Vector3(300f, 0f, -60f + i * 4f),
                    new Vector3(0.5f, 6f, 0.5f), bumpMaterial, keepCollider: true);
                bump.localRotation = Quaternion.Euler(0f, 0f, 90f);
                bump.gameObject.AddComponent<SurfaceTag>().surface = surfaces["Gravel"];
            }

            var spawn = new GameObject("Spawn").transform;
            spawn.SetPositionAndRotation(new Vector3(0f, 1.2f, -110f), Quaternion.identity);

            var mainCamera = Camera.main;
            mainCamera.farClipPlane = 3000f;
            mainCamera.gameObject.AddComponent<CinemachineBrain>();

            var chaseObject = new GameObject("Chase Camera");
            var cinemachineCamera = chaseObject.AddComponent<CinemachineCamera>();
            var lens = cinemachineCamera.Lens;
            lens.FieldOfView = 60f;
            lens.NearClipPlane = 0.1f;
            lens.FarClipPlane = 3000f;
            cinemachineCamera.Lens = lens;
            var chase = chaseObject.AddComponent<ChaseCamera>();
            chaseObject.transform.position = spawn.position + new Vector3(0f, 2.2f, -6.5f);

            var labObject = new GameObject("CarLab");
            var lab = labObject.AddComponent<CarLab>();
            var hud = labObject.AddComponent<CarDebugHud>();
            hud.lab = lab;
            lab.carPrefabs = prefabs;
            lab.assistProfiles = assists;
            lab.startAssists = 1;
            lab.spawnPoint = spawn;
            lab.chaseCamera = chase;
            lab.hud = hud;

            var light = Object.FindFirstObjectByType<Light>();
            if (light != null)
                light.transform.rotation = Quaternion.Euler(45f, -35f, 0f);

            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath);
        }

        static void Ground(string name, Transform parent, Vector3 top, Vector2 size, SurfaceDefinition surface, Texture2D grid)
        {
            var color = SurfaceColor(surface.displayName);
            var material = LabMaterial($"Ground_{name}", color, grid, size / GridCell, 0.1f);
            var ground = Primitive(PrimitiveType.Cube, name, parent, top - new Vector3(0f, 0.5f, 0f),
                new Vector3(size.x, 1f, size.y), material, keepCollider: true);
            ground.gameObject.AddComponent<SurfaceTag>().surface = surface;
            ground.gameObject.isStatic = true;
        }

        static void Slope(string name, Transform parent, Vector3 from, Vector3 to, float width, Material material, SurfaceDefinition surface)
        {
            const float thickness = 0.5f;
            Vector3 direction = to - from;
            var rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
            Vector3 center = (from + to) * 0.5f - rotation * Vector3.up * (thickness * 0.5f);
            var slope = Primitive(PrimitiveType.Cube, name, parent, center, new Vector3(width, thickness, direction.magnitude),
                material, keepCollider: true);
            slope.rotation = rotation;
            slope.gameObject.AddComponent<SurfaceTag>().surface = surface;
            slope.gameObject.isStatic = true;
        }

        static void Solid(string name, Transform parent, Vector3 center, Vector3 size, Material material, SurfaceDefinition surface)
        {
            var solid = Primitive(PrimitiveType.Cube, name, parent, center, size, material, keepCollider: true);
            solid.gameObject.AddComponent<SurfaceTag>().surface = surface;
            solid.gameObject.isStatic = true;
        }

        static void Cone(Transform parent, Vector3 groundPoint, Material material)
        {
            var cone = Primitive(PrimitiveType.Cube, "Cone", parent, groundPoint + new Vector3(0f, 0.35f, 0f),
                new Vector3(0.4f, 0.7f, 0.4f), material, keepCollider: true);
            var body = cone.gameObject.AddComponent<Rigidbody>();
            body.mass = 4f;
        }

        static Transform Primitive(PrimitiveType type, string name, Transform parent, Vector3 localPosition, Vector3 scale,
            Material material, bool keepCollider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            if (!keepCollider)
                Object.DestroyImmediate(go.GetComponent<Collider>());
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = localPosition;
            t.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return t;
        }

        static Color SurfaceColor(string surface)
        {
            foreach (var entry in CarPresets.Surfaces)
            {
                if (entry.name == surface)
                    return entry.color;
            }

            return Color.gray;
        }

        static Material LabMaterial(string name, Color color, Texture2D texture, Vector2 tiling, float smoothness)
        {
            string path = $"{ArtRoot}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }

            material.SetColor("_BaseColor", color);
            material.SetTexture("_BaseMap", texture);
            material.SetTextureScale("_BaseMap", tiling);
            material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }

        static PhysicsMaterial PhysicsMaterialAsset()
        {
            string path = $"{ArtRoot}/CarBody.asset";
            var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (material != null)
                return material;

            material = new PhysicsMaterial("CarBody")
            {
                dynamicFriction = 0.2f,
                staticFriction = 0.2f,
                bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Minimum,
            };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static Texture2D GridTexture()
        {
            string path = $"{ArtRoot}/Grid.png";
            if (!File.Exists(path))
            {
                const int size = 256;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        bool edge = x < 3 || y < 3 || x >= size - 3 || y >= size - 3;
                        bool half = Mathf.Abs(x - size / 2) < 1 || Mathf.Abs(y - size / 2) < 1;
                        byte value = edge ? (byte)150 : half ? (byte)205 : (byte)255;
                        pixels[y * size + x] = new Color32(value, value, value, 255);
                    }
                }

                texture.SetPixels32(pixels);
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path);

                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 8;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
