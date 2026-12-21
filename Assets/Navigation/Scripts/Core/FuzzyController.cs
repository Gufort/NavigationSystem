using System;
using System.Collections.Generic;

namespace Navigation
{
    public sealed class FuzzyController
    {
        public readonly Variable Front, Left, Right, Rear, Angle, Goal, Drive, Steering, Brake;
        public readonly Variable Center, ApproachAngle;
        public readonly Variable[] Inputs, Outputs;
        public readonly Rule[] Rules;
        public readonly List<Variable> Rays = new();

        public readonly Fact Parked = new("Parked");
        public readonly Fact Reverse = new("Reverse");
        public readonly Fact Wall = new("Wall");
        public readonly Fact Gap = new("Gap");
        public readonly Fact BypassLeft = new("BypassLeft");
        public readonly Fact BypassRight = new("BypassRight");
        private readonly HashSet<Fact> facts = new();

        // Эти свойства нужны только для отображения и тестов. Правила читают степени.
        public bool Reversing => Reverse.Degree >= .5f;
        public bool FollowingWall => Wall.Degree >= .5f;
        public bool ThroughGap => Gap.Degree >= .5f;
        public bool PassLeft => BypassLeft.Degree >= BypassRight.Degree;
        public bool Arrived => Parked.Degree >= .5f;
        public string Diagnostic { get; private set; }
        public Control Result { get; private set; }

        private readonly RuleConfiguration config;
        internal readonly float Range, StuckSeconds, ReverseSeconds, ArrivalDistance;
        internal readonly float[] Distances = new float[12];
        internal float RearAxis => Distances[11];
        internal float LeftGap, RightGap, StationaryTime, ReverseTime, NoProgress;
        internal float PathForward, PathLeft, PathRight;
        internal float NoseClearance;
        internal float GoalClearance;
        internal float ReverseLeft, ReverseRight;
        internal float Progress => entryDistance - Goal.Value;
        internal float Closest { get; private set; }
        private float bestDistance, entryDistance, lastAngle;

        public FuzzyController(RuleConfiguration config, float range = 3, float stuckSeconds = .6f,
            float reverseSeconds = 1, float arrivalDistance = .5f)
        {
            this.config = config;
            Range = range;
            StuckSeconds = stuckSeconds;
            ReverseSeconds = reverseSeconds;
            ArrivalDistance = arrivalDistance;
            Front = config.Obstacle("Front", range);
            Left = config.Obstacle("Left", range);
            Right = config.Obstacle("Right", range);
            Rear = config.Obstacle("Rear", range);
            Center = config.Obstacle("Center", range);
            Angle = config.Angle();
            ApproachAngle = config.Angle("ApproachAngle");
            Goal = config.Goal(arrivalDistance);
            Drive = config.Drive();
            Steering = config.Steering();
            Brake = config.Brake();
            Inputs = new[] { Front, Left, Right, Rear, Center, Angle, Goal, ApproachAngle };
            Outputs = new[] { Drive, Steering, Brake };
            Rules = NavigationRules.Create(this);
            RuleConfiguration.Validate(Rules);
            foreach (var rule in Rules)
                foreach (var conclusion in rule.Conclusions)
                    if (!(conclusion is Term)) facts.Add(conclusion);
            Reset();
        }

        public void Reset()
        {
            StationaryTime = ReverseTime = NoProgress = lastAngle = entryDistance = 0;
            PathForward = PathLeft = PathRight = 0;
            Closest = bestDistance = float.PositiveInfinity;
            Result = default;
            Diagnostic = null;
            foreach (var fact in facts) fact.Reset();
            foreach (var variable in Inputs) variable.Clear();
            foreach (var ray in Rays) ray.Clear();
            foreach (var output in Outputs) output.Clear();
            foreach (var rule in Rules) rule.Strength = 0;
        }

        public Control Evaluate(IReadOnlyList<Sensor> sensors, float angle, float distance, float dt, float speed)
            => Evaluate(sensors, angle, distance, dt, speed, 0, 0, 0);

