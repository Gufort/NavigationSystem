using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Navigation
{
    [Serializable]
    public sealed class RuleConfiguration
    {
        [Serializable] public class ObstacleSets { public float[] Near, Medium, Far; }
        [Serializable] public class DirectionSets { public float[] SharpRight, Right, Aligned, Left, SharpLeft; }
        [Serializable] public class GoalSets { public float[] Arrived, Near, Far; }
        [Serializable] public class DriveSets { public float[] Reverse, Neutral, Slow, Medium, Fast; }
        [Serializable] public class SteeringSets { public float[] SharpRight, Right, Straight, Left, SharpLeft; }
        [Serializable] public class BrakeSets { public float[] None, Soft, Hard; }

        public float referenceRange;
        public ObstacleSets obstacle;
        public DirectionSets angle;
        public GoalSets goal;
        public DriveSets drive;
        public SteeringSets steering;
        public BrakeSets brake;

        public static RuleConfiguration LoadDefault()
        {
            string path = Path.Combine(Application.streamingAssetsPath, "Navigation", "fuzzy-rules.json");
            var config = JsonUtility.FromJson<RuleConfiguration>(File.ReadAllText(path));
            if (config == null || config.obstacle == null || config.angle == null || config.goal == null ||
                config.drive == null || config.steering == null || config.brake == null)
                throw new InvalidDataException("Отсутствует переменная в " + path);
            return config;
        }

        private static Term Set(string name, float[] points, float scale = 1)
        {
            if (points == null || (points.Length != 3 && points.Length != 4))
                throw new InvalidDataException(name + " требует 3 или 4 границы");
            return new Term(name, new Membership(points[0] * scale, points[1] * scale,
                points[points.Length - 2] * scale, points[points.Length - 1] * scale));
        }

        private static Variable Input(string name, float min, float max, params Term[] terms)
        {
            var input = new Variable(name, min, max, terms);
            if (terms[0].Shape.B != min || terms[terms.Length - 1].Shape.C != max)
                throw new InvalidDataException(name + " не покрывает границы диапазона");
            for (int i = 1; i < terms.Length; i++)
                if (terms[i - 1].Shape.D <= terms[i].Shape.A || terms[i - 1].Shape.B > terms[i].Shape.B)
                    throw new InvalidDataException(name + " требует упорядоченных пересекающихся множеств");
            return input;
        }

        internal Variable Obstacle(string name, float range)
        {
            if (!(referenceRange > 0 && range > 0))
                throw new InvalidDataException("Дальность должна быть положительной");
            float scale = range / referenceRange;
            return Input(name, 0, referenceRange * scale, Set("Near", obstacle.Near, scale),
                Set("Medium", obstacle.Medium, scale), Set("Far", obstacle.Far, scale));
        }

        internal Variable Angle(string name = "Angle") => Input(name, -180, 180,
            Set("SharpRight", angle.SharpRight), Set("Right", angle.Right), Set("Aligned", angle.Aligned),
            Set("Left", angle.Left), Set("SharpLeft", angle.SharpLeft));

        internal Variable Goal(float arrivalDistance)
        {
            float scale = arrivalDistance / .5f;
            var far = Set("Far", goal.Far, scale);
            return Input("Goal", 0, far.Shape.D, Set("Arrived", goal.Arrived, scale),
                Set("Near", goal.Near, scale), far);
        }

        internal Variable Drive() => new("Drive", -1, 1, Set("Drive.Reverse", drive.Reverse),
            Set("Drive.Neutral", drive.Neutral), Set("Drive.Slow", drive.Slow),
            Set("Drive.Medium", drive.Medium), Set("Drive.Fast", drive.Fast));

        internal Variable Steering() => new("Steering", -1, 1, Set("Steering.SharpRight", steering.SharpRight),
            Set("Steering.Right", steering.Right), Set("Steering.Straight", steering.Straight),
            Set("Steering.Left", steering.Left), Set("Steering.SharpLeft", steering.SharpLeft));

        internal Variable Brake() => new("Brake", 0, 1, Set("Brake.None", brake.None),
            Set("Brake.Soft", brake.Soft), Set("Brake.Hard", brake.Hard));

        internal static void Validate(Rule[] rules)
        {
            var ids = new HashSet<string>();
            foreach (var rule in rules)
                if (!ids.Add(rule.Id))
                    throw new InvalidDataException("Повторяется правило " + rule.Id);
        }
    }
}
