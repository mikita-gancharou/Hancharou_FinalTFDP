using Racing.Audio;
using Racing.Effects;
using Racing.Race;
using UnityEngine;

namespace Racing.Combat
{
    /// <summary>
    /// A rocket: homing hard on a locked target, or, fired without a lock, bending gently toward
    /// the nearest car in a narrow cone ahead of it (asked for in the 15:42 playtest: a quick
    /// shot missed by a car width). Explodes on what it hits.
    /// </summary>
    public sealed class Rocket : MonoBehaviour
    {
        const float Life = 3.5f;
        const float TurnRate = 110f;
        const float SeekTurnRate = 35f; // degrees a second without a lock
        const float SeekCone = 20f;
        const float SeekRange = 70f;
        const float Radius = 0.45f;
        const float BlastRadius = 6f;

        RaceCar owner;
        RaceCar target;
        RaceCar seeking;
        float nextSeek;
        Vector3 velocity;
        float damage;
        float born;
        RaceAssets assets;

        public void Launch(RaceCar shooter, Vector3 startVelocity, RaceCar lockTarget, float power, RaceAssets raceAssets)
        {
            owner = shooter;
            velocity = startVelocity;
            target = lockTarget;
            damage = power;
            assets = raceAssets;
            born = Time.time;
            if (target != null)
                target.Alert("ROCKET!", new Color(1f, 0.2f, 0.2f), 1.5f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (Time.time - born > Life)
            {
                Explode(transform.position, null);
                return;
            }

            if (target == null && Time.time >= nextSeek)
            {
                nextSeek = Time.time + 0.1f;
                seeking = Seek();
            }

            var homing = target != null ? target : seeking;
            if (homing != null)
            {
                Vector3 to = homing.transform.position + Vector3.up * 0.6f - transform.position;
                float speed = velocity.magnitude;
                float rate = target != null ? TurnRate : SeekTurnRate;
                velocity = Vector3.RotateTowards(velocity, to.normalized * speed, rate * Mathf.Deg2Rad * dt, 0f);
            }

            Vector3 step = velocity * dt;
            if (Physics.SphereCast(transform.position, Radius, step.normalized, out var hit, step.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                var hitCar = hit.rigidbody != null ? hit.rigidbody.GetComponent<RaceCar>() : null;
                if (hitCar == null || hitCar != owner || Time.time - born > 0.3f)
                {
                    Explode(hit.point, hitCar);
                    return;
                }
            }

            transform.position += step;
            if (velocity.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(velocity) * Quaternion.Euler(90f, 0f, 0f);
        }

        /// <summary>The nearest car, not the shooter and not wrecked, within SeekRange and SeekCone of where the rocket is heading.</summary>
        RaceCar Seek()
        {
            if (owner == null || owner.race == null || velocity.sqrMagnitude < 1f)
                return null;
            Vector3 heading = velocity.normalized;
            float cos = Mathf.Cos(SeekCone * Mathf.Deg2Rad);
            RaceCar best = null;
            float bestDistance = SeekRange;
            foreach (var car in owner.race.Cars)
            {
                if (car == owner || car.Damage != null && car.Damage.Wrecked)
                    continue;
                Vector3 offset = car.transform.position - transform.position;
                float distance = offset.magnitude;
                if (distance > bestDistance || distance < 1f || Vector3.Dot(offset / distance, heading) < cos)
                    continue;
                best = car;
                bestDistance = distance;
            }

            return best;
        }

        void Explode(Vector3 point, RaceCar direct)
        {
            if (assets != null)
            {
                Fx.Spawn(assets.explosion, point, Quaternion.identity, 2.5f);
                Sfx.Play(assets.explosionSound, point, 0.9f, 1.2f);
            }

            var attacker = owner != null ? owner.Damage : null;
            if (direct != null && direct.Damage != null)
            {
                direct.Damage.Hit(damage, attacker);
                direct.Car.Body.AddForceAtPosition((Vector3.up * 0.8f + velocity.normalized * 0.4f) * direct.Car.Body.mass * 5f, point, ForceMode.Impulse);
                direct.Alert("HIT!", new Color(1f, 0.3f, 0.2f), 1f);
            }

            if (owner != null && owner.race != null)
            {
                foreach (var car in owner.race.Cars)
                {
                    if (car == direct || car.Damage == null)
                        continue;
                    float distance = Vector3.Distance(car.transform.position, point);
                    if (distance > BlastRadius)
                        continue;
                    float share = 1f - distance / BlastRadius;
                    car.Damage.Hit(damage * 0.4f * share, car == owner ? null : attacker);
                    car.Car.Body.AddExplosionForce(car.Car.Body.mass * 4f * share, point, BlastRadius, 0.5f, ForceMode.Impulse);
                }
            }

            Destroy(gameObject);
        }
    }
}
