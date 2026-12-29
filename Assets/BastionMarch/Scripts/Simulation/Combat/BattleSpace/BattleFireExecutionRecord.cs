using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat.Resources;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>One committed firing action and its frozen launch geometry. No impact is implied.</summary>
    public sealed class BattleFireExecutionRecord
    {
        public BattleFireOrderAssessment Spatial { get; }
        public WeaponActionExecutionRecord Action { get; }
        public Guid SourceParticipantId => Spatial.Order.SourceParticipantId;
        public Guid OrderId => Action.RequestId;
        // Every segment retains the launch plane even if the target leaves the roster.
        public int TargetPlane => Spatial.ResolvedAim.Plane.Value;

        // Actual translation in the launch phase, in battle-space units.
        public double SourceTravelDistance { get; }
        // Null for a world point or area: no participant is being tracked.
        public double? TargetTravelDistance { get; }

        // The resolved game-space spread bound, not a sampled direction or hit chance.
        public decimal? MaximumDeviationDegrees { get; }

        // Null if accuracy is unconfigured or the nominal direction is undefined.
        public WeaponAimDirection AimDirection { get; }
        // Populated only for supported expanded groups; index zero preserves
        // the existing action sample. No new samples during delivery.
        public IReadOnlyList<WeaponAimDirection> IndividualAimDirections { get; }

        internal WeaponAimDirection AimDirectionFor(int? individualIndex)
        {
            if (!individualIndex.HasValue || individualIndex.Value == 0)
                return AimDirection;
            if (individualIndex.Value < 0 || individualIndex.Value >= IndividualAimDirections.Count)
                throw new ArgumentOutOfRangeException(nameof(individualIndex));
            return IndividualAimDirections[individualIndex.Value];
        }

        internal BattleFireExecutionRecord(BattleFireOrderAssessment spatial, WeaponActionExecutionRecord action,
            BattleSpace beforeMovement, BattleSpace afterMovement, BattleRandomSource random)
        {
            if (spatial == null || !spatial.IsSuccess || action == null || spatial.Order.OrderId != action.RequestId ||
                spatial.Order.TurnNumber != action.TurnNumber || spatial.Order.ActionPhase != action.ActionPhase ||
                spatial.Order.Resources.WeaponModuleId != action.WeaponModuleId || spatial.Order.Resources.MountKey != action.MountKey ||
                spatial.Order.Resources.BrigadeId != action.BrigadeId)
                throw new InvalidOperationException("Fire execution does not match the prepared intention.");

            Spatial = spatial.CaptureHistory();
            Action = action;
            SourceTravelDistance = TravelDistance(beforeMovement, afterMovement, SourceParticipantId);
            TargetTravelDistance = spatial.Order.Target.ParticipantId.HasValue
                ? TravelDistance(beforeMovement, afterMovement, spatial.Order.Target.ParticipantId.Value)
                : (double?)null;
            MaximumDeviationDegrees = WeaponAccuracyCalculator.CalculateMaximumDeviation(
                action.AccuracyProfile, action.CrewPerformanceRatio, action.CrewExperience,
                SourceTravelDistance, TargetTravelDistance);
            AimDirection = WeaponAimDirection.Resolve(spatial.LaunchPosition.Value, spatial.NominalAimPoint.Value,
                MaximumDeviationDegrees, random, action.TurnNumber, action.ActionPhase, action.RequestId);
            // PhaseImpactIndices depends only on the already frozen action and
            // the action direction, not on this list. Unsupported aggregates
            // retain just their legacy direction, without allocating per round.
            var mode = action.DeliveryProfile?.Mode;
            var indices = mode == WeaponDeliveryMode.DirectProjectile || mode == WeaponDeliveryMode.InstantBeam
                ? BattleDeliveryImpactState.PhaseImpactIndices(this) : Enumerable.Empty<int?>();
            IndividualAimDirections = Array.AsReadOnly(indices
                .Where(index => index.HasValue)
                .Select(index => index.Value == 0 ? AimDirection : WeaponAimDirection.Resolve(
                    spatial.LaunchPosition.Value, spatial.NominalAimPoint.Value, MaximumDeviationDegrees,
                    random, action.TurnNumber, action.ActionPhase, action.RequestId, index.Value)).ToArray());
        }

        private static double TravelDistance(BattleSpace before, BattleSpace after, Guid participantId)
        {
            if (!before.TryGetParticipant(participantId, out var origin) ||
                !after.TryGetParticipant(participantId, out var destination))
                throw new InvalidOperationException("Fire participant missing from movement snapshots.");

            return origin.Position.DistanceTo(destination.Position);
        }
    }
}
