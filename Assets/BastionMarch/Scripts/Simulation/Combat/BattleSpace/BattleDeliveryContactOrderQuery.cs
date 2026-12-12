using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleDeliveryContactOrderStatus
    {
        Ordered,
        GeometryUnavailable,
        AmbiguousOrder,
        SourcePolicyUnavailable,
        SourceFireObstruction
    }

    /// <summary>Read-only ordering of ordinary entry events, not an impact journal.
    /// Launch annotations remain in Geometry; a pending exit is not a crossing.
    /// A prefix before an unresolved event is not itself a mutation authority.
    /// Only the delivery owner may resolve a prefix bounded by a known obstruction.
    /// No proposed launch history is committed by this query.</summary>
    public sealed class BattleDeliveryContactOrder
    {
        public BattleDeliveryPathGeometry Geometry { get; }
        public BattleDeliveryContactOrderStatus Status { get; }
        public bool IsComplete => Status == BattleDeliveryContactOrderStatus.Ordered;
        public IReadOnlyList<BattleDeliveryPathContact> OrderedPrefix { get; }
        public BattleDeliveryPathContactGroup BlockedGroup { get; }
        // Earliest unpermitted obstruction intervals, when they limit the order.
        // They are not damage candidates or a resolved termination of delivery.
        public IReadOnlyList<BattleExteriorAttachmentContact> BlockingSourceFireObstructions { get; }
        // Exact duplicates of one ordinary equipment contact, not extra hits.
        // Raw obstruction geometry is still retained in Geometry.
        public IReadOnlyList<BattleExteriorAttachmentContact> ReconciledSourceFireObstructions { get; }

        internal BattleDeliveryContactOrder(BattleDeliveryPathGeometry geometry,
            BattleDeliveryContactOrderStatus status, IEnumerable<BattleDeliveryPathContact> prefix,
            BattleDeliveryPathContactGroup blockedGroup = null,
            IEnumerable<BattleExteriorAttachmentContact> blockingSourceFireObstructions = null,
            IEnumerable<BattleExteriorAttachmentContact> reconciledSourceFireObstructions = null)
        {
            Geometry = geometry;
            Status = status;
            OrderedPrefix = Array.AsReadOnly(prefix.ToArray());
            BlockedGroup = blockedGroup;
            BlockingSourceFireObstructions = Array.AsReadOnly((blockingSourceFireObstructions ??
                Array.Empty<BattleExteriorAttachmentContact>()).ToArray());
            ReconciledSourceFireObstructions = Array.AsReadOnly((reconciledSourceFireObstructions ??
                Array.Empty<BattleExteriorAttachmentContact>()).ToArray());
        }
    }

    /// <summary>Establish the order of entry candidates without inventing a
    /// physical priority from equal double keys. The only approved tie rule
    /// here is the existing stable order of coincident independent shields
    /// belonging to one bastion. Other ordinary ties remain ambiguous.
    /// Source permissions remove only their marked events from this order;
    /// fire obstruction intervals limit it without introducing a damage hit.</summary>
    public static class BattleDeliveryContactOrderQuery
    {
        public static BattleDeliveryContactOrder Assess(BattleDeliveryPathGeometry geometry)
        {
            if (geometry == null)
                throw new ArgumentNullException(nameof(geometry));
            var prefix = new List<BattleDeliveryPathContact>();
            if (!geometry.IsComplete)
                return new BattleDeliveryContactOrder(geometry,
                    BattleDeliveryContactOrderStatus.GeometryUnavailable, prefix);

            if (!geometry.IsSourcePolicyComplete)
                return new BattleDeliveryContactOrder(geometry,
                    BattleDeliveryContactOrderStatus.SourcePolicyUnavailable, prefix);

            // The two region lists have independent indices and meanings.
            // Reconcile only an exact rectangle of the same installed attachment,
            // represented by exactly one ordinary contact. Overlap, equal double
            // fractions or an unrelated participant never establish identity.
            var ordinaryAttachments = geometry.Contacts.Where(item =>
                item.LaunchDisposition == BattleDeliveryLaunchDisposition.Ordinary)
                .Select(item => item.ProtectionContact?.BastionContact?.AttachmentContact)
                .Where(item => item != null).ToArray();
            var reconciled = geometry.UnpermittedSourceFireObstructions.Where(obstruction =>
                ordinaryAttachments.Count(contact => SameRegion(contact, obstruction)) == 1).ToArray();
            var obstructions = geometry.UnpermittedSourceFireObstructions
                .Where(item => !reconciled.Contains(item)).ToArray();
            double? firstObstruction = obstructions.Length == 0 ? (double?)null :
                obstructions.Min(item => item.EntryFraction);
            BattleDeliveryContactOrder ObstructionLimit() => new BattleDeliveryContactOrder(geometry,
                BattleDeliveryContactOrderStatus.SourceFireObstruction, prefix,
                blockingSourceFireObstructions: obstructions.Where(item => item.EntryFraction == firstObstruction.Value),
                reconciledSourceFireObstructions: reconciled);

            foreach (var rawGroup in geometry.ContactGroups)
            {
                // Do not process a coincident ordinary event ahead of an
                // obstruction merely because it was enumerated first.
                if (firstObstruction.HasValue && rawGroup.EntryFraction >= firstObstruction.Value)
                    return ObstructionLimit();

                var ordinary = rawGroup.Contacts.Where(item =>
                    item.LaunchDisposition == BattleDeliveryLaunchDisposition.Ordinary).ToArray();
                if (ordinary.Length == 0)
                    continue;
                var group = ordinary.Length == rawGroup.Contacts.Count ? rawGroup :
                    new BattleDeliveryPathContactGroup(rawGroup.EntryFraction, ordinary);
                if (ordinary.Length == 1)
                {
                    prefix.Add(ordinary[0]);
                    continue;
                }
                if (!AreCoincidentIndependentShields(group))
                    return new BattleDeliveryContactOrder(geometry,
                        BattleDeliveryContactOrderStatus.AmbiguousOrder, prefix, group,
                        reconciledSourceFireObstructions: reconciled);

                prefix.AddRange(ordinary.OrderBy(item => item.ProtectionContact.ShieldContact.ModuleId));
            }
            // Obstructions can exist outside every damage/contact envelope.
            if (firstObstruction.HasValue)
                return ObstructionLimit();
            return new BattleDeliveryContactOrder(geometry, BattleDeliveryContactOrderStatus.Ordered, prefix,
                reconciledSourceFireObstructions: reconciled);
        }

        private static bool SameRegion(BattleExteriorAttachmentContact contact, BattleExteriorAttachmentContact obstruction) =>
            contact.ParticipantId == obstruction.ParticipantId && contact.AttachmentId == obstruction.AttachmentId &&
            contact.Bounds.Min == obstruction.Bounds.Min && contact.Bounds.Max == obstruction.Bounds.Max;

        private static bool AreCoincidentIndependentShields(BattleDeliveryPathContactGroup group)
        {
            var first = group.Contacts[0];
            var reference = first.ProtectionContact?.ShieldContact;
            if (reference == null || !reference.IsStrictCrossing)
                return false;

            decimal fraction = reference.EntryFraction;
            var point = reference.Contacts[0].Contact.EntryPoint;
            var modules = new HashSet<Guid>();
            foreach (var item in group.Contacts)
            {
                var shield = item.ProtectionContact?.ShieldContact;
                if (item.ParticipantId != first.ParticipantId || shield == null || !shield.IsStrictCrossing ||
                    shield.EntryFraction != fraction || shield.Contacts[0].Contact.EntryPoint != point ||
                    !modules.Add(shield.ModuleId))
                    return false;
            }
            return true;
        }
    }
}
