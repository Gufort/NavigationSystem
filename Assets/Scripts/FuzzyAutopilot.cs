using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Navigation
{
    [DefaultExecutionOrder(90)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CarMovement))]
    public sealed class FuzzyAutopilot : MonoBehaviour
    {
        [SerializeField] private DistanceSensors sensors;
        [SerializeField] private Transform goal;
        [SerializeField] private TMP_Text startLabel;
        [SerializeField, Range(0f, 1f), Tooltip("Задний ход для выхода из тупика; 0 отключает откат")]
        private float reverseCrawl = 0.5f;
        [SerializeField, Min(0.05f)] private float arrivalDistance = 0.5f;

        private readonly List<Sensor> sensorsCache = new List<Sensor>();
        private CarMovement movement;
        private CarWasd manual;
        private Rigidbody2D body;
        private FuzzyController fuzzy;
        private bool navigating;

        public bool Navigating => navigating;
        public FuzzyController Fuzzy => fuzzy;
        public string ConfigurationError { get; private set; }
        public float GoalAngle { get; private set; }
        public float GoalDistance { get; private set; }
        public float Speed => fuzzy != null ? fuzzy.speed : 0f;
        public float Turn => fuzzy != null ? fuzzy.turn : 0f;
        public bool Escaping => fuzzy != null && fuzzy.escaping;

        private void Awake()
        {
            movement = GetComponent<CarMovement>();
            manual = GetComponent<CarWasd>();
            body = GetComponent<Rigidbody2D>();

            if (sensors == null)
                sensors = GetComponentInChildren<DistanceSensors>();
            if (goal == null && SceneController.Instance != null)
                goal = SceneController.Instance.Goal;
            if (goal == null)
            {
                GameObject marker = GameObject.Find("Goal");
                if (marker != null)
                    goal = marker.transform;
            }

            LoadRules();
            UpdateStartLabel();
        }

        private void OnEnable()
        {
            if (movement != null)
                movement.PositionReset += ResetController;
        }

        private void OnDisable()
        {
            if (movement != null)
                movement.PositionReset -= ResetController;
            navigating = false;
            if (movement != null)
                movement.StopNavigating();
        }

        public bool LoadRules()
        {
            try
            {
                float range = sensors != null ? sensors.Range : 12f;
                fuzzy = new FuzzyController(RuleConfiguration.LoadDefault(), range);
                ConfigurationError = null;
                return true;
            }
            catch (Exception exception)
            {
                fuzzy = null;
                ConfigurationError = exception.Message;
                Debug.LogError("Не удалось загрузить правила навигации: " + exception.Message, this);
                return false;
            }
        }

        public void ToggleNavigation()
        {
            if (navigating)
                StopNavigation();
            else
                StartNavigation();
        }

        public void StartNavigation()
        {
            if (fuzzy == null && !LoadRules())
                return;

            if (sensors == null || goal == null)
            {
                Debug.LogWarning("Автопилот: не найдены датчики расстояния или цель.", this);
                return;
            }

            navigating = true;
            if (manual != null)
                manual.enabled = false;
            movement.StopMoving();
            fuzzy.Reset();
            UpdateStartLabel();
        }

        public void StopNavigation()
        {
            navigating = false;
            if (movement != null)
            {
                movement.StopNavigating();
                movement.StopMoving();
            }

            if (manual != null)
                manual.enabled = true;
            if (fuzzy != null)
                fuzzy.Reset();
            UpdateStartLabel();
        }

        private void ResetController()
        {
            if (fuzzy != null)
                fuzzy.Reset();
        }

        private void FixedUpdate()
        {
            if (!navigating || fuzzy == null || sensors == null || goal == null)
                return;

            IReadOnlyList<DistanceSensors.Reading> readings = sensors.Readings;
            if (readings == null || readings.Count == 0)
                return;

            float range = sensors.Range;
            if (sensorsCache.Count != readings.Count)
            {
                sensorsCache.Clear();
                for (int i = 0; i < readings.Count; i++)
                    sensorsCache.Add(new Sensor(readings[i].Angle));
            }

            for (int i = 0; i < readings.Count; i++)
            {
                DistanceSensors.Reading reading = readings[i];
                sensorsCache[i].distance = reading.HasHit ? reading.Distance : range;
            }

            Vector2 position = body.position;
            Vector2 toGoal = (Vector2)goal.position - position;
            GoalDistance = toGoal.magnitude;
            GoalAngle = Mathf.DeltaAngle(transform.eulerAngles.z, Mathf.Atan2(toGoal.y, toGoal.x) * Mathf.Rad2Deg);

            fuzzy.Evaluate(sensorsCache, GoalAngle, GoalDistance, Time.fixedDeltaTime);

            float drive = Mathf.Clamp(fuzzy.speed / movement.MaxSpeed, 0f, 1f);
            float turnRate = fuzzy.turn;

            if (GoalDistance <= arrivalDistance)
            {
                drive = 0f;
                turnRate = 0f;
            }
            else if (drive <= 0.001f && Mathf.Abs(turnRate) > 0.5f && reverseCrawl > 0f)
            {
                // Автомобильная кинематика не разворачивает на месте: выходим из тупика задним ходом.
                drive = -reverseCrawl;
            }

            movement.Navigate(drive, turnRate);
        }

        private void UpdateStartLabel()
        {
            if (startLabel != null)
                startLabel.text = navigating ? "Стоп" : "Старт";
        }
    }
}
