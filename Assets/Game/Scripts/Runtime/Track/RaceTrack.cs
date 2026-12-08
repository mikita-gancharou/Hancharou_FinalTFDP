using UnityEngine;

namespace Racing.Track
{
    public enum RoadSurface : byte
    {
        Asphalt,
        Gravel,
        Concrete,
        Water,
    }

    /// <summary>
    /// The circuit as racing code sees it: the main loop (distance 0 is the start line), the
    /// joker branch and where it leaves and rejoins, the level crossing and where crates may
    /// land. Built by the track builder; read by race rules, AI and respawns.
    /// </summary>
    public sealed class RaceTrack : MonoBehaviour
    {
        public string displayName = "Junction";
        public TrackPath main = new();
        public TrackPath joker = new() { closed = false };

        [Tooltip("Main-loop distances where the joker leaves and rejoins.")]
        public float jokerSplit;
        public float jokerMerge;

        [Tooltip("Joker distances of the repair zone.")]
        public float repairFrom;
        public float repairTo;

        [Min(2)] public int checkpoints = 8;

        [Tooltip("Main-loop distance of the level crossing.")]
        public float crossingDistance;

        public TrainCrossing train;

        [Tooltip("Main-loop distances where the show may drop crates.")]
        public float[] dropZones = { };

        public float Length => main.length;

        /// <summary>Main-loop distance a car on the joker counts as, so positions stay honest inside it.</summary>
        public float JokerToMain(float jokerDistance)
        {
            float span = main.Delta(jokerSplit, jokerMerge);
            if (span < 0f) span += main.length;
            return main.Wrap(jokerSplit + jokerDistance / Mathf.Max(1f, joker.length) * span);
        }

        public bool HasJoker => joker != null && joker.Count > 1;

        /// <summary>Grid slot pose behind the start line: two staggered columns.</summary>
        public Pose GridSlot(int slot)
        {
            float back = 12f + slot / 2 * 9f + (slot % 2) * 4.5f;
            float side = slot % 2 == 0 ? -3.2f : 3.2f;
            float distance = main.Wrap(-back);
            Vector3 tangent = main.TangentAt(distance);
            Vector3 flat = new Vector3(tangent.x, 0f, tangent.z).normalized;
            Vector3 position = main.PositionAt(distance) + TrackPath.Right(tangent) * side + Vector3.up * 0.7f;
            return new Pose(position, Quaternion.LookRotation(flat, Vector3.up));
        }

        /// <summary>A pose on the road for a respawn: on the centre line near a distance, facing along it.</summary>
        public Pose RoadPose(TrackPath path, float distance, float lateral)
        {
            Vector3 tangent = path.TangentAt(distance);
            Vector3 flat = new Vector3(tangent.x, 0f, tangent.z).normalized;
            float half = path.WidthAt(distance) * 0.5f - 2f;
            lateral = Mathf.Clamp(lateral, -half, half);
            Vector3 position = path.PositionAt(distance) + TrackPath.Right(tangent) * lateral + Vector3.up * 1.2f;
            return new Pose(position, Quaternion.LookRotation(flat, Vector3.up));
        }

        void OnDrawGizmos()
        {
            DrawPath(main, new Color(1f, 0.8f, 0.2f));
            DrawPath(joker, new Color(0.3f, 0.7f, 1f));
        }

        static void DrawPath(TrackPath path, Color color)
        {
            if (path == null || path.Count < 2)
                return;
            Gizmos.color = color;
            for (int i = 0; i + 1 < path.Count; i += 2)
                Gizmos.DrawLine(path.points[i], path.points[i + 1]);
        }
    }
}
