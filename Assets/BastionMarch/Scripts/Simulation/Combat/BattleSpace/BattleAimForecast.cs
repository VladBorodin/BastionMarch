using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Read-only nominal forecast from one side's disclosed observations and
    /// supplied estimates for the firing mount. Not a readiness assessment,
    /// trajectory, hit probability or authoritative random outcome.
    /// </summary>
    public sealed class BattleAimForecast
    {
        public Guid ObserverSideId { get; }
        public int TurnNumber { get; }
        public int ActionPhase { get; }
        public BattleIntelAimEstimate IntelEstimate { get; }
        public BattlePosition LaunchPosition { get; }
        public BattlePosition? NominalAimPoint { get; }
        public double? NominalDistance { get; }
        public bool IsDirectionDefined => NominalAimPoint.HasValue && NominalAimPoint.Value != LaunchPosition;

        // Null means the nominal check cannot be made, not that it passed.
        public bool? IsWithinNominalRange { get; }
        public bool? IsWithinNominalSector { get; }

        // Caller-supplied estimate only; never inferred from undisclosed movement.
        public double? EstimatedTargetTravelDistance { get; }
        public bool IsTargetTravelUnknown => IntelEstimate.IsSuccess &&
            IntelEstimate.Observation != null && !EstimatedTargetTravelDistance.HasValue;

        // Conditional reference for zero target travel, not a guarantee.
        public decimal? StationaryTargetDeviationDegrees { get; }
        // Null if the profile or tracked target's travel estimate is unavailable.
        public decimal? EstimatedMaximumDeviationDegrees { get; }

        public BattleAimForecast(BattleIntelSnapshot intel, BattleAimTarget target,
            BattlePosition launchPosition, BattleFacing facing,
            WeaponAccuracyProfile accuracyProfile, double? crewPerformanceRatio,
            int? crewExperience, double sourceTravelDistance,
            double? estimatedTargetTravelDistance = null,
            WeaponDeliveryProfile deliveryProfile = null, WeaponAimSector aimSector = null)
        {
            if (intel == null)
                throw new ArgumentNullException(nameof(intel));
            if (target == null)
                throw new ArgumentNullException(nameof(target));
            if (facing != BattleFacing.Right && facing != BattleFacing.Left)
                throw new ArgumentOutOfRangeException(nameof(facing));
            ValidateTravel(sourceTravelDistance, nameof(sourceTravelDistance));
            if (estimatedTargetTravelDistance.HasValue)
                ValidateTravel(estimatedTargetTravelDistance.Value, nameof(estimatedTargetTravelDistance));

            ObserverSideId = intel.ObserverSideId;
            TurnNumber = intel.TurnNumber;
            ActionPhase = intel.ActionPhase;
            LaunchPosition = launchPosition;
            IntelEstimate = intel.Estimate(target);
            if (!IntelEstimate.IsSuccess)
                return;

            BattlePosition point = BattleAimGeometry.SelectNominalPoint(launchPosition,
                IntelEstimate.BattlePoint, IntelEstimate.BattleArea);
            NominalAimPoint = point;
            double distance = launchPosition.DistanceTo(point);
            NominalDistance = distance;
            if (deliveryProfile != null)
                IsWithinNominalRange = distance <= (double)deliveryProfile.MaximumRange;
            if (aimSector != null)
                IsWithinNominalSector = aimSector.ContainsDirection(launchPosition, point, facing);

            StationaryTargetDeviationDegrees = WeaponAccuracyCalculator.CalculateMaximumDeviation(
                accuracyProfile, crewPerformanceRatio, crewExperience, sourceTravelDistance, 0d);

            // Fixed world intentions do not track the movement of a participant.
            if (!target.ParticipantId.HasValue)
            {
                EstimatedMaximumDeviationDegrees = StationaryTargetDeviationDegrees;
                return;
            }

            EstimatedTargetTravelDistance = estimatedTargetTravelDistance;
            if (estimatedTargetTravelDistance.HasValue)
                EstimatedMaximumDeviationDegrees = WeaponAccuracyCalculator.CalculateMaximumDeviation(
                    accuracyProfile, crewPerformanceRatio, crewExperience, sourceTravelDistance,
                    estimatedTargetTravelDistance);
        }

        private static void ValidateTravel(double value, string parameter)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0d)
                throw new ArgumentOutOfRangeException(parameter);
        }
    }
}
