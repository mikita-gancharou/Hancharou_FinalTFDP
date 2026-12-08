using System;
using UnityEngine;

namespace Racing.Track
{
    /// <summary>
    /// A road's centre line, sampled every couple of metres: positions, directions, widths,
    /// banking, distance along the road and the fastest sensible speed at each sample. The
    /// track builder bakes it; racing code asks it where a car is and what lies ahead.
    /// </summary>
    [Serializable]
    public sealed class TrackPath
    {
        public bool closed = true;
        public Vector3[] points = Array.Empty<Vector3>();
        public Vector3[] tangents = Array.Empty<Vector3>();
        public float[] widths = Array.Empty<float>();

        [Tooltip("Degrees; positive lowers the right edge, as on a right-hand berm.")]
        public float[] banks = Array.Empty<float>();

        public float[] distances = Array.Empty<float>();

        [Tooltip("Metres per second a good driver can carry at each sample on the racing line, braking for what comes next.")]
        public float[] maxSpeeds = Array.Empty<float>();

        [Tooltip("Metres per second the corner at each sample allows on the racing line for a grip of 0.92, without braking for what comes next: a driver adds his own car's braking.")]
        public float[] cornerSpeeds = Array.Empty<float>();

        [Tooltip("The racing line: metres right of the centre a fast driver runs at each sample. Empty means the centre.")]
        public float[] line = Array.Empty<float>();

        public byte[] surfaces = Array.Empty<byte>();
        public float length;

        public int Count => points.Length;

        public float Wrap(float distance) => closed ? Mathf.Repeat(distance, length) : Mathf.Clamp(distance, 0f, length);

        /// <summary>Index of the sample at or before a distance.</summary>
        public int IndexAt(float distance)
        {
            distance = Wrap(distance);
            int low = 0, high = distances.Length - 1;
            while (low < high)
            {
                int mid = (low + high + 1) >> 1;
                if (distances[mid] <= distance) low = mid;
                else high = mid - 1;
            }

            return low;
        }

        int Next(int index) => closed ? (index + 1) % Count : Mathf.Min(index + 1, Count - 1);

        float SegmentLength(int index)
        {
            int next = Next(index);
            if (next == index)
                return 0f;
            return next == 0 ? length - distances[index] : distances[next] - distances[index];
        }

        public Vector3 PositionAt(float distance)
        {
            int i = IndexAt(distance);
            float t = Fraction(i, distance);
            return Vector3.Lerp(points[i], points[Next(i)], t);
        }

        public Vector3 TangentAt(float distance)
        {
            int i = IndexAt(distance);
            float t = Fraction(i, distance);
            return Vector3.Slerp(tangents[i], tangents[Next(i)], t).normalized;
        }

        public float WidthAt(float distance)
        {
            int i = IndexAt(distance);
            return Mathf.Lerp(widths[i], widths[Next(i)], Fraction(i, distance));
        }

        public float MaxSpeedAt(float distance)
        {
            int i = IndexAt(distance);
            return maxSpeeds.Length == 0 ? 50f : Mathf.Lerp(maxSpeeds[i], maxSpeeds[Next(i)], Fraction(i, distance));
        }

        /// <summary>
        /// The fastest a car at <paramref name="distance"/> may go and still make every corner up
        /// to <paramref name="horizon"/> metres ahead, each taken at its <see cref="cornerSpeeds"/>
        /// times <paramref name="scale"/>, braking at <paramref name="decel"/> m/s² from
        /// <paramref name="delay"/> metres on. <paramref name="scanned"/> is how far it looked: on
        /// an open path, the joker, it stops at the end. Without corner speeds, the baked profile.
        /// </summary>
        public float SpeedFor(float distance, float scale, float decel, float delay, float horizon, out float scanned)
        {
            if (cornerSpeeds.Length != Count || Count == 0)
            {
                scanned = horizon;
                return MaxSpeedAt(distance) * scale;
            }

            int i = IndexAt(distance);
            float travelled = distances[i] - Wrap(distance);
            float best = float.MaxValue;
            for (int k = 0; k < Count && travelled < horizon; k++)
            {
                float corner = cornerSpeeds[i] * scale;
                float room = Mathf.Max(0f, travelled - delay);
                best = Mathf.Min(best, Mathf.Sqrt(corner * corner + 2f * decel * room));
                int next = Next(i);
                if (next == i)
                    break;
                travelled += next == 0 ? length - distances[i] : distances[next] - distances[i];
                i = next;
            }

            scanned = travelled;
            return best;
        }

        /// <summary>The racing line at a distance, in metres right of the centre.</summary>
        public float LineAt(float distance)
        {
            if (line.Length == 0)
                return 0f;
            int i = IndexAt(distance);
            return Mathf.Lerp(line[i], line[Next(i)], Fraction(i, distance));
        }

        public byte SurfaceAt(float distance) => surfaces.Length == 0 ? (byte)0 : surfaces[IndexAt(distance)];

        float Fraction(int index, float distance)
        {
            float segment = SegmentLength(index);
            return segment <= 1e-4f ? 0f : Mathf.Clamp01((Wrap(distance) - distances[index]) / segment);
        }

        /// <summary>Flat right-hand direction of the road at a distance.</summary>
        public Vector3 RightAt(float distance) => Right(TangentAt(distance));

        public static Vector3 Right(Vector3 tangent)
        {
            Vector3 right = Vector3.Cross(Vector3.up, tangent);
            return right.sqrMagnitude > 1e-6f ? right.normalized : Vector3.right;
        }

        /// <summary>
        /// Distance along the road of the point nearest to a position, searched within a window
        /// around a hint so the two levels of a figure eight never get mixed up. Also returns the
        /// signed sideways offset (right positive) and the squared 3D distance to the line.
        /// </summary>
        public float Nearest(Vector3 position, float hint, float window, out float lateral, out float sqrDistance)
        {
            int count = Count;
            int first, steps;
            if (window <= 0f || window * 2f >= length)
            {
                first = 0;
                steps = closed ? count : count - 1;
            }
            else
            {
                first = IndexAt(hint - window);
                int last = IndexAt(hint + window);
                steps = last - first;
                if (steps < 0)
                    steps += closed ? count : 0;
                steps = Mathf.Max(1, steps + 1);
                if (!closed)
                {
                    first = IndexAt(Mathf.Max(0f, hint - window));
                    steps = Mathf.Max(1, IndexAt(Mathf.Min(length, hint + window)) - first + 1);
                }
            }

            float best = float.MaxValue;
            float bestDistance = 0f;
            int bestIndex = first;
            for (int k = 0; k < steps; k++)
            {
                int i = (first + k) % count;
                int j = Next(i);
                if (j == i)
                    continue;
                Vector3 a = points[i];
                Vector3 ab = points[j] - a;
                float t = Mathf.Clamp01(Vector3.Dot(position - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                float sqr = (a + ab * t - position).sqrMagnitude;
                if (sqr < best)
                {
                    best = sqr;
                    bestIndex = i;
                    bestDistance = distances[i] + SegmentLength(i) * t;
                }
            }

            bestDistance = Wrap(bestDistance);
            Vector3 centre = PositionAt(bestDistance);
            lateral = Vector3.Dot(position - centre, Right(tangents[bestIndex]));
            sqrDistance = best;
            return bestDistance;
        }

        /// <summary>Signed distance from a to b along a closed road, in -length/2..length/2.</summary>
        public float Delta(float from, float to)
        {
            float delta = to - from;
            if (!closed)
                return delta;
            if (delta > length * 0.5f) delta -= length;
            else if (delta < -length * 0.5f) delta += length;
            return delta;
        }
    }
}
