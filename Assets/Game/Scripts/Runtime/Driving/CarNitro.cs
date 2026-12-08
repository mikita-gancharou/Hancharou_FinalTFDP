using System;
using UnityEngine;

namespace Racing.Driving
{
    /// <summary>
    /// The nitro meter (GDD §4.4). Filled by driving well: drifting, clean landings after air,
    /// slipstream, takedowns. Spent as a strong push while the button is held. Also judges
    /// landings: a crooked one costs speed and damage.
    /// </summary>
    [DefaultExecutionOrder(50)]
    [RequireComponent(typeof(CarController))]
    public sealed class CarNitro : MonoBehaviour
    {
        const float BoostAcceleration = 5.5f;
        const float BurstAcceleration = 8f;
        const float Drain = 0.28f;
        const float DriftFill = 0.11f;
        const float SlipstreamFill = 0.09f;
        const float MinAirTime = 0.45f;
        const float CleanLandingTilt = 22f;
        const float MaxBoostSpeed = 72f;

        [Range(0f, 1f)] public float meter = 0.25f;

        public bool Boosting { get; private set; }
        public bool Drifting { get; private set; }
        public bool InSlipstream { get; set; }
        public float AirTime { get; private set; }

        /// <summary>Clean landing (air seconds) or crooked landing (negative air seconds).</summary>
        public event Action<float> OnLanding;

        /// <summary>Called for a crooked landing with the damage it should do.</summary>
        public event Action<float> OnBadLanding;

        CarController car;
        Rigidbody body;
        float burstUntil;
        float airborne;
        bool wasAirborne;
        float restingFor;

        /// <summary>Below this speed, or with only one or two wheels down, the car is lying somewhere, not flying.</summary>
        const float RestingSpeed = 3f;
        const float RestingTime = 0.4f;
        GameObject flame;

        public bool Bursting => Time.time < burstUntil;

        void Awake()
        {
            car = GetComponent<CarController>();
            body = car.Body != null ? car.Body : GetComponent<Rigidbody>();
        }

        public void SetFlame(GameObject flameObject)
        {
            flame = flameObject;
            if (flame != null)
                flame.SetActive(false);
        }

        public void Add(float amount) => meter = Mathf.Clamp01(meter + amount);

        /// <summary>Forgets the current flight, so a respawn or a car righting itself is not a landing.</summary>
        public void ResetAir()
        {
            airborne = 0f;
            wasAirborne = false;
            restingFor = 0f;
        }

        /// <summary>Nitrous bottle and perfect starts: a short strong push that costs no meter. The brake ends it.</summary>
        public void Burst(float seconds) => burstUntil = Mathf.Max(burstUntil, Time.time + seconds);

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            var commands = car.Commands;
            bool grounded = car.GroundedWheels >= 2;
            float speed = body.linearVelocity.magnitude;

            // Air time and landings. A car lying on its roof or a side has no wheel down either,
            // but it is not flying: that time is not air, and getting back on the wheels is no landing.
            bool resting = speed < RestingSpeed || car.GroundedWheels is 1 or 2;
            if (resting && wasAirborne)
            {
                restingFor += dt;
                if (restingFor > RestingTime)
                    ResetAir();
            }
            else
            {
                restingFor = 0f;
            }

            if (car.GroundedWheels == 0)
            {
                airborne += dt;
                wasAirborne = true;
            }
            else if (wasAirborne && car.GroundedWheels >= 3)
            {
                if (airborne >= MinAirTime)
                {
                    float tilt = Vector3.Angle(transform.up, Vector3.up);
                    if (tilt < CleanLandingTilt)
                    {
                        Add(0.06f + 0.1f * airborne);
                        OnLanding?.Invoke(airborne);
                    }
                    else
                    {
                        body.linearVelocity *= 0.8f;
                        OnBadLanding?.Invoke(8f + 12f * airborne);
                        OnLanding?.Invoke(-airborne);
                    }
                }

                AirTime = airborne;
                airborne = 0f;
                wasAirborne = false;
            }

            // Filling.
            Drifting = grounded && speed > 11f && Mathf.Abs(car.BodySlipAngle) > 10f && Mathf.Abs(car.BodySlipAngle) < 70f;
            if (Drifting)
                Add(DriftFill * dt);
            if (InSlipstream)
                Add(SlipstreamFill * dt);

            // Spending. Braking puts out a bottle's push: in the 16:43 playtest one carried a car
            // into the chicane with the brake fully on.
            if (commands.Brake > 0.3f && Bursting)
                burstUntil = 0f;
            bool bursting = Bursting;
            Boosting = grounded && car.ForwardSpeed > -1f && speed < MaxBoostSpeed && (bursting || commands.Nitro && meter > 0f);
            if (Boosting)
            {
                if (!bursting)
                    meter = Mathf.Max(0f, meter - Drain * dt);
                Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                body.AddForce(forward * (bursting ? BurstAcceleration : BoostAcceleration), ForceMode.Acceleration);
            }

            if (flame != null && flame.activeSelf != Boosting)
                flame.SetActive(Boosting);
        }
    }
}
