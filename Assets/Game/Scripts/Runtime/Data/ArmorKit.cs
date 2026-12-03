using System;
using UnityEngine;

namespace Racing.Data
{
    public enum ArmorZone
    {
        Front,
        Rear,
        Left,
        Right,
    }

    [Serializable]
    public struct ZoneArmor
    {
        public ArmorZone zone;

        [Tooltip("Hit points of the armor in this zone before it comes off.")]
        [Min(0f)] public float health;

        [Tooltip("Mass in kg the armor adds while attached.")]
        [Min(0f)] public float mass;
    }

    /// <summary>A bolt-on armor set. Any chassis can run any kit.</summary>
    [CreateAssetMenu(menuName = "Racing/Armor Kit", fileName = "ArmorKit")]
    public sealed class ArmorKit : ScriptableObject
    {
        public string displayName = "Scrap";

        public ZoneArmor[] zones =
        {
            new() { zone = ArmorZone.Front, health = 40f, mass = 40f },
            new() { zone = ArmorZone.Rear, health = 30f, mass = 30f },
            new() { zone = ArmorZone.Left, health = 30f, mass = 30f },
            new() { zone = ArmorZone.Right, health = 30f, mass = 30f },
        };

        [Tooltip("Damage multiplier when this car rams with its front.")]
        [Min(0f)] public float ramMultiplier = 1f;

        public float TotalMass
        {
            get
            {
                float total = 0f;
                foreach (var z in zones) total += z.mass;
                return total;
            }
        }
    }
}
