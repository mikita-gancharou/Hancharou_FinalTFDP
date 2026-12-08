using System.Text;
using NUnit.Framework;
using Racing.Data;
using Racing.Driving;
using UnityEngine;

namespace Racing.Tests
{
    /// <summary>
    /// Steering and grip numbers for tuning: what a keyboard player gets at full lock, how much
    /// cornering the car can give at all, whether it turns under power, how fast it turns in.
    /// Prints tables; the only assertion is that nothing breaks.
    /// </summary>
    [Category("Diagnostics")]
    public class HandlingDiagnostics
    {
        static readonly string[] Chassis = { "Stray", "Outlaw", "Mule" };
        static readonly string[] Assists = { "Sim", "Sport", "Arcade" };

        static DriverCommands Hold(HandlingBench b, float kmh, float steer = 0f) =>
            new() { Throttle = Mathf.Clamp01((kmh - b.Kmh) * 0.15f), Brake = Mathf.Clamp01((b.Kmh - kmh - 3f) * 0.1f), Steer = steer };

        struct Sample
        {
            public float LatG, Yaw, BodySlip, FrontAngle, RearAngle, FrontRatio, RearRatio, Steer, Kmh;
            public int Count;

            /// <summary>Set when the car never reached the asked speed: it is the car's top speed.</summary>
            public float TopSpeed;

            public void Add(HandlingBench b)
            {
                var c = b.Car;
                var fl = c.GetWheel(0);
                var fr = c.GetWheel(1);
                var rl = c.GetWheel(2);
                var rr = c.GetWheel(3);
                LatG += Mathf.Abs(c.LateralG);
                Yaw += Mathf.Abs(Vector3.Dot(c.Body.angularVelocity, c.transform.up)) * Mathf.Rad2Deg;
                BodySlip += Mathf.Abs(c.BodySlipAngle);
                FrontAngle += (Mathf.Abs(fl.SlipAngle) + Mathf.Abs(fr.SlipAngle)) * 0.5f;
                RearAngle += (Mathf.Abs(rl.SlipAngle) + Mathf.Abs(rr.SlipAngle)) * 0.5f;
                FrontRatio += (fl.SlipRatio + fr.SlipRatio) * 0.5f;
                RearRatio += (rl.SlipRatio + rr.SlipRatio) * 0.5f;
                Steer += Mathf.Abs(c.SteerAngle);
                Kmh += b.Kmh;
                Count++;
            }

            public override string ToString()
            {
                if (TopSpeed > 0f)
                    return $"  -- tops out at {TopSpeed:0} km/h";

                float n = Mathf.Max(1, Count);
                return $"{Kmh / n,5:0} {LatG / n,6:0.00} {Yaw / n,6:0.0} {BodySlip / n,6:0.0} {Steer / n,6:0.0} {FrontAngle / n,6:0.0} {RearAngle / n,6:0.0} {FrontRatio / n,6:0.00} {RearRatio / n,6:0.00}";
            }
        }

        const string Header = "  kmh  lat g  yaw°/s  slip°  steer°  αF°    αR°    κF     κR";

        static Sample Circle(string chassis, string assists, float kmh, float steer, string surface = "Asphalt")
        {
            using var b = new HandlingBench(chassis, surface, assists);
            b.Settle();
            b.Run(60f, x => Hold(x, kmh), x => x.Kmh >= kmh - 1f);
            if (b.Kmh < kmh - 5f)
                return new Sample { TopSpeed = b.Kmh };

            b.Run(1.5f, x => Hold(x, kmh, steer));
            var sample = new Sample();
            b.Run(1.5f, x =>
            {
                sample.Add(x);
                return Hold(x, kmh, steer);
            });
            Assert.That(b.Broken, Is.False);
            return sample;
        }

        static Sample PowerTurn(string chassis, string assists)
        {
            using var b = new HandlingBench(chassis, assists: assists);
            b.Settle();
            b.Run(20f, x => Hold(x, 40f), x => x.Kmh >= 39f);
            var sample = new Sample();
            b.Run(2f, x =>
            {
                if (x.Time > 0f)
                    sample.Add(x);
                return new DriverCommands { Throttle = 1f, Steer = 1f };
            });
            return sample;
        }

        /// <summary>Drivers after the handbrake flick into a right-hand turn; each call makes a fresh one.</summary>
        static readonly (string name, System.Func<System.Func<HandlingBench, DriverCommands>> make)[] Drivers =
        {
            ("stick centred", () => _ => new DriverCommands { Throttle = 0.6f }),
            ("stick in", () => _ => new DriverCommands { Steer = 1f, Throttle = 0.6f }),
            ("drifter 25 deg", () => new DriftDriver(25f).Drive),
        };

        /// <summary>
        /// Kicks the car into a slide with the handbrake, then drives it with a driver policy and
        /// some throttle. Returns the slide angle averaged over each half-second, the largest one
        /// and the speed at the end.
        /// </summary>
        static string Drift(string chassis, string assists, System.Func<HandlingBench, DriverCommands> driver,
            System.Action<AssistProfile> change = null, string surface = "Asphalt")
        {
            using var b = new HandlingBench(chassis, surface, assists);
            AssistProfile changed = null;
            if (change != null && b.Car.assists != null)
            {
                changed = Object.Instantiate(b.Car.assists);
                change(changed);
                b.Car.assists = changed;
            }

            b.Settle();
            b.Run(20f, x => Hold(x, 70f), x => x.Kmh >= 69f);
            b.Run(0.5f, _ => new DriverCommands { Steer = 1f, Handbrake = true });

            var averages = new float[6];
            float peak = 0f;
            int step = 0;
            int perBucket = Mathf.RoundToInt(0.5f / HandlingBench.StepSeconds);
            b.Run(3f, x =>
            {
                float slip = Mathf.Abs(x.Car.BodySlipAngle);
                peak = Mathf.Max(peak, slip);
                int bucket = Mathf.Min(step++ / perBucket, averages.Length - 1);
                averages[bucket] += slip / perBucket;
                return driver(x);
            });

            if (changed != null)
                Object.Destroy(changed);

            var line = new StringBuilder();
            foreach (var average in averages)
                line.Append($"{average,6:0}");
            line.Append($"   max {peak,3:0}   {b.Kmh,4:0} km/h");
            return line.ToString();
        }

