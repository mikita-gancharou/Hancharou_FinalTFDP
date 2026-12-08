using System;
using UnityEngine;

namespace Racing.Combat
{
    /// <summary>A thrown thing in flight: a small box on an arc, then a callback where it lands.</summary>
    public sealed class Lobbed : MonoBehaviour
    {
        Vector3 from, to;
        float duration, start;
        Action landed;
        Transform visual;

        public void Begin(Vector3 origin, Vector3 target, float seconds, Action onLanded)
        {
            from = origin;
            to = target;
            duration = Mathf.Max(0.05f, seconds);
            start = Time.time;
            landed = onLanded;
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(box.GetComponent<Collider>());
            box.transform.SetParent(transform, false);
            box.transform.localScale = Vector3.one * 0.35f;
            visual = box.transform;
            transform.position = from;
        }

        void Update()
        {
            float t = (Time.time - start) / duration;
            if (t >= 1f)
            {
                landed?.Invoke();
                Destroy(gameObject);
                return;
            }

            Vector3 p = Vector3.Lerp(from, to, t);
            p.y += Mathf.Sin(t * Mathf.PI) * Mathf.Min(6f, Vector3.Distance(from, to) * 0.25f);
            transform.position = p;
            visual.Rotate(400f * Time.deltaTime, 230f * Time.deltaTime, 0f);
        }
    }
}
