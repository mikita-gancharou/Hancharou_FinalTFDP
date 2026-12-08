using System;
using Racing.Data;
using UnityEngine;

namespace Racing.Driving
{
    public enum Axle
    {
        Front,
        Rear,
    }

    [Serializable]
    public sealed class WheelSetup
    {
        [Tooltip("Top of the suspension. The wheel's ray starts here and points down along the car.")]
        public Transform anchor;

        [Tooltip("Child of the anchor. Moved along the suspension, steered and spun every frame.")]
        public Transform visual;

        public Axle axle;
        public bool left;
    }

    /// <summary>Live state of one wheel, for telemetry, effects and audio.</summary>
    public struct WheelState
    {
        public bool Grounded;
        public float SpringLength;
        public float Compression;
        public float Load;
        public float AngularVelocity;
        public float SlipRatio;
        public float SlipAngle;
        public float SteerAngle;
        public Vector2 TyreForce;
        public Vector3 ContactPoint;
        public Vector3 ContactNormal;
        public SurfaceDefinition Surface;
        public float SpinAngle;
    }

    /// <summary>
    /// Raycast car: four sprung wheels, a combined-slip tyre, an engine with an automatic gearbox,
    /// and the driving assists of <see cref="AssistProfile"/>. Body roll, pitch and weight transfer
    /// come from forces applied at the contact patches. Players and AI drive it the same way,
    /// through <see cref="IDriverInput"/>.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [DisallowMultipleComponent]
    public sealed class CarController : MonoBehaviour
    {
        const int Substeps = 10;
        const float MinSlipRatioSpeed = 4f;
        const float MinSlipAngleSpeed = 2f;
        const float DrivelineEfficiency = 0.85f;
        const float LoadSensitivity = 0.12f;
        const float DifferentialStiffness = 300f;
        const float Gravity = 9.81f;
        const float RadPerSecToRpm = 60f / (2f * Mathf.PI);
        const int RayBufferSize = 8;
        const float StandstillHoldTorque = 150f;
        const float BumpStopStiffness = 10f; // times the spring
        const float BumpStopDamping = 4f; // times the damper, while the stop closes
        const float BumpStopReturn = 0.25f; // share of the stop's spring while it opens
        const float StandstillSpeed = 1f;

        [Header("Data")]
        public CarStats stats;

        [Tooltip("Driving help. Empty means none, the same as Sim.")]
        public AssistProfile assists;

        [Tooltip("Surface used for colliders without a SurfaceTag.")]
        public SurfaceDefinition defaultSurface;

        [Header("Rig")]
        public WheelSetup[] wheels = new WheelSetup[4];

        [Header("Driver")]
        [Tooltip("A component implementing IDriverInput. Code can set Driver instead.")]
        public MonoBehaviour driverSource;

        readonly Gearbox gearbox = new();
        readonly RaycastHit[] rayHits = new RaycastHit[RayBufferSize];

        Rigidbody body;
        TyreModel tyres;
        WheelState[] state = Array.Empty<WheelState>();

        float[] driveTorque, brakeTorque, lockTorque, longSpeed, latSpeed, slipAngle, gripLoad, lateralLimit, sumFx, sumFy, suspension;
        float[] spinLimit, lockLimit;
        Vector3[] tyreForward, tyreRight, contactVelocity;
        bool[] driven;
        int frontLeft = -1, frontRight = -1, rearLeft = -1, rearRight = -1;

        float wheelbase = 2.5f;
        float frontTrack = 1.5f;
        float frontAxleZ;
        float staticLoad;
        readonly DriverAids aids = new();
        float engineRpm;
        float previousSlipAngle;
        float slipRate;
        bool handbrakeOn;

        /// <summary>
        /// Set when the car is put down (spawned or reset): the first ground contact after that is
        /// where the spring starts, not a spring closing at (rest - length) / dt. Without it a car
        /// put down with its wheels in the bump stop was fired into the air: the Mule on the grid
        /// (playtest of 2026-12-04) flew for almost two seconds during the countdown.
        /// </summary>
        bool placed;
        float lateralG;
        float longitudinalG;
        Vector3 previousVelocity;

        public IDriverInput Driver { get; set; }

        /// <summary>What the driver asked for in the last physics step.</summary>
        public DriverCommands Commands { get; private set; }

        /// <summary>When set, FixedUpdate does nothing and the owner calls <see cref="Step"/>.</summary>
        public bool ExternalStepping { get; set; }

        public Rigidbody Body => body;
        public TyreModel Tyres => tyres;
        public int Gear => gearbox.Gear;
        public bool IsShifting => gearbox.IsShifting;
        public float EngineRpm => engineRpm;
        public float ForwardSpeed { get; private set; }
        public float SpeedKmh => body != null ? body.linearVelocity.magnitude * 3.6f : 0f;

