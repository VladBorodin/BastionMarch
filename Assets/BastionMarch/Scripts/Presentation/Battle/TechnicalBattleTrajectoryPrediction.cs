using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat;
using Forecast = BastionMarch.Presentation.Battle.TechnicalBattleForecastKind;

namespace BastionMarch.Presentation.Battle
{
    public enum TechnicalBattleForecastKind
    {
        Unknown,
        WithinLimits,
        PossibleProtection,
        Blocked
    }

    public readonly struct TechnicalBattleForecastSpan
    {
        public BattlePosition Start { get; }
        public BattlePosition End { get; }
        public TechnicalBattleForecastKind Kind { get; }

        internal TechnicalBattleForecastSpan(BattlePosition start, BattlePosition end, TechnicalBattleForecastKind kind)
        {
            Start = start;
            End = end;
            Kind = kind;
        }
    }

    /// <summary>Nominal straight approach to a disclosed intention. WithinLimits refers
    /// only to range and sector. No obstruction clearance, shot roll or penetration test.</summary>
    public sealed class TechnicalBattleTrajectoryPrediction
    {
        public IReadOnlyList<TechnicalBattleForecastSpan> Spans { get; }

        private TechnicalBattleTrajectoryPrediction(List<TechnicalBattleForecastSpan> spans) =>
            Spans = spans.AsReadOnly();

        public static TechnicalBattleTrajectoryPrediction Build(TechnicalBattleScenarioSnapshot snapshot,
            OwnedWeaponPresentationState selected, TechnicalBattleAimDraft draft)
        {
            if (snapshot == null || draft == null)
                return null;
            return Build(snapshot.Owned, snapshot.Intel,
                snapshot.OwnGridLayouts.FirstOrDefault(item => item.ParticipantId == draft.SourceParticipantId),
                selected, draft);
        }

        public static TechnicalBattleTrajectoryPrediction Build(OwnedBattlePresentationState owned,
            BattleIntelPresentationState intel, TechnicalBattleGridLayout layout,
            OwnedWeaponPresentationState selected, TechnicalBattleAimDraft draft)
        {
            if (owned == null || intel == null || selected == null || draft == null ||
                !owned.TryGetBastion(draft.SourceParticipantId, out var own) ||
                !own.WeaponRoster.TryGetWeapon(selected.ModuleId, selected.MountKey, out var weapon) ||
                weapon.DeliveryMode is not (WeaponDeliveryMode.DirectProjectile or WeaponDeliveryMode.InstantBeam))
                return null;

            var spatial = TechnicalBattleWeaponSpatialAssessment.Assess(owned, own.ParticipantId, intel,
                layout, weapon, draft);
            if (spatial?.Nominal == null || spatial.Nominal.Distance == 0d)
                return null;

            // Participant-local aims use the current disclosed pose, including its plane.
            // World aims retain the plane captured when the point or area was designated.
            int plane;
            if (draft.Target.WorldPlane is int fixedPlane)
                plane = fixedPlane;
            else if (draft.Target.ParticipantId is Guid id && intel.TryGetContact(id, out var observed))
                plane = observed.Plane;
            else
                return null;

            var start = spatial.LaunchPosition.Value;
            var nominal = spatial.Nominal;
            var end = nominal.AimPoint;
            if (nominal.IsWithinSector == false)
                return new TechnicalBattleTrajectoryPrediction(new List<TechnicalBattleForecastSpan>
                    { new TechnicalBattleForecastSpan(start, end, Forecast.Blocked) });
            // Limit the evidence query to the nominal reach. A far-away cursor
            // must not reduce the precision of a nearby envelope intersection.
            if (nominal.IsWithinRange == false)
            {
                double limit = (double)nominal.MaximumRange.Value / nominal.Distance;
                end = new BattlePosition(Interpolate(start.X, end.X, limit), Interpolate(start.Y, end.Y, limit));
            }
            var spans = new List<TechnicalBattleForecastSpan>();
            double cursor = 0d;
            var previous = start;

            // Merge overlapping/adjacent intervals without exposing cell or participant counts.
            void AppendUntil(double fraction, Forecast kind)
            {
                if (fraction <= cursor)
                    return;
                cursor = fraction;
                var next = fraction == 1d ? end : new BattlePosition(
                    Interpolate(start.X, end.X, fraction), Interpolate(start.Y, end.Y, fraction));
                if (next == previous)
                    return;
                int last = spans.Count - 1;
                if (last >= 0 && spans[last].Kind == kind)
                    spans[last] = new TechnicalBattleForecastSpan(spans[last].Start, next, kind);
                else
                    spans.Add(new TechnicalBattleForecastSpan(previous, next, kind));
                previous = next;
            }

            if (nominal.MaximumRange.HasValue && nominal.IsWithinSector == true)
            {
                var hull = new List<(double Entry, double Exit)>();
                double approach = CollectEvidence(intel, plane, start, end, hull);
                if (BattleParticipantCoordinateProjection.TryCreate(own, out var source) &&
                    source.TryGetBattleBounds(out var bounds))
                {
                    // The launcher may be inside the own envelope. It is not a known clear port.
                    if (BattleEnvelopeIntersection.TryIntersect(start, end, bounds, out _, out double exit))
                        AppendUntil(exit, Forecast.Unknown);
                    AppendUntil(approach, Forecast.WithinLimits);
                }

                hull.Sort((left, right) => left.Entry.CompareTo(right.Entry));
                foreach (var interval in hull)
                {
                    AppendUntil(interval.Entry, Forecast.Unknown);
                    AppendUntil(interval.Exit, Forecast.PossibleProtection);
                }
            }
            AppendUntil(1d, Forecast.Unknown);
            if (end != nominal.AimPoint)
                spans.Add(new TechnicalBattleForecastSpan(end, nominal.AimPoint, Forecast.Blocked));
            return new TechnicalBattleTrajectoryPrediction(spans);
        }

