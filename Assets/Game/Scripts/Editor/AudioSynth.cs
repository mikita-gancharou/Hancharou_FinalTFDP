using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Racing.EditorTools
{
    /// <summary>
    /// Writes the game's placeholder sounds as WAV files: engine loops from harmonics, noise
    /// loops for tyres, gravel and wind, and one-shots. Offline synthesis, so the browser only
    /// plays samples (GDD §13.1). Deterministic: the same files every run.
    /// </summary>
    static class AudioSynth
    {
        const int Rate = 22050;
        public const string Folder = "Assets/Game/Audio/Generated";

        public static AudioClip Clip(string name) => AssetDatabase.LoadAssetAtPath<AudioClip>($"{Folder}/{name}.wav");

        public static void WriteAll()
        {
            Directory.CreateDirectory(Folder);
            var rng = new System.Random(7);

            Write("engine_four", Engine(100f, new[] { 1f, 0.55f, 0.4f, 0.22f, 0.15f, 0.08f }, 0.08f, 0f, rng), true);
            Write("engine_v8", Engine(100f, new[] { 1f, 0.7f, 0.35f, 0.3f, 0.12f, 0.06f }, 0.1f, 0.45f, rng), true);
            Write("engine_low", Engine(80f, new[] { 1f, 0.8f, 0.5f, 0.2f, 0.1f }, 0.12f, 0.2f, rng), true);
            Write("skid", Skid(rng), true);
            Write("gravel", Gravel(rng), true);
            Write("wind", Wind(rng), true);
            Write("impact", Impact(rng), false);
            Write("scrape", Scrape(rng), false);
            Write("explosion", Explosion(rng), false);
            Write("rocket", Whoosh(rng, 1.0f, 300f, 1400f), false);
            Write("nitro", Whoosh(rng, 0.8f, 600f, 2500f), false);
            Write("pickup", Chime(new[] { 880f, 1320f }, 0.35f), false);
            Write("beep_low", Tone(440f, 0.25f), false);
            Write("beep_high", Tone(880f, 0.6f), false);
            Write("horn", Horn(), false);
            Write("bell", Bell(), true);
            AssetDatabase.Refresh();
        }

        static float[] Engine(float f0, float[] harmonics, float noise, float burble, System.Random rng)
        {
            // One second holds a whole number of cycles of every partial, so the loop is seamless.
            var data = new float[Rate];
            float lowNoise = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                float s = 0f;
                for (int h = 0; h < harmonics.Length; h++)
                    s += harmonics[h] * Mathf.Sin(2f * Mathf.PI * f0 * (h + 1) * t + h * 0.7f);
                // Firing pulses: a sharpened envelope at the firing rate.
                float pulse = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * f0 * t), 3f);
                s *= 0.6f + 0.6f * pulse;
                if (burble > 0f)
                    s += burble * Mathf.Sin(2f * Mathf.PI * f0 * 0.5f * t) * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 3f * t));
                lowNoise += ((float)rng.NextDouble() * 2f - 1f - lowNoise) * 0.2f;
                s += lowNoise * noise * 4f * pulse;
                data[i] = s;
            }

            return Normalize(data, 0.8f);
        }

        static float[] Skid(System.Random rng)
        {
            var data = new float[Rate];
            float a = 0f, b = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                float n = (float)rng.NextDouble() * 2f - 1f;
                a += (n - a) * 0.35f;
                b += (a - b) * 0.35f;
                float band = a - b;
                float squeal = Mathf.Sin(2f * Mathf.PI * 920f * t + 2f * Mathf.Sin(2f * Mathf.PI * 7f * t)) * 0.5f;
                data[i] = band * 1.5f + squeal * (0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 3f * t));
            }

            return Normalize(Loop(data), 0.7f);
        }

        static float[] Gravel(System.Random rng)
        {
            var data = new float[Rate];
            float lp = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float n = (float)rng.NextDouble() * 2f - 1f;
                lp += (n - lp) * 0.15f;
                float crack = rng.NextDouble() < 0.004 ? ((float)rng.NextDouble() * 2f - 1f) * 3f : 0f;
                data[i] = lp * 2f + crack;
            }

            // Smear the crackles a little.
            for (int i = 1; i < data.Length; i++)
                data[i] = data[i] * 0.7f + data[i - 1] * 0.3f;
            return Normalize(Loop(data), 0.7f);
        }

        static float[] Wind(System.Random rng)
        {
            var data = new float[Rate * 2];
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                float n = (float)rng.NextDouble() * 2f - 1f;
                lp += (n - lp) * 0.05f;
                lp2 += (lp - lp2) * 0.08f;
                data[i] = lp2 * (0.7f + 0.3f * Mathf.Sin(2f * Mathf.PI * 0.5f * t));
            }

            return Normalize(Loop(data), 0.6f);
        }

        static float[] Impact(System.Random rng)
        {
            int n = (int)(Rate * 0.45f);
            var data = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Exp(-t * 14f);
                float noise = (float)rng.NextDouble() * 2f - 1f;
                lp += (noise - lp) * 0.3f;
                data[i] = env * (Mathf.Sin(2f * Mathf.PI * (70f - 30f * t) * t) * 1.2f + lp * 1.4f);
            }

            return Normalize(data, 0.9f);
        }

        static float[] Scrape(System.Random rng)
        {
            int n = (int)(Rate * 0.5f);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Exp(-t * 6f) * Mathf.Min(1f, t * 200f);
                float noise = (float)rng.NextDouble() * 2f - 1f;
                float ring = Mathf.Sin(2f * Mathf.PI * 1830f * t) * 0.4f + Mathf.Sin(2f * Mathf.PI * 2710f * t) * 0.3f + Mathf.Sin(2f * Mathf.PI * 3420f * t) * 0.2f;
                data[i] = env * (noise * 0.5f + ring);
            }

            return Normalize(data, 0.7f);
        }

        static float[] Explosion(System.Random rng)
        {
            int n = (int)(Rate * 1.6f);
            var data = new float[n];
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Exp(-t * 2.5f) * Mathf.Min(1f, t * 400f);
                float noise = (float)rng.NextDouble() * 2f - 1f;
                lp += (noise - lp) * 0.12f;
                lp2 += (lp - lp2) * 0.1f;
                data[i] = env * (lp * 1.5f + lp2 * 4f + Mathf.Sin(2f * Mathf.PI * 45f * t) * Mathf.Exp(-t * 4f));
            }

            return Normalize(data, 0.95f);
        }

        static float[] Whoosh(System.Random rng, float seconds, float from, float to)
        {
            int n = (int)(Rate * seconds);
            var data = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float k = t / seconds;
                float cutoff = Mathf.Lerp(from, to, k) / Rate;
                float noise = (float)rng.NextDouble() * 2f - 1f;
                lp += (noise - lp) * Mathf.Clamp01(cutoff * 6f);
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(k)) * Mathf.Min(1f, t * 50f);
                data[i] = lp * env;
            }

            return Normalize(data, 0.8f);
        }

        static float[] Chime(float[] notes, float seconds)
        {
            int n = (int)(Rate * seconds);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                int note = Mathf.Min(notes.Length - 1, (int)(t / seconds * notes.Length));
                float local = t - note * seconds / notes.Length;
                data[i] = Mathf.Sin(2f * Mathf.PI * notes[note] * t) * Mathf.Exp(-local * 12f);
            }

            return Normalize(data, 0.6f);
        }

        static float[] Tone(float frequency, float seconds)
        {
            int n = (int)(Rate * seconds);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Min(1f, t * 200f) * Mathf.Min(1f, (seconds - t) * 30f);
                data[i] = env * (Mathf.Sin(2f * Mathf.PI * frequency * t) + 0.3f * Mathf.Sin(4f * Mathf.PI * frequency * t));
            }

            return Normalize(data, 0.6f);
        }

        static float[] Horn()
        {
            int n = (int)(Rate * 1.4f);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Min(1f, t * 20f) * Mathf.Min(1f, (1.4f - t) * 8f);
                float s = 0f;
                foreach (float f in new[] { 311f, 370f, 466f })
                    for (int h = 1; h <= 4; h++)
                        s += Mathf.Sin(2f * Mathf.PI * f * h * t) / h;
                data[i] = env * s;
            }

            return Normalize(data, 0.7f);
        }

        static float[] Bell()
        {
            var data = new float[Rate];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                float local = t % 0.5f;
                float env = Mathf.Exp(-local * 9f);
                data[i] = env * (Mathf.Sin(2f * Mathf.PI * 1250f * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * 2720f * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * 4100f * t));
            }

            return Normalize(data, 0.5f);
        }

        /// <summary>Crossfades the tail into the head so a noise loop has no click.</summary>
        static float[] Loop(float[] data)
        {
            int fade = data.Length / 10;
            int length = data.Length - fade;
            var result = new float[length];
            Array.Copy(data, result, length);
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                result[i] = data[i] * k + data[length + i] * (1f - k);
            }

            return result;
        }

        static float[] Normalize(float[] data, float peak)
        {
            float max = 1e-6f;
            foreach (float v in data) max = Mathf.Max(max, Mathf.Abs(v));
            for (int i = 0; i < data.Length; i++) data[i] = data[i] / max * peak;
            return data;
        }

        static void Write(string name, float[] samples, bool loop)
        {
            string path = $"{Folder}/{name}.wav";
            using (var stream = new FileStream(path, FileMode.Create))
            using (var writer = new BinaryWriter(stream))
            {
                int bytes = samples.Length * 2;
                writer.Write(new[] { 'R', 'I', 'F', 'F' });
                writer.Write(36 + bytes);
                writer.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(Rate);
                writer.Write(Rate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(new[] { 'd', 'a', 't', 'a' });
                writer.Write(bytes);
                foreach (float s in samples)
                    writer.Write((short)Mathf.Clamp(Mathf.RoundToInt(s * 32767f), -32768, 32767));
            }

            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is AudioImporter importer)
            {
                var settings = importer.defaultSampleSettings;
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.6f;
                importer.defaultSampleSettings = settings;
                importer.forceToMono = true;
                importer.SaveAndReimport();
            }
        }
    }
}
