using UnityEngine;

namespace Navigation
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CarMovement), typeof(Rigidbody2D))]
    public sealed class TraceTracer : MonoBehaviour
    {
        [SerializeField] private Material lineMaterial;
        [SerializeField] private Color color = new Color32(40, 116, 218, 210);
        [SerializeField, Min(0.01f)] private float width = 0.055f;
        [SerializeField, Min(0.01f)] private float pointSpacing = 0.08f;

        private CarMovement movement;
        private Rigidbody2D body;
        private LineRenderer line;
        private Vector2 lastPoint;

        private void Awake()
        {
            movement = GetComponent<CarMovement>();
            body = GetComponent<Rigidbody2D>();
            line = gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = lineMaterial;
            line.sortingOrder = -1;
            line.widthMultiplier = width;
            line.startColor = line.endColor = color;
            line.numCornerVertices = 3;
            line.numCapVertices = 3;
        }

        private void OnEnable()
        {
            movement.PositionReset += Clear;
            Clear();
        }

        private void OnDisable()
        {
            movement.PositionReset -= Clear;
            line.positionCount = 0;
        }

        public void Clear()
        {
            lastPoint = body.position;
            line.positionCount = 1;
            line.SetPosition(0, lastPoint);
        }

        private void FixedUpdate()
        {
            Vector2 point = body.position;
            if ((point - lastPoint).sqrMagnitude < pointSpacing * pointSpacing)
                return;

            int index = line.positionCount;
            line.positionCount = index + 1;
            line.SetPosition(index, point);
            lastPoint = point;
        }
    }
}
