using System.Collections.Generic;
using UnityEngine;

namespace Navigation
{
    public class Simulation : ITelemetry, ISimulationControl, ISensorProvider, IFuzzyProvider, IScenarioControl, IMapProvider
    {
        public const float SensorRange = 12;
        public IReadOnlyList<Sensor> Sensors => sensors;
        public FuzzyController Fuzzy => fuzzy;
        public MapData Map => map;
        public MapData map;
        public readonly List<Sensor> sensors = new List<Sensor>();
        public readonly List<Vector2> trail = new List<Vector2>();
        public FuzzyController fuzzy
        {
            get;
            private set;
        }
        public Vector2 Position
        {
            get;
            private set;
        }
        public float Speed
        {
            get;
            private set;
        }
        public float Heading
        {
            get;
            private set;
        }

        public float GoalAngle => Mathf.DeltaAngle(Heading, Mathf.Atan2(map.goal.y - Position.y, map.goal.x - Position.x) * Mathf.Rad2Deg);
        public float GoalDistance => Vector2.Distance(Position, map.goal);
        public RunState state;
        public float time, distance;
        public int collisions;
        public Simulation(RuleConfiguration configuration = null)
        {
            fuzzy = new FuzzyController(configuration ?? RuleConfiguration.LoadDefault());
            for (int a = -150; a <= 150; a += 30)
                sensors.Add(new Sensor(a));
            LoadScenario(1);
        }

        public void ReloadRules()
        {
            var controller = new FuzzyController(RuleConfiguration.LoadDefault());
            fuzzy = controller;
            Reset();
        }

        public void Start()
        {
            if (state == RunState.Reached || state == RunState.Collision)
                Reset();
            state = RunState.Running;
        }

        public void Pause()
        {
            if (state == RunState.Running)
                state = RunState.Paused;
            else if (state == RunState.Paused)
                state = RunState.Running;
        }

        public void Reset()
        {
            Position = map.start;
            Heading = map.heading;
            Speed = time = distance = 0;
            collisions = 0;
            state = RunState.Stopped;
            trail.Clear();
            trail.Add(Position);
            fuzzy.Reset();
            Sense();
        }

        public static Vector2 Direction(float degrees) => new Vector2(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));
        public void Sense()
        {
            foreach (var s in sensors)
            {
                s.distance = SensorRange;
                var dir = Direction(Heading + s.angle);
                for (float d = .05f; d <= SensorRange; d += .05f)
                {
                    var p = Position + dir * d;
                    if (Mathf.Abs(p.x) > 18 || Mathf.Abs(p.y) > 12)
                    {
                        s.distance = d;
                        break;
                    }
                    bool hit = false;
                    for (int i = 0; i < map.obstacles.Count; i++)
                    {
                        if (map.obstacles[i].Contains(p))
                        {
                            hit = true;
                            break;
                        }
                    }
                    if (hit)
                    {
                        s.distance = d;
                        break;
                    }
                }
            }
        }

        public void Step(float dt)
        {
            if (state == RunState.Reached || state == RunState.Collision)
                return;
            Sense();
            fuzzy.Evaluate(sensors, GoalAngle, GoalDistance, dt);
            Speed = fuzzy.speed;
            Heading = Mathf.Repeat(Heading + fuzzy.turn * dt, 360);
            var next = Position + Direction(Heading) * Speed * dt;
            bool hit = Mathf.Abs(next.x) > 17.7f || Mathf.Abs(next.y) > 11.7f || map.obstacles.Exists(r => new Rect(r.xMin - .28f, r.yMin - .28f, r.width + .56f, r.height + .56f).Contains(next));
            if (hit)
            {
                collisions++;
                state = RunState.Collision;
                Speed = 0;
            }
            else
            {
                distance += Vector2.Distance(Position, next);
                Position = next;
                if (Vector2.Distance(trail[trail.Count - 1], Position) > .08f)
                {
                    trail.Add(Position);
                    if (trail.Count > 20000)
                        trail.RemoveAt(0);
                }
            }
            time += dt;
            if (GoalDistance < .5f)
            {
                state = RunState.Reached;
                Speed = 0;
            }
            Sense();
        }

        public void LoadScenario(int id)
        {
            map = new MapData();
            var o = map.obstacles;
            if (id == 1)
            {
                o.Add(new Rect(-5, -3, 2, 6));
                o.Add(new Rect(2, 1, 2, 6));
                o.Add(new Rect(5, -7, 2, 5));
            }
            if (id == 2)
            {
                o.Add(new Rect(-16, 2, 32, 1));
                o.Add(new Rect(-16, -3, 32, 1));
            }
            if (id == 3)
            {
                for (int i = 0; i < 4; i++)
                    o.Add(new Rect(-8 + i * 5, i % 2 == 0 ? -12 : -5, 1, 17));
                map.start = new Vector2(-14, -8);
                map.goal = new Vector2(15, 8);
            }
            if (id == 4 || id == 5)
            {
                map.start = new Vector2(-5, 0);
                U(o, -8, -4);
                if (id == 5)
                {
                    U(o, 3, 3);
                    map.goal = new Vector2(14, 7);
                }
            }
            if (id == 6)
            {
                // Goal is under a tall block next to the wall: the car must not orbit the arena.
                map.start = new Vector2(-8, 0);
                map.goal = new Vector2(11, 0);
                o.Add(new Rect(10.4f, 1, 2, 9));
                o.Add(new Rect(-2, -4, 2, 2));
                o.Add(new Rect(-3, 2, 2, 2));
                o.Add(new Rect(3, -6, 2, 5));
            }
            Reset();
        }

        void U(List<Rect> o, float x, float y)
        {
            o.Add(new Rect(x, y, 7, .7f));
            o.Add(new Rect(x, y + 8, 7, .7f));
            o.Add(new Rect(x + 6.3f, y, .7f, 8));
        }
    }
}

