using Racing.Data;
using UnityEditor;
using UnityEngine;

namespace Racing.EditorTools
{
    /// <summary>
    /// Starting tuning for the three chassis, the assist profiles and the surfaces. The lab
    /// builder writes these into new assets only; once an asset exists it belongs to whoever
    /// tunes it in the Inspector. "Reset Car Tuning To Presets" writes them over again.
    /// </summary>
    static class CarPresets
    {
        /// <summary>Geometry the prefab builder needs; it is not driving data, so it stays out of CarStats.</summary>
        public readonly struct Chassis
        {
            public readonly string Name;
            public readonly Color Paint;
            public readonly Vector3 Body;
            public readonly float BodyCenterHeight;
            public readonly Vector3 Cabin;
            public readonly float CabinZ;
            public readonly float Wheelbase;
            public readonly float AxleOffsetZ;
            public readonly float Track;
            public readonly float WheelWidth;
            public readonly float CenterOfMassHeight;
            public readonly float CenterOfMassZ;

            public Chassis(string name, Color paint, Vector3 body, float bodyCenterHeight, Vector3 cabin, float cabinZ,
                float wheelbase, float axleOffsetZ, float track, float wheelWidth, float centerOfMassHeight, float centerOfMassZ)
            {
                Name = name;
                Paint = paint;
                Body = body;
                BodyCenterHeight = bodyCenterHeight;
                Cabin = cabin;
                CabinZ = cabinZ;
                Wheelbase = wheelbase;
                AxleOffsetZ = axleOffsetZ;
                Track = track;
                WheelWidth = wheelWidth;
                CenterOfMassHeight = centerOfMassHeight;
                CenterOfMassZ = centerOfMassZ;
            }
        }

        public static readonly Chassis[] AllChassis =
        {
            new("Stray", new Color(0.95f, 0.58f, 0.1f), new Vector3(1.72f, 0.62f, 3.9f), 0.62f,
                new Vector3(1.5f, 0.55f, 2.0f), -0.2f, 2.45f, 0f, 1.5f, 0.24f, 0.45f, 0.05f),
            new("Outlaw", new Color(0.62f, 0.1f, 0.08f), new Vector3(1.86f, 0.58f, 4.7f), 0.62f,
                new Vector3(1.5f, 0.48f, 1.8f), -0.5f, 2.8f, -0.1f, 1.58f, 0.28f, 0.44f, -0.1f),
            new("Mule", new Color(0.42f, 0.46f, 0.24f), new Vector3(1.95f, 0.8f, 5.1f), 0.95f,
                // Centre of mass 0.5 m up (0.68 until the playtest of 2026-12-04): with Arcade grip
                // the tyres held more than the 1.26 g it took to tip it, and it rolled onto two
                // wheels in every fast corner.
                new Vector3(1.85f, 0.75f, 1.9f), 0.4f, 3.15f, 0f, 1.72f, 0.32f, 0.5f, 0f),
        };

