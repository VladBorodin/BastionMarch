using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleAreaSampleStatus
    {
        NoUnits,
        Absorbed,
        ResidualUnresolved,
        PathUnavailable,
        BudgetUnavailable,
        UnsupportedContact,
        ShieldContactUnresolved,
        ArmorContactUnresolved
    }

    /// <summary>Committed protection contacts for one allocated game sample. The
    /// remaining units are diagnostic only, never a new independent effect.</summary>
    public sealed class BattleAreaSampleResolution
    {
        public BattleAreaPropagationSample Sample { get; }
        public BattleAreaSampleStatus Status { get; }
        public IReadOnlyList<BattleShieldContactAssessment> ShieldContacts { get; }
        public IReadOnlyList<BattleArmorBoundaryContactAssessment> ArmorContacts { get; }
        public long ShieldAbsorbedUnits => ShieldContacts.Sum(item => item.IncomingUnits - item.ResidualUnits.Value);
        public long ArmorAbsorbedUnits => ArmorContacts.Sum(item => item.IncomingUnits - item.ResidualUnits.Value);
        public long RemainingUnits { get; }
        public long AbsorbedUnits => Sample.AllocatedUnits - RemainingUnits;
        public BattleDeliveryPathContact BlockedContact { get; }

        internal BattleAreaSampleResolution(BattleAreaPropagationSample sample, BattleAreaSampleStatus status,
            IEnumerable<BattleShieldContactAssessment> contacts,
            IEnumerable<BattleArmorBoundaryContactAssessment> armorContacts,
            long remaining, BattleDeliveryPathContact blocked = null)
        {
            Sample = sample;
            Status = status;
            ShieldContacts = Array.AsReadOnly(contacts.ToArray());
            ArmorContacts = Array.AsReadOnly(armorContacts.ToArray());
            RemainingUnits = remaining;
            BlockedContact = blocked;
        }
    }

    /// <summary>One phase-owned resolution of the protection portion of a released
    /// area effect. Unresolved units include unassigned allocation and every
    /// unabsorbed sample. They are not authorization for later replay.</summary>
    public sealed class BattleAreaProtectionResolution
    {
        public BattleAreaPropagationPlan Plan { get; }
        public IReadOnlyList<BattleAreaSampleResolution> Samples { get; }
        public long AbsorbedUnits { get; }
        public long ShieldAbsorbedUnits => Samples.Sum(item => item.ShieldAbsorbedUnits);
        public long ArmorAbsorbedUnits => Samples.Sum(item => item.ArmorAbsorbedUnits);
        public long UnresolvedUnits => Plan.Geometry.Effect.ExplosiveUnits - AbsorbedUnits;

        internal BattleAreaProtectionResolution(BattleAreaPropagationPlan plan,
            IEnumerable<BattleAreaSampleResolution> samples)
        {
            Plan = plan;
            Samples = Array.AsReadOnly(samples.ToArray());
            AbsorbedUnits = Samples.Sum(item => item.AbsorbedUnits);
        }
    }

    // First slice: use the allocated shares in stable sample order, applying
    // explicitly ordered field and armor contacts. No interior volume effect yet.
    // Same field on multiple samples shares the real charge, not a copied field.
    internal static class BattleAreaProtectionResolver
    {
        internal static BattleAreaProtectionResolution Resolve(BattleAreaPropagationPlan plan, BattleSpace pose,
            BattleTimeSnapshot time, IReadOnlyDictionary<Guid, PhaseGridEnergyBudget> budgets,
            IReadOnlyDictionary<Guid, BastionTurnSession> sessions)
        {
            return new BattleAreaProtectionResolution(plan, plan.Status == BattleAreaPropagationStatus.Planned
                ? plan.Samples.Select(sample => ResolveSample(plan, sample, pose, time, budgets, sessions))
                : Enumerable.Empty<BattleAreaSampleResolution>());
        }

        private static BattleAreaSampleResolution ResolveSample(BattleAreaPropagationPlan plan,
            BattleAreaPropagationSample sample, BattleSpace pose, BattleTimeSnapshot time,
            IReadOnlyDictionary<Guid, PhaseGridEnergyBudget> budgets,
            IReadOnlyDictionary<Guid, BastionTurnSession> sessions)
        {
            var contacts = new List<BattleShieldContactAssessment>();
            var armorContacts = new List<BattleArmorBoundaryContactAssessment>();
            long remaining = sample.AllocatedUnits;
            var center = plan.Geometry.Effect.Position;
            BattleAreaSampleResolution Result(BattleAreaSampleStatus status, BattleDeliveryPathContact blocked = null) =>
                new BattleAreaSampleResolution(sample, status, contacts, armorContacts, remaining, blocked);

            if (remaining == 0L)
                return Result(BattleAreaSampleStatus.NoUnits);
            if (!sample.IsAtOrigin && !sample.PathOrder.IsComplete)
                return Result(BattleAreaSampleStatus.PathUnavailable);

            bool HasBudget(Guid id) => pose.TryGetParticipant(id, out var participant) &&
                participant.Bastion != null && sessions.TryGetValue(id, out var session) &&
                ReferenceEquals(session.Bastion, participant.Bastion) && budgets.TryGetValue(id, out var budget) &&
                budget != null && !budget.IsClosed && participant.Bastion.OwnsPhaseGridEnergyBudget(budget) &&
                budget.TurnNumber == time.TurnNumber && budget.ActionPhase == time.CurrentActionPhase.Value;

            bool Apply(Guid id, Guid moduleId, int index)
            {
                if (!pose.TryGetParticipant(id, out var participant))
                    throw new InvalidOperationException("Area contact participant disappeared.");
                var assessment = sessions[id].ResolveBattleShieldContact(participant, moduleId, budgets[id],
                    center, sample.Position, index, ArmorDirectedImpactKind.Kinetic, remaining, areaSample: true);
                if (!assessment.IsResolved || assessment.Status == BattleShieldContactStatus.NoContact)
                    return false;
                contacts.Add(assessment);
                remaining = assessment.ResidualUnits.Value;
                return true;
            }

            if (sample.IsAtOrigin)
            {
                // A zero-length sample is a point contact, not a traversal.
                // Refuse ambiguous multiple boundaries or mixed solid contacts.
                if (sample.Candidates.Count != 1 || sample.Candidates[0].Kind != BattleAreaCandidateKind.ShieldBoundary)
                    return Result(BattleAreaSampleStatus.UnsupportedContact);
                var candidate = sample.Candidates[0];
                if (!HasBudget(candidate.ParticipantId))
                    return Result(BattleAreaSampleStatus.BudgetUnavailable);
                if (!Apply(candidate.ParticipantId, candidate.ShieldModuleId.Value, candidate.RegionIndex.Value))
                    return Result(BattleAreaSampleStatus.ShieldContactUnresolved);
            }
            else
            {
                // A missing budget must not authorize even an earlier mutation
                // on this sample. The complete plan is not a rollback token.
                foreach (var contact in sample.PathOrder.OrderedPrefix.Where(item => item.ProtectionContact?.ShieldContact != null))
                    if (!HasBudget(contact.ParticipantId))
                        return Result(BattleAreaSampleStatus.BudgetUnavailable, contact);
                foreach (var contact in sample.PathOrder.OrderedPrefix)
                {
                    var shield = contact.ProtectionContact?.ShieldContact;
                    if (shield != null)
                    {
                        if (shield.Contacts.Count != 1 || !Apply(contact.ParticipantId, shield.ModuleId, shield.Contacts[0].BoundaryIndex))
                            return Result(BattleAreaSampleStatus.ShieldContactUnresolved, contact);
                    }
                    else
                    {
                        var boundary = contact.ProtectionContact?.BastionContact?.BoundaryContact;
                        if (boundary == null)
                            return Result(BattleAreaSampleStatus.UnsupportedContact, contact);
                        if (!pose.TryGetParticipant(contact.ParticipantId, out var participant))
                            throw new InvalidOperationException("Area armor participant disappeared.");
                        // Prototype area resistance policy: use the existing kinetic
                        // layer resistance, without converting the sample into a launch.
                        var assessment = boundary.ExteriorFace.HasValue
                            ? BattleArmorBoundaryDamageResolver.ResolveAreaExterior(participant, boundary.ExteriorFace.Value,
                                center, sample.Position, remaining)
                            : BattleArmorBoundaryDamageResolver.ResolveAreaPartition(participant, boundary.Partition.Value,
                                center, sample.Position, remaining);
                        if (!assessment.IsResolved)
                            return Result(BattleAreaSampleStatus.ArmorContactUnresolved, contact);
                        armorContacts.Add(assessment);
                        remaining = assessment.ResidualUnits.Value;
                    }
                    if (remaining == 0L)
                        break;
                }
            }
            return Result(remaining == 0L ? BattleAreaSampleStatus.Absorbed : BattleAreaSampleStatus.ResidualUnresolved);
        }
    }
}
