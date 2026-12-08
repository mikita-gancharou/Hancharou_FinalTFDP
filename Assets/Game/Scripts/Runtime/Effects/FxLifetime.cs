using UnityEngine;

namespace Racing.Effects
{
    /// <summary>Destroys a spawned effect after its life and keeps the live count honest.</summary>
    public sealed class FxLifetime : MonoBehaviour
    {
        public float life = 3f;

        void Start() => Destroy(gameObject, life);

        void OnDestroy() => Fx.Released();
    }
}