        public static void ApplyStats(CarStats s, Chassis chassis)
        {
            s.displayName = chassis.Name;
            switch (chassis.Name)
            {
                case "Stray":
                    s.mass = 1050f;
                    s.chassisHealth = 120f;
                    s.dragCoefficient = 1.25f;
                    s.torqueCurve = Curve((1000f, 265f), (3000f, 345f), (5500f, 375f), (7000f, 330f), (7800f, 275f));
                    s.idleRpm = 1000f;
                    s.maxRpm = 7800f;
                    s.launchRpm = 4500f;
                    s.engineBraking = 45f;
                    s.gearRatios = new[] { 3.3f, 2.15f, 1.6f, 1.25f, 1.0f };
                    s.reverseRatio = 3.2f;
                    s.finalDrive = 4.3f;
                    s.upshiftRpm = 7300f;
                    s.downshiftRpm = 4200f;
                    s.shiftTime = 0.1f;
                    s.drivetrain = Drivetrain.AllWheelDrive;
                    s.frontTorqueShare = 0.35f;
                    s.differentialLock = 0.4f;
                    s.brakeTorque = 7000f; // playtest 2026-12-04: "very long braking"; was 4600
                    s.brakeBias = 0.7f;
                    s.handbrakeTorque = 3000f;
                    s.maxSteerAngle = 34f;
                    s.restLength = 0.36f;
                    s.springTravel = 0.22f;
                    s.springStiffness = 32000f;
                    s.damperStiffness = 3400f;
                    s.antiRollFront = 9000f;
                    s.antiRollRear = 6000f;
                    s.wheelRadius = 0.31f;
                    s.wheelInertia = 1.1f;
                    s.lateralGrip = Curve((0f, 0f), (9f, 1.3f), (20f, 1.24f), (45f, 1.16f), (90f, 1.08f));
                    s.longitudinalGrip = Curve((0f, 0f), (0.12f, 1.3f), (0.35f, 1.21f), (1f, 1.07f));
                    s.tractionBiasFront = 0.49f;
                    s.airControl = 2.5f;
                    break;

                case "Outlaw":
                    s.mass = 1380f;
                    s.chassisHealth = 150f;
                    s.dragCoefficient = 1.2f;
                    s.torqueCurve = Curve((800f, 440f), (2500f, 550f), (4200f, 585f), (5600f, 535f), (6400f, 470f));
                    s.idleRpm = 800f;
                    s.maxRpm = 6400f;
                    s.launchRpm = 3500f;
                    s.engineBraking = 70f;
                    s.gearRatios = new[] { 2.9f, 1.95f, 1.45f, 1.13f, 0.9f };
                    s.reverseRatio = 2.9f;
                    s.finalDrive = 3.7f;
                    s.upshiftRpm = 6000f;
                    s.downshiftRpm = 3300f;
                    s.shiftTime = 0.12f;
                    s.drivetrain = Drivetrain.RearWheelDrive;
                    s.frontTorqueShare = 0f;
                    s.differentialLock = 0.6f;
                    s.brakeTorque = 9300f; // was 6200
                    s.brakeBias = 0.68f;
                    s.handbrakeTorque = 3500f;
                    s.maxSteerAngle = 33f;
                    s.restLength = 0.34f;
                    s.springTravel = 0.2f;
                    s.springStiffness = 36000f;
                    s.damperStiffness = 3800f;
                    s.antiRollFront = 12000f;
                    s.antiRollRear = 5000f;
                    s.wheelRadius = 0.33f;
                    s.wheelInertia = 1.3f;
                    s.lateralGrip = Curve((0f, 0f), (8.5f, 1.25f), (20f, 1.15f), (45f, 1.06f), (90f, 1.0f));
                    s.longitudinalGrip = Curve((0f, 0f), (0.12f, 1.25f), (0.35f, 1.13f), (1f, 0.98f));
                    s.tractionBiasFront = 0.47f;
                    s.airControl = 2f;
                    break;

                case "Mule":
                    s.mass = 1900f;
                    s.chassisHealth = 200f;
                    s.dragCoefficient = 2.3f;
                    s.torqueCurve = Curve((700f, 550f), (2000f, 690f), (3500f, 660f), (4800f, 550f), (5400f, 495f));
                    s.idleRpm = 700f;
                    s.maxRpm = 5400f;
                    s.launchRpm = 2800f;
                    s.engineBraking = 90f;
                    s.gearRatios = new[] { 3.6f, 2.3f, 1.55f, 1.15f, 0.92f };
                    s.reverseRatio = 3.4f;
                    s.finalDrive = 3.9f;
                    s.upshiftRpm = 5000f;
                    s.downshiftRpm = 2600f;
                    s.shiftTime = 0.15f;
                    s.drivetrain = Drivetrain.AllWheelDrive;
                    s.frontTorqueShare = 0.3f;
                    s.differentialLock = 0.7f;
                    s.brakeTorque = 14000f; // was 9500
                    s.brakeBias = 0.72f;
                    s.handbrakeTorque = 4500f;
                    s.maxSteerAngle = 32f;
                    s.restLength = 0.48f;
                    s.springTravel = 0.32f;
                    s.springStiffness = 45000f;
                    s.damperStiffness = 5500f;
                    s.antiRollFront = 20000f; // 14000 and 9000 until it leaned over in corners
                    s.antiRollRear = 13000f;
                    s.wheelRadius = 0.42f;
                    s.wheelInertia = 2f;
                    s.lateralGrip = Curve((0f, 0f), (10f, 1.15f), (22f, 1.1f), (45f, 1.04f), (90f, 0.98f));
                    s.longitudinalGrip = Curve((0f, 0f), (0.13f, 1.15f), (0.4f, 1.07f), (1f, 0.95f));
                    s.tractionBiasFront = 0.47f;
                    s.airControl = 1.5f;
                    break;
            }

            s.centerOfMassOffset = new Vector3(0f, chassis.CenterOfMassHeight - chassis.BodyCenterHeight, chassis.CenterOfMassZ);
        }

