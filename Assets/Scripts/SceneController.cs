using System.Text;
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
        [SerializeField] private FuzzyAutopilot autopilot;

        private static readonly Rect FieldBounds = new Rect(-9f, -5f, 18f, 10f);
        private readonly Collider2D[] blockers = new Collider2D[1];

        private TMP_Text[] labels;
        private Image[] bars;
        private TMP_Text fuzzyLabel;

        public Transform Goal => goal;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;

            if (autopilot == null)
                autopilot = FindFirstObjectByType<FuzzyAutopilot>();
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

            CreateFuzzyPanel();
        }

        private void CreateFuzzyPanel()
        {
            Transform root = readingTemplate.transform.parent.parent;
            var panelObject = new GameObject("Fuzzy Panel", typeof(RectTransform), typeof(Image));
            panelObject.transform.SetParent(root, false);
            var panel = (RectTransform)panelObject.transform;
            panel.anchorMin = new Vector2(0.7f, 0.69f);
            panel.anchorMax = new Vector2(0.99f, 0.92f);
            panel.offsetMin = panel.offsetMax = Vector2.zero;
            Image background = panelObject.GetComponent<Image>();
            background.color = Color.white;
            background.raycastTarget = false;

            TMP_Text title = Instantiate(readingTemplate, panel);
            title.name = "Fuzzy Title";
            RectTransform titleRect = title.rectTransform;
            titleRect.anchorMin = new Vector2(0.06f, 0.9f);
            titleRect.anchorMax = new Vector2(0.94f, 0.99f);
            titleRect.offsetMin = titleRect.offsetMax = Vector2.zero;
            title.fontSize = 19f;
            title.text = "<b>Нечёткая система</b>";
            title.color = new Color32(24, 44, 68, 255);
            title.gameObject.SetActive(true);

            fuzzyLabel = Instantiate(readingTemplate, panel);
            fuzzyLabel.name = "Fuzzy Status";
            RectTransform rect = fuzzyLabel.rectTransform;
            rect.anchorMin = new Vector2(0.06f, 0.02f);
            rect.anchorMax = new Vector2(0.94f, 0.9f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            fuzzyLabel.fontSize = 15f;
            fuzzyLabel.alignment = TextAlignmentOptions.TopLeft;
            fuzzyLabel.color = new Color32(24, 44, 68, 255);
            fuzzyLabel.gameObject.SetActive(true);
        }

        private void UpdateFuzzyPanel()
        {
            if (fuzzyLabel == null)
                return;

            if (autopilot == null)
            {
                fuzzyLabel.text = "Автопилот не найден.";
                return;
            }

            if (!string.IsNullOrEmpty(autopilot.ConfigurationError))
            {
                fuzzyLabel.text = "<b>Ошибка файла правил</b>\n" + autopilot.ConfigurationError;
                return;
            }

            FuzzyController fuzzy = autopilot.Fuzzy;
            if (fuzzy == null)
            {
                fuzzyLabel.text = "Правила не загружены.";
                return;
            }

            string mode = !autopilot.Navigating ? "ручное управление (WASD)"
                : autopilot.Arrived ? "цель достигнута"
                : autopilot.Recovering ? "выход из застревания"
                : fuzzy.near > 0.3f || fuzzy.leftNear > 0.5f || fuzzy.rightNear > 0.5f
                    ? "объезд препятствия"
                : "движение к цели";

            int active = 0;
            foreach (Rule rule in fuzzy.rules)
                if (rule.strength > 0.01f)
                    active++;

            var text = new StringBuilder(256);
            text.Append("<b>Режим: ").Append(mode).Append("</b>\n");
            text.Append("Скорость: ").Append(autopilot.Speed.ToString("0.00")).Append(" м/с\n");
            text.Append("Поворот: ").Append(autopilot.Turn.ToString("0")).Append(" °/с\n");
            text.Append("Угол до цели: ").Append(autopilot.GoalAngle.ToString("0")).Append("°\n");
            text.Append("До цели: ").Append(autopilot.GoalDistance.ToString("0.00")).Append(" м\n");
            text.Append("Близко/средне/далеко: ").Append(fuzzy.near.ToString("0.00")).Append(" / ")
                .Append(fuzzy.medium.ToString("0.00")).Append(" / ").Append(fuzzy.far.ToString("0.00")).Append('\n');
            text.Append("Стены слева/справа: ").Append(fuzzy.leftNear.ToString("0.00")).Append(" / ")
                .Append(fuzzy.rightNear.ToString("0.00")).Append('\n');
            text.Append("Цель: слева ").Append(fuzzy.goalLeft.ToString("0.00")).Append(" / прямо ")
                .Append(fuzzy.goalAligned.ToString("0.00")).Append('\n');
            text.Append("Правил активно: ").Append(active).Append('\n');
            text.Append("<size=13>Правила: StreamingAssets/Navigation/fuzzy-rules.json</size>");
            fuzzyLabel.text = text.ToString();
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

            UpdateFuzzyPanel();
        }
    }
}
