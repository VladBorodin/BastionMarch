using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleAreaGeometryStatus
    {
        Complete,
        RadiusMissing,
        GeometryUnavailable
    }

    public enum BattleAreaCandidateKind
    {
        ShieldBoundary,
        HullFace,
        Partition,
        ExteriorAttachment,
        SmallParticipantEnvelope
    }

    /// <summary>One region within the closed game-space circle. No proof of
    /// visibility, reachability, active protection, or damage. A field's several
    /// boundaries share a module; an attachment's several regions share an Id.</summary>
    public sealed class BattleAreaContactCandidate
    {
        public Guid ParticipantId { get; }
        public BattleAreaCandidateKind Kind { get; }
        public BattlePosition ClosestPoint { get; }
        public double Distance { get; }
        public BattleBoundarySegment? Boundary { get; }
        public BattleBounds? Bounds { get; }
        public Guid? ShieldModuleId { get; }
        public BastionHullFace? HullFace { get; }
        public GridBoundarySegment? Partition { get; }
        public Guid? AttachmentId { get; }
        // Index in the shield's boundaries or the attachment's ContactBounds.
        public int? RegionIndex { get; }

        internal BattleAreaContactCandidate(Guid participantId, BattleAreaCandidateKind kind,
            BattlePosition point, double distance, BattleBoundarySegment? boundary = null,
            BattleBounds? bounds = null, Guid? shieldModuleId = null, BastionHullFace? hullFace = null,
            GridBoundarySegment? partition = null, Guid? attachmentId = null, int? regionIndex = null)
        {
            ParticipantId = participantId;
            Kind = kind;
            ClosestPoint = point;
            Distance = distance;
            Boundary = boundary;
            Bounds = bounds;
            ShieldModuleId = shieldModuleId;
            HullFace = hullFace;
            Partition = partition;
            AttachmentId = attachmentId;
            RegionIndex = regionIndex;
        }
    }

    /// <summary>Immutable geometric candidates for one released effect. Even
    /// a complete result does not authorize applying its full units to every
    /// region. On incomplete geometry all retained candidates are diagnostic.
    /// Candidates describe the captured layout, not later changes to live
    /// participants. Public propagation queries recapture them for the given space.</summary>
    public sealed class BattleAreaEffectGeometry
    {
        public BattleReleasedAreaEffect Effect { get; }
        public BattleAreaGeometryStatus Status { get; }
        public bool IsComplete => Status == BattleAreaGeometryStatus.Complete;
        public IReadOnlyList<BattleAreaContactCandidate> Candidates { get; }
        public IReadOnlyList<Guid> UnresolvedParticipantIds { get; }

        internal BattleAreaEffectGeometry(BattleReleasedAreaEffect effect, BattleAreaGeometryStatus status,
            IEnumerable<BattleAreaContactCandidate> candidates, IEnumerable<Guid> unresolved)
        {
            Effect = effect;
            Status = status;
            Candidates = Array.AsReadOnly(candidates.OrderBy(item => item.Distance)
                .ThenBy(item => item.ParticipantId).ToArray());
            UnresolvedParticipantIds = Array.AsReadOnly(unresolved.OrderBy(id => id).ToArray());
        }
    }

    /// <summary>Pure circular area candidate query. Use actual world regions,
    /// not a selected target, side, sprite, mounting zone or fire-only region.
    /// Distance uses the existing BattlePosition game-space distance convention;
    /// ordering by distance is diagnostic, not an area traversal priority.</summary>
    public static class BattleAreaGeometryQuery
    {
        public static BattleAreaEffectGeometry Assess(BattleSpace space, BattleReleasedAreaEffect effect)
        {
            if (space == null)
                throw new ArgumentNullException(nameof(space));
            if (effect == null)
                throw new ArgumentNullException(nameof(effect));
            var candidates = new List<BattleAreaContactCandidate>();
            var unresolved = new List<Guid>();
            if (!effect.Radius.HasValue)
                return new BattleAreaEffectGeometry(effect, BattleAreaGeometryStatus.RadiusMissing, candidates, unresolved);

            foreach (var participant in space.Participants.OrderBy(item => item.Id))
            {
                // Do not publish a partially captured participant as complete.
                var local = new List<BattleAreaContactCandidate>();
                if (TryCapture(participant, effect.Position, (double)effect.Radius.Value, local))
                    candidates.AddRange(local);
                else
                    unresolved.Add(participant.Id);
            }
            return new BattleAreaEffectGeometry(effect, unresolved.Count == 0
                ? BattleAreaGeometryStatus.Complete : BattleAreaGeometryStatus.GeometryUnavailable, candidates, unresolved);
        }

        private static bool TryCapture(BattleParticipant participant, BattlePosition center, double radius,
            List<BattleAreaContactCandidate> candidates)
        {
            if (!participant.HasGeometry)
                return false;
            void Add(BattleAreaCandidateKind kind, BattleBoundarySegment? boundary = null,
                BattleBounds? bounds = null, Guid? shieldModuleId = null, BastionHullFace? face = null,
                GridBoundarySegment? partition = null, Guid? attachmentId = null, int? index = null)
            {
                BattlePosition a = boundary.HasValue ? boundary.Value.Start : bounds.Value.Min;
                BattlePosition b = boundary.HasValue ? boundary.Value.End : bounds.Value.Max;
                var point = new BattlePosition(Clamp(center.X, a.X, b.X), Clamp(center.Y, a.Y, b.Y));
                double distance = center.DistanceTo(point);
                if (distance <= radius)
                    candidates.Add(new BattleAreaContactCandidate(participant.Id, kind, point, distance,
                        boundary, bounds, shieldModuleId, face, partition, attachmentId, index));
            }

            try
            {
                if (participant.Bastion == null)
                {
                    if (!BattleEnvelopeContactQuery.TryGetEnvelope(participant, out var bounds))
                        return false;
                    Add(BattleAreaCandidateKind.SmallParticipantEnvelope, bounds: bounds);
                    return true;
                }

                var bastion = participant.Bastion;
                var transform = new BattleBastionGeometryTransform(participant);
                // Do not gate configured fields on the base hull envelope.
                foreach (var module in bastion.Modules.Where(item => item.Shield != null).OrderBy(item => item.Id))
                {
                    var field = BattleShieldGeometryQuery.Capture(participant, module.Id);
                    if (field.Status == BattleShieldGeometryStatus.Unconfigured)
                        continue;
                    if (field.Status != BattleShieldGeometryStatus.Captured)
                        return false;
                    for (int i = 0; i < field.Boundaries.Count; i++)
                        Add(BattleAreaCandidateKind.ShieldBoundary, boundary: field.Boundaries[i],
                            shieldModuleId: module.Id, index: i);
                }
                foreach (var face in bastion.HullMask.EnumerateExteriorFaces())
                    Add(BattleAreaCandidateKind.HullFace,
                        boundary: transform.ToBattleSegment(BastionLocalBoundarySegment.FromFace(face)), face: face);
                foreach (var partition in BastionPartitionTopology.Capture(bastion))
                    Add(BattleAreaCandidateKind.Partition,
                        boundary: transform.ToBattleSegment(BastionLocalBoundarySegment.FromPartition(partition)), partition: partition);
                foreach (var attachment in bastion.ExteriorAttachments.OrderBy(item => item.Id))
                    for (int i = 0; i < attachment.ContactBounds.Count; i++)
                        Add(BattleAreaCandidateKind.ExteriorAttachment, bounds: transform.ToBattleBounds(attachment.ContactBounds[i]),
                            attachmentId: attachment.Id, index: i);
                return true;
            }
            catch (ArithmeticException)
            {
                return false;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private static decimal Clamp(decimal value, decimal a, decimal b) =>
            Math.Max(Math.Min(a, b), Math.Min(Math.Max(a, b), value));
    }
}
