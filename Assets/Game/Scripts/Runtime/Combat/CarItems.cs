using System.Collections;
using Racing.Audio;
using Racing.Data;
using Racing.Driving;
using Racing.Effects;
using Racing.Race;
using UnityEngine;

namespace Racing.Combat
{
    /// <summary>
    /// Two item slots (GDD §7). The use button fires the active item, forward by default and
    /// backward while looking back; chargeable items fire on release, with range or lock-on
    /// growing while held. The swap button switches slots. The held item sits on the roof so
    /// rivals can see it.
    /// </summary>
    [DefaultExecutionOrder(55)]
    [RequireComponent(typeof(CarController))]
    public sealed class CarItems : MonoBehaviour
    {
        const float LockCone = 25f;
        const float LockRange = 120f;
        const float HarpoonRange = 70f;

        public RaceAssets assets;

        public readonly ItemDefinition[] slots = new ItemDefinition[2];
        public int Active { get; private set; }
        public float Charge { get; private set; }
        public bool Charging { get; private set; }
        public RaceCar LockTarget { get; private set; }
        public ItemDefinition ActiveItem => slots[Active];

        CarController car;
        RaceCar owner;
        Transform roof;
        GameObject roofModel;
        bool wasHeld;
        LineRenderer line;

        void Awake() => car = GetComponent<CarController>();

        void Start()
        {
            owner = GetComponent<RaceCar>();
            roof = new GameObject("RoofMount").transform;
            roof.SetParent(transform, false);
            var bounds = new Bounds(transform.position, Vector3.zero);
            foreach (var c in GetComponents<BoxCollider>())
                bounds.Encapsulate(c.bounds);
            // The body model can stand taller than its colliders; keep the item above the roof you see.
            if (TryGetComponent(out CarPaintable paintable))
            {
                foreach (var r in paintable.renderers)
                    if (r != null) bounds.Encapsulate(r.bounds);
            }
            roof.position =new Vector3(transform.position.x, bounds.max.y + 0.25f, transform.position.z);
            UpdateRoof();
        }

        public bool HasFreeSlot => slots[0] == null || slots[1] == null;

        public bool Give(ItemDefinition item)
        {
            if (item == null)
                return false;
            if (slots[Active] == null) slots[Active] = item;
            else if (slots[1 - Active] == null) slots[1 - Active] = item;
            else return false;
            UpdateRoof();
            return true;
        }

        public void Clear()
        {
            slots[0] = slots[1] = null;
            UpdateRoof();
        }

        void FixedUpdate()
        {
            var commands = car.Commands;
            float dt = Time.fixedDeltaTime;

            if (commands.SwapItemPressed)
            {
                Active = 1 - Active;
                Charge = 0f;
                Charging = false;
                UpdateRoof();
            }

            bool held = commands.UseItemHeld;
            bool blocked = owner != null && (owner.Frozen || owner.Damage != null && owner.Damage.Wrecked);
            var item = ActiveItem;

            if (blocked || item == null)
            {
                Charging = false;
                Charge = 0f;
                LockTarget = null;
                wasHeld = held;
                return;
            }

            // Oil and caltrops go down behind the car unless the driver looks back to throw them
            // ahead: dropped in front, the thrower drives into them first (playtest 2026-12-04).
            bool dropsBehind = item.kind is ItemKind.Oil or ItemKind.Caltrops;
            bool backward = dropsBehind ? !commands.LookBack : commands.LookBack && item.canUseBackward;
            if (item.chargeable)
            {
                if (held)
                {
                    Charging = true;
                    Charge = Mathf.Min(item.maxChargeSeconds, Charge + dt);
                    LockTarget = item.kind == ItemKind.Rocket && Charge > 0.4f ? FindTarget(backward, LockRange, LockCone) : null;
                    if (LockTarget != null)
                        LockTarget.Alert("LOCK-ON!", new Color(1f, 0.25f, 0.2f), 0.3f);
                }
                else if (wasHeld)
                {
                    Use(item, backward, Charge / Mathf.Max(0.01f, item.maxChargeSeconds));
                    Charging = false;
                    Charge = 0f;
                    LockTarget = null;
                }
            }
            else if (held && !wasHeld)
            {
                Use(item, backward, 0f);
            }

            wasHeld = held;
        }

        /// <summary>The nearest car in a cone ahead (or behind) within range.</summary>
        public RaceCar FindTarget(bool backward, float range, float cone)
        {
            if (owner == null || owner.race == null)
                return null;
            Vector3 forward = backward ? -transform.forward : transform.forward;
            float cos = Mathf.Cos(cone * Mathf.Deg2Rad);
            RaceCar best = null;
            float bestDistance = range;
            foreach (var other in owner.race.Cars)
            {
                if (other == owner || other.Damage != null && other.Damage.Wrecked)
                    continue;
                Vector3 offset = other.transform.position - transform.position;
                float distance = offset.magnitude;
                if (distance > bestDistance || distance < 1f)
                    continue;
                if (Vector3.Dot(offset / distance, forward) < cos)
                    continue;
                best = other;
                bestDistance = distance;
            }

            return best;
        }

