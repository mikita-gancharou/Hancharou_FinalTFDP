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
    /// Everything that makes one chassis drive the way it does.
    /// </summary>
    [CreateAssetMenu(menuName = "Racing/Car Stats", fileName = "CarStats")]
    public sealed class CarStats : ScriptableObject
    {
        [Header("Identity")]
        public string displayName = "Unnamed";

        [Header("Body")]
        [Tooltip("Chassis mass in kg.")]
        [Min(1f)] public float mass = 1200f;

        [Tooltip("Center of mass in the car's local space. Lower is more stable.")]
        public Vector3 centerOfMassOffset = new(0f, -0.3f, 0f);

        [Tooltip("Aerodynamic drag: force = coefficient × speed². Sets the top speed together with power.")]
        [Min(0f)] public float dragCoefficient = 0.9f;

        [Tooltip("Hit points of the chassis; at zero the car is wrecked.")]
        [Min(1f)] public float chassisHealth = 100f;

        [Header("Engine")]
        [Tooltip("X: engine rpm. Y: torque in N·m.")]
        public AnimationCurve torqueCurve = new(
            new Keyframe(900f, 180f),
            new Keyframe(3500f, 260f),
            new Keyframe(5500f, 240f),
            new Keyframe(7000f, 180f));

        [Min(0f)] public float idleRpm = 900f;
        [Tooltip("Rev limiter.")]
        [Min(1f)] public float maxRpm = 7000f;

        [Tooltip("Engine rpm while the clutch slips at full throttle from a standstill.")]
        [Min(0f)] public float launchRpm = 4000f;

        [Tooltip("Braking torque of a closed throttle at the rev limiter, in N·m at the crank.")]
        [Min(0f)] public float engineBraking = 50f;

        [Header("Gearbox")]
        [Tooltip("Forward ratios, first gear first. Each must be lower than the one before.")]
        public float[] gearRatios = { 3.5f, 2.2f, 1.5f, 1.15f, 0.92f };

        [Min(0.01f)] public float reverseRatio = 3.2f;
        [Min(0.01f)] public float finalDrive = 3.9f;

        [Tooltip("The automatic gearbox shifts up above this rpm.")]
        [Min(1f)] public float upshiftRpm = 6500f;

        [Tooltip("The automatic gearbox shifts down below this rpm.")]
        [Min(1f)] public float downshiftRpm = 3500f;

        [Tooltip("Seconds without drive torque during a shift.")]
        [Range(0f, 0.5f)] public float shiftTime = 0.15f;

        [Header("Drivetrain")]
        public Drivetrain drivetrain = Drivetrain.AllWheelDrive;

        [Tooltip("Share of torque sent to the front axle. Only used by all-wheel drive.")]
        [Range(0f, 1f)] public float frontTorqueShare = 0.4f;

        [Tooltip("0 is an open differential (the unloaded wheel spins), 1 is close to locked.")]
        [Range(0f, 1f)] public float differentialLock = 0.5f;

        [Header("Brakes")]
        [Tooltip("Total brake torque in N·m.")]
        [Min(0f)] public float brakeTorque = 2500f;

        [Tooltip("Share of brake torque on the front axle.")]
        [Range(0f, 1f)] public float brakeBias = 0.65f;

        [Tooltip("Rear-axle torque in N·m when the handbrake is pulled.")]
        [Min(0f)] public float handbrakeTorque = 4000f;

        [Header("Steering")]
        [Tooltip("Full lock of the front wheels in degrees. At speed the stick uses less of it: see the assist profile's steering limit.")]
        [Range(1f, 60f)] public float maxSteerAngle = 32f;

        [Header("Suspension")]
        [Min(0.01f)] public float restLength = 0.4f;
        [Min(0.01f)] public float springTravel = 0.25f;
        [Tooltip("N/m per wheel.")]
        [Min(0f)] public float springStiffness = 35000f;
        [Tooltip("N·s/m per wheel.")]
        [Min(0f)] public float damperStiffness = 3500f;

        [Tooltip("Anti-roll bar, N/m of left-right compression difference. Stiffer front: more understeer.")]
        [Min(0f)] public float antiRollFront = 8000f;

        [Tooltip("Anti-roll bar, N/m. Stiffer rear: more oversteer.")]
        [Min(0f)] public float antiRollRear = 6000f;

        [Header("Tyres")]
        [Min(0.05f)] public float wheelRadius = 0.33f;

        [Tooltip("Rotational inertia of one wheel with its share of the driveline, kg·m².")]
        [Min(0.1f)] public float wheelInertia = 1.2f;

        [Tooltip("X: slip angle in degrees. Y: grip coefficient. The curve sets where the peak is, how high it is and the fall-off after it; the rise to the peak is fixed so the car never goes vague around straight ahead.")]
        public AnimationCurve lateralGrip = new(
            new Keyframe(0f, 0f),
            new Keyframe(8f, 1f),
            new Keyframe(20f, 0.94f),
            new Keyframe(45f, 0.88f),
            new Keyframe(90f, 0.82f));

        [Tooltip("X: slip ratio. Y: grip coefficient. As with the lateral curve, only the peak and the fall-off are read.")]
        public AnimationCurve longitudinalGrip = new(
            new Keyframe(0f, 0f),
            new Keyframe(0.1f, 1f),
            new Keyframe(0.35f, 0.93f),
            new Keyframe(1f, 0.82f));

        [Min(0f)] public float gripMultiplier = 1f;

        [Tooltip("Share of grip on the front tyres: 0.5 is even, below 0.5 gives the rear more grip and the car more stability, above 0.5 makes it turn in harder and step out sooner.")]
        [Range(0.3f, 0.7f)] public float tractionBiasFront = 0.5f;

        [Header("Air")]
        [Tooltip("Pitch and roll acceleration in rad/s² the driver gets while all four wheels are off the ground.")]
        [Min(0f)] public float airControl = 2.5f;

        /// <summary>Human-readable problems with this asset; empty when it is usable.</summary>
        public List<string> GetProblems()
        {
            var problems = new List<string>();

            if (maxRpm <= idleRpm)
                problems.Add($"maxRpm ({maxRpm}) must be above idleRpm ({idleRpm}).");

            if (upshiftRpm >= maxRpm)
                problems.Add($"upshiftRpm ({upshiftRpm}) must be below maxRpm ({maxRpm}).");

            if (downshiftRpm >= upshiftRpm)
                problems.Add($"downshiftRpm ({downshiftRpm}) must be below upshiftRpm ({upshiftRpm}).");

            if (launchRpm < idleRpm || launchRpm > maxRpm)
                problems.Add($"launchRpm ({launchRpm}) must be between idleRpm and maxRpm.");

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
                    else if (i > 0 && gearRatios[i - 1] > 0f && upshiftRpm * gearRatios[i] / gearRatios[i - 1] <= downshiftRpm)
                        problems.Add($"Shifting up from gear {i} to {i + 1} lands below downshiftRpm: the gearbox would hunt between them.");
                }
            }

            if (lateralGrip == null || lateralGrip.length < 2)
                problems.Add("lateralGrip needs at least two keys.");

            if (longitudinalGrip == null || longitudinalGrip.length < 2)
                problems.Add("longitudinalGrip needs at least two keys.");
            else if (lateralGrip != null && lateralGrip.length >= 2 && !new Driving.TyreModel(lateralGrip, longitudinalGrip).IsUsable)
                problems.Add("Both grip curves need a peak above zero at a slip above zero.");

            return problems;
        }

        void OnValidate()
        {
            foreach (var problem in GetProblems())
                Debug.LogWarning($"{name}: {problem}", this);
        }
    }
}
