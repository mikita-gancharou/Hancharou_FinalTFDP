using Racing.Data;
using Racing.Driving;
using Racing.Race;
using Racing.Track;
using UnityEngine;

namespace Racing.AI
{
    /// <summary>
    /// A computer driver (GDD §10). Same car, same controls as a player: it reads the racing
    /// line ahead, brakes for the speed the corners allow, moves aside to pass, uses items,
    /// takes the joker when its strategy says so, waits for the train, and backs out when stuck.
    /// </summary>
    public sealed class AIDriver : MonoBehaviour, IDriverInput
    {
        public AIDriverProfile profile;

        [Tooltip("Share of the car's grip the driver uses in corners, as a speed factor: 0.82 easy, 0.92 normal, 1 hard.")]
        public float pace = 0.92f;

        /// <summary>The lateral grip the track's speed profile was baked for on asphalt (JunctionBuilder.Grip).</summary>
        const float BakedGrip = 0.92f;

        /// <summary>
        /// Share of its peak grip a car really pulls in a corner: load transfer and load
        /// sensitivity take the rest. The handling bench measures 0.73-0.78 in a steady circle;
        /// counting on the whole peak sent the bots off on Hard (19 respawns in the smoke race),
        /// and so did 0.86 on the racing line of the 15:42 playtest, out of every fast exit.
        /// </summary>
        const float TyreEfficiency = 0.8f;

        /// <summary>Share of the car's straight-line braking a driver plans with at full pace and no margin.</summary>
        const float BrakeShare = 0.65f;

        const float Gravity = 9.81f;

        RaceCar race;
        CarController car;
        /// <summary>How far right of the racing line the driver steers, to pass or let a car by.</summary>
        float lane;
        float laneTarget;
        float stuck;
        float reversing;
        float bestProgress = float.NegativeInfinity;
        float progressSince;
        bool waitingForTrain;
        float itemCooldown;
        bool wantJoker;
        int jokerDecidedLap = -1;
        float reactionTimer;
        float steerSmoothed;
        bool chargingBackward;

        float Skill => profile != null ? profile.skill : 0.7f;
        float Aggression => profile != null ? profile.aggression : 0.5f;

        void Awake()
        {
            race = GetComponent<RaceCar>();
            car = GetComponent<CarController>();
        }

        public DriverCommands Read()
        {
            var commands = new DriverCommands();
            if (race == null || race.track == null || car == null || car.Body == null)
                return commands;

            float dt = Time.fixedDeltaTime;
            var track = race.track;
            Vector3 position = transform.position;
            Vector3 velocity = car.Body.linearVelocity;
            float speed = velocity.magnitude;

            DecideJoker();
            // Heading for the joker: from a little before the split until the car registers on it.
            bool enteringJoker = !race.OnJoker && wantJoker && track.HasJoker && track.main.Delta(race.Distance, track.jokerSplit) is > -30f and < 45f;

            TrackPath path = track.main;
            float d = race.OnJoker ? race.JokerDistance : track.main.Nearest(position, race.Distance, 30f, out _, out _);
            if (enteringJoker)
            {
                path = track.joker;
                d = track.joker.Nearest(position, 0f, 0f, out _, out _);
            }
            else if (race.OnJoker)
            {
                path = track.joker;
            }

            // Lane: move aside for a car ahead, drift back to the middle when clear.
            reactionTimer -= dt;
            if (reactionTimer <= 0f)
            {
                reactionTimer = profile != null ? profile.reactionSeconds : 0.25f;
                laneTarget = ChooseLane(path, d);
            }

            lane = Mathf.MoveTowards(lane, laneTarget, 2.5f * dt);

            // Pure pursuit toward a point ahead on the racing line, moved aside by the lane.
            float lookAhead = 7f + speed * 0.42f;
            float ahead = enteringJoker ? d + lookAhead * 0.6f : d + lookAhead;
            if (!path.closed && ahead > path.length)
            {
                path = track.main;
                ahead = track.main.Wrap(track.jokerMerge + (ahead - track.joker.length));
            }

            // The racing line keeps 1.5 m inside the edges; the faster the car, the more room it
            // leaves (2.4 m at 150 km/h), or a small error at speed put it on the verge and off,
            // most of all out of the last berm onto the start straight.
            float half = path.WidthAt(ahead) * 0.5f - 1.4f - Mathf.Max(0f, speed - 20f) * 0.045f;
            float lateral = Mathf.Clamp(path.LineAt(ahead) + lane, -half, half);
            Vector3 aim = path.PositionAt(ahead) + path.RightAt(ahead) * lateral;
            Vector3 local = transform.InverseTransformPoint(aim);
            float distance = Mathf.Max(2f, new Vector2(local.x, local.z).magnitude);
            float curvature = 2f * local.x / (distance * distance);
            float wheelbase = 2.7f;
            float angle = Mathf.Atan(curvature * wheelbase) * Mathf.Rad2Deg;
            float maxSteer = car.stats != null ? car.stats.maxSteerAngle : 30f;
            float steer = Mathf.Clamp(angle / Mathf.Max(5f, maxSteer * 0.6f), -1f, 1f);
            steerSmoothed = Mathf.MoveTowards(steerSmoothed, steer, 6f * dt);
            commands.Steer = steerSmoothed;

            // Speed: what the line allows a little ahead, scaled by skill and pace.
            float target = TargetSpeed(path, d, speed);
            waitingForTrain = TrainAhead(track, speed);
            if (waitingForTrain)
                target = Mathf.Min(target, StopFor(track, speed));

            if (speed < target - 1f)
            {
                commands.Throttle = Mathf.Abs(car.BodySlipAngle) > 18f ? 0.6f : 1f;
            }
            else if (speed > target + 1.5f)
            {
                commands.Brake = Mathf.Clamp01((speed - target) / 3f);
            }
            else
            {
                commands.Throttle = 0.35f;
            }

            if (local.z < 0f && speed < 6f)
            {
                // Facing the wrong way: turn around on full lock.
                commands.Steer = local.x >= 0f ? 1f : -1f;
                commands.Throttle = 0.7f;
                commands.Brake = 0f;
            }

            Unstick(ref commands, dt, speed, local);
            Items(ref commands, path, d, speed, dt);
            return commands;
        }

