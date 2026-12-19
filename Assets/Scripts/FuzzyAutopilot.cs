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
        [SerializeField, Min(0.1f)] private float recoverySpeed = 0.7f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 1f;
        [SerializeField, Min(0.1f)] private float stuckSeconds = 0.6f;

        private readonly List<Sensor> sensorsCache = new List<Sensor>();
        private CarMovement movement;
        private CarWasd manual;
        private Rigidbody2D body;
        private FuzzyController fuzzy;
        private RuleConfiguration configuration;
        private bool navigating;
        private bool arrived;
        private bool recovering;
        private int recoveryAttempts;
        private float stuckTimer;
        private float recoveringTimer;
        private float recoveryTurn;
        private float driveCommand;
        private float turnCommand;
        private Vector2 lastGoalPosition;

        public bool Navigating => navigating;
        public FuzzyController Fuzzy => fuzzy;
        public string ConfigurationError { get; private set; }
        public float GoalAngle { get; private set; }
        public float GoalDistance { get; private set; }
        public float Speed => driveCommand * (movement != null ? movement.MaxSpeed : 0f);
        public float Turn => turnCommand;
        public bool Arrived => arrived;
        public bool Recovering => recovering;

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
            navigating = false;
            if (movement != null)
                movement.StopNavigating();
        }

        public bool LoadRules()
        {
            try
            {
                float range = sensors != null ? sensors.Range : 12f;
                configuration = RuleConfiguration.LoadDefault();
                fuzzy = new FuzzyController(configuration, range);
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
            arrived = false;
            recovering = false;
            recoveryAttempts = 0;
            stuckTimer = 0f;
            recoveringTimer = 0f;
            driveCommand = turnCommand = 0f;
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
            arrived = false;
            recovering = false;
            stuckTimer = 0f;
            recoveringTimer = 0f;
            recoveryAttempts = 0;

            if (movement != null)
            {
                movement.StopNavigating();
                movement.StopMoving();
            }

            if (manual != null)
                manual.enabled = true;
            if (fuzzy != null)
                fuzzy.Reset();

            driveCommand = turnCommand = 0f;
            UpdateStartLabel();
        }

        private void ResetController()
        {
            if (fuzzy != null)
                fuzzy.Reset();
            arrived = false;
            recovering = false;
            stuckTimer = 0f;
            recoveryAttempts = 0;
        }

        private void FixedUpdate()
        {
            if (!navigating || fuzzy == null || sensors == null || goal == null || body == null)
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
            GoalAngle = Mathf.DeltaAngle(
                transform.eulerAngles.z,
                Mathf.Atan2(toGoal.y, toGoal.x) * Mathf.Rad2Deg);

            Vector2 goalPosition = (Vector2)goal.position;
            if ((goalPosition - lastGoalPosition).sqrMagnitude > .0004f)
            {
                lastGoalPosition = goalPosition;
                arrived = false;
            }

            if (arrived)
            {
                driveCommand = turnCommand = 0f;
                movement.StopMoving();
                return;
            }

            if (GoalDistance <= arrivalDistance)
            {
                arrived = true;
                recovering = false;
                stuckTimer = 0f;
                driveCommand = turnCommand = 0f;
                movement.StopMoving();
                return;
            }

            fuzzy.Evaluate(sensorsCache, GoalAngle, GoalDistance, Time.fixedDeltaTime);

            float actualSpeed = body.linearVelocity.magnitude;
            if (!recovering && fuzzy.speed > .2f && actualSpeed < .15f)
                stuckTimer += Time.fixedDeltaTime;
            else
                stuckTimer = 0f;

            if (!recovering && stuckTimer > stuckSeconds)
            {
                recovering = true;
                recoveringTimer = 0f;
                stuckTimer = 0f;
                recoveryTurn = RecoveryTurn(readings);
                if ((recoveryAttempts++ & 1) == 1)
                    recoveryTurn = -recoveryTurn;
            }

            if (recovering)
            {
                recoveringTimer += Time.fixedDeltaTime;

                float rear = ClearanceBehind(readings);
                float stop = configuration != null ? configuration.avoidance.stopDistance : .9f;
                if (recoveringTimer >= recoverySeconds || rear < stop)
                {
                    recovering = false;
                    recoveringTimer = 0f;
                    driveCommand = turnCommand = 0f;
                    movement.StopMoving();
                    return;
                }

                driveCommand = -Mathf.Clamp01(recoverySpeed / Mathf.Max(.001f, movement.MaxSpeed));
                turnCommand = recoveryTurn;
                movement.Navigate(driveCommand, turnCommand);
                return;
            }

            driveCommand = Mathf.Clamp(fuzzy.speed / movement.MaxSpeed, 0f, 1f);
            turnCommand = fuzzy.turn;
            movement.Navigate(driveCommand, turnCommand);
        }

        private static float RecoveryTurn(IReadOnlyList<DistanceSensors.Reading> readings)
        {
            float left = float.MaxValue;
            float right = float.MaxValue;

            for (int i = 0; i < readings.Count; i++)
            {
                DistanceSensors.Reading reading = readings[i];
                if (!reading.HasHit)
                    continue;

                if (reading.Angle >= 30f && reading.Angle <= 100f)
                    left = Mathf.Min(left, reading.Distance);
                if (reading.Angle <= -30f && reading.Angle >= -100f)
                    right = Mathf.Min(right, reading.Distance);
            }

            if (left == float.MaxValue && right == float.MaxValue)
                return 90f;

            return left >= right ? 90f : -90f;
        }

        private static float ClearanceBehind(IReadOnlyList<DistanceSensors.Reading> readings)
        {
            float rear = float.MaxValue;

            for (int i = 0; i < readings.Count; i++)
            {
                DistanceSensors.Reading reading = readings[i];
                if (reading.HasHit && Mathf.Abs(reading.Angle) >= 120f)
                    rear = Mathf.Min(rear, reading.Distance);
            }

            return rear == float.MaxValue ? 100f : rear;
        }

        private void UpdateStartLabel()
        {
            if (startLabel != null)
                startLabel.text = navigating ? "Стоп" : "Старт";
        }
    }
}
