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
        [SerializeField, Min(0.05f)] private float arrivalDistance = 0.5f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 1f;
        [SerializeField, Min(0.1f)] private float stuckSeconds = 0.6f;

        private readonly List<Sensor> sensorsCache = new List<Sensor>();
        private CarMovement movement;
        private CarWasd manual;
        private FuzzyController fuzzy;
        private bool navigating;
        private Vector2 lastGoalPosition;
        private string lastDiagnostic;

        public bool Navigating => navigating;
        public FuzzyController Fuzzy => fuzzy;
        public string ConfigurationError { get; private set; }
        public float GoalAngle { get; private set; }
        public float GoalDistance { get; private set; }
        public bool Arrived => fuzzy != null && fuzzy.Arrived;
        public bool Recovering => fuzzy != null && fuzzy.FollowingWall;

        private void Awake()
        {
            movement = GetComponent<CarMovement>();
            manual = GetComponent<CarWasd>();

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
            lastGoalPosition = goal != null ? (Vector2)goal.position : Vector2.zero;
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
            if (navigating) StopNavigation();
        }

        public bool LoadRules()
        {
            try
            {
                fuzzy = new FuzzyController(RuleConfiguration.LoadDefault(),
                    sensors != null ? sensors.Range : 3f, stuckSeconds, recoverySeconds, arrivalDistance);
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
            lastGoalPosition = (Vector2)goal.position;

            if (manual != null)
                manual.enabled = false;
            movement.StopMoving();
            fuzzy.Reset();
            UpdateStartLabel();
        }

        public void StopNavigation()
        {
            navigating = false;
            if (movement != null) movement.StopMoving();
            if (manual != null) manual.enabled = true;
            ResetController();
            UpdateStartLabel();
        }

        private void ResetController()
        {
            fuzzy?.Reset();
            lastDiagnostic = null;
        }

        private void FixedUpdate()
        {
            if (!navigating) return;
            if (fuzzy == null || sensors == null || !sensors.isActiveAndEnabled ||
                goal == null || sensors.Readings.Count == 0)
            {
                movement.Brake(1);
                return;
            }

            sensorsCache.Clear();
            for (int i = 0; i < sensors.Readings.Count; i++)
            {
                var reading = sensors.Readings[i];
                sensorsCache.Add(new Sensor(reading.Angle, reading.HasHit ? reading.Distance : sensors.Range));
            }

            Vector2 target = goal.position;
            if ((target - lastGoalPosition).sqrMagnitude > .0004f)
            {
                ResetController();
                lastGoalPosition = target;
            }

            Vector2 toGoal = target - (Vector2)transform.position;
            GoalDistance = toGoal.magnitude;
            GoalAngle = Vector2.SignedAngle(transform.right, toGoal);
            Control command = fuzzy.Evaluate(sensorsCache, GoalAngle, GoalDistance,
                Time.fixedDeltaTime, movement.CurrentSpeed,
                sensors.ForwardPathClearance, sensors.LeftPathClearance, sensors.RightPathClearance);
            if (fuzzy.Diagnostic != null && fuzzy.Diagnostic != lastDiagnostic)
                Debug.LogWarning(fuzzy.Diagnostic, this);
            lastDiagnostic = fuzzy.Diagnostic;

            if (command.Drive > 0) movement.Forward(command.Drive);
            if (command.Drive < 0) movement.Back(-command.Drive);
            if (command.Steering > 0) movement.Left(command.Steering);
            if (command.Steering < 0) movement.Right(-command.Steering);
            movement.Brake(command.Brake);
        }

        private void UpdateStartLabel()
        {
            if (startLabel != null)
                startLabel.text = navigating ? "Стоп" : "Старт";
        }
    }
}
