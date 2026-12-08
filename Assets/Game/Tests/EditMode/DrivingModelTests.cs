using NUnit.Framework;
using Racing.Data;
using Racing.Driving;
using UnityEngine;

namespace Racing.Tests
{
    public class TyreModelTests
    {
        static TyreModel Tyre()
        {
            var stats = ScriptableObject.CreateInstance<CarStats>();
            var tyre = new TyreModel(stats.lateralGrip, stats.longitudinalGrip);
            Object.DestroyImmediate(stats);
            return tyre;
        }

        [Test]
        public void NoSlip_NoForce()
        {
            Assert.That(Tyre().Evaluate(0f, 0f), Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void Peak_IsFoundFromTheCurves()
        {
            var tyre = Tyre();
            Assert.That(tyre.PeakSlipAngle, Is.EqualTo(8f).Within(0.5f));
            Assert.That(tyre.PeakSlipRatio, Is.EqualTo(0.1f).Within(0.01f));
            Assert.That(tyre.PeakLateralGrip, Is.EqualTo(1f).Within(0.01f));
            Assert.That(tyre.IsUsable);
        }

        [Test]
        public void LateralForce_OpposesTheSlide_AndPeaks()
        {
            var tyre = Tyre();
            float atPeak = tyre.Evaluate(tyre.PeakSlipAngle, 0f).x;
            float pastPeak = tyre.Evaluate(tyre.PeakSlipAngle * 3f, 0f).x;

            Assert.That(atPeak, Is.EqualTo(-tyre.PeakLateralGrip).Within(0.01f), "sliding right pushes left");
            Assert.That(tyre.Evaluate(-tyre.PeakSlipAngle, 0f).x, Is.EqualTo(tyre.PeakLateralGrip).Within(0.01f));
            Assert.That(Mathf.Abs(pastPeak), Is.LessThan(Mathf.Abs(atPeak)), "grip falls off past the peak");
        }

        [Test]
        public void SmallSlip_StillGrips()
        {
            var tyre = Tyre();
            float tenthOfPeak = Mathf.Abs(tyre.Evaluate(tyre.PeakSlipAngle * 0.1f, 0f).x);
            Assert.That(tenthOfPeak, Is.GreaterThan(0.15f * tyre.PeakLateralGrip), "no dead zone around straight ahead");
        }

        [Test]
        public void Wheelspin_PushesForward_AndCostsSideGrip()
        {
            var tyre = Tyre();
            Vector2 rolling = tyre.Evaluate(tyre.PeakSlipAngle, 0f);
            Vector2 spinning = tyre.Evaluate(tyre.PeakSlipAngle, 0.5f);

            Assert.That(spinning.y, Is.GreaterThan(0f));
            Assert.That(Mathf.Abs(spinning.x), Is.LessThan(0.5f * Mathf.Abs(rolling.x)));
        }

        [Test]
        public void LockedWheel_BrakesAndLosesMostSideGrip()
        {
            var tyre = Tyre();
            Vector2 rolling = tyre.Evaluate(10f, 0f);
            Vector2 locked = tyre.Evaluate(10f, -1f);

            Assert.That(locked.y, Is.LessThan(-0.5f));
            Assert.That(Mathf.Abs(locked.x), Is.LessThan(0.3f * Mathf.Abs(rolling.x)));
        }

        [Test]
        public void CombinedForce_NeverExceedsPeakGrip()
        {
            var tyre = Tyre();
            float peak = Mathf.Max(tyre.PeakLateralGrip, tyre.PeakLongitudinalGrip);
            for (float angle = -90f; angle <= 90f; angle += 7.5f)
            {
                for (float ratio = -1f; ratio <= 2f; ratio += 0.125f)
                    Assert.That(tyre.Evaluate(angle, ratio).magnitude, Is.LessThanOrEqualTo(peak + 1e-4f), $"angle {angle}, ratio {ratio}");
            }
        }
    }

    public class GearboxTests
    {
        CarStats stats;
        Gearbox gearbox;

        [SetUp]
        public void SetUp()
        {
            stats = ScriptableObject.CreateInstance<CarStats>();
            gearbox = new Gearbox();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(stats);

        void Run(float seconds, float engineRpm, float speed, float throttle, float brake)
        {
            for (float t = 0f; t < seconds; t += 0.01f)
                gearbox.Update(stats, engineRpm, speed, throttle, brake, 0.01f);
        }

        /// <summary>Road speed where a gear turns the engine at an rpm.</summary>
        float SpeedAt(float rpm, int gear) => rpm / Gearbox.RoadRpm(stats, gear, 1f);

        [Test]
        public void ShiftsUp_WhenRoadSpeedPassesTheShiftPoint()
        {
            float speed = SpeedAt(stats.upshiftRpm * 1.02f, 1);
            Run(0.05f, stats.upshiftRpm * 1.02f, speed, 1f, 0f);
            Assert.That(gearbox.Gear, Is.EqualTo(2));
            Assert.That(gearbox.IsShifting);
        }

        [Test]
        public void HoldsGear_WhileWheelspinRaisesTheRpm()
        {
            // The wheels spin the engine past the shift point, but the car is still slow.
            Run(1f, stats.upshiftRpm * 1.02f, SpeedAt(stats.upshiftRpm * 0.6f, 1), 1f, 0f);
            Assert.That(gearbox.Gear, Is.EqualTo(1));
        }

        [Test]
        public void ShiftsUp_OnTheLimiter()
        {
            Run(0.05f, stats.maxRpm, SpeedAt(stats.upshiftRpm * 0.8f, 1), 1f, 0f);
            Assert.That(gearbox.Gear, Is.EqualTo(2));
        }

        [Test]
        public void DoesNotHunt_AfterShiftingUpOnTheLimiter()
        {
            float speed = SpeedAt(stats.upshiftRpm * 0.7f, 1);
            Run(0.05f, stats.maxRpm, speed, 1f, 0f);
            Assert.That(gearbox.Gear, Is.EqualTo(2));

            // Still spinning in second: the engine sits as far above road speed as it did in first.
            float spinningRpm = stats.maxRpm * stats.gearRatios[1] / stats.gearRatios[0];
            Run(2f, spinningRpm, speed, 1f, 0f);
            Assert.That(gearbox.Gear, Is.EqualTo(2));
        }

        [Test]
        public void NeverShiftsPastTopGear()
        {
            Run(5f, stats.maxRpm, 90f, 1f, 0f);
            Assert.That(gearbox.Gear, Is.EqualTo(stats.gearRatios.Length));
        }

        [Test]
        public void ShiftsDown_WhenRoadSpeedDrops()
        {
            Run(5f, stats.maxRpm, 90f, 1f, 0f);
            int top = gearbox.Gear;
            float slow = SpeedAt(stats.downshiftRpm * 0.8f, top);
            Run(2f, stats.downshiftRpm * 0.8f, slow, 0f, 0f);
            Assert.That(gearbox.Gear, Is.LessThan(top));
        }

        [Test]
        public void StaysInGear_ForAMoment_AfterAShift()
        {
            Run(0.05f, stats.maxRpm, SpeedAt(stats.upshiftRpm * 1.02f, 1), 1f, 0f);
            Assert.That(gearbox.Gear, Is.EqualTo(2));

            // Lift straight away: rpm in second is now below the downshift point.
            Run(0.3f, stats.downshiftRpm * 0.9f, SpeedAt(stats.downshiftRpm * 0.9f, 2), 0f, 0f);
            Assert.That(gearbox.Gear, Is.EqualTo(2));
        }

        [Test]
        public void ReverseEngages_AfterHoldingBrakeAtStandstill()
        {
            Run(0.1f, stats.idleRpm, 0f, 0f, 1f);
            Assert.That(gearbox.Gear, Is.EqualTo(1), "a tap of the brake is not reverse");

            Run(0.4f, stats.idleRpm, 0f, 0f, 1f);
            Assert.That(gearbox.Gear, Is.EqualTo(Gearbox.Reverse));
            Assert.That(gearbox.Ratio(stats), Is.LessThan(0f));

            Run(0.2f, stats.idleRpm, 0f, 1f, 0f);
            Assert.That(gearbox.Gear, Is.EqualTo(1));
        }

        [Test]
        public void BrakingAtSpeed_DoesNotEngageReverse()
        {
            Run(1f, stats.idleRpm, 15f, 0f, 1f);
            Assert.That(gearbox.Gear, Is.Not.EqualTo(Gearbox.Reverse));
        }
    }
}

namespace Racing.Tests
{
    public class DriverAidsTests
    {
        static TyreModel Tyre()
        {
            var stats = ScriptableObject.CreateInstance<CarStats>();
            var tyre = new TyreModel(stats.lateralGrip, stats.longitudinalGrip);
            Object.DestroyImmediate(stats);
            return tyre;
        }

        static AssistProfile Profile(float steeringLimit = 1f, float stability = 1f)
        {
            var profile = ScriptableObject.CreateInstance<AssistProfile>();
            profile.steeringLimit = steeringLimit;
            profile.stabilityControl = stability;
            return profile;
        }

        [Test]
        public void WheelsAlwaysTurnTheWayTheStickPoints()
        {
            var tyre = Tyre();
            var profile = Profile();
            foreach (float stick in new[] { -1f, -0.5f, -0.1f, 0.1f, 0.5f, 1f })
            foreach (float speed in new[] { 2f, 10f, 25f, 45f })
            foreach (float travel in new[] { -40f, -15f, 0f, 15f, 40f })
            {
                float angle = DriverAids.WheelAngle(stick, speed, travel, 2.5f, 34f, tyre, 1f, profile);
                Assert.That(Mathf.Sign(angle), Is.EqualTo(Mathf.Sign(stick)), $"stick {stick}, {speed} m/s, travel {travel}°");
            }

            Assert.That(DriverAids.WheelAngle(0f, 25f, 30f, 2.5f, 34f, tyre, 1f, profile), Is.Zero, "centred stick, centred wheels");
            Object.DestroyImmediate(profile);
        }

        [Test]
        public void LockShrinksWithSpeed_ButCounterSteerGetsMore()
        {
            var tyre = Tyre();
            var profile = Profile();
            float slow = DriverAids.WheelAngle(1f, 5f, 0f, 2.5f, 34f, tyre, 1f, profile);
            float fast = DriverAids.WheelAngle(1f, 40f, 0f, 2.5f, 34f, tyre, 1f, profile);
            Assert.That(slow, Is.EqualTo(34f), "full lock when slow");
            Assert.That(fast, Is.LessThan(tyre.PeakSlipAngle + 3f), "near the grip peak at speed");

            // Front sliding to the left: steering left is counter-steer and reaches peak slip past the slide.
            float counter = DriverAids.WheelAngle(-1f, 40f, -20f, 2.5f, 34f, tyre, 1f, profile);
            float into = DriverAids.WheelAngle(1f, 40f, -20f, 2.5f, 34f, tyre, 1f, profile);
            Assert.That(-counter, Is.EqualTo(20f + tyre.PeakSlipAngle).Within(0.01f));
            Assert.That(into, Is.EqualTo(fast).Within(0.01f));

            // A normal corner moves the front axle a little toward the turn: that is no slide and adds no lock.
            Assert.That(DriverAids.WheelAngle(1f, 40f, 0.5f, 2.5f, 34f, tyre, 1f, profile), Is.EqualTo(fast).Within(0.01f));
            Object.DestroyImmediate(profile);
        }

        [Test]
        public void TractionControl_StepsBackOnlyForACounterSteeringDriver()
        {
            var profile = Profile();
            profile.tractionControl = 1f;

            // Sliding with the velocity to the right of the nose: steering right is counter-steer.
            Assert.That(DriverAids.SpinAllowance(profile, 0f, 25f, 0.5f, 0.1f), Is.EqualTo(float.PositiveInfinity), "holding a drift");
            Assert.That(DriverAids.SpinAllowance(profile, 0f, 25f, 0f, 0.1f), Is.LessThan(1f), "stick centred");
            Assert.That(DriverAids.SpinAllowance(profile, 0f, 25f, -1f, 0.1f), Is.LessThan(1f), "stick into the turn");
            Assert.That(DriverAids.SpinAllowance(profile, 0f, 2f, 1f, 0.1f), Is.LessThan(1f), "not sliding");
            Object.DestroyImmediate(profile);
        }

        [Test]
        public void StabilityLeavesASteadyOrShrinkingSlideAlone()
        {
            var profile = Profile();
            Assert.That(DriverAids.StabilityYaw(profile, 30f, 0f), Is.Zero, "steady drift");
            Assert.That(DriverAids.StabilityYaw(profile, 30f, -40f), Is.Zero, "recovering");
            Assert.That(DriverAids.StabilityYaw(profile, -30f, 40f), Is.Zero, "recovering from the other side");
            Assert.That(DriverAids.StabilityYaw(profile, 5f, 200f), Is.Zero, "small slip");
            Object.DestroyImmediate(profile);
        }

        [Test]
        public void StabilityOnlyNudges_AgainstTheGrowingSlide()
        {
            var profile = Profile();
            float right = DriverAids.StabilityYaw(profile, 30f, 300f);
            float left = DriverAids.StabilityYaw(profile, -30f, -300f);
            Assert.That(right, Is.GreaterThan(0f), "sliding right: nose turns right, back into the direction of travel");
            Assert.That(left, Is.LessThan(0f));
            Assert.That(Mathf.Abs(right), Is.LessThanOrEqualTo(DriverAids.MaxCorrection + 1e-4f));

            profile.stabilityControl = 0.5f;
            Assert.That(DriverAids.StabilityYaw(profile, 30f, 300f), Is.EqualTo(right * 0.5f).Within(1e-4f));
            Object.DestroyImmediate(profile);
        }
    }
}
