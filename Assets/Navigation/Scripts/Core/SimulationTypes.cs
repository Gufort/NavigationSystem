using System;
using System.Collections.Generic;
using UnityEngine;

namespace Navigation
{
    public enum RunState
    {
        Stopped,
        Running,
        Paused,
        Reached,
        Collision
    }
    [Serializable]
    public class MapData
    {
        public Vector2 start = new Vector2(-12, 0), goal = new Vector2(12, 0);
        public float heading;
        public List<Rect> obstacles = new List<Rect>();
    }
    public class Sensor
    {
        public float angle, distance;
        public Sensor(float a)
        {
            angle = a;
        }
    }
    public struct Rule
    {
        public string name;
        public float strength;
        public Rule(string n, float s)
        {
            name = n;
            strength = s;
        }
    }
    public interface ITelemetry
    {
        Vector2 Position
        {
            get;
        }
        float Speed
        {
            get;
        }
        float Heading
        {
            get;
        }
        float GoalAngle
        {
            get;
        }
        float GoalDistance
        {
            get;
        }
    }
    public interface ISensorProvider
    {
        IReadOnlyList<Sensor> Sensors
        {
            get;
        }
    }
    public interface IFuzzyProvider
    {
        FuzzyController Fuzzy
        {
            get;
        }
    }
    public interface IScenarioControl
    {
        void LoadScenario(int id);
    }
    public interface IMapProvider
    {
        MapData Map
        {
            get;
        }
    }
    public interface ISimulationControl
    {
        void Start();
        void Pause();
        void Reset();
        void Step(float dt);
    }
}
