using System;
using System.Collections.Generic;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Presentation-only foot path through a known, completed passage.
    /// No internal floors or stairs are inferred from a multicell footprint.
    /// </summary>
    public static class BrigadeFloorPath
    {
        public const float StairWidthFraction = 0.65f;
        public const int StairStepCount = 5;
        private const float Epsilon = 0.0001f;

        internal static float GetCargoLadderX(BastionGridLayout layout, CargoShaftLadderSection section) =>
            GetCargoLadderX(layout, section.Lower.ShaftCell, section.Side);

        internal static float GetCargoLadderX(BastionGridLayout layout, GridPosition cell, CargoShaftSide side)
        {
            float direction = side == CargoShaftSide.Left ? -1f : 1f;
            return layout.GetCellCenterLocal(cell).x + direction * 0.32f * layout.CellWidth;
        }

        /// <summary>
        /// Playback path for one already resolved addressed step. Room access is
        /// horizontal; every change of deck is exactly along the chosen rail.
        /// Intermediate landings may have no neighboring room.
        /// </summary>
        internal static bool TryBuildAddressedLadder(BastionGridLayout layout, CargoShaftLadderPhaseStep step,
            Vector3 fromFeet, Vector3 toFeet, out Vector3[] points)
        {
            points = Array.Empty<Vector3>();
            if (layout == null || step == null)
                return false;

            var entry = step.Entry;
            var exit = step.Exit;
            float fromFloor = layout.GetCellBottomLeftLocal(entry.ShaftCell).y;
            float toFloor = layout.GetCellBottomLeftLocal(exit.ShaftCell).y;
            if (Mathf.Abs(fromFeet.y - fromFloor) > Epsilon ||
                Mathf.Abs(toFeet.y - toFloor) > Epsilon ||
                (!step.From.LadderLanding.HasValue && !entry.SideBoundary.HasValue) ||
                (!step.To.LadderLanding.HasValue && !exit.SideBoundary.HasValue))
                return false;

            float ladderX = GetCargoLadderX(layout, entry.ShaftCell, entry.Address.Side);
            var path = new List<Vector3> { fromFeet };
            void Add(Vector3 point)
            {
                if (Vector3.Distance(path[path.Count - 1], point) > Epsilon)
                    path.Add(point);
            }

            if (!step.From.LadderLanding.HasValue)
                Add(new Vector3(layout.GetBoundaryCenterLocal(entry.SideBoundary.Value).x, fromFloor, 0f));
            Add(new Vector3(ladderX, fromFloor, 0f));
            if (step.IsClimb)
                Add(new Vector3(ladderX, toFloor, 0f));
            if (!step.To.LadderLanding.HasValue)
                Add(new Vector3(layout.GetBoundaryCenterLocal(exit.SideBoundary.Value).x, toFloor, 0f));
            Add(toFeet);

            if (path.Count < 2)
                return false;
            points = path.ToArray();
            return true;
        }

        internal static bool TryBuildCompartment(BastionGridLayout layout, CompartmentPhaseStep step,
            Vector3 fromFeet, Vector3 toFeet, out Vector3[] points)
        {
            points = Array.Empty<Vector3>();
            if (layout == null || step == null || step.PathCells.Count != (step.ShaftModuleId.HasValue ? 3 : 2))
                return false;
            float floor = layout.GetCellBottomLeftLocal(step.PathCells[0]).y;
            if (Mathf.Abs(fromFeet.y - floor) > Epsilon || Mathf.Abs(toFeet.y - floor) > Epsilon)
                return false;

            var path = new List<Vector3> { fromFeet };
            void Add(Vector3 point)
            {
                if (Vector3.Distance(path[path.Count - 1], point) > Epsilon)
                    path.Add(point);
            }

            for (int i = 1; i < step.PathCells.Count; i++)
            {
                var a = step.PathCells[i - 1];
                var b = step.PathCells[i];
                if (a.Deck != b.Deck || Math.Abs((long)a.X - b.X) != 1L)
                    return false;
                var boundary = new GridBoundarySegment(a, b);
                Add(new Vector3(layout.GetBoundaryCenterLocal(boundary).x, floor, 0f));
            }
            Add(toFeet);
            if (path.Count < 2)
                return false;
            points = path.ToArray();
            return true;
        }

        public static bool TryGetPassageCell(ModulePresentationState module,
            PassagePresentationState passage, out GridPosition cell)
        {
            cell = default;
            if (module == null || passage == null || !passage.ConnectsModule(module.ModuleId))
                return false;

            bool Contains(GridPosition position) =>
                position.X >= module.Position.X &&
                position.X < module.Position.X + module.Size.Width &&
                position.Deck >= module.Position.Deck &&
                position.Deck < module.Position.Deck + module.Size.Height;

            if (passage.LadderSection != null)
            {
                var section = passage.LadderSection;
                GridPosition access = module.ModuleId == section.Lower.AdjacentModuleId
                    ? section.Lower.AdjacentCell : section.Upper.AdjacentCell;
                if (!Contains(access))
                    return false;
                cell = access;
                return true;
            }

            if (passage.CorridorSection != null)
            {
                var section = passage.CorridorSection;
                GridPosition access = module.ModuleId == section.LeftModuleId ? section.LeftCell : section.RightCell;
                if (!Contains(access))
                    return false;
                cell = access;
                return true;
            }

            bool a = Contains(passage.Boundary.CellA);
            bool b = Contains(passage.Boundary.CellB);
            if (a == b)
                return false;

            cell = a ? passage.Boundary.CellA : passage.Boundary.CellB;
            return true;
        }

        public static bool TryBuild(BastionGridLayout layout,
            ModulePresentationState source, ModulePresentationState target,
            PassagePresentationState passage, Vector3 fromFeet, Vector3 toFeet,
            out Vector3[] points)
        {
            points = Array.Empty<Vector3>();
            if (layout == null || source == null || target == null || source.ModuleId == target.ModuleId ||
                !TryGetPassageCell(source, passage, out var fromCell) ||
                !TryGetPassageCell(target, passage, out var toCell) ||
                fromCell.Equals(toCell))
                return false;

            float fromFloor = layout.GetCellBottomLeftLocal(fromCell).y;
            float toFloor = layout.GetCellBottomLeftLocal(toCell).y;
            // In a tall module the departure level can differ from the last
            // confirmed visual arrival level. Without an internal path, snap
            // rather than invent a diagonal climb or an intermediate floor.
            if (Mathf.Abs(fromFeet.y - fromFloor) > Epsilon ||
                Mathf.Abs(toFeet.y - toFloor) > Epsilon)
                return false;

            Vector3 opening = layout.GetBoundaryCenterLocal(passage.Boundary);
            float minOpeningX = float.NegativeInfinity;
            float maxOpeningX = float.PositiveInfinity;
            if (passage.HasConfiguredOpening)
            {
                layout.GetBoundaryIntervalLocal(passage.Boundary, passage.StartOffset.Value,
                    passage.EndOffset.Value, out Vector3 start, out Vector3 end);
                opening = (start + end) * 0.5f;
                minOpeningX = Mathf.Min(start.x, end.x);
                maxOpeningX = Mathf.Max(start.x, end.x);
            }

            var path = new List<Vector3> { fromFeet };
            void Add(Vector3 point)
            {
                if (Vector3.Distance(path[path.Count - 1], point) > Epsilon)
                    path.Add(point);
            }

            if (passage.LadderSection != null)
            {
                var section = passage.LadderSection;
                if (!section.TryGetModuleEndpointPath(fromCell, toCell, out _))
                    return false;
                bool ascending = fromCell.Equals(section.Lower.AdjacentCell);
                var entry = ascending ? section.Lower : section.Upper;
                var exit = ascending ? section.Upper : section.Lower;
                float ladderX = GetCargoLadderX(layout, section);
                Add(new Vector3(layout.GetBoundaryCenterLocal(entry.SideBoundary.Value).x, fromFloor, 0f));
                Add(new Vector3(ladderX, fromFloor, 0f));
                Add(new Vector3(ladderX, toFloor, 0f));
                Add(new Vector3(layout.GetBoundaryCenterLocal(exit.SideBoundary.Value).x, toFloor, 0f));
            }
            else if (passage.CorridorSection != null)
            {
                var section = passage.CorridorSection;
                if (!section.TryGetHorizontalBypass(fromCell, toCell, out _))
                    return false;
                bool leftToRight = fromCell.Equals(section.LeftCell);
                var entry = leftToRight ? section.LeftBoundary.Value : section.RightBoundary.Value;
                var exit = leftToRight ? section.RightBoundary.Value : section.LeftBoundary.Value;
                Add(new Vector3(layout.GetBoundaryCenterLocal(entry).x, fromFloor, 0f));
                Add(new Vector3(layout.GetBoundaryCenterLocal(exit).x, fromFloor, 0f));
            }
            else if (passage.IsHorizontal)
            {
                // A raised aperture lacks a known step or platform.
                if (passage.Type != ModulePassageType.Door ||
                    passage.HasConfiguredOpening && passage.StartOffset.Value != 0m)
                    return false;
                Add(new Vector3(opening.x, fromFloor, 0f));
            }
            else if (passage.IsVertical)
            {
                if (passage.Type == ModulePassageType.Ladder ||
                    passage.Type == ModulePassageType.Elevator)
                {
                    Add(new Vector3(opening.x, fromFloor, 0f));
                    Add(new Vector3(opening.x, toFloor, 0f));
                }
                else if (passage.Type == ModulePassageType.Stairway)
                {
                    // Same canonical stepped silhouette as PassageMarkerParts.
                    float width = layout.CellWidth * StairWidthFraction;
                    float left = opening.x - width * 0.5f;
                    float lower = Mathf.Min(fromFloor, toFloor);
                    float upper = Mathf.Max(fromFloor, toFloor);
                    if (left + width < minOpeningX - Epsilon ||
                        left + width > maxOpeningX + Epsilon)
                        return false;

                    var stairs = new List<Vector3> { new Vector3(left, lower, 0f) };
                    for (int i = 0; i < StairStepCount; i++)
                    {
                        float x = left + width * i / StairStepCount;
                        float y = lower + (upper - lower) * (i + 1) / StairStepCount;
                        stairs.Add(new Vector3(x, y, 0f));
                        stairs.Add(new Vector3(left + width * (i + 1) / StairStepCount, y, 0f));
                    }
                    if (fromFloor > toFloor)
                        stairs.Reverse();
                    foreach (var point in stairs)
                        Add(point);
                }
                else
                {
                    // A standalone legacy hatch does not specify a climb.
                    return false;
                }
            }
            else
                return false;

            Add(toFeet);
            if (path.Count < 2)
                return false;
            points = path.ToArray();
            return true;
        }
    }
}
