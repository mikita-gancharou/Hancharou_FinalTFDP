using UnityEngine;

namespace Racing.Data
{
    public enum JokerStrategy
    {
        FirstLap,
        WhenDamaged,
        LastLap,
    }

    /// <summary>How one computer driver behaves. Same car controller as players, different input.</summary>
    [CreateAssetMenu(menuName = "Racing/AI Driver Profile", fileName = "AIDriver")]
    public sealed class AIDriverProfile : ScriptableObject
    {
        public string displayName = "Driver";

        [Tooltip("Paint of this driver's team.")]
        public Color livery = Color.gray;

        [Tooltip("Preferred chassis: 0 Stray, 1 Outlaw, 2 Mule; -1 picks at random.")]
        public int chassis = -1;

        [Header("Driving")]
        [Tooltip("How closely the racing line is followed.")]
        [Range(0f, 1f)] public float skill = 0.7f;

        [Tooltip("Multiplier on braking distance. Above 1 brakes earlier.")]
        [Range(0.8f, 1.5f)] public float brakingMargin = 1.1f;

        [Tooltip("Delay before reacting to what happens ahead.")]
        [Range(0f, 1f)] public float reactionSeconds = 0.25f;

        [Header("Racecraft")]
        [Tooltip("Willingness to overtake, block and ram.")]
        [Range(0f, 1f)] public float aggression = 0.5f;

        [Tooltip("How eagerly items are used once picked up.")]
        [Range(0f, 1f)] public float itemUsage = 0.5f;

        public JokerStrategy jokerStrategy = JokerStrategy.WhenDamaged;

        [Tooltip("How strongly this driver is helped when far behind.")]
        [Range(0f, 1f)] public float catchUp = 0.3f;
    }
}
