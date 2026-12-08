using UnityEngine;

namespace Racing.Data
{
    /// <summary>What a wheel feels and shows on a given ground. Wheels read it from their ray hit.</summary>
    [CreateAssetMenu(menuName = "Racing/Surface Definition", fileName = "Surface")]
    public sealed class SurfaceDefinition : ScriptableObject
    {
        public string displayName = "Asphalt";

        [Header("Physics")]
        [Min(0f)] public float gripMultiplier = 1f;

        [Tooltip("Rolling resistance coefficient.")]
        [Min(0f)] public float rollingResistance = 0.015f;

        [Tooltip("Extra drag per wheel in contact, for mud and water.")]
        [Min(0f)] public float drag;

        [Header("Feedback")]
        public bool emitsDust;
        [Tooltip("Wheels throw spray, and a car that drives in throws a splash (CarDust).")]
        public bool splashes;
        public GameObject wheelParticles;
        public AudioClip rollingLoop;
        public Color skidMarkColor = new(0.1f, 0.1f, 0.1f, 0.8f);
    }
}
