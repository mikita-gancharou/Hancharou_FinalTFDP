using UnityEngine;

namespace Racing.Data
{
    [CreateAssetMenu(menuName = "Racing/Race Settings", fileName = "RaceSettings")]
    public sealed class RaceSettings : ScriptableObject
    {
        [Header("Race")]
        [Range(1, 10)] public int laps = 3;

        [Tooltip("Computer drivers on the grid besides the players.")]
        [Range(0, 7)] public int aiCount = 6;

        [Header("Rules")]
        [Tooltip("Added to the finish time when the joker was never taken.")]
        [Min(0f)] public float jokerPenaltySeconds = 5f;

        [Tooltip("Delay between a wreck and the respawn.")]
        [Min(0f)] public float wreckRespawnSeconds = 3f;

        [Header("Train")]
        [Tooltip("Seconds between trains. Keep it off a multiple of the lap time so it meets the pack in new places.")]
        [Min(10f)] public float trainPeriodSeconds = 97f;

        [Min(0f)] public float trainWarningSeconds = 5f;
        [Min(0f)] public float trainPassSeconds = 6f;
    }
}
