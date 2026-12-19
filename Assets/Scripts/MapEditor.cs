using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Navigation
{
    public sealed class MapEditor : MonoBehaviour
    {
        [SerializeField] private Camera fieldCamera;
        [SerializeField] private BoxCollider2D wallTemplate;
        [SerializeField] private BoxCollider2D car;
        [SerializeField] private CircleCollider2D goal;
        [SerializeField] private TMP_Text selectionLabel;
        [SerializeField] private TMP_Text widthLabel;
        [SerializeField] private TMP_Text heightLabel;
        [SerializeField] private TMP_Text angleLabel;
        [SerializeField] private TMP_Text status;

        private static readonly Vector2 Limits = new Vector2(8.95f, 4.95f);
        private readonly List<BoxCollider2D> walls = new List<BoxCollider2D>();
        private Collider2D selected;
        private Vector2 size = new Vector2(1f, 2f);
        private float angle;
        private Vector2 anchor;
        private Vector2 offset;
        private bool drawing;
        private bool dragging;

        private bool IsWall => selected && selected != car && selected != goal;

        private void Start()
        {
            Refresh();
        }

        private void LateUpdate()
        {
            fieldCamera.orthographicSize = Mathf.Max(6.1f, 9.4f / fieldCamera.aspect);

            if (selected == car)
                angleLabel.SetText("{0}°", Mathf.DeltaAngle(0f, car.transform.eulerAngles.z));

            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.deleteKey.wasPressedThisFrame)
                DeleteSelected();
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                Select(null);

            var mouse = Mouse.current;
            if (mouse == null)
                return;

            Vector2 screen = mouse.position.ReadValue();
            Vector2 point = fieldCamera.ScreenToWorldPoint(screen);
            if (mouse.leftButton.wasPressedThisFrame && fieldCamera.pixelRect.Contains(screen)
                && Mathf.Abs(point.x) < Limits.x && Mathf.Abs(point.y) < Limits.y
                && !EventSystem.current.IsPointerOverGameObject())
                BeginDrag(point);

            if (!dragging)
                return;

            if (mouse.leftButton.isPressed || mouse.leftButton.wasReleasedThisFrame)
                Drag(Vector2.Max(-Limits, Vector2.Min(Limits, point)), mouse.leftButton.wasReleasedThisFrame);
            dragging = mouse.leftButton.isPressed;
        }

        private void BeginDrag(Vector2 point)
        {
            Physics2D.SyncTransforms();
            Collider2D hit = null;
            if (car.OverlapPoint(point))
                hit = car;
            else if (goal.OverlapPoint(point))
                hit = goal;
            else
                hit = walls.FindLast(wall => wall.OverlapPoint(point));

            anchor = point;
            drawing = hit == null;
            Select(hit);
            if (hit)
                offset = (Vector2)hit.transform.position - point;
            dragging = true;
        }

        private void Drag(Vector2 point, bool released)
        {
            if (!drawing)
            {
                if (selected == car)
                    car.GetComponent<CarMovement>().StopMoving();

                TryChange(point + offset, selected.transform.localScale, selected.transform.eulerAngles.z);
                return;
            }

            Vector2 delta = point - anchor;
            bool click = delta.magnitude < 0.1f;
            if (click && (!released || selected))
                return;

            Vector2 center = click ? anchor : (point + anchor) * 0.5f;
            Vector2 dimensions = click ? size : new Vector2(Mathf.Max(0.1f, Mathf.Abs(delta.x)),
                Mathf.Max(0.1f, Mathf.Abs(delta.y)));
            if (selected)
            {
                TryChange(center, dimensions, 0f);
                return;
            }

            var wall = CreateWall(center, dimensions, click ? angle : 0f);
            if (!Fits(wall))
            {
                Remove(wall);
                status.text = "Здесь недостаточно места для стены.";
                return;
            }
            Select(wall);
        }

        private BoxCollider2D CreateWall(Vector2 center, Vector2 dimensions, float rotation)
        {
            var wall = Instantiate(wallTemplate, wallTemplate.transform.parent);
            wall.name = "Wall";
            wall.transform.SetPositionAndRotation(center, Quaternion.Euler(0, 0, rotation));
            wall.transform.localScale = new Vector3(dimensions.x, dimensions.y, 1);
            wall.gameObject.SetActive(true);
            walls.Add(wall);
            return wall;
        }

        private bool Fits(Collider2D item)
        {
            Physics2D.SyncTransforms();
            Bounds bounds = item.bounds;
            if (Mathf.Abs(bounds.center.x) + bounds.extents.x > Limits.x + 0.001f ||
                Mathf.Abs(bounds.center.y) + bounds.extents.y > Limits.y + 0.001f)
                return false;

            if (item != car && item.Distance(car).isOverlapped)
                return false;
            if (item != goal && item.Distance(goal).isOverlapped)
                return false;
            if (item == car || item == goal)
                return !walls.Exists(wall => item.Distance(wall).isOverlapped);
            return true;
        }

        private void TryChange(Vector2 center, Vector2 dimensions, float rotation)
        {
            Transform item = selected.transform;
            Vector3 oldPosition = item.position;
            Vector3 oldScale = item.localScale;
            Quaternion oldRotation = item.rotation;
            item.SetPositionAndRotation(center, Quaternion.Euler(0, 0, rotation));
            item.localScale = new Vector3(dimensions.x, dimensions.y, 1);
            if (!Fits(selected))
            {
                item.SetPositionAndRotation(oldPosition, oldRotation);
                item.localScale = oldScale;
                Physics2D.SyncTransforms();
                status.text = "Нет места. Проверьте границы, старт и цель.";
                return;
            }

            if (selected == car && (Vector2)oldPosition != center && car.TryGetComponent<TraceTracer>(out var trace))
                trace.Clear();

            Refresh();
        }

        private void Select(Collider2D item)
        {
            dragging = false;
            if (IsWall)
                selected.GetComponent<SpriteRenderer>().color = wallTemplate.GetComponent<SpriteRenderer>().color;
            selected = item;
            if (IsWall)
                selected.GetComponent<SpriteRenderer>().color = new Color32(21, 89, 182, 255);
            Refresh();
        }

        private void Refresh()
        {
            if (IsWall)
            {
                size = selected.transform.localScale;
                angle = selected.transform.eulerAngles.z;
            }

            selectionLabel.text = IsWall ? "Стена" : selected == car ? "Машина" :
                selected == goal ? "Цель" : "Новая стена";
            widthLabel.text = $"{size.x:0.0} м";
            heightLabel.text = $"{size.y:0.0} м";
            float degrees = selected == car ? car.transform.eulerAngles.z : angle;
            angleLabel.text = $"{Mathf.DeltaAngle(0, degrees):0}°";
            status.text = $"Стен: {walls.Count}";
        }

        public void NewWall()
        {
            Select(null);
            size = new Vector2(1, 2);
            angle = 0;
            Refresh();
        }

        public void ChangeWidth(float amount) => Resize(new Vector2(amount, 0));
        public void ChangeHeight(float amount) => Resize(new Vector2(0, amount));

        private void Resize(Vector2 delta)
        {
            if (selected == car || selected == goal)
                Select(null);
            Vector2 next = Vector2.Max(Vector2.one * 0.1f, Vector2.Min(size + delta, Limits * 2));
            if (IsWall)
                TryChange(selected.transform.position, next, angle);
            else
            {
                size = next;
                Refresh();
            }
        }

        public void Rotate(float amount)
        {
            if (selected == goal)
                return;
            if (selected)
                TryChange(selected.transform.position, selected.transform.localScale,
                    selected.transform.eulerAngles.z + amount);
            else
            {
                angle += amount;
                Refresh();
            }
        }

        private void Remove(BoxCollider2D wall)
        {
            walls.Remove(wall);
            wall.gameObject.SetActive(false);
            Destroy(wall.gameObject);
        }

        public void DeleteSelected()
        {
            if (!IsWall)
                return;
            var wall = (BoxCollider2D)selected;
            Select(null);
            Remove(wall);
            Refresh();
        }

        public void ClearWalls()
        {
            Select(null);
            while (walls.Count > 0)
                Remove(walls[walls.Count - 1]);
            NewWall();
        }
    }
}
