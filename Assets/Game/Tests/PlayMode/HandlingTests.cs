using System.Text;
using NUnit.Framework;
using Racing.Driving;
using UnityEngine;

namespace Racing.Tests
{
    /// <summary>
    /// Scripted driving tests on the handling bench. The ranges are wide on purpose: they catch
    /// a broken model (a car that cannot stop, spins on a straight, never reaches speed), not
    /// tuning taste. <see cref="Report"/> prints the numbers for tuning.
    /// </summary>
    public class HandlingTests
    {
        static readonly string[] Chassis = { "Stray", "Outlaw", "Mule" };

        static DriverCommands Full => new() { Throttle = 1f };

        static DriverCommands Hold(HandlingBench b, float kmh, float steer = 0f) =>
            new() { Throttle = Mathf.Clamp01((kmh - b.Kmh) * 0.15f), Brake = Mathf.Clamp01((b.Kmh - kmh - 3f) * 0.1f), Steer = steer };

        // ---- measurements ----

        static float ZeroTo100(HandlingBench b, out float headingDrift)
        {
            b.Settle();
            b.MarkYaw();
            float start = b.Time;
            b.Run(25f, _ => Full, x => x.Kmh >= 100f);
            headingDrift = Mathf.Abs(b.YawSinceMark);
            return b.Kmh >= 100f ? b.Time - start : float.PositiveInfinity;
        }

        static float TopSpeed(HandlingBench b)
        {
            b.Settle();
            b.Run(50f, _ => Full);
            return b.Kmh;
        }

        static float BrakingDistance(HandlingBench b, out float headingDrift)
        {
            b.Settle();
            b.Run(25f, _ => Full, x => x.Kmh >= 100f);
            b.MarkYaw();
            Vector3 start = b.Position;
            b.Run(15f, _ => new DriverCommands { Brake = 1f }, x => x.Kmh < 1f);
            headingDrift = Mathf.Abs(b.YawSinceMark);
            Vector3 travelled = b.Position - start;
            travelled.y = 0f;
            return travelled.magnitude;
        }

        /// <summary>
        /// Drops the settled car from <paramref name="drop"/> metres while it rolls at 70 km/h,
        /// then returns how high above its resting height it rises again after touching down.
        /// </summary>
        static float LandingRebound(HandlingBench b, float drop)
        {
            b.Settle();
            float rest = b.Position.y;
            Vector3 lifted = b.Position + Vector3.up * drop;
            b.Car.Body.position = lifted;
            b.Car.transform.position = lifted;
            b.Car.Body.linearVelocity = b.Car.transform.forward * (70f / 3.6f);
            b.Car.Body.angularVelocity = Vector3.zero;
            b.Run(3f, _ => default, x => x.Car.GroundedWheels > 0);
            float highest = float.NegativeInfinity;
            b.Run(0.15f, _ => default); // the landing itself
            b.Run(2.5f, x =>
            {
                highest = Mathf.Max(highest, x.Position.y);
                return default;
            });
            return highest - rest;
        }

        static float BrakeAndSteerYaw(HandlingBench b)
        {
            b.Settle();
            b.Run(25f, _ => Full, x => x.Kmh >= 100f);
            b.MarkYaw();
            b.Run(1.5f, _ => new DriverCommands { Brake = 1f, Steer = 0.5f });
            return Mathf.Abs(b.YawSinceMark);
        }

        static float LateralGrip(HandlingBench b)
        {
            b.Settle();
            b.Run(15f, x => Hold(x, 60f), x => x.Kmh >= 59f);
            b.Run(3f, x => Hold(x, 60f, 0.5f));

            float sum = 0f;
            int samples = 0;
            b.Run(2f, x =>
            {
                sum += Mathf.Abs(x.Car.LateralG);
                samples++;
                return Hold(x, 60f, 0.5f);
            });
            return sum / Mathf.Max(1, samples);
        }

