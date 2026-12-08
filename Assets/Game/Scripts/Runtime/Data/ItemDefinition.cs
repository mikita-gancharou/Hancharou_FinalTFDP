using UnityEngine;

namespace Racing.Data
{
    public enum ItemRole
    {
        Offense,
        Defense,
        Mobility,
        Trap,
    }

    /// <summary>What an item does when used; each kind has its behaviour in <c>CarItems</c>.</summary>
    public enum ItemKind
    {
        Rocket,
        Harpoon,
        Caltrops,
        Oil,
        Repair,
        Nitrous,
    }

    /// <summary>
    /// One pickup type. Behavior lives in components; this asset holds what designers tune.
    /// </summary>
    [CreateAssetMenu(menuName = "Racing/Item Definition", fileName = "Item")]
    public sealed class ItemDefinition : ScriptableObject
    {
        public string displayName = "Item";
        public Sprite icon;
        public ItemRole role = ItemRole.Offense;
        public ItemKind kind = ItemKind.Rocket;

        [Tooltip("Colour of the roof model and the HUD icon.")]
        public Color color = Color.white;

        [Tooltip("Damage, repair or boost strength, depending on the kind.")]
        [Min(0f)] public float power = 30f;

        [Tooltip("Seconds an effect lasts: slick, puncture, reel-in, burst.")]
        [Min(0f)] public float duration = 2f;

        [Tooltip("Shown on the roof mount while the item is held.")]
        public GameObject roofModel;

        [Header("Use")]
        [Tooltip("Can be fired backward by using it while looking back.")]
        public bool canUseBackward = true;

        [Tooltip("Holding the button charges range, lock-on or power.")]
        public bool chargeable;

        [Min(0f)] public float maxChargeSeconds = 1.5f;

        [Header("Distribution")]
        [Tooltip("X: race position, 0 = leader, 1 = last. Y: relative drop weight.")]
        public AnimationCurve dropWeightByPosition = AnimationCurve.Linear(0f, 1f, 1f, 1f);

        public float DropWeight(float normalizedPosition) =>
            Mathf.Max(0f, dropWeightByPosition.Evaluate(Mathf.Clamp01(normalizedPosition)));
    }
}
