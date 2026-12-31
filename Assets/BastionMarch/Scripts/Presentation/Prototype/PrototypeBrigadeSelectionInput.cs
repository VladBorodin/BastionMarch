using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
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
        private const float DoubleRightClickSeconds = 0.35f;
        private const float ContextMenuWidth = 250f;
        private const float ContextMenuHeight = 100f;
        private readonly List<RaycastResult> _uiHits = new();
        private PrototypeMovePlanningController _planning;
        private BastionView _view;
        private bool _gestureActive;
        private Vector2 _pressPoint;
        private Vector2 _currentPoint;
        private BrigadeTraversalPosition? _contextTarget;
        private Guid? _contextBastionId;
        private Guid[] _contextSelection = Array.Empty<Guid>();
        private int _contextPhase;
        private float _contextOpenedAt;
        private Vector2 _contextAnchor;
        private Guid? _rosterHoverId;
        private Guid? _rosterHoverBastionId;

        // Local display preference only; never a planning/selection permission.
        public bool BrigadeHighlightsEnabled { get; private set; } = true;
        public Guid? RosterHoveredBrigadeId =>
            isActiveAndEnabled && BrigadeHighlightsEnabled && HasCurrentView &&
            _rosterHoverBastionId == _view.State.BastionId && _rosterHoverId.HasValue &&
            TryGetVisibleBrigade(_rosterHoverId.Value, out _) ? _rosterHoverId : null;

        private bool HasCurrentView => _planning != null && _planning.isActiveAndEnabled &&
            _view != null && _view.isActiveAndEnabled && _view.IsBound &&
            _planning.OwnsCurrentPresentation(_view.State);

        public BrigadeTraversalPosition? ContextTargetPosition => _contextTarget;
        public Guid? ContextTargetId => _contextTarget?.ModuleId;
        public GridPosition? ContextTargetCompartment => _contextTarget?.EmptyCompartment;

        public void Initialize(PrototypeMovePlanningController planning, BastionView view)
        {
            _planning = planning ?? throw new ArgumentNullException(nameof(planning));
            _view = view ?? throw new ArgumentNullException(nameof(view));
            _gestureActive = false;
            CloseContextMenu();
            ClearRosterHover();
        }

        public void SetBrigadeHighlightsEnabled(bool enabled)
        {
            BrigadeHighlightsEnabled = enabled;
            if (!enabled)
                ClearRosterHover();
        }

        /// <summary>
        /// Preview a visible roster row. This is intentionally independent of
        /// selection, route previews, phase permissions, and command submission.
        /// Null (including a pointer leaving the visible list) clears the hint.
        /// </summary>
        public bool TrySetRosterHover(Guid? brigadeId)
        {
            ClearRosterHover();
            if (!brigadeId.HasValue)
                return true;
            if (!isActiveAndEnabled || !BrigadeHighlightsEnabled ||
                !HasCurrentView || !TryGetVisibleBrigade(brigadeId.Value, out _))
                return false;
            _rosterHoverId = brigadeId;
            _rosterHoverBastionId = _view.State.BastionId;
            return true;
        }

        private void ClearRosterHover()
        {
            _rosterHoverId = null;
            _rosterHoverBastionId = null;
        }

        private bool TryGetVisibleBrigade(Guid brigadeId, out BrigadeView brigade)
        {
            brigade = null;
            if (_view == null || !_view.IsBound ||
                !_view.State.TryGetBrigade(brigadeId, out var state) || !state.HasVisibleRepresentative ||
                !_view.TryGetBrigadeView(brigadeId, out brigade) || brigade == null ||
                !brigade.isActiveAndEnabled || !brigade.IsBound || !ReferenceEquals(brigade.State, state))
                return false;
            var renderer = brigade.GetComponent<SpriteRenderer>();
            return renderer != null && renderer.enabled;
        }

        public readonly struct BrigadeHighlight
        {
            public Guid BrigadeId { get; }
            public Rect ScreenBounds { get; }
            public bool IsSelected { get; }
            public bool IsHovered { get; }

            internal BrigadeHighlight(Guid brigadeId, Rect screenBounds, bool selected, bool hovered)
            {
                BrigadeId = brigadeId;
                ScreenBounds = screenBounds;
                IsSelected = selected;
                IsHovered = hovered;
            }
        }

        /// <summary>One deduplicated annotation per actual on-screen sprite.
        /// The roster may still be inspected during resolution; issuing orders
        /// and persistent selection marks remain planning-only.</summary>
        public IReadOnlyList<BrigadeHighlight> CaptureBrigadeHighlights(UnityEngine.Camera camera)
        {
            if (camera == null || !isActiveAndEnabled || !BrigadeHighlightsEnabled || !HasCurrentView)
                return Array.Empty<BrigadeHighlight>();
            Guid? hovered = RosterHoveredBrigadeId;
            var world = WorldArea(camera);
            var results = new List<BrigadeHighlight>();
            foreach (var state in _view.State.Brigades)
            {
                bool selected = _planning.IsPlanning &&
                    _planning.SelectedBrigadeIds.Contains(state.BrigadeId) &&
                    _planning.CanSelectBrigade(state.BrigadeId);
                bool isHovered = hovered == state.BrigadeId;
                if ((!selected && !isHovered) || !TryGetVisibleBrigade(state.BrigadeId, out var brigade))
                    continue;
                Rect? bounds = GetScreenRect(camera, brigade);
                if (!bounds.HasValue || !world.Overlaps(bounds.Value))
                    continue;
                results.Add(new BrigadeHighlight(state.BrigadeId, bounds.Value, selected, isHovered));
            }
            return results.AsReadOnly();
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

        // A right click resolves a real hull cell or module footprint, not
        // a grid rectangle outside the hull, a collider or an attachment.
        public bool TryHandleRightClick(UnityEngine.Camera camera, Vector2 point, float unscaledTime)
        {
            if (_planning == null || !_planning.IsPlanning || camera == null ||
                !WorldArea(camera).Contains(point))
            {
                CloseContextMenu();
                return false;
            }

            if (!TryPickMoveTarget(camera, point, out var target))
            {
                CloseContextMenu();
                return false;
            }

            float elapsed = unscaledTime - _contextOpenedAt;
            if (Nullable.Equals(_contextTarget, (BrigadeTraversalPosition?)target) && ContextSelectionIsCurrent() &&
                _contextSelection.Length > 0 && elapsed >= 0f && elapsed <= DoubleRightClickSeconds)
                return TryPlanContextMove();

            // Single click only opens the menu and previews a destination.
            if (!_planning.SelectMoveTarget(target))
            {
                CloseContextMenu();
                return false;
            }

            _contextTarget = target;
            _contextBastionId = _view.State.BastionId;
            _contextSelection = _planning.SelectedBrigadeIds.ToArray();
            _contextPhase = _planning.SelectedActionPhase;
            _contextOpenedAt = unscaledTime;
            _contextAnchor = point;
            return true;
        }

        public bool TryPlanContextMove()
        {
            if (!ContextSelectionIsCurrent() || _contextSelection.Length == 0 ||
                !_planning.SelectMoveTarget(_contextTarget.Value))
            {
                CloseContextMenu();
                return false;
            }

            // Consume the click pair before submitting. A third click starts
            // another menu, never silently repeats the previous move order.
            CloseContextMenu();
            _planning.TryPlanSelectedMoves();
            return true;
        }

        private bool ContextSelectionIsCurrent() =>
            _contextTarget.HasValue && _planning != null && _planning.IsPlanning &&
            _view != null && _view.IsBound && _view.State.BastionId == _contextBastionId &&
            Nullable.Equals(_contextTarget, _planning.CommandTargetPosition) &&
            _contextPhase == _planning.SelectedActionPhase &&
            _contextSelection.SequenceEqual(_planning.SelectedBrigadeIds);

        public void CloseContextMenu()
        {
            _contextTarget = null;
            _contextBastionId = null;
            _contextSelection = Array.Empty<Guid>();
        }

        private bool TryPickMoveTarget(UnityEngine.Camera camera, Vector2 point,
            out BrigadeTraversalPosition target)
        {
            target = default;
            if (_view == null || !_view.IsBound)
                return false;
            var layout = _view.GetComponent<BastionGridLayout>();
            if (layout == null)
                return false;
            var ray = camera.ScreenPointToRay(point);
            var plane = new Plane(layout.transform.forward, layout.transform.position);
            if (!plane.Raycast(ray, out float distance))
                return false;

            Vector3 local = layout.transform.InverseTransformPoint(ray.GetPoint(distance));
            float x = (local.x - layout.LocalOrigin.x) / layout.CellWidth;
            float deck = (local.y - layout.LocalOrigin.y) / layout.DeckHeight;
            var state = _view.State;
            if (!(x >= 0f && x < state.Width && deck >= 0f && deck < state.DeckCount))
                return false;

            if (state.HasCompartmentSnapshot)
            {
                var cell = new GridPosition(Mathf.FloorToInt(x), Mathf.FloorToInt(deck));
                if (!state.TryGetCompartment(cell, out var compartment))
                    return false;
                if (compartment.IsEmpty)
                {
                    target = BrigadeTraversalPosition.InEmptyCompartment(cell);
                    return true;
                }
                if (!_view.TryGetModuleView(compartment.ModuleId.Value, out var occupied) ||
                    !occupied.isActiveAndEnabled || !occupied.IsBound)
                    return false;
                target = BrigadeTraversalPosition.InModule(occupied.ModuleId);
                return true;
            }

            // Older module-only snapshots can still pick existing modules;
            // their missing compartment projection cannot imply empty cells.
            var module = _view.ModuleViews.FirstOrDefault(item => item != null &&
                item.isActiveAndEnabled && item.IsBound &&
                x >= item.State.Position.X && x < item.State.Position.X + item.State.Size.Width &&
                deck >= item.State.Position.Deck && deck < item.State.Position.Deck + item.State.Size.Height);
            if (module == null)
                return false;
            target = BrigadeTraversalPosition.InModule(module.ModuleId);
            return true;
        }

        private void Update()
        {
            if (GameInput.Blocked || _planning == null || !_planning.IsPlanning || _view == null)
            {
                _gestureActive = false;
                CloseContextMenu();
                return;
            }

            if (_contextTarget.HasValue && !ContextSelectionIsCurrent())
                CloseContextMenu();

            if (GameInput.Pressed(GameCommand.Cancel))
            {
                _gestureActive = false;
                if (_contextTarget.HasValue)
                    CloseContextMenu();
                else
                    _planning.SelectBrigades(Array.Empty<Guid>());
                return;
            }

            var mouse = Mouse.current;
            UnityEngine.Camera camera = UnityEngine.Camera.main;
            if (mouse == null || camera == null)
            {
                _gestureActive = false;
                CloseContextMenu();
                return;
            }

            Vector2 point = mouse.position.ReadValue();
            if (GameInput.Pressed(GameCommand.Context))
            {
                _gestureActive = false;
                if (IsPointerBlocked(camera, point))
                    CloseContextMenu();
                else
                    TryHandleRightClick(camera, point, Time.unscaledTime);
                return;
            }

            if (GameInput.Pressed(GameCommand.Select))
            {
                if (_contextTarget.HasValue)
                {
                    if (ContextMenuRect(camera).Contains(new Vector2(point.x, Screen.height - point.y)))
                    {
                        _gestureActive = false;
                        return;
                    }
                    CloseContextMenu();
                }
                _gestureActive = !IsPointerBlocked(camera, point);
                _pressPoint = _currentPoint = point;
            }
            if (!_gestureActive)
                return;

            _currentPoint = ClampToWorld(camera, point);
            if (GameInput.Released(GameCommand.Select))
            {
                _gestureActive = false;
                if ((_currentPoint - _pressPoint).sqrMagnitude >= DragThresholdPixels * DragThresholdPixels)
                    SelectInScreenRect(camera, MakeRect(_pressPoint, _currentPoint));
                else if (!IsPointerBlocked(camera, point))
                {
                    // UGUI already forwards a primary click to ModuleView. Route a
                    // remapped selection through the same inspection event only.
                    if (GameInput.Token(GameCommand.Select) != "MouseLeft" &&
                        TryPickMoveTarget(camera, point, out var hit) && hit.ModuleId is Guid id &&
                        _view.TryGetModuleView(id, out var module))
                        module.InspectFromPointer();
                    TrySelectAtScreenPoint(camera, point);
                }
            }
            else if (!GameInput.Held(GameCommand.Select))
                _gestureActive = false;
        }

        private void OnDisable()
        {
            _gestureActive = false;
            CloseContextMenu();
            ClearRosterHover();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
                ClearRosterHover();
        }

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
            if (GameInput.Blocked || !HasCurrentView || UnityEngine.Camera.main == null)
                return;

            UnityEngine.Camera camera = UnityEngine.Camera.main;
            if (Event.current.type == EventType.Repaint)
                DrawSelection(camera);
            if (_planning.IsPlanning && ContextSelectionIsCurrent() && BastionTexts.IsReady)
                DrawContextMenu(camera);
        }

        private void DrawSelection(UnityEngine.Camera camera)
        {
            Rect area = GuiRect(WorldArea(camera));
            GUI.BeginGroup(area);
            Color previous = GUI.color;
            try
            {
                if (_planning.IsPlanning &&
                    _planning.CommandTargetPosition?.EmptyCompartment is GridPosition cell &&
                    TryGetCompartmentScreenRect(camera, cell, out var targetBounds))
                    DrawOutline(OffsetToGroup(GuiRect(targetBounds), area),
                        new Color(1f, 0.82f, 0.18f), 1.5f);

                foreach (var highlight in CaptureBrigadeHighlights(camera))
                {
                    // Neutral, short brackets, never a body tint or filled
                    // status overlay. A hovered selection is drawn only once.
                    Rect rect = OffsetToGroup(GuiRect(Expand(highlight.ScreenBounds,
                        highlight.IsHovered ? 5f : 3f)), area);
                    DrawCornerBrackets(rect, highlight.IsHovered
                        ? new Color(0.98f, 0.98f, 0.94f, 1f)
                        : new Color(0.76f, 0.80f, 0.82f, 0.86f),
                        highlight.IsHovered ? 2f : 1.25f);
                }

                // The transient marquee is a direct input gesture, not a
                // persistent brigade highlight; keep its feedback independent.
                if (_planning.IsPlanning && _gestureActive &&
                    (_currentPoint - _pressPoint).sqrMagnitude >= DragThresholdPixels * DragThresholdPixels)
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

        private bool TryGetCompartmentScreenRect(UnityEngine.Camera camera, GridPosition cell, out Rect bounds)
        {
            bounds = default;
            var layout = _view.GetComponent<BastionGridLayout>();
            if (layout == null)
                return false;
            var origin = layout.GetCellBottomLeftLocal(cell);
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (var offset in new[] { Vector3.zero, new Vector3(layout.CellWidth, 0f, 0f),
                new Vector3(0f, layout.DeckHeight, 0f), new Vector3(layout.CellWidth, layout.DeckHeight, 0f) })
            {
                Vector3 screen = camera.WorldToScreenPoint(layout.transform.TransformPoint(origin + offset));
                if (screen.z <= 0f)
                    return false;
                min = Vector2.Min(min, screen);
                max = Vector2.Max(max, screen);
            }
            bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return true;
        }

        private Rect ContextMenuRect(UnityEngine.Camera camera)
        {
            var area = GuiRect(WorldArea(camera));
            float width = Mathf.Min(ContextMenuWidth, area.width);
            float height = Mathf.Min(ContextMenuHeight, area.height);
            return new Rect(
                Mathf.Clamp(_contextAnchor.x + 8f, area.xMin, area.xMax - width),
                Mathf.Clamp(Screen.height - _contextAnchor.y + 8f, area.yMin, area.yMax - height),
                width, height);
        }

        private void DrawContextMenu(UnityEngine.Camera camera)
        {
            Rect rect = ContextMenuRect(camera);
            GUI.Box(rect, GUIContent.none);
            var header = new GUIStyle(GUI.skin.label) { wordWrap = true };
            GUI.Label(new Rect(rect.x + 6f, rect.y + 4f, rect.width - 12f, 35f),
                _planning.CommandTargetLabel, header);
            GUI.Label(new Rect(rect.x + 6f, rect.y + 39f, rect.width - 12f, 22f),
                _contextSelection.Length == 0
                    ? BastionTexts.Ui(UiTextKeys.SelectBrigade)
                    : BastionTexts.Ui(UiTextKeys.ActionPhaseLabel) + " " + _contextPhase);

            bool enabled = GUI.enabled;
            bool planMove;
            try
            {
                GUI.enabled = enabled && _contextSelection.Length > 0;
                planMove = GUI.Button(new Rect(rect.x + 6f, rect.y + 65f, rect.width - 12f, 29f),
                    BastionTexts.Ui(UiTextKeys.PlanMove));
            }
            finally
            {
                GUI.enabled = enabled;
            }
            if (planMove)
                TryPlanContextMove();
        }

        private static Rect OffsetToGroup(Rect rectangle, Rect group) =>
            new Rect(rectangle.x - group.x, rectangle.y - group.y, rectangle.width, rectangle.height);

        private static void DrawCornerBrackets(Rect rectangle, Color color, float thickness)
        {
            GUI.color = color;
            float w = Mathf.Min(rectangle.width * 0.30f, 9f);
            float h = Mathf.Min(rectangle.height * 0.25f, 9f);
            foreach (float x in new[] { rectangle.xMin, rectangle.xMax - w })
            {
                GUI.DrawTexture(new Rect(x, rectangle.yMin, w, thickness), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(x, rectangle.yMax - thickness, w, thickness), Texture2D.whiteTexture);
            }
            foreach (float x in new[] { rectangle.xMin, rectangle.xMax - thickness })
            {
                GUI.DrawTexture(new Rect(x, rectangle.yMin, thickness, h), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(x, rectangle.yMax - h, thickness, h), Texture2D.whiteTexture);
            }
        }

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
