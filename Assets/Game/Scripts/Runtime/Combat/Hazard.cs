using System.Collections.Generic;
using Racing.Data;
using Racing.Race;
using UnityEngine;

namespace Racing.Combat
{
    /// <summary>
    /// A trap on the road: an oil slick takes grip from every wheel, caltrops puncture the rear.
    /// Thrown forward in an arc, or dropped behind. Its owner is immune for a moment so a drop
    /// does not catch the car that dropped it. The oldest go first when there are too many.
    /// </summary>
    public sealed class Hazard : MonoBehaviour
    {
        const int MaxLive = 14;
        static readonly List<Hazard> Live = new();

        public ItemKind kind;
        public float duration = 2f;
        public float life = 30f;

        RaceCar owner;
        float born;
        readonly Dictionary<Rigidbody, float> lastHit = new();

        /// <summary>Lobs the hazard to land range metres ahead (0 drops it where it is).</summary>
        public static void Throw(GameObject prefab, ItemDefinition item, RaceCar owner, Vector3 from, Vector3 direction, float range)
        {
            Vector3 target = from + direction * range;
            if (Physics.Raycast(target + Vector3.up * 6f, Vector3.down, out var hit, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                target = hit.point;
            else
                target.y = from.y - 1f;

            var flyer = new GameObject("Thrown " + item.displayName).AddComponent<Lobbed>();
            flyer.Begin(from, target, range > 1f ? 0.25f + range / 40f : 0.15f, () => Place(prefab, item, owner, target));
        }

        static void Place(GameObject prefab, ItemDefinition item, RaceCar owner, Vector3 ground)
        {
            GameObject go;
            if (prefab != null)
            {
                go = Instantiate(prefab, ground + Vector3.up * 0.03f, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            }
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(go.GetComponent<Collider>());
                go.transform.position = ground + Vector3.up * 0.03f;
                go.transform.localScale = new Vector3(5f, 0.02f, 5f);
            }

            var trigger = go.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(1f, 60f, 1f);
            var hazard = go.AddComponent<Hazard>();
            hazard.kind = item.kind;
            hazard.duration = item.duration;
            hazard.owner = owner;
        }

        void OnEnable()
        {
            born = Time.time;
            Live.Add(this);
            while (Live.Count > MaxLive)
            {
                var oldest = Live[0];
                Live.RemoveAt(0);
                if (oldest != null) Destroy(oldest.gameObject);
            }
        }

        void OnDisable() => Live.Remove(this);

        void Update()
        {
            if (Time.time - born > life)
                Destroy(gameObject);
        }

        void OnTriggerStay(Collider other)
        {
            var body = other.attachedRigidbody;
            if (body == null || !body.TryGetComponent(out CarEffects effects))
                return;
            if (owner != null && body.gameObject == owner.gameObject && Time.time - born < 1.5f)
                return;
            if (lastHit.TryGetValue(body, out float last) && Time.time - last < duration + 0.5f)
                return;
            lastHit[body] = Time.time;

            body.TryGetComponent(out RaceCar car);
            if (kind == ItemKind.Oil)
            {
                effects.Oil(0.4f, duration);
                body.AddTorque(Vector3.up * Random.Range(-1f, 1f) * 1.5f, ForceMode.VelocityChange);
                car?.Alert("OIL!", new Color(0.6f, 0.6f, 1f), 1.2f);
            }
            else
            {
                effects.Puncture(0.5f, duration);
                if (body.TryGetComponent(out CarDamage damage))
                    damage.Hit(6f, owner != null ? owner.Damage : null);
                car?.Alert("PUNCTURE!", new Color(1f, 0.6f, 0.2f), 1.5f);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetLive() => Live.Clear();
    }
}
