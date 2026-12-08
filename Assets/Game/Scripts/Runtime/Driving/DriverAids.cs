using Racing.Data;
using UnityEngine;

namespace Racing.Driving
{
    /// <summary>
    /// The driver's steering input and the aids of an <see cref="AssistProfile"/>. Two rules hold
    /// for all of it. The front wheels always turn the way the stick points. An aid only nudges
    /// the car, with a capped force, while something is going wrong: it never steers against the
    /// stick and never carries the car to an angle of its own choosing.
    /// </summary>
    public sealed class DriverAids
    {
        const float Gravity = 9.81f;

        /// <summary>The stick returns to centre, and swaps sides, this many times faster than it leaves it.</summary>
        const float CentringSpeedUp = 2f;

        /// <summary>Front slip, in peak slip angles, that full stick reaches toward the turn with no steering limit.</summary>
        const float UnlimitedSlipMultiple = 2f;

        /// <summary>Body slip in degrees where stability control may start, and where it may use its full strength.</summary>
        const float SlideFrom = 8f;
        const float SlideFull = 20f;

        /// <summary>Slide growth in degrees per second that gets the full correction.</summary>
        const float SlideGrowthFull = 60f;

        /// <summary>Largest yaw acceleration stability control applies, in rad/s², at full strength.</summary>
        public const float MaxCorrection = 2.5f;

        /// <summary>Body slip in degrees over which traction control steps back for a driver who counter-steers: holding a drift needs wheelspin.</summary>
        const float TractionStepsBackFrom = 5f;
        const float TractionStepsBackFull = 12f;

        /// <summary>Counter-steer, as a share of full stick, that counts as fully holding a drift.</summary>
        const float CounterSteerFull = 0.25f;

        /// <summary>Slip ratio, in peak slip ratios, traction control and ABS always let through.</summary>
        const float MinSlipAllowance = 0.5f;

        float stick;

        /// <summary>The stick after smoothing, -1..1, positive to the right.</summary>
        public float Stick => stick;

        public void Reset() => stick = 0f;

        /// <summary>Moves the smoothed stick toward the driver's input at the profile's rate.</summary>
        public float SmoothStick(float input, AssistProfile assists, float dt)
        {
            input = Mathf.Clamp(input, -1f, 1f);
            float smoothing = assists != null ? assists.steeringSmoothing : 0f;
            if (smoothing <= 0f)
            {
                stick = input;
                return stick;
            }

            bool returning = Mathf.Abs(input) < Mathf.Abs(stick) || input * stick < 0f;
            float rate = dt / smoothing * (returning ? CentringSpeedUp : 1f);
            stick = Mathf.MoveTowards(stick, input, rate);
            return stick;
        }

        /// <summary>
        /// Front wheel angle in degrees for a stick position, with the same sign as the stick.
        /// Full stick stops at the angle that holds the front tyres near their best grip in a
        /// steady corner at this speed, so full lock on a keyboard does not scrub the front.
        /// When the front axle is sliding the way the stick points, as it does when the driver
        /// counter-steers a slide, the lock reaches that far past the slide instead, so a slide
        /// can always be caught.
        /// </summary>
        /// <param name="frontTravel">Direction the front axle moves, degrees to the right of the nose.</param>
        public static float WheelAngle(float stick, float speed, float frontTravel, float wheelbase, float maxSteerAngle,
            TyreModel tyres, float grip, AssistProfile assists)
        {
            float limit = SteeringLimit(assists);
            float multiple = Mathf.Lerp(UnlimitedSlipMultiple, 1f, limit);
            float frontSlip = tyres.PeakSlipAngle * multiple;
            float useful = UsefulLock(speed, wheelbase, frontSlip, tyres.PeakLateralGrip * grip);
            float travelThisWay = stick > 0f ? Mathf.Max(0f, frontTravel) : Mathf.Max(0f, -frontTravel);
            float lockLimit = Mathf.Max(useful, travelThisWay + frontSlip);
            return stick * Mathf.Min(maxSteerAngle, lockLimit);
        }

