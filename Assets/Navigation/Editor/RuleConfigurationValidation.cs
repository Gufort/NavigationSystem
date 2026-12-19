using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Navigation.Editor
{
    public static class RuleConfigurationValidation
    {
        [MenuItem("Navigation/Validate rules file")]
        public static void Validate()
        {
            var original = RuleConfiguration.LoadDefault();
            var changed = RuleConfiguration.Parse(JsonUtility.ToJson(original));
            var farRule = changed.rules.First(rule => rule.input == "front.far" && rule.output == "speed");
            farRule.value = .25f;

            string path = Path.Combine("Temp", "changed-fuzzy-rules.json");
            File.WriteAllText(path, JsonUtility.ToJson(changed));
            try
            {
                var baseline = new FuzzyController(original, 12f);
                var modified = new FuzzyController(RuleConfiguration.Load(path), 12f);
                baseline.Evaluate(CreateSensors(12f), 0f, 12f, .02f);
                modified.Evaluate(CreateSensors(12f), 0f, 12f, .02f);
                Require(Mathf.Abs(baseline.speed - 2.6f) < .001f, "Unexpected default speed");
                Require(Mathf.Abs(modified.speed - .25f) < .001f, "Rule value from file does not affect inference");
                Require(baseline.rules.Count == original.rules.Length, "UI explanations differ from inference rules");

                var behind = new FuzzyController(original, 12f);
                behind.Evaluate(CreateSensors(12f, 12f), 180f, 10f, .02f);
                Require(behind.speed > .3f, "Goal behind must not stop the car");

                var obstacle = new FuzzyController(original, 12f);
                obstacle.Evaluate(CreateSensors(.8f, 12f), 0f, 10f, .02f);
                Require(obstacle.near > .5f, "Front obstacle must activate front.near");
                Require(obstacle.turn > 0f, "Front obstacle must steer to a clear side");
                Require(obstacle.speed < 1.2f, "Front obstacle must reduce speed");

                var leftWall = new FuzzyController(original, 12f);
                leftWall.Evaluate(CreateSensors(12f, .8f, 12f), 0f, 10f, .02f);
                Require(leftWall.leftNear > .5f, "Left wall must activate left.near");
                Require(leftWall.turn < 0f, "Wall on the left must steer right");

                var rightWall = new FuzzyController(original, 12f);
                rightWall.Evaluate(CreateSensors(12f, 12f, .8f), 0f, 10f, .02f);
                Require(rightWall.rightNear > .5f, "Right wall must activate right.near");
                Require(rightWall.turn > 0f, "Wall on the right must steer left");

                changed.rules[1].id = changed.rules[0].id;
                Reject(() => RuleConfiguration.Parse(JsonUtility.ToJson(changed)), "Duplicate ids accepted");
                Reject(() => RuleConfiguration.Parse("{}"), "Empty configuration accepted");
                Reject(() => RuleConfiguration.Parse("{"), "Malformed JSON accepted");
                Reject(() => RuleConfiguration.Load(path + ".missing"), "Missing file accepted");

                var badInput = RuleConfiguration.Parse(JsonUtility.ToJson(original));
                badInput.rules[0].input = "front.typo";
                Reject(() => RuleConfiguration.Parse(JsonUtility.ToJson(badInput)), "Unknown membership accepted");
            }
            finally
            {
                File.Delete(path);
            }

            Debug.Log("PASS: fuzzy rules drive speed; goal behind keeps moving; obstacles and side walls steer the car; invalid configs rejected.");
        }

        private static List<Sensor> CreateSensors(float distance)
        {
            var sensors = new List<Sensor>();
            for (int angle = -150; angle <= 150; angle += 30)
            {
                sensors.Add(new Sensor(angle) { distance = distance });
            }
            return sensors;
        }

        private static List<Sensor> CreateSensors(float frontDistance, float sideDistance)
        {
            var sensors = new List<Sensor>();
            for (int angle = -150; angle <= 150; angle += 30)
            {
                sensors.Add(new Sensor(angle)
                {
                    distance = Mathf.Abs(angle) <= 30 ? frontDistance : sideDistance
                });
            }
            return sensors;
        }

        private static List<Sensor> CreateSensors(float frontDistance, float leftDistance, float rightDistance)
        {
            var sensors = new List<Sensor>();
            for (int angle = -150; angle <= 150; angle += 30)
            {
                float distance;
                if (Mathf.Abs(angle) <= 30)
                    distance = frontDistance;
                else if (angle > 30 && angle <= 100)
                    distance = leftDistance;
                else if (angle < -30 && angle >= -100)
                    distance = rightDistance;
                else
                    distance = Mathf.Max(frontDistance, Mathf.Max(leftDistance, rightDistance));

                sensors.Add(new Sensor(angle) { distance = distance });
            }
            return sensors;
        }

        private static void Reject(Action action, string message)
        {
            try
            {
                action();
            }
            catch (Exception exception) when (exception is InvalidDataException || exception is ArgumentException)
            {
                return;
            }
            throw new Exception(message);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new Exception(message);
            }
        }
    }
}
