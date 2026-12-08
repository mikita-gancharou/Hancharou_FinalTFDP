using System.Collections.Generic;
using Racing.Data;
using UnityEngine;

namespace Racing.Driving
{
    /// <summary>
    /// Marks the colliders on this object as a surface. Wheels look the surface up from their
    /// ray hit; colliders without a tag count as the car's default surface.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SurfaceTag : MonoBehaviour
    {
        static readonly Dictionary<Collider, SurfaceTag> Registry = new();

        public SurfaceDefinition surface;

        readonly List<Collider> registered = new();

        public static SurfaceDefinition Find(Collider collider) =>
            collider != null && Registry.TryGetValue(collider, out var tag) ? tag.surface : null;

        void OnEnable()
        {
            GetComponents(registered);
            foreach (var c in registered)
                Registry[c] = this;
        }

        void OnDisable()
        {
            foreach (var c in registered)
                Registry.Remove(c);
            registered.Clear();
        }

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearOnEnterPlayMode() => Registry.Clear();
#endif
    }
}
