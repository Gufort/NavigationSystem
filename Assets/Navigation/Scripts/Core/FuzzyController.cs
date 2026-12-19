using System;
using System.Collections.Generic;
using UnityEngine;

namespace Navigation
{
    /// <summary>
    /// Нечёткий вывод по показаниям дальномеров и направлению на цель.
    /// Без режимов-ловушек: цель и объезд препятствий — это правила одного
    /// взвешенного вывода.
    /// </summary>
    public sealed class FuzzyController
    {
        public readonly List<Rule> rules = new List<Rule>();
        public float near, medium, far, speed, turn;
        public float leftNear, rightNear;
        public float goalLeft, goalRight, goalAligned;

        private readonly RuleConfiguration configuration;
        private readonly float sensorRange;

        public FuzzyController(RuleConfiguration configuration, float sensorRange = 12f)
        {
            if (configuration == null)
                throw new ArgumentNullException(nameof(configuration));

            configuration.Validate();
            this.configuration = configuration;
            this.sensorRange = sensorRange > 0f && !float.IsNaN(sensorRange) && !float.IsInfinity(sensorRange)
                ? sensorRange
                : 12f;
        }

        public void Reset()
        {
            rules.Clear();
            near = medium = far = speed = turn = 0f;
            leftNear = rightNear = 0f;
            goalLeft = goalRight = goalAligned = 0f;
        }

        public void Evaluate(IReadOnlyList<Sensor> sensors, float angle, float distance, float dt)
        {
            rules.Clear();

            float front = sensorRange;
            float left = sensorRange;
            float right = sensorRange;

            for (int i = 0; i < sensors.Count; i++)
            {
                Sensor sensor = sensors[i];
                float a = sensor.angle;

                if (Mathf.Abs(a) <= 30f)
                    front = Mathf.Min(front, sensor.distance);
                else if (a > 30f && a <= 100f)
                    left = Mathf.Min(left, sensor.distance);
                else if (a < -30f && a >= -100f)
                    right = Mathf.Min(right, sensor.distance);
            }

            var membership = configuration.distance;
            near = 1f - Mathf.InverseLerp(membership.nearStart, membership.nearEnd, front);
            far = Mathf.InverseLerp(membership.farStart, membership.farEnd, front);
            medium = Mathf.Max(0f, 1f - near - far);

            leftNear = 1f - Mathf.InverseLerp(membership.nearStart, membership.nearEnd, left);
            rightNear = 1f - Mathf.InverseLerp(membership.nearStart, membership.nearEnd, right);

            goalLeft = Mathf.Clamp01(angle / configuration.goal.turnFullAngle);
            goalRight = Mathf.Clamp01(-angle / configuration.goal.turnFullAngle);
            goalAligned = 1f - Mathf.Max(goalLeft, goalRight);

            float speedSum = 0f;
            float speedWeight = 0f;
            float turnSum = 0f;
            float turnWeight = 0f;

            foreach (var definition in configuration.rules)
            {
                float activation = Membership(definition.input) * definition.weight;
                rules.Add(new Rule(definition.label, activation));

                switch (definition.output)
                {
                    case "speed":
                        speedSum += definition.value * activation;
                        speedWeight += activation;
                        break;
                    case "turn":
                        turnSum += definition.value * activation;
                        turnWeight += activation;
                        break;
                }
            }

            speed = speedSum / Mathf.Max(.001f, speedWeight);
            turn = turnSum / Mathf.Max(.001f, turnWeight);

            // Скорость снижается при большом угле на цель, но не до нуля:
            // иначе машина не сможет развернуться.
            float heading = Mathf.Clamp01(1f - Mathf.Abs(angle) /
                Mathf.Max(1f, configuration.goal.headingSlowdownAngle));
            speed *= Mathf.Lerp(.35f, 1f, heading);

            UpdateCollision(front, left, right);

            speed *= Mathf.Clamp01(distance /
                Mathf.Max(.2f, configuration.goal.arrivalSlowdownDistance));
        }

        private float Membership(string input)
        {
            switch (input)
            {
                case "front.near": return near;
                case "front.medium": return medium;
                case "front.far": return far;
                case "left.near": return leftNear;
                case "right.near": return rightNear;
                case "goal.left": return goalLeft;
                case "goal.right": return goalRight;
                case "goal.aligned": return goalAligned;
                default:
                    throw new InvalidOperationException("Unknown membership: " + input);
            }
        }

        private void UpdateCollision(float front, float left, float right)
        {
            float stop = configuration.avoidance.stopDistance;

            if (front >= stop)
                return;

            // Последний рубеж: не останавливаемся, а медленно доворачиваем
            // в сторону более свободного борта.
            speed = Mathf.Min(speed, .25f);
            turn = (left >= right ? 1f : -1f) * 100f;
        }
    }
}
