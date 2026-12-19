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

            Debug.Log("PASS: rules file drives actual speed; duplicate ids, unknown inputs, invalid JSON and missing file rejected.");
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
