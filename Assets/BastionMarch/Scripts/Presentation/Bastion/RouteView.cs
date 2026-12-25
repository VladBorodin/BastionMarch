using System;
using System.Collections.Generic;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Техническое визуальное представление
    /// рассчитанного маршрута между модулями.
    ///
    /// Не выполняет поиск пути и не хранит
    /// объекты Simulation.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(LineRenderer))]
    public sealed class RouteView : MonoBehaviour
    {
        private const float MinimumLineWidth = 0.01f;

        [Header("References")]

        [SerializeField]
        private BastionGridLayout _layout;

        [SerializeField]
        private LineRenderer _lineRenderer;

        [Header("Prototype appearance")]

        [SerializeField]
        [Min(MinimumLineWidth)]
        private float _lineWidth = 0.12f;

        [SerializeField]
        private Color _routeColor =
            new Color(
                1f,
                0.82f,
                0.18f,
                1f);

        [SerializeField]
        private int _sortingOrder = 25;

        private BastionPresentationState
            _bastionState;

        private RoutePresentationState
            _routeState;

        public BastionPresentationState BastionState =>
            _bastionState;

        public RoutePresentationState State =>
            _routeState;

        public bool HasAddressedRoute { get; private set; }

        public bool HasRoute =>
            _routeState != null || HasAddressedRoute;

        public bool IsSuccessfulRoute =>
            HasAddressedRoute || (_routeState != null && _routeState.IsSuccess);

        public int RenderedPointCount =>
            _lineRenderer != null
                ? _lineRenderer.positionCount
                : 0;

        private void Reset()
        {
            ResolveReferences();

            _lineWidth = 0.12f;
            _sortingOrder = 25;

            ConfigureRenderer();
            Clear();
        }

        private void Awake()
        {
            ResolveReferences();
            ConfigureRenderer();

            if (_routeState == null)
            {
                ClearRenderer();
            }
        }

        /// <summary>
        /// Показывает результат поиска маршрута.
        ///
        /// Для неуспешного результата линия очищается.
        /// Причины блокировки будут отображаться
        /// отдельным Presentation-механизмом.
        /// </summary>
        public void Show(
            BastionPresentationState bastionState,
            RoutePresentationState routeState)
        {
            if (bastionState == null)
            {
                throw new ArgumentNullException(
                    nameof(bastionState));
            }

            if (routeState == null)
            {
                throw new ArgumentNullException(
                    nameof(routeState));
            }

            ResolveReferences();
            ConfigureRenderer();

            HasAddressedRoute = false;
            _bastionState = bastionState;
            _routeState = routeState;

            if (!routeState.IsSuccess)
            {
                ClearRenderer();
                return;
            }

            Vector3[] points =
                BuildSuccessfulRoutePoints(
                    bastionState,
                    routeState);

            _lineRenderer.positionCount =
                points.Length;

            _lineRenderer.SetPositions(
                points);

            // Маршрут в тот же отсек корректен,
            // но линии из одной точки визуально нет.
            _lineRenderer.enabled =
                points.Length >= 2;
        }

        /// <summary>
        /// Draw an immutable addressed candidate as a technical center/rail
        /// polyline. The renderer retains no live Simulation object.
        /// </summary>
        public bool ShowAddressed(BastionPresentationState bastionState, BrigadeTraversalRoute route)
        {
            if (bastionState == null)
                throw new ArgumentNullException(nameof(bastionState));
            if (route == null)
                throw new ArgumentNullException(nameof(route));

            Clear();
            ConfigureRenderer();
            if (route.PhaseCount == 0)
                return false;

            var points = new List<Vector3>();
            void Add(Vector3 local)
            {
                var point = transform.InverseTransformPoint(_layout.transform.TransformPoint(local));
                if (points.Count == 0 || (points[points.Count - 1] - point).sqrMagnitude > 0.000001f)
                    points.Add(point);
            }

            bool AddPosition(BrigadeTraversalPosition position)
            {
                if (position.ModuleId.HasValue)
                {
                    if (!bastionState.TryGetModule(position.ModuleId.Value, out var module))
                        return false;
                    Add(_layout.GetModuleCenterLocal(module.Position, module.Size));
                    return true;
                }
                if (position.EmptyCompartment.HasValue)
                {
                    var cell = position.EmptyCompartment.Value;
                    if (!bastionState.TryGetCompartment(cell, out var compartment) || !compartment.IsEmpty)
                        return false;
                    Add(_layout.GetCellCenterLocal(cell));
                    return true;
                }
                if (!position.LadderLanding.HasValue)
                    return false;
                var landing = position.LadderLanding.Value;
                if (!bastionState.TryGetModule(landing.ShaftModuleId, out var shaft) ||
                    shaft.Type != ModuleType.CargoShaft || landing.Deck < shaft.Position.Deck ||
                    landing.Deck >= shaft.Position.Deck + shaft.Size.Height)
                    return false;
                AddRail(new GridPosition(shaft.Position.X, landing.Deck), landing.Side);
                return true;
            }

            void AddRail(GridPosition cell, CargoShaftSide side)
            {
                var local = _layout.GetCellCenterLocal(cell);
                local.x = BrigadeFloorPath.GetCargoLadderX(_layout, cell, side);
                Add(local);
            }

            if (!AddPosition(route.Source))
                return false;
            foreach (var step in route.Steps)
            {
                if (step.CompartmentStep != null)
                {
                    foreach (var cell in step.CompartmentStep.PathCells)
                    {
                        if (!bastionState.TryGetCompartment(cell, out _))
                            return false;
                        Add(_layout.GetCellCenterLocal(cell));
                    }
                }
                else if (step.LadderStep != null)
                {
                    AddRail(step.LadderStep.Entry.ShaftCell, step.LadderStep.Entry.Address.Side);
                    AddRail(step.LadderStep.Exit.ShaftCell, step.LadderStep.Exit.Address.Side);
                }
                else if (step.ModuleStep.LadderSection != null)
                {
                    var section = step.ModuleStep.LadderSection;
                    bool ascending = step.ModuleStep.FromModuleId == section.Lower.AdjacentModuleId;
                    AddRail(ascending ? section.Lower.ShaftCell : section.Upper.ShaftCell, section.Side);
                    AddRail(ascending ? section.Upper.ShaftCell : section.Lower.ShaftCell, section.Side);
                }
                else if (step.ModuleStep.CorridorSection != null)
                    Add(_layout.GetCellCenterLocal(step.ModuleStep.CorridorSection.ShaftCell));
                else
                    Add(_layout.GetBoundaryCenterLocal(step.ModuleStep.Boundary));

                if (!AddPosition(step.To))
                    return false;
            }

            _bastionState = bastionState;
            HasAddressedRoute = true;
            _lineRenderer.positionCount = points.Count;
            _lineRenderer.SetPositions(points.ToArray());
            _lineRenderer.enabled = points.Count >= 2;
            return true;
        }

        public void Clear()
        {
            _bastionState = null;
            _routeState = null;
            HasAddressedRoute = false;

            ResolveReferences();
            ClearRenderer();
        }

        public Vector3 GetRenderedPoint(
            int index)
        {
            ResolveReferences();

            if (index < 0 ||
                index >=
                    _lineRenderer.positionCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(index));
            }

            return _lineRenderer.GetPosition(
                index);
        }

        private Vector3[] BuildSuccessfulRoutePoints(
            BastionPresentationState bastionState,
            RoutePresentationState routeState)
        {
            if (!bastionState.TryGetModule(
                    routeState.SourceModuleId,
                    out ModulePresentationState
                        sourceModule))
            {
                throw new InvalidOperationException(
                    "Route source module is missing " +
                    "from BastionPresentationState.");
            }

            var points =
                new List<Vector3>(
                    routeState.StepCount * 2 + 1);

            points.Add(
                GetModuleCenterInRouteSpace(
                    sourceModule));

            Guid currentModuleId =
                routeState.SourceModuleId;

            foreach (
                RouteStepPresentationState step
                in routeState.Steps)
            {
                if (step.FromModuleId !=
                    currentModuleId)
                {
                    throw new InvalidOperationException(
                        "Route presentation steps " +
                        "are not continuous.");
                }

                if (!bastionState.TryGetModule(
                        step.ToModuleId,
                        out ModulePresentationState
                            destinationModule))
                {
                    throw new InvalidOperationException(
                        "Route destination module " +
                        "is missing from " +
                        "BastionPresentationState.");
                }

                if (step.LadderSection != null)
                {
                    var section = step.LadderSection;
                    bool ascending = step.FromModuleId == section.Lower.AdjacentModuleId;
                    var first = ascending ? section.Lower.ShaftCell : section.Upper.ShaftCell;
                    var second = ascending ? section.Upper.ShaftCell : section.Lower.ShaftCell;
                    float x = BrigadeFloorPath.GetCargoLadderX(_layout, section);
                    foreach (var cell in new[] { first, second })
                    {
                        Vector3 local = _layout.GetCellCenterLocal(cell);
                        local.x = x;
                        points.Add(transform.InverseTransformPoint(_layout.transform.TransformPoint(local)));
                    }
                }
                else
                {
                    Vector3 boundaryWorld = step.CorridorSection != null
                        ? _layout.GetCellCenterWorld(step.CorridorSection.ShaftCell)
                        : _layout.GetBoundaryCenterWorld(step.Boundary);

                    points.Add(transform.InverseTransformPoint(boundaryWorld));
                }

                points.Add(
                    GetModuleCenterInRouteSpace(
                        destinationModule));

                currentModuleId =
                    step.ToModuleId;
            }

            if (currentModuleId !=
                routeState.TargetModuleId)
            {
                throw new InvalidOperationException(
                    "Rendered route does not end " +
                    "at its target module.");
            }

            return points.ToArray();
        }

        private Vector3 GetModuleCenterInRouteSpace(
            ModulePresentationState moduleState)
        {
            Vector3 moduleWorld =
                _layout.GetModuleCenterWorld(
                    moduleState.Position,
                    moduleState.Size);

            return transform.InverseTransformPoint(
                moduleWorld);
        }

        private void ClearRenderer()
        {
            if (_lineRenderer == null)
            {
                return;
            }

            _lineRenderer.positionCount = 0;
            _lineRenderer.enabled = false;
        }

        private void ConfigureRenderer()
        {
            if (_lineRenderer == null)
            {
                return;
            }

            _lineRenderer.useWorldSpace = false;
            _lineRenderer.loop = false;

            _lineRenderer.widthMultiplier =
                _lineWidth;

            _lineRenderer.startColor =
                _routeColor;

            _lineRenderer.endColor =
                _routeColor;

            _lineRenderer.sortingOrder =
                _sortingOrder;

            _lineRenderer.numCapVertices = 4;
            _lineRenderer.numCornerVertices = 4;
        }

        private void ResolveReferences()
        {
            if (_lineRenderer == null)
            {
                _lineRenderer =
                    GetComponent<LineRenderer>();
            }

            if (_layout == null)
            {
                _layout =
                    GetComponentInParent<
                        BastionGridLayout>(
                            includeInactive: true);
            }

            if (_lineRenderer == null)
            {
                throw new InvalidOperationException(
                    "RouteView requires LineRenderer.");
            }

            if (_layout == null)
            {
                throw new InvalidOperationException(
                    "RouteView requires " +
                    "BastionGridLayout in its parent hierarchy.");
            }
        }

        private void OnValidate()
        {
            _lineWidth =
                Mathf.Max(
                    MinimumLineWidth,
                    _lineWidth);

            ResolveReferences();
            ConfigureRenderer();
        }
    }
}