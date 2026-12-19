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
        private readonly float sensorRange;
        private readonly List<Vector3> visits = new List<Vector3>();
        private float best = 9999;
        private float stagnant;
        private float escapeDistance;
        private float escapeElapsed;
        private float probeTimer;
        private int loopFlips;
        private bool sideOverride;
        private float loopBest;
        private float initialTurn;
        private float side = 1;
        private float elapsed;
        private float sampleTime;

        public FuzzyController(RuleConfiguration configuration, float sensorRange = 12f)
        {
            if (configuration == null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            configuration.Validate();
            this.configuration = configuration;
            // The default keeps the standalone simulator range from the test branch.
            this.sensorRange = sensorRange > 0f && !float.IsNaN(sensorRange) && !float.IsInfinity(sensorRange)
                ? sensorRange
                : 12f;
        }

        public void Reset()
        {
            visits.Clear();
            rules.Clear();
            elapsed = sampleTime = stagnant = initialTurn = 0;
            escapeDistance = escapeElapsed = probeTimer = 0;
            loopFlips = 0;
            loopBest = 9999;
            sideOverride = false;
            near = medium = far = speed = turn = 0;
            goalLeft = goalRight = goalAligned = 0;
            best = 9999;
            side = 1;
            escaping = false;
        }

        public void Evaluate(IReadOnlyList<Sensor> sensors, float angle, float distance, float dt)
        {
            rules.Clear();
            float front = sensorRange;
            float left = sensorRange;
            float right = sensorRange;

            foreach (var sensor in sensors)
            {
                if (Mathf.Abs(sensor.angle) <= 35)
                {
                    front = Mathf.Min(front, sensor.distance);
                }
                if (sensor.angle >= 30 && sensor.angle <= 100)
                {
                    left = Mathf.Min(left, sensor.distance);
                }
                if (sensor.angle <= -30 && sensor.angle >= -100)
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

            UpdateAvoidance(sensors, left, right, angle, distance, dt);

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

        private void UpdateAvoidance(IReadOnlyList<Sensor> sensors, float left, float right,
            float angle, float distance, float dt)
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

            float clearance = GoalClearance(sensors, angle);
            bool goalBlocked = clearance < settings.entryDistance;
            if (probeTimer > 0)
            {
                probeTimer -= dt;
                escaping = false;
            }

            if (probeTimer <= 0 && !escaping && (goalBlocked || stagnant > settings.stagnationSeconds))
            {
                escaping = true;
                escapeElapsed = 0;
                escapeDistance = distance;
                loopBest = distance;
                initialTurn = settings.initialTurnDegrees;
                if (!sideOverride)
                {
                    side = ChooseSide(angle, left, right);
                }
                sideOverride = false;
                loopFlips = 0;
                sampleTime = 0;
                stagnant = 0;
            }

            elapsed += dt;
            if (!escaping)
            {
                return;
            }

            escapeElapsed += dt;
            sampleTime += dt;

            if (distance < loopBest - settings.exitProgressDistance)
            {
                loopBest = distance;
                loopFlips = 0;
                escapeElapsed = 0;
            }

            if (sampleTime > settings.loopSampleSeconds)
            {
                sampleTime = 0;
                foreach (var visit in visits)
                {
                    if (elapsed - visit.z > settings.loopMinimumAge
                        && Mathf.Abs(distance - visit.x) < settings.loopDistanceTolerance
                        && Mathf.Abs(Mathf.DeltaAngle(angle, visit.y)) < settings.loopAngleTolerance)
                    {
                        if (loopFlips >= settings.maxLoopFlips)
                        {
                            LeaveEscape(settings, distance, true);
                            return;
                        }
                        loopFlips++;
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

            bool aligned = Mathf.Abs(angle) < settings.exitGoalAngle;
            bool clear = clearance > Mathf.Min(distance, settings.exitFrontDistance);
            bool progressed = distance < escapeDistance - settings.exitProgressDistance;
            bool timedOut = escapeElapsed > settings.maxEscapeSeconds;
            if (timedOut || (aligned && clear && progressed))
            {
                LeaveEscape(settings, distance, false);
            }
        }

        private void LeaveEscape(AvoidanceSettings settings, float distance, bool flipSide)
        {
            escaping = false;
            visits.Clear();
            stagnant = 0;
            escapeElapsed = 0;
            loopFlips = 0;
            best = distance;
            probeTimer = settings.probeSeconds;
            sideOverride = true;
            if (flipSide)
            {
                side = -side;
            }
        }

        private static float ChooseSide(float angle, float left, float right)
        {
            if (left > right + .5f)
            {
                return 1;
            }
            if (right > left + .5f)
            {
                return -1;
            }
            return angle >= 0 ? 1 : -1;
        }

        private float GoalClearance(IReadOnlyList<Sensor> sensors, float angle)
        {
            float clearance = sensorRange;
            foreach (var sensor in sensors)
            {
                if (Mathf.Abs(Mathf.DeltaAngle(sensor.angle, angle)) <= 35)
                {
                    clearance = Mathf.Min(clearance, sensor.distance);
                }
            }
            return clearance;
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
