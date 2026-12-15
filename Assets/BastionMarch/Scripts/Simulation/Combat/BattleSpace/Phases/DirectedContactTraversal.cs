using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Combat
{
    // One phase-local traversal context. It owns neither clocks nor sessions,
    // and retains no contact history between calls.
    internal sealed class DirectedContactTraversal
    {
        internal delegate BattleShieldContactAssessment ShieldContactResolver(BattleParticipant participant,
            Guid moduleId, PhaseGridEnergyBudget budget, BattlePosition start, BattlePosition end,
            int boundaryIndex, ArmorDirectedImpactKind kind, long incomingUnits, Guid? sourceParticipantId,
            WeaponDeliveryProfile deliveryProfile);

        private readonly IReadOnlyDictionary<Guid, Bastion> _bastions;
        private readonly ShieldContactResolver _resolveShieldContact;

        internal DirectedContactTraversal(IReadOnlyDictionary<Guid, Bastion> bastions,
            ShieldContactResolver resolveShieldContact)
        {
            _bastions = bastions;
            _resolveShieldContact = resolveShieldContact;
        }

        // Actual delivery already owns the order and its projected pose. Do not
        // call the scenario entry point or classify the source a second time.
        internal BattleDeliveryImpactResolution ResolveDeliveryImpact(BattleTimeSnapshot expectedTime,
            BattleSpace pose, IReadOnlyDictionary<Guid, PhaseGridEnergyBudget> budgets,
            BattleDeliveryContactOrder order)
        {
            var segment = order.Geometry.Segment;
            var impact = segment.ImpactBefore;
            if (impact == null)
                return new BattleDeliveryImpactResolution(order, BattleDeliveryImpactStatus.ImpactProfileMissing);
            if (!impact.CanResolveIndividually)
                return new BattleDeliveryImpactResolution(order, BattleDeliveryImpactStatus.GroupedImpactUnsupported);
            if (impact.IsDepleted)
                return new BattleDeliveryImpactResolution(order, BattleDeliveryImpactStatus.ImpactDepleted);
            var delivery = segment.Launch.Action.DeliveryProfile;
            bool releasesInside = delivery?.ReleasesPayloadOnInteriorEntry == true;
            bool releasesOnShield = delivery?.ReleasesPayloadOnShieldContact == true;
            // First interior-event slice supports one directed kinetic channel
            // with a separate positive area budget. Mixed profiles remain explicit.
            if (releasesInside && (impact.KineticUnits == 0L || impact.ThermalUnits != 0L || impact.ExplosiveUnits == 0L))
                return new BattleDeliveryImpactResolution(order, BattleDeliveryImpactStatus.ComponentsUnsupported);
            if ((!releasesInside && !releasesOnShield && impact.ExplosiveUnits != 0L) ||
                (releasesOnShield && (impact.ExplosiveUnits == 0L ||
                    (impact.KineticUnits == 0L && impact.ThermalUnits == 0L))))
                return new BattleDeliveryImpactResolution(order, BattleDeliveryImpactStatus.ComponentsUnsupported);

            var kind = impact.KineticUnits > 0 ? ArmorDirectedImpactKind.Kinetic : ArmorDirectedImpactKind.Thermal;
            long incoming = kind == ArmorDirectedImpactKind.Kinetic ? impact.KineticUnits : impact.ThermalUnits;
            var path = ResolveDirectedComponents(expectedTime, pose, budgets, order, kind, incoming,
                delivery, segment.Launch.Action.ImpactProfile, null, segment.Launch.SourceParticipantId,
                kind == ArmorDirectedImpactKind.Kinetic ? impact.ThermalUnits : 0L, out _);
            return new BattleDeliveryImpactResolution(order, BattleDeliveryImpactStatus.DirectedPathProcessed, path);
        }

        internal BattleDirectedPathResolution ResolveDirectedPath(BattleTimeSnapshot expectedTime,
            BattleSpace pose, IReadOnlyDictionary<Guid, PhaseGridEnergyBudget> budgets,
            BattleDeliveryContactOrder order, ArmorDirectedImpactKind kind, long incomingUnits,
            WeaponDeliveryProfile deliveryProfile, WeaponImpactProfile impactProfile,
            ArmorIncidenceProfile incidenceProfile, Guid? sourceParticipantId, out bool traversalStarted) =>
            (BattleDirectedPathResolution)ResolveDirectedComponents(expectedTime, pose, budgets, order,
                kind, incomingUnits, deliveryProfile, impactProfile, incidenceProfile, sourceParticipantId, 0L, out traversalStarted);

        private BattleDirectedComponentsResolution ResolveDirectedComponents(BattleTimeSnapshot expectedTime,
            BattleSpace pose, IReadOnlyDictionary<Guid, PhaseGridEnergyBudget> budgets,
            BattleDeliveryContactOrder order, ArmorDirectedImpactKind primaryKind, long incomingUnits,
            WeaponDeliveryProfile deliveryProfile, WeaponImpactProfile impactProfile,
            ArmorIncidenceProfile incidenceProfile, Guid? sourceParticipantId, long secondaryThermalUnits,
            out bool traversalStarted)
        {
            traversalStarted = false;
            var start = order.Geometry.Start;
            var end = order.Geometry.End;
            var entries = new List<BattleDirectedPathEntry>();
            long kinetic = primaryKind == ArmorDirectedImpactKind.Kinetic ? incomingUnits : 0L;
            long thermal = primaryKind == ArmorDirectedImpactKind.Thermal ? incomingUnits : secondaryThermalUnits;
            long incomingKinetic = kinetic;
            long incomingThermal = thermal;
            BattleDirectedComponentsResolution Result(BattleDirectedPathStatus status,
                BattleDeliveryPathContact blocked = null, BattleShieldPayloadAssessment payload = null,
                BattleDirectedContactBlockReason reason = BattleDirectedContactBlockReason.None,
                BattleShieldContactAssessment blockedShield = null, BattleArmorBoundaryContactAssessment blockedArmor = null,
                BattleInteriorPayloadRelease interiorPayload = null) =>
                secondaryThermalUnits == 0L
                    ? (BattleDirectedComponentsResolution)new BattleDirectedPathResolution(order, status, primaryKind,
                        incomingUnits, primaryKind == ArmorDirectedImpactKind.Kinetic ? kinetic : thermal,
                        entries, blocked, payload, reason, blockedShield, blockedArmor, interiorPayload)
                    : new BattleDirectedComponentsResolution(order, status, incomingKinetic, incomingThermal,
                        kinetic, thermal, entries, blocked, payload, reason, blockedShield, blockedArmor, interiorPayload);

            void SetRemaining(ArmorDirectedImpactKind kind, long remaining)
            {
                if (kind == ArmorDirectedImpactKind.Kinetic)
                    kinetic = remaining;
                else
                    thermal = remaining;
            }

            // An actual source-only obstruction bounds a classified prefix.
            // No contact at or beyond that limit is authorized. All other
            // incomplete orders (including ambiguous ordinary ties) still
            // reject the entire path before any mutation.
            bool obstructionLimited = order.Geometry.Segment != null &&
                order.Status == BattleDeliveryContactOrderStatus.SourceFireObstruction;
            if (!order.IsComplete && !obstructionLimited)
                return Result(BattleDirectedPathStatus.ContactOrderUnavailable);
            if (kinetic == 0L && thermal == 0L)
                return Result(BattleDirectedPathStatus.Stopped);

            // Validate every potentially needed shield budget before the first mutation.
            // Copy references so that the execution loop does not consult the caller again.
            var approvedBudgets = new Dictionary<Guid, PhaseGridEnergyBudget>();
            foreach (var contact in order.OrderedPrefix.Where(item => item.ProtectionContact?.ShieldContact != null))
            {
                if (approvedBudgets.ContainsKey(contact.ParticipantId))
                    continue;
                if (!_bastions.TryGetValue(contact.ParticipantId, out var bastion) ||
                    !budgets.TryGetValue(contact.ParticipantId, out var budget) || budget == null || budget.IsClosed ||
                    !bastion.OwnsPhaseGridEnergyBudget(budget) || budget.TurnNumber != expectedTime.TurnNumber ||
                    budget.ActionPhase != expectedTime.CurrentActionPhase.Value)
                    return Result(BattleDirectedPathStatus.BudgetUnavailable, contact);
                approvedBudgets.Add(contact.ParticipantId, budget);
            }

            // The owner faults the battle if the traversal throws from here.
            // Preflight rejection or an exception before this point has not
            // committed a directed contact.
            traversalStarted = true;
            foreach (var contact in order.OrderedPrefix)
            {
                if (!pose.TryGetParticipant(contact.ParticipantId, out var participant))
                    throw new InvalidOperationException("Contact participant disappeared during resolution.");
                var protection = contact.ProtectionContact;
                var shield = protection?.ShieldContact;
                var boundary = protection?.BastionContact?.BoundaryContact;
                // Resolve all surviving channels at this contact before the next.
                // Prototype tie policy: kinetic, then thermal, against fresh state.
                for (int channel = 0; channel < 2; channel++)
                {
                    var kind = channel == 0 ? ArmorDirectedImpactKind.Kinetic : ArmorDirectedImpactKind.Thermal;
                    long remaining = channel == 0 ? kinetic : thermal;
                    if (remaining == 0L)
                        continue;
                    if (shield != null)
                    {
                        var budget = approvedBudgets[contact.ParticipantId];
                        if (!participant.Bastion.TryGetModule(shield.ModuleId, out var module) || module.Shield == null)
                            throw new InvalidOperationException("Shield disappeared during path resolution.");
                        if (!shield.IsStrictCrossing && deliveryProfile?.BypassesShields != true &&
                            module.Shield.IsFieldActive(module.HasShieldMaintenancePower(budget)))
                            return Result(BattleDirectedPathStatus.UnresolvedContact, contact,
                                reason: BattleDirectedContactBlockReason.AmbiguousShieldBoundary);
                        var assessment = _resolveShieldContact(participant,
                            shield.ModuleId, budget, start, end, shield.Contacts[0].BoundaryIndex, kind, remaining,
                            sourceParticipantId: sourceParticipantId, deliveryProfile: deliveryProfile);
                        if (!assessment.IsResolved)
                            return Result(BattleDirectedPathStatus.UnresolvedContact, contact,
                                reason: BattleDirectedContactBlockReason.ShieldAssessmentUnresolved, blockedShield: assessment);
                        var reaction = BattleShieldPayloadQuery.Assess(assessment, deliveryProfile, impactProfile);
                        entries.Add(new BattleDirectedPathEntry(contact, reaction));
                        SetRemaining(kind, reaction.RemainingDirectedUnits.Value);
                        if (reaction.Status == BattleShieldPayloadStatus.PayloadReleased)
                        {
                            // Release consumes the original delivery, not merely
                            // the channel that triggered the reaction. No further
                            // directed channel or subsequent contact is applied.
                            kinetic = 0L;
                            thermal = 0L;
                            return Result(BattleDirectedPathStatus.PayloadReleased, payload: reaction);
                        }
                    }
                    else if (boundary != null)
                    {
                        var armor = boundary.ExteriorFace.HasValue
                            ? BattleArmorBoundaryDamageResolver.ResolveExterior(participant, boundary.ExteriorFace.Value,
                                start, end, kind, remaining, incidenceProfile)
                            : BattleArmorBoundaryDamageResolver.ResolvePartition(participant, boundary.Partition.Value,
                                start, end, kind, remaining, incidenceProfile);
                        if (!armor.IsResolved)
                            return Result(BattleDirectedPathStatus.UnresolvedContact, contact,
                                reason: BattleDirectedContactBlockReason.ArmorAssessmentUnresolved, blockedArmor: armor);
                        var entry = new BattleDirectedPathEntry(contact, armor);
                        entries.Add(entry);
                        SetRemaining(kind, armor.ResidualUnits.Value);
                        // Interior-area event belongs to this actual entry, not to
                        // a later reconstructed trajectory or the selected target.
                        if (deliveryProfile?.ReleasesPayloadOnInteriorEntry == true &&
                            order.Geometry.Segment != null && kind == ArmorDirectedImpactKind.Kinetic &&
                            armor.ExteriorFace.HasValue && armor.Geometry.ExteriorDirection == ArmorExteriorContactDirection.Inward &&
                            entry.ResidualUnits > 0L && armor.Protection.Contacts.Any(item =>
                                item.Contact.Outcome == ArmorDirectedContactOutcome.Penetrated && item.Contact.EffectiveResistance > 0L))
                        {
                            var geometry = BattleInteriorVolumeQuery.Assess(participant, start, end);
                            var interior = BattleInteriorEntryQuery.MatchExteriorEntry(geometry, entry);
                            if (interior == null)
                                return Result(BattleDirectedPathStatus.UnresolvedContact, contact,
                                    reason: BattleDirectedContactBlockReason.InteriorGeometryUnresolved);
                            var release = new BattleInteriorPayloadRelease(order.Geometry.Segment, interior);
                            kinetic = 0L;
                            thermal = 0L;
                            return Result(BattleDirectedPathStatus.InteriorPayloadReleased, interiorPayload: release);
                        }
                    }
                    else
                    {
                        // A small unit or attachment is not a transparent boundary.
                        return Result(BattleDirectedPathStatus.UnresolvedContact, contact,
                            reason: contact.EnvelopeContact != null
                                ? BattleDirectedContactBlockReason.SmallParticipantUnsupported
                                : BattleDirectedContactBlockReason.ExteriorAttachmentUnsupported);
                    }
                }
                if (kinetic == 0L && thermal == 0L)
                    return Result(BattleDirectedPathStatus.Stopped);
            }
            // A surviving residual may not pass an unresolved fire-only
            // region. Retain the committed prefix, without inventing a hit,
            // absorption, exact termination point or resumable flight.
            return Result(obstructionLimited ? BattleDirectedPathStatus.SourceFireObstruction :
                BattleDirectedPathStatus.Completed);
        }
    }
}