        /// <summary>Throttle after the reverse pedal swap.</summary>
        public float AppliedThrottle { get; private set; }

        /// <summary>Brake after the reverse pedal swap.</summary>
        public float AppliedBrake { get; private set; }

        /// <summary>Front steering angle in degrees, positive to the right.</summary>
        public float SteerAngle { get; private set; }

        /// <summary>Engine output multiplier for race effects such as damage. 1 is stock.</summary>
        public float PowerScale { get; set; } = 1f;

        /// <summary>Grip multipliers per axle for race effects such as oil and caltrops. 1 is stock.</summary>
        public float FrontGripScale { get; set; } = 1f;
        public float RearGripScale { get; set; } = 1f;

        /// <summary>Aerodynamic drag multiplier, lowered in a slipstream. 1 is stock.</summary>
        public float DragScale { get; set; } = 1f;

        /// <summary>Angle between the nose and the direction of travel, degrees, positive when sliding to the right.</summary>
        public float BodySlipAngle { get; private set; }

        public float LateralG => lateralG;
        public float LongitudinalG => longitudinalG;
        public int GroundedWheels { get; private set; }
        public int WheelCount => state.Length;
        public WheelState GetWheel(int index) => state[index];

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            if (Driver == null && driverSource is IDriverInput source)
                Driver = source;
            ApplyStats();
        }

        /// <summary>Reads <see cref="stats"/> again. Call after swapping stats at runtime.</summary>
        public void ApplyStats()
        {
            if (body == null)
                body = GetComponent<Rigidbody>();

            if (stats == null)
            {
                Debug.LogError($"{name}: CarController has no CarStats.", this);
                enabled = false;
                return;
            }

            body.mass = stats.mass;
            body.centerOfMass = stats.centerOfMassOffset;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearDamping = 0f;
            body.angularDamping = 0.05f;

            tyres = new TyreModel(stats.lateralGrip, stats.longitudinalGrip);

            int count = wheels.Length;
            state = new WheelState[count];
            driveTorque = new float[count];
            brakeTorque = new float[count];
            lockTorque = new float[count];
            longSpeed = new float[count];
            latSpeed = new float[count];
            slipAngle = new float[count];
            gripLoad = new float[count];
            lateralLimit = new float[count];
            sumFx = new float[count];
            sumFy = new float[count];
            spinLimit = new float[count];
            lockLimit = new float[count];
            suspension = new float[count];
            tyreForward = new Vector3[count];
            tyreRight = new Vector3[count];
            contactVelocity = new Vector3[count];
            driven = new bool[count];

            for (int i = 0; i < count; i++)
                state[i].SpringLength = stats.restLength;
            placed = true;

            staticLoad = stats.mass * Gravity / Mathf.Max(1, count);
            engineRpm = stats.idleRpm;
            MeasureRig();
        }

        void MeasureRig()
        {
            frontLeft = frontRight = rearLeft = rearRight = -1;
            float frontZ = 0f, rearZ = 0f;
            int fronts = 0, rears = 0;

            for (int i = 0; i < wheels.Length; i++)
            {
                var wheel = wheels[i];
                if (wheel?.anchor == null)
                    continue;

                Vector3 local = transform.InverseTransformPoint(wheel.anchor.position);
                if (wheel.axle == Axle.Front)
                {
                    frontZ += local.z;
                    fronts++;
                    if (wheel.left) frontLeft = i; else frontRight = i;
                }
                else
                {
                    rearZ += local.z;
                    rears++;
                    if (wheel.left) rearLeft = i; else rearRight = i;
                }

                driven[i] = stats.drivetrain switch
                {
                    Drivetrain.FrontWheelDrive => wheel.axle == Axle.Front,
                    Drivetrain.RearWheelDrive => wheel.axle == Axle.Rear,
                    _ => true,
                };
            }

            if (fronts > 0 && rears > 0)
            {
                frontAxleZ = frontZ / fronts;
                wheelbase = Mathf.Max(0.5f, frontAxleZ - rearZ / rears);
            }

            if (frontLeft >= 0 && frontRight >= 0)
            {
                frontTrack = Mathf.Abs(transform.InverseTransformPoint(wheels[frontLeft].anchor.position).x -
                                       transform.InverseTransformPoint(wheels[frontRight].anchor.position).x);
            }
        }

        /// <summary>Puts the car down at a pose, stopped, in first gear.</summary>
        public void ResetTo(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            previousVelocity = Vector3.zero;

            for (int i = 0; i < state.Length; i++)
            {
                state[i].AngularVelocity = 0f;
                state[i].SpringLength = stats.restLength;
            }

            placed = true;
            gearbox.Reset();
            aids.Reset();
            previousSlipAngle = 0f;
            slipRate = 0f;
            engineRpm = stats.idleRpm;
        }

