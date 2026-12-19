using System;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Navigation.Editor
{
    public static class SimulationValidation
    {
        [MenuItem("Navigation/Validate simulation")]
        public static void Validate()
        {
            var report = new StringBuilder();
            for (int scenario = 0; scenario < 7; scenario++)
            {
                var s = new Simulation();
                s.LoadScenario(scenario);
                var start = s.Position;
                s.Start();
                s.Pause();
                if (s.state != RunState.Paused)
                    throw new Exception("Pause failed");
                s.Pause();
                for (int tick = 0; tick < 45000 && s.state == RunState.Running; tick++)
                {
                    s.Step(.02f);
                    foreach (var sensor in s.sensors)
                        if (sensor.distance < 0 || sensor.distance > Simulation.SensorRange + .01f)
                            throw new Exception("Invalid sensor reading");
                }
                if (s.state != RunState.Reached || s.collisions != 0)
                    throw new Exception("Scenario failed: " + scenario + " / " + s.state);
                report.AppendLine($"Scenario {scenario}: reached, {s.time:F1}s, collisions={s.collisions}");
                string json = JsonUtility.ToJson(s.map);
                var restored = JsonUtility.FromJson<MapData>(json);
                if (restored.obstacles.Count != s.map.obstacles.Count || restored.goal != s.map.goal)
                    throw new Exception("Map round trip failed");
                s.Reset();
                if (s.Position != start || s.time != 0 || s.distance != 0 || s.state != RunState.Stopped)
                    throw new Exception("Reset failed");
            }
            Debug.Log(report.ToString());
        }
        [MenuItem("Navigation/Open simulator")]
        public static void Open()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/FuzzyNavigation.unity");
        }
    }
}
