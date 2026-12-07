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
        DistancePrecisionLimit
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
        public BattlePosition Position { get; }
        public decimal TravelledDistance { get; }
        public decimal RemainingDistance => Launch.Action.DeliveryProfile.MaximumRange - TravelledDistance;
        public bool IsExhausted => RemainingDistance == 0m;

        private BattleDirectProjectileFlight(BattleFireExecutionRecord launch,
            decimal directionX, decimal directionY, decimal travelledDistance, BattlePosition position)
        {
            Launch = launch;
            _directionX = directionX;
            _directionY = directionY;
            TravelledDistance = travelledDistance;
            Position = position;
        }

        public static BattleDirectFlightCreationStatus Create(BattleFireExecutionRecord launch,
            out BattleDirectProjectileFlight flight)
        {
            if (launch == null)
                throw new ArgumentNullException(nameof(launch));

            flight = null;
            var profile = launch.Action.DeliveryProfile;
            if (profile == null)
                return BattleDirectFlightCreationStatus.DeliveryProfileMissing;
            if (profile.Mode != WeaponDeliveryMode.DirectProjectile)
                return BattleDirectFlightCreationStatus.UnsupportedDeliveryMode;
            if (launch.AimDirection == null)
                return BattleDirectFlightCreationStatus.AimDirectionMissing;

            decimal x;
            decimal y;
            double angle = launch.AimDirection.ActualDegrees;
            // Exact cardinal directions avoid tiny perpendicular drift.
            if (angle == 0d) { x = 1m; y = 0m; }
            else if (angle == 90d) { x = 0m; y = 1m; }
            else if (angle == -90d) { x = 0m; y = -1m; }
            else if (angle == -180d) { x = -1m; y = 0m; }
            else
            {
                double radians = angle * (Math.PI / 180d);
                x = (decimal)Math.Cos(radians);
                y = (decimal)Math.Sin(radians);
            }

            flight = new BattleDirectProjectileFlight(launch, x, y, 0m,
                launch.Spatial.LaunchPosition.Value);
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

            next = new BattleDirectProjectileFlight(Launch, _directionX, _directionY, distance, point);
            return BattleDirectFlightAdvanceStatus.Advanced;
        }

        private BattlePosition PositionAt(decimal distance)
        {
            return new BattlePosition(Origin.X + _directionX * distance,
                Origin.Y + _directionY * distance);
        }
    }
}