        void FixedUpdate()
        {
            if (!ExternalStepping)
                Step(Time.fixedDeltaTime);
        }

        /// <summary>One physics step of driving. FixedUpdate calls it unless <see cref="ExternalStepping"/> is set.</summary>
        public void Step(float dt)
        {
            if (tyres == null || dt <= 0f)
                return;

            var commands = Driver?.Read() ?? default;
            Commands = commands;

            Vector3 velocity = body.linearVelocity;
            Vector3 localVelocity = transform.InverseTransformDirection(velocity);
            float speed = velocity.magnitude;
            ForwardSpeed = localVelocity.z;
            BodySlipAngle = speed > 3f ? Mathf.Atan2(localVelocity.x, Mathf.Abs(localVelocity.z)) * Mathf.Rad2Deg : 0f;
            slipRate = Mathf.Lerp(slipRate, (BodySlipAngle - previousSlipAngle) / dt, 1f - Mathf.Exp(-dt / 0.05f));
            previousSlipAngle = BodySlipAngle;
            MeasureAcceleration(velocity, dt);

            float throttlePedal = Mathf.Clamp01(commands.Throttle);
            float brakePedal = Mathf.Clamp01(commands.Brake);
            gearbox.Update(stats, engineRpm, ForwardSpeed, throttlePedal, brakePedal, dt);

            bool reverse = gearbox.Gear == Gearbox.Reverse;
            float throttle = reverse ? brakePedal : throttlePedal;
            float brake = reverse ? throttlePedal : brakePedal;
            AppliedThrottle = throttle;
            AppliedBrake = brake;

            SteerAngle = Steering(commands.Steer, localVelocity, dt);

            var physics = gameObject.scene.GetPhysicsScene();
            Suspension(physics, dt);
            DriveAndBrakes(throttle, brake, commands.Handbrake);
            TyreForces(dt);
            BrakeAssist(brake, dt);

            body.AddForce(-velocity * (speed * stats.dragCoefficient * DragScale));

            if (GroundedWheels == 0)
            {
                AirControl(commands);
            }
            else
            {
                StabilityControl(localVelocity);
                YawAssist(localVelocity, commands.Handbrake);
                TipAssist();
            }
        }

        void MeasureAcceleration(Vector3 velocity, float dt)
        {
            Vector3 acceleration = (velocity - previousVelocity) / dt;
            previousVelocity = velocity;
            float blend = 1f - Mathf.Exp(-dt / 0.15f);
            lateralG = Mathf.Lerp(lateralG, Vector3.Dot(acceleration, transform.right) / Gravity, blend);
            longitudinalG = Mathf.Lerp(longitudinalG, Vector3.Dot(acceleration, transform.forward) / Gravity, blend);
        }

        float Steering(float input, Vector3 localVelocity, float dt)
        {
            float stick = aids.SmoothStick(input, assists, dt);

            float frontTravel = 0f;
            if (localVelocity.z > 1f)
            {
                Vector3 frontVelocity = transform.InverseTransformDirection(
                    body.GetPointVelocity(transform.TransformPoint(0f, 0f, frontAxleZ)));
                frontTravel = Mathf.Atan2(frontVelocity.x, Mathf.Max(frontVelocity.z, 0.1f)) * Mathf.Rad2Deg;
            }

            float speed = new Vector2(localVelocity.x, localVelocity.z).magnitude;
            return DriverAids.WheelAngle(stick, speed, frontTravel, wheelbase, stats.maxSteerAngle, tyres, stats.gripMultiplier * GripBoost, assists);
        }

        float WheelSteer(int index, float angle)
        {
            if (wheels[index].axle != Axle.Front)
                return 0f;
            if (Mathf.Abs(angle) < 0.01f)
                return angle;

            float radius = wheelbase / Mathf.Tan(Mathf.Abs(angle) * Mathf.Deg2Rad);
            bool inner = angle > 0f != wheels[index].left;
            float wheelRadius = Mathf.Max(0.1f, inner ? radius - frontTrack * 0.5f : radius + frontTrack * 0.5f);
            return Mathf.Sign(angle) * Mathf.Atan(wheelbase / wheelRadius) * Mathf.Rad2Deg;
        }

