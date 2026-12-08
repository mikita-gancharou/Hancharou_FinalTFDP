using Racing.Driving;
using UnityEngine;

namespace Racing.Effects
{
    /// <summary>
    /// Dust from wheels on loose ground, more with speed and slip; it hangs in the air and blinds
    /// followers. In water (a surface that splashes) the wheels throw spray instead, and a car
    /// that drives in throws a splash up both sides.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public sealed class CarDust : MonoBehaviour
    {
        public ParticleSystem dust;
        public ParticleSystem splash;

        [Tooltip("Particles per metre travelled per dusty wheel.")]
        public float perMetre = 0.5f;
        [Tooltip("Spray particles per metre travelled per wheel in water.")]
        public float sprayPerMetre = 2.5f;

        CarController car;
        float carry;
        float sprayCarry;
        bool[] wet = new bool[0];

        void Awake() => car = GetComponent<CarController>();

        void Update()
        {
            if (car == null || car.Body == null)
                return;
            if (wet.Length != car.WheelCount)
                wet = new bool[car.WheelCount];
            Vector3 velocity = car.Body.linearVelocity;
            float speed = velocity.magnitude;

            for (int i = 0; i < car.WheelCount; i++)
            {
                var wheel = car.GetWheel(i);
                bool inWater = wheel.Grounded && wheel.Surface != null && wheel.Surface.splashes;
                if (inWater && splash != null)
                    Spray(wheel, velocity, speed, !wet[i]);
                wet[i] = inWater;

                if (dust == null || speed < 4f || !wheel.Grounded || wheel.Surface == null || !wheel.Surface.emitsDust)
                    continue;
                float slip = 1f + Mathf.Abs(wheel.SlipRatio) * 3f + Mathf.Abs(wheel.SlipAngle) / 15f;
                carry += speed * Time.deltaTime * perMetre * slip * 0.5f;
                int count = (int)carry;
                if (count <= 0)
                    continue;
                carry -= count;
                var emit = new ParticleSystem.EmitParams
                {
                    position = wheel.ContactPoint + Vector3.up * 0.2f,
                    velocity = -velocity * 0.15f + Vector3.up * 1.2f + Random.insideUnitSphere,
                    applyShapeToPosition = false,
                };
                dust.Emit(emit, Mathf.Min(count, 4));
            }
        }

        /// <summary>Spray off one wheel: thrown up and out to its side, more the faster it goes; a burst when it first hits the water.</summary>
        void Spray(in WheelState wheel, Vector3 velocity, float speed, bool entering)
        {
            if (speed < 2f)
                return;
            Vector3 side = Vector3.ProjectOnPlane(wheel.ContactPoint - car.Body.worldCenterOfMass, Vector3.up);
            side = Vector3.ProjectOnPlane(side, velocity).normalized;
            float strength = Mathf.Clamp01(speed / 25f);
            int count;
            if (entering && speed > 6f)
            {
                count = Mathf.RoundToInt(6f + 14f * strength);
            }
            else
            {
                sprayCarry += speed * Time.deltaTime * sprayPerMetre * 0.25f;
                count = Mathf.Min((int)sprayCarry, 6);
                sprayCarry -= (int)sprayCarry;
            }

            for (int k = 0; k < count; k++)
            {
                var emit = new ParticleSystem.EmitParams
                {
                    position = wheel.ContactPoint + Vector3.up * 0.15f + Random.insideUnitSphere * 0.2f,
                    velocity = velocity * 0.35f + side * Random.Range(1f, 2f + 4f * strength)
                               + Vector3.up * Random.Range(1.5f, 2f + 4f * strength) + Random.insideUnitSphere * 0.8f,
                    applyShapeToPosition = false,
                };
                splash.Emit(emit, 1);
            }
        }
    }
}
