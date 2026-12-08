using UnityEngine;

namespace Racing.Effects
{
    /// <summary>One-shot particle effects: spawned from a prefab, gone after a while.</summary>
    public static class Fx
    {
        const int MaxLive = 40;
        static int live;

        public static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, float life = 3f, Transform parent = null)
        {
            if (prefab == null || live >= MaxLive)
                return null;
            var go = Object.Instantiate(prefab, position, rotation, parent);
            live++;
            go.AddComponent<FxLifetime>().life = life;
            return go;
        }

        internal static void Released() => live = Mathf.Max(0, live - 1);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCount() => live = 0;
    }
}
