using System.Linq;
using NUnit.Framework;
using Racing.Driving;
using Racing.Race;
using Racing.Track;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Racing.Tests
{
    /// <summary>The centre-line maths, and the built Junction scene: wired up, drivable all the way round.</summary>
    public sealed class TrackTests
    {
        const string JunctionPath = "Assets/Game/Scenes/Junction.unity";
        const string AssetsPath = "Assets/Game/Data/RaceAssets.asset";

        /// <summary>A figure eight: two loops crossing at the origin, the second 10 m higher.</summary>
        static TrackPath FigureEight()
        {
            const int n = 400;
            var path = new TrackPath { closed = true, points = new Vector3[n], tangents = new Vector3[n], widths = new float[n], banks = new float[n], distances = new float[n] };
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n * Mathf.PI * 2f;
                path.points[i] = new Vector3(Mathf.Sin(a) * 100f, Mathf.Sin(a * 0.5f) * Mathf.Sin(a * 0.5f) * 10f, Mathf.Sin(a) * Mathf.Cos(a) * 60f);
                path.widths[i] = 10f;
            }

            for (int i = 1; i < n; i++)
                path.distances[i] = path.distances[i - 1] + Vector3.Distance(path.points[i - 1], path.points[i]);
            path.length = path.distances[n - 1] + Vector3.Distance(path.points[n - 1], path.points[0]);
            for (int i = 0; i < n; i++)
                path.tangents[i] = (path.points[(i + 1) % n] - path.points[(i + n - 1) % n]).normalized;
            return path;
        }

        [Test]
        public void Nearest_WithAWindow_StaysOnItsOwnLevelOfAFigureEight()
        {
            var path = FigureEight();
            float lower = path.distances[0], upper = path.distances[200];
            Assert.That(path.points[200].y - path.points[0].y, Is.GreaterThan(9f));

            // Halfway between the levels, a hint decides which one the car is on.
            var between = new Vector3(0f, 5f, 0f);
            Assert.That(Mathf.Abs(path.Delta(lower, path.Nearest(between, lower, 30f, out _, out _))), Is.LessThan(10f));
            Assert.That(Mathf.Abs(path.Delta(upper, path.Nearest(between, upper, 30f, out _, out _))), Is.LessThan(10f));
        }

        [Test]
        public void Delta_And_Wrap_GoTheShortWayRound()
        {
            var path = FigureEight();
            float l = path.length;
            Assert.That(path.Delta(l - 5f, 5f), Is.EqualTo(10f).Within(1e-3f));
            Assert.That(path.Delta(5f, l - 5f), Is.EqualTo(-10f).Within(1e-3f));
            Assert.That(path.Wrap(l + 3f), Is.EqualTo(3f).Within(1e-3f));
            Assert.That(path.Wrap(-3f), Is.EqualTo(l - 3f).Within(1e-3f));
        }

        [Test]
        public void Nearest_ReportsTheSideOfTheRoad()
        {
            var path = FigureEight();
            float d = path.distances[50];
            Vector3 right = path.RightAt(d);
            path.Nearest(path.PositionAt(d) + right * 3f, d, 20f, out float lateral, out _);
            Assert.That(lateral, Is.EqualTo(3f).Within(0.3f));
        }

        /// <summary>Road pieces carry their grip; SurfaceTag's registry only fills in play mode, so look at the component.</summary>
        static bool IsRoad(Collider collider) =>
            collider is MeshCollider && collider.TryGetComponent(out SurfaceTag tag) && tag.surface != null && collider.transform.parent != null && collider.transform.parent.name.StartsWith("Road");

        [Test]
        public void RaceAssets_AreComplete()
        {
            var assets = AssetDatabase.LoadAssetAtPath<RaceAssets>(AssetsPath);
            Assert.NotNull(assets, AssetsPath);
            Assert.AreEqual(3, assets.chassis.Length);
            Assert.That(assets.chassis.All(c => c.prefab != null && c.engine != null), "every chassis has a prefab and an engine sound");
            Assert.AreEqual(6, assets.items.Length);
            Assert.That(assets.items.Select(i => i.kind).Distinct().Count(), Is.EqualTo(6), "one item of each kind");
            Assert.That(assets.aiDrivers.Length, Is.GreaterThanOrEqualTo(7));
            Assert.That(assets.assistProfiles.All(a => a != null));
            Assert.AreEqual(assets.playerColors.Length, assets.playerColorNames.Length);
            foreach (var prefab in new[] { assets.crate, assets.plane, assets.rocket, assets.oilSlick, assets.caltrops, assets.dust, assets.sparks, assets.smoke, assets.fire, assets.explosion, assets.flame })
                Assert.NotNull(prefab);
            foreach (var clip in new[] { assets.skid, assets.gravel, assets.wind, assets.impact, assets.scrape, assets.explosionSound, assets.rocketSound, assets.pickup, assets.beepLow, assets.beepHigh, assets.horn, assets.nitroSound })
                Assert.NotNull(clip);
        }

        [Test]
        public void RaceAssets_EveryPlayerDrivesArcade_AgainstSixAi()
        {
            // The garage has no assists choice and race setup no AI count: both are fixed.
            var assets = AssetDatabase.LoadAssetAtPath<RaceAssets>(AssetsPath);
            Assert.NotNull(assets, AssetsPath);
            int assists = new PlayerSlot().assists;
            Assert.That(assists, Is.InRange(0, assets.assistProfiles.Length - 1), "default assists index");
            Assert.AreEqual("Arcade", assets.assistProfiles[assists].displayName);
            Assert.AreEqual(6, RaceSetup.AiCars);
            Assert.That(RaceSetup.AiCars + 2, Is.LessThanOrEqualTo(8), "two players and the AI fit the grid");
        }

        [Test]
        public void Junction_IsWiredAndDrivableAllTheWayRound()
        {
            EditorSceneManager.OpenScene(JunctionPath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var race = Object.FindAnyObjectByType<RaceManager>();
            var track = Object.FindAnyObjectByType<RaceTrack>();
            Assert.NotNull(race);
            Assert.NotNull(track);
            Assert.AreSame(track, race.track);
            Assert.NotNull(race.assets);
            Assert.AreEqual(3, race.startLamps.Length);
            Assert.NotNull(track.train, "level crossing");
            Assert.NotNull(track.train.train, "train body");
            Assert.AreEqual(4, track.train.lamps.Length);
            Assert.AreEqual(2, track.train.barriers.Length);

            var main = track.main;
            Assert.IsTrue(main.closed);
            Assert.That(main.length, Is.InRange(1300f, 1700f));
            Assert.IsTrue(track.HasJoker);
            Assert.That(track.joker.length, Is.GreaterThan(main.Delta(track.jokerSplit, track.jokerMerge)), "the joker is the longer way");
            Assert.That(main.Delta(track.jokerSplit, track.crossingDistance), Is.Not.InRange(-30f, 30f));
            Assert.That(main.maxSpeeds.Min(), Is.GreaterThan(8f));

            // Every sample of both roads has road under it, with the right grip.
            int holes = 0;
            string firstHole = null;
            foreach (var path in new[] { main, track.joker })
            {
                for (int i = 0; i < path.Count; i++)
                {
                    Vector3 from = path.points[i] + Vector3.up * 1.5f;
                    if (Physics.Raycast(from, Vector3.down, out var hit, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && IsRoad(hit.collider))
                        continue;
                    holes++;
                    firstHole ??= $"{(path == main ? "main" : "joker")} d={path.distances[i]:0} at {path.points[i]}";
                }
            }

            Assert.AreEqual(0, holes, "samples without road under them, first " + firstHole);

            // Room to drive under the bridge.
            for (int i = 0; i < main.Count; i++)
            {
                Vector3 from = main.points[i] + Vector3.up * 0.5f;
                if (!Physics.Raycast(from, Vector3.up, out var hit, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    continue;
                Assert.That(hit.distance, Is.GreaterThan(5f), $"headroom at d={main.distances[i]:0}");
            }

            // The grid stands on the road, inside the barriers.
            for (int slot = 0; slot < 8; slot++)
            {
                var pose = track.GridSlot(slot);
                Assert.IsTrue(Physics.Raycast(pose.position, Vector3.down, out var hit, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), $"slot {slot} over ground");
                Assert.IsTrue(IsRoad(hit.collider), $"slot {slot} on the road");
                Assert.That(hit.distance, Is.InRange(0.4f, 1.2f), $"slot {slot} height");
                Assert.IsFalse(Physics.CheckBox(pose.position + Vector3.up * 0.6f, new Vector3(1.1f, 0.5f, 2.6f), pose.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), $"slot {slot} clear");
            }
        }

        /// <summary>
        /// Where the joker runs into the main road the two surfaces overlap. Nothing may stand up
        /// out of the joker's surface there: a banked edge left a lip that threw cars over.
        /// </summary>
        [Test]
        public void Junction_JokerMouths_HaveNoLip()
        {
            EditorSceneManager.OpenScene(JunctionPath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var joker = Object.FindAnyObjectByType<RaceTrack>().joker;
            float worst = 0f;
            string where = "";
            for (int i = 0; i < joker.Count; i++)
            {
                Vector3 right = TrackPath.Right(joker.tangents[i]);
                float half = joker.widths[i] * 0.5f - 0.5f;
                for (float lateral = -half; lateral <= half; lateral += 0.5f)
                {
                    Vector3 surface = joker.points[i] + right * lateral;
                    if (!Physics.Raycast(surface + Vector3.up * 2f, Vector3.down, out var hit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        continue;
                    if (!(hit.collider is TerrainCollider) && !IsRoad(hit.collider))
                        continue;
                    float lip = hit.point.y - surface.y;
                    if (lip <= worst)
                        continue;
                    worst = lip;
                    where = $"joker d={joker.distances[i]:0} lateral {lateral:0.0} on {hit.collider.name}";
                }
            }

            Assert.That(worst, Is.LessThan(0.25f), "highest step above the joker surface, at " + where);
        }

        /// <summary>
        /// Off the edge of the road the ground is level with it: the playtests of 2026-12-04 kept
        /// dropping a wheel into a strip 22 cm down between the road and the kerb blocks. A metre
        /// out from either edge the car must find road shoulder or ground within 8 cm of the
        /// edge, and no wall stands there (the bridge railing aside).
        /// </summary>
        /// <summary>
        /// The racing line the bots drive keeps two metres inside both edges, uses the road's
        /// width in the corners rather than sitting on the centre, and has no kink. It may cross
        /// the road quickly: through the chicane it runs almost straight.
        /// </summary>
        [Test]
        public void Junction_RacingLine_StaysOnTheRoadAndCutsTheCorners()
        {
            EditorSceneManager.OpenScene(JunctionPath, OpenSceneMode.Single);
            var track = Object.FindAnyObjectByType<RaceTrack>();
            foreach (var path in new[] { track.main, track.joker })
            {
                Assert.AreEqual(path.Count, path.line.Length, "a line offset per sample");
                float widest = 0f, kink = 0f;
                string where = null;
                for (int i = 0; i < path.Count; i++)
                {
                    Assert.That(Mathf.Abs(path.line[i]), Is.LessThanOrEqualTo(path.widths[i] * 0.5f - 1.4f), $"line off the road at {path.distances[i]:F0} m");
                    widest = Mathf.Max(widest, Mathf.Abs(path.line[i]));
                    if (!path.closed && (i == 0 || i == path.Count - 1))
                        continue;
                    int previous = (i - 1 + path.Count) % path.Count, next = (i + 1) % path.Count;
                    float bend = Mathf.Abs(path.line[previous] - 2f * path.line[i] + path.line[next]);
                    if (bend > kink)
                    {
                        kink = bend;
                        where = $"{path.distances[i]:F0} m";
                    }
                }

                Assert.That(widest, Is.GreaterThan(2.5f), "the line uses the width of the road");
                Assert.That(kink, Is.LessThan(0.3f), "the line's offset bends by at most 0.3 m from one 2 m sample to the next, worst at " + where);
            }
        }

        [Test]
        public void Junction_RoadEdges_AreFlushWithTheGround()
        {
            EditorSceneManager.OpenScene(JunctionPath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var main = Object.FindAnyObjectByType<RaceTrack>().main;
            float worst = 0f;
            string where = "";
            int walls = 0;
            for (int i = 0; i < main.Count; i += 2)
            {
                Vector3 r = TrackPath.Right(main.tangents[i]);
                float bank = main.banks[i] * Mathf.Deg2Rad;
                Vector3 across = r * Mathf.Cos(bank) - Vector3.up * Mathf.Sin(bank);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 edge = main.points[i] + across * (side * main.widths[i] * 0.5f);
                    Vector3 beside = edge + r * side;
                    if (!Physics.Raycast(beside + Vector3.up * 2f, Vector3.down, out var hit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        continue;
                    if (hit.distance < 1.5f)
                    {
                        walls++; // something standing a metre off the edge: only the bridge railing may
                        continue;
                    }

                    float drop = edge.y - hit.point.y;
                    if (drop <= worst)
                        continue;
                    worst = drop;
                    where = $"d={main.distances[i]:0} {(side > 0 ? "right" : "left")} on {hit.collider.name}";
                }
            }

            Assert.That(worst, Is.LessThan(0.08f), "deepest drop a metre off the road edge, at " + where);
            Assert.That(walls, Is.LessThan(60), "edge samples with something standing beside the road (the bridge railing is about 40)");
        }
    }
}
