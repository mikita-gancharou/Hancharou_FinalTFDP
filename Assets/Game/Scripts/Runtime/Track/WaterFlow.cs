using UnityEngine;

namespace Racing.Track
{
    /// <summary>
    /// Moves the ford's ripples: scrolls the water material's texture offset (URP Lit tiles its
    /// normal map with it) on this renderer's own copy, so the surface drifts instead of standing
    /// like glass.
    /// </summary>
    [RequireComponent(typeof(Renderer))]
    public sealed class WaterFlow : MonoBehaviour
    {
        [Tooltip("Texture offset per second, in tiles.")]
        public Vector2 speed = new(0.015f, 0.06f);

        Material material;
        Vector2 offset;

        void Start() => material = GetComponent<Renderer>().material;

        void Update()
        {
            if (material == null)
                return;
            offset += speed * Time.deltaTime;
            material.mainTextureOffset = new Vector2(Mathf.Repeat(offset.x, 1f), Mathf.Repeat(offset.y, 1f));
        }

        void OnDestroy()
        {
            if (material != null)
                Destroy(material);
        }
    }
}
