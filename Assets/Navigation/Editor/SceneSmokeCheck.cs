using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

namespace Navigation.Editor
{
    [InitializeOnLoad]
    public static class SceneSmokeCheck
    {
        const string Request = "Temp/navigation-smoke-request";
        const string Result = "Temp/navigation-smoke-result.txt";
        static int phase;
        static double deadline;
        static SimulatorUI ui;
        static string failure;
        static SceneSmokeCheck()
        {
            EditorApplication.update += Poll;
        }
        [MenuItem("Navigation/Check scene in Play Mode")]
        public static void RequestCheck()
        {
            File.WriteAllText(Request, "run");
        }

        static void Require(bool condition, string message)
        {
            if (!condition)
                throw new Exception(message);
        }

        static Button Button(string name)
        {
            return ui.GetComponentsInChildren<Button>(true).First(b => b.gameObject.name == name && b.gameObject.activeInHierarchy);
        }

        static void Log(string message, string trace, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error)
                failure = message;
        }

        static void Poll()
        {
            try
            {
                if (phase == 0)
                {
                    if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
                        return;
                    if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != "Assets/Scenes/FuzzyNavigation.unity")
                        return;
                    File.Delete(Request);
                    phase = 1;
                    RuleConfigurationValidation.Validate();
                    failure = null;
                    Application.logMessageReceived += Log;
                    EditorApplication.isPaused = false;
                    phase = 1;
                    deadline = EditorApplication.timeSinceStartup + 30;
                    EditorApplication.EnterPlaymode();
                    return;
                }
                if (phase == 1)
                {
                    if (EditorApplication.timeSinceStartup > deadline)
                        throw new Exception("Play Mode startup timed out");
                    if (!EditorApplication.isPlaying)
                        return;
                    phase = 2;
                    deadline = EditorApplication.timeSinceStartup + 2;
                    return;
                }
                if (EditorApplication.timeSinceStartup < deadline)
                    return;
                if (phase == 2)
                {
                    Require(failure == null, "Runtime error: " + failure);
                    ui = UnityEngine.Object.FindAnyObjectByType<SimulatorUI>();
                    Require(ui != null && ui.sim != null, "Simulation missing");
                    var canvas = ui.GetComponent<Canvas>();
                    Require(canvas != null && canvas.isActiveAndEnabled, "Canvas missing/inactive");
                    Canvas.ForceUpdateCanvases();
                    Require(ui.mapView != null && ui.mapView.rectTransform.rect.width > 100 && ui.mapView.rectTransform.rect.height > 100, "Map viewport has no visible size");
                    Require(ui.mapView.canvasRenderer.GetMesh().vertexCount > 0, "Map mesh is empty");
                    Require(ui.GetComponentsInChildren<TMP_Text>().Any(t => t.isActiveAndEnabled && t.textInfo.characterCount > 0), "No visible text");
                    Require(UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null, "EventSystem missing");
                    var previousController = ui.sim.fuzzy;
                    Button("Перечитать правила").onClick.Invoke();
                    Require(!ReferenceEquals(previousController, ui.sim.fuzzy), "Rules reload failed");
                    Button("Старт").onClick.Invoke();
                    Require(ui.sim.state == RunState.Running, "Start failed");
                    phase = 3;
                    deadline = EditorApplication.timeSinceStartup + 3;
                    return;
                }
                if (phase == 3)
                {
                    Require(ui.sim.time > 0 && ui.sim.distance > 0, "Simulation does not advance");
                    Button("Пауза / Продолжить").onClick.Invoke();
                    Require(ui.sim.state == RunState.Paused, "Pause failed");
                    Button("Сброс").onClick.Invoke();
                    Require(ui.sim.state == RunState.Stopped && ui.sim.time == 0, "Reset failed");
                    Require(failure == null, "Runtime error: " + failure);
                    File.WriteAllText(Result, "PASS: rules file and invalid configuration checks; Play Mode, Canvas, map mesh, text, EventSystem, rules reload, Start, movement, Pause, Reset.\n");
                    Finish();
                }
            }
            catch (Exception e)
            {
                File.WriteAllText(Result, "FAIL: " + e);
                Finish();
            }
        }

        static void Finish()
        {
            phase = 0;
            Application.logMessageReceived -= Log;
            if (EditorApplication.isPlaying)
                EditorApplication.ExitPlaymode();
        }
    }
}
