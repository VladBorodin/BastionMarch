using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Prototype
{
    /// <summary>
    /// Screen-space selection of existing brigade representatives. No physics
    /// hitboxes, personnel entities, routes or Simulation state are created.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PrototypeBrigadeSelectionInput : MonoBehaviour
    {
        private const float DragThresholdPixels = 6f;
        private const float ClickPaddingPixels = 5f;
        private readonly List<RaycastResult> _uiHits = new();
        private PrototypeMovePlanningController _planning;
        private BastionView _view;
        private bool _gestureActive;
        private Vector2 _pressPoint;
        private Vector2 _currentPoint;

        public void Initialize(PrototypeMovePlanningController planning, BastionView view)
        {
            _planning = planning ?? throw new ArgumentNullException(nameof(planning));
            _view = view ?? throw new ArgumentNullException(nameof(view));
            _gestureActive = false;
        }

        public bool TrySelectAtScreenPoint(UnityEngine.Camera camera, Vector2 point)
        {
            if (_planning == null || !_planning.IsPlanning || camera == null)
                return false;

            // Prefer the nearest actual representative if padded hit areas overlap.
            var hit = SelectableViews()
                .Select(view => (View: view, Bounds: GetScreenRect(camera, view)))
                .Where(item => item.Bounds.HasValue && Expand(item.Bounds.Value, ClickPaddingPixels).Contains(point))
                .OrderBy(item => (item.Bounds.Value.center - point).sqrMagnitude)
                .ThenBy(item => item.View.State.Number)
                .ThenBy(item => item.View.BrigadeId)
                .FirstOrDefault();
            return hit.View != null && _planning.SelectBrigade(hit.View.BrigadeId);
        }

        public bool SelectInScreenRect(UnityEngine.Camera camera, Rect rect)
        {
            if (_planning == null || !_planning.IsPlanning || camera == null)
                return false;

            return _planning.SelectBrigades(SelectableViews()
                .Where(view =>
                {
                    var bounds = GetScreenRect(camera, view);
                    return bounds.HasValue && rect.Overlaps(bounds.Value);
                })
                .OrderBy(view => view.State.Number)
                .ThenBy(view => view.BrigadeId)
                .Select(view => view.BrigadeId));
        }

        private IEnumerable<BrigadeView> SelectableViews() => _view.BrigadeViews.Where(view =>
            view != null && view.isActiveAndEnabled && view.IsBound && view.State.IsDeployed &&
            view.State.CurrentPersonnel > 0 && !view.State.IsDisbanded &&
            _planning.CanSelectBrigade(view.BrigadeId));

        private void Update()
        {
            if (_planning == null || !_planning.IsPlanning || _view == null)
            {
                _gestureActive = false;
                return;
            }

            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                _gestureActive = false;
                _planning.SelectBrigades(Array.Empty<Guid>());
                return;
            }

            var mouse = Mouse.current;
            UnityEngine.Camera camera = UnityEngine.Camera.main;
            if (mouse == null || camera == null)
            {
                _gestureActive = false;
                return;
            }

            Vector2 point = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame)
            {
                _gestureActive = !IsPointerBlocked(camera, point);
                _pressPoint = _currentPoint = point;
            }
            if (!_gestureActive)
                return;

            _currentPoint = ClampToWorld(camera, point);
            if (mouse.leftButton.wasReleasedThisFrame)
            {
                _gestureActive = false;
                if ((_currentPoint - _pressPoint).sqrMagnitude >= DragThresholdPixels * DragThresholdPixels)
                    SelectInScreenRect(camera, MakeRect(_pressPoint, _currentPoint));
                else if (!IsPointerBlocked(camera, point))
                    // Misses retain the selection: existing module clicks can choose a target.
                    TrySelectAtScreenPoint(camera, point);
            }
            else if (!mouse.leftButton.isPressed)
                _gestureActive = false;
        }

        private void OnDisable() => _gestureActive = false;

        private bool IsPointerBlocked(UnityEngine.Camera camera, Vector2 point)
        {
            if (!WorldArea(camera).Contains(point))
                return true;
            if (EventSystem.current == null)
                return false;
            var data = new PointerEventData(EventSystem.current) { position = point };
            _uiHits.Clear();
            EventSystem.current.RaycastAll(data, _uiHits);
            return _uiHits.Any(hit => hit.module is GraphicRaycaster);
        }

        private static Rect WorldArea(UnityEngine.Camera camera)
        {
            Rect area = camera.pixelRect;
            area.width *= 1f - PrototypeMovePlanningController.ReservedRightFraction(camera.pixelWidth);
            return area;
        }

        private static Vector2 ClampToWorld(UnityEngine.Camera camera, Vector2 point)
        {
            Rect area = WorldArea(camera);
            return new Vector2(Mathf.Clamp(point.x, area.xMin, area.xMax),
                Mathf.Clamp(point.y, area.yMin, area.yMax));
        }

        // Testable geometry shared by picking and the visual selection frame.
        public static Rect? GetScreenRect(UnityEngine.Camera camera, BrigadeView view)
        {
            if (camera == null || view == null || !view.IsBound)
                return null;
            var sprite = view.GetComponent<SpriteRenderer>();
            if (sprite == null || !sprite.enabled || !sprite.gameObject.activeInHierarchy)
                return null;

            Bounds bounds = sprite.bounds;
            var minimum = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var maximum = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (var corner in new[] { bounds.min, bounds.max,
                new Vector3(bounds.min.x, bounds.max.y, bounds.center.z),
                new Vector3(bounds.max.x, bounds.min.y, bounds.center.z) })
            {
                Vector3 screen = camera.WorldToScreenPoint(corner);
                if (screen.z <= 0f)
                    return null;
                minimum = Vector2.Min(minimum, screen);
                maximum = Vector2.Max(maximum, screen);
            }
            return Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
        }

        private static Rect Expand(Rect rect, float padding) => Rect.MinMaxRect(
            rect.xMin - padding, rect.yMin - padding, rect.xMax + padding, rect.yMax + padding);

        private static Rect MakeRect(Vector2 first, Vector2 second) => Rect.MinMaxRect(
            Mathf.Min(first.x, second.x), Mathf.Min(first.y, second.y),
            Mathf.Max(first.x, second.x), Mathf.Max(first.y, second.y));

        private static Rect GuiRect(Rect screen) => new Rect(screen.x, Screen.height - screen.yMax,
            screen.width, screen.height);

        private void OnGUI()
        {
            if (_planning == null || !_planning.IsPlanning || _view == null ||
                Event.current.type != EventType.Repaint || UnityEngine.Camera.main == null)
                return;

            UnityEngine.Camera camera = UnityEngine.Camera.main;
            Rect area = GuiRect(WorldArea(camera));
            GUI.BeginGroup(area);
            Color previous = GUI.color;
            try
            {
                foreach (var brigade in SelectableViews())
                {
                    if (!_planning.SelectedBrigadeIds.Contains(brigade.BrigadeId))
                        continue;
                    Rect? bounds = GetScreenRect(camera, brigade);
                    if (bounds.HasValue)
                        DrawOutline(OffsetToGroup(GuiRect(Expand(bounds.Value, 3f)), area),
                            new Color(0.35f, 0.9f, 1f), 1.5f);
                }

                if (_gestureActive && (_currentPoint - _pressPoint).sqrMagnitude >= DragThresholdPixels * DragThresholdPixels)
                {
                    Rect frame = OffsetToGroup(GuiRect(MakeRect(_pressPoint, _currentPoint)), area);
                    GUI.color = new Color(0.35f, 0.9f, 1f, 0.13f);
                    GUI.DrawTexture(frame, Texture2D.whiteTexture);
                    DrawOutline(frame, new Color(0.35f, 0.9f, 1f), 1f);
                }
            }
            finally
            {
                GUI.color = previous;
                GUI.EndGroup();
            }
        }

        private static Rect OffsetToGroup(Rect rectangle, Rect group) =>
            new Rect(rectangle.x - group.x, rectangle.y - group.y, rectangle.width, rectangle.height);

        private static void DrawOutline(Rect rectangle, Color color, float thickness)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(rectangle.xMin, rectangle.yMin, rectangle.width, thickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rectangle.xMin, rectangle.yMax - thickness, rectangle.width, thickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rectangle.xMin, rectangle.yMin, thickness, rectangle.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rectangle.xMax - thickness, rectangle.yMin, thickness, rectangle.height), Texture2D.whiteTexture);
        }
    }
}