        void Suspension(PhysicsScene physics, float dt)
        {
            Vector3 up = transform.up;
            float rayLength = stats.restLength + stats.wheelRadius;
            float minLength = stats.restLength - stats.springTravel;
            float maxDamper = 3f * stats.mass * Gravity;
            GroundedWheels = 0;

            for (int i = 0; i < state.Length; i++)
            {
                ref var wheel = ref state[i];
                suspension[i] = 0f;

                if (wheels[i]?.anchor == null || !CastWheel(physics, wheels[i].anchor.position, -up, rayLength, out var hit))
                {
                    wheel.Grounded = false;
                    wheel.SpringLength = stats.restLength;
                    wheel.Compression = 0f;
                    wheel.Load = 0f;
                    wheel.Surface = null;
                    continue;
                }

                float length = hit.distance - stats.wheelRadius;
                float compression = stats.restLength - length;
                if (placed)
                    wheel.SpringLength = length;
                // Positive while the spring closes. From the true length of the step before:
                // clamping that to the travel (as before 2026-12-04) made the damper push the car
                // up while it rebounded out of the bump stop, so a landing threw it higher than
                // it fell.
                float closing = (wheel.SpringLength - length) / dt;
                float damper = Mathf.Clamp(stats.damperStiffness * closing, -maxDamper, maxDamper);
                float bumpStop = 0f;
                if (length < minLength)
                {
                    // Past the travel: a stiff stop that soaks up the hit (damped while it closes)
                    // and gives little of it back (a quarter of its spring while it opens).
                    float depth = minLength - length;
                    bumpStop = closing > 0f
                        ? stats.springStiffness * BumpStopStiffness * depth + stats.damperStiffness * BumpStopDamping * closing
                        : stats.springStiffness * BumpStopStiffness * depth * BumpStopReturn;
                    // At most three times the car's weight per wheel, like the damper: enough to
                    // catch a 4 m drop, never a launch.
                    bumpStop = Mathf.Min(bumpStop, maxDamper);
                }

                suspension[i] = stats.springStiffness * compression + damper + bumpStop;
                wheel.Grounded = true;
                wheel.SpringLength = length;
                wheel.Compression = compression;
                wheel.ContactPoint = hit.point;
                wheel.ContactNormal = hit.normal;
                wheel.Surface = SurfaceTag.Find(hit.collider) ?? defaultSurface;

                Vector3 contact = body.GetPointVelocity(hit.point);
                if (hit.rigidbody != null && hit.rigidbody != body)
                    contact -= hit.rigidbody.GetPointVelocity(hit.point);
                contactVelocity[i] = contact;

                GroundedWheels++;
            }

            if (GroundedWheels > 0)
                placed = false;

            AntiRoll(frontLeft, frontRight, stats.antiRollFront);
            AntiRoll(rearLeft, rearRight, stats.antiRollRear);

            for (int i = 0; i < state.Length; i++)
            {
                ref var wheel = ref state[i];
                if (!wheel.Grounded)
                    continue;

                float force = Mathf.Max(0f, suspension[i]);
                wheel.Load = force;
                body.AddForceAtPosition(up * force, wheel.ContactPoint);
            }
        }

        void AntiRoll(int left, int right, float stiffness)
        {
            if (left < 0 || right < 0 || stiffness <= 0f)
                return;

            float leftCompression = state[left].Grounded ? state[left].Compression : 0f;
            float rightCompression = state[right].Grounded ? state[right].Compression : 0f;
            float force = (leftCompression - rightCompression) * stiffness;
            if (state[left].Grounded)
                suspension[left] += force;
            if (state[right].Grounded)
                suspension[right] -= force;
        }

        bool CastWheel(PhysicsScene physics, Vector3 origin, Vector3 direction, float length, out RaycastHit nearest)
        {
            int count = physics.Raycast(origin, direction, rayHits, length, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            nearest = default;
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var hit = rayHits[i];
                if (hit.rigidbody == body || hit.distance >= best)
                    continue;
                best = hit.distance;
                nearest = hit;
            }

            return best < float.MaxValue;
        }