        public static void ApplyAssists(AssistProfile a, string profile)
        {
            a.displayName = profile;
            switch (profile)
            {
                case "Arcade":
                    // Sharper since the playtest of 2026-12-04 ("brake harder, turn in harder"):
                    // quicker steering (smoothing 0.1), more grip (1.35) and a full yaw push (0.85).
                    a.steeringSmoothing = 0.06f;
                    a.steeringLimit = 1f;
                    a.stabilityControl = 1f;
                    a.tractionControl = 0.9f;
                    a.antiLockBrakes = 1f;
                    a.gripBoost = 1.5f;
                    a.brakeAssist = 0.6f; // the tyres alone stopped it from 100 in 28-32 m
                    a.yawAssist = 1f;
                    a.airLeveling = 1f;
                    break;
                case "Sport":
                    a.steeringSmoothing = 0.08f;
                    a.steeringLimit = 0.8f;
                    a.stabilityControl = 0.5f;
                    a.tractionControl = 0.7f;
                    a.antiLockBrakes = 1f;
                    a.gripBoost = 1.15f;
                    a.brakeAssist = 0.3f;
                    a.yawAssist = 0.4f;
                    a.airLeveling = 0.6f;
                    break;
                default:
                    // Sim: no aids. The steering smoothing and limit are input settings for a
                    // keyboard or a stick, not aids: without them full lock scrubs the front.
                    a.steeringSmoothing = 0.06f;
                    a.steeringLimit = 0.4f;
                    a.stabilityControl = 0f;
                    a.tractionControl = 0f;
                    a.antiLockBrakes = 0f;
                    a.gripBoost = 1f;
                    a.brakeAssist = 0f;
                    a.yawAssist = 0f;
                    a.airLeveling = 0f;
                    break;
            }
        }

        public static readonly string[] AssistProfiles = { "Arcade", "Sport", "Sim" };

        public static readonly (string name, float grip, float rolling, float drag, bool dust, Color color)[] Surfaces =
        {
            ("Asphalt", 1f, 0.015f, 0f, false, new Color(0.32f, 0.32f, 0.34f)),
            ("Gravel", 0.72f, 0.04f, 5f, true, new Color(0.66f, 0.58f, 0.44f)),
            // The ground beside the road. Grippy enough to drive back on, but it drags: at 140 km/h
            // about 1.5 m/s² for a mid-weight car, so cutting across it no longer pays (15:42 playtest).
            ("Dirt", 0.7f, 0.03f, 12f, true, new Color(0.45f, 0.4f, 0.3f)),
            ("Mud", 0.55f, 0.08f, 60f, false, new Color(0.3f, 0.22f, 0.14f)),
            ("Water", 0.6f, 0.05f, 120f, false, new Color(0.2f, 0.35f, 0.5f)),
        };

        static AnimationCurve Curve(params (float time, float value)[] keys)
        {
            var curve = new AnimationCurve();
            foreach (var (time, value) in keys)
                curve.AddKey(time, value);
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            }

            return curve;
        }
    }
}
