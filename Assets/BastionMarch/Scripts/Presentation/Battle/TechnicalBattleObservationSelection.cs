using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Presentation-only selection of drawable disclosures for one observing
    /// side. A contact id and an area id are separate namespaces. Selecting
    /// or inspecting an observation is not selecting a live entity or an order.
    /// </summary>
    public sealed class TechnicalBattleObservationSelection
    {
        private Guid _viewer;
        public IReadOnlyList<TechnicalBattleIntelOutline> Available { get; private set; } =
            Array.Empty<TechnicalBattleIntelOutline>();
        public TechnicalBattleIntelOutline? Selected { get; private set; }
        public BattlePosition? InspectedAreaPoint { get; private set; }

        public void Reconcile(BattleIntelPresentationState intel, BattleSceneCoordinateProjection projection)
        {
            if (intel == null) throw new ArgumentNullException(nameof(intel));
            if (projection == null) throw new ArgumentNullException(nameof(projection));

            var old = _viewer == intel.ViewingSideId ? Selected : null;
            var oldPoint = _viewer == intel.ViewingSideId ? InspectedAreaPoint : null;
            _viewer = intel.ViewingSideId;

            Available = Array.AsReadOnly(TechnicalBattleSceneGeometry.GetIntelOutlines(intel)
                .Where(outline => TechnicalBattleCameraFrame.TryCreate(outline.Bounds, projection, out _))
                .OrderBy(outline => outline.IsArea)
                .ThenBy(outline => outline.ObservationId).ToArray());

            Selected = TechnicalBattleCameraFrame.TryChooseObservedFrame(Available, projection,
                old, out var selected, out _) ? selected : (TechnicalBattleIntelOutline?)null;

            // An inspection point is local to this *disclosed* area and its
            // bounds. Do not move it to a new area or follow hidden movement.
            InspectedAreaPoint = oldPoint.HasValue && old.HasValue && Selected.HasValue &&
                old.Value.IsArea && TechnicalBattleCameraFrame.SameObservation(old.Value, Selected.Value) &&
                old.Value.Plane == Selected.Value.Plane &&
                old.Value.Bounds.Min.Equals(Selected.Value.Bounds.Min) &&
                old.Value.Bounds.Max.Equals(Selected.Value.Bounds.Max) &&
                Contains(Selected.Value.Bounds, oldPoint.Value)
                ? oldPoint : null;
        }

        public bool TrySelect(Guid observationId, bool isArea)
        {
            foreach (var outline in Available)
            {
                if (outline.ObservationId != observationId || outline.IsArea != isArea)
                    continue;
                if (!Selected.HasValue || !TechnicalBattleCameraFrame.SameObservation(Selected.Value, outline))
                    InspectedAreaPoint = null;
                Selected = outline;
                return true;
            }
            return false;
        }

        public bool TryCycle(int direction)
        {
            if ((direction != -1 && direction != 1) || Available.Count < 2 || !Selected.HasValue)
                return false;

            for (int i = 0; i < Available.Count; i++)
            {
                if (!TechnicalBattleCameraFrame.SameObservation(Selected.Value, Available[i]))
                    continue;
                var next = Available[(i + direction + Available.Count) % Available.Count];
                return TrySelect(next.ObservationId, next.IsArea);
            }
            return false;
        }

        public bool TryInspectArea(BattlePosition point)
        {
            if (!Selected.HasValue || !Selected.Value.IsArea || !Contains(Selected.Value.Bounds, point))
                return false;
            InspectedAreaPoint = point;
            return true;
        }

        public void ClearInspection() => InspectedAreaPoint = null;

        private static bool Contains(BattleBounds bounds, BattlePosition point) =>
            point.X >= bounds.Min.X && point.X <= bounds.Max.X &&
            point.Y >= bounds.Min.Y && point.Y <= bounds.Max.Y;
    }
}
