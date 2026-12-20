using System;

namespace Navigation
{
    public readonly struct Sensor
    {
        public readonly float Angle, Distance;
        public Sensor(float angle, float distance) => (Angle, Distance) = (angle, distance);
    }

    public readonly struct Control
    {
        public readonly float Drive, Steering, Brake;
        public Control(float drive, float steering, float brake) =>
            (Drive, Steering, Brake) = (drive, steering, brake);
    }

    public readonly struct Membership
    {
        public readonly float A, B, C, D;

        public Membership(float a, float b, float c) : this(a, b, b, c) { }

        public Membership(float a, float b, float c, float d)
        {
            if (!(float.MinValue <= a && a <= b && b <= c && c <= d && d <= float.MaxValue && a < d))
                throw new ArgumentException("Некорректные границы функции принадлежности");
            (A, B, C, D) = (a, b, c, d);
        }

        public float At(float x)
        {
            if (x < A || x > D) return 0;
            if (x < B) return (x - A) / (B - A);
            if (x > C) return (D - x) / (D - C);
            return 1;
        }
    }

    // Промежуточный вывод. Несколько правил объединяют его активации через max.
    public class Fact
    {
        public readonly string Name;
        public float Degree { get; internal set; }
        public float Previous { get; private set; }

        public Fact(string name) => Name = name;

        internal void Advance()
        {
            Previous = Degree;
            Degree = 0;
        }

        internal void Reset() => Previous = Degree = 0;
    }

    public sealed class Term : Fact
    {
        public readonly Membership Shape;
        public readonly float[] Curve = new float[Variable.Points];

        public Term(string name, Membership shape) : base(name) => Shape = shape;
    }

    public sealed class Variable
    {
        public const int Points = 201;
        public readonly string Name;
        public readonly float Min, Max;
        public readonly Term[] Terms;
        public readonly float[] Aggregate = new float[Points];
        public float Value { get; private set; }
        public bool Empty { get; private set; }

        public Variable(string name, float min, float max, params Term[] terms)
        {
            (Name, Min, Max, Terms) = (name, min, max, terms);
            foreach (var term in terms)
            {
                if (term.Shape.A < min || term.Shape.D > max)
                    throw new ArgumentException($"{name}.{term.Name} вне диапазона");
                for (int i = 0; i < Points; i++)
                    term.Curve[i] = term.Shape.At(X(i));
                if (!Array.Exists(term.Curve, y => y > 0))
                    throw new ArgumentException($"{name}.{term.Name} не попадает в сетку");
            }
        }

        public Term Get(string name) => Array.Find(Terms, term => term.Name == name)
            ?? throw new ArgumentException($"Неизвестное множество {Name}.{name}");

        public float X(int i) => Min + (Max - Min) * i / (Points - 1);

        public void Fuzzify(float value)
        {
            Value = value;
            float x = Math.Clamp(value, Min, Max);
            foreach (var term in Terms)
                term.Degree = term.Shape.At(x);
        }

        public void Clear()
        {
            Value = 0;
            Empty = false;
            Array.Clear(Aggregate, 0, Points);
            foreach (var term in Terms)
                term.Degree = 0;
        }

        public float Defuzzify(float fallback)
        {
            for (int i = 0; i < Points; i++)
            {
                float height = 0;
                // max(min(a, μ), min(b, μ)) = min(max(a, b), μ).
                foreach (var term in Terms)
                    height = Math.Max(height, Math.Min(term.Degree, term.Curve[i]));
                Aggregate[i] = height;
            }
            return Value = Centroid(fallback);
        }

        private float Centroid(float fallback)
        {
            double area = 0, moment = 0;
            for (int i = 0; i < Points; i++)
            {
                // Общий шаг интегрирования сокращается в отношении.
                double y = Aggregate[i] * (i == 0 || i == Points - 1 ? .5 : 1);
                area += y;
                moment += X(i) * y;
            }
            Empty = area == 0;
            if (Empty) return fallback;
            double center = moment / area;
            return Math.Abs(center) < 1e-7 ? 0 : (float)center;
        }
    }

    public sealed class Condition
    {
        public readonly string Text;
        public readonly Func<float> Evaluate;

        public Condition(string text, Func<float> evaluate) => (Text, Evaluate) = (text, evaluate);
        public static Condition operator &(Condition a, Condition b) =>
            new($"({a.Text} AND {b.Text})", () => Math.Min(a.Evaluate(), b.Evaluate()));
        public static Condition operator |(Condition a, Condition b) =>
            new($"({a.Text} OR {b.Text})", () => Math.Max(a.Evaluate(), b.Evaluate()));
        public static Condition operator !(Condition a) => new($"NOT {a.Text}", () => 1 - a.Evaluate());
    }

    public sealed class Rule
    {
        public readonly string Id, Description, Explanation;
        public readonly float Weight;
        private readonly Condition condition;
        internal readonly Fact[] Conclusions;
        public float Strength { get; internal set; }

        public Rule(string id, string description, Condition when, float weight, params Fact[] then)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(description) ||
                !(weight >= 0 && weight <= 1) || then.Length == 0)
                throw new ArgumentException($"Некорректное правило {id}");
            (Id, Description, condition, Weight, Conclusions) = (id, description, when, weight, then);
            Explanation = when.Text + " → " + string.Join(", ", Array.ConvertAll(then, t => t.Name));
        }

        public void Apply()
        {
            Strength = condition.Evaluate() * Weight;
            foreach (var conclusion in Conclusions)
                conclusion.Degree = Math.Max(conclusion.Degree, Strength);
        }
    }
}
