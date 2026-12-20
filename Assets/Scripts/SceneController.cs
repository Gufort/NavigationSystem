using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Navigation
{
    public sealed class SceneController : MonoBehaviour
    {
        public static SceneController Instance { get; private set; }

        [SerializeField] private DistanceSensors sensors;
        [SerializeField] private TMP_Text readingTemplate;
        [SerializeField] private Camera fieldCamera;
        [SerializeField] private Transform goal;
        [SerializeField] private SpriteRenderer goalRing;

        private static readonly Rect FieldBounds = new Rect(-9f, -5f, 18f, 10f);
        private readonly Collider2D[] blockers = new Collider2D[1];

        private TMP_Text[] labels;
        private Image[] bars;

        public Transform Goal => goal;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Start()
        {
            int count = sensors.Readings.Count;
            labels = new TMP_Text[count];
            bars = new Image[count];

            for (int i = 0; i < count; i++)
            {
                TMP_Text label = Instantiate(readingTemplate, readingTemplate.transform.parent);
                label.name = $"Sensor {i + 1}";
                RectTransform rect = label.rectTransform;
                rect.anchorMin = new Vector2(0.1f, 1f - (i + 1f) / count);
                rect.anchorMax = new Vector2(0.9f, 1f - (float)i / count);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                labels[i] = label;

                var bar = new GameObject("Distance", typeof(RectTransform), typeof(Image));
                bar.transform.SetParent(rect, false);
                Image image = bar.GetComponent<Image>();
                image.raycastTarget = false;
                image.rectTransform.anchorMin = new Vector2(0f, 0.14f);
                image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
                bars[i] = image;
                label.gameObject.SetActive(true);
            }
        }

        private void HandleGoalClick()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame)
                return;

            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                return;

            Vector2 screen = mouse.position.ReadValue();
            if (!fieldCamera.pixelRect.Contains(screen))
                return;

            float depth = goal.position.z - fieldCamera.transform.position.z;
            Vector3 point = fieldCamera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, depth));
            if (!FieldBounds.Contains(point))
                return;

            var filter = new ContactFilter2D { useTriggers = false };
            float radius = goalRing.bounds.extents.x;
            if (Physics2D.OverlapCircle(point, radius, filter, blockers) == 0)
                goal.position = point;
        }

        private void LateUpdate()
        {
            fieldCamera.orthographicSize = Mathf.Max(FieldBounds.height / 2f + 1.1f,
                (FieldBounds.width / 2f + 0.4f) / fieldCamera.aspect);
            HandleGoalClick();

            for (int i = 0; i < labels.Length; i++)
            {
                DistanceSensors.Reading reading = sensors.Readings[i];
                TMP_Text label = labels[i];
                label.SetText(reading.HasHit ? "{0}°<pos=42%>{1:2} м" : "{0}°<pos=42%>> {1:2} м",
                    Mathf.Round(reading.Angle), reading.Distance);
                label.color = reading.Color;
                bars[i].color = reading.Color;
                float fraction = reading.Distance / sensors.Range;
                bars[i].rectTransform.anchorMax = new Vector2(fraction, 0.2f);
            }
        }
    }
}