        public Control Evaluate(IReadOnlyList<Sensor> sensors, float angle, float distance, float dt, float speed,
            float pathForward, float pathLeft, float pathRight, float noseClearance = float.PositiveInfinity,
            float reverseLeft = 0, float reverseRight = 0, float goalClearance = -1)
        {
            GoalClearance = goalClearance;
            ReverseLeft = reverseLeft;
            ReverseRight = reverseRight;
            NoseClearance = noseClearance;
            PathForward = Math.Clamp(pathForward, 0, Range);
            PathLeft = Math.Clamp(pathLeft, 0, Range);
            PathRight = Math.Clamp(pathRight, 0, Range);
            ReadSensors(sensors);
            Goal.Fuzzify(distance);
            angle %= 360;
            if (angle > 180) angle -= 360;
            if (angle < -180) angle += 360;
            // Устойчивый знак на шве углов при дрожании измерения.
            if (Math.Abs(angle) >= 175 && Math.Abs(lastAngle) >= 175)
                angle = Math.Sign(lastAngle) * Math.Abs(angle);
            lastAngle = angle;
            Angle.Fuzzify(angle);
            ApproachAngle.Fuzzify(Math.Clamp(angle * Range / Math.Max(distance, ArrivalDistance), -180, 180));
            UpdateHistory(dt, speed);

            foreach (var fact in facts) fact.Advance();
            foreach (var output in Outputs) output.Clear();
            foreach (var rule in Rules) rule.Apply();
            Result = new Control(Drive.Defuzzify(0), Steering.Defuzzify(0), Brake.Defuzzify(1));
            Diagnostic = null;
            foreach (var output in Outputs)
                if (output.Empty) Diagnostic += $"Нет активных правил для {output.Name}. ";
            return Result;
        }

        private void ReadSensors(IReadOnlyList<Sensor> sensors)
        {
            if (Rays.Count != sensors.Count)
            {
                Rays.Clear();
                foreach (var sensor in sensors)
                    Rays.Add(config.Obstacle($"Луч {sensor.Angle:0}°", Range));
            }

            // Порядок объектов в сцене не важен. Ячейки идут от -150° до 180°.
            Array.Fill(Distances, Range);
            LeftGap = RightGap = Range;
            for (int i = 0; i < sensors.Count; i++)
            {
                var sensor = sensors[i];
                float d = Math.Clamp(sensor.Distance, 0, Range);
                Rays[i].Fuzzify(d);
                int index = ((int)Math.Round(sensor.Angle / 30) + 5 + Distances.Length) % Distances.Length;
                Distances[index] = Math.Min(Distances[index], d);
                float abs = Math.Abs(sensor.Angle);
                if (abs > 15 && abs < 75 && d < Range)
                {
                    float gap = d * (float)Math.Sin(abs * Math.PI / 180);
                    if (sensor.Angle > 0) LeftGap = Math.Min(LeftGap, gap);
                    else RightGap = Math.Min(RightGap, gap);
                }
            }
            Center.Fuzzify(Distances[5]);
            Front.Fuzzify(Math.Min(Distances[5], Math.Min(Distances[4], Distances[6])));
            Left.Fuzzify(Math.Min(Distances[7], Distances[8]));
            Right.Fuzzify(Math.Min(Distances[2], Distances[3]));
            Rear.Fuzzify(Math.Min(RearAxis, Math.Min(Math.Min(Distances[0], Distances[1]),
                Math.Min(Distances[9], Distances[10]))));
        }

        private void UpdateHistory(float dt, float speed)
        {
            Closest = Math.Min(Closest, Goal.Value);
            StationaryTime = speed < .08f && Reverse.Degree < .5f ? StationaryTime + dt : 0;
            ReverseTime = Reverse.Degree >= .5f ? ReverseTime + dt : 0;
            if (Wall.Degree < .5f) entryDistance = Goal.Value;
            if (Goal.Value < bestDistance - .1f || (Wall.Previous >= .5f && Wall.Degree < .5f))
            {
                bestDistance = Goal.Value;
                NoProgress = 0;
            }
            else NoProgress += dt;
        }
    }
}
