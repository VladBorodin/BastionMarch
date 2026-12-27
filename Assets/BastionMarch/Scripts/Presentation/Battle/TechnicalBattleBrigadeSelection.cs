using System;
using System.Collections.Generic;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using UnityEngine;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>Local view selection, independent of order authority and enemy observations.</summary>
    public sealed class TechnicalBattleBrigadeSelection
    {
        private BrigadeTaskRosterPresentationState _roster;
        public Guid? SelectedId { get; private set; }
        public BrigadeTaskPresentationState SelectedTask =>
            SelectedId.HasValue && _roster != null && _roster.TryGetTask(SelectedId.Value, out var task)
                ? task : null;
        public bool RouteVisible { get; private set; }

        public void Reconcile(BrigadeTaskRosterPresentationState roster)
        {
            if (_roster?.BastionId != roster?.BastionId)
                SelectedId = null;
            _roster = roster;
            if (SelectedTask == null)
                SelectedId = null;
            if (SelectedTask?.RouteForDisplay == null)
                RouteVisible = false;
        }

        public bool TrySelect(Guid id)
        {
            if (_roster == null || !_roster.TryGetTask(id, out _))
                return false;
            if (SelectedId != id)
            {
                SelectedId = id;
                RouteVisible = false;
            }
            return true;
        }

        public bool TrySetRouteVisible(bool visible)
        {
            if (visible && SelectedTask?.RouteForDisplay == null)
                return false;
            RouteVisible = visible;
            return true;
        }
    }

    /// <summary>Builds only the remaining, registered route, in the own grid's local coordinates.</summary>
    public static class TechnicalBattleRegisteredRouteGeometry
    {
        public static bool TryBuild(BastionPresentationState bastion, BastionGridLayout layout,
            BrigadeTaskPresentationState task, out Vector3[] result)
        {
            result = Array.Empty<Vector3>();
            var route = task?.RouteForDisplay;
            if (bastion == null || layout == null || route == null ||
                !bastion.TryGetBrigade(task.BrigadeId, out var brigade) ||
                !brigade.HasVisibleRepresentative ||
                !task.ActualPosition.HasValue || !task.ActualPosition.Value.Equals(route.ExpectedPosition) ||
                route.RemainingPath.Count == 0)
                return false;

            // The route must agree with the corresponding visible brigade in
            // this grid snapshot, not merely with a historic task record.
            var expected = route.ExpectedPosition;
            if (expected.ModuleId != brigade.CurrentModuleId ||
                !Nullable.Equals(expected.EmptyCompartment, brigade.EmptyCompartment) ||
                !Nullable.Equals(expected.LadderLanding, brigade.LadderLanding))
                return false;
            var points = new List<Vector3>();
            void Add(Vector3 point)
            {
                if (points.Count == 0 || (points[points.Count - 1] - point).sqrMagnitude > 0.000001f)
                    points.Add(point);
            }
            void AddRail(GridPosition cell, CargoShaftSide side)
            {
                var point = layout.GetCellCenterLocal(cell);
                point.x = BrigadeFloorPath.GetCargoLadderX(layout, cell, side);
                Add(point);
            }
            bool AddLanding(CargoShaftLandingAddress landing)
            {
                if (!bastion.TryGetModule(landing.ShaftModuleId, out var shaft) ||
                    shaft.Type != ModuleType.CargoShaft || landing.Deck < shaft.Position.Deck ||
                    landing.Deck >= shaft.Position.Deck + shaft.Size.Height)
                    return false;
                AddRail(new GridPosition(shaft.Position.X, landing.Deck), landing.Side);
                return true;
            }
            bool AddPosition(BrigadeTraversalPosition position)
            {
                if (position.ModuleId.HasValue)
                {
                    if (!bastion.TryGetModule(position.ModuleId.Value, out var module))
                        return false;
                    Add(layout.GetModuleCenterLocal(module.Position, module.Size));
                    return true;
                }
                if (position.EmptyCompartment.HasValue)
                {
                    if (!bastion.TryGetCompartment(position.EmptyCompartment.Value, out var compartment) ||
                        !compartment.IsEmpty)
                        return false;
                    Add(layout.GetCellCenterLocal(position.EmptyCompartment.Value));
                    return true;
                }
                return position.LadderLanding.HasValue && AddLanding(position.LadderLanding.Value);
            }

            var current = route.ExpectedPosition;
            if (!AddPosition(current))
                return false;
            foreach (var step in route.RemainingPath)
            {
                if (!current.Equals(step.From))
                    return false;
                if (step.LadderEntry.HasValue && step.LadderExit.HasValue)
                {
                    if (!AddLanding(step.LadderEntry.Value) || !AddLanding(step.LadderExit.Value))
                        return false;
                }
                else if (step.ModuleStep != null)
                {
                    if (step.ModuleStep.LadderSection != null)
                    {
                        var section = step.ModuleStep.LadderSection;
                        bool ascending = step.ModuleStep.FromModuleId == section.Lower.AdjacentModuleId;
                        AddRail(ascending ? section.Lower.ShaftCell : section.Upper.ShaftCell, section.Side);
                        AddRail(ascending ? section.Upper.ShaftCell : section.Lower.ShaftCell, section.Side);
                    }
                    else if (step.ModuleStep.CorridorSection != null)
                        Add(layout.GetCellCenterLocal(step.ModuleStep.CorridorSection.ShaftCell));
                    else
                        Add(layout.GetBoundaryCenterLocal(step.ModuleStep.Boundary));
                }
                else
                {
                    foreach (var cell in step.PathCells)
                    {
                        if (!bastion.TryGetCompartment(cell, out _))
                            return false;
                        Add(layout.GetCellCenterLocal(cell));
                    }
                }
                if (!AddPosition(step.To))
                    return false;
                current = step.To;
            }
            if (!current.Equals(route.Target) || points.Count < 2)
                return false;
            result = points.ToArray();
            return true;
        }
    }
}
