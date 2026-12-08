using UnityEngine;

namespace Racing.Race
{
    /// <summary>The show plane crossing the sky over an air drop.</summary>
    public sealed class Flyover : MonoBehaviour
    {
        Vector3 velocity;

        public void Begin(Vector3 over, Vector2 direction, float speed)
        {
            Vector3 dir = new Vector3(direction.x, 0f, direction.y).normalized;
            if (dir == Vector3.zero) dir = Vector3.forward;
            transform.position = over - dir * speed * 4f;
            transform.rotation = Quaternion.LookRotation(dir);
            velocity = dir * speed;
            Destroy(gameObject, 9f);
        }

        void Update() => transform.position += velocity * Time.deltaTime;
    }
}
