using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Racing.Race;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Racing.Tests
{
    /// <summary>
    /// A whole race on the real circuit with computer drivers only: the grid, the start, laps,
    /// the joker, the train and the finish all have to work for the field to get home. Prints a
    /// table of how each driver did and where anyone got stuck.
    /// </summary>
    public sealed class RaceSmokeTests
    {
        const float Step = 1f / 60f;

        /// <param name="difficulty">Normal, and Hard: since the playtest of 2026-12-04 Hard drives near the grip limit, and must still get round.</param>
        [UnityTest, Timeout(900000)]
        public IEnumerator Junction_AiFieldFinishesTheRace([Values(1, 2)] int difficulty)
        {
            RaceSetup.Players.Clear();
            RaceSetup.NoPlayers = true;
            RaceSetup.AiCount = 7;
            RaceSetup.Laps = 2;
            RaceSetup.Difficulty = difficulty;
            Time.captureDeltaTime = Step;
            var telemetry = Racing.Playtest.Telemetry.Begin(Path.Combine(Application.temporaryCachePath, "telemetry-test"));
            Assert.NotNull(telemetry, "telemetry session");
            string folder = telemetry.Folder;
            try
            {
                yield return SceneManager.LoadSceneAsync("Junction", LoadSceneMode.Single);
                var race = Object.FindAnyObjectByType<RaceManager>();
                Assert.NotNull(race, "RaceManager in Junction");
                yield return null;
                Assert.AreEqual(7, race.Cars.Count, "cars on the grid");

                var respawns = race.Cars.ToDictionary(c => c, _ => 0);
                var respawnLog = new StringBuilder("respawned at:");
                var wrecks = race.Cars.ToDictionary(c => c, _ => 0);
                var stuckAt = race.Cars.ToDictionary(c => c, _ => new List<string>());
                var lastProgress = race.Cars.ToDictionary(c => c, _ => float.NegativeInfinity);
                var lastMoved = race.Cars.ToDictionary(c => c, _ => 0f);

                // 16:43 playtest: a respawned car is a ghost to the others until it is clear of them.
                var ghostSince = race.Cars.ToDictionary(c => c, _ => -1f);
                float longestGhost = 0f;
                int notGhosts = 0, stillSolid = 0;
                foreach (var car in race.Cars)
                {
                    var c = car;
                    var recorder = c.Car.Body.gameObject.AddComponent<FlipRecorder>();
                    recorder.car = c.Car;
                    c.OnRespawned += _ =>
                    {
                        respawns[c]++;
                        if (!c.Ghost)
                            notGhosts++;
                        else if (ghostSince[c] < 0f)
                            ghostSince[c] = race.RaceTime;
                        var other = race.Cars.First(o => o != c);
                        if (!Physics.GetIgnoreCollision(SolidOf(c), SolidOf(other)))
                            stillSolid++;
                        respawnLog.Append($"\n  {c.driverName}@{c.Distance:0}{(c.OnJoker ? "j" : "")} {c.RespawnReason} from ({c.RespawnedFrom.x:0},{c.RespawnedFrom.y:0.0},{c.RespawnedFrom.z:0}) t={race.RaceTime:0}");
                        respawnLog.Append(recorder.Report());
                    };
                    if (c.Damage != null)
                        c.Damage.OnWrecked += (_, _) => wrecks[c]++;
                }

                // Playtest 2026-12-04, 15:42: a Mule flew into the sky from the grid during the countdown.
                var gridHeight = race.Cars.ToDictionary(c => c, c => c.Car.Body.position.y);
                float gridRise = 0f;
                string gridRiser = "nobody";

                // Slowest speed in each 25 m of the last lap (off the joker) and frames with a wheel
                // on the ground beside the road, to set the bots' pace against a player's telemetry.
                const float Bucket = 25f;
                var trace = race.Cars.ToDictionary(c => c, _ => new float[80]);
                var verge = race.Cars.ToDictionary(c => c, _ => 0);

                var log = new StringBuilder();
                float t = 0f;
                bool started = false;
                while (t < 480f && !race.Finished)
                {
                    yield return null;
                    t += Step;
                    started |= race.Racing;
                    if (!started)
                    {
                        foreach (var car in race.Cars)
                        {
                            float rise = car.Car.Body.position.y - gridHeight[car];
                            if (rise > gridRise)
                            {
                                gridRise = rise;
                                gridRiser = car.driverName;
                            }
                        }
                    }

                    if (!race.Racing)
                        continue;
                    foreach (var car in race.Cars)
                    {
                        if (ghostSince[car] >= 0f && !car.Ghost)
                        {
                            longestGhost = Mathf.Max(longestGhost, race.RaceTime - ghostSince[car]);
                            ghostSince[car] = -1f;
                        }

                        if (car.Finished)
                            continue;
                        if (car.CurrentLap == RaceSetup.Laps && !car.OnJoker)
                        {
                            int bucket = Mathf.Clamp((int)(car.Distance / Bucket), 0, 79);
                            float kmh = car.Car.Body.linearVelocity.magnitude * 3.6f;
                            var row = trace[car];
                            row[bucket] = row[bucket] == 0f ? kmh : Mathf.Min(row[bucket], kmh);
                        }

                        for (int w = 0; w < car.Car.WheelCount; w++)
                        {
                            var surface = car.Car.GetWheel(w).Surface;
                            if (surface != null && surface.displayName == "Dirt")
                            {
                                verge[car]++;
                                break;
                            }
                        }

                        if (car.Progress > lastProgress[car] + 8f)
                        {
                            lastProgress[car] = car.Progress;
                            lastMoved[car] = race.RaceTime;
                        }
                        else if (race.RaceTime - lastMoved[car] > 12f)
                        {
                            var p = car.transform.position;
                            var touching = Physics.OverlapBox(p, new Vector3(1.6f, 1.2f, 3.2f), car.transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                                .Where(c => c.attachedRigidbody != car.Car.Body).Select(c => c.name).Distinct();
                            stuckAt[car].Add($"{race.RaceTime:0}s d={car.Distance:0}{(car.OnJoker ? " joker" : "")} ({p.x:0},{p.y:0},{p.z:0}) " +
                                             $"lat {car.Lateral:0.0} up {car.transform.up.y:0.00} v {car.Car.Body.linearVelocity.magnitude:0.0} [{string.Join(",", touching)}]");
                            lastMoved[car] = race.RaceTime;
                        }
                    }

                    if (Mathf.Repeat(race.RaceTime, 15f) < Step)
                    {
                        log.Append($"t={race.RaceTime:0}s ");
                        foreach (var car in race.Cars.OrderBy(c => c.Position))
                            log.Append($" P{car.Position} {car.driverName} L{car.CurrentLap} {car.Distance:0}m {car.Car.Body.linearVelocity.magnitude * 3.6f:0}km/h |");
                        log.AppendLine();
                    }
                }

                var table = new StringBuilder();
                table.AppendLine($"JUNCTION AI RACE ({(difficulty == 2 ? "Hard" : "Normal")}): {RaceSetup.Laps} laps, {race.Cars.Count} cars, race time {race.RaceTime:0.0} s, finished {race.Finished}");
                table.AppendLine("pos driver        car                 finish   best lap  joker  respawns wrecks takedowns  stuck");
                foreach (var car in race.Cars.OrderBy(c => c.Position))
                {
                    table.AppendLine($"{car.Position,3} {car.driverName,-13} {car.name.Substring(car.name.IndexOf('(') + 1).TrimEnd(')'),-18} " +
                                     $"{(car.Finished ? car.FinishTime.ToString("0.0") : "DNF"),7} {(float.IsInfinity(car.BestLap) ? "-" : car.BestLap.ToString("0.0")),9} " +
                                     $"{(car.JokerTaken ? "yes" : "no"),5} {respawns[car],9} {wrecks[car],6} {car.Takedowns,9}  {string.Join("; ", stuckAt[car])}");
                }

                table.AppendLine($"ghosts: longest {longestGhost:0.0} s");
                table.AppendLine("slowest km/h per 25 m of the last lap, from 0 m:");
                foreach (var car in race.Cars.OrderBy(c => c.Position).Take(3))
                {
                    var row = trace[car];
                    table.AppendLine($"  {car.driverName,-11} verge frames {verge[car],5} | " +
                                     string.Join(" ", Enumerable.Range(0, row.Length).Where(b => row[b] > 0f).Select(b => $"{b * Bucket:0}:{row[b]:0}")));
                }

                Debug.Log(table + respawnLog.ToString() + "\n" + log);
                Assert.IsTrue(started, "the race started");
                Assert.That(gridRise, Is.LessThan(0.5f), $"highest a car rose off its grid slot before the start, m ({gridRiser})");
                int finished = race.Cars.Count(c => c.Finished);
                Assert.GreaterOrEqual(finished, 5, "cars that finished");
                float best = race.Cars.Min(c => c.BestLap);
                Assert.GreaterOrEqual(race.Cars.Count(c => c.JokerTaken), 6, "cars that took the joker");
                Assert.Less(best, 120f, "fastest lap, s");
                Assert.LessOrEqual(respawns.Values.Sum(), 8, "respawns in the field: the pace must not throw cars off");
                Assert.Greater(best, 40f, "fastest lap, s");
                Assert.AreEqual(0, notGhosts, "respawned cars that were not ghosts");
                Assert.AreEqual(0, stillSolid, "respawned ghosts that still collided with another car");
                Assert.That(longestGhost, Is.LessThan(10f), "longest a respawned car stayed a ghost, s");
                foreach (var car in race.Cars.Where(c => c.Ghost))
                    Assert.That(race.RaceTime - ghostSince[car], Is.LessThan(10f), $"{car.driverName} still a ghost at the end");

                // The playtest recorder saw the race.
                Racing.Playtest.Telemetry.End();
                yield return null;
                var lines = File.ReadAllLines(Path.Combine(folder, "events.jsonl"));
                foreach (string type in new[] { "session", "scene", "go", "finish", "results", "perf", "end" })
                    Assert.That(lines.Any(l => l.Contains($"\"type\":\"{type}\"")), $"telemetry has a {type} event");
                Assert.That(lines.All(l => l.StartsWith("{\"wall\":\"") && l.EndsWith("}")), "every event is one JSON object");
                Assert.That(File.Exists(Path.Combine(folder, "samples.csv")));
            }
            finally
            {
                Racing.Playtest.Telemetry.End();
                Time.captureDeltaTime = 0f;
                RaceSetup.NoPlayers = false;
            }
        }

        static Collider SolidOf(RaceCar car) => car.GetComponentsInChildren<Collider>().First(c => !c.isTrigger);
    }

    /// <summary>Test-only: remembers recent hits and the moment the car first tipped, to explain a flip.</summary>
    sealed class FlipRecorder : MonoBehaviour
    {
        public Racing.Driving.CarController car;
        readonly List<(float time, string what)> hits = new();
        string tipped = "";

        void OnCollisionEnter(Collision collision)
        {
            string other = collision.rigidbody != null ? collision.rigidbody.name : collision.collider.name;
            Vector3 n = collision.contactCount > 0 ? collision.GetContact(0).normal : Vector3.zero;
            hits.Add((Time.time, $"{other} {collision.relativeVelocity.magnitude * 3.6f:0}km/h n=({n.x:0.0},{n.y:0.0},{n.z:0.0})"));
            if (hits.Count > 8)
                hits.RemoveAt(0);
        }

        void FixedUpdate()
        {
            float up = transform.up.y;
            if (up < 0.6f && tipped == "")
                tipped = $"tipped at {Time.time:0.0}s {car.Body.linearVelocity.magnitude * 3.6f:0}km/h wheels {car.GroundedWheels} roll rate {Vector3.Dot(car.Body.angularVelocity, transform.forward):0.0}";
            else if (up > 0.9f && car.GroundedWheels >= 3)
                tipped = "";
        }

        public string Report()
        {
            var sb = new StringBuilder();
            if (tipped != "")
                sb.Append($"\n      {tipped}");
            foreach (var (time, what) in hits)
                if (Time.time - time < 8f)
                    sb.Append($"\n      hit {time:0.0}s {what}");
            hits.Clear();
            tipped = "";
            return sb.ToString();
        }
    }
}
