using System;
using Racing.Audio;
using Racing.Data;
using Racing.Driving;
using Racing.Effects;
using Racing.Race;
using Racing.Track;
using UnityEngine;

namespace Racing.Combat
{
    /// <summary>
    /// Chassis health (GDD §6). Hits from cars, walls, rockets and hazards wear it down:
    /// smoke and lost power, then fire, then a wreck. The train wrecks anything it touches.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public sealed class CarDamage : MonoBehaviour
    {
        const float CarHitThreshold = 3f;
        const float WallHitThreshold = 7f;
        const float CarHitDamage = 2.2f;
        const float WallHitDamage = 1.6f;
        const float TakedownWindow = 6f;

        static int nextId;
        int id;

        public RaceAssets assets;

        public float chassis = 100f;
        public float chassisMax = 100f;

        public bool Wrecked { get; private set; }
        public CarDamage LastAttacker => Time.time - lastAttackTime < TakedownWindow ? lastAttacker : null;
        public float ChassisFraction => chassisMax > 0f ? Mathf.Clamp01(chassis / chassisMax) : 0f;

        /// <summary>Victim, attacker (null for walls and accidents).</summary>
        public event Action<CarDamage, CarDamage> OnWrecked;

        /// <summary>Damage taken from anything, for the HUD flash.</summary>
        public event Action<float> OnHit;

        CarController car;
        Rigidbody body;
        Vector3 halfSize = new(0.9f, 0.3f, 2f);
        Vector3 bodyCenter;
        GameObject smoke, fire;
        CarDamage lastAttacker;
        float lastAttackTime = -99f;
        float lastImpactSound;

        void Awake()
        {
            id = ++nextId;
            car = GetComponent<CarController>();
            body = GetComponent<Rigidbody>();
            if (TryGetComponent(out BoxCollider box))
            {
                halfSize = box.size * 0.5f;
                bodyCenter = box.center;
            }
        }

        /// <summary>Fills health. Call once after spawning.</summary>
        public void Setup(RaceAssets raceAssets)
        {
            assets = raceAssets;
            chassisMax = car.stats != null ? car.stats.chassisHealth : 100f;
            chassis = chassisMax;
            UpdateCondition();
        }

        /// <summary>Damage from anything; the attacker gets the takedown if it wrecks the car.</summary>
        public void Hit(float amount, CarDamage attacker)
        {
            if (Wrecked || amount <= 0f)
                return;

            if (attacker != null && attacker != this)
            {
                lastAttacker = attacker;
                lastAttackTime = Time.time;
            }

            OnHit?.Invoke(amount);
            DamageChassis(amount);
        }

        public void DamageChassis(float amount)
        {
            if (Wrecked || amount <= 0f)
                return;
            chassis = Mathf.Max(0f, chassis - amount);
            UpdateCondition();
            if (chassis <= 0f)
                Wreck();
        }

        /// <summary>The repair item and the repair zone.</summary>
        public void Repair(float amount)
        {
            chassis = Mathf.Min(chassisMax, chassis + amount);
            UpdateCondition();
        }

        /// <summary>After a wreck's respawn: running again with half the chassis.</summary>
        public void Recover()
        {
            Wrecked = false;
            chassis = Mathf.Max(chassis, chassisMax * 0.5f);
            UpdateCondition();
        }

        void Wreck()
        {
            Wrecked = true;
            if (assets != null)
            {
                Fx.Spawn(assets.explosion, transform.position + Vector3.up, Quaternion.identity, 3f);
                Sfx.Play(assets.explosionSound, transform.position, 1f);
            }

            body.AddForce(Vector3.up * 6f + UnityEngine.Random.insideUnitSphere * 2f, ForceMode.VelocityChange);
            body.AddTorque(UnityEngine.Random.insideUnitSphere * 3f, ForceMode.VelocityChange);
            OnWrecked?.Invoke(this, LastAttacker);
        }

        void UpdateCondition()
        {
            float f = ChassisFraction;
            car.PowerScale = Wrecked ? 0f : f > 0.6f ? 1f : f > 0.3f ? 0.9f : 0.78f;
            SetEffect(ref smoke, assets != null ? assets.smoke : null, f < 0.6f && !Wrecked);
            SetEffect(ref fire, assets != null ? assets.fire : null, f < 0.3f && !Wrecked);
        }

        void SetEffect(ref GameObject effect, GameObject prefab, bool on)
        {
            if (on && effect == null && prefab != null)
            {
                effect = Instantiate(prefab, transform);
                effect.transform.localPosition = bodyCenter + new Vector3(0f, halfSize.y + 0.1f, halfSize.z * 0.6f);
            }
            else if (!on && effect != null)
            {
                Destroy(effect);
                effect = null;
            }
        }

        void OnCollisionEnter(Collision collision)
        {
            if (Wrecked || collision.contactCount == 0)
                return;

            if (collision.collider.GetComponentInParent<TrainCar>() != null)
            {
                DamageChassis(chassisMax * 10f);
                return;
            }

            var contact = collision.GetContact(0);
            float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            var other = collision.rigidbody != null ? collision.rigidbody.GetComponent<CarDamage>() : null;

            if (other != null)
            {
                if (speed < CarHitThreshold)
                    return;
                Hit((speed - CarHitThreshold) * CarHitDamage, other);
                Feedback(contact.point, speed, id < other.id);
            }
            else if (collision.rigidbody == null || collision.rigidbody.mass > 200f)
            {
                if (speed < WallHitThreshold)
                {
                    if (speed > 3f) Feedback(contact.point, speed, true);
                    return;
                }

                Hit((speed - WallHitThreshold) * WallHitDamage, null);
                Feedback(contact.point, speed, true);
            }
        }

        void Feedback(Vector3 point, float speed, bool playSound)
        {
            if (assets == null)
                return;
            if (speed > 4f)
                Fx.Spawn(assets.sparks, point, Quaternion.identity, 1f);
            if (playSound && Time.time - lastImpactSound > 0.15f)
            {
                lastImpactSound = Time.time;
                Sfx.Play(assets.impact, point, Mathf.Clamp01(speed / 18f), UnityEngine.Random.Range(0.85f, 1.1f));
            }
        }
    }
}
