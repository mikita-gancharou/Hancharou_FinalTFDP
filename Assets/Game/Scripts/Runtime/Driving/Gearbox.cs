using Racing.Data;
using UnityEngine;

namespace Racing.Driving
{
    /// <summary>
    /// Automatic gearbox. Shift points follow road speed, not the spinning wheels, so wheelspin
    /// does not make it hunt between gears. Holding brake at a standstill engages reverse; in
    /// reverse the pedals swap, so the brake drives backward and the throttle brakes.
    /// </summary>
    public sealed class Gearbox
    {
        public const int Reverse = -1;

        const float StandstillSpeed = 0.5f;
        const float PedalThreshold = 0.1f;
        const float ReverseHoldSeconds = 0.3f;
        const float ForwardHoldSeconds = 0.1f;
        const float FirstGearSpeed = 2f;
        const float LimiterShare = 0.97f;
        const float DownshiftHeadroom = 0.95f;
        const float MinSecondsInGear = 0.5f;
        const float RadPerSecToRpm = 60f / (2f * Mathf.PI);

        float shiftTimer;
        float gearTimer;
        float directionTimer;

        /// <summary>-1 is reverse, 1..N are forward gears.</summary>
        public int Gear { get; private set; } = 1;

        /// <summary>True while the clutch is open for a shift: no drive torque.</summary>
        public bool IsShifting => shiftTimer > 0f;

        public void Reset()
        {
            Gear = 1;
            shiftTimer = 0f;
            gearTimer = 0f;
            directionTimer = 0f;
        }

        /// <summary>Overall ratio from crank to wheel, negative in reverse.</summary>
        public float Ratio(CarStats stats)
        {
            float gearRatio = Gear == Reverse ? -stats.reverseRatio : stats.gearRatios[Gear - 1];
            return gearRatio * stats.finalDrive;
        }

        /// <summary>Engine rpm a forward gear gives at a road speed, as if the wheels did not slip.</summary>
        public static float RoadRpm(CarStats stats, int gear, float forwardSpeed) =>
            forwardSpeed / stats.wheelRadius * stats.gearRatios[gear - 1] * stats.finalDrive * RadPerSecToRpm;

        /// <param name="engineRpm">Engine rpm now, which wheelspin can push above road speed.</param>
        /// <param name="forwardSpeed">Speed along the car's forward axis, m/s, negative when rolling backward.</param>
        /// <param name="throttle">Throttle pedal as the driver pressed it, 0..1.</param>
        /// <param name="brake">Brake pedal as the driver pressed it, 0..1.</param>
        public void Update(CarStats stats, float engineRpm, float forwardSpeed, float throttle, float brake, float deltaTime)
        {
            if (shiftTimer > 0f)
                shiftTimer -= deltaTime;
            if (gearTimer > 0f)
                gearTimer -= deltaTime;

            if (Gear == Reverse)
            {
                bool wantsForward = forwardSpeed > -StandstillSpeed && throttle > PedalThreshold && brake < PedalThreshold;
                directionTimer = wantsForward ? directionTimer + deltaTime : 0f;
                if (directionTimer >= ForwardHoldSeconds)
                    Engage(1, 0f);

                return;
            }

            bool wantsReverse = forwardSpeed < StandstillSpeed && brake > PedalThreshold && throttle < PedalThreshold;
            directionTimer = wantsReverse ? directionTimer + deltaTime : 0f;
            if (directionTimer >= ReverseHoldSeconds)
            {
                Engage(Reverse, 0f);
                return;
            }

            if (forwardSpeed < FirstGearSpeed)
            {
                Gear = 1;
                return;
            }

            if (shiftTimer > 0f || gearTimer > 0f)
                return;

            float roadRpm = RoadRpm(stats, Gear, forwardSpeed);
            bool onLimiter = engineRpm >= stats.maxRpm * LimiterShare;
            if (Gear < stats.gearRatios.Length && (roadRpm > stats.upshiftRpm || onLimiter))
            {
                Engage(Gear + 1, stats.shiftTime);
                return;
            }

            if (Gear > 1 && roadRpm < stats.downshiftRpm)
            {
                float step = stats.gearRatios[Gear - 2] / stats.gearRatios[Gear - 1];
                bool fitsBelow = roadRpm * step < stats.upshiftRpm * 0.9f;
                bool clearOfLimiter = engineRpm * step < stats.maxRpm * DownshiftHeadroom;
                if (fitsBelow && clearOfLimiter)
                    Engage(Gear - 1, stats.shiftTime * 0.5f);
            }
        }

        void Engage(int gear, float shiftSeconds)
        {
            Gear = gear;
            shiftTimer = shiftSeconds;
            gearTimer = MinSecondsInGear;
            directionTimer = 0f;
        }
    }
}