        static float HandbrakeYaw(HandlingBench b)
        {
            b.Settle();
            b.Run(15f, x => Hold(x, 70f), x => x.Kmh >= 69f);
            b.MarkYaw();
            b.Run(0.7f, _ => new DriverCommands { Steer = 0.5f, Handbrake = true });
            b.Run(1.5f, _ => new DriverCommands { Steer = 0.3f });
            return Mathf.Abs(b.YawSinceMark);
        }

        static float PowerSlide(HandlingBench b)
        {
            b.Settle();
            b.Run(15f, x => Hold(x, 50f), x => x.Kmh >= 49f);
            float peak = 0f;
            b.Run(2.5f, x =>
            {
                peak = Mathf.Max(peak, Mathf.Abs(x.Car.BodySlipAngle));
                return new DriverCommands { Throttle = 1f, Steer = 0.6f };
            });
            return peak;
        }

        // ---- tests ----

        [TestCaseSource(nameof(Chassis))]
        public void SettlesAtRest_OnAllFourWheels(string chassis)
        {
            using var b = new HandlingBench(chassis);
            b.Settle(3f);

            Assert.That(b.Broken, Is.False);
            Assert.That(b.Car.GroundedWheels, Is.EqualTo(4));
            Assert.That(b.Kmh, Is.LessThan(0.2f));
            Vector3 tilt = b.Car.transform.eulerAngles;
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(0f, tilt.x)), Is.LessThan(2f), "pitch");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(0f, tilt.z)), Is.LessThan(2f), "roll");
        }

        [TestCaseSource(nameof(Chassis))]
        public void Accelerates_Straight(string chassis)
        {
            using var b = new HandlingBench(chassis);
            float time = ZeroTo100(b, out float drift);

            Assert.That(b.Broken, Is.False);
            // No assists and the throttle floored: a RWD V8 spends a while in wheelspin. The range only
            // catches a car that cannot accelerate at all.
            Assert.That(time, Is.InRange(2.5f, 14f), "0-100 km/h, s");
            Assert.That(drift, Is.LessThan(2f), "heading drift, deg");
        }

        [TestCaseSource(nameof(Chassis))]
        public void ReachesTopSpeed(string chassis)
        {
            using var b = new HandlingBench(chassis);
            Assert.That(TopSpeed(b), Is.InRange(140f, 240f), "km/h after 50 s");
        }

        /// <summary>
        /// Playtest 2026-12-04: "it bounces after a jump, higher than it fell". A 4 m drop (the
        /// old tabletop's landing speed) must not throw the car back up more than a few tens of
        /// centimetres.
        /// </summary>
        [TestCaseSource(nameof(Chassis))]
        public void Landing_DoesNotThrowTheCarBackUp(string chassis)
        {
            foreach (var assists in new[] { "Arcade", null })
            {
                using var b = new HandlingBench(chassis, assists: assists);
                float rebound = LandingRebound(b, 4f);
                Assert.That(b.Broken, Is.False);
                Assert.That(rebound, Is.LessThan(0.3f), $"rise above rest after a 4 m drop, m ({assists ?? "no assists"})");
            }
        }

        /// <summary>
        /// Playtest 2026-12-04, 15:42: the Mule "throws itself up in corners, I can't turn it". With
        /// Arcade, full lock at 80 km/h on asphalt does not tip a car onto two wheels and keeps the
        /// body near level. The inside wheels may skip: the light Stray has one up a quarter of
        /// the time and both a tenth, at 5.5 degrees of lean at most, its springs at full droop
        /// rather than a roll.
        /// </summary>
        [TestCaseSource(nameof(Chassis))]
        public void Arcade_FullLockAtSpeed_KeepsTheWheelsDown(string chassis)
        {
            using var b = new HandlingBench(chassis, assists: "Arcade");
            b.Settle();
            b.Run(20f, x => Hold(x, 80f), x => x.Kmh >= 79f);
            int steps = 0, lifted = 0, twoUp = 0;
            float lean = 0f;
            b.Run(3f, x =>
            {
                steps++;
                if (x.Car.GroundedWheels < 4)
                    lifted++;
                if (x.Car.GroundedWheels <= 2)
                    twoUp++;
                lean = Mathf.Max(lean, Mathf.Abs(Mathf.DeltaAngle(0f, x.Car.transform.eulerAngles.z)));
                return Hold(x, 80f, 1f);
            });
            Debug.Log($"{chassis}: full lock at 80 km/h, a wheel up {lifted * 100f / steps:0} % and two up {twoUp * 100f / steps:0} % of the time, most lean {lean:0.0} deg");
            Assert.That(b.Broken, Is.False);
            Assert.That(twoUp / (float)steps, Is.LessThan(0.12f), "share of the time on two wheels or fewer");
            Assert.That(lean, Is.LessThan(10f), "most lean, deg");
        }

        /// <summary>
        /// Playtest 2026-12-04, 15:42: the Mule flew almost two seconds into the air on the grid.
        /// A car put down with its wheels pressed into the bump stop rises to its ride height and
        /// no further.
        /// </summary>
        [TestCaseSource(nameof(Chassis))]
        public void PutDownLow_DoesNotLaunch(string chassis)
        {
            using var b = new HandlingBench(chassis, assists: "Arcade");
            b.Settle();
            float rest = b.Position.y;
            b.Car.ResetTo(b.Position + Vector3.down * 0.15f, b.Car.transform.rotation);
            float highest = float.NegativeInfinity;
            b.Run(2f, x =>
            {
                highest = Mathf.Max(highest, x.Position.y);
                return default;
            });
            Assert.That(b.Broken, Is.False);
            Assert.That(highest - rest, Is.LessThan(0.3f), "rise above the ride height, m");
        }

        /// <summary>Playtest 2026-12-04: "very long braking, brake harder". With the Arcade assists a car stops from 100 km/h in under 24 m.</summary>
        [TestCaseSource(nameof(Chassis))]
        public void Arcade_BrakesHard(string chassis)
        {
            using var b = new HandlingBench(chassis, assists: "Arcade");
            float distance = BrakingDistance(b, out float drift);
            Assert.That(b.Kmh, Is.LessThan(1f), "stopped");
            Assert.That(distance, Is.LessThan(24f), "100-0 km/h with Arcade, m");
            Assert.That(drift, Is.LessThan(5f), "heading drift, deg");
        }

        [TestCaseSource(nameof(Chassis))]
        public void Brakes_Straight(string chassis)
        {
            using var b = new HandlingBench(chassis);
            float distance = BrakingDistance(b, out float drift);

            Assert.That(b.Broken, Is.False);
            Assert.That(b.Kmh, Is.LessThan(1f), "stopped");
            Assert.That(distance, Is.InRange(25f, 60f), "100-0 km/h, m");
            Assert.That(drift, Is.LessThan(5f), "heading drift, deg");
        }

        [TestCaseSource(nameof(Chassis))]
        public void AntiLockBrakes_KeepSteeringWhileBraking(string chassis)
        {
            float locked, antiLock;
            using (var b = new HandlingBench(chassis))
                locked = BrakeAndSteerYaw(b);
            using (var b = new HandlingBench(chassis, assists: "Sport"))
                antiLock = BrakeAndSteerYaw(b);

            Assert.That(antiLock, Is.GreaterThan(locked * 1.5f), "yaw while braking hard and steering, deg");
        }

        [TestCaseSource(nameof(Chassis))]
        public void Corners_WithLessGripOnGravel(string chassis)
        {
            float asphalt, gravel;
            using (var b = new HandlingBench(chassis))
                asphalt = LateralGrip(b);
            using (var b = new HandlingBench(chassis, "Gravel"))
                gravel = LateralGrip(b);

            Assert.That(asphalt, Is.InRange(0.7f, 1.3f), "lateral g on asphalt");
            Assert.That(gravel, Is.LessThan(asphalt * 0.9f), "lateral g on gravel");
        }

        [TestCaseSource(nameof(Chassis))]
        public void Handbrake_RotatesTheCar(string chassis)
        {
            using var b = new HandlingBench(chassis);
            Assert.That(HandbrakeYaw(b), Is.GreaterThan(40f), "yaw after a handbrake flick, deg");
            Assert.That(b.Broken, Is.False);
        }

        [TestCaseSource(nameof(Chassis))]
        public void HoldingBrake_FromRest_Reverses(string chassis)
        {
            using var b = new HandlingBench(chassis);
            b.Settle();
            b.Run(3f, _ => new DriverCommands { Brake = 1f });

            Assert.That(b.Car.Gear, Is.EqualTo(Gearbox.Reverse));
            Assert.That(b.Car.ForwardSpeed, Is.LessThan(-1f));
        }

        [TestCaseSource(nameof(Chassis))]
        public void Arcade_TamesTheHandbrakeLessThanItHelps(string chassis)
        {
            // Assists must not stop a deliberate handbrake turn, only keep it from becoming a spin.
            float sim, arcade;
            using (var b = new HandlingBench(chassis))
                sim = HandbrakeYaw(b);
            using (var b = new HandlingBench(chassis, assists: "Arcade"))
                arcade = HandbrakeYaw(b);

            Assert.That(arcade, Is.GreaterThan(25f), "Arcade still turns");
            Assert.That(arcade, Is.LessThanOrEqualTo(sim + 5f), "Arcade does not rotate more than Sim");
        }

        static readonly string[] Profiles = { "Sim", "Sport", "Arcade" };

        /// <summary>Kicks the car sideways with the handbrake into a right-hand turn at 70 km/h.</summary>
        static void Flick(HandlingBench b)
        {
            b.Settle();
            b.Run(15f, x => Hold(x, 70f), x => x.Kmh >= 69f);
            b.Run(0.5f, _ => new DriverCommands { Steer = 1f, Handbrake = true });
        }

        [TestCaseSource(nameof(Chassis))]
        public void Steering_FollowsTheStick_EvenInASlide(string chassis)
        {
            foreach (var assists in Profiles)
            {
                using var b = new HandlingBench(chassis, assists: assists);
                Flick(b);
                int wrongWay = 0;
                b.Run(1f, x =>
                {
                    if (x.Car.SteerAngle < 0f)
                        wrongWay++;
                    return new DriverCommands { Steer = 1f, Throttle = 0.6f };
                });
                b.Run(0.5f, x =>
                {
                    if (x.Car.SteerAngle > 0f)
                        wrongWay++;
                    return new DriverCommands { Steer = -1f, Throttle = 0.6f };
                });

                // Smoothing takes a few steps to swing the wheels across; after that they must never point against the stick.
                Assert.That(wrongWay, Is.LessThanOrEqualTo(10), $"{assists}: steps with the wheels against the stick");
            }
        }

        [TestCaseSource(nameof(Chassis))]
        public void ADriverKeepsASlideUnderControl(string chassis)
        {
            // A plain drifter, throttle for the angle and stick for the direction, after a handbrake
            // flick on asphalt: the slide must never run away into a spin, in any profile.
            foreach (var assists in Profiles)
            {
                using var b = new HandlingBench(chassis, assists: assists);
                Flick(b);
                float largest = 0f;
                var driver = new DriftDriver(25f);
                b.Run(3f, x =>
                {
                    largest = Mathf.Max(largest, Mathf.Abs(x.Car.BodySlipAngle));
                    return driver.Drive(x);
                });

                Assert.That(largest, Is.LessThan(50f), $"{assists}: largest slide angle, deg");
                Assert.That(b.Kmh, Is.GreaterThan(30f), $"{assists}: still driving, not spun");
            }
        }

        [TestCaseSource(nameof(Chassis))]
        public void OnGravel_ADriverCanHoldADrift(string chassis)
        {
            foreach (var assists in Profiles)
            {
                using var b = new HandlingBench(chassis, "Gravel", assists);
                Flick(b);
                b.Run(3f, new DriftDriver(25f).Drive);

                // Arcade grip (gripBoost 1.35) keeps the heavy Mule's slide shallower on gravel,
                // about 9 degrees against the 20 of Sim: a held slide still, not one that dies out.
                float least = assists == "Arcade" ? 7f : 10f;
                Assert.That(Mathf.Abs(b.Car.BodySlipAngle), Is.InRange(least, 45f), $"{assists}: slide angle after 3 s, deg");
                Assert.That(b.Kmh, Is.GreaterThan(30f), $"{assists}: still driving, not spun");
            }
        }

        [TestCaseSource(nameof(Chassis))]
        public void FullLock_KeepsTheFrontGripping(string chassis)
        {
            // A keyboard holds full lock. It must corner about as hard as the best partial lock,
            // not scrub the front tyres far past their peak, even in Sim.
            float best = 0f, full = 0f;
            foreach (var steer in new[] { 0.4f, 0.6f, 0.8f, 1f })
            {
                using var b = new HandlingBench(chassis, assists: "Sim");
                b.Settle();
                b.Run(15f, x => Hold(x, 80f), x => x.Kmh >= 79f);
                b.Run(2f, x => Hold(x, 80f, steer));
                float g = Mathf.Abs(b.Car.LateralG);
                best = Mathf.Max(best, g);
                if (steer >= 1f)
                    full = g;
            }

            Assert.That(full, Is.GreaterThan(best * 0.9f), "lateral g at full lock against the best, 80 km/h, Sim");
        }

        [Test]
        public void Report()
        {
            var report = new StringBuilder("\nHANDLING BENCH (no assists unless noted)\n");
            report.AppendLine("car     0-100 s  0-100 sport  top km/h  100-0 m  100-0 sport  100-0 arc  brake+steer yaw  sport  lat g asph  lat g grav  hb yaw  hb yaw arc  power slide  rebound arc");
            foreach (var chassis in Chassis)
            {
                float zeroTo100, zeroTo100Sport, top, braking, brakingSport, brakingArcade, brakeSteer, brakeSteerSport, asphalt, gravel, handbrake, handbrakeArcade, slide, rebound;
                using (var b = new HandlingBench(chassis, assists: "Arcade")) brakingArcade = BrakingDistance(b, out _);
                using (var b = new HandlingBench(chassis, assists: "Arcade")) rebound = LandingRebound(b, 4f);
                using (var b = new HandlingBench(chassis)) zeroTo100 = ZeroTo100(b, out _);
                using (var b = new HandlingBench(chassis, assists: "Sport")) zeroTo100Sport = ZeroTo100(b, out _);
                using (var b = new HandlingBench(chassis, assists: "Sport")) brakingSport = BrakingDistance(b, out _);
                using (var b = new HandlingBench(chassis)) brakeSteer = BrakeAndSteerYaw(b);
                using (var b = new HandlingBench(chassis, assists: "Sport")) brakeSteerSport = BrakeAndSteerYaw(b);
                using (var b = new HandlingBench(chassis)) top = TopSpeed(b);
                using (var b = new HandlingBench(chassis)) braking = BrakingDistance(b, out _);
                using (var b = new HandlingBench(chassis)) asphalt = LateralGrip(b);
                using (var b = new HandlingBench(chassis, "Gravel")) gravel = LateralGrip(b);
                using (var b = new HandlingBench(chassis)) handbrake = HandbrakeYaw(b);
                using (var b = new HandlingBench(chassis, assists: "Arcade")) handbrakeArcade = HandbrakeYaw(b);
                using (var b = new HandlingBench(chassis)) slide = PowerSlide(b);

                report.AppendLine($"{chassis,-7} {zeroTo100,7:0.00}  {zeroTo100Sport,11:0.00}  {top,8:0}  {braking,7:0.0}  {brakingSport,11:0.0}  {brakingArcade,9:0.0}  {brakeSteer,15:0}  {brakeSteerSport,5:0}  {asphalt,10:0.00}  {gravel,10:0.00}  {handbrake,6:0}  {handbrakeArcade,10:0}  {slide,11:0}  {rebound,11:0.00}");
            }

            Debug.Log(report.ToString());
            TestContext.WriteLine(report.ToString());
        }
    }
}
