using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Navigation
{
    [Serializable]
    public sealed class FuzzyRuleDefinition
    {
        public string id;
        public string label;
        public string input;
        public string output;
        public float value;
        public float weight;
    }

    [Serializable]
    public sealed class DistanceMembershipSettings
    {
        public float nearStart;
        public float nearEnd;
        public float farStart;
        public float farEnd;
    }

    [Serializable]
    public sealed class GoalMembershipSettings
    {
        public float turnFullAngle;
        public float headingSlowdownAngle;
        public float arrivalSlowdownDistance;
    }

    [Serializable]
    public sealed class AvoidanceSettings
    {
        public float entryDistance;
        public float stagnationSeconds;
        public float progressDistance;
        public float initialTurnDegrees;
        public float recoveryTurnDegrees;
        public float loopSampleSeconds;
        public float loopMinimumAge;
        public float loopDistanceTolerance;
        public float loopAngleTolerance;
        public int loopHistoryCapacity;
        public float exitProgressDistance;
        public float exitGoalAngle;
        public float exitFrontDistance;
        public float maxEscapeSeconds;
        public float probeSeconds;
        public int maxLoopFlips;
        public float wallDistance;
        public float wallGain;
        public float maxWallTowardTurn;
        public float maxWallAwayTurn;
        public float frontTurnDistance;
        public float frontTurnRate;
        public float initialTurnRate;
        public float stopDistance;
        public float wallSpeed;
    }

    [Serializable]
    public sealed class RuleConfiguration
    {
        public int version;
        public DistanceMembershipSettings distance;
        public GoalMembershipSettings goal;
        public AvoidanceSettings avoidance;
        public FuzzyRuleDefinition[] rules;

        public static string DefaultPath => Path.Combine(
            Application.streamingAssetsPath, "Navigation", "fuzzy-rules.json");

        public static RuleConfiguration LoadDefault()
        {
            return Load(DefaultPath);
        }

        public static RuleConfiguration Load(string path)
        {
            try
            {
                return Parse(File.ReadAllText(path));
            }
            catch (Exception exception)
            {
                throw new InvalidDataException(
                    $"Не удалось загрузить нечёткие правила из '{path}': {exception.Message}",
                    exception);
            }
        }

        public static RuleConfiguration Parse(string json)
        {
            var configuration = JsonUtility.FromJson<RuleConfiguration>(json);
            if (configuration == null)
            {
                throw new InvalidDataException("Пустая конфигурация правил.");
            }

            configuration.Validate();
            return configuration;
        }

        public void Validate()
        {
            Require(version == 1, "Поддерживается только version = 1.");
            Require(distance != null && goal != null && avoidance != null,
                "Необходимы секции distance, goal и avoidance.");
            Require(rules != null && rules.Length > 0, "Список rules пуст.");
            Require(IsFinite(distance.nearStart) && IsFinite(distance.nearEnd) && IsFinite(distance.farStart) && IsFinite(distance.farEnd), "Пороги distance должны быть конечными числами.");
            Require(distance.nearStart >= 0 && distance.nearEnd > distance.nearStart,
                "Некорректный диапазон близкой дистанции.");
            Require(distance.farStart >= 0 && distance.farEnd > distance.farStart,
                "Некорректный диапазон дальней дистанции.");
            Positive(goal.turnFullAngle, "goal.turnFullAngle");
            Positive(goal.headingSlowdownAngle, "goal.headingSlowdownAngle");
            Positive(goal.arrivalSlowdownDistance, "goal.arrivalSlowdownDistance");

            // Validate every numeric policy parameter, including newly added ones.
            foreach (var field in typeof(AvoidanceSettings).GetFields())
            {
                Positive(Convert.ToSingle(field.GetValue(avoidance)), "avoidance." + field.Name);
            }
            Require(avoidance.loopHistoryCapacity >= 2, "Недостаточный размер памяти обхода.");
            Require(avoidance.maxLoopFlips >= 1, "maxLoopFlips должен быть не меньше 1.");
            Require(avoidance.stopDistance < avoidance.frontTurnDistance,
                "stopDistance должен быть меньше frontTurnDistance.");

            var identifiers = new HashSet<string>();
            bool hasSpeed = false;
            bool hasTurn = false;
            foreach (var rule in rules)
            {
                Require(rule != null, "Правило не может быть null.");
                Require(!string.IsNullOrWhiteSpace(rule.id) && identifiers.Add(rule.id),
                    "У правил должны быть уникальные непустые id.");
                Require(!string.IsNullOrWhiteSpace(rule.label), $"У правила '{rule.id}' нет label.");
                Require(IsMembership(rule.input), $"Неизвестный input: '{rule.input}'.");
                Require(rule.output == "speed" || rule.output == "turn" || rule.output == "wallFollow",
                    $"Неизвестный output: '{rule.output}'.");
                Require(IsFinite(rule.value), $"Некорректное value у правила '{rule.id}'.");
                Require(IsFinite(rule.weight) && rule.weight > 0 && rule.weight <= 1,
                    $"weight у '{rule.id}' должен быть в диапазоне (0, 1].");
                Require(rule.output != "speed" || rule.value >= 0,
                    $"Скорость у '{rule.id}' не может быть отрицательной.");
                Require(rule.output != "wallFollow" || rule.value == 1,
                    "Для wallFollow используется value = 1.");
                hasSpeed |= rule.output == "speed";
                hasTurn |= rule.output == "turn";
            }
            Require(hasSpeed && hasTurn, "Нужны правила для выходов speed и turn.");
        }

        private static bool IsMembership(string input)
        {
            return input == "front.near" || input == "front.medium" || input == "front.far"
                || input == "goal.left" || input == "goal.right" || input == "goal.aligned"
                || input == "escape";
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static void Positive(float value, string name)
        {
            Require(IsFinite(value) && value > 0, $"{name} должен быть положительным числом.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidDataException(message);
            }
        }
    }
}