        private static double CollectEvidence(BattleIntelPresentationState intel, int plane, BattlePosition start,
            BattlePosition end, List<(double Entry, double Exit)> hull)
        {
            // A current envelope can bound an approach. It is never itself evidence of armor.
            double approach = 1d;
            bool current = false;
            foreach (var contact in intel.Contacts)
            {
                if (contact.Plane != plane ||
                    !BattleParticipantCoordinateProjection.TryCreate(contact, out var pose) ||
                    !pose.TryGetBattleBounds(out var envelope) ||
                    !BattleEnvelopeIntersection.TryIntersect(start, end, envelope, out var entry, out _))
                    continue;
                approach = Math.Min(approach, entry);
                if (contact.Freshness != BattleContactFreshness.CurrentAtSnapshot)
                    continue;
                current = true;
                if (!ObservedBattleStructureProjection.TryCreate(intel, contact.ParticipantId, out var projection) ||
                    projection.Structure.Freshness != BattleStructureFreshness.CurrentAtSnapshot ||
                    !TechnicalBattleStructureGeometry.TryGetRegions(projection, out var regions))
                    continue;

                // Empty enclosed rooms are still inside the hull. Neither unknown cells
                // nor missing reports imply a breach. Point tangencies have no span.
                foreach (var region in regions)
                    if (region.Knowledge is BattleIntelStructuralCellKnowledge.ObservedModule or
                            BattleIntelStructuralCellKnowledge.EmptyCompartment &&
                        BattleEnvelopeIntersection.TryIntersect(start, end, region.Bounds, out var a, out var b) && a < b)
                        hull.Add((a, b));
            }
            foreach (var area in intel.Areas)
                if (area.Plane == plane &&
                    BattleEnvelopeIntersection.TryIntersect(start, end, area.Bounds, out var entry, out _))
                    approach = Math.Min(approach, entry);
            return current ? approach : 0d;
        }

        private static decimal Interpolate(decimal from, decimal to, double fraction)
        {
            // Scale the offset before converting to decimal. Tiny fractions of very
            // long aims (e.g. maximum range divided by decimal.MaxValue) remain visible.
            if (fraction > 0.5d)
                return Interpolate(to, from, 1d - fraction);
            // Opposite signs can overflow even the initial decimal subtraction.
            double delta = (from >= 0m) == (to >= 0m) ? (double)(to - from) : (double)to - (double)from;
            if (Math.Abs(delta * fraction) >= (double)decimal.MaxValue)
                return from - (decimal)((double)from * fraction) + (decimal)((double)to * fraction);
            return from + (decimal)(delta * fraction);
        }
    }
}