        static float TurnIn(string chassis, string assists)
        {
            using var b = new HandlingBench(chassis, assists: assists);
            b.Settle();
            b.Run(20f, x => Hold(x, 80f), x => x.Kmh >= 79f);
            float start = b.Time;
            float reached = -1f;
            float final = 0f;
            var trace = new float[180];
            int i = 0;
            b.Run(3f, x =>
            {
                if (i < trace.Length)
                    trace[i++] = Mathf.Abs(Vector3.Dot(x.Car.Body.angularVelocity, x.Car.transform.up));
                return Hold(x, 80f, 0.4f);
            });
            final = trace[Mathf.Min(i, trace.Length) - 1];
            for (int k = 0; k < i; k++)
            {
                if (trace[k] >= final * 0.63f)
                {
                    reached = k * HandlingBench.StepSeconds;
                    break;
                }
            }

            return reached;
        }

        [Test]
        public void KeyboardFullLock()
        {
            var log = new StringBuilder("\nFULL LOCK (steer = 1, speed held)\ncar     assists  " + Header + "\n");
            foreach (var chassis in Chassis)
            foreach (var assists in Assists)
            foreach (var kmh in new[] { 60f, 100f, 150f, 200f })
                log.AppendLine($"{chassis,-7} {assists ?? "Sim",-7} {Circle(chassis, assists, kmh, 1f)}");
            Print(log);
        }

        [Test]
        public void SteerSweep()
        {
            var log = new StringBuilder("\nSTEER SWEEP, no assists\ncar     steer  " + Header + "\n");
            foreach (var kmh in new[] { 80f, 150f, 200f })
            foreach (var chassis in Chassis)
            {
                foreach (var steer in new[] { 0.05f, 0.1f, 0.2f, 0.3f, 0.45f, 0.6f, 0.8f, 1f })
                {
                    var sample = Circle(chassis, null, kmh, steer);
                    log.AppendLine($"{chassis,-7} {steer,5:0.00}  {sample}");
                    if (sample.TopSpeed > 0f)
                        break;
                }
            }
            Print(log);
        }

        [Test]
        public void PowerTurns()
        {
            var log = new StringBuilder("\nPOWER TURN from 40 km/h, throttle 1, steer 1, 2 s\ncar     assists  " + Header + "\n");
            foreach (var chassis in Chassis)
            foreach (var assists in Assists)
                log.AppendLine($"{chassis,-7} {assists ?? "Sim",-7} {PowerTurn(chassis, assists)}");
            Print(log);
        }

        [Test]
        public void DriftHold()
        {
            var log = new StringBuilder("\nDRIFT: handbrake flick into a right-hand turn at 70 km/h, then a driver for 3 s (fixed sticks use throttle 0.6)\n" +
                "slide angle averaged per half second, degrees\ncar     assists  driver          0-.5  -1.0  -1.5  -2.0  -2.5  -3.0\n");
            foreach (var chassis in Chassis)
            foreach (var assists in Assists)
            foreach (var (name, make) in Drivers)
                log.AppendLine($"{chassis,-7} {assists ?? "Sim",-7}  {name,-14} {Drift(chassis, assists, make())}");

            log.AppendLine("on gravel:");
            foreach (var chassis in Chassis)
            foreach (var assists in Assists)
                log.AppendLine($"{chassis,-7} {assists ?? "Sim",-7}  {"drifter 25 deg",-14} {Drift(chassis, assists, new DriftDriver(25f).Drive, surface: "Gravel")}");
            Print(log);
        }

        [Test]
        public void DriftAblation()
        {
            var log = new StringBuilder("\nDRIFT ABLATION: Arcade with one aid off, the drifter holding 25 deg\n" +
                "car     changed           0-.5  -1.0  -1.5  -2.0  -2.5  -3.0\n");
            var changes = new (string name, System.Action<AssistProfile> change)[]
            {
                ("Arcade", null),
                ("no stability", a => a.stabilityControl = 0f),
                ("no traction", a => a.tractionControl = 0f),
                ("no steer limit", a => a.steeringLimit = 0f),
            };
            foreach (var chassis in Chassis)
            foreach (var (name, change) in changes)
                log.AppendLine($"{chassis,-7} {name,-15} {Drift(chassis, "Arcade", new DriftDriver(25f).Drive, change)}");
            Print(log);
        }

        [Test]
        public void TurnInTimes()
        {
            var log = new StringBuilder("\nTURN-IN at 80 km/h, steer 0.4: seconds to 63% of the settled yaw rate\ncar     Sim    Sport  Arcade\n");
            foreach (var chassis in Chassis)
                log.AppendLine($"{chassis,-7} {TurnIn(chassis, null),5:0.00}  {TurnIn(chassis, "Sport"),5:0.00}  {TurnIn(chassis, "Arcade"),5:0.00}");
            Print(log);
        }

        static void Print(StringBuilder log)
        {
            Debug.Log(log.ToString());
            TestContext.WriteLine(log.ToString());
        }
    }
}