        void DriveAndBrakes(float throttle, float brake, bool handbrake)
        {
            float ratio = gearbox.Ratio(stats);

            float drivenOmega = 0f;
            int drivenCount = 0;
            for (int i = 0; i < state.Length; i++)
            {
                if (!driven[i])
                    continue;
                drivenOmega += state[i].AngularVelocity;
                drivenCount++;
            }

            if (drivenCount > 0)
                drivenOmega /= drivenCount;

            float coupledRpm = drivenOmega * ratio * RadPerSecToRpm;
            float clutchRpm = Mathf.Lerp(stats.idleRpm, stats.launchRpm, throttle);
            float rpm;
            float crankTorque;

            if (gearbox.IsShifting)
            {
                rpm = Mathf.Max(coupledRpm, stats.idleRpm);
                crankTorque = 0f;
            }
            else if (coupledRpm < clutchRpm)
            {
                rpm = clutchRpm;
                crankTorque = throttle * PowerScale * stats.torqueCurve.Evaluate(rpm);
            }
            else
            {
                rpm = coupledRpm;
                crankTorque = rpm >= stats.maxRpm
                    ? 0f
                    : throttle * PowerScale * stats.torqueCurve.Evaluate(rpm) - (1f - throttle) * stats.engineBraking * (rpm / stats.maxRpm);
            }

            engineRpm = Mathf.Min(rpm, stats.maxRpm);

            float wheelTorque = crankTorque * ratio * DrivelineEfficiency;
            float frontShare = stats.drivetrain switch
            {
                Drivetrain.FrontWheelDrive => 1f,
                Drivetrain.RearWheelDrive => 0f,
                _ => stats.frontTorqueShare,
            };

            float frontBrake = brake * stats.brakeTorque * stats.brakeBias * 0.5f;
            float rearBrake = brake * stats.brakeTorque * (1f - stats.brakeBias) * 0.5f;

            // Torque ABS never eases off: the handbrake, and a light hold so a car left alone
            // on the spot stays there instead of creeping.
            float hold = throttle < 0.05f && Mathf.Abs(ForwardSpeed) < StandstillSpeed ? StandstillHoldTorque : 0f;
            float rearLock = hold + (handbrake ? stats.handbrakeTorque * 0.5f : 0f);
            handbrakeOn = handbrake;

            for (int i = 0; i < state.Length; i++)
            {
                bool front = wheels[i].axle == Axle.Front;
                float share = front ? frontShare : 1f - frontShare;
                driveTorque[i] = driven[i] ? wheelTorque * share * 0.5f : 0f;
                brakeTorque[i] = front ? frontBrake : rearBrake;
                lockTorque[i] = front ? hold : rearLock;
            }
        }

        void TyreForces(float dt)
        {
            Vector3 up = transform.up;
            float radius = stats.wheelRadius;
            float massShare = stats.mass / Mathf.Max(1, state.Length);
            bool traction = assists != null && assists.tractionControl > 0f;
            bool antiLock = assists != null && assists.antiLockBrakes > 0f;

            for (int i = 0; i < state.Length; i++)
            {
                ref var wheel = ref state[i];
                wheel.SteerAngle = WheelSteer(i, SteerAngle);
                sumFx[i] = 0f;
                sumFy[i] = 0f;

                if (!wheel.Grounded)
                    continue;

                Vector3 normal = wheel.ContactNormal;
                Vector3 heading = Quaternion.AngleAxis(wheel.SteerAngle, up) * transform.forward;
                Vector3 forward = Vector3.ProjectOnPlane(heading, normal).normalized;
                tyreForward[i] = forward;
                tyreRight[i] = Vector3.Cross(normal, forward);

                longSpeed[i] = Vector3.Dot(contactVelocity[i], forward);
                latSpeed[i] = Vector3.Dot(contactVelocity[i], tyreRight[i]);
                slipAngle[i] = Mathf.Atan2(latSpeed[i], Mathf.Max(Mathf.Abs(longSpeed[i]), MinSlipAngleSpeed)) * Mathf.Rad2Deg;
                lateralLimit[i] = Mathf.Abs(latSpeed[i]) * massShare / dt;

                float surfaceGrip = wheel.Surface != null ? wheel.Surface.gripMultiplier : 1f;
                float loadFactor = Mathf.Clamp(1f - LoadSensitivity * (wheel.Load / staticLoad - 1f), 0.6f, 1.15f);
                float axleGrip = 2f * (wheels[i].axle == Axle.Front ? stats.tractionBiasFront : 1f - stats.tractionBiasFront);
                float effects = wheels[i].axle == Axle.Front ? FrontGripScale : RearGripScale;
                gripLoad[i] = wheel.Load * stats.gripMultiplier * GripBoost * axleGrip * surfaceGrip * loadFactor * effects;

                // Traction control and ABS cap the slip ratio a wheel may reach. The cap counts what
                // cornering already asks of the tyre, so a wheel that is turning hard gets less
                // wheelspin or lock before its side grip goes. A full assist holds the combined
                // slip at the peak; a partial one lets more through.
                float cornering = slipAngle[i] / tyres.PeakSlipAngle;
                spinLimit[i] = DriverAids.SpinAllowance(assists, cornering, BodySlipAngle, aids.Stick, tyres.PeakSlipRatio);
                lockLimit[i] = DriverAids.LockAllowance(assists, cornering, tyres.PeakSlipRatio);
            }

            float h = dt / Substeps;
            float spinRate = h / stats.wheelInertia;
            float coupling = stats.differentialLock * DifferentialStiffness * spinRate;

            for (int step = 0; step < Substeps; step++)
            {
                for (int i = 0; i < state.Length; i++)
                {
                    ref var wheel = ref state[i];
                    float omega = wheel.AngularVelocity;
                    float fx = 0f;

                    if (wheel.Grounded)
                    {
                        float slipRatio = (omega * radius - longSpeed[i]) / Mathf.Max(Mathf.Abs(longSpeed[i]), MinSlipRatioSpeed);
                        Vector2 grip = tyres.Evaluate(slipAngle[i], slipRatio);
                        fx = grip.y * gripLoad[i];
                        float fy = Mathf.Clamp(grip.x * gripLoad[i], -lateralLimit[i], lateralLimit[i]);
                        sumFx[i] += fx;
                        sumFy[i] += fy;
                        wheel.SlipRatio = slipRatio;
                    }

                    omega += (driveTorque[i] - fx * radius) * spinRate;

                    float reference = Mathf.Max(Mathf.Abs(longSpeed[i]), MinSlipRatioSpeed);
                    // The handbrake is the driver asking for locked rear wheels: traction control
                    // must not spin them back up against the engine braking.
                    bool handbraked = handbrakeOn && wheels[i].axle != Axle.Front;
                    if (wheel.Grounded && driven[i] && traction && !handbraked && !float.IsInfinity(spinLimit[i]))
                    {
                        if (driveTorque[i] > 0f)
                            omega = Mathf.Min(omega, (longSpeed[i] + spinLimit[i] * reference) / radius);
                        else if (driveTorque[i] < 0f)
                            omega = Mathf.Max(omega, (longSpeed[i] - spinLimit[i] * reference) / radius);
                    }

                    float beforeBrake = omega;
                    omega = Brake(omega, brakeTorque[i] * spinRate);
                    if (wheel.Grounded && antiLock)
                    {
                        if (longSpeed[i] > 0f)
                            omega = Mathf.Max(omega, Mathf.Min(beforeBrake, (longSpeed[i] - lockLimit[i] * reference) / radius));
                        else if (longSpeed[i] < 0f)
                            omega = Mathf.Min(omega, Mathf.Max(beforeBrake, (longSpeed[i] + lockLimit[i] * reference) / radius));
                    }

                    wheel.AngularVelocity = Brake(omega, lockTorque[i] * spinRate);
                }

                Couple(frontLeft, frontRight, coupling);
                Couple(rearLeft, rearRight, coupling);
            }

            for (int i = 0; i < state.Length; i++)
            {
                ref var wheel = ref state[i];
                if (!wheel.Grounded)
                {
                    wheel.SlipRatio = 0f;
                    wheel.SlipAngle = 0f;
                    wheel.TyreForce = Vector2.zero;
                    continue;
                }

                float fx = sumFx[i] / Substeps;
                float fy = sumFy[i] / Substeps;
                wheel.SlipAngle = slipAngle[i];
                wheel.TyreForce = new Vector2(fy, fx);

                var surface = wheel.Surface;
                float rolling = surface != null ? surface.rollingResistance : 0.015f;
                float drag = surface != null ? surface.drag : 0f;

                Vector3 force = tyreForward[i] * fx + tyreRight[i] * fy;
                force -= tyreForward[i] * (rolling * wheel.Load * Mathf.Clamp(longSpeed[i] / 0.5f, -1f, 1f));
                force -= Vector3.ProjectOnPlane(contactVelocity[i], wheel.ContactNormal) * drag;
                body.AddForceAtPosition(force, wheel.ContactPoint);
            }

        }

