using System;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleDirectFlightCreationStatus
    {
        Created,
        DeliveryProfileMissing,
        UnsupportedDeliveryMode,
        AimDirectionMissing,
        CoordinateOverflow
    }

    public enum BattleDirectFlightAdvanceStatus
    {
        Advanced,
        RangeExhausted,
        CoordinateOverflow,
        DistancePrecisionLimit,
        ImpactTerminated
    }

    /// <summary>
    /// Immutable snapshot of an abstract direct-flight action in the game plane.
    /// Each advance proposes one unobstructed phase segment. No contact, damage,
    /// guidance, or clock authority is implied. The future phase owner must
    /// advance each active flight exactly once and resolve contacts on the segment.
    /// </summary>
    public sealed class BattleDirectProjectileFlight
    {
        private readonly decimal _directionX;
        private readonly decimal _directionY;

        public BattleFireExecutionRecord Launch { get; }
        public Guid SourceParticipantId => Launch.SourceParticipantId;
        public Guid OrderId => Launch.OrderId;
        public BattlePosition Origin => Launch.Spatial.LaunchPosition.Value;
        // An unresolved terminal snapshot retains proposed geometry only.
        public BattlePosition Position { get; }
        public bool IsTerminatedByImpact { get; }
        public bool HasResolvedPosition { get; }
        public decimal TravelledDistance { get; }
        public BattleSourcePortExitHistory PortExitHistory { get; }
        // Null means the launch did not define impact. Distance and impact
        // exhaustion are independent; the phase owner decides termination.
        public BattleDeliveryImpactState RemainingImpact { get; }
        public decimal RemainingDistance => Launch.Action.DeliveryProfile.MaximumRange - TravelledDistance;
        public bool IsExhausted => RemainingDistance == 0m;

        private BattleDirectProjectileFlight(BattleFireExecutionRecord launch,
            decimal directionX, decimal directionY, decimal travelledDistance, BattlePosition position,
            BattleDeliveryImpactState remainingImpact, BattleSourcePortExitHistory portExitHistory = null,
            bool terminatedByImpact = false, bool hasResolvedPosition = true)
        {
            Launch = launch;
            _directionX = directionX;
            _directionY = directionY;
            TravelledDistance = travelledDistance;
            Position = position;
            PortExitHistory = portExitHistory;
            RemainingImpact = remainingImpact;
            IsTerminatedByImpact = terminatedByImpact;
            HasResolvedPosition = hasResolvedPosition;
        }

        public static BattleDirectFlightCreationStatus Create(BattleFireExecutionRecord launch,
            out BattleDirectProjectileFlight flight) => Create(launch, null, out flight);

        internal static BattleDirectFlightCreationStatus Create(BattleFireExecutionRecord launch,
            int? individualIndex, out BattleDirectProjectileFlight flight)
        {
            if (launch == null)
                throw new ArgumentNullException(nameof(launch));

            flight = null;
            var profile = launch.Action.DeliveryProfile;
            if (profile == null)
                return BattleDirectFlightCreationStatus.DeliveryProfileMissing;
            if (profile.Mode != WeaponDeliveryMode.DirectProjectile)
                return BattleDirectFlightCreationStatus.UnsupportedDeliveryMode;
            var direction = launch.AimDirectionFor(individualIndex);
            if (direction == null)
                return BattleDirectFlightCreationStatus.AimDirectionMissing;

            BattleDeliverySegment.GetDirectionComponents(direction.ActualDegrees,
                out var x, out var y);

            flight = new BattleDirectProjectileFlight(launch, x, y, 0m,
                launch.Spatial.LaunchPosition.Value, BattleDeliveryImpactState.FromLaunch(launch, individualIndex));
            try
            {
                // Reject an unrepresentable full-range endpoint explicitly.
                flight.PositionAt(profile.MaximumRange);
            }
            catch (OverflowException)
            {
                flight = null;
                return BattleDirectFlightCreationStatus.CoordinateOverflow;
            }

            return BattleDirectFlightCreationStatus.Created;
        }

        public BattleDirectFlightAdvanceStatus Advance(out BattleDirectProjectileFlight next)
        {
            next = this;
            if (IsTerminatedByImpact)
                return BattleDirectFlightAdvanceStatus.ImpactTerminated;
            if (IsExhausted)
                return BattleDirectFlightAdvanceStatus.RangeExhausted;

            decimal remaining = RemainingDistance;
            decimal step = Math.Min(remaining, Launch.Action.DeliveryProfile.TravelDistancePerPhase.Value);
            decimal distance = step == remaining
                ? Launch.Action.DeliveryProfile.MaximumRange
                : TravelledDistance + step;
            if (distance <= TravelledDistance)
                return BattleDirectFlightAdvanceStatus.DistancePrecisionLimit;

            BattlePosition point;
            try
            {
                // Evaluate from the frozen origin, not repeated rounded translations.
                point = PositionAt(distance);
            }
            catch (OverflowException)
            {
                return BattleDirectFlightAdvanceStatus.CoordinateOverflow;
            }

            next = new BattleDirectProjectileFlight(Launch, _directionX, _directionY, distance, point, RemainingImpact);
            return BattleDirectFlightAdvanceStatus.Advanced;
        }

        // Pure Advance cannot authorize a contact. Only the phase owner applies
        // the classification for the segment it actually assessed.
        internal BattleDirectProjectileFlight WithPortExitHistory(BattleSourcePortExitHistory history) =>
            ReferenceEquals(PortExitHistory, history) ? this : new BattleDirectProjectileFlight(
                Launch, _directionX, _directionY, TravelledDistance, Position, RemainingImpact, history,
                IsTerminatedByImpact, HasResolvedPosition);

        /// <summary>Pure snapshot reduction, not a contact, damage application or
        /// authority to publish a flight. No component can be restored or invented.</summary>
        public BattleDirectProjectileFlight WithRemainingImpact(long kineticUnits, long explosiveUnits, long thermalUnits)
        {
            if (RemainingImpact == null)
                throw new InvalidOperationException("The launch has no impact profile.");
            var remaining = RemainingImpact.WithRemainingUnits(kineticUnits, explosiveUnits, thermalUnits);
            return ReferenceEquals(remaining, RemainingImpact) ? this : new BattleDirectProjectileFlight(
                Launch, _directionX, _directionY, TravelledDistance, Position, remaining, PortExitHistory,
                IsTerminatedByImpact, HasResolvedPosition);
        }

        // The phase owner retains the proposed segment separately. For a known
        // terminal crossing, use the captured point and its decimal fraction.
        // An unknown stop never acquires an invented position or a replay path.
        internal BattleDirectProjectileFlight WithTerminalImpact(BattleDirectProjectileFlight before,
            BattleDeliveryImpactResolution impact)
        {
            if (before == null || !ReferenceEquals(before.Launch, Launch) || !impact.EndsFlight ||
                before.RemainingImpact?.IndividualIndex != RemainingImpact?.IndividualIndex ||
                !ReferenceEquals(before.RemainingImpact, impact.Order.Geometry.Segment.ImpactBefore) ||
                before.TravelledDistance > TravelledDistance)
                throw new InvalidOperationException("Invalid terminal flight step.");
            decimal distance = TravelledDistance;
            if (impact.ResolvedEndFraction.HasValue)
                distance = before.TravelledDistance +
                    (TravelledDistance - before.TravelledDistance) * impact.ResolvedEndFraction.Value;
            return new BattleDirectProjectileFlight(Launch, _directionX, _directionY, distance,
                impact.ResolvedEnd ?? Position, RemainingImpact, PortExitHistory, true,
                impact.ResolvedEnd.HasValue);
        }

        private BattlePosition PositionAt(decimal distance)
        {
            return BattleDeliverySegment.PositionAt(Origin, _directionX, _directionY, distance);
        }
    }
}
