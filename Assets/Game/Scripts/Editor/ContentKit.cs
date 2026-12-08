using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Racing.EditorTools
{
    /// <summary>Asset helpers for the builders: folders, materials, generated textures, prefabs.</summary>
    static class ContentKit
    {
        public const string ArtRoot = "Assets/Game/Art/Race";

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = Path.GetDirectoryName(path)!.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        public static Material Load(string name, string shader)
        {
            string path = $"{ArtRoot}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            var wanted = Shader.Find(shader);
            if (material == null)
            {
                material = new Material(wanted);
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != wanted)
            {
                material.shader = wanted;
            }

            return material;
        }

        public const string FullLit = "Universal Render Pipeline/Lit", SimpleLit = "Universal Render Pipeline/Simple Lit";

        /// <summary>Rough non-metals at or below this smoothness are drawn with Simple Lit.</summary>
        public const float MatteSmoothness = 0.3f;

        /// <summary>
        /// An opaque surface. Rough non-metals (most of the track) get Simple Lit: at this
        /// smoothness URP Lit's highlight and reflection-probe terms barely show, and dropping them
        /// saved about 1 ms a frame in a browser on a laptop GPU (Docs/Performance.md). Glossy or metal
        /// surfaces keep Lit.
        /// </summary>
        public static Material Lit(string name, Color color, Texture2D texture = null, Vector2? tiling = null, float smoothness = 0.15f, float metallic = 0f)
            => Surface(name, metallic <= 0f && smoothness <= MatteSmoothness ? SimpleLit : FullLit, color, texture, tiling, smoothness, metallic);

        static Material Surface(string name, string shader, Color color, Texture2D texture, Vector2? tiling, float smoothness, float metallic)
        {
            var material = Load(name, shader);
            material.SetColor("_BaseColor", color);
            material.SetTexture("_BaseMap", texture);
            material.SetTextureScale("_BaseMap", tiling ?? Vector2.one);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(material);
            return material;
        }

        public static Material Emissive(string name, Color color, float intensity)
        {
            var material = Surface(name, FullLit, color * 0.4f, null, null, 0.5f, 0f);
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * intensity);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(material);
            return material;
        }

        public static Material Transparent(string name, Color color, float smoothness = 0.9f)
        {
            var material = Surface(name, FullLit, color, null, null, smoothness, 0f);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_ZWrite", 0f);
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        public static Material Unlit(string name, Color color)
        {
            var material = Load(name, "Universal Render Pipeline/Unlit");
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            return material;
        }

        public static Material Particles(string name, Texture2D texture, bool additive)
        {
            var material = Load(name, "Universal Render Pipeline/Particles/Unlit");
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", additive ? 2f : 0f);
            material.SetFloat("_ZWrite", 0f);
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", additive ? (int)BlendMode.One : (int)BlendMode.OneMinusSrcAlpha);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (additive) material.EnableKeyword("_BLENDMODE_ADD");
            else material.DisableKeyword("_BLENDMODE_ADD");
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        public delegate Color32 Painter(int x, int y, int size);

        public static Texture2D Texture(string name, int size, Painter paint, bool alpha = false, TextureWrapMode wrap = TextureWrapMode.Repeat)
        {
            string path = $"{ArtRoot}/{name}.png";
            if (!File.Exists(path))
            {
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                        pixels[y * size + x] = paint(x, y, size);
                texture.SetPixels32(pixels);
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.wrapMode = wrap;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 4;
                importer.mipmapEnabled = true;
                importer.alphaIsTransparency = alpha;
                importer.maxTextureSize = 512;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Tileable value noise, 0..1.</summary>
        public static float Noise(int x, int y, int size, int cells, int seed)
        {
            float fx = x / (float)size * cells, fy = y / (float)size * cells;
            int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
            float tx = fx - x0, ty = fy - y0;
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);
            float a = Hash(x0 % cells, y0 % cells, seed), b = Hash((x0 + 1) % cells, y0 % cells, seed);
            float c = Hash(x0 % cells, (y0 + 1) % cells, seed), d = Hash((x0 + 1) % cells, (y0 + 1) % cells, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
                h = (h ^ (h >> 13)) * 1274126177u;
                return (h ^ (h >> 16)) / (float)uint.MaxValue;
            }
        }

        public static float Fractal(int x, int y, int size, int seed)
        {
            return Noise(x, y, size, 4, seed) * 0.5f + Noise(x, y, size, 8, seed + 1) * 0.25f +
                   Noise(x, y, size, 16, seed + 2) * 0.15f + Noise(x, y, size, 64, seed + 3) * 0.1f;
        }

        public static GameObject SavePrefab(GameObject root, string path)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        public static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, Material material, bool collider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            if (!collider)
                Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            if (material != null)
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }
    }
}
