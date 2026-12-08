using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;

namespace Racing.EditorTools
{
    /// <summary>
    /// Reads a profiler log written by the benchmark (-profile path.raw) and writes a markdown
    /// table: main-thread markers by self and total time per frame, and the render counters.
    /// Batch: Unity -batchmode -projectPath . -executeMethod Racing.EditorTools.ProfileReport.Run
    ///        -profileRaw Builds/Profile/bench.raw -profileOut Builds/Profile/bench.md
    /// </summary>
    public static class ProfileReport
    {
        sealed class Stat
        {
            public double self, total;
            public long calls;
        }

        static readonly string[] Counters =
        {
            "SetPass Calls Count", "Draw Calls Count", "Batches Count", "Triangles Count", "Vertices Count",
            "Shadow Casters Count", "Visible Skinned Meshes Count", "GC Allocated In Frame", "GC Allocation In Frame Count",
        };

        public static void Run()
        {
            string raw = Arg("-profileRaw"), output = Arg("-profileOut");
            bool ok = raw != null && output != null && Write(raw, output);
            if (Application.isBatchMode)
                EditorApplication.Exit(ok ? 0 : 1);
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        public static bool Write(string raw, string output)
        {
            if (!ProfilerDriver.LoadProfile(raw, false))
            {
                Debug.LogError($"ProfileReport: can't load {raw}");
                return false;
            }

            var stats = new Dictionary<string, Stat>();
            var allocs = new Dictionary<string, long>();
            var counters = Counters.ToDictionary(c => c, _ => 0d);
            int frames = 0;
            double frameMs = 0d;
            var frameTimes = new List<float>();
            for (int frame = ProfilerDriver.firstFrameIndex; frame <= ProfilerDriver.lastFrameIndex; frame++)
            {
                using var view = ProfilerDriver.GetRawFrameDataView(frame, 0);
                if (view == null || !view.valid || view.sampleCount == 0)
                    continue;
                frames++;
                frameMs += view.frameTimeMs;
                frameTimes.Add(view.frameTimeMs);
                var open = new HashSet<string>();
                int i = 0;
                while (i < view.sampleCount)
                    i = Walk(view, i, stats, open, allocs, "(root)");
                foreach (string counter in Counters)
                {
                    int id = view.GetMarkerId(counter);
                    if (id != FrameDataView.invalidMarkerId)
                        counters[counter] += view.GetCounterValueAsDouble(id);
                }
            }

            if (frames == 0)
            {
                Debug.LogError("ProfileReport: no frames");
                return false;
            }

            var inv = CultureInfo.InvariantCulture;
            var md = new StringBuilder();
            frameTimes.Sort();
            md.AppendLine($"# Profile: {Path.GetFileName(raw)}");
            md.AppendLine();
            md.AppendLine(string.Format(inv, "{0} frames, frame time {1:0.00} ms on average, median {2:0.00} ms, p95 {3:0.00} ms.",
                frames, frameMs / frames, frameTimes[frameTimes.Count / 2], frameTimes[(int)(frameTimes.Count * 0.95f)]));
            md.AppendLine();
            md.AppendLine("## Render counters, per frame");
            md.AppendLine();
            foreach (var pair in counters)
                md.AppendLine(string.Format(inv, "- {0}: {1:0.0}", pair.Key, pair.Value / frames));
            md.AppendLine();
            md.AppendLine("## GC allocations by caller, per frame");
            md.AppendLine();
            foreach (var pair in allocs.OrderByDescending(p => p.Value).Take(20))
                md.AppendLine(string.Format(inv, "- {0}: {1:0.00}", pair.Key, (double)pair.Value / frames));
            Table(md, "Main thread by self time", stats.OrderByDescending(p => p.Value.self).Take(45), frames, inv);
            Table(md, "Main thread by total time", stats.OrderByDescending(p => p.Value.total).Take(45), frames, inv);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)) ?? ".");
            File.WriteAllText(output, md.ToString());
            Debug.Log($"ProfileReport: {frames} frames -> {output}");
            return true;
        }

        static void Table(StringBuilder md, string title, IEnumerable<KeyValuePair<string, Stat>> rows, int frames, IFormatProvider inv)
        {
            md.AppendLine();
            md.AppendLine("## " + title);
            md.AppendLine();
            md.AppendLine("| Marker | Self ms/frame | Total ms/frame | Calls/frame |");
            md.AppendLine("|---|---:|---:|---:|");
            foreach (var (name, stat) in rows)
                md.AppendLine(string.Format(inv, "| {0} | {1:0.000} | {2:0.000} | {3:0.0} |", name.Replace("|", "/"),
                    stat.self / frames, stat.total / frames, (double)stat.calls / frames));
        }

        /// <summary>Visits sample i and its subtree; returns the index after it. Recursion counts total time once.</summary>
        static int Walk(RawFrameDataView view, int i, Dictionary<string, Stat> stats, HashSet<string> open,
            Dictionary<string, long> allocs, string parent)
        {
            string name = view.GetSampleName(i);
            if (name == "GC.Alloc")
                allocs[parent] = (allocs.TryGetValue(parent, out long n) ? n : 0) + 1;
            float time = view.GetSampleTimeMs(i);
            int children = view.GetSampleChildrenCount(i);
            bool outer = open.Add(name);
            float childTime = 0f;
            int next = i + 1;
            for (int c = 0; c < children && next < view.sampleCount; c++)
            {
                childTime += view.GetSampleTimeMs(next);
                next = Walk(view, next, stats, open, allocs, name);
            }

            if (outer)
                open.Remove(name);
            if (!stats.TryGetValue(name, out var stat))
                stats[name] = stat = new Stat();
            stat.self += Mathf.Max(0f, time - childTime);
            if (outer)
                stat.total += time;
            stat.calls++;
            return next;
        }
    }
}
