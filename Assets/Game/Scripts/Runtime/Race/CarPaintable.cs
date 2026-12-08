using System;
using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Where a car's body paint lives, written by the car prefab builder: the body renderers and
    /// the cells of the palette texture that hold the body colour. <see cref="CarPaint.Apply"/>
    /// reads it; nothing here changes at runtime.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CarPaintable : MonoBehaviour
    {
        [Tooltip("Renderers that take the paint: the body, not the wheels.")]
        public Renderer[] renderers = Array.Empty<Renderer>();

        [Tooltip("The unpainted material of those renderers. Painted copies start from it.")]
        public Material baseMaterial;

        [Tooltip("The palette texture of the model. Needs Read/Write enabled in its import settings.")]
        public Texture2D palette;

        [Tooltip("Palette cells that hold the body colour, as UV rectangles (0..1).")]
        public Rect[] cells = Array.Empty<Rect>();

        [Tooltip("Per cell: the luminance that maps to the paint colour itself. Brighter texels get a lighter shade, darker ones a darker shade.")]
        public float[] referenceLuminance = Array.Empty<float>();
    }
}
