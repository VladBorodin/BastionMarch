using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Immutable targeting intention in local or shared battle coordinates.
    /// A participant-local point follows the participant until launch.
    /// Resolve reads authoritative geometry; player predictions must use separate intel.
    /// This class does not check weapon, side, range, visibility, or impact.
    /// </summary>
    public sealed class BattleAimTarget
    {
        public BattleAimKind Kind { get; }
        public Guid? ParticipantId { get; }
        public BattlePosition? Point { get; }
        public BattleBounds? Area { get; }
        // A world intention stays on the specified plane. A local intention takes
        // its participant's plane when resolved against the actual launch pose.
        public int? WorldPlane { get; }

        private BattleAimTarget(BattleAimKind kind, Guid? participantId, BattlePosition? point, BattleBounds? area,
            int? plane = null)
        {
            if (plane < 0)
                throw new ArgumentOutOfRangeException(nameof(plane));

            WorldPlane = plane;
            Kind = kind;
            ParticipantId = participantId;
            Point = point;
            Area = area;
        }

        public static BattleAimTarget AtParticipant(Guid participantId, BattlePosition localPoint)
        {
            if (participantId == Guid.Empty)
                throw new ArgumentException("Target participant id cannot be empty.", nameof(participantId));

            return new BattleAimTarget(BattleAimKind.ParticipantLocalPoint, participantId, localPoint, null);
        }

        public static BattleAimTarget AtWorldPoint(BattlePosition point, int plane = 0)
        {
            return new BattleAimTarget(BattleAimKind.WorldPoint, null, point, null, plane);
        }

        public static BattleAimTarget AtWorldArea(BattleBounds area, int plane = 0)
        {
            // A default struct bypasses BattleBounds constructor validation.
            if (area.Max.X <= area.Min.X || area.Max.Y <= area.Min.Y)
                throw new ArgumentException("Target area must have positive dimensions.", nameof(area));

            return new BattleAimTarget(BattleAimKind.WorldArea, null, null, area, plane);
        }

        // Compare intentions, not their currently resolved world positions.
        public bool HasSameIntent(BattleAimTarget other)
        {
            if (other == null || Kind != other.Kind || ParticipantId != other.ParticipantId ||
                WorldPlane != other.WorldPlane || Point != other.Point)
                return false;

            if (Area.HasValue != other.Area.HasValue)
                return false;

            return !Area.HasValue || (Area.Value.Min == other.Area.Value.Min && Area.Value.Max == other.Area.Value.Max);
        }

        public BattleAimResolution Resolve(BattleSpace space)
        {
            if (space == null)
                throw new ArgumentNullException(nameof(space));

            if (Kind == BattleAimKind.WorldPoint)
                return BattleAimResolution.AtPoint(Point.Value, WorldPlane.Value);

            if (Kind == BattleAimKind.WorldArea)
                return BattleAimResolution.AtArea(Area.Value, WorldPlane.Value);

            if (!space.TryGetParticipant(ParticipantId.Value, out BattleParticipant participant))
                return BattleAimResolution.Rejected(BattleAimFailureReason.ParticipantNotFound);

            if (!participant.HasGeometry)
                return BattleAimResolution.Rejected(BattleAimFailureReason.GeometryNotConfigured);

            BattlePosition localPoint = Point.Value;

            if (!participant.Geometry.ContainsLocalPoint(localPoint))
                return BattleAimResolution.Rejected(BattleAimFailureReason.PointOutsideEnvelope);

            try
            {
                return BattleAimResolution.AtPoint(participant.ToBattlePosition(localPoint), participant.Plane);
            }
            catch (OverflowException)
            {
                return BattleAimResolution.Rejected(BattleAimFailureReason.CoordinateOverflow);
            }
        }
    }
}