        /// <summary>Slows a wheel toward zero by one substep of brake torque, never past zero.</summary>
        static float Brake(float omega, float step) =>
            Mathf.Abs(omega) <= step ? 0f : omega - Mathf.Sign(omega) * step;

        void Couple(int left, int right, float coupling)
        {
            if (left < 0 || right < 0 || coupling <= 0f || !driven[left])
                return;

            float transfer = (state[left].AngularVelocity - state[right].AngularVelocity) * Mathf.Min(coupling, 0.5f);
            state[left].AngularVelocity -= transfer;
            state[right].AngularVelocity += transfer;
        }

        /// <summary>The assist profile's grip multiplier; 1 without one.</summary>
        float GripBoost => assists != null ? Mathf.Max(1f, assists.gripBoost) : 1f;

        /// <summary>Peak lateral grip of these tyres with the assist profile's boost, in g on a surface of grip 1.</summary>
        public float CorneringGrip => tyres.PeakLateralGrip * stats.gripMultiplier * GripBoost;

        /// <summary>Straight-line braking in g on a surface of grip 1: the tyres' peak with the boost, plus the brake assist.</summary>
        public float BrakingGrip => tyres.PeakLongitudinalGrip * stats.gripMultiplier * GripBoost + (assists != null ? assists.brakeAssist : 0f);

        /// <summary>Largest wheel rotation drawn per frame, degrees; see <see cref="Update"/>.</summary>
        const float MaxVisualSpinStep = 25f;

