using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Scenario-defined access point on the owner's local hull envelope.
    /// Distance is measured between that point and the external participant's origin.
    /// Does not model an installed hatch, path, transport or reception capacity.
    /// </summary>
    public sealed class BattleBrigadeTransferAccess
    {
        public BattlePosition LocalAccessPoint { get; }
        public decimal MaximumDistance { get; }

        public BattleBrigadeTransferAccess(BattlePosition localAccessPoint, decimal maximumDistance)
        {
            if (maximumDistance < 0m)
                throw new ArgumentOutOfRangeException(nameof(maximumDistance));

            LocalAccessPoint = localAccessPoint;
            MaximumDistance = maximumDistance;
        }

        internal BattleBrigadeTransferFailureReason Assess(BattleParticipant owner, BattlePosition externalPosition)
        {
            if (!owner.HasGeometry)
                return BattleBrigadeTransferFailureReason.OwnerGeometryMissing;

            BattleGeometry geometry = owner.Geometry;
            BattlePosition point = LocalAccessPoint;
            if (!geometry.ContainsLocalPoint(point) ||
                (point.X != 0m && point.X != geometry.Width && point.Y != 0m && point.Y != geometry.Height))
                return BattleBrigadeTransferFailureReason.InvalidAccessPoint;

            BattlePosition worldPoint;
            try
            {
                worldPoint = owner.ToBattlePosition(point);
            }
            catch (OverflowException)
            {
                return BattleBrigadeTransferFailureReason.AccessCoordinateOverflow;
            }

            return worldPoint.DistanceTo(externalPosition) <= (double)MaximumDistance
                ? BattleBrigadeTransferFailureReason.None : BattleBrigadeTransferFailureReason.AccessOutOfRange;
        }
    }
}
