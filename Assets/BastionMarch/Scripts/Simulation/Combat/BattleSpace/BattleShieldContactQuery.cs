using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleShieldContactStatus
    {
        Assessed,
        Inactive,
        OwnOutgoing,
        NoContact,
        NonCrossingContact,
        GeometryUnavailable,
        BudgetUnavailable,
        Bypassed
    }

    /// <summary>Read-only assessment of one selected field boundary. Only an
    /// explicitly resolved result has a residual. No state or budget is spent.</summary>
    public sealed class BattleShieldContactAssessment
    {
        public BattleShieldGeometryResult Geometry { get; }
        public BattleShieldContactStatus Status { get; }
        public BattleShieldBoundaryContact BoundaryContact { get; }
        public ArmorDirectedImpactKind Kind { get; }
        public long IncomingUnits { get; }
        public ShieldDirectedContactResult Protection { get; }
        public bool IsResolved => Status == BattleShieldContactStatus.Assessed ||
            Status == BattleShieldContactStatus.Inactive || Status == BattleShieldContactStatus.OwnOutgoing ||
            Status == BattleShieldContactStatus.NoContact || Status == BattleShieldContactStatus.Bypassed;
        public long? ResidualUnits => IsResolved ? (Protection?.ResidualUnits ?? IncomingUnits) : (long?)null;

        internal BattleShieldContactAssessment(BattleShieldGeometryResult geometry,
            BattleShieldContactStatus status, BattleShieldBoundaryContact contact,
            ArmorDirectedImpactKind kind, long incomingUnits, ShieldDirectedContactResult protection = null)
        {
            Geometry = geometry;
            Status = status;
            BoundaryContact = contact;
            Kind = kind;
            IncomingUnits = incomingUnits;
            Protection = protection;
        }
    }

    /// <summary>Single selected directed contact; no trajectory ordering or
    /// mutation. The delivery owner supplies the actual source participant ID
    /// (not the target ID or an arbitrary player-supplied synchronization flag).
    /// A valid open budget must belong to the target Bastion.</summary>
    public static class BattleShieldContactQuery
    {
        public static BattleShieldContactAssessment Assess(BattleParticipant participant, Guid moduleId,
            PhaseGridEnergyBudget budget, BattlePosition start, BattlePosition end, int boundaryIndex,
            ArmorDirectedImpactKind kind, long incomingUnits, Guid? sourceParticipantId = null,
            WeaponDeliveryProfile deliveryProfile = null) =>
            AssessCore(participant, moduleId, budget, start, end, boundaryIndex, kind, incomingUnits,
                sourceParticipantId, deliveryProfile, false);

        // Area samples have no launch exemptions or payload reaction. For the
        // first slice they use the existing kinetic charge price as a game rule.
        internal static BattleShieldContactAssessment AssessArea(BattleParticipant participant, Guid moduleId,
            PhaseGridEnergyBudget budget, BattlePosition start, BattlePosition end, int boundaryIndex,
            long incomingUnits) => AssessCore(participant, moduleId, budget, start, end, boundaryIndex,
                ArmorDirectedImpactKind.Kinetic, incomingUnits, null, null, true);

        private static BattleShieldContactAssessment AssessCore(BattleParticipant participant, Guid moduleId,
            PhaseGridEnergyBudget budget, BattlePosition start, BattlePosition end, int boundaryIndex,
            ArmorDirectedImpactKind kind, long incomingUnits, Guid? sourceParticipantId,
            WeaponDeliveryProfile deliveryProfile, bool areaSample)
        {
            if (kind != ArmorDirectedImpactKind.Kinetic && kind != ArmorDirectedImpactKind.Thermal)
                throw new ArgumentOutOfRangeException(nameof(kind));
            if (incomingUnits < 0)
                throw new ArgumentOutOfRangeException(nameof(incomingUnits));
            if (boundaryIndex < 0)
                throw new ArgumentOutOfRangeException(nameof(boundaryIndex));

            var geometry = BattleShieldGeometryQuery.Assess(participant, moduleId, start, end);
            if (geometry.Shield == null || participant.Bastion == null ||
                !participant.Bastion.TryGetModule(moduleId, out var module))
                return Result(geometry, BattleShieldContactStatus.GeometryUnavailable, null, kind, incomingUnits);
            if (budget == null || budget.IsClosed || !participant.Bastion.OwnsPhaseGridEnergyBudget(budget))
                return Result(geometry, BattleShieldContactStatus.BudgetUnavailable, null, kind, incomingUnits);

            var contact = geometry.Contacts.FirstOrDefault(item => item.BoundaryIndex == boundaryIndex);
            if (!geometry.Shield.IsFieldActive(module.HasShieldMaintenancePower(budget)))
                return Result(geometry, BattleShieldContactStatus.Inactive, contact, kind, incomingUnits);
            if (geometry.Status != BattleShieldGeometryStatus.Captured || boundaryIndex >= geometry.Boundaries.Count)
                return Result(geometry, BattleShieldContactStatus.GeometryUnavailable, null, kind, incomingUnits);
            if (contact == null)
                return Result(geometry, BattleShieldContactStatus.NoContact, null, kind, incomingUnits);
            // The profile is supplied by the actual delivery owner. A bypass
            // never needs to resolve an ambiguous edge into an absorbing hit.
            if (deliveryProfile?.BypassesShields == true)
                return Result(geometry, BattleShieldContactStatus.Bypassed, contact, kind, incomingUnits);
            // An area sample can start or end on one field boundary. A corner
            // or collinear interval is not silently converted to a single hit.
            bool areaEndpoint = areaSample && contact.Contact.Kind == BattleBoundaryContactKind.Touch &&
                (contact.Contact.EntryFraction == 0m || contact.Contact.EntryFraction == 1m) &&
                geometry.Contacts.Count(item => item.Contact.EntryFraction == contact.Contact.EntryFraction) == 1;
            if (contact.Contact.Kind != BattleBoundaryContactKind.Crossing && !areaEndpoint)
                return Result(geometry, BattleShieldContactStatus.NonCrossingContact, contact, kind, incomingUnits);

            if (sourceParticipantId == participant.Id && IsOutward(participant, geometry.Shield, boundaryIndex, start, end))
                return Result(geometry, BattleShieldContactStatus.OwnOutgoing, contact, kind, incomingUnits);

            var protection = ShieldFieldCalculator.AssessContact(geometry.Shield.Field, true, kind, incomingUnits);
            return new BattleShieldContactAssessment(geometry, BattleShieldContactStatus.Assessed,
                contact, kind, incomingUnits, protection);
        }

        private static bool IsOutward(BattleParticipant participant, ShieldModuleState shield,
            int boundaryIndex, BattlePosition start, BattlePosition end)
        {
            // Global geometry order is bottom, local right, top, local left.
            // Local geometry has exactly one boundary with the chosen direction.
            GridDirection direction;
            if (shield.Mode == ShieldCoverageMode.Local)
                direction = shield.Direction.Value;
            else
            {
                switch (boundaryIndex)
                {
                    case 0: direction = GridDirection.Down; break;
                    case 1: direction = GridDirection.Right; break;
                    case 2: direction = GridDirection.Up; break;
                    case 3: direction = GridDirection.Left; break;
                    default: throw new InvalidOperationException("Unknown global shield boundary.");
                }
            }
            switch (direction)
            {
                case GridDirection.Up: return end.Y > start.Y;
                case GridDirection.Down: return end.Y < start.Y;
                case GridDirection.Right: return participant.Geometry.Facing == BattleFacing.Right
                    ? end.X > start.X : end.X < start.X;
                case GridDirection.Left: return participant.Geometry.Facing == BattleFacing.Right
                    ? end.X < start.X : end.X > start.X;
                default: throw new InvalidOperationException("Unknown shield direction.");
            }
        }

        private static BattleShieldContactAssessment Result(BattleShieldGeometryResult geometry,
            BattleShieldContactStatus status, BattleShieldBoundaryContact contact,
            ArmorDirectedImpactKind kind, long incomingUnits) =>
            new BattleShieldContactAssessment(geometry, status, contact, kind, incomingUnits);
    }
}