        /// <summary>Yaw assist: rad/s² of push per rad/s of yaw-rate error, the cap on that push, and how far past the grip's yaw rate it may aim.</summary>
        const float YawGain = 7f;
        const float MaxYawPush = 9f;
        const float YawHeadroom = 1.15f;

        /// <summary>
        /// Share of the yaw assist left in a held drift, and how many degrees the front wheels
        /// must point inside the front axle's path for the drift to count as fully held.
        /// </summary>
        const float HeldDriftShare = 0.2f;
        const float HeldDriftInside = 4f;

        /// <summary>Air levelling: rad/s² per radian off level, damping per rad/s, and the steepest nose-down attitude it aims for.</summary>
        const float LevelGain = 18f;
        const float LevelDamping = 7f;
        const float MaxFlightPitch = 25f;

        /// <summary>Tip assist on one or two wheels: rad/s² per unit of sin(tilt), and roll damping.</summary>
        const float TipGain = 12f;
        const float TipDamping = 3f;

        /// <summary>
        /// Arcade steering (<see cref="AssistProfile.yawAssist"/>): pushes the yaw rate toward the
        /// one the front wheels ask for, no faster than the grip can turn the car at this speed.
        /// The car turns in when the stick goes over and straightens when it comes back, on any
        /// surface. Off under the handbrake, which is the driver asking for a slide. A drift the
        /// driver is holding keeps it: with the stick against the yaw but the front wheels still
        /// pointing inside where the front axle is going, the driver is steering the slide, and the
        /// push drops to <see cref="HeldDriftShare"/>. Catching the slide (wheels at or past that
        /// path, as full counter-lock from a key puts them) or letting go of the stick gets it all.
        /// </summary>
        void YawAssist(Vector3 localVelocity, bool handbrake)
        {
            float strength = assists != null ? assists.yawAssist : 0f;
            float forward = localVelocity.z;
            if (strength <= 0f || handbrake || GroundedWheels < 2 || forward < 2f)
                return;

            float grip = 0f;
            int touching = 0;
            for (int i = 0; i < state.Length; i++)
            {
                if (!state[i].Grounded)
                    continue;
                grip += state[i].Surface != null ? state[i].Surface.gripMultiplier : 1f;
                touching++;
            }

            grip = touching > 0 ? grip / touching : 1f;
            float hold = tyres.PeakLateralGrip * stats.gripMultiplier * GripBoost * grip * Gravity / forward * YawHeadroom;
            float wanted = Mathf.Clamp(forward * Mathf.Tan(SteerAngle * Mathf.Deg2Rad) / wheelbase, -hold, hold);
            float actual = Vector3.Dot(body.angularVelocity, transform.up);
            if (SteerAngle * actual < 0f)
            {
                float inside = (SteerAngle - FrontTravelAngle()) * Mathf.Sign(actual);
                strength *= Mathf.Lerp(1f, HeldDriftShare, inside / HeldDriftInside);
            }

            float push = Mathf.Clamp((wanted - actual) * YawGain, -MaxYawPush, MaxYawPush) * strength;
            body.AddTorque(transform.up * push, ForceMode.Acceleration);
        }

        /// <summary>Direction the front axle is moving, degrees from the car's nose, positive to the right.</summary>
        float FrontTravelAngle()
        {
            Vector3 front = Vector3.zero;
            int count = 0;
            foreach (var wheel in wheels)
            {
                if (wheel?.anchor == null || wheel.axle != Axle.Front)
                    continue;
                front += wheel.anchor.position;
                count++;
            }

            if (count == 0)
                return 0f;
            Vector3 velocity = transform.InverseTransformDirection(body.GetPointVelocity(front / count));
            return Mathf.Atan2(velocity.x, Mathf.Max(velocity.z, 0.1f)) * Mathf.Rad2Deg;
        }

        /// <summary>On one or two wheels, rolls the car back toward its wheels before it tips over (<see cref="AssistProfile.airLeveling"/>).</summary>
        void TipAssist()
        {
            float level = assists != null ? assists.airLeveling : 0f;
            if (level <= 0f || GroundedWheels >= 3)
                return;

            Vector3 roll = transform.forward;
            float tilt = Vector3.Dot(Vector3.Cross(transform.up, Vector3.up), roll);
            float rate = Vector3.Dot(body.angularVelocity, roll);
            body.AddTorque(roll * ((tilt * TipGain - rate * TipDamping) * level), ForceMode.Acceleration);
        }

