using System.Collections.Generic;
using Racing.Data;
using Racing.Driving;
using Racing.Race;
using Racing.Track;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Racing.EditorTools
{
    /// <summary>
    /// Builds the Junction circuit from its control points: the sampled centre lines, terrain
    /// shaped around them, road meshes per surface, barriers, the bridge of the figure eight,
    /// the ford, the level crossing and its train, the start gantry, the joker's repair zone,
    /// props, lighting and the race manager. Safe to run again: the scene and its generated
    /// meshes and terrain are rebuilt from scratch.
    /// </summary>
    public static class JunctionBuilder
    {
        public const string ScenePath = "Assets/Game/Scenes/Junction.unity";
        const string Generated = ContentKit.ArtRoot + "/Junction";
        const string MeshStorePath = Generated + "/Meshes.asset";

        const float Spacing = 2f;
        const float Gravity = 9.81f;
        const float JokerWidth = 10f;
        /// <summary>How far inside each edge the racing line keeps a car's centre: half a car and a metre.</summary>
        const float WallMargin = 1f; // extra room the racing line leaves on a side with blocks (Guarded): the bots hit them on the way out of a corner
        const float LineMargin = 1.5f; // 2 m until the 15:42 playtest; the bots took the chicane at 64 km/h where the player did 140
        /// <summary>Samples over which the joker's racing line fades in from its ends.</summary>
        const int LineEnds = 10;
        const float BarrierGap = 1.2f;
        const float BarrierHeight = 1f;
        const float BarrierColliderHeight = 2.4f;
        const float SkirtDepth = 2.6f;

        const float TerrainSize = 820f;
        const int HeightResolution = 513;
        const int AlphaResolution = 256;
        const float TerrainFloor = -30f;
        const float TerrainHeight = 80f;
        static readonly Vector2 TerrainOrigin = new(30f - TerrainSize * 0.5f, -80f - TerrainSize * 0.5f);

        const float RailWest = -330f;
        const float RailEast = 20f;
        const float ShedWest = 0f;
        const float ShedEast = 145f;
        const float TrainLength = 104f;

        const RoadSurface A = RoadSurface.Asphalt, G = RoadSurface.Gravel, C = RoadSurface.Concrete, W = RoadSurface.Water;

        readonly struct Node
        {
            public readonly Vector3 Position;
            public readonly float Width;
            public readonly RoadSurface Surface;
            public readonly float Bank;

            public Node(float x, float y, float z, float width, RoadSurface surface, float bank = 0f)
            {
                Position = new Vector3(x, y, z);
                Width = width;
                Surface = surface;
                Bank = bank;
            }

            public Vector4 Packed => new(Position.x, Position.y, Position.z, Width);
        }

        /// <summary>
        /// The lap, in driving order. Banks are magnitudes; the side comes from the turn. A
        /// sample takes the surface of the nearer node. Since the playtest of 2026-12-04 the lap
        /// is asphalt (the grip of the start straight) but for the gravel straight into the ford
        /// and a strip of concrete on the bridge; the joker is the other gravel.
        /// </summary>
        static readonly Node[] Loop =
        {
            new(190f, 0f, -212f, 14f, A),
            new(190f, 0f, -160f, 14f, A), // start
            new(190f, 0f, -95f, 14f, A),
            new(184f, 0f, -52f, 18f, A), // T1
            new(165f, 0f, -28f, 18f, A),
            new(135f, 0f, -24f, 18f, A),
            new(105f, -1f, -34f, 13f, A),
            new(60f, -3f, -32f, 12f, A), // descent
            new(0f, -6f, 0f, 12f, A), // under the bridge
            new(-45f, -10f, 30f, 12f, A),
            new(-95f, -13f, 38f, 12f, A, 8f), // berm
            new(-128f, -15f, 72f, 12f, A, 8f),
            new(-115f, -15f, 118f, 12f, A, 10f), // berm
            new(-70f, -15f, 138f, 12f, G, 10f), // the gravel straight into the ford
            new(-25f, -15f, 140f, 12f, W), // ford
            new(20f, -15f, 135f, 12f, A),
            new(70f, -13f, 118f, 12f, A, 8f),
            new(95f, -9f, 85f, 12f, A, 8f),
            new(80f, -2f, 52f, 11f, A), // climb
            new(40f, 3f, 30f, 10f, A),
            new(0f, 4f, 0f, 9f, C), // bridge
            new(-40f, 4f, -35f, 10f, A),
            // The chicane: 12 m wide since a morning playtest (at 9 m on gravel it could not be
            // driven). Each apex sits 2 m further out since the 15:42 playtest, which went through
            // the S almost straight at 150 km/h: its swing was no more than the road's width.
            new(-72f, 4f, -79.5f, 12f, A),
            new(-60f, 4f, -110.5f, 12f, A),
            new(-80f, 4f, -139.5f, 12f, A),
            new(-75f, 4f, -180f, 10f, A), // level crossing
            new(-55f, 3f, -222f, 12f, A),
            new(-5f, 1f, -240f, 14f, A), // back straight
            new(60f, 0f, -245f, 14f, A),
            new(120f, 0f, -250f, 14f, A),
            new(158f, 0f, -256f, 15f, A, 10f), // berm
            new(183f, 0f, -240f, 15f, A, 10f),
        };

        static readonly Vector3 StartNear = new(190f, 0f, -160f);
        static readonly Vector3 TabletopNear = new(60f, 0f, -245f);
        static readonly Vector3 CrossingNear = new(-75f, 4f, -180f);
        static readonly Vector3 JokerSplitNear = new(-38f, 2f, -229f);
        static readonly Vector3 JokerMergeNear = new(146f, 0f, -253f);
        static readonly Vector3[] JokerVia = { new(-20f, 1f, -262f), new(20f, 0.5f, -290f), new(75f, 0f, -298f), new(115f, 0f, -282f) };

        sealed class Kit
        {
            public readonly Dictionary<RoadSurface, Material> road = new();
            public readonly Dictionary<RoadSurface, SurfaceDefinition> grip = new();
            public SurfaceDefinition dirt;
            public Material barrier, concrete, steel, rust, ballast, loco, wagon, water, lampOff, lampRed, lampGreen;
            public Material checker, white, tyre, repair, paint, seats, shed, terrain, sky;
            public TerrainLayer[] layers;
        }

        sealed class MeshBuilder
        {
            readonly List<Vector3> vertices = new();
            readonly List<Vector2> uvs = new();
            readonly List<int> triangles = new();

            public int Add(Vector3 vertex, Vector2 uv)
            {
                vertices.Add(vertex);
                uvs.Add(uv);
                return vertices.Count - 1;
            }

            /// <summary>A quad from a-b (one edge) to c-d (the next), facing roughly toward a direction.</summary>
            public void Quad(int a, int b, int c, int d, Vector3 facing)
            {
                Vector3 normal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                if (Vector3.Dot(normal, facing) >= 0f)
                    triangles.AddRange(new[] { a, b, c, c, b, d });
                else
                    triangles.AddRange(new[] { a, c, b, c, d, b });
            }

            public bool Empty => triangles.Count == 0;

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                if (vertices.Count > 65000)
                    mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return Keep(mesh);
            }
        }

        static Object store;
        static float[,] ground;
        static TrackPath mainPath, jokerPath;

        [MenuItem("Tools/Racing/Build Junction")]
        public static void Build()
        {
            var assets = AssetDatabase.LoadAssetAtPath<RaceAssets>(RaceContentBuilder.AssetsPath);
            if (assets == null)
                assets = RaceContentBuilder.Build();

            if (AssetDatabase.IsValidFolder(Generated))
                AssetDatabase.DeleteAsset(Generated);
            ContentKit.EnsureFolder(Generated);
            store = null;

            var kit = Materials();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Junction").transform;

            var main = BakeMain();
            var joker = BakeJoker(main, out float split, out float merge);
            FlattenAround(main, split);
            FlattenAround(main, merge);
            mainPath = main;
            jokerPath = joker;
            bool[] bridge = BridgeMask(main, out int[] below);
            float crossingDistance = main.Nearest(CrossingNear, 0f, 0f, out _, out _);
            Vector3 crossing = main.PositionAt(crossingDistance);

            var track = new GameObject("Track").AddComponent<RaceTrack>();
            track.transform.SetParent(root, false);
            track.displayName = "Junction";
            track.main = main;
            track.joker = joker;
            track.jokerSplit = split;
            track.jokerMerge = merge;
            track.repairFrom = joker.length * 0.3f;
            track.repairTo = joker.length * 0.58f;
            track.checkpoints = 8;
            track.crossingDistance = crossingDistance;
            track.dropZones = new[] { 150f, main.length * 0.35f, main.length * 0.6f, main.length * 0.85f };

            BuildTerrain(root, main, bridge, joker, crossing, kit);
            BuildRoad(root, "Road Main", main, kit, 0f, null);
            BuildRoad(root, "Road Joker", joker, kit, -0.04f, main);
            BuildBarriers(root, main, joker, crossing, kit);
            BuildBridge(root, main, bridge, below, kit);
            BuildFord(root, main, kit);
            track.train = BuildCrossing(root, main, crossingDistance, kit);
            var lamps = BuildStart(root, track, kit);
            BuildRepairZone(root, joker, track.repairFrom, track.repairTo, kit);
            BuildProps(root, crossing, kit);
            Lighting(kit);

            var race = new GameObject("Race").AddComponent<RaceManager>();
            race.assets = assets;
            race.track = track;
            race.startLamps = lamps;
            race.lampRed = kit.lampRed;
            race.lampGreen = kit.lampGreen;
            race.lampOff = kit.lampOff;

            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"JunctionBuilder: Junction built. Lap {main.length:0} m in {main.Count} samples, joker {joker.length:0} m " +
                      $"({split:0}..{merge:0}), crossing at {crossingDistance:0} m, bridge samples {System.Array.FindAll(bridge, b => b).Length}.");
        }

        static Mesh Keep(Mesh mesh)
        {
            if (store == null)
            {
                AssetDatabase.CreateAsset(mesh, MeshStorePath);
                store = mesh;
            }
            else
            {
                AssetDatabase.AddObjectToAsset(mesh, store);
            }

            return mesh;
        }

        // ---------------------------------------------------------------- centre lines

        static TrackPath BakeMain()
        {
            var points = new List<Vector3>();
            var widths = new List<float>();
            var banks = new List<float>();
            var surfaces = new List<RoadSurface>();
            int n = Loop.Length;
            for (int i = 0; i < n; i++)
            {
                Node a = Loop[(i + n - 1) % n], b = Loop[i], c = Loop[(i + 1) % n], d = Loop[(i + 2) % n];
                int steps = Mathf.Max(2, Mathf.RoundToInt(Vector3.Distance(b.Position, c.Position) / Spacing));
                for (int s = 0; s < steps; s++)
                {
                    float t = s / (float)steps;
                    Vector4 q = CatmullRom(a.Packed, b.Packed, c.Packed, d.Packed, t);
                    points.Add(q);
                    widths.Add(q.w);
                    banks.Add(Mathf.Lerp(b.Bank, c.Bank, Smooth(t)));
                    surfaces.Add(t < 0.5f ? b.Surface : c.Surface);
                }
            }

            int start = NearestIndex(points, StartNear);
            Rotate(points, start);
            Rotate(widths, start);
            Rotate(banks, start);
            Rotate(surfaces, start);
            // The tabletop jump on the back straight is gone (playtests of 2026-12-04: the car
            // flew off the map from it and bounced on landing). The straight is flat.

            var path = new TrackPath { closed = true };
            Fill(path, points, widths, banks, surfaces);
            path.line = RacingLine(path);
            var onLine = OnTheLine(path);
            path.cornerSpeeds = CornerSpeeds(onLine, null);
            path.maxSpeeds = Speeds(onLine, 0f, null);
            return path;
        }

        static TrackPath BakeJoker(TrackPath main, out float split, out float merge)
        {
            split = main.Nearest(JokerSplitNear, 0f, 0f, out _, out _);
            merge = main.Nearest(JokerMergeNear, 0f, 0f, out _, out _);
            var nodes = new List<Vector4>
            {
                Pack(main.PositionAt(split - 20f), JokerWidth),
                Pack(main.PositionAt(split), JokerWidth),
            };
            foreach (var p in JokerVia)
                nodes.Add(Pack(p, JokerWidth));
            nodes.Add(Pack(main.PositionAt(merge), JokerWidth));
            nodes.Add(Pack(main.PositionAt(merge + 20f), JokerWidth));

            var points = new List<Vector3>();
            for (int i = 1; i < nodes.Count - 2; i++)
            {
                int steps = Mathf.Max(2, Mathf.RoundToInt(Vector3.Distance(nodes[i], nodes[i + 1]) / Spacing));
                for (int s = 0; s < steps; s++)
                    points.Add(CatmullRom(nodes[i - 1], nodes[i], nodes[i + 1], nodes[i + 2], s / (float)steps));
            }

            points.Add(nodes[nodes.Count - 2]);
            var widths = new List<float>();
            var banks = new List<float>();
            var surfaces = new List<RoadSurface>();
            foreach (var _ in points)
            {
                widths.Add(JokerWidth);
                banks.Add(0f);
                surfaces.Add(G);
            }

            var path = new TrackPath { closed = false };
            Fill(path, points, widths, banks, surfaces);
            path.line = RacingLine(path);
            var onLine = OnTheLine(path);
            path.cornerSpeeds = CornerSpeeds(onLine, null);
            path.maxSpeeds = Speeds(onLine, main.MaxSpeedAt(merge), null);
            return path;
        }

        /// <summary>
        /// The flat joker meets the main road side-on, so a banked main road there would stand a
        /// lip over it. The bank fades out around both mouths.
        /// </summary>
        static void FlattenAround(TrackPath path, float at)
        {
            for (int i = 0; i < path.Count; i++)
            {
                float gap = Mathf.Abs(path.Delta(path.distances[i], at));
                path.banks[i] *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(14f, 42f, gap));
            }
        }

        static void Fill(TrackPath path, List<Vector3> points, List<float> widths, List<float> banks, List<RoadSurface> surfaces)
        {
            int n = points.Count;
            path.points = points.ToArray();
            path.widths = widths.ToArray();
            path.surfaces = new byte[n];
            for (int i = 0; i < n; i++)
                path.surfaces[i] = (byte)surfaces[i];

            path.distances = new float[n];
            for (int i = 1; i < n; i++)
                path.distances[i] = path.distances[i - 1] + Vector3.Distance(points[i - 1], points[i]);
            path.length = path.distances[n - 1] + (path.closed ? Vector3.Distance(points[n - 1], points[0]) : 0f);

            path.tangents = new Vector3[n];
            for (int i = 0; i < n; i++)
                path.tangents[i] = (points[Index(path, i + 1)] - points[Index(path, i - 1)]).normalized;

            path.banks = new float[n];
            for (int i = 0; i < n; i++)
            {
                float turn = Vector3.Cross(Flat(path.tangents[Index(path, i - 6)]), Flat(path.tangents[Index(path, i + 6)])).y;
                path.banks[i] = Mathf.Abs(banks[i]) * (turn >= 0f ? 1f : -1f);
            }

            SmoothBanks(path, 5, 3);
        }

        /// <summary>
        /// Box-filters the signed banks along the path. Where the turn changes direction the sign
        /// flips between two samples: before this, at 391-395 m the road twisted from -3 to +4
        /// degrees in four metres and its edge kicked cars into the air (playtest 2026-12-04).
        /// Three passes of a +-5 sample window spread such a flip over about 40 m.
        /// </summary>
        static void SmoothBanks(TrackPath path, int half, int passes)
        {
            int n = path.Count;
            var next = new float[n];
            for (int pass = 0; pass < passes; pass++)
            {
                for (int i = 0; i < n; i++)
                {
                    float sum = 0f;
                    int count = 0;
                    for (int k = -half; k <= half; k++)
                    {
                        int j = i + k;
                        if (!path.closed && (j < 0 || j >= n))
                            continue;
                        sum += path.banks[Index(path, j)];
                        count++;
                    }

                    next[i] = sum / count;
                }

                System.Array.Copy(next, path.banks, n);
            }
        }

        /// <summary>
        /// The racing line, in metres right of the centre at each sample: the line of least
        /// curvature that keeps <see cref="LineMargin"/> inside both edges, which takes a corner
        /// the way a driver does: wide on the way in, the inside at the apex, wide on the way out.
        /// Each sample moves to where it would sit on the smoothest curve through its neighbours
        /// two steps either side, first a long reach apart and then shorter ones down to the next
        /// sample. Until the 15:42 playtest of 2026-12-04 each sample was pulled to the midpoint
        /// of its neighbours, which makes the shortest line, not the roundest: it ran along the
        /// inside edge through the whole corner, tighter than the centre line (21 m against 30 m
        /// in T1), and the bots took every corner 15-20 km/h slower than the player. The bots
        /// drive this line and the speeds are baked on it. An open path, the joker, starts and
        /// ends on its centre, where it meets the main road.
        /// </summary>
        static float[] RacingLine(TrackPath path)
        {
            int n = path.Count;
            var offset = new float[n];
            var right = new Vector3[n];
            var roomLeft = new float[n];
            var roomRight = new float[n];
            for (int i = 0; i < n; i++)
            {
                right[i] = TrackPath.Right(path.tangents[i]);
                float room = Mathf.Max(0f, path.widths[i] * 0.5f - LineMargin);
                if (!path.closed)
                    room *= Mathf.Clamp01(Mathf.Min(i, n - 1 - i) / (float)LineEnds);
                // The main road's guarded stretches have blocks 1.2 m past the edge: keep clear.
                bool main = path.closed;
                roomLeft[i] = Mathf.Max(0f, room - (main && IsGuarded(path.distances[i], -1) ? WallMargin : 0f));
                roomRight[i] = Mathf.Max(0f, room - (main && IsGuarded(path.distances[i], 1) ? WallMargin : 0f));
            }

            Vector3 At(int i) => path.points[i] + right[i] * offset[i];
            foreach (int reach in new[] { 16, 8, 4, 2, 1 })
            {
                for (int pass = 0; pass < 300; pass++)
                {
                    for (int i = 0; i < n; i++)
                    {
                        // Where the second difference through i-2r .. i+2r is smallest with the
                        // others held: (-p[i-2r] + 4 p[i-r] + 4 p[i+r] - p[i+2r]) / 6.
                        Vector3 smooth = (-At(Index(path, i - 2 * reach)) + 4f * At(Index(path, i - reach))
                                          + 4f * At(Index(path, i + reach)) - At(Index(path, i + 2 * reach))) / 6f;
                        float pull = Vector3.Dot(smooth - At(i), right[i]);
                        offset[i] = Mathf.Clamp(offset[i] + pull * 0.5f, -roomLeft[i], roomRight[i]);
                    }
                }
            }

            return offset;
        }

        /// <summary>A copy of a path moved onto its racing line, to bake the speeds a driver carries there.</summary>
        static TrackPath OnTheLine(TrackPath path)
        {
            var points = new List<Vector3>(path.Count);
            var surfaces = new List<RoadSurface>(path.Count);
            for (int i = 0; i < path.Count; i++)
            {
                points.Add(path.points[i] + TrackPath.Right(path.tangents[i]) * path.line[i]);
                surfaces.Add((RoadSurface)path.surfaces[i]);
            }

            var copy = new TrackPath { closed = path.closed };
            Fill(copy, points, new List<float>(path.widths), new List<float>(path.banks), surfaces);
            return copy;
        }

        static float Grip(byte surface) => (RoadSurface)surface switch
        {
            RoadSurface.Gravel => 0.68f,
            RoadSurface.Water => 0.5f,
            _ => 0.92f,
        };

        /// <summary>
        /// The fastest sensible speed at each sample: what the corner radius allows on that
        /// surface, then lowered so a car can brake in time for whatever comes next.
        /// </summary>
        static float[] Speeds(TrackPath path, float endSpeed, System.Func<int, float> limit)
        {
            int n = path.Count;
            var v = CornerSpeeds(path, limit);

            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = n - 1; i >= 0; i--)
                {
                    float next, step;
                    if (i == n - 1)
                    {
                        if (!path.closed)
                        {
                            v[i] = Mathf.Min(v[i], endSpeed);
                            continue;
                        }

                        next = v[0];
                        step = path.length - path.distances[i];
                    }
                    else
                    {
                        next = v[i + 1];
                        step = path.distances[i + 1] - path.distances[i];
                    }

                    float brake = Grip(path.surfaces[i]) * Gravity * 0.7f;
                    v[i] = Mathf.Min(v[i], Mathf.Sqrt(next * next + 2f * brake * step));
                }
            }

            return v;
        }

        /// <summary>
        /// What the corner radius at each sample allows on its surface and bank, before any
        /// braking for what comes next. The bots add their own car's braking to it (playtest of
        /// 2026-12-04: braking zones baked for 0.64 g made them lift far too early on every
        /// straight). A berm leans into its turn and holds a car up: with BankShare, 10 degrees
        /// make a corner about 6 % faster. Until the 15:42 playtest the bank was left out, and the
        /// player pulled over 2 g on the berms where the bots planned for 1.
        /// </summary>
        /// <summary>
        /// The share of a berm's bank the bake counts on. With all of it the bots arrived faster
        /// than the player at the berms after the bridge and before the start, and went off
        /// there (16 respawns on Hard, 12 with half); the tyres lose grip per kilogram as the
        /// bank loads them.
        /// </summary>
        const float BankShare = 0.35f;

        static float[] CornerSpeeds(TrackPath path, System.Func<int, float> limit)
        {
            int n = path.Count;
            var v = new float[n];
            for (int i = 0; i < n; i++)
            {
                int a = Index(path, i - 5), b = Index(path, i + 5);
                float angle = Vector3.Angle(Flat(path.tangents[a]), Flat(path.tangents[b])) * Mathf.Deg2Rad;
                float span = Mathf.Abs(path.Delta(path.distances[a], path.distances[b]));
                float radius = angle > 1e-3f ? span / angle : 1e4f;
                float grip = Grip(path.surfaces[i]);
                float bank = path.banks.Length == n ? Mathf.Tan(Mathf.Abs(path.banks[i]) * Mathf.Deg2Rad) * BankShare : 0f;
                float lateral = (grip + bank) / Mathf.Max(0.3f, 1f - grip * bank);
                v[i] = Mathf.Min(58f, Mathf.Sqrt(lateral * Gravity * radius));
                if (limit != null)
                    v[i] = Mathf.Min(v[i], limit(i));
            }

            return v;
        }

        /// <summary>Upper-level samples that pass over another part of the lap, plus a little margin: the bridge.</summary>
        static bool[] BridgeMask(TrackPath main, out int[] below)
        {
            int n = main.Count;
            var over = new bool[n];
            for (int i = 0; i < n; i++)
            {
                int j = Below(main, i, 12f);
                over[i] = j >= 0;
            }

            var mask = new bool[n];
            below = new int[n];
            for (int i = 0; i < n; i++)
            {
                for (int k = -3; k <= 3 && !mask[i]; k++)
                    mask[i] = over[Index(main, i + k)];
                below[i] = mask[i] ? Below(main, i, 60f) : -1;
            }

            return mask;
        }

        static int Below(TrackPath main, int i, float margin)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int j = 0; j < main.Count; j++)
            {
                if (Mathf.Abs(main.Delta(main.distances[i], main.distances[j])) < 150f || main.points[i].y - main.points[j].y < 5f)
                    continue;
                float h = Horizontal(main.points[i], main.points[j]);
                if (h < main.widths[j] * 0.5f + margin && h < bestDistance)
                {
                    bestDistance = h;
                    best = j;
                }
            }

            return best;
        }

        // ---------------------------------------------------------------- terrain

        static void BuildTerrain(Transform root, TrackPath main, bool[] bridge, TrackPath joker, Vector3 crossing, Kit kit)
        {
            const int res = HeightResolution;
            const float reachLimit = 64f;
            float cell = TerrainSize / (res - 1);

            // Natural ground: a smoothed copy of the nearby road heights, some noise, hills at the rim.
            var anchors = new List<Vector3>();
            for (int i = 0; i < main.Count; i += 8)
                if (!bridge[i]) anchors.Add(main.points[i]);
            for (int i = 0; i < joker.Count; i += 8)
                anchors.Add(joker.points[i]);
            for (float x = RailWest - 40f; x < ShedEast; x += 20f)
                anchors.Add(new Vector3(x, crossing.y, crossing.z));

            var natural = new float[res, res];
            var reach = new float[res, res];
            var bed = new float[res, res];
            const float sigma = 55f;
            for (int iz = 0; iz < res; iz++)
            {
                for (int ix = 0; ix < res; ix++)
                {
                    float x = TerrainOrigin.x + ix * cell, z = TerrainOrigin.y + iz * cell;
                    float nearest = float.MaxValue;
                    foreach (var a in anchors)
                        nearest = Mathf.Min(nearest, (a.x - x) * (a.x - x) + (a.z - z) * (a.z - z));
                    float sum = 0f, weight = 0f;
                    foreach (var a in anchors)
                    {
                        float d2 = (a.x - x) * (a.x - x) + (a.z - z) * (a.z - z);
                        float w = Mathf.Exp(-(d2 - nearest) / (2f * sigma * sigma));
                        sum += a.y * w;
                        weight += w;
                    }

                    float h = sum / weight
                              + (Mathf.PerlinNoise(x * 0.011f + 13f, z * 0.011f + 7f) - 0.5f) * 5f
                              + (Mathf.PerlinNoise(x * 0.045f + 3f, z * 0.045f + 91f) - 0.5f) * 1.2f;
                    float rim = Vector2.Distance(new Vector2(x, z), TerrainOrigin + Vector2.one * TerrainSize * 0.5f);
                    h += Smooth(Mathf.InverseLerp(250f, 390f, rim)) * (14f + Mathf.PerlinNoise(x * 0.02f, z * 0.02f) * 18f);
                    natural[iz, ix] = h;
                    reach[iz, ix] = float.MaxValue;
                }
            }

            // Roads press their bed into it; the nearest road wins.
            void Segment(Vector3 a, Vector3 b, float halfA, float halfB, float bankA, float bankB)
            {
                float coreA = halfA + 1.2f, coreB = halfB + 1.2f;
                float grow = Mathf.Max(coreA, coreB) + reachLimit;
                int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - grow - TerrainOrigin.x) / cell));
                int x1 = Mathf.Min(res - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + grow - TerrainOrigin.x) / cell));
                int z0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.z, b.z) - grow - TerrainOrigin.y) / cell));
                int z1 = Mathf.Min(res - 1, Mathf.CeilToInt((Mathf.Max(a.z, b.z) + grow - TerrainOrigin.y) / cell));
                var a2 = new Vector2(a.x, a.z);
                var ab = new Vector2(b.x - a.x, b.z - a.z);
                float len2 = Mathf.Max(1e-6f, ab.sqrMagnitude);
                var right = new Vector2(ab.y, -ab.x).normalized;
                for (int iz = z0; iz <= z1; iz++)
                {
                    for (int ix = x0; ix <= x1; ix++)
                    {
                        var p = new Vector2(TerrainOrigin.x + ix * cell, TerrainOrigin.y + iz * cell);
                        float t = Mathf.Clamp01(Vector2.Dot(p - a2, ab) / len2);
                        Vector2 q = a2 + ab * t;
                        float d = Vector2.Distance(p, q) - Mathf.Lerp(coreA, coreB, t);
                        if (d >= reach[iz, ix])
                            continue;
                        float half = Mathf.Lerp(halfA, halfB, t);
                        float across = Vector2.Dot(p - q, right);
                        float lateral = Mathf.Clamp(across, -half, half);
                        float bank = Mathf.Lerp(bankA, bankB, t) * Mathf.Deg2Rad;
                        reach[iz, ix] = d;
                        // Under the road the ground keeps clear of the road mesh; beside it, it
                        // meets the edge (6 cm down, under the road's shoulder) so a wheel that
                        // leaves the road rolls onto the ground instead of dropping into a gutter.
                        float sink = Mathf.Abs(across) > half ? 0.06f : 0.22f;
                        bed[iz, ix] = Mathf.Lerp(a.y, b.y, t) - sink - Mathf.Sin(bank) * lateral;
                    }
                }
            }

            void Road(TrackPath path, bool[] skip)
            {
                int segments = path.closed ? path.Count : path.Count - 1;
                for (int i = 0; i < segments; i++)
                {
                    int j = (i + 1) % path.Count;
                    if (skip != null && (skip[i] || skip[j]))
                        continue;
                    Segment(path.points[i], path.points[j], path.widths[i] * 0.5f, path.widths[j] * 0.5f, path.banks[i], path.banks[j]);
                }
            }

            Road(main, bridge);
            Road(joker, null);
            Segment(new Vector3(RailWest - 80f, crossing.y - 0.15f, crossing.z), new Vector3(ShedEast + 10f, crossing.y - 0.15f, crossing.z), 2.5f, 2.5f, 0f, 0f);

            ground = new float[res, res];
            var heights = new float[res, res];
            for (int iz = 0; iz < res; iz++)
            {
                for (int ix = 0; ix < res; ix++)
                {
                    float h = natural[iz, ix];
                    float r = reach[iz, ix];
                    if (r < reachLimit)
                    {
                        float b = bed[iz, ix];
                        float falloff = Mathf.Clamp(6f + Mathf.Abs(h - b) * 1.7f, 6f, reachLimit);
                        h = r <= 0f ? b : Mathf.Lerp(b, h, Smooth(Mathf.Clamp01(r / falloff)));
                    }

                    ground[iz, ix] = h;
                    heights[iz, ix] = Mathf.Clamp01((h - TerrainFloor) / TerrainHeight);
                }
            }

            var data = new TerrainData
            {
                heightmapResolution = res,
                alphamapResolution = AlphaResolution,
                baseMapResolution = 512,
            };
            data.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);
            data.SetHeights(0, 0, heights);
            data.terrainLayers = kit.layers;

            const int ar = AlphaResolution;
            var alpha = new float[ar, ar, 3];
            for (int az = 0; az < ar; az++)
            {
                for (int ax = 0; ax < ar; ax++)
                {
                    float u = ax / (float)(ar - 1), v = az / (float)(ar - 1);
                    int hx = Mathf.RoundToInt(u * (res - 1)), hz = Mathf.RoundToInt(v * (res - 1));
                    float steep = data.GetSteepness(u, v);
                    float dirt = Mathf.Clamp01(1f - (reach[hz, hx] - 2f) / 9f);
                    dirt = Mathf.Max(dirt, Mathf.Clamp01((Mathf.PerlinNoise(u * 38f, v * 38f) - 0.6f) * 4f));
                    float rock = Mathf.Clamp01((steep - 27f) / 9f);
                    float grass = (1f - dirt) * (1f - rock);
                    dirt *= 1f - rock;
                    float total = grass + dirt + rock + 1e-5f;
                    alpha[az, ax, 0] = grass / total;
                    alpha[az, ax, 1] = dirt / total;
                    alpha[az, ax, 2] = rock / total;
                }
            }

            data.SetAlphamaps(0, 0, alpha);
            AssetDatabase.CreateAsset(data, Generated + "/Terrain.asset");

            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Terrain";
            go.transform.SetParent(root, false);
            go.transform.position = new Vector3(TerrainOrigin.x, TerrainFloor, TerrainOrigin.y);
            var terrain = go.GetComponent<Terrain>();
            if (kit.terrain != null)
                terrain.materialTemplate = kit.terrain;
            terrain.heightmapPixelError = 4f;
            terrain.basemapDistance = 400f;
            terrain.drawTreesAndFoliage = false;
            go.AddComponent<SurfaceTag>().surface = kit.dirt;
        }

        /// <summary>The terrain's render queue: after every other opaque, before the sky.</summary>
        public const int TerrainQueue = (int)RenderQueue.GeometryLast;

        /// <summary>Terrain height at a world position.</summary>
        static float Ground(float x, float z)
        {
            int res = HeightResolution;
            float cell = TerrainSize / (res - 1);
            float fx = Mathf.Clamp((x - TerrainOrigin.x) / cell, 0f, res - 1.001f);
            float fz = Mathf.Clamp((z - TerrainOrigin.y) / cell, 0f, res - 1.001f);
            int ix = (int)fx, iz = (int)fz;
            float tx = fx - ix, tz = fz - iz;
            return Mathf.Lerp(Mathf.Lerp(ground[iz, ix], ground[iz, ix + 1], tx), Mathf.Lerp(ground[iz + 1, ix], ground[iz + 1, ix + 1], tx), tz);
        }

        static Vector3 OnGround(float x, float z) => new(x, Ground(x, z), z);

        /// <summary>True when nothing of either road is within a radius, horizontally.</summary>
        static bool Clear(Vector3 position, float radius)
        {
            foreach (var path in new[] { mainPath, jokerPath })
                for (int i = 0; i < path.Count; i++)
                    if (Horizontal(position, path.points[i]) < path.widths[i] * 0.5f + radius)
                        return false;
            return true;
        }

        // ---------------------------------------------------------------- roads

        static void Edges(TrackPath path, int i, float lift, out Vector3 left, out Vector3 right)
        {
            Vector3 centre = path.points[i] + Vector3.up * lift;
            Vector3 r = TrackPath.Right(path.tangents[i]);
            float bank = path.banks[i] * Mathf.Deg2Rad;
            Vector3 across = r * Mathf.Cos(bank) - Vector3.up * Mathf.Sin(bank);
            float half = path.widths[i] * 0.5f;
            left = centre - across * half;
            right = centre + across * half;
        }

        /// <summary>
        /// A road as runs of one surface each. `under` is a road this one must not show through:
        /// where the joker lies inside the main road at its mouths, its drawn surface sinks out
        /// of sight (it used to poke through the asphalt as specks of gravel).
        /// </summary>
        static void BuildRoad(Transform root, string name, TrackPath path, Kit kit, float lift, TrackPath under)
        {
            var parent = new GameObject(name).transform;
            parent.SetParent(root, false);
            int segments = path.closed ? path.Count : path.Count - 1;
            int from = 0;
            while (from < segments)
            {
                byte surface = path.surfaces[from];
                int to = from;
                while (to < segments && path.surfaces[to] == surface)
                    to++;
                RoadRun(parent, path, from, to, (RoadSurface)surface, kit, lift, under);
                from = to;
            }
        }

        const float Shoulder = 1.6f; // collider beyond each edge, sloping down to the ground beside it
        const float ShoulderDrop = 0.06f;

        static void RoadRun(Transform parent, TrackPath path, int from, int to, RoadSurface surface, Kit kit, float lift, TrackPath under)
        {
            var render = new MeshBuilder();
            var collider = new MeshBuilder();
            int[] prev = null, prevCollider = null;
            for (int k = from; k <= to; k++)
            {
                int i = k % path.Count;
                float d = k == path.Count ? path.length : path.distances[i];
                Edges(path, i, lift, out var left, out var right);
                Vector3 r = TrackPath.Right(path.tangents[i]);
                // Level across, not along the bank: the ground beside a berm is level with its edge.
                Vector3 flat = Flat(r).normalized;
                float v = d / 12f;
                var drop = Vector3.down * SkirtDepth;
                Vector3 drawnLeft = left + Sunk(left, under), drawnRight = right + Sunk(right, under);
                int[] now =
                {
                    render.Add(drawnLeft, new Vector2(0f, v)), render.Add(drawnRight, new Vector2(1f, v)),
                    render.Add(drawnLeft, new Vector2(v, 0f)), render.Add(drawnLeft + drop - r * 0.6f, new Vector2(v, 0.25f)),
                    render.Add(drawnRight, new Vector2(v, 0f)), render.Add(drawnRight + drop + r * 0.6f, new Vector2(v, 0.25f)),
                };
                // The collider runs on past both edges as a shoulder down to the ground, so
                // leaving the road is a roll onto the verge, not a drop off a step.
                var shoulder = Vector3.down * ShoulderDrop;
                int[] nowCollider =
                {
                    collider.Add(left, Vector2.zero), collider.Add(right, Vector2.zero),
                    collider.Add(left - flat * Shoulder + shoulder, Vector2.zero), collider.Add(right + flat * Shoulder + shoulder, Vector2.zero),
                };
                if (prev != null)
                {
                    render.Quad(prev[0], now[0], prev[1], now[1], Vector3.up);
                    render.Quad(prev[2], now[2], prev[3], now[3], -r);
                    render.Quad(prev[4], now[4], prev[5], now[5], r);
                    collider.Quad(prevCollider[0], nowCollider[0], prevCollider[1], nowCollider[1], Vector3.up);
                    collider.Quad(prevCollider[2], nowCollider[2], prevCollider[0], nowCollider[0], Vector3.up);
                    collider.Quad(prevCollider[1], nowCollider[1], prevCollider[3], nowCollider[3], Vector3.up);
                }

                prev = now;
                prevCollider = nowCollider;
            }

            var go = new GameObject($"{surface} {from}");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = render.Build($"{parent.name} {surface} {from}");
            go.AddComponent<MeshRenderer>().sharedMaterial = kit.road[surface];
            go.AddComponent<MeshCollider>().sharedMesh = collider.Build($"{parent.name} {surface} {from} collider");
            go.AddComponent<SurfaceTag>().surface = kit.grip[surface];
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        /// <summary>How far down to draw a point of a road so it stays out of sight under `under`: 0.3 m inside its footprint, else nothing.</summary>
        static Vector3 Sunk(Vector3 point, TrackPath under)
        {
            if (under == null)
                return Vector3.zero;
            float at = under.Nearest(point, 0f, 0f, out float lateral, out _);
            bool inside = Mathf.Abs(lateral) < under.WidthAt(at) * 0.5f + 0.3f && Mathf.Abs(point.y - under.PositionAt(at).y) < 1.5f;
            return inside ? Vector3.down * 0.3f : Vector3.zero;
        }

        // ---------------------------------------------------------------- barriers

        static void BuildBarriers(Transform root, TrackPath main, TrackPath joker, Vector3 crossing, Kit kit)
        {
            pieces.Clear();
            kenneyMaterials.Clear();
            var parent = new GameObject("Barriers").transform;
            parent.SetParent(root, false);
            bool[] bridge = BridgeMask(main, out _);
            // The bridge keeps its railing, and the stretches in Guarded keep red and white
            // blocks. Blocks along every edge went in the playtests of 2026-12-04 morning: a wheel
            // dropped into the strip between the road and the blocks and the car snagged on them.
            // That strip is now flush (the terrain bed and the road's collider shoulder reach
            // past the blocks' feet), so the 15:42 playtest asked for some of them back where
            // the open ground let a car cut the chicane or fly off the corner after the ford.
            Walls(parent, "Main", main, joker, crossing, bridge, kit);
        }

        /// <summary>Stretches of the main road with blocks along an edge: from, to (metres along the lap) and side (-1 left, +1 right, 0 both).</summary>
        static readonly (float from, float to, int side)[] Guarded =
        {
            (985f, 1075f, 0), // the chicane: the 15:42 playtest drove straight across its open ground
            (760f, 835f, -1), // the outside of the corner after the ford, where the 15:42 playtest flew off
        };

        static bool IsGuarded(float distance, int side)
        {
            foreach (var g in Guarded)
                if (distance >= g.from && distance <= g.to && (g.side == 0 || g.side == side))
                    return true;
            return false;
        }

        /// <summary>
        /// A railing on a ledge along each edge of the bridge deck (the samples flagged in
        /// `bridge`), and blocks along the Guarded stretches, broken where they would cut into
        /// the other road, into the same road further along, or across the rails.
        /// </summary>
        static void Walls(Transform parent, string name, TrackPath path, TrackPath other, Vector3 crossing, bool[] bridge, Kit kit)
        {
            int n = path.Count;
            for (int side = -1; side <= 1; side += 2)
            {
                var feet = new Vector3[n];
                var outward = new Vector3[n];
                var keep = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    Edges(path, i, 0f, out var left, out var right);
                    outward[i] = TrackPath.Right(path.tangents[i]) * side;
                    feet[i] = (side > 0 ? right : left) + outward[i] * BarrierGap;
                    keep[i] = (bridge != null && bridge[i] || IsGuarded(path.distances[i], side)) && !Blocked(feet[i], path, i, other, crossing);
                }

                int start = 0;
                if (path.closed)
                {
                    start = System.Array.IndexOf(keep, false);
                    if (start < 0)
                        start = 0;
                }

                var run = new List<int>();
                int limit = path.closed ? n + 1 : n;
                for (int k = 0; k < limit; k++)
                {
                    int i = (start + k) % n;
                    bool ok = keep[i] && !(path.closed && k == n && !keep[start]);
                    if (ok)
                        run.Add(i);
                    if ((!ok || k == limit - 1) && run.Count > 0)
                    {
                        if (run.Count >= 3)
                            Wall(parent, $"{name} {(side > 0 ? "R" : "L")} {run[0]}", path, run, feet, outward, bridge, kit);
                        run.Clear();
                    }
                }
            }
        }

        static bool Blocked(Vector3 foot, TrackPath path, int i, TrackPath other, Vector3 crossing)
        {
            if (Mathf.Abs(foot.z - crossing.z) < 6.5f && foot.x > RailWest - 10f && foot.x < ShedEast && Mathf.Abs(foot.y - crossing.y) < 4f)
                return true;
            float self = path.distances[i];
            for (int j = 0; j < path.Count; j++)
            {
                if (Mathf.Abs(path.Delta(self, path.distances[j])) < 60f)
                    continue;
                if (Mathf.Abs(foot.y - path.points[j].y) < 3.5f && Horizontal(foot, path.points[j]) < path.widths[j] * 0.5f + 2.5f)
                    return true;
            }

            for (int j = 0; j < other.Count; j++)
                if (Mathf.Abs(foot.y - other.points[j].y) < 3.5f && Horizontal(foot, other.points[j]) < other.widths[j] * 0.5f + 2.5f)
                    return true;
            return false;
        }

        static void Wall(Transform parent, string name, TrackPath path, List<int> run, Vector3[] feet, Vector3[] outward, bool[] bridge, Kit kit)
        {
            // The collider stands well above the visible wall so a car can never ride up onto it.
            // It has no renderer: what shows is the Kenney blocks (or railing) laid along it.
            var solid = WallMesh(run, feet, outward, BarrierColliderHeight);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshCollider>().sharedMesh = solid.Build("Barrier " + name + " collider");
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            if (Blocks(go.transform, name, run, feet, outward, bridge, kit))
                return;

            // Without the Kenney models, the striped wall of before.
            go.AddComponent<MeshFilter>().sharedMesh = WallMesh(run, feet, outward, BarrierHeight).Build("Barrier " + name);
            go.AddComponent<MeshRenderer>().sharedMaterial = kit.barrier;
        }

        const float BlockHeight = 1.15f; // Kenney's concrete block, about 0.9 m of it above the road edge
        const float BlockDepth = 1.1f; // its depth at that height (the model is 1.23 deep for 1.31 tall)
        const float BlockInset = 0.05f; // its toe pokes this far in front of the collider
        const float RailHeight = 1.2f; // the bridge railing
        const float SectionLength = 120f; // wall merged into one mesh per material per this much

        /// <summary>
        /// Kenney pieces along one run of wall: concrete blocks alternating red and white, or a
        /// railing on a concrete ledge where the run crosses the bridge. Each piece keeps its
        /// model's length (stretched a little so a whole number fills the stretch) and lies on a
        /// chord of the foot line, so the row bends with the road, climbs with it and stays
        /// upright. Merged per section and material: a couple of draw calls per 120 m. False when
        /// the models are missing.
        /// </summary>
        static bool Blocks(Transform parent, string name, List<int> run, Vector3[] feet, Vector3[] outward, bool[] bridge, Kit kit)
        {
            Piece red = Model("barrierRed", true), white = Model("barrierWhite", true);
            if (red == null || white == null)
                return false;
            Piece rail = Model("rail", true);

            int m = run.Count;
            var along = new float[m];
            for (int k = 1; k < m; k++)
                along[k] = along[k - 1] + Vector3.Distance(feet[run[k - 1]], feet[run[k]]);

            int cursor = 0;
            Vector3 FootAt(float s)
            {
                while (cursor < m - 2 && along[cursor + 1] < s)
                    cursor++;
                float span = along[cursor + 1] - along[cursor];
                float t = span > 1e-4f ? Mathf.Clamp01((s - along[cursor]) / span) : 0f;
                return Vector3.Lerp(feet[run[cursor]], feet[run[cursor + 1]], t);
            }

            bool Deck(int k) => bridge != null && bridge[run[k]];
            var batch = new Batch();
            int section = 0, block = 0;
            float filled = 0f;
            for (int from = 0; from < m - 1;)
            {
                bool deck = Deck(from);
                int to = from + 1;
                while (to < m - 1 && Deck(to) == deck)
                    to++;
                if (deck)
                    Ledge(parent, $"{name} Ledge {from}", run, from, to, feet, outward, rail, kit);

                bool railing = deck && rail != null;
                float height = railing ? RailHeight : BlockHeight;
                float length = (railing ? rail : red).Size.x * height / (railing ? rail : red).Size.y;
                float span = along[to] - along[from];
                int count = Mathf.Max(1, Mathf.RoundToInt(span / length));
                Vector3 a = FootAt(along[from]);
                for (int c = 1; c <= count; c++)
                {
                    Vector3 b = FootAt(along[from] + span * c / count);
                    Vector3 o = TrackPath.Right(Flat(b - a));
                    if (Vector3.Dot(o, outward[run[cursor]]) < 0f)
                        o = -o;
                    Piece piece = railing ? rail : block++ % 2 == 0 ? red : white;
                    float depth = piece.Size.z * height / piece.Size.y;
                    batch.Add(piece, Lay(piece, Sink(a, o, depth, deck), Sink(b, o, depth, deck), o, height, railing ? 0f : BlockInset));
                    filled += Vector3.Distance(a, b);
                    if (filled >= SectionLength)
                    {
                        batch.Flush(parent, $"{name} {section++}");
                        filled = 0f;
                    }

                    a = b;
                }

                from = to;
            }

            batch.Flush(parent, $"{name} {section}");
            return true;
        }

        /// <summary>Where a piece's base goes at a point of the foot line: on the deck, or sunk so no edge of it floats over the ground.</summary>
        static Vector3 Sink(Vector3 foot, Vector3 outward, float depth, bool deck)
        {
            if (deck)
                return foot;
            Vector3 back = foot + outward * depth;
            float low = Mathf.Min(Ground(foot.x, foot.z), Ground(back.x, back.z)) - 0.05f;
            foot.y = Mathf.Clamp(low, foot.y - 0.6f, foot.y - 0.2f);
            return foot;
        }

        /// <summary>
        /// Stands a lengthwise piece on the chord a→b: its length spans a to b (pitching with
        /// the slope, its uprights staying vertical), its road side on the chord pulled `inset`
        /// toward the road, its depth running outward, scaled to `height` whatever the import
        /// scale. Never mirrored, so faces keep their winding.
        /// </summary>
        static Matrix4x4 Lay(Piece piece, Vector3 a, Vector3 b, Vector3 outward, float height, float inset)
        {
            Bounds box = piece.bounds;
            float s = height / box.size.y;
            Vector3 across = Vector3.Cross(Flat(b - a), Vector3.up);
            bool outwardIsPlusZ = Vector3.Dot(across, outward) > 0f;
            Vector3 x = (b - a) / box.size.x, y = Vector3.up * s, z = across * s;
            var pivot = new Vector3(box.min.x, box.min.y, outwardIsPlusZ ? box.min.z : box.max.z);
            Vector3 origin = a - outward * inset - (x * pivot.x + y * pivot.y + z * pivot.z);
            return new Matrix4x4(x, y, z, new Vector4(origin.x, origin.y, origin.z, 1f));
        }

        /// <summary>
        /// On the bridge the wall's foot is in the air beside the deck: a concrete ledge fills the
        /// gap from the road edge to just behind the railing. Visual only; driving is unchanged.
        /// </summary>
        static void Ledge(Transform parent, string name, List<int> run, int from, int to, Vector3[] feet, Vector3[] outward, Piece rail, Kit kit)
        {
            float back = (rail != null ? rail.Size.z * RailHeight / rail.Size.y : BlockDepth) + 0.3f;
            var drop = Vector3.down * 0.7f;
            var mesh = new MeshBuilder();
            void Ends(int k, out Vector3 inner, out Vector3 outer)
            {
                Vector3 f = feet[run[k]], o = outward[run[k]];
                inner = f - o * BarrierGap;
                outer = f + o * back;
            }

            int[] prev = null;
            float v = 0f;
            for (int k = from; k <= to; k++)
            {
                Ends(k, out var inner, out var outer);
                if (k > from)
                    v += Vector3.Distance(feet[run[k - 1]], feet[run[k]]) / 4f;
                int[] now =
                {
                    mesh.Add(inner, new Vector2(0f, v)), mesh.Add(outer, new Vector2(0.4f, v)),
                    mesh.Add(outer, new Vector2(0f, v)), mesh.Add(outer + drop, new Vector2(0.2f, v)),
                    mesh.Add(inner + drop, new Vector2(0f, v)), mesh.Add(outer + drop, new Vector2(0.4f, v)),
                };
                if (prev != null)
                {
                    mesh.Quad(prev[0], now[0], prev[1], now[1], Vector3.up);
                    mesh.Quad(prev[2], now[2], prev[3], now[3], outward[run[k]]);
                    mesh.Quad(prev[4], now[4], prev[5], now[5], Vector3.down);
                }

                prev = now;
            }

            Vector3 travel = Flat(feet[run[to]] - feet[run[from]]);
            foreach (var (k, sign) in new[] { (from, -1f), (to, 1f) })
            {
                Ends(k, out var inner, out var outer);
                mesh.Quad(mesh.Add(inner, Vector2.zero), mesh.Add(inner + drop, new Vector2(0f, 0.2f)),
                    mesh.Add(outer, new Vector2(0.4f, 0f)), mesh.Add(outer + drop, new Vector2(0.4f, 0.2f)), travel * sign);
            }

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh.Build("Barrier " + name);
            go.AddComponent<MeshRenderer>().sharedMaterial = kit.concrete;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        static MeshBuilder WallMesh(List<int> run, Vector3[] feet, Vector3[] outward, float height)
        {
            var mesh = new MeshBuilder();
            int[] prev = null;
            float travelled = 0f;
            for (int k = 0; k < run.Count; k++)
            {
                int i = run[k];
                if (k > 0)
                    travelled += Vector3.Distance(feet[run[k - 1]], feet[i]);
                float u = travelled / 4f;
                Vector3 f = feet[i], o = outward[i];
                Vector3 innerBottom = f + Vector3.down * 0.5f, innerTop = f + Vector3.up * height;
                Vector3 outerTop = innerTop + o * 0.5f, outerBottom = innerBottom + o * 0.5f;
                int[] now =
                {
                    mesh.Add(innerBottom, new Vector2(u, 0f)), mesh.Add(innerTop, new Vector2(u, 1f)),
                    mesh.Add(innerTop, new Vector2(u, 0.9f)), mesh.Add(outerTop, new Vector2(u, 1f)),
                    mesh.Add(outerTop, new Vector2(u, 1f)), mesh.Add(outerBottom, new Vector2(u, 0f)),
                };
                if (prev != null)
                {
                    mesh.Quad(prev[0], now[0], prev[1], now[1], -o);
                    mesh.Quad(prev[2], now[2], prev[3], now[3], Vector3.up);
                    mesh.Quad(prev[5], now[5], prev[4], now[4], o);
                }

                prev = now;
            }

            return mesh;
        }

        // ---------------------------------------------------------------- Kenney Racing Kit

        const string KenneyRoot = "Assets/ThirdParty/Kenney/RacingKit";

        /// <summary>
        /// A Kenney model ready to stamp: its mesh, one of our URP materials per submesh (matched
        /// by the source material's name) and its bounds as measured, in whatever units the
        /// importer produced. Lengthwise pieces are turned so their long side runs along x.
        /// </summary>
        sealed class Piece
        {
            public Mesh mesh;
            public Material[] materials;
            public string[] sources;
            public Matrix4x4 turn = Matrix4x4.identity;
            public Bounds bounds;

            public Vector3 Size => bounds.size;

            /// <summary>A copy that draws one source material with another.</summary>
            public Piece With(string source, Material material)
            {
                var copy = (Piece)MemberwiseClone();
                copy.materials = (Material[])materials.Clone();
                for (int s = 0; s < sources.Length; s++)
                    if (sources[s] == source)
                        copy.materials[s] = material;
                return copy;
            }
        }

        /// <summary>
        /// Stamped pieces gathered per material, then merged into one static mesh each, without
        /// colliders: a section of wall or a group of props draws in a few calls.
        /// </summary>
        sealed class Batch
        {
            readonly Dictionary<Material, List<CombineInstance>> parts = new();

            public void Add(Piece piece, Matrix4x4 matrix)
            {
                matrix *= piece.turn;
                for (int s = 0; s < piece.mesh.subMeshCount; s++)
                {
                    if (!parts.TryGetValue(piece.materials[s], out var list))
                        parts[piece.materials[s]] = list = new List<CombineInstance>();
                    list.Add(new CombineInstance { mesh = piece.mesh, subMeshIndex = s, transform = matrix });
                }
            }

            public void Flush(Transform parent, string name)
            {
                foreach (var pair in parts)
                {
                    int vertices = 0;
                    foreach (var part in pair.Value)
                        vertices += part.mesh.vertexCount;
                    var mesh = new Mesh { name = $"{name} {pair.Key.name}" };
                    if (vertices > 65000)
                        mesh.indexFormat = IndexFormat.UInt32;
                    mesh.CombineMeshes(pair.Value.ToArray(), true, true);
                    mesh.RecalculateBounds();
                    var go = new GameObject(mesh.name);
                    go.transform.SetParent(parent, true); // the matrices are in world space
                    go.AddComponent<MeshFilter>().sharedMesh = Keep(mesh);
                    go.AddComponent<MeshRenderer>().sharedMaterial = pair.Key;
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                }

                parts.Clear();
            }
        }

        static readonly Dictionary<string, Piece> pieces = new();
        static readonly Dictionary<string, Material> kenneyMaterials = new();

        /// <summary>
        /// A Kenney Racing Kit model by file name, or null (with a warning) when it is not in the
        /// project. Its importer is set once to keep the mesh readable and to embed the model's
        /// materials, whose names say which of ours each submesh gets.
        /// </summary>
        static Piece Model(string name, bool lengthwise = false)
        {
            string key = lengthwise ? name + " lengthwise" : name;
            if (pieces.TryGetValue(key, out var known))
                return known;

            string path = $"{KenneyRoot}/{name}.fbx";
            if (AssetImporter.GetAtPath(path) is ModelImporter importer &&
                (!importer.isReadable || importer.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription ||
                 importer.materialLocation != ModelImporterMaterialLocation.InPrefab))
            {
                importer.isReadable = true;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
                importer.SaveAndReimport();
            }

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var filter = model != null ? model.GetComponentInChildren<MeshFilter>(true) : null;
            Piece piece = null;
            if (filter == null || filter.sharedMesh == null)
            {
                Debug.LogWarning($"JunctionBuilder: {path} is missing or has no mesh; its pieces are left out.");
            }
            else
            {
                var mesh = filter.sharedMesh;
                var source = filter.TryGetComponent(out MeshRenderer renderer) ? renderer.sharedMaterials : new Material[0];
                piece = new Piece { mesh = mesh, materials = new Material[mesh.subMeshCount], sources = new string[mesh.subMeshCount] };
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    piece.sources[s] = s < source.Length && source[s] != null ? source[s].name : "_defaultMat";
                    piece.materials[s] = KenneyMaterial(piece.sources[s]);
                }

                Bounds box = mesh.bounds;
                if (lengthwise && box.size.z > box.size.x)
                {
                    piece.turn = Matrix4x4.Rotate(Quaternion.Euler(0f, 90f, 0f));
                    box = new Bounds(piece.turn.MultiplyPoint3x4(box.center), new Vector3(box.size.z, box.size.y, box.size.x));
                }

                piece.bounds = box;
            }

            pieces[key] = piece;
            return piece;
        }

        /// <summary>
        /// Our URP Lit stand-in for one of Kenney's materials, kept in Art/Race/Kenney: the colour
        /// of the kit's own .mat (whose built-in Standard shader draws pink under URP) and its
        /// texture when it has one.
        /// </summary>
        static Material KenneyMaterial(string source)
        {
            if (kenneyMaterials.TryGetValue(source, out var known) && known != null)
                return known;
            ContentKit.EnsureFolder(ContentKit.ArtRoot + "/Kenney");
            string clean = string.Join("_", source.Split(System.IO.Path.GetInvalidFileNameChars()));
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{KenneyRoot}/Textures/{source}.png");
            var material = ContentKit.Lit("Kenney/Kenney_" + clean, KenneyColor(source), texture, Vector2.one, source == "glass" ? 0.85f : 0.2f);
            kenneyMaterials[source] = material;
            return material;
        }

        /// <summary>The _Color of Kenney's .mat of that name, read from its YAML; light grey when there is none.</summary>
        static Color KenneyColor(string source)
        {
            string path = $"{KenneyRoot}/Materials/{source}.mat";
            if (System.IO.File.Exists(path))
            {
                var match = System.Text.RegularExpressions.Regex.Match(System.IO.File.ReadAllText(path),
                    @"_Color: \{r: ([-+.\deE]+), g: ([-+.\deE]+), b: ([-+.\deE]+)");
                if (match.Success)
                {
                    float Channel(int group) => float.Parse(match.Groups[group].Value, System.Globalization.CultureInfo.InvariantCulture);
                    return new Color(Channel(1), Channel(2), Channel(3));
                }
            }

            return new Color(0.8f, 0.8f, 0.8f);
        }

        /// <summary>Stamps a piece standing on `foot`: the middle of its base, or of its front (−z) edge with `front`.</summary>
        static void Stamp(Batch batch, Piece piece, Vector3 foot, Quaternion rotation, float scale, bool front = false)
        {
            Bounds box = piece.bounds;
            var pivot = new Vector3(box.center.x, box.min.y, front ? box.min.z : box.center.z);
            batch.Add(piece, Matrix4x4.TRS(foot, rotation, Vector3.one * scale) * Matrix4x4.Translate(-pivot));
        }

        // ---------------------------------------------------------------- bridge and ford

        static void BuildBridge(Transform root, TrackPath main, bool[] bridge, int[] below, Kit kit)
        {
            var parent = new GameObject("Bridge").transform;
            parent.SetParent(root, false);
            int n = main.Count;
            for (int first = 0; first < n; first++)
            {
                if (!bridge[first] || bridge[Index(main, first - 1)])
                    continue;
                int last = first;
                while (bridge[Index(main, last + 1)] && last - first < n)
                    last++;

                float low = float.MaxValue;
                for (int k = first; k <= last; k++)
                    if (below[Index(main, k)] >= 0)
                        low = Mathf.Min(low, main.points[below[Index(main, k)]].y);
                if (low == float.MaxValue)
                    continue;

                foreach (var (end, back) in new[] { (Index(main, first), -1f), (Index(main, last), 1f) })
                {
                    Vector3 p = main.points[end];
                    Vector3 t = Flat(main.tangents[end]);
                    float top = p.y - 0.3f, bottom = low - 2f;
                    Box("Abutment", parent, new Vector3(p.x, (top + bottom) * 0.5f, p.z) + t * back * 1.5f, Quaternion.LookRotation(t),
                        new Vector3(main.widths[end] + 3.4f, top - bottom, 3f), kit.concrete, true);
                }

                // Two pairs of piers, one each side of the road underneath.
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    int best = -1;
                    float bestError = float.MaxValue;
                    for (int k = first; k <= last; k++)
                    {
                        int i = Index(main, k), j = below[i];
                        if (j < 0)
                            continue;
                        float lateral = Vector3.Dot(main.points[i] - main.points[j], TrackPath.Right(main.tangents[j]));
                        if (Mathf.Sign(lateral) != sign)
                            continue;
                        float error = Mathf.Abs(Mathf.Abs(lateral) - (main.widths[j] * 0.5f + 6f));
                        if (error < bestError)
                        {
                            bestError = error;
                            best = i;
                        }
                    }

                    if (best < 0)
                        continue;
                    Vector3 deck = main.points[best];
                    Vector3 across = TrackPath.Right(main.tangents[best]);
                    float pierBottom = main.points[below[best]].y - 1.5f, pierTop = deck.y - 0.6f;
                    foreach (float s in new[] { -1f, 1f })
                    {
                        Vector3 at = deck + across * s * (main.widths[best] * 0.5f - 1.4f);
                        var pier = ContentKit.Primitive(PrimitiveType.Cylinder, "Pier", parent,
                            new Vector3(at.x, (pierTop + pierBottom) * 0.5f, at.z), new Vector3(1.6f, (pierTop - pierBottom) * 0.5f, 1.6f), kit.concrete, true);
                        pier.isStatic = true;
                    }
                }

                first = last;
            }
        }

        static void BuildFord(Transform root, TrackPath main, Kit kit)
        {
            int first = -1, last = -1;
            for (int i = 0; i < main.Count; i++)
            {
                if (main.surfaces[i] != (byte)W)
                    continue;
                if (first < 0) first = i;
                last = i;
            }

            if (first < 0)
                return;
            float level = float.MinValue;
            for (int i = first; i <= last; i++)
                level = Mathf.Max(level, main.points[i].y);
            level += 0.35f;

            // Murky water across the road and a strip either side of it, never far into the grass. Past both ends of the ford it sinks below each
            // edge over a few samples, so it ends at a waterline instead of the rim of a floating
            // sheet. A darker layer a little lower gives it depth.
            const int fade = 5;
            const float reach = BarrierGap + 0.4f, depth = 0.15f;
            var surface = new MeshBuilder();
            var murk = new MeshBuilder();
            int[] prevSurface = null, prevMurk = null;
            for (int k = first - fade; k <= last + fade; k++)
            {
                int i = Index(main, k);
                float past = k < first ? first - k : k > last ? k - last : 0;
                Edges(main, i, 0f, out var left, out var right);
                Vector3 r = TrackPath.Right(main.tangents[i]);
                Vector3 l = left - r * reach, rr = right + r * reach;
                float hl = Mathf.Lerp(level, Mathf.Min(level, left.y - 0.35f), past / fade);
                float hr = Mathf.Lerp(level, Mathf.Min(level, right.y - 0.35f), past / fade);
                float v = k * 0.1f;
                int[] nowSurface = { surface.Add(new Vector3(l.x, hl, l.z), new Vector2(0f, v)), surface.Add(new Vector3(rr.x, hr, rr.z), new Vector2(1f, v)) };
                int[] nowMurk = { murk.Add(new Vector3(l.x, hl - depth, l.z), new Vector2(0f, v)), murk.Add(new Vector3(rr.x, hr - depth, rr.z), new Vector2(1f, v)) };
                if (prevSurface != null)
                {
                    surface.Quad(prevSurface[0], nowSurface[0], prevSurface[1], nowSurface[1], Vector3.up);
                    murk.Quad(prevMurk[0], nowMurk[0], prevMurk[1], nowMurk[1], Vector3.up);
                }

                prevSurface = nowSurface;
                prevMurk = nowMurk;
            }

            var dark = ContentKit.Transparent("WaterDeep", new Color(0.07f, 0.065f, 0.04f, 0.6f), 0.2f);
            dark.renderQueue = (int)RenderQueue.Transparent - 1; // always drawn before the surface above it
            EditorUtility.SetDirty(dark);
            foreach (var (name, mesh, material) in new[] { ("Ford Water Depth", murk, dark), ("Ford Water", surface, kit.water) })
            {
                var go = new GameObject(name);
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh.Build(name);
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                if (material == kit.water)
                    go.AddComponent<WaterFlow>();
            }
        }

        // ---------------------------------------------------------------- level crossing

        static TrainCrossing BuildCrossing(Transform root, TrackPath main, float distance, Kit kit)
        {
            Vector3 cross = main.PositionAt(distance);
            Vector3 t = Flat(main.TangentAt(distance));
            Vector3 r = TrackPath.Right(t);
            float half = main.WidthAt(distance) * 0.5f;

            var go = new GameObject("Level Crossing");
            go.transform.SetParent(root, false);
            go.transform.position = cross;
            var crossing = go.AddComponent<TrainCrossing>();
            Transform Marker(string name, Vector3 position)
            {
                var marker = new GameObject(name).transform;
                marker.SetParent(go.transform, false);
                marker.position = position;
                return marker;
            }

            crossing.railStart = Marker("Rail Start", new Vector3(RailWest, cross.y, cross.z));
            crossing.railEnd = Marker("Rail End", new Vector3(RailEast, cross.y, cross.z));
            crossing.crossing = Marker("Crossing", cross);
            crossing.trainLength = TrainLength;
            crossing.speed = 22f;
            crossing.lampOn = kit.lampRed;
            crossing.lampOff = kit.lampOff;

            // Rails and ballast, from the tunnel in the west into the goods shed.
            float railFrom = RailWest - 90f, railTo = ShedEast - 2f;
            float railMid = (railFrom + railTo) * 0.5f, railLength = railTo - railFrom;
            foreach (float s in new[] { -0.75f, 0.75f })
                Box("Rail", go.transform, new Vector3(railMid, cross.y + 0.03f, cross.z + s), Quaternion.identity, new Vector3(railLength, 0.12f, 0.09f), kit.steel, false);
            Box("Ballast", go.transform, new Vector3(railMid, cross.y - 0.42f, cross.z), Quaternion.identity, new Vector3(railLength, 0.7f, 3.6f), kit.ballast, false);

            // The train: a kinematic body moved by the crossing, wagons trailing behind its front.
            var trainGo = new GameObject("Train");
            trainGo.transform.SetParent(go.transform, false);
            trainGo.transform.SetPositionAndRotation(crossing.railStart.position, Quaternion.LookRotation(Vector3.right));
            var body = trainGo.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            trainGo.AddComponent<TrainCar>();
            Box("Locomotive", trainGo.transform, new Vector3(0f, 2.05f, -8f), Quaternion.identity, new Vector3(3.2f, 3.6f, 16f), kit.loco, true, local: true);
            Box("Cab", trainGo.transform, new Vector3(0f, 4.4f, -12f), Quaternion.identity, new Vector3(3f, 1.1f, 5f), kit.loco, false, local: true);
            Box("Buffer", trainGo.transform, new Vector3(0f, 0.9f, -0.2f), Quaternion.identity, new Vector3(3f, 0.6f, 0.4f), kit.steel, false, local: true);
            for (int k = 0; k < 4; k++)
            {
                float z = -(16f + 1.5f + 10f + k * 21.5f);
                Box("Wagon", trainGo.transform, new Vector3(0f, 1.9f, z), Quaternion.identity, new Vector3(3.1f, 3.3f, 20f), kit.wagon, true, local: true);
            }

            crossing.train = body;

            // Warning posts with lamps and barrier arms, one on each side of the road.
            var lamps = new List<Renderer>();
            var arms = new List<Transform>();
            foreach (var (along, side) in new[] { (-1f, 1f), (1f, -1f) })
            {
                Vector3 post = cross + t * along * 5.5f + r * side * (half + 1.7f);
                post.y = Ground(post.x, post.z);
                Vector3 facing = along < 0f ? -t : t; // toward the traffic it warns
                var pole = ContentKit.Primitive(PrimitiveType.Cylinder, "Post", go.transform, Vector3.zero, new Vector3(0.18f, 1.9f, 0.18f), kit.steel);
                pole.transform.position = post + Vector3.up * 1.9f;
                var head = new GameObject("Lamp Head").transform;
                head.SetParent(go.transform, false);
                head.SetPositionAndRotation(post + Vector3.up * 3.1f, Quaternion.LookRotation(facing));
                Box("Board", head, new Vector3(0f, 0f, -0.05f), Quaternion.identity, new Vector3(1.5f, 0.55f, 0.06f), kit.white, false, local: true);
                foreach (float x in new[] { -0.45f, 0.45f })
                {
                    var lamp = ContentKit.Primitive(PrimitiveType.Sphere, "Lamp", head, new Vector3(x, 0f, 0.08f), Vector3.one * 0.38f, kit.lampOff);
                    lamps.Add(lamp.GetComponent<Renderer>());
                }

                // The arm's local +x points across the road; raised is 80 degrees about local z.
                var pivot = new GameObject("Barrier Arm").transform;
                pivot.SetParent(go.transform, false);
                pivot.SetPositionAndRotation(post + Vector3.up * 1.15f, Quaternion.LookRotation(side > 0f ? -t : t) * Quaternion.Euler(0f, 0f, 80f));
                float length = half + 1.2f;
                Box("Arm", pivot, new Vector3(length * 0.5f, 0f, 0f), Quaternion.identity, new Vector3(length, 0.16f, 0.1f), kit.barrier, false, local: true);
                arms.Add(pivot);
            }

            crossing.lamps = lamps.ToArray();
            crossing.barriers = arms.ToArray();

            var bell = go.AddComponent<AudioSource>();
            bell.clip = RaceContentBuilder.Sound("bell");
            bell.loop = true;
            bell.playOnAwake = false;
            bell.spatialBlend = 1f;
            bell.rolloffMode = AudioRolloffMode.Linear;
            bell.minDistance = 12f;
            bell.maxDistance = 170f;
            bell.volume = 0.7f;
            crossing.bell = bell;

            var horn = crossing.train.gameObject.AddComponent<AudioSource>();
            horn.clip = RaceContentBuilder.Sound("horn");
            horn.playOnAwake = false;
            horn.spatialBlend = 1f;
            horn.rolloffMode = AudioRolloffMode.Linear;
            horn.minDistance = 25f;
            horn.maxDistance = 420f;
            horn.dopplerLevel = 0.6f;
            horn.volume = 0.9f;
            crossing.horn = horn;

            // Goods shed swallowing the east end, tunnel mouth at the west end.
            float floor = cross.y - 0.3f;
            var shed = new GameObject("Goods Shed").transform;
            shed.SetParent(go.transform, false);
            float shedMid = (ShedWest + ShedEast) * 0.5f, shedLength = ShedEast - ShedWest;
            Box("Roof", shed, new Vector3(shedMid, floor + 8.8f, cross.z), Quaternion.identity, new Vector3(shedLength + 1f, 0.6f, 14f), kit.shed, true);
            foreach (float s in new[] { -6.6f, 6.6f })
                Box("Wall", shed, new Vector3(shedMid, floor + 3.2f, cross.z + s), Quaternion.identity, new Vector3(shedLength, 12f, 0.5f), kit.shed, true);
            Box("Back", shed, new Vector3(ShedEast, floor + 3.2f, cross.z), Quaternion.identity, new Vector3(0.5f, 12f, 13.7f), kit.shed, true);
            Box("Lintel", shed, new Vector3(ShedWest, floor + 7.4f, cross.z), Quaternion.identity, new Vector3(0.6f, 2.2f, 13.7f), kit.shed, true);

            var tunnel = new GameObject("Tunnel").transform;
            tunnel.SetParent(go.transform, false);
            float tunnelFrom = RailWest - 100f, tunnelTo = RailWest + 6f;
            float tunnelMid = (tunnelFrom + tunnelTo) * 0.5f, tunnelLength = tunnelTo - tunnelFrom;
            Box("Roof", tunnel, new Vector3(tunnelMid, floor + 7.5f, cross.z), Quaternion.identity, new Vector3(tunnelLength, 3f, 13f), kit.concrete, true);
            foreach (float s in new[] { -5f, 5f })
                Box("Wall", tunnel, new Vector3(tunnelMid, floor + 2.5f, cross.z + s), Quaternion.identity, new Vector3(tunnelLength, 14f, 3f), kit.concrete, true);
            Box("Portal", tunnel, new Vector3(tunnelTo, floor + 9f, cross.z), Quaternion.identity, new Vector3(1.2f, 6f, 18f), kit.concrete, true);
            return crossing;
        }

        // ---------------------------------------------------------------- start, repair zone, props

        static Renderer[] BuildStart(Transform root, RaceTrack track, Kit kit)
        {
            var main = track.main;
            Vector3 p = main.PositionAt(0f);
            Vector3 t = Flat(main.TangentAt(0f));
            Vector3 r = TrackPath.Right(t);
            float half = main.WidthAt(0f) * 0.5f;
            var parent = new GameObject("Start").transform;
            parent.SetParent(root, false);
            var facing = Quaternion.LookRotation(t);

            if (!Gantry(parent, p, t, half))
            {
                foreach (float s in new[] { -1f, 1f })
                {
                    Vector3 foot = p + r * s * (half + BarrierGap + 1.1f);
                    Box("Gantry Post", parent, foot + Vector3.up * 3.4f, facing, new Vector3(0.7f, 8f, 0.7f), kit.steel, true);
                }

                Box("Gantry Beam", parent, p + Vector3.up * 6.9f, facing, new Vector3(half * 2f + 5f, 1.1f, 0.9f), kit.paint, true);
            }

            var lamps = new List<Renderer>();
            for (int k = -1; k <= 1; k++)
            {
                var lamp = ContentKit.Primitive(PrimitiveType.Sphere, "Start Lamp", parent, p + Vector3.up * 6.9f - t * 0.55f + r * k * 1.4f, Vector3.one * 0.8f, kit.lampOff);
                lamp.transform.position = p + Vector3.up * 6.9f - t * 0.55f + r * k * 1.4f;
                lamps.Add(lamp.GetComponent<Renderer>());
            }

            Box("Start Line", parent, p + Vector3.up * 0.025f, facing, new Vector3(half * 2f, 0.02f, 1.6f), kit.checker, false);
            for (int slot = 0; slot < 8; slot++)
            {
                var pose = track.GridSlot(slot);
                Vector3 mark = pose.position + pose.rotation * Vector3.forward * 2.6f;
                mark.y = main.PositionAt(main.Nearest(mark, 0f, 0f, out _, out _)).y + 0.025f;
                Box("Grid Mark", parent, mark, pose.rotation, new Vector3(2.4f, 0.02f, 0.3f), kit.white, false);
            }

            return lamps.ToArray();
        }

        static void BuildRepairZone(Transform root, TrackPath joker, float from, float to, Kit kit)
        {
            var parent = new GameObject("Repair Zone").transform;
            parent.SetParent(root, false);
            const int pieces = 4;
            for (int k = 0; k < pieces; k++)
            {
                float d0 = Mathf.Lerp(from, to, k / (float)pieces), d1 = Mathf.Lerp(from, to, (k + 1) / (float)pieces);
                Vector3 a = joker.PositionAt(d0), b = joker.PositionAt(d1);
                var rotation = Quaternion.LookRotation(Flat(b - a));
                float length = Vector3.Distance(a, b);
                var zone = new GameObject("Repair " + k);
                zone.transform.SetParent(parent, false);
                zone.transform.SetPositionAndRotation((a + b) * 0.5f + Vector3.up * 1.5f, rotation);
                var trigger = zone.AddComponent<BoxCollider>();
                trigger.isTrigger = true;
                trigger.size = new Vector3(JokerWidth + 2f, 4f, length + 1f);
                zone.AddComponent<RepairZone>();
                var strip = Box("Strip", parent, (a + b) * 0.5f + Vector3.up * 0.02f, rotation, new Vector3(JokerWidth - 2f, 0.02f, length + 0.5f), kit.repair, false);
                strip.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }

            Vector3 gate = joker.PositionAt(from);
            Vector3 t = Flat(joker.TangentAt(from));
            Vector3 r = TrackPath.Right(t);
            foreach (float s in new[] { -1f, 1f })
                Box("Gate Post", parent, gate + r * s * (JokerWidth * 0.5f + 1.5f) + Vector3.up * 2.5f, Quaternion.LookRotation(t), new Vector3(0.5f, 5.5f, 0.5f), kit.steel, true);
            Box("Gate Sign", parent, gate + Vector3.up * 5f, Quaternion.LookRotation(t), new Vector3(JokerWidth + 3.5f, 1.1f, 0.3f), kit.repair, true);
        }

        static void BuildProps(Transform root, Vector3 crossing, Kit kit)
        {
            var parent = new GameObject("Props").transform;
            parent.SetParent(root, false);
            taken.Clear();
            tabletop = mainPath.PositionAt(mainPath.Nearest(TabletopNear, 0f, 0f, out _, out _));
            railZ = crossing.z;

            // The Kenney dressing goes first: it is placed from the track data and claims its ground.
            Dressing(parent, mainPath, jokerPath);

            // Water tower by the crossing.
            var towerBase = OnGround(-112f, -205f);
            if (Free(towerBase, 8f, 4f, false))
            {
                Take(towerBase, 4f);
                foreach (var (x, z) in new[] { (-2f, -2f), (2f, -2f), (-2f, 2f), (2f, 2f) })
                    Box("Leg", parent, towerBase + new Vector3(x, 6f, z), Quaternion.identity, new Vector3(0.4f, 12f, 0.4f), kit.steel, true);
                ContentKit.Primitive(PrimitiveType.Cylinder, "Tank", parent, towerBase + new Vector3(0f, 14.5f, 0f), new Vector3(7f, 3f, 7f), kit.rust, true);
            }

            // Derelict wagons on a siding, and container stacks in the infield.
            var rng = new System.Random(5);
            for (int k = 0; k < 4; k++)
            {
                var at = OnGround(-30f + k * 23f, crossing.z + 16f);
                if (!Free(at, 12f, 10f, false)) continue;
                Take(at, 10f);
                Box("Old Wagon", parent, at + Vector3.up * 1.8f, Quaternion.Euler(0f, 90f + (float)rng.NextDouble() * 6f - 3f, (float)rng.NextDouble() * 4f), new Vector3(3f, 3.4f, 19f), kit.wagon, true);
            }

            var containerColors = new[] { new Color(0.6f, 0.15f, 0.1f), new Color(0.15f, 0.35f, 0.55f), new Color(0.25f, 0.45f, 0.2f), new Color(0.75f, 0.55f, 0.12f) };
            var containerMaterials = new Material[containerColors.Length];
            for (int c = 0; c < containerColors.Length; c++)
                containerMaterials[c] = ContentKit.Lit("Container" + c, containerColors[c], RaceContentBuilder.RustTexture(), new Vector2(3f, 1f), 0.25f, 0.2f);
            foreach (var (x, z, yaw) in new[] { (100f, -120f, 10f), (30f, -100f, 80f), (-20f, -140f, 30f), (135f, -200f, 0f), (-160f, -40f, 60f), (240f, -80f, 0f), (-180f, 150f, 20f), (130f, 60f, 45f) })
            {
                var at = OnGround(x, z);
                if (!Free(at, 10f, 6.5f, false)) continue;
                Take(at, 6.5f);
                int height = 1 + rng.Next(3);
                for (int level = 0; level < height; level++)
                    Box("Container", parent, at + Vector3.up * (1.3f + level * 2.6f), Quaternion.Euler(0f, yaw + (float)rng.NextDouble() * 8f, 0f),
                        new Vector3(2.45f, 2.6f, 12.2f), containerMaterials[rng.Next(containerMaterials.Length)], true);
            }

            // Tyre stacks around the outside of turn one and the last berm.
            foreach (var centre in new[] { new Vector2(203f, -40f), new Vector2(172f, -275f), new Vector2(-145f, 75f) })
            {
                for (int k = 0; k < 10; k++)
                {
                    var at = OnGround(centre.x + (float)rng.NextDouble() * 16f - 8f, centre.y + (float)rng.NextDouble() * 16f - 8f);
                    if (!Free(at, 4f, 0.8f, false)) continue;
                    Take(at, 0.8f);
                    int stack = 2 + rng.Next(3);
                    for (int s = 0; s < stack; s++)
                        ContentKit.Primitive(PrimitiveType.Cylinder, "Tyre", parent, at + Vector3.up * (0.15f + s * 0.3f), new Vector3(1.2f, 0.15f, 1.2f), kit.tyre, s == 0);
                }
            }

            // Floodlight masts along the straights.
            foreach (var p in new[] { new Vector2(206f, -200f), new Vector2(206f, -110f), new Vector2(60f, -222f), new Vector2(-95f, -100f), new Vector2(-150f, 100f) })
            {
                var at = OnGround(p.x, p.y);
                if (!Free(at, 3f, 1.5f, false)) continue;
                Take(at, 1.5f);
                Box("Mast", parent, at + Vector3.up * 9f, Quaternion.identity, new Vector3(0.5f, 18f, 0.5f), kit.steel, true);
                Box("Lights", parent, at + Vector3.up * 18f, Quaternion.identity, new Vector3(3f, 1.4f, 0.6f), kit.white, false);
            }

            Trees(parent, mainPath);
        }

        static readonly Vector3 T1Near = new(184f, 0f, -52f);
        static readonly List<Vector3> taken = new(); // x, z and radius of each prop placed so far
        static Vector3 tabletop;
        static float railZ;

        /// <summary>
        /// True when something can stand here: its centre `road` metres past the edges of both
        /// roads (6 m more near the tabletop, where cars land), `size` metres from every prop
        /// placed so far and, with `rails`, off the railway and out of its shed and tunnel.
        /// </summary>
        static bool Free(Vector3 at, float road, float size, bool rails = true)
        {
            if (!Clear(at, road + (Horizontal(at, tabletop) < 70f ? 6f : 0f)))
                return false;
            if (rails && Mathf.Abs(at.z - railZ) < 9f + size && at.x > RailWest - 100f - size && at.x < ShedEast + 2f + size)
                return false;
            foreach (var t in taken)
                if (new Vector2(at.x - t.x, at.z - t.y).magnitude < size + t.z)
                    return false;
            return true;
        }

        static void Take(Vector3 at, float size) => taken.Add(new Vector3(at.x, at.z, size));

        /// <summary>A spot on the ground beside a road: so far along it, so far right of its centre line (negative: left).</summary>
        static Vector3 Beside(TrackPath path, float distance, float lateral)
        {
            Vector3 p = path.PositionAt(distance) + path.RightAt(distance) * lateral;
            return OnGround(p.x, p.z);
        }

        /// <summary>
        /// Kenney dressing placed from the track data (distance along a road, offset past its
        /// edge), each piece checked clear of both roads and of what already stands: grandstands
        /// on the start straight, at the exit of T1 and above the ford; chequered flags at the
        /// line; the paddock inside the start straight; the joker's mouth.
        /// </summary>
        static void Dressing(Transform parent, TrackPath main, TrackPath joker)
        {
            const float behind = BarrierGap + BlockDepth; // from a road's edge to the back of its blocks
            float half = main.WidthAt(0f) * 0.5f;
            foreach (float side in new[] { -1f, 1f })
                Take(Beside(main, 1f, side * (half + behind + 1.5f)), 1.6f); // the gantry's legs

            // Start straight: the main stand outside, facing the grid and the line; chequered
            // flags either side of the line; the paddock inside, tents and two light poles.
            var start = new Batch();
            Piece covered = Model("grandStandCovered"), open = Model("grandStand");
            if (covered != null)
                Row(start, main, -22f, 6, 1, 6f, covered, 10f);
            var chequered = Model("flagCheckers");
            if (chequered != null)
                foreach (float side in new[] { -1f, 1f })
                    Upright(start, chequered, Beside(main, -6f, side * (main.WidthAt(-6f) * 0.5f + behind + 1.2f)),
                        Quaternion.LookRotation(Flat(main.TangentAt(-6f)) * side), 7.5f, behind + 0.6f);
            float d = -4f;
            foreach (var (model, width) in new[] { ("tentLong", 16f), ("tent", 8f), ("tentClosed", 8f) })
            {
                var tent = Model(model);
                if (tent != null)
                    d = Row(start, main, d, 1, -1, 14f, tent, width) + 4f;
            }

            var lights = Model("lightColored");
            if (lights != null)
                foreach (float at in new[] { -12f, d })
                    Upright(start, lights, Beside(main, at, -(main.WidthAt(at) * 0.5f + behind + 3f)),
                        Quaternion.LookRotation(-main.RightAt(at)), 5.5f, behind + 2f);
            start.Flush(parent, "Start Dressing");

            // The outside of T1's exit, and the bank above the ford.
            if (open != null)
            {
                var bend = new Batch();
                Row(bend, main, main.Nearest(T1Near, 0f, 0f, out _, out _) + 16f, 3, 1, 7f, open, 10f);
                bend.Flush(parent, "T1 Stands");
                int ford = System.Array.IndexOf(main.surfaces, (byte)W);
                if (ford >= 0)
                {
                    var bank = new Batch();
                    Row(bank, main, main.distances[ford] + 2f, 4, -1, 8f, open, 10f);
                    bank.Flush(parent, "Ford Stands");
                }
            }

            JokerMouth(parent, main, joker);
        }

        /// <summary>
        /// A row of `count` pieces `width` wide side by side along a road from `distance`, their
        /// fronts (the models' −z side) `gap` metres past its edge on one side (+1 right, −1 left)
        /// and facing it. Each sits on a chord of that offset line, so the row follows a bend,
        /// and on the lowest ground under its corners; one whose footprint would touch a road or
        /// another prop is left out. Returns the distance where the row ends.
        /// </summary>
        static float Row(Batch batch, TrackPath path, float distance, int count, int side, float gap, Piece piece, float width)
        {
            Vector3 Front(float at) => path.PositionAt(at) + path.RightAt(at) * side * (path.WidthAt(at) * 0.5f + gap);
            float scale = width / piece.Size.x, depth = piece.Size.z * scale;
            // Road clearance counts the corners; spacing from other props a little under half a side, so the row's own pieces fit.
            float reach = 0.5f * Mathf.Sqrt(width * width + depth * depth), radius = 0.48f * Mathf.Max(width, depth);
            float d = distance;
            Vector3 a = Front(d);
            for (int k = 0; k < count; k++)
            {
                float e = d;
                Vector3 b = a;
                while (Horizontal(a, b) < width && e < d + width * 3f)
                {
                    e += 0.25f;
                    b = Front(e);
                }

                Vector3 outward = TrackPath.Right(Flat(b - a)) * side;
                Vector3 front = (a + b) * 0.5f, centre = front + outward * depth * 0.5f;
                float ground = float.MaxValue;
                foreach (var corner in new[] { a, b, a + outward * depth, b + outward * depth })
                    ground = Mathf.Min(ground, Ground(corner.x, corner.z));
                if (Free(centre, reach + 1f, radius)) // the whole footprint 1 m clear of the roads
                {
                    Stamp(batch, piece, new Vector3(front.x, ground - 0.1f, front.z), Quaternion.LookRotation(outward), scale, front: true);
                    Take(centre, radius);
                }

                d = e;
                a = b;
            }

            return d;
        }

        /// <summary>One standing piece (flag, pole) scaled to `height`, if its spot keeps `road` metres past both roads' edges and clear of other props.</summary>
        static bool Upright(Batch batch, Piece piece, Vector3 at, Quaternion rotation, float height, float road)
        {
            float scale = height / piece.Size.y;
            float radius = 0.5f * Mathf.Max(piece.Size.x, piece.Size.z) * scale;
            if (!Free(at, road, radius))
                return false;
            Stamp(batch, piece, at, rotation, scale);
            Take(at, radius);
            return true;
        }

        /// <summary>
        /// Makes the joker's mouth obvious: pylons along the lane's edges where it peels off the
        /// main road and along both sides of the gore, green flags at the gore's tip and on the
        /// lane's far side, and a green sign with arrows facing the cars coming up to the split.
        /// </summary>
        static void JokerMouth(Transform parent, TrackPath main, TrackPath joker)
        {
            var batch = new Batch();
            float split = main.Nearest(joker.points[0], 0f, 0f, out _, out _);
            var approach = Quaternion.LookRotation(Flat(main.TangentAt(split)));
            float half = JokerWidth * 0.5f;

            var pylon = Model("pylon");
            if (pylon != null)
            {
                float scale = 0.9f / pylon.Size.y;
                var cones = new GameObject("Joker Cones").transform;
                cones.SetParent(parent, false);
                void Cone(Vector3 at)
                {
                    at = OnGround(at.x, at.z);
                    if (Clear(at, 0.45f))
                        LooseCone(cones, pylon, at, scale);
                }

                for (float s = 6f; s <= 48f; s += 3f)
                {
                    Cone(joker.PositionAt(s) - joker.RightAt(s) * (half + 0.6f));
                    Cone(main.PositionAt(split + s) + main.RightAt(split + s) * (main.WidthAt(split + s) * 0.5f + 0.6f));
                    if (s <= 36f)
                        Cone(joker.PositionAt(s) + joker.RightAt(s) * (half + 0.6f));
                }
            }

            var green = Model("flagGreen");
            if (green != null)
            {
                for (float s = 10f; s <= 60f; s += 1f)
                    if (Upright(batch, green, Beside(joker, s, -(half + 2.6f)), approach, 7.5f, 2f))
                        break; // the gore's tip: the first spot 2 m clear of both roads
                Upright(batch, green, Beside(joker, 12f, half + BarrierGap + BlockDepth + 1.2f), approach, 7.5f, BarrierGap + BlockDepth + 0.6f);
            }

            var board = Model("billboardLow");
            if (board != null)
            {
                var sign = board.With("tankco", JokerSign());
                float scale = 9f / board.Size.x;
                float radius = 0.5f * Mathf.Sqrt(board.Size.x * board.Size.x + board.Size.z * board.Size.z) * scale;
                for (float lateral = half + 6f; lateral <= half + 30f; lateral += 2f)
                {
                    Vector3 at = Beside(joker, 28f, lateral);
                    if (!Free(at, radius + 1f, radius))
                        continue;
                    Stamp(batch, sign, at + Vector3.down * 0.1f, approach, scale);
                    Take(at, radius);
                    break;
                }
            }

            batch.Flush(parent, "Joker Mouth");
        }

        /// <summary>
        /// A traffic cone of its own with a light rigid body: a car that clips one sends it
        /// flying and barely notices (CarDamage ignores bodies under 200 kg). It sleeps until hit.
        /// </summary>
        static void LooseCone(Transform parent, Piece pylon, Vector3 foot, float scale)
        {
            var cone = new GameObject("Cone");
            cone.transform.SetParent(parent, false);
            cone.transform.SetPositionAndRotation(foot + Vector3.up * 0.02f, Quaternion.identity);
            cone.transform.localScale = Vector3.one * scale;
            var model = new GameObject("Model");
            model.transform.SetParent(cone.transform, false);
            Bounds box = pylon.bounds;
            model.transform.localPosition = -new Vector3(box.center.x, box.min.y, box.center.z);
            model.AddComponent<MeshFilter>().sharedMesh = pylon.mesh;
            model.AddComponent<MeshRenderer>().sharedMaterials = pylon.materials;
            var collider = cone.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, box.size.y * 0.5f, 0f);
            collider.size = new Vector3(box.size.x * 0.8f, box.size.y, box.size.z * 0.8f);
            var body = cone.AddComponent<Rigidbody>();
            body.mass = 4f;
            body.linearDamping = 0.2f;
            body.angularDamping = 0.5f;
            body.Sleep();
        }

        /// <summary>The joker sign's face: green, white border, two white chevrons pointing right (where the joker goes), lit.</summary>
        static Material JokerSign()
        {
            var arrows = ContentKit.Texture("JokerArrows", 128, (x, y, size) =>
            {
                float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                var white = new Color(0.95f, 0.95f, 0.9f);
                if (u < 0.04f || u > 0.96f || v < 0.08f || v > 0.92f)
                    return white;
                float off = Mathf.Abs(v - 0.5f);
                foreach (float apex in new[] { 0.5f, 0.76f })
                {
                    float e = u - (apex - off * 0.55f);
                    if (off < 0.3f && e > -0.11f && e <= 0f)
                        return white;
                }

                return new Color(0.1f, 0.5f, 0.18f);
            });
            var material = ContentKit.Lit("JokerSign", Color.white, arrows, Vector2.one, 0.3f);
            material.EnableKeyword("_EMISSION");
            material.SetTexture("_EmissionMap", arrows);
            material.SetColor("_EmissionColor", new Color(0.7f, 0.7f, 0.7f));
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Kenney trees in clumps of one to three around the lap, well back from both roads, merged per quarter lap.</summary>
        static void Trees(Transform parent, TrackPath main)
        {
            Piece large = Model("treeLarge"), small = Model("treeSmall");
            if (large == null || small == null)
                return;
            var rng = new System.Random(17);
            var batch = new Batch();
            int quarter = 0, clump = 0;
            for (float d = 25f; d < main.length; d += 52f, clump++)
            {
                int q = Mathf.Min(3, (int)(d / main.length * 4f));
                if (q != quarter)
                {
                    batch.Flush(parent, $"Trees {quarter}");
                    quarter = q;
                }

                int side = clump % 2 == 0 ? 1 : -1;
                Vector3 centre = main.PositionAt(d) + main.RightAt(d) * side * (main.WidthAt(d) * 0.5f + 16f + (float)rng.NextDouble() * 22f);
                int trees = 1 + rng.Next(3);
                for (int k = 0; k < trees; k++)
                {
                    float angle = (float)rng.NextDouble() * Mathf.PI * 2f, spread = k == 0 ? 0f : 4f + (float)rng.NextDouble() * 3f;
                    bool big = rng.NextDouble() < 0.5;
                    float height = big ? 10f + (float)rng.NextDouble() * 4f : 6f + (float)rng.NextDouble() * 3f;
                    float yaw = (float)rng.NextDouble() * 360f;
                    Vector3 at = OnGround(centre.x + Mathf.Cos(angle) * spread, centre.z + Mathf.Sin(angle) * spread);
                    if (!Free(at, BarrierGap + BlockDepth + 6f, 2.5f))
                        continue;
                    var tree = big ? large : small;
                    Stamp(batch, tree, at + Vector3.down * 0.3f, Quaternion.Euler(0f, yaw, 0f), height / tree.Size.y);
                    Take(at, 2.5f);
                }
            }

            batch.Flush(parent, $"Trees {quarter}");
        }

        /// <summary>
        /// Kenney's overhead as the start gantry: stretched across so its legs stand behind the
        /// barriers, its beam at the start lamps' height (6.9 m) just past the line, so the lamps
        /// hang in front of it. No colliders; the barriers keep cars off its legs.
        /// </summary>
        static bool Gantry(Transform parent, Vector3 line, Vector3 t, float half)
        {
            var overhead = Model("overhead");
            if (overhead == null)
                return false;
            Bounds box = overhead.bounds;
            // Its legs take 1.3 m each of the model's 12.6 m width; its beam's middle is at 0.9 of its height.
            float across = 2f * (half + BarrierGap + BlockDepth + 0.3f) / (box.size.x * 10f / 12.6f);
            float up = 6.9f / (0.9f * box.size.y);
            Vector3 r = TrackPath.Right(t) * (half + BarrierGap + BlockDepth + 1.5f);
            float ground = Mathf.Min(line.y - 0.2f, Mathf.Min(Ground(line.x + r.x, line.z + r.z), Ground(line.x - r.x, line.z - r.z)));
            var pivot = new Vector3(box.center.x, box.min.y, box.min.z);
            var origin = new Vector3(line.x, ground, line.z) - t * 0.1f;
            var batch = new Batch();
            batch.Add(overhead, Matrix4x4.TRS(origin, Quaternion.LookRotation(t), new Vector3(across, up, up)) * Matrix4x4.Translate(-pivot));
            batch.Flush(parent, "Gantry");
            return true;
        }

        static void Lighting(Kit kit)
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.8f, 0.6f);
            sun.intensity = 1.5f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(30f, -55f, 0f);

            RenderSettings.skybox = kit.sky;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.56f, 0.6f, 0.68f);
            RenderSettings.ambientEquatorColor = new Color(0.52f, 0.45f, 0.38f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.2f, 0.18f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.76f, 0.64f, 0.54f);
            RenderSettings.fogStartDistance = 160f;
            RenderSettings.fogEndDistance = 760f;
        }

        // ---------------------------------------------------------------- materials

        static Kit Materials()
        {
            var kit = new Kit();
            var asphalt = ContentKit.Texture("Road_Asphalt", 256, (x, y, s) =>
            {
                var c = Color.Lerp(new Color(0.15f, 0.15f, 0.16f), new Color(0.27f, 0.27f, 0.28f), ContentKit.Fractal(x, y, s, 31));
                float u = x / (float)s;
                if ((u > 0.03f && u < 0.06f) || (u > 0.94f && u < 0.97f))
                    c = Color.Lerp(c, new Color(0.88f, 0.87f, 0.82f), 0.85f);
                return c;
            });
            var gravel = ContentKit.Texture("Road_Gravel", 256, (x, y, s) =>
            {
                float pebbles = ContentKit.Noise(x, y, s, 64, 41) * 0.6f + ContentKit.Noise(x, y, s, 128, 42) * 0.4f;
                float ruts = Mathf.Abs(Mathf.Sin(x / (float)s * Mathf.PI * 4f)) * 0.08f;
                return Color.Lerp(new Color(0.42f, 0.34f, 0.24f), new Color(0.68f, 0.58f, 0.44f), pebbles - ruts + ContentKit.Fractal(x, y, s, 43) * 0.3f);
            });
            var concrete = ContentKit.Texture("Road_Concrete", 256, (x, y, s) =>
            {
                var c = Color.Lerp(new Color(0.5f, 0.49f, 0.46f), new Color(0.64f, 0.63f, 0.6f), ContentKit.Fractal(x, y, s, 51));
                if (y % 64 < 2 || x % 128 < 2)
                    c *= 0.7f;
                return c;
            });
            var ford = ContentKit.Texture("Road_Ford", 128, (x, y, s) =>
                Color.Lerp(new Color(0.22f, 0.2f, 0.16f), new Color(0.36f, 0.32f, 0.25f), ContentKit.Noise(x, y, s, 32, 61)));
            var stripes = ContentKit.Texture("Barrier", 128, (x, y, s) =>
            {
                bool red = x < s / 2;
                var c = red ? new Color(0.75f, 0.12f, 0.08f) : new Color(0.88f, 0.88f, 0.85f);
                return c * (0.82f + 0.18f * ContentKit.Fractal(x, y, s, 71)) * (y < s / 8 ? 0.6f : 1f);
            });
            var checker = ContentKit.Texture("Checker", 64, (x, y, s) => ((x / 8 + y / 8) % 2 == 0) ? Color.white : new Color(0.05f, 0.05f, 0.05f));
            var corrugated = ContentKit.Texture("Corrugated", 128, (x, y, s) =>
            {
                float wave = 0.85f + 0.15f * Mathf.Sin(x / (float)s * Mathf.PI * 32f);
                return Color.Lerp(new Color(0.6f, 0.62f, 0.62f), new Color(0.48f, 0.3f, 0.18f), Mathf.Clamp01((ContentKit.Fractal(x, y, s, 81) - 0.5f) * 3f)) * wave;
            });
            var grass = ContentKit.Texture("Terrain_Grass", 256, (x, y, s) =>
                Color.Lerp(new Color(0.42f, 0.4f, 0.22f), new Color(0.6f, 0.55f, 0.3f), ContentKit.Fractal(x, y, s, 91) + ContentKit.Noise(x, y, s, 128, 92) * 0.25f - 0.1f));
            var dirt = ContentKit.Texture("Terrain_Dirt", 256, (x, y, s) =>
                Color.Lerp(new Color(0.4f, 0.31f, 0.22f), new Color(0.58f, 0.46f, 0.33f), ContentKit.Fractal(x, y, s, 101) + ContentKit.Noise(x, y, s, 64, 102) * 0.3f - 0.15f));
            var rock = ContentKit.Texture("Terrain_Rock", 256, (x, y, s) =>
                Color.Lerp(new Color(0.38f, 0.36f, 0.34f), new Color(0.6f, 0.57f, 0.53f), ContentKit.Fractal(x, y, s, 111) * 1.2f - 0.1f));

            kit.road[A] = ContentKit.Lit("Road_Asphalt", Color.white, asphalt, Vector2.one, 0.22f);
            kit.road[G] = ContentKit.Lit("Road_Gravel", Color.white, gravel, new Vector2(1f, 0.6f), 0.08f);
            kit.road[C] = ContentKit.Lit("Road_Concrete", Color.white, concrete, Vector2.one, 0.15f);
            kit.road[W] = ContentKit.Lit("Road_Ford", Color.white, ford, new Vector2(2f, 1f), 0.6f);

            SurfaceDefinition Surface(string name) => AssetDatabase.LoadAssetAtPath<SurfaceDefinition>($"Assets/Game/Data/Surfaces/{name}.asset");
            kit.grip[A] = Surface("Asphalt");
            kit.grip[C] = Surface("Asphalt");
            kit.grip[G] = Surface("Gravel");
            kit.grip[W] = Surface("Water");
            kit.dirt = Surface("Dirt");

            kit.barrier = ContentKit.Lit("Barrier", Color.white, stripes, Vector2.one, 0.2f);
            kit.concrete = ContentKit.Lit("Concrete", Color.white, concrete, new Vector2(0.5f, 0.5f), 0.1f);
            kit.steel = ContentKit.Lit("Steel", new Color(0.42f, 0.44f, 0.47f), null, null, 0.45f, 0.7f);
            kit.rust = ContentKit.Lit("RustProp", Color.white, RaceContentBuilder.RustTexture(), Vector2.one, 0.2f, 0.3f);
            kit.ballast = ContentKit.Lit("Ballast", new Color(0.62f, 0.6f, 0.58f), gravel, new Vector2(20f, 1f), 0.05f);
            kit.loco = ContentKit.Lit("Locomotive", new Color(0.95f, 0.6f, 0.08f), null, null, 0.35f, 0.2f);
            kit.wagon = ContentKit.Lit("Wagon", new Color(0.85f, 0.6f, 0.5f), RaceContentBuilder.RustTexture(), new Vector2(4f, 1f), 0.2f, 0.3f);
            // Murky green-brown with moving ripples (playtest 2026-12-04: "the water looks better,
            // still poor"). The ripples break up the reflection, so it can be glossier than the
            // flat sheet of before without turning into a sky mirror.
            kit.water = ContentKit.Transparent("Water", new Color(0.16f, 0.21f, 0.15f, 0.84f), 0.78f);
            kit.water.SetTexture("_BumpMap", WaterRipples());
            kit.water.SetFloat("_BumpScale", 0.4f);
            kit.water.EnableKeyword("_NORMALMAP");
            kit.water.mainTextureScale = new Vector2(3f, 4.5f);
            EditorUtility.SetDirty(kit.water);
            kit.lampOff = ContentKit.Lit("LampOff", new Color(0.12f, 0.1f, 0.1f), null, null, 0.6f);
            kit.lampRed = ContentKit.Emissive("LampRed", new Color(1f, 0.1f, 0.05f), 2f);
            kit.lampGreen = ContentKit.Emissive("LampGreen", new Color(0.1f, 1f, 0.25f), 2f);
            kit.checker = ContentKit.Lit("Checker", Color.white, checker, new Vector2(4f, 1f), 0.2f);
            kit.white = ContentKit.Lit("Paint_White", new Color(0.9f, 0.9f, 0.88f), null, null, 0.3f);
            kit.tyre = ContentKit.Lit("TyreStack", new Color(0.07f, 0.07f, 0.07f), null, null, 0.15f);
            kit.repair = ContentKit.Emissive("RepairZone", new Color(0.2f, 1f, 0.4f), 1.1f);
            kit.paint = ContentKit.Lit("Paint_Blue", new Color(0.2f, 0.36f, 0.5f), null, null, 0.3f, 0.2f);
            kit.seats = ContentKit.Lit("Seats", new Color(0.65f, 0.16f, 0.1f), null, null, 0.3f);
            kit.shed = ContentKit.Lit("Shed", Color.white, corrugated, new Vector2(6f, 1f), 0.3f, 0.4f);

            var terrainShader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            kit.terrain = terrainShader != null ? ContentKit.Load("Terrain", "Universal Render Pipeline/Terrain/Lit") : null;
            if (kit.terrain != null)
            {
                // Last of the opaques: the road, the props and the cars cover the ground, and drawn
                // first they spare the terrain's shader every pixel they hide (Docs/Performance.md).
                kit.terrain.renderQueue = TerrainQueue;
                EditorUtility.SetDirty(kit.terrain);
            }

            TerrainLayer Layer(string name, Texture2D texture, float tile)
            {
                var layer = new TerrainLayer { diffuseTexture = texture, tileSize = new Vector2(tile, tile) };
                AssetDatabase.CreateAsset(layer, $"{Generated}/{name}.terrainlayer");
                return layer;
            }

            kit.layers = new[] { Layer("Grass", grass, 9f), Layer("Dirt", dirt, 7f), Layer("Rock", rock, 12f) };

            kit.sky = ContentKit.Load("Sky", "Skybox/Procedural");
            kit.sky.SetFloat("_SunSize", 0.05f);
            kit.sky.SetFloat("_SunSizeConvergence", 5f);
            kit.sky.SetFloat("_AtmosphereThickness", 1.3f);
            kit.sky.SetColor("_SkyTint", new Color(0.6f, 0.52f, 0.48f));
            kit.sky.SetColor("_GroundColor", new Color(0.42f, 0.38f, 0.33f));
            kit.sky.SetFloat("_Exposure", 1.15f);
            EditorUtility.SetDirty(kit.sky);
            return kit;
        }

        /// <summary>
        /// A tileable normal map of small crossing ripples for the ford: a few sine waves with
        /// whole numbers of cycles across the tile, plus value noise, turned into normals.
        /// </summary>
        static Texture2D WaterRipples()
        {
            const int size = 256;
            float Height(int x, int y)
            {
                // Whole wave numbers keep it tiling; many directions keep it from reading as a
                // grid (three waves made a regular egg-crate on the first try).
                float u = (float)x / size, v = (float)y / size;
                const float tau = 2f * Mathf.PI;
                return 0.30f * Mathf.Sin(tau * (3f * u + 1f * v))
                       + 0.24f * Mathf.Sin(tau * (-2f * u + 5f * v) + 1.3f)
                       + 0.18f * Mathf.Sin(tau * (6f * u - 4f * v) + 0.7f)
                       + 0.14f * Mathf.Sin(tau * (1f * u + 8f * v) + 2.9f)
                       + 0.11f * Mathf.Sin(tau * (-7f * u - 3f * v) + 4.1f)
                       + 0.09f * Mathf.Sin(tau * (9f * u + 2f * v) + 5.3f)
                       + 0.07f * Mathf.Sin(tau * (4f * u + 11f * v) + 0.4f)
                       + 0.9f * ContentKit.Noise(x, y, size, 16, 5);
            }

            var texture = ContentKit.Texture("WaterRipples", size, (x, y, n) =>
            {
                float dx = Height((x + 1) % n, y) - Height((x - 1 + n) % n, y);
                float dy = Height(x, (y + 1) % n) - Height(x, (y - 1 + n) % n);
                var normal = new Vector3(-dx * 6f, -dy * 6f, 1f).normalized;
                return new Color(normal.x * 0.5f + 0.5f, normal.y * 0.5f + 0.5f, normal.z * 0.5f + 0.5f, 1f);
            });
            string path = AssetDatabase.GetAssetPath(texture);
            if (AssetImporter.GetAtPath(path) is TextureImporter importer && importer.textureType != TextureImporterType.NormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
                texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }

            return texture;
        }

        // ---------------------------------------------------------------- helpers

        static GameObject Box(string name, Transform parent, Vector3 position, Quaternion rotation, Vector3 size, Material material, bool collider, bool local = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            if (!collider)
                Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            if (local)
            {
                go.transform.localPosition = position;
                go.transform.localRotation = rotation;
            }
            else
            {
                go.transform.SetPositionAndRotation(position, rotation);
            }

            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        static Vector4 CatmullRom(Vector4 p0, Vector4 p1, Vector4 p2, Vector4 p3, float t)
        {
            float t0 = 0f;
            float t1 = t0 + Mathf.Sqrt(Mathf.Max(1e-3f, Vector3.Distance(p0, p1)));
            float t2 = t1 + Mathf.Sqrt(Mathf.Max(1e-3f, Vector3.Distance(p1, p2)));
            float t3 = t2 + Mathf.Sqrt(Mathf.Max(1e-3f, Vector3.Distance(p2, p3)));
            float u = Mathf.Lerp(t1, t2, t);
            Vector4 a1 = Mix(p0, p1, t0, t1, u), a2 = Mix(p1, p2, t1, t2, u), a3 = Mix(p2, p3, t2, t3, u);
            Vector4 b1 = Mix(a1, a2, t0, t2, u), b2 = Mix(a2, a3, t1, t3, u);
            return Mix(b1, b2, t1, t2, u);
        }

        static Vector4 Mix(Vector4 a, Vector4 b, float ta, float tb, float u) => (tb - u) / (tb - ta) * a + (u - ta) / (tb - ta) * b;

        static Vector4 Pack(Vector3 p, float width) => new(p.x, p.y, p.z, width);

        static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-8f ? v.normalized : Vector3.forward;
        }

        static float Horizontal(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        static int Index(TrackPath path, int i) => path.closed ? ((i % path.Count) + path.Count) % path.Count : Mathf.Clamp(i, 0, path.Count - 1);

        static int NearestIndex(List<Vector3> points, Vector3 target)
        {
            int best = 0;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < points.Count; i++)
            {
                float d = (points[i] - target).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = i;
                }
            }

            return best;
        }

        static void Rotate<T>(List<T> list, int start)
        {
            var copy = new List<T>(list);
            for (int i = 0; i < list.Count; i++)
                list[i] = copy[(i + start) % copy.Count];
        }
    }
}
