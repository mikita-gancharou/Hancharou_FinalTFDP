using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Paints a car's body. The Kenney car models colour everything (body, glass, lights, tyres)
    /// from one palette texture, so tinting the material would tint all of it. Instead the body's
    /// palette cells are repainted in a copy of the palette, each texel keeping its shade
    /// relative to the body colour, and the body renderers get a material that uses the copy.
    /// Plain CPU work on a 512² texture, so it runs on WebGL. Copies are cached per palette,
    /// cells and colour, and shared by every car painted the same.
    /// </summary>
    public static class CarPaint
    {
        const float MaxShade = 2f;
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        static readonly Dictionary<(Material source, Texture2D palette, string cells, int color), Material> cache = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearCache() => cache.Clear();

        /// <summary>Paints the body of <paramref name="car"/>; glass, lights, trim and tyres keep their colours.</summary>
        public static void Apply(GameObject car, Color color)
        {
            if (car == null)
                return;

            var paintable = car.GetComponentInChildren<CarPaintable>(true);
            if (paintable == null)
            {
                TintShell(car, color);
                return;
            }

            var material = Painted(paintable, color);
            if (material == null)
                return;

            foreach (var renderer in paintable.renderers)
            {
                if (renderer == null)
                    continue;
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    materials[i] = material;
                renderer.sharedMaterials = materials;
            }
        }

        /// <summary>Perceived brightness of a palette texel, 0..1, on the stored (sRGB) values.</summary>
        public static float Luminance(Color32 c) => (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f;

        /// <summary>Cars built before the Kenney models: a box named "Shell" with its own material.</summary>
        static void TintShell(GameObject car, Color color)
        {
            foreach (var renderer in car.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.name == "Shell")
                    renderer.material.color = color;
            }
        }

        static Material Painted(CarPaintable paintable, Color color)
        {
            var source = paintable.baseMaterial;
            var palette = paintable.palette;
            if (source == null || palette == null || paintable.cells == null || paintable.cells.Length == 0)
            {
                Debug.LogWarning($"CarPaint: {paintable.name} has no paint cells; rebuild the car prefabs (Tools/Racing/Build CarLab).", paintable);
                return null;
            }

            Color32 paint = color;
            var key = (source, palette, CellsKey(paintable), (paint.r << 16) | (paint.g << 8) | paint.b);
            if (cache.TryGetValue(key, out var cached) && cached != null)
                return cached;

            if (!palette.isReadable)
            {
                Debug.LogWarning($"CarPaint: {palette.name} is not Read/Write enabled, so the cars keep their kit colours.", palette);
                return null;
            }

            var texture = Repaint(palette, paintable, color);
            var material = new Material(source) { name = $"{source.name} {ColorUtility.ToHtmlStringRGB(color)}" };
            if (material.HasProperty(BaseMap))
                material.SetTexture(BaseMap, texture);
            else
                material.mainTexture = texture;
            cache[key] = material;
            return material;
        }

        static Texture2D Repaint(Texture2D palette, CarPaintable paintable, Color color)
        {
            int width = palette.width, height = palette.height;
            var pixels = palette.GetPixels32();

            for (int i = 0; i < paintable.cells.Length; i++)
            {
                var cell = paintable.cells[i];
                float reference = i < paintable.referenceLuminance.Length ? paintable.referenceLuminance[i] : 0f;
                reference = Mathf.Max(reference, 0.01f);

                int x0 = Mathf.Clamp(Mathf.RoundToInt(cell.xMin * width), 0, width);
                int x1 = Mathf.Clamp(Mathf.RoundToInt(cell.xMax * width), 0, width);
                int y0 = Mathf.Clamp(Mathf.RoundToInt(cell.yMin * height), 0, height);
                int y1 = Mathf.Clamp(Mathf.RoundToInt(cell.yMax * height), 0, height);
                for (int y = y0; y < y1; y++)
                {
                    for (int x = x0; x < x1; x++)
                    {
                        int k = y * width + x;
                        var texel = pixels[k];
                        float shade = Mathf.Min(Luminance(texel) / reference, MaxShade);
                        pixels[k] = new Color32(ToByte(color.r * shade), ToByte(color.g * shade), ToByte(color.b * shade), texel.a);
                    }
                }
            }

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false, false)
            {
                name = $"{palette.name} {ColorUtility.ToHtmlStringRGB(color)}",
                filterMode = palette.filterMode,
                wrapMode = palette.wrapMode,
                anisoLevel = palette.anisoLevel,
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        static string CellsKey(CarPaintable paintable)
        {
            var key = new StringBuilder();
            for (int i = 0; i < paintable.cells.Length; i++)
            {
                var cell = paintable.cells[i];
                float reference = i < paintable.referenceLuminance.Length ? paintable.referenceLuminance[i] : 0f;
                key.Append(cell.x.ToString("F4", CultureInfo.InvariantCulture)).Append(' ')
                    .Append(cell.y.ToString("F4", CultureInfo.InvariantCulture)).Append(' ')
                    .Append(cell.width.ToString("F4", CultureInfo.InvariantCulture)).Append(' ')
                    .Append(cell.height.ToString("F4", CultureInfo.InvariantCulture)).Append(' ')
                    .Append(reference.ToString("F4", CultureInfo.InvariantCulture)).Append(';');
            }

            return key.ToString();
        }

        static byte ToByte(float value) => (byte)Mathf.Clamp(Mathf.RoundToInt(value * 255f), 0, 255);
    }
}