        float TargetSpeed(TrackPath path, float d, float speed)
        {
            float skill = Skill;
            float margin = profile != null ? profile.brakingMargin : 1.1f;
            // Corners: the track's corner speeds are baked on the racing line for a grip of
            // BakedGrip on asphalt. This car's tyres, with the assist profile's boost, hold more,
            // and a corner goes faster by the square root. Pace is the share of that the driver
            // dares (difficulty), skill and margin his own. Off the line, passing, the corners
            // are tighter.
            float grip = car != null ? Mathf.Sqrt(Mathf.Max(0.5f, car.CorneringGrip * TyreEfficiency / BakedGrip)) : 1f;
            float scale = grip * (0.84f + 0.16f * skill) * pace / Mathf.Lerp(1f, margin, 0.5f);
            scale *= Mathf.Lerp(1f, 0.9f, Mathf.Abs(lane) / 4f);
            float catchUp = profile != null && race.race != null ? profile.catchUp * race.race.CatchUpFor(race) : 0f;
            scale *= 1f + catchUp * 0.15f; // up to 4.5 % with the profiles' 0.3; it was 1.8 %, and the 15:42 playtest left every bot behind for good

            // Braking: a share of what this car stops with in a straight line, so it can still
            // steer while it brakes, from a reaction distance on. Until the playtest of
            // 2026-12-04 the braking was baked for 0.64 g while the cars stop at over 2 g, and the
            // bots lifted far too early on every straight.
            float decel = (car != null ? car.BrakingGrip : BakedGrip) * Gravity * BrakeShare * pace / margin;
            float delay = 2f + speed * (0.15f + (margin - 1f) * 0.6f);
            float horizon = delay + speed * speed / (2f * decel) + 4f;
            float target = path.SpeedFor(d, scale, decel, delay, horizon, out float scanned);
            if (!path.closed && scanned < horizon && race.track != null)
            {
                // The joker ends on the main road: the corners after the merge count too.
                var main = race.track.main;
                target = Mathf.Min(target, main.SpeedFor(race.track.jokerMerge, scale, decel, delay - scanned, horizon - scanned, out _));
            }

            return target;
        }

        float ChooseLane(TrackPath path, float d)
        {
            if (race.race == null)
                return 0f;
            float half = path.WidthAt(d) * 0.5f - 2f;
            float best = 0f;
            bool blocked = false;
            float blockerLateral = 0f;
            float line = 0f;
            foreach (var other in race.race.Cars)
            {
                if (other == race)
                    continue;
                float gap = race.track.main.Delta(race.Distance, other.Distance);
                if (gap < 2f || gap > 18f + Aggression * 10f)
                    continue;
                line = path.LineAt(d + gap);
                if (Mathf.Abs(other.Lateral - (line + lane)) < 2.6f)
                {
                    blocked = true;
                    blockerLateral = other.Lateral;
                    break;
                }
            }

            if (blocked)
            {
                float left = -half, right = half;
                best = Mathf.Abs(blockerLateral - left) > Mathf.Abs(blockerLateral - right) ? Mathf.Max(left, blockerLateral - 3.2f) : Mathf.Min(right, blockerLateral + 3.2f);
                return best - line;
            }

            return Mathf.MoveTowards(lane, 0f, 1.5f);
        }

