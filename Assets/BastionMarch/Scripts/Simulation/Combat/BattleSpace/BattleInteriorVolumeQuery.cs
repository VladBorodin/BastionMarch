using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleInteriorGeometryStatus
    {
        Complete,
        UnsupportedParticipant,
        PoseUnavailable,
        GeometryUnavailable
    }

    public enum BattleInteriorContactKind
    {
        InteriorSpan,
        BoundaryOnly,
        PointInside
    }

    /// <summary>One geometric region: a whole module or one unoccupied hull
    /// cell. Anchor identifies the local placement, not a second damage target.
    /// A positive interior span is not proof of access through protection.</summary>
    public sealed class BattleInteriorVolumeContact
    {
        public Guid ParticipantId { get; }
        public Guid? ModuleId { get; }
        public GridPosition Anchor { get; }
        public GridSize Size { get; }
        public BattleBounds Bounds { get; }
        public decimal EntryFraction { get; }
        public decimal ExitFraction { get; }
        public BattleInteriorContactKind Kind { get; }
        public bool IsEmptyCell => !ModuleId.HasValue;

        internal BattleInteriorVolumeContact(Guid participantId, Guid? moduleId, GridPosition anchor,
            GridSize size, BattleBounds bounds, decimal entry, decimal exit, BattleInteriorContactKind kind)
        {
            ParticipantId = participantId;
            ModuleId = moduleId;
            Anchor = anchor;
            Size = size;
            Bounds = bounds;
            EntryFraction = entry;
            ExitFraction = exit;
            Kind = kind;
        }
    }

    /// <summary>Immutable geometric candidates in a supplied pose. These are
    /// not committed contacts; no protection or damage state is read or changed.</summary>
    public sealed class BattleInteriorVolumeGeometry
    {
        public Guid ParticipantId { get; }
        public BattlePosition Start { get; }
        public BattlePosition End { get; }
        public BattleInteriorGeometryStatus Status { get; }
        public bool IsComplete => Status == BattleInteriorGeometryStatus.Complete;
        public IReadOnlyList<BattleInteriorVolumeContact> Contacts { get; }

        internal BattleInteriorVolumeGeometry(Guid participantId, BattlePosition start, BattlePosition end,
            BattleInteriorGeometryStatus status, IEnumerable<BattleInteriorVolumeContact> contacts)
        {
            ParticipantId = participantId;
            Start = start;
            End = end;
            Status = status;
            // Stable presentation only, not a priority for coincident regions.
            Contacts = Array.AsReadOnly(contacts.OrderBy(item => item.EntryFraction)
                .ThenBy(item => item.ExitFraction).ThenBy(item => item.Anchor.Deck)
                .ThenBy(item => item.Anchor.X).ToArray());
        }
    }

    /// <summary>Finite segment against the actual interior layout. A module is
    /// a single rectangular volume even when it occupies several cells; cells
    /// missing from the hull mask are not empty compartments. Geometry is
    /// independent of the selected target and of the module's technical state.
    /// Does not grant passage through any hull, shield, partition or opening.</summary>
    public static class BattleInteriorVolumeQuery
    {
        public static BattleInteriorVolumeGeometry Assess(BattleParticipant participant,
            BattlePosition start, BattlePosition end)
        {
            if (participant == null)
                throw new ArgumentNullException(nameof(participant));
            BattleInteriorVolumeGeometry Empty(BattleInteriorGeometryStatus status) =>
                new BattleInteriorVolumeGeometry(participant.Id, start, end, status,
                    Array.Empty<BattleInteriorVolumeContact>());
            if (participant.Bastion == null)
                return Empty(BattleInteriorGeometryStatus.UnsupportedParticipant);
            if (!participant.HasGeometry)
                return Empty(BattleInteriorGeometryStatus.PoseUnavailable);

            var contacts = new List<BattleInteriorVolumeContact>();
            try
            {
                foreach (var volume in EnumerateVolumes(participant))
                    if (TryClip(start, end, volume.Bounds, out var entry, out var exit, out var kind))
                        contacts.Add(new BattleInteriorVolumeContact(participant.Id, volume.ModuleId,
                            volume.Anchor, volume.Size, volume.Bounds, entry, exit, kind));
            }
            catch (ArithmeticException)
            {
                return Empty(BattleInteriorGeometryStatus.GeometryUnavailable);
            }
            catch (ArgumentException)
            {
                return Empty(BattleInteriorGeometryStatus.GeometryUnavailable);
            }
            return new BattleInteriorVolumeGeometry(participant.Id, start, end,
                BattleInteriorGeometryStatus.Complete, contacts);
        }

        // Both directed and area queries use the same actual layout footprints.
        // Callers validate pose and discard partial results on geometry failure.
        internal static IEnumerable<(Guid? ModuleId, GridPosition Anchor, GridSize Size, BattleBounds Bounds)>
            EnumerateVolumes(BattleParticipant participant)
        {
            var bastion = participant.Bastion;
            var transform = new BattleBastionGeometryTransform(participant);
            BattleBounds Bounds(GridPosition anchor, GridSize size) =>
                transform.ToBattleBounds(new BastionAttachmentLocalBounds(anchor.X, anchor.Deck,
                    (decimal)anchor.X + size.Width, (decimal)anchor.Deck + size.Height));

            foreach (var module in bastion.Modules)
                yield return (module.Id, module.Position, module.Definition.Size,
                    Bounds(module.Position, module.Definition.Size));
            foreach (var cell in bastion.HullMask.EnumerateCells())
                if (!bastion.TryGetModuleAt(cell, out _))
                {
                    var size = new GridSize(1, 1);
                    yield return (null, cell, size, Bounds(cell, size));
                }
        }

        private static bool TryClip(BattlePosition start, BattlePosition end, BattleBounds bounds,
            out decimal entry, out decimal exit, out BattleInteriorContactKind kind)
        {
            entry = 0m;
            exit = 0m;
            kind = BattleInteriorContactKind.BoundaryOnly;
            if (start == end)
            {
                if (!bounds.Contains(start))
                    return false;
                if (start.X > bounds.Min.X && start.X < bounds.Max.X &&
                    start.Y > bounds.Min.Y && start.Y < bounds.Max.Y)
                    kind = BattleInteriorContactKind.PointInside;
                return true;
            }

            exit = 1m;
            if (!ClipAxis(start.X, end.X, bounds.Min.X, bounds.Max.X, ref entry, ref exit) ||
                !ClipAxis(start.Y, end.Y, bounds.Min.Y, bounds.Max.Y, ref entry, ref exit))
                return false;
            // A segment lying on any face does not enter the open interior.
            bool onFace = (start.X == end.X && (start.X == bounds.Min.X || start.X == bounds.Max.X)) ||
                (start.Y == end.Y && (start.Y == bounds.Min.Y || start.Y == bounds.Max.Y));
            if (entry < exit && !onFace)
                kind = BattleInteriorContactKind.InteriorSpan;
            return true;
        }

        private static bool ClipAxis(decimal start, decimal end, decimal min, decimal max,
            ref decimal entry, ref decimal exit)
        {
            if ((start < min && end < min) || (start > max && end > max))
                return false;
            if (start == end)
                return true;
            if (start < min)
                entry = Math.Max(entry, Fraction(start, end, min));
            else if (start > max)
                entry = Math.Max(entry, Fraction(start, end, max));
            if (end < min)
                exit = Math.Min(exit, Fraction(start, end, min));
            else if (end > max)
                exit = Math.Min(exit, Fraction(start, end, max));
            return entry <= exit;
        }

        private static decimal Fraction(decimal start, decimal end, decimal coordinate)
        {
            if (coordinate == start) return 0m;
            if (coordinate == end) return 1m;
            decimal fraction = (coordinate - start) / (end - start);
            if (fraction <= 0m || fraction >= 1m)
                throw new ArithmeticException("Interior fraction cannot be represented.");
            return fraction;
        }
    }
}
