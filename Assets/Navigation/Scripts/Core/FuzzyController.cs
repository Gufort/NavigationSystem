using System;
using System.Collections.Generic;
using UnityEngine;

namespace Navigation
{
    public sealed class FuzzyController
    {
        public readonly List<Rule> rules = new List<Rule>();
        public float near, medium, far, speed, turn;
        public float goalLeft, goalRight, goalAligned;
        public bool escaping;

        private readonly RuleConfiguration configuration;
        private readonly List<Vector3> visits = new List<Vector3>();
        private float best = 9999;
        private float stagnant;
        private float escapeDistance;
        private float initialTurn;
        private float side = 1;
        private float elapsed;
        private float sampleTime;

        public FuzzyController(RuleConfiguration configuration)
        {
            if (configuration == null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            configuration.Validate();
            this.configuration = configuration;
        }

        public void Reset()
        {
            visits.Clear();
            rules.Clear();
            elapsed = sampleTime = stagnant = escapeDistance = initialTurn = 0;
            near = medium = far = speed = turn = 0;
            goalLeft = goalRight = goalAligned = 0;
            best = 9999;
            side = 1;
            escaping = false;
        }

        public void Evaluate(IReadOnlyList<Sensor> sensors, float angle, float distance, float dt)
        {
            rules.Clear();
            float front = 6;
            float left = 6;
            float right = 6;

            foreach (var sensor in sensors)
            {
                if (Mathf.Abs(sensor.angle) <= 35)
                {
                    front = Mathf.Min(front, sensor.distance);
                }
                if (sensor.angle >= 60 && sensor.angle <= 100)
                {
                    left = Mathf.Min(left, sensor.distance);
                }
                if (sensor.angle <= -60 && sensor.angle >= -100)
                {
                    right = Mathf.Min(right, sensor.distance);
                }
            }

            var membership = configuration.distance;
            near = 1 - Mathf.InverseLerp(membership.nearStart, membership.nearEnd, front);
            far = Mathf.InverseLerp(membership.farStart, membership.farEnd, front);
            medium = Mathf.Max(0, 1 - near - far);
            goalLeft = Mathf.Clamp01(angle / configuration.goal.turnFullAngle);
            goalRight = Mathf.Clamp01(-angle / configuration.goal.turnFullAngle);
            goalAligned = 1 - Mathf.Max(goalLeft, goalRight);

            UpdateAvoidance(front, left, right, angle, distance, dt);

            float speedSum = 0;
            float speedWeight = 0;
            float turnSum = 0;
            float turnWeight = 0;
            float wallStrength = 0;

            // The same definitions drive the actual inference and its UI explanation.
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
                    case "wallFollow":
                        wallStrength = Mathf.Max(wallStrength, activation);
                        break;
                }
            }

            speed = speedSum / Mathf.Max(.001f, speedWeight);
            turn = turnSum / Mathf.Max(.001f, turnWeight);
            speed *= Mathf.Clamp01(1 - Mathf.Abs(angle) / configuration.goal.headingSlowdownAngle);

            if (wallStrength > 0)
            {
                FollowWall(front, left, right, dt, wallStrength);
            }

            // Collision prevention is a safety constraint, separate from fuzzy inference.
            var avoidance = configuration.avoidance;
            if (!escaping && front < avoidance.stopDistance)
            {
                speed = 0;
                turn = (left >= right ? 1 : -1) * avoidance.frontTurnRate;
            }
            speed *= Mathf.Clamp01(distance / configuration.goal.arrivalSlowdownDistance);
        }

        private float Membership(string input)
        {
            switch (input)
            {
                case "front.near":
                    return near;
                case "front.medium":
                    return medium;
                case "front.far":
                    return far;
                case "goal.left":
                    return goalLeft;
                case "goal.right":
                    return goalRight;
                case "goal.aligned":
                    return goalAligned;
                case "escape":
                    return escaping ? 1 : 0;
                default:
                    throw new InvalidOperationException("Unknown membership: " + input);
            }
        }

        private void UpdateAvoidance(float front, float left, float right, float angle,
            float distance, float dt)
        {
            var settings = configuration.avoidance;
            if (distance < best - settings.progressDistance)
            {
                best = distance;
                stagnant = 0;
            }
            else
            {
                stagnant += dt;
            }

            if (!escaping && (front < settings.entryDistance || stagnant > settings.stagnationSeconds))
            {
                escaping = true;
                initialTurn = settings.initialTurnDegrees;
                escapeDistance = distance;
                side = left >= right ? 1 : -1;
            }

            elapsed += dt;
            sampleTime += dt;
            if (escaping && sampleTime > settings.loopSampleSeconds)
            {
                sampleTime = 0;
                foreach (var visit in visits)
                {
                    if (elapsed - visit.z > settings.loopMinimumAge
                        && Mathf.Abs(distance - visit.x) < settings.loopDistanceTolerance
                        && Mathf.Abs(Mathf.DeltaAngle(angle, visit.y)) < settings.loopAngleTolerance)
                    {
                        side = -side;
                        initialTurn = settings.recoveryTurnDegrees;
                        stagnant = 0;
                        visits.Clear();
                        break;
                    }
                }
                visits.Add(new Vector3(distance, angle, elapsed));
                if (visits.Count > settings.loopHistoryCapacity)
                {
                    visits.RemoveAt(0);
                }
            }

            if (escaping && distance < escapeDistance - settings.exitProgressDistance
                && Mathf.Abs(angle) < settings.exitGoalAngle && front > settings.exitFrontDistance)
            {
                escaping = false;
                visits.Clear();
                stagnant = 0;
                best = distance;
            }
        }

        private void FollowWall(float front, float left, float right, float dt, float strength)
        {
            var settings = configuration.avoidance;
            float wall = side > 0 ? right : left;
            float wallTurn = side * Mathf.Clamp((settings.wallDistance - wall) * settings.wallGain,
                -settings.maxWallTowardTurn, settings.maxWallAwayTurn);
            if (front < settings.frontTurnDistance)
            {
                wallTurn = side * settings.frontTurnRate;
            }
            if (initialTurn > 0)
            {
                wallTurn = side * settings.initialTurnRate;
                initialTurn -= settings.initialTurnRate * dt;
            }

            float wallSpeed = front < settings.stopDistance ? 0 : settings.wallSpeed;
            if (strength >= 1)
            {
                speed = wallSpeed;
                turn = wallTurn;
            }
            else
            {
                speed = Mathf.Lerp(speed, wallSpeed, strength);
                turn = Mathf.Lerp(turn, wallTurn, strength);
            }
        }
    }
}
