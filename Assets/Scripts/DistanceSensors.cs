using System.Collections.Generic;
using UnityEngine;

namespace Navigation
{
    public sealed class DistanceSensors : MonoBehaviour
    {
        [SerializeField, Min(0.01f)] private float range = 3f;
        [SerializeField, Min(0f)] private float nearDistance = 1.25f;
        [SerializeField, Min(0f)] private float middleDistance = 2f;
        [SerializeField, Min(0.1f)] private float pathProbeDistance = 1.5f;
        [SerializeField, Range(5f, 45f)] private float pathProbeAngle = 25f;
        [SerializeField, Min(0f)] private float pathMargin = 0.12f;
        [SerializeField] private LayerMask obstacles = Physics2D.DefaultRaycastLayers;

        private readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(8);
        private readonly RaycastHit2D[] pathHits = new RaycastHit2D[16];
        private Rigidbody2D vehicle;
        private CarMovement movement;
        private Collider2D vehicleCollider;
        private BoxCollider2D vehicleBox;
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
        public float ForwardPathClearance { get; private set; }
        public float LeftPathClearance { get; private set; }
        public float RightPathClearance { get; private set; }
        public float NoseClearance { get; private set; }
        public float ReverseLeft { get; private set; }
        public float ReverseRight { get; private set; }

        private void OnEnable()
        {
            vehicle = GetComponentInParent<Rigidbody2D>();
            movement = GetComponentInParent<CarMovement>();
            vehicleCollider = vehicle != null ? vehicle.GetComponent<Collider2D>() : null;
            vehicleBox = vehicle != null ? vehicle.GetComponent<BoxCollider2D>() : null;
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

            NoseClearance = movement != null ? movement.ForwardClearance(.15f) : .15f;
            ReverseLeft = movement != null ? movement.ReverseClearance(.15f, .9f) : 0;
            ReverseRight = movement != null ? movement.ReverseClearance(.15f, -.9f) : 0;
            ForwardPathClearance = ProbePath(0);
            LeftPathClearance = ProbePath(pathProbeAngle);
            RightPathClearance = ProbePath(-pathProbeAngle);
        }

        // Указатель проверяет полосу шириной с кузов до самой цели.
        // Дальность остальных датчиков остаётся прежней.
        public float GoalClearance(Vector2 toGoal)
        {
            float distance = toGoal.magnitude;
            if (distance <= 0f) return 0f;
            float radius = vehicleBox != null
                ? vehicleBox.size.y * Mathf.Abs(vehicleBox.transform.lossyScale.y) * .5f : 0f;
            Physics2D.CircleCast(transform.position, radius, toGoal.normalized, filter, hits, distance);
            foreach (var hit in hits)
                if (vehicle == null || hit.rigidbody != vehicle)
                    return hit.distance;
            return distance;
        }

        private float ProbePath(float relativeAngle)
        {
            if (vehicle == null || vehicleCollider == null)
                return pathProbeDistance;

            Vector2 origin = vehicleCollider.bounds.center;
            Vector2 size = vehicleCollider.bounds.size;
            float angle = 0;
            if (vehicleBox != null)
            {
                Vector3 scale = vehicleBox.transform.lossyScale;
                size = Vector2.Scale(vehicleBox.size, new Vector2(Mathf.Abs(scale.x), Mathf.Abs(scale.y)));
                size += Vector2.one * (2 * pathMargin);
                origin = vehicleBox.transform.TransformPoint(vehicleBox.offset);
                angle = vehicleBox.transform.eulerAngles.z + relativeAngle;
            }
            Vector2 direction = Quaternion.Euler(0, 0, relativeAngle) * (Vector2)vehicle.transform.right;
            int count = Physics2D.BoxCastNonAlloc(origin, size, angle, direction,
                pathHits, pathProbeDistance, obstacles);

            float clearance = pathProbeDistance;
            for (int i = 0; i < count; i++)
            {
                RaycastHit2D hit = pathHits[i];
                if (hit.collider == null || hit.collider.isTrigger || hit.rigidbody == vehicle)
                    continue;
                clearance = Mathf.Min(clearance, hit.distance);
            }
            return clearance;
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
