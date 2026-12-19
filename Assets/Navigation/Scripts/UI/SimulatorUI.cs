using System;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace Navigation
{
    public class SimulatorUI : MonoBehaviour
    {
        public TMP_FontAsset font;
        public Font sourceFont;
        [NonSerialized] public Simulation sim;
        public bool editing, rays = true, path = true, goalDirection = true, grid = true, labels, showRules = true;
        public MapView mapView;
        readonly System.Collections.Generic.List<TMP_Text> sensorLabels = new System.Collections.Generic.List<TMP_Text>();
        TMP_Text status, telemetry, sensorText, fuzzyText, counters, notice;
        RectTransform tools, scenarioMenu;
        readonly System.Collections.Generic.Dictionary<string, TMP_Text> buttons = new System.Collections.Generic.Dictionary<string, TMP_Text>();
        float multiplier = 1, accumulator, noticeUntil;
        bool details = true;
        Color panel = new Color32(31, 41, 55, 255), card = new Color32(39, 52, 73, 255);
        void Awake()
        {
            Application.runInBackground = true;
            foreach (Transform child in transform)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
            if (font == null)
                font = TMP_FontAsset.CreateFontAsset(sourceFont != null ? sourceFont : Font.CreateDynamicFontFromOSFont("Arial", 20));
            try
            {
                sim = new Simulation();
            }
            catch (InvalidDataException exception)
            {
                ShowConfigurationError(exception.Message);
                enabled = false;
                return;
            }
            Build();
        }

        public void BuildPreview()
        {
            while (transform.childCount > 0)
                DestroyImmediate(transform.GetChild(0).gameObject);
            buttons.Clear();
            sensorLabels.Clear();
            sim = new Simulation();
            Build();
            Update();
            Canvas.ForceUpdateCanvases();
            mapView.SetVerticesDirty();
        }

        RectTransform Panel(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            return (RectTransform)go.transform;
        }

        void Place(RectTransform r, Vector2 min, Vector2 max, Vector2 lo, Vector2 hi)
        {
            r.anchorMin = min;
            r.anchorMax = max;
            r.offsetMin = lo;
            r.offsetMax = hi;
        }

        TMP_Text Text(Transform parent, string value, float size = 18)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<TextMeshProUGUI>();
            t.font = font;
            t.text = value;
            t.fontSize = size;
            t.color = new Color32(249, 250, 251, 255);
            t.raycastTarget = false;
            var l = go.AddComponent<LayoutElement>();
            l.preferredHeight = size + 14;
            return t;
        }

        TMP_Text Button(Transform parent, string label, Action action)
        {
            var r = Panel(label, parent, card);
            var b = r.gameObject.AddComponent<Button>();
            b.onClick.AddListener(() => action());
            var layout = r.gameObject.AddComponent<LayoutElement>();
            layout.preferredWidth = Mathf.Max(90, label.Length * 9 + 24);
            layout.preferredHeight = 44;
            var t = Text(r, label, 17);
            t.alignment = TextAlignmentOptions.Center;
            Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(5, 0), new Vector2(-5, 0));
            buttons[label] = t;
            return t;
        }

        void Row(RectTransform r, float spacing = 8)
        {
            var h = r.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.padding = new RectOffset(12, 12, 10, 10);
            h.childControlWidth = true;
            h.childForceExpandWidth = false;
            h.childControlHeight = true;
            h.childForceExpandHeight = true;
        }

        TMP_Text Card(Transform p, string title, float height)
        {
            var r = Panel(title, p, card);
            r.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            var t = Text(r, title, 18);
            Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(16, 12), new Vector2(-16, -12));
            return t;
        }

        void Build()
        {
            if (Camera.main == null)
            {
                var cameraObject = new GameObject("Simulation Camera", typeof(Camera));
                cameraObject.tag = "MainCamera";
                cameraObject.transform.SetParent(transform, false);
                cameraObject.transform.localPosition = new Vector3(0, 0, -10);
                var camera = cameraObject.GetComponent<Camera>();
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color32(17, 24, 39, 255);
            }
            var canvas = GetComponent<Canvas>();
            if (canvas == null)
                canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = GetComponent<CanvasScaler>();
            if (scaler == null)
                scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            if (GetComponent<GraphicRaycaster>() == null)
                gameObject.AddComponent<GraphicRaycaster>();
            if (FindAnyObjectByType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            var root = Panel("Background", transform, new Color32(17, 24, 39, 255));
            Place(root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var top = Panel("Header", root, panel);
            Place(top, new Vector2(0, 1), Vector2.one, new Vector2(0, -70), Vector2.zero);
            Row(top);
            Text(top, "FUZZY NAVIGATION SIMULATOR", 24).GetComponent<LayoutElement>().preferredWidth = 475;
            Button(top, "Сценарий >", () =>
            {
                scenarioMenu.gameObject.SetActive(!scenarioMenu.gameObject.activeSelf);
            });
            Button(top, "Редактор карты", () =>
            {
                editing = !editing;
                sim.state = RunState.Stopped;
                tools.gameObject.SetActive(editing);
            });
            Button(top, "Сброс", () => sim.Reset());
            status = Text(top, "Остановлено", 18);
            var map = Panel("Map viewport", root, new Color32(16, 23, 36, 255));
            Place(map, Vector2.zero, Vector2.one, new Vector2(16, 112), new Vector2(-450, -86));
            map.gameObject.AddComponent<RectMask2D>();
            var draw = new GameObject("Map", typeof(RectTransform), typeof(CanvasRenderer), typeof(MapView));
            draw.transform.SetParent(map, false);
            mapView = draw.GetComponent<MapView>();
            mapView.ui = this;
            Place(mapView.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var help = Text(map, "Колесо: масштаб  •  Перетаскивание: панорама  •  Зелёный квадрат: цель", 16);
            Place(help.rectTransform, new Vector2(0, 1), Vector2.one, new Vector2(14, -35), new Vector2(-10, -8));
            var side = Panel("Telemetry", root, panel);
            Place(side, new Vector2(1, 0), Vector2.one, new Vector2(-434, 112), new Vector2(-16, -86));
            var scroll = side.gameObject.AddComponent<ScrollRect>();
            side.gameObject.AddComponent<RectMask2D>();
            var content = Panel("Cards", side, panel);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(.5f, 1);
            content.sizeDelta = Vector2.zero;
            var v = content.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = 12;
            v.padding = new RectOffset(12, 12, 12, 12);
            v.childControlWidth = true;
            v.childForceExpandWidth = true;
            v.childControlHeight = true;
            v.childForceExpandHeight = false;
            var fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content;
            scroll.viewport = side;
            scroll.horizontal = false;
            telemetry = Card(content, "СОСТОЯНИЕ МАШИНКИ", 220);
            sensorText = Card(content, "ДАТЧИКИ РАССТОЯНИЯ", 340);
            fuzzyText = Card(content, "НЕЧЁТКАЯ ЭКСПЕРТНАЯ СИСТЕМА", 420);
            Button(content, "Развернуть / свернуть правила", () => details = !details);
            Button(content, "Перечитать правила", ReloadRules);
            foreach (var item in new[] { "Лучи", "Траектория", "Направление на цель", "Сетка", "Значения датчиков", "Активные правила" })
            {
                string name = item;
                Button(content, name, () =>
                {
                    switch (name)
                    {
                        case "Лучи":
                            rays = !rays;
                            break;
                        case "Траектория":
                            path = !path;
                            break;
                        case "Направление на цель":
                            goalDirection = !goalDirection;
                            break;
                        case "Сетка":
                            grid = !grid;
                            break;
                        case "Значения датчиков":
                            labels = !labels;
                            break;
                        default:
                            showRules = !showRules;
                            break;
                    }
                });
            }
            var bottom = Panel("Controls", root, panel);
            Place(bottom, Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 96));
            Row(bottom);
            Button(bottom, "Старт", () =>
            {
                if (!editing)
                    sim.Start();
            });
            Button(bottom, "Пауза / Продолжить", () =>
            {
                if (!editing)
                    sim.Pause();
            });
            Button(bottom, "Один шаг", () =>
            {
                if (!editing && sim.state != RunState.Reached && sim.state != RunState.Collision)
                {
                    sim.state = RunState.Paused;
                    sim.Step(.05f);
                }
            });
            Button(bottom, "Сброс", () => sim.Reset());
            Button(bottom, "Скорость ×", () =>
            {
                rate = (rate + 1) % rates.Length;
                multiplier = rates[rate];
            });
            counters = Text(bottom, "", 17);
            counters.GetComponent<LayoutElement>().preferredWidth = 650;
            tools = Panel("Map editor", map, panel);
            Place(tools, Vector2.zero, new Vector2(1, 0), new Vector2(8, 8), new Vector2(-8, 150));
            var layout = tools.gameObject.AddComponent<GridLayoutGroup>();
            layout.cellSize = new Vector2(165, 38);
            layout.spacing = new Vector2(6, 6);
            layout.padding = new RectOffset(8, 8, 8, 8);
            foreach (string name in new[] { "Выбор", "Препятствие", "Размер", "Удалить", "Старт", "Направление", "Цель" })
            {
                string captured = name;
                Button(tools, name, () => mapView.tool = captured);
            }
            Button(tools, "Очистить", () =>
            {
                sim.map.obstacles.Clear();
                sim.Reset();
            });
            Button(tools, "Сохранить", Save);
            Button(tools, "Загрузить", Load);
            tools.gameObject.SetActive(false);
            scenarioMenu = Panel("Scenario menu", root, panel);
            Place(scenarioMenu, new Vector2(0, 1), new Vector2(0, 1), new Vector2(500, -440), new Vector2(890, -72));
            var menuLayout = scenarioMenu.gameObject.AddComponent<VerticalLayoutGroup>();
            menuLayout.spacing = 5;
            menuLayout.padding = new RectOffset(8, 8, 8, 8);
            menuLayout.childControlWidth = true;
            menuLayout.childForceExpandWidth = true;
            menuLayout.childControlHeight = true;
            menuLayout.childForceExpandHeight = false;
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                Button(scenarioMenu, names[i], () =>
                {
                    scenario = index;
                    sim.LoadScenario(index);
                    scenarioMenu.gameObject.SetActive(false);
                });
            }
            scenarioMenu.gameObject.SetActive(false);
            notice = Text(map, "", 16);
            Place(notice.rectTransform, Vector2.zero, new Vector2(1, 0), new Vector2(16, 160), new Vector2(-12, 190));
        }
        int scenario = 1, rate = 2;
        readonly float[] rates = { .25f, .5f, 1, 2, 4 };
        readonly string[] names = { "Пустая карта", "Простые препятствия", "Узкий коридор", "Лабиринт", "Подкова", "Несколько подков", "Цель у стены" };
        void Update()
        {
            if (sim.state == RunState.Running && !editing)
            {
                accumulator += Time.unscaledDeltaTime * multiplier;
                int steps = 0;
                while (accumulator >= .02f && steps++ < 100)
                {
                    sim.Step(.02f);
                    accumulator -= .02f;
                    if (sim.state != RunState.Running)
                    {
                        accumulator = 0;
                        break;
                    }
                }
            }
            else
                accumulator = 0;
            string[] debugNames = { "Лучи", "Траектория", "Направление на цель", "Сетка", "Значения датчиков", "Активные правила" };
            bool[] debugValues = { rays, path, goalDirection, grid, labels, showRules };
            for (int i = 0; i < debugNames.Length; i++)
                buttons[debugNames[i]].text = (debugValues[i] ? "[x] " : "[ ] ") + debugNames[i];
            string[] states = { "Остановлено", "Выполняется", "Пауза", "Цель достигнута", "Столкновение" };
            status.text = states[(int)sim.state];
            telemetry.text = $"<b>СОСТОЯНИЕ МАШИНКИ</b>\n"
                + $"\n"
                + $"Скорость                 {sim.Speed:F2} м/с\n"
                + $"Направление             {sim.Heading:F1}°\n"
                + $"Угол до цели             {sim.GoalAngle:F1}°\n"
                + $"До цели                    {sim.GoalDistance:F2} м\n"
                + $"Поворот                    {sim.fuzzy.turn:F1}°/с\n"
                + $"Режим: {(sim.Speed == 0 ? "остановка" : sim.fuzzy.escaping ? "выход из ловушки" : sim.fuzzy.near > .3f ? "объезд препятствия" : "движение")}";
            var b = new StringBuilder("<b>ДАТЧИКИ РАССТОЯНИЯ</b>\n\n");
            foreach (var s in sim.sensors)
            {
                string color = s.distance < 1.5f ? "#EF4444" : s.distance < 3 ? "#F59E0B" : "#22C55E";
                b.Append($"{s.angle,4:0}°   <color={color}>{new string('-', Mathf.Clamp(Mathf.RoundToInt(s.distance), 1, 12))}</color>  {s.distance:F2} м\n");
            }
            sensorText.text = b.ToString();
            sensorText.transform.parent.GetComponent<LayoutElement>().preferredHeight = 70 + sim.sensors.Count * 24;
            b = new StringBuilder($"<b>НЕЧЁТКАЯ СИСТЕМА</b>\n"
                + $"\n"
                + $"Расстояние спереди\n"
                + $"Близко: {sim.fuzzy.near:F2}\n"
                + $"Средне: {sim.fuzzy.medium:F2}\n"
                + $"Далеко: {sim.fuzzy.far:F2}\n"
                + $"\n"
                + $"Направление к цели\n"
                + $"Слева: {sim.fuzzy.goalLeft:F2} / Прямо: {sim.fuzzy.goalAligned:F2}\n"
                + $"Справа: {sim.fuzzy.goalRight:F2}\n"
                + $"\n"
                + $"Взвешенный вывод (Sugeno)\n"
                + $"Скорость: {sim.fuzzy.speed:F2} м/с\n"
                + $"Поворот: {sim.fuzzy.turn:F1}°/с\n"
                + $"");
            if (details && showRules)
                foreach (var r in sim.fuzzy.rules)
                    if (r.strength > .001f)
                        b.Append($"\n{r.name}: {r.strength:F2}");
            fuzzyText.text = b.ToString();
            fuzzyText.transform.parent.GetComponent<LayoutElement>().preferredHeight = details && showRules ? 640 : 350;
            if (editing && Time.unscaledTime > noticeUntil)
                notice.text = $"Редактор: {mapView.tool} • ЛКМ: изменить • ПКМ: панорама";
            counters.text = $"{multiplier:0.##}×   |   {sim.time:F1} с   |   Столкновения: {sim.collisions}\nПуть: {sim.distance:F2} м   •   {names[scenario]}";
            while (sensorLabels.Count < sim.sensors.Count)
            {
                var t = Text(mapView.transform, "", 14);
                t.color = new Color32(249, 250, 251, 255);
                t.rectTransform.sizeDelta = new Vector2(90, 24);
                sensorLabels.Add(t);
            }
            for (int i = 0; i < sensorLabels.Count; i++)
            {
                var t = sensorLabels[i];
                t.gameObject.SetActive(labels && rays && i < sim.sensors.Count);
                if (i < sim.sensors.Count)
                {
                    var sensor = sim.sensors[i];
                    t.text = $"{sensor.distance:F2} м";
                    t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(.5f, .5f);
                    t.rectTransform.anchoredPosition = mapView.Screen(sim.Position + Simulation.Direction(sim.Heading + sensor.angle) * sensor.distance) + new Vector2(20, 12);
                }
            }
            mapView.SetVerticesDirty();
        }

        private void ReloadRules()
        {
            sim.state = RunState.Stopped;
            noticeUntil = Time.unscaledTime + 10;
            try
            {
                sim.ReloadRules();
                notice.text = "Правила загружены: " + RuleConfiguration.DefaultPath;
            }
            catch (InvalidDataException exception)
            {
                notice.text = exception.Message;
            }
        }

        private void ShowConfigurationError(string message)
        {
            var canvas = GetComponent<Canvas>();
            if (canvas == null)
            {
                canvas = gameObject.AddComponent<Canvas>();
            }
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var background = Panel("Configuration error", transform, panel);
            Place(background, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var text = Text(background, "Ошибка файла правил\n\n" + message
                + "\n\nИсправьте JSON и перезапустите сцену.", 24);
            text.alignment = TextAlignmentOptions.Center;
            Place(text.rectTransform, Vector2.zero, Vector2.one, new Vector2(40, 40), new Vector2(-40, -40));
        }

        void Save()
        {
            noticeUntil = Time.unscaledTime + 5;
            try
            {
                File.WriteAllText(System.IO.Path.Combine(Application.persistentDataPath, "navigation-map.json"), JsonUtility.ToJson(sim.map, true));
                notice.text = "Карта сохранена: " + Application.persistentDataPath;
            }
            catch (Exception e)
            {
                notice.text = e.Message;
            }
        }

        void Load()
        {
            noticeUntil = Time.unscaledTime + 5;
            try
            {
                var data = JsonUtility.FromJson<MapData>(File.ReadAllText(System.IO.Path.Combine(Application.persistentDataPath, "navigation-map.json")));
                if (data == null || data.obstacles == null)
                    throw new Exception("Некорректная карта");
                sim.map = data;
                sim.Reset();
                notice.text = "Карта загружена";
            }
            catch (Exception e)
            {
                notice.text = e.Message;
            }
        }
    }
}

