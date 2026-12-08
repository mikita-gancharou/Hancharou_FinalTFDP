using System;
using Racing.Combat;
using Racing.Driving;
using Racing.Players;
using Racing.Track;
using UnityEngine;

namespace Racing.Race
{
    /// <summary>
    /// One car's race: where it is on the circuit, laps, times, the joker, wrong way, and putting
    /// it back on the road when it is off, upside down or wrecked. Progress is the distance
    /// along the main loop, searched near the last one so the two levels of the figure eight
    /// never get mixed up; on the joker it maps onto the main loop by distance.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class RaceCar : MonoBehaviour
    {
        const float SearchWindow = 35f;
        const float OffTrackMargin = 7f;
        const float OffTrackSeconds = 1.2f;
        const float FlippedSeconds = 2f;
        const float WrongWaySeconds = 1.5f;

        /// <summary>
        /// After a respawn the car is a ghost for this long, and on until it no longer overlaps
        /// another car: it passes through the others and blinks. It comes back stopped on the
        /// racing line, and in the 16:43 playtest a player at 100 km/h ran straight into one.
        /// </summary>
        const float GhostSeconds = 3f;

        public string driverName = "Driver";
        public Color color = Color.white;

        [Tooltip("Local player index, or -1 for AI.")]
        public int playerIndex = -1;

        public RaceTrack track;
        public RaceManager race;

        public CarController Car { get; private set; }
        public CarDamage Damage { get; private set; }
        public CarNitro Nitro { get; private set; }
        public CarItems Items { get; private set; }
        public CarEffects Effects { get; private set; }
        public RaceDriver Driver { get; private set; }

        public bool IsPlayer => playerIndex >= 0;

        public float Distance { get; private set; }
        public bool OnJoker { get; private set; }
        public float JokerDistance { get; private set; }
        public bool JokerTaken { get; private set; }
        public float Lateral { get; private set; }
        public int LapsCompleted { get; private set; } = -1;
        public int Position { get; set; } = 1;
        public bool Finished { get; private set; }
        public float FinishTime { get; private set; }
        public float BestLap { get; private set; } = float.PositiveInfinity;
        public float LastLap { get; private set; }
        public float LapStart { get; private set; }
        public float Penalty { get; private set; }
        public int Takedowns { get; set; }
        public bool WrongWay { get; private set; }
        public bool Frozen { get; set; }

        /// <summary>Just respawned: no contact with other cars (weapons and the track still hit it).</summary>
        public bool Ghost { get; private set; }

        /// <summary>Distance along the main loop, counting laps; negative on the grid.</summary>
        public float Progress => LapsCompleted * track.Length + Distance;

        public int CurrentLap => Mathf.Clamp(LapsCompleted + 1, 1, Mathf.Max(1, race != null ? race.Laps : 1));

        public string AlertText { get; private set; }
        public Color AlertColor { get; private set; }
        public float AlertUntil { get; private set; }

        public event Action<RaceCar> OnRespawned;
        public event Action<RaceCar> OnLapCompleted;

        float mainDistance;
        float previous;
        uint checkpointMask = uint.MaxValue;
        float offTrack, flipped, wrongWay, wrecked;
        bool respawnRequested;
        float lastRespawn = -10f;
        float ghostUntil;
        Collider[] solids;
        Renderer[] looks;

        public void Init(RaceManager raceManager, RaceTrack raceTrack, IDriverInput source, IDriverInput autopilot)
        {
            race = raceManager;
            track = raceTrack;
            Car = GetComponent<CarController>();
            Damage = GetComponent<CarDamage>();
            Nitro = GetComponent<CarNitro>();
            Items = GetComponent<CarItems>();
            Effects = GetComponent<CarEffects>();
            Driver = new RaceDriver(this, source, autopilot);
            Car.Driver = Driver;

            mainDistance = track.main.Nearest(transform.position, 0f, 0f, out float lateral, out _);
            Lateral = lateral;
            Distance = previous = mainDistance;

            if (Damage != null)
                Damage.OnWrecked += (_, attacker) =>
                {
                    Alert("WRECKED", new Color(1f, 0.3f, 0.2f), 3f);
                    if (attacker != null && attacker.TryGetComponent(out RaceCar killer))
                    {
                        killer.Takedowns++;
                        killer.Nitro?.Add(0.35f);
                        killer.Alert("TAKEDOWN!", new Color(1f, 0.75f, 0.1f), 2.5f);
                    }
                };
            if (Nitro != null)
            {
                Nitro.OnLanding += air =>
                {
                    if (air > 0f) Alert("CLEAN LANDING +NITRO", new Color(0.4f, 0.9f, 1f), 1.5f);
                    else Alert("HARD LANDING", new Color(1f, 0.5f, 0.2f), 1.5f);
                };
                Nitro.OnBadLanding += damage => Damage?.DamageChassis(damage);
            }
        }

        public void Alert(string text, Color color, float seconds)
        {
            AlertText = text;
            AlertColor = color;
            AlertUntil = Time.time + seconds;
        }

        /// <summary>Why the last respawn happened and where the car was, for logs and tests.</summary>
        public string RespawnReason { get; private set; } = "";
        public Vector3 RespawnedFrom { get; private set; }

        string requestReason = "asked";

        public void RequestRespawn(string reason = "asked")
        {
            respawnRequested = true;
            requestReason = reason;
        }

        /// <summary>Joker penalty and finish order are decided by the race.</summary>
        public void Finish(float raceTime, float penalty)
        {
            if (Finished)
                return;
            Finished = true;
            Penalty = penalty;
            FinishTime = raceTime + penalty;
        }

        /// <summary>Called by the race every physics step.</summary>
        public void Tick(float raceTime, bool racing, float dt)
        {
            if (track == null)
                return;

            Track();
            Laps(raceTime, racing);
            if (Ghost)
                Haunt();

            if (!racing || Frozen)
                return;

            WatchWrongWay(dt);
            WatchRecovery(dt);
        }

        void Track()
        {
            Vector3 position = transform.position;
            var main = track.main;
            float sqr;

            if (!OnJoker)
            {
                float d = main.Nearest(position, mainDistance, SearchWindow, out float lateral, out sqr);
                if (track.HasJoker && main.Delta(track.jokerSplit, d) > -5f && main.Delta(track.jokerSplit, d) < 70f)
                {
                    float j = track.joker.Nearest(position, 0f, 80f, out float jokerLateral, out float jokerSqr);
                    if (jokerSqr < sqr && Mathf.Abs(lateral) > main.WidthAt(d) * 0.5f)
                    {
                        OnJoker = true;
                        JokerDistance = j;
                        Lateral = jokerLateral;
                    }
                }

                if (!OnJoker)
                {
                    mainDistance = d;
                    Lateral = lateral;
                }
            }

            if (OnJoker)
            {
                var joker = track.joker;
                float j = joker.Nearest(position, JokerDistance, SearchWindow, out float lateral, out sqr);
                JokerDistance = j;
                Lateral = lateral;
                if (j > joker.length * 0.6f)
                    JokerTaken = true;

                bool nearEnd = j > joker.length - 30f;
                bool nearStart = j < 20f;
                if (nearEnd || nearStart)
                {
                    float hint = nearEnd ? track.jokerMerge : track.jokerSplit;
                    float d = main.Nearest(position, hint, 45f, out float mainLateral, out float mainSqr);
                    if (mainSqr < sqr && Mathf.Abs(mainLateral) < main.WidthAt(d) * 0.5f)
                    {
                        OnJoker = false;
                        mainDistance = d;
                        Lateral = mainLateral;
                    }
                }
            }

            Distance = OnJoker ? track.JokerToMain(JokerDistance) : mainDistance;
        }

        void Laps(float raceTime, bool racing)
        {
            float length = track.Length;
            int checkpoint = Mathf.Clamp((int)(Distance / length * track.checkpoints), 0, track.checkpoints - 1);
            uint full = track.checkpoints >= 32 ? uint.MaxValue : (1u << track.checkpoints) - 1u;

            if (previous > length * 0.75f && Distance < length * 0.25f)
            {
                if ((checkpointMask & full) == full)
                {
                    LapsCompleted++;
                    if (LapsCompleted >= 1 && (race == null || !race.Finished))
                    {
                        LastLap = raceTime - LapStart;
                        BestLap = Mathf.Min(BestLap, LastLap);
                    }

                    LapStart = raceTime;
                    if (racing)
                        OnLapCompleted?.Invoke(this);
                }

                checkpointMask = 0u;
            }
            else if (previous < length * 0.25f && Distance > length * 0.75f)
            {
                LapsCompleted--;
                checkpointMask = full;
            }

            checkpointMask |= 1u << checkpoint;
            previous = Distance;
        }

        TrackPath CurrentPath => OnJoker ? track.joker : track.main;
        float CurrentPathDistance => OnJoker ? JokerDistance : mainDistance;

        void WatchWrongWay(float dt)
        {
            Vector3 velocity = Car.Body.linearVelocity;
            float along = Vector3.Dot(velocity, CurrentPath.TangentAt(CurrentPathDistance));
            if (along < -2f) wrongWay += dt;
            else if (along > 1f) wrongWay = 0f;
            WrongWay = wrongWay > WrongWaySeconds;
        }

        void WatchRecovery(float dt)
        {
            var path = CurrentPath;
            float d = CurrentPathDistance;
            Vector3 centre = path.PositionAt(d);
            float half = path.WidthAt(d) * 0.5f;
            bool off = Mathf.Abs(Lateral) > half + OffTrackMargin || transform.position.y < centre.y - 6f;
            offTrack = off ? offTrack + dt : 0f;

            bool upsideDown = transform.up.y < 0.25f && Car.Body.linearVelocity.magnitude < 4f;
            flipped = upsideDown ? flipped + dt : 0f;

            if (Damage != null && Damage.Wrecked)
                wrecked += dt;
            else
                wrecked = 0f;

            if (IsPlayer && Car.Driver is RaceDriver { Source: PlayerDriverInput player } && player.ConsumeRespawn())
                RequestRespawn("player");

            float wreckDelay = race != null && race.Settings != null ? race.Settings.wreckRespawnSeconds : 3f;
            if (offTrack > OffTrackSeconds || flipped > FlippedSeconds || wrecked > wreckDelay || respawnRequested)
            {
                RespawnReason = respawnRequested ? requestReason
                    : wrecked > wreckDelay ? "wrecked"
                    : flipped > FlippedSeconds ? "flipped"
                    : $"off track {Lateral:0}m, {transform.position.y - centre.y:0}m";
                Respawn();
            }
        }

        /// <summary>Back on the road a few metres behind where the car was, stopped, facing the way of the race.</summary>
        public void Respawn()
        {
            respawnRequested = false;
            if (Time.time - lastRespawn < 1f)
                return;
            lastRespawn = Time.time;
            RespawnedFrom = transform.position;
            offTrack = flipped = wrecked = wrongWay = 0f;
            WrongWay = false;

            var path = CurrentPath;
            float d = path.Wrap(CurrentPathDistance - 4f);
            Pose pose = track.RoadPose(path, d, 0f);
            float[] tries = { 0f, -3.5f, 3.5f, -6f, 6f };
            foreach (float lateral in tries)
            {
                Pose candidate = track.RoadPose(path, d, lateral);
                if (race == null || race.IsClear(candidate.position, 3.5f, this))
                {
                    pose = candidate;
                    break;
                }
            }

            Car.ResetTo(pose.position, pose.rotation);
            Nitro?.ResetAir();
            Effects?.Clear();
            if (Damage != null && Damage.Wrecked)
                Damage.Recover();
            BecomeGhost();
            OnRespawned?.Invoke(this);
        }

        /// <summary>The car's own solid colliders, for switching contact with other cars.</summary>
        Collider[] Solids => solids ??= Array.FindAll(GetComponentsInChildren<Collider>(true), c => !c.isTrigger);

        void BecomeGhost()
        {
            ghostUntil = Time.time + GhostSeconds;
            if (Ghost || race == null)
                return;
            Ghost = true;
            looks = GetComponentsInChildren<Renderer>();
            foreach (var other in race.Cars)
                if (other != null && other != this)
                    Touch(other, false);
        }

        /// <summary>Blinks while a ghost; ends it once the time is up and no other car is inside it.</summary>
        void Haunt()
        {
            bool shown = Mathf.Repeat(Time.time * 7f, 1f) < 0.55f;
            foreach (var look in looks)
                if (look != null)
                    look.forceRenderingOff = !shown;

            if (Time.time < ghostUntil)
                return;
            Bounds own = BoundsOf(this);
            foreach (var other in race.Cars)
            {
                if (other != null && other != this && own.Intersects(BoundsOf(other)))
                {
                    ghostUntil = Time.time + 0.25f;
                    return;
                }
            }

            Ghost = false;
            foreach (var look in looks)
                if (look != null)
                    look.forceRenderingOff = false;
            // Contact comes back only with cars that are not ghosts themselves.
            foreach (var other in race.Cars)
                if (other != null && other != this && !other.Ghost)
                    Touch(other, true);
        }

        void Touch(RaceCar other, bool contact)
        {
            foreach (var mine in Solids)
            foreach (var theirs in other.Solids)
                if (mine != null && theirs != null)
                    Physics.IgnoreCollision(mine, theirs, !contact);
        }

        static Bounds BoundsOf(RaceCar car)
        {
            var bounds = new Bounds(car.transform.position, Vector3.zero);
            foreach (var solid in car.Solids)
                if (solid != null && solid.enabled)
                    bounds.Encapsulate(solid.bounds);
            bounds.Expand(0.3f);
            return bounds;
        }
    }
}