        void DecideJoker()
        {
            var raceManager = race.race;
            if (raceManager == null || race.JokerTaken || !race.track.HasJoker)
            {
                wantJoker = false;
                return;
            }

            int lap = race.CurrentLap;
            if (lap == jokerDecidedLap)
                return;
            jokerDecidedLap = lap;
            int laps = raceManager.Laps;
            var strategy = profile != null ? profile.jokerStrategy : JokerStrategy.WhenDamaged;
            bool damaged = race.Damage != null && race.Damage.ChassisFraction < 0.6f;
            wantJoker = lap >= laps ||
                        strategy == JokerStrategy.FirstLap && lap >= 1 ||
                        strategy == JokerStrategy.WhenDamaged && (damaged || lap >= laps - 1) ||
                        strategy == JokerStrategy.LastLap && lap >= laps;
        }

        bool TrainAhead(RaceTrack track, float speed)
        {
            if (track.train == null || race.race == null)
                return false;
            float gap = track.main.Delta(race.Distance, track.crossingDistance);
            if (gap < 0f || gap > 90f)
                return false;
            float arrive = race.race.RaceTime + gap / Mathf.Max(4f, speed);
            return track.train.IsBlocked(arrive) || track.train.Warning;
        }

        float StopFor(RaceTrack track, float speed)
        {
            float gap = track.main.Delta(race.Distance, track.crossingDistance) - 14f;
            if (gap <= 0.5f)
                return 0f;
            return Mathf.Sqrt(2f * 6f * gap);
        }

        void Unstick(ref DriverCommands commands, float dt, float speed, Vector3 local)
        {
            if (race.Frozen || race.race == null || !race.race.Racing)
            {
                stuck = 0f;
                return;
            }

            if (reversing > 0f)
            {
                reversing -= dt;
                commands.Throttle = 0f;
                commands.Brake = 1f;
                commands.Steer = local.x >= 0f ? -1f : 1f;
                return;
            }

            stuck = speed < 1.5f && commands.Throttle > 0.3f ? stuck + dt : Mathf.Max(0f, stuck - dt * 2f);
            if (stuck > 2f)
            {
                reversing = 1.4f;
                stuck = 0f;
            }

            if (stuck > 1.5f && speed < 0.5f && Vector3.Dot(transform.up, Vector3.up) < 0.5f)
                race.RequestRespawn("on its side");

            // Last resort: no headway for a while, wedged on a wall or another car. Back onto the road.
            float now = race.race.RaceTime;
            if (race.Progress > bestProgress + 4f || waitingForTrain)
            {
                bestProgress = Mathf.Max(bestProgress, race.Progress);
                progressSince = now;
            }
            else if (now - progressSince > 8f)
            {
                race.RequestRespawn("no progress");
                bestProgress = race.Progress;
                progressSince = now;
            }
        }

        void Items(ref DriverCommands commands, TrackPath path, float d, float speed, float dt)
        {
            var items = race.Items;
            itemCooldown -= dt;
            float usage = profile != null ? profile.itemUsage : 0.5f;

            // Nitro on the straights.
            var nitro = race.Nitro;
            if (nitro != null && nitro.meter > 0.25f && path.MaxSpeedAt(d + 40f) > speed + 8f && Mathf.Abs(commands.Steer) < 0.3f)
                commands.Nitro = true;

            if (items == null || itemCooldown > 0f || race.race == null || !race.race.Racing)
                return;
            var item = items.ActiveItem;
            if (items.Charging && item != null)
            {
                // Hold until locked on, then let go to fire.
                commands.LookBack = chargingBackward;
                commands.UseItemHeld = items.Charge < 0.6f;
                if (!commands.UseItemHeld)
                    itemCooldown = 1.5f;
                return;
            }

            if (item == null)
            {
                if (items.slots[1 - items.Active] != null)
                    commands.SwapItemPressed = true;
                return;
            }

            bool use = false;
            bool backward = false;
            switch (item.kind)
            {
                case ItemKind.Rocket:
                case ItemKind.Harpoon:
                    use = items.FindTarget(false, item.kind == ItemKind.Rocket ? 80f : 60f, 20f) != null;
                    if (!use && items.FindTarget(true, 40f, 20f) != null)
                    {
                        use = true;
                        backward = true;
                    }

                    break;
                case ItemKind.Caltrops:
                case ItemKind.Oil:
                    use = items.FindTarget(true, 35f, 25f) != null;
                    backward = false; // without look-back, hazards are dropped behind (CarItems)
                    break;
                case ItemKind.Repair:
                    use = race.Damage != null && race.Damage.ChassisFraction < 0.7f;
                    break;
                case ItemKind.Nitrous:
                    use = path.MaxSpeedAt(d + 60f) > speed + 10f;
                    break;
            }

            if (!use || Random.value > usage * 0.2f + 0.02f)
                return;

            commands.LookBack = backward;
            commands.UseItemHeld = true;
            chargingBackward = backward;
            if (!item.chargeable)
                itemCooldown = 1f;
        }
    }
}
