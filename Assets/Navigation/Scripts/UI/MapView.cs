using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Navigation
{
    public class MapView : MaskableGraphic, IPointerDownHandler, IDragHandler, IScrollHandler
    {
        public SimulatorUI ui;
        public float zoom = 25;
        public Vector2 pan;
        int selected = -1;
        Vector2 last;
        public string tool = "Выбор";
        public Vector2 Screen(Vector2 p) => p * zoom + rectTransform.rect.center + pan;
        public Vector2 World(Vector2 p) => (p - rectTransform.rect.center - pan) / zoom;
        void Quad(VertexHelper vh, Vector2 a, Vector2 b, Color c)
        {
            int n = vh.currentVertCount;
            vh.AddVert(a, c, Vector2.zero);
            vh.AddVert(new Vector2(b.x, a.y), c, Vector2.zero);
            vh.AddVert(b, c, Vector2.zero);
            vh.AddVert(new Vector2(a.x, b.y), c, Vector2.zero);
            vh.AddTriangle(n, n + 1, n + 2);
            vh.AddTriangle(n, n + 2, n + 3);
        }

        void Line(VertexHelper vh, Vector2 a, Vector2 b, Color c, float width = 1)
        {
            var d = (b - a).normalized;
            var p = new Vector2(-d.y, d.x) * width / 2;
            int n = vh.currentVertCount;
            vh.AddVert(a - p, c, Vector2.zero);
            vh.AddVert(a + p, c, Vector2.zero);
            vh.AddVert(b + p, c, Vector2.zero);
            vh.AddVert(b - p, c, Vector2.zero);
            vh.AddTriangle(n, n + 1, n + 2);
            vh.AddTriangle(n, n + 2, n + 3);
        }

        void Box(VertexHelper vh, Vector2 p, Vector2 size, Color c)
        {
            Quad(vh, Screen(p - size / 2), Screen(p + size / 2), c);
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (ui == null)
                return;
            if (ui.sim == null)
                ui.sim = new Simulation();
            var s = ui.sim;
            if (ui.grid)
                for (int i = -18; i <= 18; i++)
                {
                    Line(vh, Screen(new Vector2(i, -12)), Screen(new Vector2(i, 12)), new Color(.14f, .20f, .28f));
                }
            if (ui.grid)
                for (int i = -12; i <= 12; i++)
                    Line(vh, Screen(new Vector2(-18, i)), Screen(new Vector2(18, i)), new Color(.14f, .20f, .28f));
            Line(vh, Screen(new Vector2(-18, -12)), Screen(new Vector2(18, -12)), Color.gray);
            Line(vh, Screen(new Vector2(-18, 12)), Screen(new Vector2(18, 12)), Color.gray);
            Line(vh, Screen(new Vector2(-18, -12)), Screen(new Vector2(-18, 12)), Color.gray);
            Line(vh, Screen(new Vector2(18, -12)), Screen(new Vector2(18, 12)), Color.gray);
            for (int i = 0; i < s.map.obstacles.Count; i++)
            {
                var r = s.map.obstacles[i];
                Box(vh, r.center, r.size, i == selected ? new Color(.22f, .74f, .97f) : new Color(.32f, .39f, .49f));
            }
            if (ui.path)
                for (int i = 1; i < s.trail.Count; i++)
                    Line(vh, Screen(s.trail[i - 1]), Screen(s.trail[i]), new Color(.22f, .74f, .97f), 2);
            Box(vh, s.map.start, Vector2.one * .45f, Color.gray);
            Box(vh, s.map.goal, Vector2.one * .7f, new Color(.13f, .77f, .37f));
            if (ui.rays)
                foreach (var sensor in s.sensors)
                    Line(vh, Screen(s.Position), Screen(s.Position + Simulation.Direction(s.Heading + sensor.angle) * sensor.distance), Color.Lerp(Color.red, Color.green, sensor.distance / Simulation.SensorRange), 1.5f);
            if (ui.goalDirection)
                Line(vh, Screen(s.Position), Screen(s.map.goal), new Color(.22f, .74f, .97f, .5f), 2);
            var dir = Simulation.Direction(s.Heading);
            var perp = new Vector2(-dir.y, dir.x);
            var center = Screen(s.Position);
            int n = vh.currentVertCount;
            foreach (var p in new[] { s.Position + dir * .6f + perp * .3f, s.Position + dir * .6f - perp * .3f, s.Position - dir * .6f - perp * .3f, s.Position - dir * .6f + perp * .3f })
                vh.AddVert(Screen(p), new Color(.22f, .74f, .97f), Vector2.zero);
            vh.AddTriangle(n, n + 1, n + 2);
            vh.AddTriangle(n, n + 2, n + 3);
            Line(vh, center, Screen(s.Position + dir * .95f), Color.white, 3);
            for (int side = -1; side <= 1; side += 2)
                for (int axle = -1; axle <= 1; axle += 2)
                {
                    var wheel = s.Position + dir * (axle * .35f) + perp * (side * .34f);
                    Line(vh, Screen(wheel - dir * .16f), Screen(wheel + dir * .16f), new Color(.04f, .07f, .1f), 5);
                }
            Line(vh, Screen(s.Position + dir * .2f - perp * .23f), Screen(s.Position + dir * .2f + perp * .23f), new Color(.07f, .18f, .28f), 7);
        }

        Vector2 Local(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, e.position, e.pressEventCamera, out var p);
            return p;
        }

        public void OnPointerDown(PointerEventData e)
        {
            last = Local(e);
            if (!ui.editing || e.button != PointerEventData.InputButton.Left)
                return;
            var p = World(last);
            var s = ui.sim;
            selected = s.map.obstacles.FindLastIndex(r => r.Contains(p));
            if (tool == "Препятствие")
            {
                s.map.obstacles.Add(new Rect(p - Vector2.one, Vector2.one * 2));
                selected = s.map.obstacles.Count - 1;
            }
            if (tool == "Старт")
                s.map.start = p;
            if (tool == "Цель")
                s.map.goal = p;
            if (tool == "Направление")
                s.map.heading = Mathf.Atan2(p.y - s.map.start.y, p.x - s.map.start.x) * Mathf.Rad2Deg;
            if (tool == "Удалить" && selected >= 0)
            {
                s.map.obstacles.RemoveAt(selected);
                selected = -1;
            }
            s.Reset();
        }

        public void OnDrag(PointerEventData e)
        {
            var p = Local(e);
            var delta = (p - last) / zoom;
            if (ui.editing && e.button == PointerEventData.InputButton.Left)
            {
                if (selected >= 0)
                {
                    var r = ui.sim.map.obstacles[selected];
                    if (tool == "Размер")
                        r.size = new Vector2(Mathf.Max(.3f, r.width + delta.x), Mathf.Max(.3f, r.height + delta.y));
                    else
                        r.position += delta;
                    ui.sim.map.obstacles[selected] = r;
                }
                else if (tool == "Старт")
                    ui.sim.map.start = World(p);
                else if (tool == "Цель")
                    ui.sim.map.goal = World(p);
                ui.sim.Reset();
            }
            else
                pan += p - last;
            last = p;
            SetVerticesDirty();
        }

        public void OnScroll(PointerEventData e)
        {
            var p = Local(e);
            var w = World(p);
            zoom = Mathf.Clamp(zoom * Mathf.Pow(1.12f, e.scrollDelta.y), 12, 100);
            pan = p - rectTransform.rect.center - w * zoom;
            SetVerticesDirty();
        }
    }
}