        void Use(ItemDefinition item, bool backward, float charge)
        {
            slots[Active] = null;
            UpdateRoof();
            Vector3 direction = Vector3.ProjectOnPlane(backward ? -transform.forward : transform.forward, Vector3.up).normalized;
            Vector3 origin = roof.position + direction * 2.6f;

            switch (item.kind)
            {
                case ItemKind.Rocket:
                {
                    var target = charge >= 0.3f ? FindTarget(backward, LockRange, LockCone) : null;
                    var rocket = SpawnObject(assets != null ? assets.rocket : null, origin, Quaternion.LookRotation(direction), PrimitiveType.Capsule, new Vector3(0.3f, 0.6f, 0.3f), item.color);
                    var behaviour = rocket.AddComponent<Rocket>();
                    float speed = 70f + Mathf.Max(0f, Vector3.Dot(car.Body.linearVelocity, direction));
                    behaviour.Launch(owner, direction * speed, target, item.power, assets);
                    if (assets != null)
                        Sfx.Play(assets.rocketSound, origin, 0.9f);
                    break;
                }
                case ItemKind.Harpoon:
                    StartCoroutine(Harpoon(FindTarget(backward, backward ? HarpoonRange * 0.7f : HarpoonRange, 30f), backward, item));
                    break;
                case ItemKind.Caltrops:
                case ItemKind.Oil:
                {
                    var prefab = assets == null ? null : item.kind == ItemKind.Oil ? assets.oilSlick : assets.caltrops;
                    float range = backward ? 0f : (item.kind == ItemKind.Oil ? 14f : 12f + 26f * charge) + car.Body.linearVelocity.magnitude * 0.6f;
                    Vector3 from = backward ? transform.position - transform.forward * 3.5f + Vector3.up : origin;
                    Hazard.Throw(prefab, item, owner, from, direction, range);
                    if (assets != null)
                        Sfx.Play(assets.scrape, from, 0.5f, 1.6f);
                    break;
                }
                case ItemKind.Repair:
                    GetComponent<CarDamage>()?.Repair(item.power);
                    if (assets != null)
                    {
                        Fx.Spawn(assets.sparks, transform.position + Vector3.up, Quaternion.identity, 1f);
                        Sfx.Play(assets.scrape, transform.position, 0.9f, 0.7f);
                    }
                    owner?.Alert("REPAIRED", new Color(0.5f, 1f, 0.5f), 1.5f);
                    break;
                case ItemKind.Nitrous:
                {
                    var nitro = GetComponent<CarNitro>();
                    nitro?.Burst(item.duration);
                    nitro?.Add(0.2f);
                    // CarAudio plays the push itself, the same as for the meter's nitro.
                    break;
                }
            }
        }

        IEnumerator Harpoon(RaceCar target, bool backward, ItemDefinition item)
        {
            if (line == null)
            {
                line = new GameObject("Harpoon Line").AddComponent<LineRenderer>();
                line.transform.SetParent(transform, false);
                line.widthMultiplier = 0.08f;
                line.positionCount = 2;
                if (assets != null) line.sharedMaterial = assets.lineMaterial;
            }

            line.enabled = true;
            float end = Time.time + (target != null ? item.duration : 0.35f);
            Vector3 miss = roof.position + (backward ? -transform.forward : transform.forward) * 40f;
            if (target != null)
                target.Alert(backward ? "HOOKED!" : "HARPOONED!", new Color(1f, 0.45f, 0.2f), item.duration);

            while (Time.time < end && target != null && !(target.Damage != null && target.Damage.Wrecked))
            {
                line.SetPosition(0, roof.position);
                line.SetPosition(1, target.transform.position + Vector3.up * 0.8f);
                Vector3 offset = target.transform.position - transform.position;
                if (offset.magnitude < 6f)
                    break;
                yield return new WaitForFixedUpdate();
                var otherBody = target.Car.Body;
                if (backward)
                {
                    // Drag the chaser back: a pull against its own motion.
                    Vector3 v = otherBody.linearVelocity;
                    otherBody.AddForce(-v.normalized * item.power, ForceMode.Acceleration);
                }
                else
                {
                    // Reel yourself in toward the car ahead.
                    car.Body.AddForce(offset.normalized * item.power, ForceMode.Acceleration);
                }
            }

            if (target == null)
            {
                float stop = Time.time + 0.3f;
                while (Time.time < stop)
                {
                    line.SetPosition(0, roof.position);
                    line.SetPosition(1, miss);
                    yield return null;
                }
            }

            line.enabled = false;
        }

        static GameObject SpawnObject(GameObject prefab, Vector3 position, Quaternion rotation, PrimitiveType fallback, Vector3 scale, Color color)
        {
            if (prefab != null)
                return Instantiate(prefab, position, rotation);
            var go = GameObject.CreatePrimitive(fallback);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = scale;
            return go;
        }

        void UpdateRoof()
        {
            if (roof == null)
                return;
            if (roofModel != null)
                Destroy(roofModel);
            var item = ActiveItem;
            if (item == null)
                return;

            if (item.roofModel != null)
            {
                roofModel = Instantiate(item.roofModel, roof, false);
                return;
            }

            roofModel = GameObject.CreatePrimitive(item.kind switch
            {
                ItemKind.Rocket => PrimitiveType.Capsule,
                ItemKind.Harpoon => PrimitiveType.Cylinder,
                ItemKind.Nitrous => PrimitiveType.Cylinder,
                ItemKind.Oil => PrimitiveType.Cylinder,
                _ => PrimitiveType.Cube,
            });
            Destroy(roofModel.GetComponent<Collider>());
            roofModel.transform.SetParent(roof, false);
            roofModel.transform.localScale = item.kind == ItemKind.Rocket ? new Vector3(0.25f, 0.55f, 0.25f) : new Vector3(0.45f, 0.3f, 0.45f);
            if (item.kind == ItemKind.Rocket || item.kind == ItemKind.Harpoon)
                roofModel.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var renderer = roofModel.GetComponent<MeshRenderer>();
            if (assets != null && assets.markerMaterial != null)
            {
                renderer.material = assets.markerMaterial;
                renderer.material.color = item.color;
            }
        }
    }
}
