using System;
using System.Collections.Generic;
using System.Linq;
using Racing.Data;
using Racing.Driving;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Racing.EditorTools
{
    /// <summary>
    /// Dresses a car prefab with its Kenney Car Kit 3.1 model (CC0, Assets/ThirdParty/Kenney/CarKit):
    /// the body meshes under "Body", one model wheel under each wheel's "Visual" pivot, the kit's
    /// palette material, and the <see cref="CarPaintable"/> data that lets <see cref="CarPaint"/>
    /// repaint the body at runtime. The physics rig (colliders, anchors, pivots) is not touched.
    /// </summary>
    static class CarModels
    {
        const string KitRoot = "Assets/ThirdParty/Kenney/CarKit";
        const string PalettePath = KitRoot + "/Textures/colormap.png";

        // The kit's colormap is a grid of 8 × 4 swatches, 64 × 128 texels each at 512²: a flat
        // colour on the left half, a shaded ramp of it on the right half. The models sample the ramps.
        const int PaletteColumns = 8;
        const int PaletteRows = 4;

        static string ModelPath(string chassis) => chassis switch
        {
            "Stray" => $"{KitRoot}/hatchback-sports.fbx",
            "Outlaw" => $"{KitRoot}/sedan-sports.fbx",
            "Mule" => $"{KitRoot}/truck.fbx",
            _ => throw new ArgumentException($"CarModels: no Kenney model for chassis {chassis}."),
        };

        /// <summary>
        /// Builds the visual of one car. <paramref name="root"/> is the car, <paramref name="body"/>
        /// its empty "Body" child, and the wheel anchors and pivots must already be in place.
        /// </summary>
        public static void Dress(Transform root, Transform body, CarPresets.Chassis chassis, CarStats stats, WheelSetup[] wheels)
        {
            string path = ModelPath(chassis.Name);
            PrepareModel(path);
            var palette = PreparePalette();
            ContentKit.EnsureFolder(ContentKit.ArtRoot);
            var bodyMaterial = ContentKit.Lit("CarKit_Body", Color.white, palette, Vector2.one, 0.45f);
            var wheelMaterial = ContentKit.Lit("CarKit_Wheel", Color.white, palette, Vector2.one, 0.1f);

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null)
                throw new InvalidOperationException($"CarModels: {path} did not import as a model.");

            // A plain copy, not a prefab instance: the car prefab keeps only references to the
            // FBX's meshes, not to its hierarchy. The holder takes the fit; the copy keeps the
            // transform the importer gave it.
            var holder = new GameObject("Model").transform;
            holder.SetParent(body, false);
            var model = Object.Instantiate(asset, holder, false);
            model.name = asset.name;
            foreach (var collider in model.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);
            foreach (var animator in model.GetComponentsInChildren<Animator>(true))
                Object.DestroyImmediate(animator);

            var filters = model.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).ToList();
            var wheelFilters = filters.Where(f => Has(f.name, "wheel")).ToList();
            var bodyFilters = filters.Except(wheelFilters).ToList();
            if (wheelFilters.Count != 4 || bodyFilters.Count == 0)
                throw new InvalidOperationException(
                    $"CarModels: {path} should hold body meshes and four meshes named wheel-*; found {bodyFilters.Count} and {wheelFilters.Count}.");

            // Face +Z like the rig. The node names say which end is the front.
            var namedFront = wheelFilters.Where(f => Has(f.name, "front")).ToList();
            var namedRear = wheelFilters.Where(f => Has(f.name, "back") || Has(f.name, "rear")).ToList();
            if (namedFront.Count == 2 && namedRear.Count == 2)
            {
                if (namedFront.Average(f => BoundsIn(root, f).center.z) < namedRear.Average(f => BoundsIn(root, f).center.z))
                    holder.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
            else
            {
                Debug.LogWarning($"CarModels: {asset.name} has no front/back wheel names; assuming it faces +Z.");
            }

            // The model's body is as long as the body collider, so what you see is what you hit,
            // nose and tail. Kenney's cars are toy-proportioned: at that length the Outlaw and the
            // Mule would be a third wider than their colliders and overhang walls and other cars,
            // so the width comes down to the collider's (plus a little for the mirrors) and the
            // height comes down half as much.
            var bodyBounds = BoundsIn(root, bodyFilters[0]);
            foreach (var filter in bodyFilters)
                bodyBounds.Encapsulate(BoundsIn(root, filter));
            float scale = chassis.Body.z / bodyBounds.size.z;
            float widthScale = Mathf.Min(scale, chassis.Body.x * 1.04f / bodyBounds.size.x);
            var scales = new Vector3(widthScale, Mathf.Lerp(widthScale, scale, 0.5f), scale);
            holder.localScale = scales;

            // Axles by position: the two wheels furthest forward are the front axle; in each
            // axle the one with the smaller x is the left wheel.
            var modelWheels = wheelFilters.OrderByDescending(f => BoundsIn(root, f).center.z).ToList();
            var modelFront = modelWheels.Take(2).OrderBy(f => BoundsIn(root, f).center.x).ToList();
            var modelRear = modelWheels.Skip(2).OrderBy(f => BoundsIn(root, f).center.x).ToList();

            // Move the model so its wheel centres meet the rig's wheel centres at rest: same height,
            // the same point midway between the axles, centred left to right. When the wheelbases
            // differ, each axle is off by half the difference.
            Vector3 modelFrontMid = Mid(root, modelFront), modelRearMid = Mid(root, modelRear);
            var rigFront = wheels.Where(w => w.axle == Axle.Front).Select(w => root.InverseTransformPoint(w.visual.position)).ToList();
            var rigRear = wheels.Where(w => w.axle == Axle.Rear).Select(w => root.InverseTransformPoint(w.visual.position)).ToList();
            float rigWheelY = rigFront.Concat(rigRear).Average(p => p.y);
            float rigAxleMid = (rigFront.Average(p => p.z) + rigRear.Average(p => p.z)) * 0.5f;
            var offset = new Vector3(
                -(modelFrontMid.x + modelRearMid.x) * 0.5f,
                rigWheelY - (modelFrontMid.y + modelRearMid.y) * 0.5f,
                rigAxleMid - (modelFrontMid.z + modelRearMid.z) * 0.5f);
            holder.position += root.TransformVector(offset);

            for (int i = 0; i < 4; i++)
            {
                var filter = i < 2 ? modelFront[i] : modelRear[i - 2];
                bool front = i < 2, left = i % 2 == 0;
                var setup = wheels.FirstOrDefault(w => w != null && (w.axle == Axle.Front) == front && w.left == left);
                if (setup?.visual == null)
                    throw new InvalidOperationException($"CarModels: the rig has no {(front ? "front" : "rear")} {(left ? "left" : "right")} wheel pivot.");
                if (Has(filter.name, left ? "right" : "left"))
                    Debug.LogWarning($"CarModels: {asset.name}/{filter.name} sits on the {(left ? "left" : "right")}; is the import mirrored?");
                MountWheel(filter, setup.visual, stats.wheelRadius);
                SetMaterial(filter, wheelMaterial);
            }

            foreach (var filter in bodyFilters)
                SetMaterial(filter, bodyMaterial);

            var hood = HoodCamera(root, bodyFilters);

            var (cells, reference) = PaintCells(bodyFilters, palette, asset.name);
            var paintable = root.gameObject.AddComponent<CarPaintable>();
            paintable.renderers = bodyFilters.Select(f => f.GetComponent<MeshRenderer>()).Where(r => r != null).Cast<Renderer>().ToArray();
            paintable.baseMaterial = bodyMaterial;
            paintable.palette = palette;
            paintable.cells = cells;
            paintable.referenceLuminance = reference;

            Debug.Log($"CarModels: {chassis.Name} = {asset.name}, scale {scales:F3}, body {Vector3.Scale(bodyBounds.size, scales):F2} m, " +
                      $"model wheelbase {modelFrontMid.z - modelRearMid.z:F2} m vs rig {rigFront.Average(p => p.z) - rigRear.Average(p => p.z):F2} m, " +
                      $"paint cells {string.Join(" ", cells.Select(c => $"({c.x:F3},{c.y:F3})"))}, hood camera {hood:F2}.");
        }

        const float HoodFromFront = 0.28f; // where along the body the hood camera sits, as a share of its length from the nose
        const float HoodClearance = 0.16f; // how far above the body under it

        /// <summary>
        /// Adds the "HoodCamera" mount <see cref="Racing.Cameras.ChaseCamera"/> uses in hood view:
        /// on the centre line, a little over a quarter of the way back from the nose, and clear
        /// of every body vertex in a 0.9 m by 0.6 m patch under it. A fixed offset sat inside the
        /// taller bodies and showed their insides (15:42 playtest). Returns its local position.
        /// </summary>
        static Vector3 HoodCamera(Transform root, List<MeshFilter> bodies)
        {
            var points = new List<Vector3>();
            foreach (var filter in bodies)
            {
                var matrix = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                foreach (var v in filter.sharedMesh.vertices)
                    points.Add(matrix.MultiplyPoint3x4(v));
            }

            float front = points.Max(p => p.z), back = points.Min(p => p.z);
            float z = front - (front - back) * HoodFromFront;
            float top = points.Where(p => Mathf.Abs(p.x) < 0.45f && Mathf.Abs(p.z - z) < 0.3f).Select(p => p.y).DefaultIfEmpty(points.Max(p => p.y)).Max();
            var mount = new GameObject("HoodCamera").transform;
            mount.SetParent(root, false);
            mount.localPosition = new Vector3(0f, top + HoodClearance, z);
            return mount.localPosition;
        }

        /// <summary>
        /// Moves a model wheel under the rig's spinning pivot: centred on the pivot, as tall as the
        /// physics wheel, axle along the pivot's X. Orientation and the uniform positive scale sit on
        /// the mesh; the pivot stays as built, so CarController's spin rolls every wheel forward.
        /// </summary>
        static void MountWheel(MeshFilter wheel, Transform pivot, float radius)
        {
            var t = wheel.transform;
            var rotation = Quaternion.Inverse(pivot.rotation) * t.rotation;
            t.SetParent(pivot, false);
            t.name = "Wheel";
            t.localRotation = rotation;
            t.localScale = Vector3.one;
            t.localPosition = Vector3.zero;

            var unit = BoundsIn(pivot, wheel);
            float diameter = Mathf.Max(unit.size.y, unit.size.z);
            float scale = diameter > 0.001f ? 2f * radius / diameter : 1f;
            t.localScale = Vector3.one * scale;
            t.localPosition = -(rotation * (wheel.sharedMesh.bounds.center * scale));
        }

        static void SetMaterial(MeshFilter filter, Material material)
        {
            if (!filter.TryGetComponent(out MeshRenderer renderer))
                return;
            var materials = new Material[Mathf.Max(1, filter.sharedMesh.subMeshCount)];
            for (int i = 0; i < materials.Length; i++)
                materials[i] = material;
            renderer.sharedMaterials = materials;
        }

        /// <summary>
        /// Finds the palette swatches that carry the body colour: the body's triangles, weighted by
        /// area, vote for the swatch their UVs sample. Grey glass and black trim usually cover more
        /// of the body than the paint, so only colourful swatches count; the most used one wins,
        /// plus any other at least half as used. Its reference luminance is the area-weighted mean
        /// of what the body samples there, so the paint colour is the body's average colour.
        /// </summary>
        static (Rect[] cells, float[] reference) PaintCells(List<MeshFilter> bodies, Texture2D palette, string label)
        {
            int width = palette.width, height = palette.height;
            var pixels = palette.GetPixels32();
            int count = PaletteColumns * PaletteRows;
            var area = new double[count];
            var luminance = new double[count];

            foreach (var filter in bodies)
            {
                var mesh = filter.sharedMesh;
                var vertices = mesh.vertices;
                var uvs = mesh.uv;
                var triangles = mesh.triangles;
                if (uvs.Length != vertices.Length)
                    continue;
                var toWorld = filter.transform.localToWorldMatrix;
                for (int i = 0; i + 2 < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    Vector3 pa = toWorld.MultiplyPoint3x4(vertices[a]);
                    Vector3 pb = toWorld.MultiplyPoint3x4(vertices[b]);
                    Vector3 pc = toWorld.MultiplyPoint3x4(vertices[c]);
                    float triangleArea = Vector3.Cross(pb - pa, pc - pa).magnitude * 0.5f;
                    Vector2 uv = (uvs[a] + uvs[b] + uvs[c]) / 3f;
                    float u = Mathf.Repeat(uv.x, 1f), v = Mathf.Repeat(uv.y, 1f);
                    int x = Mathf.Min((int)(u * width), width - 1), y = Mathf.Min((int)(v * height), height - 1);
                    int cell = Mathf.Min((int)(u * PaletteColumns), PaletteColumns - 1) + PaletteColumns * Mathf.Min((int)(v * PaletteRows), PaletteRows - 1);
                    area[cell] += triangleArea;
                    luminance[cell] += triangleArea * CarPaint.Luminance(pixels[y * width + x]);
                }
            }

            int best = -1;
            var colourful = new bool[count];
            for (int cell = 0; cell < count; cell++)
            {
                if (area[cell] <= 0.0)
                    continue;
                int column = cell % PaletteColumns, row = cell / PaletteColumns;
                int fx = Mathf.Min((int)((column + 0.25f) / PaletteColumns * width), width - 1);
                int fy = Mathf.Min((int)((row + 0.5f) / PaletteRows * height), height - 1);
                Color flat = pixels[fy * width + fx];
                Color.RGBToHSV(flat, out _, out float saturation, out float value);
                colourful[cell] = saturation >= 0.3f && value >= 0.25f;
                if (colourful[cell] && (best < 0 || area[cell] > area[best]))
                    best = cell;
            }

            if (best < 0)
            {
                Debug.LogWarning($"CarModels: found no body colour in {label}'s palette cells; it will not take paint.");
                return (Array.Empty<Rect>(), Array.Empty<float>());
            }

            var cells = new List<Rect>();
            var reference = new List<float>();
            for (int cell = 0; cell < count; cell++)
            {
                if (!colourful[cell] || area[cell] < area[best] * 0.5)
                    continue;
                int column = cell % PaletteColumns, row = cell / PaletteColumns;
                cells.Add(new Rect(column / (float)PaletteColumns, row / (float)PaletteRows, 1f / PaletteColumns, 1f / PaletteRows));
                reference.Add((float)(luminance[cell] / area[cell]));
            }

            return (cells.ToArray(), reference.ToArray());
        }

        /// <summary>Import settings the builder relies on: no materials, rig or animation from the FBX, readable meshes.</summary>
        static void PrepareModel(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null)
                throw new InvalidOperationException($"CarModels: {path} is missing or is not a model.");
            if (importer.materialImportMode == ModelImporterMaterialImportMode.None && importer.animationType == ModelImporterAnimationType.None &&
                !importer.importAnimation && !importer.importCameras && !importer.importLights && importer.isReadable && !importer.addCollider)
                return;

            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.isReadable = true;
            importer.addCollider = false;
            importer.SaveAndReimport();
        }

        /// <summary>
        /// The palette: flat colour cells, so point filtering and no mipmaps (both would blend
        /// neighbouring cells), no compression (block artefacts bleed across cells), and readable,
        /// because <see cref="CarPaint"/> copies it at runtime.
        /// </summary>
        static Texture2D PreparePalette()
        {
            var importer = AssetImporter.GetAtPath(PalettePath) as TextureImporter;
            if (importer == null)
                throw new InvalidOperationException($"CarModels: {PalettePath} is missing or is not a texture.");

            bool changed = false;
            if (importer.textureType != TextureImporterType.Default || !importer.sRGBTexture || importer.mipmapEnabled ||
                importer.filterMode != FilterMode.Point || importer.wrapMode != TextureWrapMode.Clamp ||
                importer.textureCompression != TextureImporterCompression.Uncompressed || !importer.isReadable)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Point;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.isReadable = true;
                changed = true;
            }

            foreach (var platform in new[] { "WebGL", "Standalone" })
            {
                var settings = importer.GetPlatformTextureSettings(platform);
                if (settings.overridden && settings.format != TextureImporterFormat.RGBA32)
                {
                    settings.format = TextureImporterFormat.RGBA32;
                    importer.SetPlatformTextureSettings(settings);
                    changed = true;
                }
            }

            if (changed)
                importer.SaveAndReimport();

            var palette = AssetDatabase.LoadAssetAtPath<Texture2D>(PalettePath);
            if (palette == null || !palette.isReadable)
                throw new InvalidOperationException($"CarModels: {PalettePath} did not import as a readable texture.");
            return palette;
        }

        /// <summary>Axis-aligned bounds of a mesh in <paramref name="space"/>'s local coordinates.</summary>
        static Bounds BoundsIn(Transform space, MeshFilter filter)
        {
            var local = filter.sharedMesh.bounds;
            var matrix = space.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var result = new Bounds(matrix.MultiplyPoint3x4(local.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                result.Encapsulate(matrix.MultiplyPoint3x4(corner));
            }

            return result;
        }

        static Vector3 Mid(Transform space, List<MeshFilter> filters)
        {
            var sum = Vector3.zero;
            foreach (var filter in filters)
                sum += BoundsIn(space, filter).center;
            return sum / filters.Count;
        }

        static bool Has(string name, string part) => name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
