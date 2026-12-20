using System.Collections.Generic;
using UnityEngine;

namespace Navigation
{
    public sealed class DistanceSensors : MonoBehaviour
    {
        [SerializeField, Min(0.01f)] private float range = 3f;
        [SerializeField, Min(0f)] private float nearDistance = 1.25f;
        [SerializeField, Min(0f)] private float middleDistance = 2f;
        [SerializeField] private LayerMask obstacles = Physics2D.DefaultRaycastLayers;

        private readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(8);
        private Rigidbody2D vehicle;
        private SpriteRenderer[] rays;
        private ContactFilter2D filter;

        public readonly struct Reading
        {
            public readonly float Angle;
            public readonly float Distance;
            public readonly bool HasHit;
            public readonly Color Color;

            public Reading(float angle, float distance, bool hasHit, Color color)
            {
                Angle = angle;
                Distance = distance;
                HasHit = hasHit;
                Color = color;
            }
        }

        private Reading[] readings;
        public IReadOnlyList<Reading> Readings => readings;
        public float Range => range;
        public LayerMask Obstacles => obstacles;

        private void OnEnable()
        {
            vehicle = GetComponentInParent<Rigidbody2D>();
            rays = GetComponentsInChildren<SpriteRenderer>();
            readings = new Reading[rays.Length];
            Sample();
        }

        private void FixedUpdate() => Sample();

        private void Update()
        {
            if (Time.timeScale == 0) Sample();
        }

        private void Sample()
        {
            filter.SetLayerMask(obstacles);
            filter.useTriggers = false;
            Vector2 origin = transform.position;

            for (int i = 0; i < rays.Length; i++)
            {
                SpriteRenderer ray = rays[i];
                Vector2 direction = ray.transform.right;
                Physics2D.Raycast(origin, direction, filter, hits, range);

                float distance = range;
                bool hasHit = false;
                foreach (RaycastHit2D hit in hits)
                {
                    if (vehicle != null && hit.rigidbody == vehicle)
                        continue;

                    distance = hit.distance;
                    hasHit = true;
                    break;
                }

                float angle = Vector2.SignedAngle(transform.right, direction);
                if (Mathf.Abs(angle) > 179.9f) angle = 180f;
                Color color = GetColor(distance, hasHit);
                readings[i] = new Reading(angle, distance, hasHit, color);

                Vector3 scale = ray.transform.localScale;
                scale.x = distance / ray.sprite.bounds.size.x;
                ray.transform.localScale = scale;
                ray.transform.position = origin + direction * (distance * 0.5f);
                ray.color = color;
            }
        }

        private Color GetColor(float distance, bool hasHit)
        {
            if (!hasHit || distance >= middleDistance)
                return new Color32(6, 114, 77, 255);

            if (distance >= nearDistance)
                return new Color32(145, 89, 0, 255);

            return new Color32(193, 45, 61, 255);
        }
    }
}