        void AirControl(DriverCommands commands)
        {
            float pitch = Mathf.Clamp(commands.Throttle - commands.Brake, -1f, 1f);
            float steer = Mathf.Clamp(commands.Steer, -1f, 1f);
            float level = assists != null ? assists.airLeveling : 0f;
            if (level <= 0f)
            {
                body.AddRelativeTorque(new Vector3(-pitch, 0f, -steer) * stats.airControl, ForceMode.Acceleration);
                return;
            }

            // With levelling the stick turns the car in the air instead of rolling it: a keyboard
            // player still holding a turn off a crest must not land on the roof.
            body.AddRelativeTorque(new Vector3(-pitch * (1f - 0.5f * level), steer, 0f) * stats.airControl, ForceMode.Acceleration);

            // Wheels down, nose along the flight path within limits, heading left alone.
            Vector3 velocity = body.linearVelocity;
            Vector3 heading = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (heading.sqrMagnitude < 0.01f)
                heading = Vector3.ProjectOnPlane(velocity, Vector3.up);
            if (heading.sqrMagnitude < 0.01f)
                return;

            heading.Normalize();
            float speed = velocity.magnitude;
            float noseDown = speed > 5f ? Mathf.Asin(Mathf.Clamp(-velocity.y / speed, -1f, 1f)) * Mathf.Rad2Deg : 0f;
            noseDown = Mathf.Clamp(noseDown, -MaxFlightPitch * 0.5f, MaxFlightPitch);
            Vector3 right = Vector3.Cross(Vector3.up, heading);
            var target = Quaternion.LookRotation(Quaternion.AngleAxis(noseDown, right) * heading, Vector3.up);
            (target * Quaternion.Inverse(body.rotation)).ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f)
                angle -= 360f;
            if (!float.IsFinite(axis.x) || Mathf.Abs(angle) < 0.01f)
                axis = Vector3.zero;

            Vector3 spin = body.angularVelocity;
            spin -= Vector3.up * Vector3.Dot(spin, Vector3.up);
            body.AddTorque((axis * (angle * Mathf.Deg2Rad * LevelGain) - spin * LevelDamping) * level, ForceMode.Acceleration);
        }

        /// <summary>
        /// The assist profile's extra braking (playtest 2026-12-04: "very long braking, brake
        /// harder"). The tyres alone stop an Arcade car from 100 km/h in about 28 m; this adds a
        /// pull of <c>brakeAssist</c> g along the car's axis, shared by the wheels on the ground,
        /// and never more than it takes to stop the car this step.
        /// </summary>
        void BrakeAssist(float brake, float dt)
        {
            float extra = assists != null ? assists.brakeAssist : 0f;
            if (extra <= 0f || brake <= 0f || GroundedWheels == 0 || gearbox.Gear == Gearbox.Reverse)
                return;

            float along = ForwardSpeed;
            float pull = extra * brake * Gravity * GroundedWheels / Mathf.Max(1, state.Length);
            float change = Mathf.Min(pull * dt, Mathf.Abs(along));
            Vector3 axis = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            body.AddForce(-Mathf.Sign(along) * change / dt * axis, ForceMode.Acceleration);
        }

        /// <summary>Applies the stability aid's yaw nudge; see <see cref="DriverAids.StabilityYaw"/>.</summary>
        void StabilityControl(Vector3 localVelocity)
        {
            if (GroundedWheels < 3 || localVelocity.z < 5f)
                return;

            float yaw = DriverAids.StabilityYaw(assists, BodySlipAngle, slipRate);
            if (yaw != 0f)
                body.AddTorque(transform.up * yaw, ForceMode.Acceleration);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = 0; i < state.Length; i++)
            {
                var visual = wheels[i]?.visual;
                if (visual == null)
                    continue;

                ref var wheel = ref state[i];
                // Above a few dozen degrees per frame a rim pattern strobes and seems to turn
                // backwards (the playtester saw it on the grid): cap the step per drawn frame.
                float step = Mathf.Clamp(wheel.AngularVelocity * Mathf.Rad2Deg * dt, -MaxVisualSpinStep, MaxVisualSpinStep);
                wheel.SpinAngle = Mathf.Repeat(wheel.SpinAngle + step, 360f);
                visual.localPosition = new Vector3(0f, -Mathf.Clamp(wheel.SpringLength, stats.restLength - stats.springTravel, stats.restLength), 0f);
                visual.localRotation = Quaternion.Euler(0f, wheel.SteerAngle, 0f) * Quaternion.Euler(wheel.SpinAngle, 0f, 0f);
            }
        }

        void OnDrawGizmosSelected()
        {
            if (stats == null || wheels == null)
                return;

            foreach (var wheel in wheels)
            {
                if (wheel?.anchor == null)
                    continue;
                Vector3 top = wheel.anchor.position;
                Vector3 bottom = top - transform.up * (stats.restLength + stats.wheelRadius);
                Gizmos.color = wheel.axle == Axle.Front ? Color.cyan : Color.yellow;
                Gizmos.DrawLine(top, bottom);
                Gizmos.DrawWireSphere(top - transform.up * stats.restLength, stats.wheelRadius);
            }
        }
    }
}
