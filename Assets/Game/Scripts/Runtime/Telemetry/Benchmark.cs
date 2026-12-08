using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Racing.Race;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Racing.Playtest
{
    /// <summary>
    /// The performance benchmark (Docs/Performance.md). "-benchmark" on the command line, or
    /// "?benchmark" in the web page's address, skips the menus and starts a race on Junction: one
    /// player car on autopilot with its camera and HUD, six AI on Normal, a fixed random seed. From
    /// the green light it records <see cref="Seconds"/> of frames and logs one line,
    /// "BENCHMARK {json}": frame times, main thread time, draw calls, GC allocations, and in a
    /// development build the time of the main player loop stages. "-profile path.raw" in a
    /// development build also writes the Unity profiler's log for seconds 20 to 35 of the window.
    /// "-quality N" picks a quality level, "-seconds N" shortens the window. "-ablate a,b" switches
    /// parts of the frame off at the green light, to price them on the GPU, which WebGL cannot time:
    /// noshadows, noterrain, basemap or basemap=80 (terrain drawn from its base map beyond that),
    /// terrainqueue=2000 (the terrain drawn among the other opaques instead of after them),
    /// terrainerror=8 (heightmap pixel error), terrainnoshadow, lit (Simple Lit materials back on
    /// URP Lit, the look before the review), noparticles, nohud, nohdr, scale=0.5 (render scale).
    /// After the window it takes a 320x180 shot of the frame, logged as "BENCHSHOT i/n base64-jpeg"
    /// lines, to check that a switch didn't just stop drawing something.
    /// Desktop builds write the json and the shot next to the game and quit.
    /// </summary>
    public sealed class Benchmark : MonoBehaviour
    {
        public const float DefaultSeconds = 60f;
        float seconds = DefaultSeconds;
        string ablate = "";
        const float ProfileFrom = 20f, ProfileTo = 35f;
        const string RaceScene = "Junction";

        /// <summary>Counters: available in release players.</summary>
        static readonly string[] Counters =
        {
            "Main Thread", "SetPass Calls Count", "Draw Calls Count", "Batches Count", "Total Batches Count",
            "Triangles Count", "Vertices Count", "Shadow Casters Count", "GC Allocated In Frame", "GC Allocation In Frame Count",
        };

        /// <summary>Player loop stages: timed in development players only.</summary>
        static readonly string[] Markers =
        {
            "PlayerLoop", "FixedUpdate.PhysicsFixedUpdate", "FixedUpdate.ScriptRunBehaviourFixedUpdate",
            "Update.ScriptRunBehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate",
            "PreLateUpdate.ParticleSystemBeginUpdateAll", "PostLateUpdate.UpdateAudio",
            "PostLateUpdate.PlayerUpdateCanvases", "PostLateUpdate.FinishFrameRendering", "GC.Collect",
        };

        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        public static bool Requested => Environment.GetCommandLineArgs().Contains("-benchmark");

        readonly List<float> frames = new();
        readonly List<(string name, ProfilerRecorder recorder, ProfilerMarkerDataUnit unit)> recorders = new();
        readonly Dictionary<string, double> sums = new();
        RaceManager race;
        float startedAt = -1f;
        string profilePath;
        bool profiling, done;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Requested)
                return;
            RaceSetup.Players.Clear();
            RaceSetup.Players.Add(new PlayerSlot { index = 0 });
            RaceSetup.NoPlayers = false;
            RaceSetup.Autopilot = true;
            RaceSetup.Laps = 3;
            RaceSetup.Difficulty = 1;
            RaceSetup.AiCount = RaceSetup.AiCars;
            UnityEngine.Random.InitState(20261204);
            string quality = Arg("-quality");
            if (quality != null && int.TryParse(quality, out int level))
                QualitySettings.SetQualityLevel(Mathf.Clamp(level, 0, QualitySettings.names.Length - 1), true);

            var go = new GameObject("Benchmark");
            DontDestroyOnLoad(go);
            var bench = go.AddComponent<Benchmark>();
            bench.profilePath = Arg("-profile");
            if (float.TryParse(Arg("-seconds"), NumberStyles.Float, Invariant, out float s) && s > 5f)
                bench.seconds = s;
            bench.ablate = Arg("-ablate") ?? "";
            if (SceneManager.GetActiveScene().name != RaceScene)
                SceneManager.LoadScene(RaceScene);
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        void Update()
        {
            if (done)
                return;
            if (startedAt < 0f)
            {
                if (race == null)
                    race = FindAnyObjectByType<RaceManager>();
                if (race != null && race.Racing)
                    Begin();
                return;
            }

            float t = Time.unscaledTime - startedAt;
            frames.Add(Time.unscaledDeltaTime * 1000f);
            foreach (var (name, recorder, _) in recorders)
                sums[name] += recorder.LastValue;

            if (profilePath != null && Debug.isDebugBuild)
            {
                if (!profiling && t >= ProfileFrom && t < ProfileTo)
                {
                    Profiler.logFile = profilePath;
                    Profiler.enableBinaryLog = true;
                    Profiler.enabled = true;
                    profiling = true;
                }
                else if (profiling && t >= ProfileTo)
                {
                    StopProfiler();
                }
            }

            if (t >= seconds)
                Finish();
        }

        void Begin()
        {
            startedAt = Time.unscaledTime;
            Ablate();
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var byName = new Dictionary<string, ProfilerRecorderHandle>();
            foreach (var handle in handles)
            {
                var description = ProfilerRecorderHandle.GetDescription(handle);
                byName.TryAdd(description.Name, handle);
            }

            foreach (string name in Counters.Concat(Markers))
            {
                if (!byName.TryGetValue(name, out var handle))
                    continue;
                var recorder = new ProfilerRecorder(handle);
                recorder.Start();
                recorders.Add((name, recorder, ProfilerRecorderHandle.GetDescription(handle).UnitType));
                sums[name] = 0d;
            }
        }

        void Ablate()
        {
            foreach (string raw in ablate.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = raw.Trim().Split('=');
                var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                switch (parts[0])
                {
                    case "noshadows":
                        foreach (var light in FindObjectsByType<Light>())
                            light.shadows = LightShadows.None;
                        break;
                    case "noterrain":
                        foreach (var terrain in Terrain.activeTerrains)
                            terrain.drawHeightmap = false;
                        break;
                    case "basemap":
                        foreach (var terrain in Terrain.activeTerrains)
                            terrain.basemapDistance = parts.Length > 1 && float.TryParse(parts[1], NumberStyles.Float, Invariant, out float distance) ? distance : 0f;
                        break;
                    case "terrainqueue":
                        foreach (var terrain in Terrain.activeTerrains)
                            if (terrain.materialTemplate != null && parts.Length > 1 && int.TryParse(parts[1], out int queue))
                                terrain.materialTemplate = new Material(terrain.materialTemplate) { renderQueue = queue };
                        break;
                    case "terrainerror":
                        foreach (var terrain in Terrain.activeTerrains)
                            if (parts.Length > 1 && float.TryParse(parts[1], NumberStyles.Float, Invariant, out float error))
                                terrain.heightmapPixelError = error;
                        break;
                    case "terrainnoshadow":
                        foreach (var terrain in Terrain.activeTerrains)
                            terrain.shadowCastingMode = ShadowCastingMode.Off;
                        break;
                    case "lit":
                        var full = Shader.Find("Universal Render Pipeline/Lit");
                        var simple = Shader.Find("Universal Render Pipeline/Simple Lit");
                        foreach (var renderer in FindObjectsByType<Renderer>())
                            foreach (var material in renderer.sharedMaterials)
                                if (material != null && simple != null && full != null && material.shader == simple)
                                    material.shader = full;
                        break;
                    case "noparticles":
                        foreach (var particles in FindObjectsByType<ParticleSystemRenderer>(FindObjectsInactive.Include))
                            particles.enabled = false;
                        break;
                    case "nohud":
                        foreach (var canvas in FindObjectsByType<Canvas>())
                            canvas.enabled = false;
                        break;
                    case "nohdr":
                        if (urp != null) urp.supportsHDR = false;
                        break;
                    case "scale":
                        if (urp != null && parts.Length > 1 && float.TryParse(parts[1], NumberStyles.Float, Invariant, out float scale))
                            urp.renderScale = scale;
                        break;
                    default:
                        Debug.LogWarning("Benchmark: unknown ablation " + raw);
                        break;
                }
            }
        }

        void StopProfiler()
        {
            Profiler.enabled = false;
            Profiler.enableBinaryLog = false;
            Profiler.logFile = "";
            profiling = false;
        }

        void Finish()
        {
            done = true;
            if (profiling)
                StopProfiler();

            var sorted = frames.OrderBy(f => f).ToList();
            float Percentile(float p) => sorted[Mathf.Clamp(Mathf.CeilToInt(p * sorted.Count) - 1, 0, sorted.Count - 1)];
            float total = frames.Sum();
            var json = new StringBuilder("{");
            void Field(string key, object value) => json.Append(json.Length > 1 ? "," : "").Append('"').Append(key).Append("\":").Append(
                value is string s ? "\"" + s + "\"" : Convert.ToString(value, Invariant));
            Field("platform", Application.platform.ToString());
            Field("development", Debug.isDebugBuild ? 1 : 0);
            Field("quality", QualitySettings.names[QualitySettings.GetQualityLevel()]);
            Field("screen", $"{Screen.width}x{Screen.height}");
            Field("gpu", SystemInfo.graphicsDeviceName.Replace("\"", "'"));
            Field("ablate", ablate);
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline)
                Field("render_scale", pipeline.renderScale);
            Field("frames", frames.Count);
            Field("fps", Math.Round(frames.Count * 1000f / Mathf.Max(1f, total), 1));
            Field("ms_median", Math.Round(Percentile(0.5f), 2));
            Field("ms_p95", Math.Round(Percentile(0.95f), 2));
            Field("ms_p99", Math.Round(Percentile(0.99f), 2));
            Field("ms_max", Math.Round(sorted[sorted.Count - 1], 1));
            Field("frames_over_33ms", frames.Count(f => f > 33.4f));
            foreach (var (name, recorder, unit) in recorders)
            {
                double average = sums[name] / Mathf.Max(1, frames.Count);
                string key = name.Replace(' ', '_').Replace('.', '_');
                if (unit == ProfilerMarkerDataUnit.TimeNanoseconds)
                    Field(key + "_ms", Math.Round(average / 1e6, 3));
                else if (unit == ProfilerMarkerDataUnit.Bytes)
                    Field(key + "_kb", Math.Round(average / 1024d, 2));
                else
                    Field(key, Math.Round(average, 1));
                recorder.Dispose();
            }

            json.Append('}');
            Debug.Log("BENCHMARK " + json);
            StartCoroutine(Shot(json.ToString()));
        }

        IEnumerator Shot(string json)
        {
            yield return new WaitForEndOfFrame();
            var screen = ScreenCapture.CaptureScreenshotAsTexture();
            var target = RenderTexture.GetTemporary(320, 180, 0);
            Graphics.Blit(screen, target);
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var small = new Texture2D(320, 180, TextureFormat.RGB24, false);
            small.ReadPixels(new Rect(0, 0, 320, 180), 0, 0);
            small.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            byte[] jpeg = small.EncodeToJPG(70);
            Destroy(screen);
            Destroy(small);
            // Chrome cuts console lines at 4096 characters, so the shot goes out in pieces.
            string base64 = Convert.ToBase64String(jpeg);
            const int Piece = 2000;
            int pieces = (base64.Length + Piece - 1) / Piece;
            for (int i = 0; i < pieces; i++)
                Debug.Log($"BENCHSHOT {i + 1}/{pieces} {base64.Substring(i * Piece, Mathf.Min(Piece, base64.Length - i * Piece))}");

            if (Application.platform != RuntimePlatform.WebGLPlayer && !Application.isEditor)
            {
                string folder = Path.GetDirectoryName(Application.dataPath) ?? ".";
                string stamp = $"benchmark_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}";
                File.WriteAllText(Path.Combine(folder, stamp + ".json"), json);
                File.WriteAllBytes(Path.Combine(folder, stamp + ".jpg"), jpeg);
                Application.Quit();
            }
        }

        void OnDestroy()
        {
            foreach (var (_, recorder, _) in recorders)
                recorder.Dispose();
        }
    }
}
