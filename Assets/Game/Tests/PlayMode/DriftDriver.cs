using Racing.Driving;
using UnityEngine;

namespace Racing.Tests
{
    /// <summary>
    /// A drifter for the bench, sliding through a right-hand turn the way a person does it. The
    /// front wheels are kept pointing a little inside where the front axle is going, which in a
    /// slide means counter-steer: further inside when the slide is smaller than wanted, less
    /// while it grows. The throttle sets the slide angle, more when it is too small, and eases
    /// off while the slide is growing so it does not overshoot and snap back. The stick moves
    /// gradually toward the wheel angle wanted, as hands on a pad do.
    /// </summary>
    public sealed class DriftDriver
    {
        const float StickPerDegreeSecond = 0.6f;

        /// <summary>Front slip toward the turn in a held drift, degrees, and how it follows the slide error and growth.</summary>
        const float FrontSlip = 8f;
        const float FrontSlipPerError = 0.4f;
        const float FrontSlipPerGrowth = 0.03f;

        /// <summary>Throttle in a held drift, and how it follows the slide error and growth.</summary>
        const float Throttle = 0.6f;
        const float ThrottlePerError = 0.04f;
        const float ThrottlePerGrowth = 0.02f;

        readonly float wanted;
        float previous = float.NaN;
        float stick;

        public DriftDriver(float wantedSlide) => wanted = wantedSlide;

        public DriverCommands Drive(HandlingBench b)
        {
            var car = b.Car;
            float slide = Mathf.Abs(car.BodySlipAngle);
            float growth = float.IsNaN(previous) ? 0f : (slide - previous) / HandlingBench.StepSeconds;
            previous = slide;
            float error = wanted - slide;

            Vector3 front = 0.5f * (car.wheels[0].anchor.position + car.wheels[1].anchor.position);
            Vector3 velocity = car.transform.InverseTransformDirection(car.Body.GetPointVelocity(front));
            float travel = Mathf.Atan2(velocity.x, Mathf.Max(velocity.z, 0.1f)) * Mathf.Rad2Deg;

            float frontSlip = Mathf.Clamp(FrontSlip + error * FrontSlipPerError - Mathf.Max(0f, growth) * FrontSlipPerGrowth, -8f, 14f);
            stick = Mathf.Clamp(stick + (travel + frontSlip - car.SteerAngle) * StickPerDegreeSecond * HandlingBench.StepSeconds, -1f, 1f);

            return new DriverCommands
            {
                Steer = stick,
                Throttle = Mathf.Clamp(Throttle + error * ThrottlePerError - growth * ThrottlePerGrowth, 0.1f, 1f),
            };
        }
    }
}
