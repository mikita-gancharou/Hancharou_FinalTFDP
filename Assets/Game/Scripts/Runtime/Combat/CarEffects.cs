using Racing.Driving;
using UnityEngine;

namespace Racing.Combat
{
    /// <summary>
    /// Timed grip effects from traps: an oil slick takes grip from both axles, caltrops
    /// puncture the rear. Writes the car's grip scales and nothing else.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public sealed class CarEffects : MonoBehaviour
    {
        CarController car;
        float oilUntil, punctureUntil;
        float oilGrip = 1f, punctureGrip = 1f;

        public bool Slick => Time.time < oilUntil;
        public bool Punctured => Time.time < punctureUntil;

        void Awake() => car = GetComponent<CarController>();

        public void Oil(float grip, float seconds)
        {
            oilGrip = grip;
            oilUntil = Mathf.Max(oilUntil, Time.time + seconds);
        }

        public void Puncture(float grip, float seconds)
        {
            punctureGrip = grip;
            punctureUntil = Mathf.Max(punctureUntil, Time.time + seconds);
        }

        public void Clear()
        {
            oilUntil = punctureUntil = 0f;
        }

        void FixedUpdate()
        {
            float oil = Slick ? oilGrip : 1f;
            car.FrontGripScale = oil;
            car.RearGripScale = oil * (Punctured ? punctureGrip : 1f);
        }
    }
}
