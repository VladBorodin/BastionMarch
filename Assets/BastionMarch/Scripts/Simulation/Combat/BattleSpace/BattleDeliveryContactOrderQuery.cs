using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleDeliveryContactOrderStatus
    {
        Ordered,
        GeometryUnavailable,
        AmbiguousOrder
    }

    /// <summary>Read-only ordering of entry events, not an impact journal.
    /// A prefix before an ambiguous group is diagnostic and does not authorize
    /// a mutation. No contact eligibility or interval traversal is implied.</summary>
    public sealed class BattleDeliveryContactOrder
    {
        public BattleDeliveryPathGeometry Geometry { get; }
        public BattleDeliveryContactOrderStatus Status { get; }
        public bool IsComplete => Status == BattleDeliveryContactOrderStatus.Ordered;
        public IReadOnlyList<BattleDeliveryPathContact> OrderedPrefix { get; }
        public BattleDeliveryPathContactGroup BlockedGroup { get; }

        internal BattleDeliveryContactOrder(BattleDeliveryPathGeometry geometry,
            BattleDeliveryContactOrderStatus status, IEnumerable<BattleDeliveryPathContact> prefix,
            BattleDeliveryPathContactGroup blockedGroup = null)
        {
            Geometry = geometry;
            Status = status;
            OrderedPrefix = Array.AsReadOnly(prefix.ToArray());
            BlockedGroup = blockedGroup;
        }
    }

    /// <summary>Establish the order of entry candidates without inventing a
    /// physical priority from equal double keys. The only approved tie rule
    /// here is the existing stable order of coincident independent shields
    /// belonging to one bastion. Other ties remain explicitly ambiguous.</summary>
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

            foreach (var group in geometry.ContactGroups)
            {
                if (group.Contacts.Count == 1)
                {
                    prefix.Add(group.Contacts[0]);
                    continue;
                }
                if (!AreCoincidentIndependentShields(group))
                    return new BattleDeliveryContactOrder(geometry,
                        BattleDeliveryContactOrderStatus.AmbiguousOrder, prefix, group);

                prefix.AddRange(group.Contacts.OrderBy(item => item.ProtectionContact.ShieldContact.ModuleId));
            }
            return new BattleDeliveryContactOrder(geometry, BattleDeliveryContactOrderStatus.Ordered, prefix);
        }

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
