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

            Control Step(float angle = 0, float distance = 10, float speed = 1) =>
                fuzzy.Evaluate(road, angle, distance, .02f, speed);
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
            for (int i = 0; i < 80; i++) Step(0, .51f, 0);
            Require(fuzzy.Arrived && !fuzzy.Reversing && fuzzy.Result.Drive == 0, "Stay parked");
            fuzzy.Reset();
            road[5] = new Sensor(0, .6f);
            Step();
            Close(fuzzy.Front.Get("Near").Degree, .5f);
            Close(fuzzy.Rays[5].Get("Medium").Degree, .5f);
            var extended = new FuzzyController(config, 6);
            extended.Evaluate(new[] { new Sensor(0, 1.2f) }, 0, 5, .02f, 1);
            Close(extended.Front.Get("Near").Degree, .5f);
            Close(extended.Front.Get("Medium").Degree, .5f);
            road[5] = new Sensor(0, .2f);
            road[8] = new Sensor(90, .2f);
            fuzzy.Reset();
            Require(Step().Brake > .65f, "Front obstacle");
            for (int i = 0; i < 32; i++) Step(speed: 0);
            Require(fuzzy.Reversing && fuzzy.Result.Drive < 0 && fuzzy.Result.Steering > 0, "Reverse turn");
            road[1] = new Sensor(-120, .8f);
            Require(Step().Brake < .65f, "Side ray must not lock reverse");
            road[1] = new Sensor(-120, 3);
            road[11] = new Sensor(180, .92f);
            Step();
            Close(fuzzy.Rear.Value, .92f);
            Require(!fuzzy.Reversing && fuzzy.Result.Drive >= 0, "Rear bumper clearance");
            for (int i = 0; i < 40; i++) Step(speed: 0);
            Require(!fuzzy.Reversing, "Do not back into a wall");
            road[11] = new Sensor(180, 3);
            Step(speed: 0);
            Require(fuzzy.Reversing, "Resume when rear clears");
            road[11] = new Sensor(180, 1);
            Step();
            Close(fuzzy.Reverse.Degree, .5f);
            road[11] = new Sensor(180, 3);
            road[0] = new Sensor(-150, .1f);
            Step();
            Require(!fuzzy.Reversing && fuzzy.FollowingWall && !fuzzy.PassLeft, "Rear guard / wall side");
            road[0] = new Sensor(-150, 3);
            road[5] = new Sensor(0, 3);
            road[8] = new Sensor(90, 3);
            for (int i = 0; i < 550; i++) Step(170, 12);
            Require(fuzzy.FollowingWall && !fuzzy.PassLeft && fuzzy.Result.Steering > 0,
                "Keep rounding the wall when the side rays lose contact");
            Step(15, 9);
            Require(!fuzzy.FollowingWall, "Return to goal when closer and facing a clear path");

            // Упёрлись в верхнюю стену. Справа открывается проход в сторону цели.
            fuzzy.Reset();
            road[5] = new Sensor(0, 1.35f);
            road[4] = new Sensor(-30, 1.55f);
            road[6] = new Sensor(30, 1.55f);
            road[2] = new Sensor(-90, 1.2f);
            for (int i = 0; i < 310; i++) Step(-90, 3.7f);
            Require(fuzzy.FollowingWall && !fuzzy.ThroughGap && fuzzy.PassLeft, "Single free ray");
            road[2] = new Sensor(-90, 2.94f);
            Step(-90, 3.7f);
            Close(fuzzy.Gap.Degree, .5f);
            road[2] = new Sensor(-90, 3);
            road[1] = new Sensor(-120, 1.1f);
            Require(Step(-90, 3.7f).Steering < 0 && fuzzy.ThroughGap, "Take the right opening");
            Close(fuzzy.Gap.Degree, 1);
            for (int i = 0; i < 32; i++) Step(-90, 3.7f, 0);
            Require(fuzzy.Reversing && fuzzy.Result.Steering > 0, "Reverse toward the opening");

            fuzzy.Reset();
            for (int i = 0; i < road.Length; i++)
                road[i] = new Sensor((i - 5) * 30, 3);
            road[4] = new Sensor(-30, 1.4f);
            Require(Step(0, 4).Steering > 0, "Keep the right bumper clear of the doorway");
            Close(fuzzy.Gap.Degree, 1);
            road[4] = new Sensor(-30, 3);

            fuzzy.Reset();
            road[5] = new Sensor(0, 1.3f);
            Require(Step().Steering > .5f, "Symmetric wall must not cancel steering");
            Require(fuzzy.BypassLeft.Degree > fuzzy.BypassRight.Degree, "Stable tie break");
            fuzzy.Reset();
            Require(Step(-2).Steering < -.5f, "Equal clearance should favor the goal side");

            // Коридор: не поворачивать сквозь стену к боковой цели, центрироваться,
            // а у открывшегося выхода снова учитывать направление цели.
            fuzzy.Reset();
            for (int i = 0; i < road.Length; i++)
                road[i] = new Sensor((i - 5) * 30, 3);
            road[8] = new Sensor(90, .6f);
            road[2] = new Sensor(-90, .6f);
            var corridor = Step(60, 8);
            Require(Math.Abs(corridor.Steering) < .1f && corridor.Drive > .2f,
                "Hold a straight course inside a narrow corridor");

            road[8] = new Sensor(90, .5f);
            road[2] = new Sensor(-90, .75f);
            Require(Step(0, 8).Steering < -.3f, "Center away from the nearer left wall");

            road[8] = new Sensor(90, 3);
            road[2] = new Sensor(-90, .6f);
            Require(Step(60, 8).Steering > .2f, "Turn toward the open left corridor exit");

            road[8] = new Sensor(90, .6f);
            road[2] = new Sensor(-90, 3);
            Require(Step(-60, 8).Steering < -.2f, "Turn toward the open right corridor exit");

            // Диагональный луч может видеть торец туннеля, пока центральный проход свободен.
            fuzzy.Reset();
            for (int i = 0; i < road.Length; i++)
                road[i] = new Sensor((i - 5) * 30, 3);
            road[6] = new Sensor(30, .6f);
            var tunnelEntry = Step(35, 8);
            Require(tunnelEntry.Drive > 0 && tunnelEntry.Steering > 0 && tunnelEntry.Brake < .65f &&
                !fuzzy.Reversing, "Continue through a clear center gap beside a diagonal obstacle");

            fuzzy.Reset();
            var checkedTunnel = fuzzy.Evaluate(road, 35, 8, .02f, 1, .1f, 1.5f, .2f);
            Require(checkedTunnel.Drive > 0 && checkedTunnel.Steering > 0 && checkedTunnel.Brake < .65f,
                "Choose the physically clear left path into a tunnel");

            foreach (float front in new[] { .2f, .6f, 1f, 1.8f, 3f })
            foreach (float side in new[] { .2f, .6f, 3f })
            foreach (float distance in new[] { .4f, .6f, 1f, 2f, 9f })
            for (int angle = -180; angle <= 180; angle += 5)
            {
                fuzzy.Reset();
                road[5] = new Sensor(0, front);
                road[8] = new Sensor(90, side);
                var result = Step(angle, distance);
                Require(fuzzy.Diagnostic == null && Math.Abs(result.Drive) <= 1 &&
                    Math.Abs(result.Steering) <= 1 && result.Brake >= 0 && result.Brake <= 1,
                    $"Coverage: {front}, {side}, {distance}, {angle}");
            }
            Debug.Log("PASS: membership, inference, centroid, coverage, navigation and recovery");
        }

        private static void Close(float value, float expected) =>
            Require(Math.Abs(value - expected) < .0001f, $"Expected {expected}, got {value}");

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }
    }
}
