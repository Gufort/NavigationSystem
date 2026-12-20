using System;
using UnityEditor;
using UnityEngine;

namespace Navigation.Editor
{
    public static class RuleConfigurationValidation
    {
        [MenuItem("Navigation/Validate rules file")]
        public static void Validate()
        {
            var config = RuleConfiguration.LoadDefault();
            var fuzzy = new FuzzyController(config);
            var road = new Sensor[12];
            for (int i = 0; i < road.Length; i++)
                road[i] = new Sensor((i - 5) * 30, 3);

            var near = new Membership(0, 0, .3f, .9f);
            Close(near.At(0), 1);
            Close(near.At(.6f), .5f);
            Close(near.At(1), 0);
            Close(new Membership(0, .4f, 1).At(.7f), .5f);
            var a = new Condition("a", () => .8f);
            var b = new Condition("b", () => .6f);
            var c = new Condition("c", () => .1f);
            var first = new Term("first", new Membership(0, .3f, .6f));
            var second = new Term("second", new Membership(.4f, .7f, 1));
            var output = new Variable("test", 0, 1, first, second);
            var rule = new Rule("test", "test", a & b & !c, .5f, first, second);
            rule.Apply();
            Close(rule.Strength, .3f);
            Close((a | b).Evaluate(), .8f);
            Close(output.Defuzzify(1), .5f);
            Close(output.Aggregate[100], .3f);
            Close(output.Aggregate[60], .3f);
            new Rule("lower", "test", c, 1, first).Apply();
            Close(first.Degree, .3f);
            Close(output.Defuzzify(1), .5f);
            output.Clear();
            Close(output.Defuzzify(1), 1);
            Require(output.Empty, "Missing empty-area diagnostic");
            new Rule("single", "test", a, 1, first).Apply();
            Close(output.Defuzzify(0), .3f);

            Control Step(float angle = 0, float distance = 10) =>
                fuzzy.Evaluate(road, angle, distance);
            var open = Step();
            Require(open.Drive > .8f && open.Brake == 0, "Open road");
            Close(open.Steering, 0);
            Require(Step(45).Steering > 0 && Step(-45).Steering < 0, "Steering sign");
            Require(Step(179).Steering * Step(-179).Steering > 0, "Rear angle jitter");
            Require(Step(0, 1).Drive < open.Drive, "Approach");
            var approach = Step(0, .51f);
            Require(approach.Drive > 0 && approach.Brake < .65f, "Premature braking");
            var stop = Step(0, .5f);
            Close(stop.Drive, 0);
            Require(stop.Brake > .65f, "Arrival");
            Close(Step().Drive, open.Drive);
            fuzzy.Reset();
            road[5] = new Sensor(0, .6f);
            Step();
            Close(fuzzy.Front.Get("Near").Degree, .5f);
            Close(fuzzy.Rays[5].Get("Medium").Degree, .5f);
            var extended = new FuzzyController(config, 6);
            extended.Evaluate(new[] { new Sensor(0, 1.2f) }, 0, 5);
            Close(extended.Front.Get("Near").Degree, .5f);
            Close(extended.Front.Get("Medium").Degree, .5f);
            road[5] = new Sensor(0, 1.3f);
            var avoid = Step();
            Require(avoid.Steering > .5f && avoid.Drive > 0, "Turn before reaching the wall");
            road[5] = new Sensor(0, .8f);
            road[8] = new Sensor(90, .2f);
            var reverse = Step();
            Require(reverse.Drive < 0 && reverse.Steering > 0, "Reverse when boxed in");
            road[11] = new Sensor(180, .92f);
            Require(Step().Drive >= 0, "Do not back into a wall");
            road[11] = new Sensor(180, 3);
            road[5] = new Sensor(0, 1.3f);
            road[8] = new Sensor(90, 3);
            var repeated = Step();
            Close(avoid.Drive, repeated.Drive);
            Close(avoid.Steering, repeated.Steering);
            Close(avoid.Brake, repeated.Brake);
            road[5] = new Sensor(0, 2.5f);
            Require(Step().Steering > .5f, "Start turning while the wall is still far away");
            road[5] = new Sensor(0, 1.35f);
            road[4] = new Sensor(-30, 1.55f);
            road[6] = new Sensor(30, 1.55f);
            road[1] = new Sensor(-120, 1.1f);
            road[2] = new Sensor(-90, 2.94f);
            Step(-90, 3.7f);
            Close(fuzzy.Gap.Degree, .5f);
            road[2] = new Sensor(-90, 3);
            Require(Step(-90, 3.7f).Steering < 0 && fuzzy.ThroughGap, "Take the right opening");
            for (int i = 0; i < road.Length; i++)
                road[i] = new Sensor((i - 5) * 30, 3);

            // Сравниваем непрерывный поток измерений с независимым выводом
            // для тех же значений после сброса.
            var baseline = new FuzzyController(config);
            foreach (float front in new[] { .2f, .6f, 1f, 1.8f, 3f })
            foreach (float side in new[] { .2f, .6f, 3f })
            foreach (float distance in new[] { .4f, .6f, 1f, 2f, 9f })
            for (int angle = -180; angle <= 180; angle += 5)
            {
                road[5] = new Sensor(0, front);
                road[8] = new Sensor(90, side);
                var result = Step(angle, distance);
                baseline.Reset();
                var expected = baseline.Evaluate(road, angle, distance);
                Close(result.Drive, expected.Drive);
                Close(result.Steering, expected.Steering);
                Close(result.Brake, expected.Brake);
                Require(fuzzy.Diagnostic == null && Math.Abs(result.Drive) <= 1 &&
                    Math.Abs(result.Steering) <= 1 && result.Brake >= 0 && result.Brake <= 1,
                    $"Coverage: {front}, {side}, {distance}, {angle}");
            }
            Debug.Log("PASS: membership, inference, centroid, coverage and history independence");
        }

        private static void Close(float value, float expected) =>
            Require(Math.Abs(value - expected) < .0001f, $"Expected {expected}, got {value}");

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }
    }
}