        /// <summary>Steering lock in degrees for a steady corner at the tyres' grip, plus the front slip angle wanted.</summary>
        public static float UsefulLock(float speed, float wheelbase, float frontSlip, float grip)
        {
            if (speed < 1f || grip <= 0f)
                return 90f;

            float corner = Mathf.Atan(wheelbase * grip * Gravity / (speed * speed)) * Mathf.Rad2Deg;
            return corner + frontSlip;
        }

        static float SteeringLimit(AssistProfile assists) => assists != null ? assists.steeringLimit : 0f;

        /// <summary>
        /// Yaw acceleration in rad/s², positive turning the nose right, that slows a slide while
        /// it keeps growing. Zero while the slide holds steady or shrinks, so a drift the driver
        /// holds is left alone, and never above <see cref="MaxCorrection"/> times the profile's
        /// strength.
        /// </summary>
        /// <param name="bodySlip">Angle between the nose and the direction of travel, degrees, positive when sliding to the right.</param>
        /// <param name="slipRate">How fast that angle changes, degrees per second.</param>
        public static float StabilityYaw(AssistProfile assists, float bodySlip, float slipRate)
        {
            float amount = assists != null ? assists.stabilityControl : 0f;
            if (amount <= 0f)
                return 0f;

            float side = Mathf.Sign(bodySlip);
            float growth = slipRate * side;
            if (growth <= 0f)
                return 0f;

            float depth = Mathf.Clamp01((Mathf.Abs(bodySlip) - SlideFrom) / (SlideFull - SlideFrom));
            float speed = Mathf.Clamp01(growth / SlideGrowthFull);

            // Yawing toward the side the car slides to turns the nose back into the direction of travel.
            return side * amount * MaxCorrection * depth * speed;
        }

        /// <summary>
        /// Slip ratio a driven wheel may reach under power, or infinity with traction control off.
        /// The cap counts what cornering already asks of the tyre, so a wheel that is turning hard
        /// gets less wheelspin before its side grip goes. While the car slides and the driver
        /// counter-steers, which is holding a drift, it steps back, since a drift needs wheelspin.
        /// With the stick centred or into the turn it keeps working, and the rear grips again.
        /// </summary>
        /// <param name="cornering">The wheel's slip angle divided by the tyre's peak slip angle.</param>
        /// <param name="stick">The smoothed stick, positive to the right.</param>
        public static float SpinAllowance(AssistProfile assists, float cornering, float bodySlip, float stick, float peakSlipRatio)
        {
            float strength = assists != null ? assists.tractionControl : 0f;
            float sliding = Mathf.Clamp01((Mathf.Abs(bodySlip) - TractionStepsBackFrom) / (TractionStepsBackFull - TractionStepsBackFrom));
            float counterSteering = Mathf.Clamp01(stick * Mathf.Sign(bodySlip) / CounterSteerFull);
            strength *= 1f - sliding * counterSteering;
            return Allowance(strength, 1f, 1.5f, cornering, peakSlipRatio);
        }

        /// <summary>Slip ratio the brake pedal may take a wheel to, or infinity with ABS off.</summary>
        public static float LockAllowance(AssistProfile assists, float cornering, float peakSlipRatio)
        {
            float strength = assists != null ? assists.antiLockBrakes : 0f;
            return Allowance(strength, 0.9f, 2f, cornering, peakSlipRatio);
        }

        /// <summary>
        /// At full strength the combined slip stays at <paramref name="fullStrength"/> times the
        /// peak; each step down from full adds up to <paramref name="perStepDown"/> more. Some slip
        /// is always allowed, so a sliding car still drives and brakes.
        /// </summary>
        static float Allowance(float strength, float fullStrength, float perStepDown, float cornering, float peakSlipRatio)
        {
            if (strength <= 0f)
                return float.PositiveInfinity;

            float combined = fullStrength + (1f - strength) * perStepDown;
            float left = Mathf.Sqrt(Mathf.Max(0f, combined * combined - cornering * cornering));
            return peakSlipRatio * Mathf.Max(MinSlipAllowance, left);
        }
    }
}
