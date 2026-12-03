using UnityEngine;

namespace Racing.Data
{
    /// <summary>Driving help a player picks in the garage: Arcade, Sport or Sim.</summary>
    [CreateAssetMenu(menuName = "Racing/Assist Profile", fileName = "Assists")]
    public sealed class AssistProfile : ScriptableObject
    {
        public string displayName = "Sport";

        [Tooltip("Seconds to reach full lock from a digital input. 0 is instant.")]
        [Range(0f, 0.5f)] public float steeringSmoothing = 0.12f;

        [Tooltip("How much the steering lock shrinks with speed.")]
        [Range(0f, 1f)] public float speedSensitiveSteering = 0.5f;

        [Tooltip("Automatic counter-steer while sliding.")]
        [Range(0f, 1f)] public float counterSteer = 0.3f;

        [Range(0f, 1f)] public float stabilityControl = 0.3f;
        [Range(0f, 1f)] public float tractionControl = 0.3f;
    }
}
