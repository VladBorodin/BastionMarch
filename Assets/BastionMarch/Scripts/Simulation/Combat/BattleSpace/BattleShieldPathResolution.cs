using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleShieldPathResolutionStatus
    {
        Completed,
        Stopped,
        BudgetUnavailable,
        GeometryUnavailable,
        UnresolvedContact,
        PayloadReleased
    }

    /// <summary>Journal of the committed prefix of a shield-only path.
    /// An unresolved candidate stops traversal; earlier contacts are not rolled
    /// back. A released payload ends the directed path; its area effect is not executed here.</summary>
    public sealed class BattleShieldPathResolution
    {
        public BattleShieldPathGeometry Geometry { get; }
        public BattleShieldPathResolutionStatus Status { get; }
        public ArmorDirectedImpactKind Kind { get; }
        public long IncomingUnits { get; }
        public long RemainingAfterResolvedPrefix { get; }
        public IReadOnlyList<BattleShieldContactAssessment> ResolvedContacts { get; }
        public BattleShieldPathContact BlockedContact { get; }
        public BattleShieldPayloadAssessment ReleasedPayload { get; }
        public bool IsResolved => Status == BattleShieldPathResolutionStatus.Completed ||
            Status == BattleShieldPathResolutionStatus.Stopped ||
            Status == BattleShieldPathResolutionStatus.PayloadReleased;
        public long? ResidualUnits => IsResolved ? (long?)RemainingAfterResolvedPrefix : null;

        internal BattleShieldPathResolution(BattleShieldPathGeometry geometry,
            BattleShieldPathResolutionStatus status, ArmorDirectedImpactKind kind,
            long incomingUnits, long remaining, IEnumerable<BattleShieldContactAssessment> resolvedContacts,
            BattleShieldPathContact blockedContact = null, BattleShieldPayloadAssessment releasedPayload = null)
        {
            Geometry = geometry;
            Status = status;
            Kind = kind;
            IncomingUnits = incomingUnits;
            RemainingAfterResolvedPrefix = remaining;
            ResolvedContacts = Array.AsReadOnly(resolvedContacts.ToArray());
            BlockedContact = blockedContact;
            ReleasedPayload = releasedPayload;
        }
    }
}
