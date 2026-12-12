using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleArmorContactGeometryStatus
    {
        Resolved,
        BoundaryUnavailable,
        NoContact,
        NonCrossingContact,
        GeometryInvalid
    }

    /// <summary>Geometry of one finite game-space crossing, not a damage policy.
    /// A null direction is expected for a symmetric internal partition.</summary>
    public sealed class BattleArmorContactGeometryResult
    {
        public BattleArmorContactGeometryStatus Status { get; }
        public BattleBoundaryContact? Contact { get; }
        public decimal? LocalOffset { get; }
        public ArmorExteriorContactDirection? ExteriorDirection { get; }
        public double? AngleFromNormalDegrees { get; }

        internal BattleArmorContactGeometryResult(BattleArmorContactGeometryStatus status,
            BattleBoundaryContact? contact = null, decimal? localOffset = null,
            ArmorExteriorContactDirection? exteriorDirection = null, double? angle = null)
        {
            Status = status;
            Contact = contact;
            LocalOffset = localOffset;
            ExteriorDirection = exteriorDirection;
            AngleFromNormalDegrees = angle;
        }
    }

    /// <summary>Read-only geometry adapter for the current bastion pose and layout.
    /// No resistance multiplier, reflection, opening policy or damage mutation.
    /// Endpoint/edge touches and collinear contacts remain explicitly unresolved.</summary>
    public static class BattleArmorContactGeometryQuery
    {
        public static BattleArmorContactGeometryResult AssessExterior(BattleParticipant participant,
            BastionHullFace face, BattlePosition start, BattlePosition end) =>
            AssessExterior(participant, face, start, end, false);

        internal static BattleArmorContactGeometryResult AssessExterior(BattleParticipant participant,
            BastionHullFace face, BattlePosition start, BattlePosition end, bool areaSample)
        {
            Validate(participant);
            if (!participant.Bastion.HullMask.IsExteriorFace(face))
                return Reject(BattleArmorContactGeometryStatus.BoundaryUnavailable);
            try
            {
                var boundary = new BattleBastionGeometryTransform(participant).ToBattleSegment(
                    BastionLocalBoundarySegment.FromFace(face));
                bool outward;
                switch (face.Direction)
                {
                    case GridDirection.Up: outward = end.Y > start.Y; break;
                    case GridDirection.Down: outward = end.Y < start.Y; break;
                    case GridDirection.Right:
                        outward = participant.Geometry.Facing == BattleFacing.Right ? end.X > start.X : end.X < start.X;
                        break;
                    case GridDirection.Left:
                        outward = participant.Geometry.Facing == BattleFacing.Right ? end.X < start.X : end.X > start.X;
                        break;
                    default: return Reject(BattleArmorContactGeometryStatus.BoundaryUnavailable);
                }
                return Assess(boundary, start, end, outward ? ArmorExteriorContactDirection.Outward :
                    ArmorExteriorContactDirection.Inward, areaSample);
            }
            catch (ArithmeticException) { return Reject(BattleArmorContactGeometryStatus.GeometryInvalid); }
            catch (ArgumentException) { return Reject(BattleArmorContactGeometryStatus.GeometryInvalid); }
        }

        public static BattleArmorContactGeometryResult AssessPartition(BattleParticipant participant,
            GridBoundarySegment partition, BattlePosition start, BattlePosition end) =>
            AssessPartition(participant, partition, start, end, false);

        internal static BattleArmorContactGeometryResult AssessPartition(BattleParticipant participant,
            GridBoundarySegment partition, BattlePosition start, BattlePosition end, bool areaSample)
        {
            Validate(participant);
            if (!BastionPartitionTopology.IsPartition(participant.Bastion, partition))
                return Reject(BattleArmorContactGeometryStatus.BoundaryUnavailable);
            try
            {
                var boundary = new BattleBastionGeometryTransform(participant).ToBattleSegment(
                    BastionLocalBoundarySegment.FromPartition(partition));
                return Assess(boundary, start, end, null, areaSample);
            }
            catch (ArithmeticException) { return Reject(BattleArmorContactGeometryStatus.GeometryInvalid); }
            catch (ArgumentException) { return Reject(BattleArmorContactGeometryStatus.GeometryInvalid); }
        }

        private static BattleArmorContactGeometryResult Assess(BattleBoundarySegment boundary,
            BattlePosition start, BattlePosition end, ArmorExteriorContactDirection? direction, bool areaSample)
        {
            if (!BattleBoundaryIntersection.TryIntersect(start, end, boundary, out var contact))
                return Reject(BattleArmorContactGeometryStatus.NoContact);
            bool vertical = boundary.Start.X == boundary.End.X;
            // Only a terminal point strictly inside a boundary with nonzero
            // normal movement is an area hit. No extension of the sample path.
            bool areaEndpoint = areaSample && contact.Kind == BattleBoundaryContactKind.Touch &&
                contact.EntryFraction == 1m && contact.ExitFraction == 1m &&
                (vertical ? start.X != end.X : start.Y != end.Y) &&
                contact.EntryPoint != boundary.Start && contact.EntryPoint != boundary.End;
            if (contact.Kind != BattleBoundaryContactKind.Crossing && !areaEndpoint)
                return new BattleArmorContactGeometryResult(BattleArmorContactGeometryStatus.NonCrossingContact, contact);

            // Preserve local endpoint order, including a mirrored horizontal face.
            decimal a = vertical ? boundary.Start.Y : boundary.Start.X;
            decimal b = vertical ? boundary.End.Y : boundary.End.X;
            decimal point = vertical ? contact.EntryPoint.Y : contact.EntryPoint.X;
            decimal offset = (point - a) / (b - a);
            if (offset <= 0m || offset >= 1m)
                return Reject(BattleArmorContactGeometryStatus.GeometryInvalid);

            double dx = Math.Abs(Difference(end.X, start.X));
            double dy = Math.Abs(Difference(end.Y, start.Y));
            double normal = vertical ? dx : dy;
            double tangent = vertical ? dy : dx;
            double angle = Math.Atan2(tangent, normal) * (180d / Math.PI);
            // Never turn a crossing into a rounded grazing contact silently.
            if (normal <= 0d || angle >= 90d)
                return Reject(BattleArmorContactGeometryStatus.GeometryInvalid);
            return new BattleArmorContactGeometryResult(BattleArmorContactGeometryStatus.Resolved,
                contact, offset, direction, angle);
        }

        private static double Difference(decimal left, decimal right) =>
            (left >= 0m) == (right >= 0m) ? (double)(left - right) : (double)left - (double)right;

        private static void Validate(BattleParticipant participant)
        {
            if (participant == null)
                throw new ArgumentNullException(nameof(participant));
            if (participant.Bastion == null || !participant.HasGeometry)
                throw new ArgumentException("A bastion with battle geometry is required.", nameof(participant));
        }

        private static BattleArmorContactGeometryResult Reject(BattleArmorContactGeometryStatus status) =>
            new BattleArmorContactGeometryResult(status);
    }
}
