using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleShieldGeometryStatus
    {
        Captured,
        ModuleUnavailable,
        Unconfigured,
        GeometryInvalid
    }

    public sealed class BattleShieldBoundaryContact
    {
        public int BoundaryIndex { get; }
        public BattleBoundaryContact Contact { get; }

        internal BattleShieldBoundaryContact(int boundaryIndex, BattleBoundaryContact contact)
        {
            BoundaryIndex = boundaryIndex;
            Contact = contact;
        }
    }

    /// <summary>Configured geometry in the supplied pose, NOT evidence of an
    /// active field. Every boundary shares the charge of the single module.</summary>
    public sealed class BattleShieldGeometryResult
    {
        public Guid ParticipantId { get; }
        public int Plane { get; }
        public Guid ModuleId { get; }
        public ShieldModuleState Shield { get; }
        public BattleShieldGeometryStatus Status { get; }
        public IReadOnlyList<BattleBoundarySegment> Boundaries { get; }
        public IReadOnlyList<BattleShieldBoundaryContact> Contacts { get; }

        internal BattleShieldGeometryResult(BattleParticipant participant, Guid moduleId,
            ShieldModuleState shield, BattleShieldGeometryStatus status,
            IEnumerable<BattleBoundarySegment> boundaries = null,
            IEnumerable<BattleShieldBoundaryContact> contacts = null)
        {
            ParticipantId = participant.Id;
            Plane = participant.Plane;
            ModuleId = moduleId;
            Shield = shield;
            Status = status;
            Boundaries = Array.AsReadOnly((boundaries ?? Array.Empty<BattleBoundarySegment>()).ToArray());
            Contacts = Array.AsReadOnly((contacts ?? Array.Empty<BattleShieldBoundaryContact>()).ToArray());
        }
    }

    /// <summary>Read-only geometry for one installed shield, independent of
    /// phase allocation, interception eligibility and actual damage resolution.</summary>
    public static class BattleShieldGeometryQuery
    {
        // Prototype offset in cell coordinates; not a final visual or balance value.
        public const decimal DefaultClearanceCells = 0.5m;

        public static BattleShieldGeometryResult Assess(BattleParticipant participant,
            Guid moduleId, BattlePosition start, BattlePosition end,
            decimal clearanceCells = DefaultClearanceCells) =>
            AssessCore(participant, moduleId, start, end, clearanceCells, true);

        // Area geometry needs the same configured boundaries without inventing
        // a directed segment or depending on directed intersection precision.
        public static BattleShieldGeometryResult Capture(BattleParticipant participant,
            Guid moduleId, decimal clearanceCells = DefaultClearanceCells) =>
            AssessCore(participant, moduleId, default, default, clearanceCells, false);

        private static BattleShieldGeometryResult AssessCore(BattleParticipant participant,
            Guid moduleId, BattlePosition start, BattlePosition end, decimal clearanceCells, bool captureContacts)
        {
            if (participant == null)
                throw new ArgumentNullException(nameof(participant));
            if (clearanceCells <= 0m)
                throw new ArgumentOutOfRangeException(nameof(clearanceCells));
            if (participant.Bastion == null || !participant.Bastion.TryGetModule(moduleId, out var module) ||
                module.Shield == null)
                return Reject(participant, moduleId, null, BattleShieldGeometryStatus.ModuleUnavailable);
            var shield = module.Shield;
            if (shield.Mode == ShieldCoverageMode.Unconfigured)
                return Reject(participant, moduleId, shield, BattleShieldGeometryStatus.Unconfigured);
            if (!participant.HasGeometry)
                return Reject(participant, moduleId, shield, BattleShieldGeometryStatus.GeometryInvalid);

            try
            {
                var transform = new BattleBastionGeometryTransform(participant);
                BattleBoundarySegment[] boundaries;
                if (shield.Mode == ShieldCoverageMode.Global)
                {
                    decimal left = -clearanceCells, bottom = -clearanceCells;
                    decimal right = participant.Bastion.Width + clearanceCells;
                    decimal top = participant.Bastion.DeckCount + clearanceCells;
                    var a = transform.ToBattlePoint(left, bottom);
                    var b = transform.ToBattlePoint(right, bottom);
                    var c = transform.ToBattlePoint(right, top);
                    var d = transform.ToBattlePoint(left, top);
                    boundaries = new[] { new BattleBoundarySegment(a, b), new BattleBoundarySegment(b, c),
                        new BattleBoundarySegment(c, d), new BattleBoundarySegment(d, a) };
                }
                else if (shield.Mode == ShieldCoverageMode.Local && shield.Direction.HasValue &&
                    shield.Definition.LocalEmitterOffset.HasValue)
                {
                    var offset = shield.Definition.LocalEmitterOffset.Value;
                    var emitter = new GridPosition(checked(module.Position.X + offset.X),
                        checked(module.Position.Deck + offset.Deck));
                    if (!BastionLocalShieldCoverage.TryGetFaces(participant.Bastion.HullMask,
                        emitter, shield.Direction.Value, out var faces))
                        return Reject(participant, moduleId, shield, BattleShieldGeometryStatus.GeometryInvalid);
                    boundaries = new[] { LocalBoundary(transform, faces, shield.Direction.Value, clearanceCells) };
                }
                else
                    return Reject(participant, moduleId, shield, BattleShieldGeometryStatus.GeometryInvalid);

                var contacts = new List<BattleShieldBoundaryContact>();
                for (int i = 0; captureContacts && i < boundaries.Length; i++)
                    if (BattleBoundaryIntersection.TryIntersect(start, end, boundaries[i], out var contact))
                        contacts.Add(new BattleShieldBoundaryContact(i, contact));
                return new BattleShieldGeometryResult(participant, moduleId, shield,
                    BattleShieldGeometryStatus.Captured, boundaries, contacts.OrderBy(item => item.Contact.EntryFraction)
                        .ThenBy(item => item.BoundaryIndex));
            }
            catch (ArithmeticException)
            {
                return Reject(participant, moduleId, shield, BattleShieldGeometryStatus.GeometryInvalid);
            }
            catch (ArgumentException)
            {
                return Reject(participant, moduleId, shield, BattleShieldGeometryStatus.GeometryInvalid);
            }
        }

        private static BattleBoundarySegment LocalBoundary(BattleBastionGeometryTransform transform,
            IReadOnlyList<BastionHullFace> faces, GridDirection direction, decimal clearance)
        {
            // Merge all three faces into ONE segment: cell seams are not field edges.
            var first = faces[0].Cell;
            var last = faces[faces.Count - 1].Cell;
            decimal normal;
            switch (direction)
            {
                case GridDirection.Up:
                case GridDirection.Down:
                    normal = direction == GridDirection.Up ? first.Deck + 1m + clearance : first.Deck - clearance;
                    return new BattleBoundarySegment(transform.ToBattlePoint(first.X, normal),
                        transform.ToBattlePoint(last.X + 1m, normal));
                case GridDirection.Left:
                case GridDirection.Right:
                    normal = direction == GridDirection.Right ? first.X + 1m + clearance : first.X - clearance;
                    return new BattleBoundarySegment(transform.ToBattlePoint(normal, first.Deck),
                        transform.ToBattlePoint(normal, last.Deck + 1m));
                default:
                    throw new ArgumentOutOfRangeException(nameof(direction));
            }
        }

        private static BattleShieldGeometryResult Reject(BattleParticipant participant, Guid moduleId,
            ShieldModuleState shield, BattleShieldGeometryStatus status) =>
            new BattleShieldGeometryResult(participant, moduleId, shield, status);
    }
}
