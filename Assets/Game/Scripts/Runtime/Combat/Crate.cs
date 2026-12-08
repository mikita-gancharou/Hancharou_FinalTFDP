using Racing.Audio;
using Racing.Effects;
using Racing.Race;
using UnityEngine;

namespace Racing.Combat
{
    /// <summary>
    /// A supply crate dropped by the show plane. Falls slowly under its parachute, then is a
    /// plain physics box that can be shoved. Driving into it gives an item if a slot is free.
    /// </summary>
    public sealed class Crate : MonoBehaviour
    {
        public GameObject parachute;
        public RaceManager race;

        Rigidbody body;
        bool landed;
        bool taken;
        float born;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            born = Time.time;
            if (body != null)
                body.linearDamping = 1.3f;
        }

        void Update()
        {
            if (Time.time - born > 70f)
                Destroy(gameObject);
            if (transform.position.y < -60f)
                Destroy(gameObject);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (landed)
                return;
            landed = true;
            if (body != null)
                body.linearDamping = 0.1f;
            if (parachute != null)
                Destroy(parachute);
        }

        void OnTriggerEnter(Collider other)
        {
            if (taken || race == null)
                return;
            var rb = other.attachedRigidbody;
            if (rb == null || !rb.TryGetComponent(out RaceCar car) || car.Items == null || !car.Items.HasFreeSlot)
                return;
            if (car.Damage != null && car.Damage.Wrecked)
                return;

            var item = race.PickItem(car);
            if (item == null || !car.Items.Give(item))
                return;

            taken = true;
            car.Alert(item.displayName.ToUpperInvariant(), item.color, 1.5f);
            if (race.Assets != null)
            {
                Sfx.Play(race.Assets.pickup, transform.position, 0.9f);
                Fx.Spawn(race.Assets.sparks, transform.position, Quaternion.identity, 1f);
            }

            Destroy(gameObject);
        }
    }
}
