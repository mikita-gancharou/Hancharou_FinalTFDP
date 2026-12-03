using System.Collections.Generic;
using UnityEngine;

namespace Racing.Data
{
    public enum Drivetrain
    {
        FrontWheelDrive,
        RearWheelDrive,
        AllWheelDrive,
    }

    /// <summary>
    /// Everything that makes one chassis drive the way it does. Armor is separate
    /// (<see cref="ArmorKit"/>), so the same chassis can run either kit.
    /// </summary>
    [CreateAssetMenu(menuName = "Racing/Car Stats", fileName = "CarStats")]
    public sealed class CarStats : ScriptableObject
    {
        [Header("Identity")]
        public string displayName = "Unnamed";

        [Header("Body")]
        [Tooltip("Chassis mass in kg, without armor.")]
        [Min(1f)] public float mass = 1200f;

        [Tooltip("Offset from the collider center. Lower is more stable.")]
        public Vector3 centerOfMassOffset = new(0f, -0.3f, 0f);

        [Tooltip("Hit points of the chassis once a zone's armor is gone.")]
        [Min(1f)] public float chassisHealth = 100f;

        [Header("Engine")]
        [Tooltip("X: engine rpm. Y: torque in N·m.")]
        public AnimationCurve torqueCurve = new(
            new Keyframe(900f, 180f),
            new Keyframe(3500f, 260f),
            new Keyframe(5500f, 240f),
            new Keyframe(7000f, 180f));

        [Min(0f)] public float idleRpm = 900f;
        [Min(1f)] public float maxRpm = 7000f;

        [Header("Gearbox")]
        [Tooltip("Forward ratios, first gear first. Each must be lower than the one before.")]
        public float[] gearRatios = { 3.5f, 2.2f, 1.5f, 1.15f, 0.92f };

        [Min(0.01f)] public float reverseRatio = 3.2f;
        [Min(0.01f)] public float finalDrive = 3.9f;

        [Header("Drivetrain")]
        public Drivetrain drivetrain = Drivetrain.AllWheelDrive;

        [Tooltip("Share of torque sent to the front axle. Only used by all-wheel drive.")]
        [Range(0f, 1f)] public float frontTorqueShare = 0.4f;

        [Header("Brakes")]
        [Tooltip("Total brake torque in N·m.")]
        [Min(0f)] public float brakeTorque = 2500f;

        [Tooltip("Share of brake torque on the front axle.")]
        [Range(0f, 1f)] public float brakeBias = 0.65f;

        [Tooltip("Rear-axle torque in N·m when the handbrake is pulled.")]
        [Min(0f)] public float handbrakeTorque = 4000f;

        [Header("Steering")]
        [Range(1f, 60f)] public float maxSteerAngle = 32f;

        [Tooltip("Steering lock left at high speed, before assists.")]
        [Range(1f, 60f)] public float highSpeedSteerAngle = 10f;

        [Tooltip("Speed in km/h where the steering lock reaches its high-speed value.")]
        [Min(1f)] public float highSpeedKmh = 140f;

        [Header("Suspension")]
        [Min(0.01f)] public float restLength = 0.4f;
        [Min(0.01f)] public float springTravel = 0.25f;
        [Tooltip("N/m per wheel.")]
        [Min(0f)] public float springStiffness = 35000f;
        [Tooltip("N·s/m per wheel.")]
        [Min(0f)] public float damperStiffness = 3500f;

        [Header("Tyres")]
        [Min(0.05f)] public float wheelRadius = 0.33f;

        [Tooltip("X: slip angle in degrees. Y: grip coefficient. Peak, then fall-off: that is where drift comes from.")]
        public AnimationCurve lateralGrip = new(
            new Keyframe(0f, 0f),
            new Keyframe(8f, 1f),
            new Keyframe(20f, 0.8f),
            new Keyframe(90f, 0.7f));

        [Tooltip("X: slip ratio. Y: grip coefficient.")]
        public AnimationCurve longitudinalGrip = new(
            new Keyframe(0f, 0f),
            new Keyframe(0.1f, 1f),
            new Keyframe(0.3f, 0.85f),
            new Keyframe(1f, 0.75f));

        [Min(0f)] public float gripMultiplier = 1f;

        /// <summary>Human-readable problems with this asset; empty when it is usable.</summary>
        public List<string> GetProblems()
        {
            var problems = new List<string>();

            if (maxRpm <= idleRpm)
                problems.Add($"maxRpm ({maxRpm}) must be above idleRpm ({idleRpm}).");

            if (torqueCurve == null || torqueCurve.length < 2)
                problems.Add("torqueCurve needs at least two keys.");

            if (gearRatios == null || gearRatios.Length == 0)
            {
                problems.Add("gearRatios is empty.");
            }
            else
            {
                for (int i = 0; i < gearRatios.Length; i++)
                {
                    if (gearRatios[i] <= 0f)
                        problems.Add($"Gear {i + 1} ratio must be positive.");
                    if (i > 0 && gearRatios[i] >= gearRatios[i - 1])
                        problems.Add($"Gear {i + 1} ratio must be lower than gear {i}.");
                }
            }

            if (highSpeedSteerAngle > maxSteerAngle)
                problems.Add("highSpeedSteerAngle must not exceed maxSteerAngle.");

            if (lateralGrip == null || lateralGrip.length < 2)
                problems.Add("lateralGrip needs at least two keys.");

            if (longitudinalGrip == null || longitudinalGrip.length < 2)
                problems.Add("longitudinalGrip needs at least two keys.");

            return problems;
        }

        void OnValidate()
        {
            foreach (var problem in GetProblems())
                Debug.LogWarning($"{name}: {problem}", this);
        }
    }
}
