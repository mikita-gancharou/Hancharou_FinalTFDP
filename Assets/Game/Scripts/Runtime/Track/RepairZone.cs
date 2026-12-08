using Racing.Combat;
using Racing.Race;
using UnityEngine;

namespace Racing.Track
{
    /// <summary>The repair zone inside the joker: driving through it patches the chassis.</summary>
    [RequireComponent(typeof(Collider))]
    public sealed class RepairZone : MonoBehaviour
    {
        [Tooltip("Chassis health restored per second.")]
        public float chassisPerSecond = 25f;

        void OnTriggerStay(Collider other)
        {
            var body = other.attachedRigidbody;
            if (body == null || !body.TryGetComponent(out CarDamage damage) || damage.Wrecked)
                return;
            float dt = Time.fixedDeltaTime / Mathf.Max(1, body.GetComponents<Collider>().Length);
            damage.Repair(chassisPerSecond * dt);
            if (body.TryGetComponent(out RaceCar car) && Time.time > car.AlertUntil)
                car.Alert("REPAIRING", new Color(0.5f, 1f, 0.5f), 0.5f);
        }
    }
}
