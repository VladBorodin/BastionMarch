using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Resolution;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Coordinates one local session per Bastion with one shared battle clock.
    /// Movement is prepared from the start-of-phase state before local execution.
    /// A world-wide rollback is not available; unexpected commit errors fault the battle.
    /// </summary>
    public sealed class BattleTurnCoordinator
    {
        private readonly BattleSession _battle;
        private readonly BattleRandomSource _random;
        private readonly BrigadeWorkProfileCatalog _profiles;
        private readonly SortedDictionary<Guid, BastionTurnSession> _localSessions = new();

        public BattleSpace Space => _battle.Space;
        public BattleTimeSnapshot CurrentTime => _battle.CurrentTime;
        public bool IsFaulted { get; private set; }
        private bool _requiresConfirmedFirePlan;
        public IReadOnlyList<BattleFirePlanEntry> ConfirmedFirePlan { get; private set; }
        public IReadOnlyList<BattleFireExecutionRecord> FireJournal { get; private set; } = Array.Empty<BattleFireExecutionRecord>();
        public IReadOnlyList<BattleDirectProjectileFlight> ActiveDirectFlights { get; private set; } = Array.Empty<BattleDirectProjectileFlight>();
        public IReadOnlyList<BattleDirectFlightStep> LastDirectFlightSteps { get; private set; } = Array.Empty<BattleDirectFlightStep>();
        public IReadOnlyList<BattleInstantBeamStep> LastInstantBeamSteps { get; private set; } = Array.Empty<BattleInstantBeamStep>();
        public IReadOnlyList<BattleEnvelopeContactResult> LastEnvelopeContacts { get; private set; } = Array.Empty<BattleEnvelopeContactResult>();
        public IReadOnlyList<BattleDeliveryContactOrder> LastDeliveryContactOrders { get; private set; } = Array.Empty<BattleDeliveryContactOrder>();
        public IReadOnlyList<BattleDeliveryImpactResolution> LastDeliveryImpactResolutions { get; private set; } = Array.Empty<BattleDeliveryImpactResolution>();
        public IReadOnlyList<BattleInteriorEntryAssessment> LastInteriorEntryAssessments { get; private set; } = Array.Empty<BattleInteriorEntryAssessment>();
        public IReadOnlyList<BattleTerminalBeamModuleEffectResolution> LastTerminalBeamModuleEffects { get; private set; } = Array.Empty<BattleTerminalBeamModuleEffectResolution>();
        public IReadOnlyList<BattleInteriorAreaPlan> LastInteriorAreaPlans { get; private set; } = Array.Empty<BattleInteriorAreaPlan>();
        public IReadOnlyList<BattleInteriorAreaProtectionResolution> LastInteriorAreaProtectionResolutions { get; private set; } = Array.Empty<BattleInteriorAreaProtectionResolution>();
        public IReadOnlyList<BattleAreaEffectGeometry> LastAreaEffectGeometries { get; private set; } = Array.Empty<BattleAreaEffectGeometry>();
        public IReadOnlyList<BattleAreaPropagationPlan> LastAreaPropagationPlans { get; private set; } = Array.Empty<BattleAreaPropagationPlan>();
        public IReadOnlyList<BattleAreaProtectionResolution> LastAreaProtectionResolutions { get; private set; } = Array.Empty<BattleAreaProtectionResolution>();

        public BattleTurnCoordinator(BattleSpace space, BrigadeWorkProfileCatalog profiles,
            int actionPhaseCount = TurnCycle.DefaultActionPhaseCount, ulong randomSeed = 0UL)
        {
            _random = new BattleRandomSource(randomSeed);
            _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
            _battle = new BattleSession(space, actionPhaseCount, profiles);

            // Reject already-owned aggregates before acquiring any new owners.
            // Simulation construction, like phase execution, is single-threaded.
            foreach (BattleParticipant participant in space.Participants)
                participant.Bastion?.EnsureTurnSessionAvailable();

            try
            {
                foreach (BattleParticipant participant in space.Participants)
                {
                    if (participant.Bastion == null)
                        continue;

                    var session = new BastionTurnSession(participant.Bastion, profiles, actionPhaseCount);
                    _localSessions.Add(participant.Id, session);
                    session.BindToBattle(() => IsFaulted);
                }

                CollectExternalBrigades();
            }
            catch
            {
                // No coordinator was published. Do not strand aggregates if
                // another participant or its external binding was invalid.
                foreach (var session in _localSessions.Values)
                    session.ReleaseOwnershipAfterFailedConstruction();
                throw;
            }
        }

        // Planning and local result inspection are still handled by BastionTurnSession.
        // Its public transition methods are disabled while managed by this coordinator.
        public bool TryGetLocalSession(Guid participantId, out BastionTurnSession session)
        {
            return _localSessions.TryGetValue(participantId, out session);
        }

        /// <summary>Accept a configuration request at the planning boundary.
        /// Does not advance time, open a power budget or resolve setup.</summary>
        public bool TryRequestShieldConfiguration(BattleTimeSnapshot expectedTime, Guid participantId,
            Guid moduleId, ShieldCoverageMode mode, GridDirection? direction)
        {
            ValidateBoundary(expectedTime, TurnStage.Planning);
            return _localSessions.TryGetValue(participantId, out var session) &&
                session.TryRequestBattleShieldConfiguration(moduleId, mode, direction);
        }

        public bool TryScheduleShieldConfiguration(BattleTimeSnapshot expectedTime, Guid participantId,
            Guid moduleId, int actionPhase, ShieldCoverageMode mode, GridDirection? direction)
        {
            ValidateBoundary(expectedTime, TurnStage.Planning);
            return _localSessions.TryGetValue(participantId, out var session) &&
                session.TryScheduleBattleShieldConfiguration(moduleId, actionPhase, mode, direction);
        }

        public bool TryCancelScheduledShieldConfiguration(BattleTimeSnapshot expectedTime, Guid participantId,
            Guid moduleId)
        {
            ValidateBoundary(expectedTime, TurnStage.Planning);
            return _localSessions.TryGetValue(participantId, out var session) &&
                session.TryCancelScheduledBattleShieldConfiguration(moduleId);
        }

        /// <summary>Scenario-only resolution of one new directed contact, with an
        /// unknown (non-exempt) source. Not an order or a delivery replay API.
        /// Real confirmed fire must be resolved by its delivery owner.</summary>
        public BattleShieldContactAssessment ResolveScenarioShieldContact(BattleTimeSnapshot expectedTime,
            Guid participantId, Guid moduleId, PhaseGridEnergyBudget budget, BattlePosition start,
            BattlePosition end, int boundaryIndex, ArmorDirectedImpactKind kind, long incomingUnits)
        {
            ValidateBoundary(expectedTime, TurnStage.ActionResolution);
            if (_requiresConfirmedFirePlan)
                throw new InvalidOperationException("Confirmed fire uses the owning delivery pipeline.");
            if (!_localSessions.TryGetValue(participantId, out var session) ||
                !Space.TryGetParticipant(participantId, out var participant))
                throw new ArgumentException("Unknown shield participant.", nameof(participantId));
            return session.ResolveBattleShieldContact(participant, moduleId, budget, start, end,
                boundaryIndex, kind, incomingUnits);
        }

        /// <summary>Scenario-only resolution of a new shield-only segment in the
        /// current participant pose. The segment must not pass through a hull or
        /// other obstacle that should be resolved first. No delivery replay API.</summary>
        public BattleShieldPathResolution ResolveScenarioShieldPath(BattleTimeSnapshot expectedTime,
            Guid participantId, PhaseGridEnergyBudget budget, BattlePosition start, BattlePosition end,
            ArmorDirectedImpactKind kind, long incomingUnits, WeaponDeliveryProfile deliveryProfile = null,
            WeaponImpactProfile impactProfile = null)
        {
            ValidateBoundary(expectedTime, TurnStage.ActionResolution);
            if (_requiresConfirmedFirePlan)
                throw new InvalidOperationException("Confirmed fire uses the owning delivery pipeline.");
            if (!_localSessions.TryGetValue(participantId, out var session) ||
                !Space.TryGetParticipant(participantId, out var participant))
                throw new ArgumentException("Unknown shield participant.", nameof(participantId));
            return session.ResolveBattleShieldPath(participant, budget, start, end, kind, incomingUnits,
                deliveryProfile: deliveryProfile, impactProfile: impactProfile);
        }

        /// <summary>Resolve one new scenario segment with an unknown source and one
        /// directed channel. Only shield and structural boundary damage are supported.
        /// No flight, area effect, phase advancement or replay semantics are implied.</summary>
        public BattleDirectedPathResolution ResolveScenarioDirectedPath(BattleTimeSnapshot expectedTime,
            IReadOnlyDictionary<Guid, PhaseGridEnergyBudget> budgets, BattlePosition start, BattlePosition end,
            ArmorDirectedImpactKind kind, long incomingUnits, WeaponDeliveryProfile deliveryProfile = null,
            WeaponImpactProfile impactProfile = null, ArmorIncidenceProfile incidenceProfile = null)
        {
            ValidateBoundary(expectedTime, TurnStage.ActionResolution);
            if (_requiresConfirmedFirePlan)
                throw new InvalidOperationException("Confirmed fire uses the owning delivery pipeline.");
            if (budgets == null)
                throw new ArgumentNullException(nameof(budgets));
            if (kind != ArmorDirectedImpactKind.Kinetic && kind != ArmorDirectedImpactKind.Thermal)
                throw new ArgumentOutOfRangeException(nameof(kind));
            if (incomingUnits < 0)
                throw new ArgumentOutOfRangeException(nameof(incomingUnits));
            if (incidenceProfile != null && incidenceProfile.Kind != kind)
                throw new ArgumentException("Incidence profile must match the directed impact channel.", nameof(incidenceProfile));
            if (deliveryProfile?.ReleasesPayloadOnInteriorEntry == true)
                throw new ArgumentException("Interior payload requires an actual committed delivery.", nameof(deliveryProfile));
            BattleShieldPayloadQuery.ValidateProfiles(deliveryProfile, impactProfile);

            var order = BattleDeliveryContactOrderQuery.Assess(BattleDeliveryPathQuery.Assess(Space, start, end));
            return ResolveDirectedPath(expectedTime, Space, budgets, order, kind, incomingUnits,
                deliveryProfile, impactProfile, incidenceProfile, null);
        }

        // Actual delivery already owns the order and its projected pose. Do not
        // call the scenario entry point or classify the source a second time.
        private BattleDeliveryImpactResolution ResolveDeliveryImpact(BattleTimeSnapshot expectedTime,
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
                kind == ArmorDirectedImpactKind.Kinetic ? impact.ThermalUnits : 0L);
            return new BattleDeliveryImpactResolution(order, BattleDeliveryImpactStatus.DirectedPathProcessed, path);
        }

        private BattleDirectedPathResolution ResolveDirectedPath(BattleTimeSnapshot expectedTime,
            BattleSpace pose, IReadOnlyDictionary<Guid, PhaseGridEnergyBudget> budgets,
            BattleDeliveryContactOrder order, ArmorDirectedImpactKind kind, long incomingUnits,
            WeaponDeliveryProfile deliveryProfile, WeaponImpactProfile impactProfile,
            ArmorIncidenceProfile incidenceProfile, Guid? sourceParticipantId) =>
            (BattleDirectedPathResolution)ResolveDirectedComponents(expectedTime, pose, budgets, order,
                kind, incomingUnits, deliveryProfile, impactProfile, incidenceProfile, sourceParticipantId, 0L);

        private BattleDirectedComponentsResolution ResolveDirectedComponents(BattleTimeSnapshot expectedTime,
            BattleSpace pose, IReadOnlyDictionary<Guid, PhaseGridEnergyBudget> budgets,
            BattleDeliveryContactOrder order, ArmorDirectedImpactKind primaryKind, long incomingUnits,
            WeaponDeliveryProfile deliveryProfile, WeaponImpactProfile impactProfile,
            ArmorIncidenceProfile incidenceProfile, Guid? sourceParticipantId, long secondaryThermalUnits)
        {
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
                if (!_localSessions.TryGetValue(contact.ParticipantId, out var session) ||
                    !budgets.TryGetValue(contact.ParticipantId, out var budget) || budget == null || budget.IsClosed ||
                    !session.Bastion.OwnsPhaseGridEnergyBudget(budget) || budget.TurnNumber != expectedTime.TurnNumber ||
                    budget.ActionPhase != expectedTime.CurrentActionPhase.Value)
                    return Result(BattleDirectedPathStatus.BudgetUnavailable, contact);
                approvedBudgets.Add(contact.ParticipantId, budget);
            }

            try
            {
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
                            var assessment = _localSessions[contact.ParticipantId].ResolveBattleShieldContact(participant,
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
            catch
            {
                // The committed prefix cannot be rolled back.
                IsFaulted = true;
                throw;
            }
        }

        // Explicit opening is a mutation, not part of the read-only fire assessment.
        // Use the canonical phase factor and refuse to open anything if a local budget conflicts.
        public bool TryOpenPhaseGridEnergyBudget(BattleTimeSnapshot expectedTime, Guid participantId, out PhaseGridEnergyBudget budget)
        {
            ValidateBoundary(expectedTime, TurnStage.ActionResolution);
            budget = null;
            if (!_localSessions.TryGetValue(participantId, out BastionTurnSession session) ||
                !TryPreparePhasePower(expectedTime, out _, out _))
                return false;

            budget = session.GetCurrentPhaseGridEnergyBudget();
            return true;
        }

        public bool TryConfirmPlanning(BattleTimeSnapshot expectedTime, out Guid? failedParticipantId)
        {
            if (!TryConfirmLocalPlanning(expectedTime, out failedParticipantId))
                return false;

            // Once the battle uses explicit fire planning, the ordinary confirmation
            // is an empty fire plan, never a return to the unrestricted scenario API.
            if (_requiresConfirmedFirePlan)
                ConfirmedFirePlan = Array.AsReadOnly(Array.Empty<BattleFirePlanEntry>());
            return true;
        }

        public bool TryConfirmPlanningWithFire(BattleTimeSnapshot expectedTime, IEnumerable<BattleFirePlanEntry> firePlan,
            out BattleFirePlanningFailureReason failureReason, out Guid? failedId)
        {
            ValidateBoundary(expectedTime, TurnStage.Planning);
            if (firePlan == null) throw new ArgumentNullException(nameof(firePlan));
            var entries = firePlan.ToArray();
            if (entries.Any(item => item == null))
                throw new ArgumentException("Fire plan cannot contain null.", nameof(firePlan));

            ValidateBoundary(expectedTime, TurnStage.Planning);
            entries = entries.OrderBy(item => item.Order.ActionPhase).ThenBy(item => item.Order.SourceParticipantId)
                .ThenBy(item => item.Order.OrderId).ToArray();
            failureReason = AssessFirePlan(expectedTime, entries, out failedId);
            if (failureReason != BattleFirePlanningFailureReason.None)
                return false;

            var snapshot = Array.AsReadOnly(entries);
            if (!TryConfirmLocalPlanning(expectedTime, out failedId))
            {
                failureReason = BattleFirePlanningFailureReason.LocalPlanRejected;
                return false;
            }

            _requiresConfirmedFirePlan = true;
            ConfirmedFirePlan = snapshot;
            return true;
        }

        private BattleFirePlanningFailureReason AssessFirePlan(BattleTimeSnapshot time, BattleFirePlanEntry[] entries, out Guid? failedId)
        {
            var ids = new HashSet<Guid>(FireJournal.Select(item => item.OrderId));
            var mappings = new Dictionary<Guid, BastionBattleGridMapping>();
            var mounts = new HashSet<(Guid SourceId, int Phase, Guid ModuleId, string MountKey)>();
            var brigades = new HashSet<(Guid SourceId, int Phase, Guid BrigadeId)>();
            foreach (var entry in entries)
            {
                var order = entry.Order;
                var request = order.Resources;
                failedId = order.OrderId;
                if (order.TurnNumber != time.TurnNumber || order.ActionPhase > time.ActionPhaseCount)
                    return BattleFirePlanningFailureReason.WrongTurnOrPhase;
                if (!_localSessions.TryGetValue(order.SourceParticipantId, out var session) ||
                    !Space.TryGetParticipant(order.SourceParticipantId, out var source) ||
                    entry.Mapping.Participant.Id != source.Id || !ReferenceEquals(entry.Mapping.Participant.Bastion, source.Bastion) ||
                    entry.Mapping.Participant.SideId != source.SideId)
                    return BattleFirePlanningFailureReason.SourceMismatch;
                if (mappings.TryGetValue(source.Id, out var mapping) && !ReferenceEquals(mapping, entry.Mapping))
                    return BattleFirePlanningFailureReason.SourceMappingConflict;
                mappings[source.Id] = entry.Mapping;
                if (!ids.Add(order.OrderId))
                    return BattleFirePlanningFailureReason.DuplicateOrder;
                if (!mounts.Add((source.Id, order.ActionPhase, request.WeaponModuleId, request.MountKey)))
                    return BattleFirePlanningFailureReason.DuplicateMount;
                if (request.BrigadeId.HasValue && !brigades.Add((source.Id, order.ActionPhase, request.BrigadeId.Value)))
                    return BattleFirePlanningFailureReason.DuplicateBrigade;
                if (!session.Bastion.TryGetModule(request.WeaponModuleId, out var module) ||
                    !module.TryGetWeaponMount(request.MountKey, out var mount))
                    return BattleFirePlanningFailureReason.MountNotFound;
                if ((mount.Definition.RequiredGunners > 0) != request.BrigadeId.HasValue)
                    return BattleFirePlanningFailureReason.CrewAssignmentMismatch;
                // Validate only the static geometry contract here. Availability
                // of the authoritative exterior anchor and path is dynamic.
                if (BattleFireOrderAssessor.HasConfiguredExteriorSocket(module, request.MountKey))
                {
                    try
                    {
                        if (!entry.Mapping.Rebind(Space).CoversEntireEnvelope)
                            return BattleFirePlanningFailureReason.SourceMappingConflict;
                    }
                    catch (ArgumentException)
                    {
                        return BattleFirePlanningFailureReason.SourceMappingConflict;
                    }
                    catch (OverflowException)
                    {
                        return BattleFirePlanningFailureReason.SourceMappingConflict;
                    }
                }
                else if (!entry.Mapping.TryGetModuleLocalBounds(module.Id, out var bounds) ||
                    !bounds.Contains(order.LocalLaunchPoint))
                    return BattleFirePlanningFailureReason.LaunchPointOutsideModule;

                if (!mount.Definition.SupportsAimKind(order.Target.Kind))
                    return BattleFirePlanningFailureReason.UnsupportedAimKind;

                // Validate the intention, not the current readiness of a future shot.
                // Resource amounts and the mount's stage may change before execution.
                if (!order.Target.Resolve(Space).IsSuccess)
                    return BattleFirePlanningFailureReason.TargetUnresolved;
                if (!HasCompatibleFireResources(session.Bastion, module, mount, request))
                    return BattleFirePlanningFailureReason.InvalidResourceConfiguration;

                var draft = session.Draft;
                if (draft.Orders.Any(item => item.OrderId == order.OrderId))
                    return BattleFirePlanningFailureReason.LocalOrderConflict;
                if (request.BrigadeId.HasValue && !draft.Participants.Any(item => item.BrigadeId == request.BrigadeId.Value))
                    return BattleFirePlanningFailureReason.BrigadeNotInPlan;
                var reservations = draft.PhaseReservations.Where(item => item.ActionPhase == order.ActionPhase).ToArray();
                if (request.BrigadeId.HasValue && reservations.Any(item => item.BrigadeId == request.BrigadeId.Value))
                    return BattleFirePlanningFailureReason.BrigadeReserved;
                var reservedIds = new HashSet<Guid>(reservations.Select(item => item.OrderId));
                if (draft.Orders.Any(item => reservedIds.Contains(item.OrderId) && BattleFireReadinessAssessor.ReservesMount(item, request)))
                    return BattleFirePlanningFailureReason.MountReserved;
            }

            failedId = null;
            return BattleFirePlanningFailureReason.None;
        }

        private static bool HasCompatibleFireResources(Bastion bastion, ModuleInstance module,
            WeaponMountState mount, WeaponActionResourceRequest request)
        {
            var magazine = mount.Magazine;
            if (magazine == null && (request.RequestedRounds.HasValue || mount.Definition.EnergyPerShot == 0))
                return false;
            if (magazine != null && request.RequestedRounds.HasValue &&
                request.RequestedRounds.Value > magazine.Definition.CapacityRounds)
                return false;

            var mode = mount.Definition.EnergySupplyMode;
            if (mode != WeaponEnergySupplyMode.LocalAccumulator && mode != WeaponEnergySupplyMode.SharedAccumulator)
                return request.CapacitorLink == null;

            // The source identity, key and discharge limit must already be valid.
            // Connection, readiness and stored charge remain execution-time checks.
            var pulse = new WeaponCapacitorPulseRequest(request.RequestId, request.WeaponModuleId,
                request.MountKey, request.CapacitorLink);
            return WeaponCapacitorPulseAllocation.ResolveSource(bastion, pulse, module, mount,
                false, out _, out _) == WeaponCapacitorAllocationFailureReason.None;
        }

        private bool TryConfirmLocalPlanning(BattleTimeSnapshot expectedTime, out Guid? failedParticipantId)
        {
            ValidateBoundary(expectedTime, TurnStage.Planning);
            failedParticipantId = null;

            foreach (var item in _localSessions)
            {
                if (!TurnPlanValidator.Assess(item.Value.Cycle, item.Value.Draft).IsValid)
                {
                    failedParticipantId = item.Key;
                    return false;
                }
            }

            try
            {
                foreach (BastionTurnSession session in _localSessions.Values)
                {
                    if (!session.ConfirmPlanningForBattle().IsSuccess)
                        throw new InvalidOperationException("Prepared local plan could not be confirmed.");
                }

                if (!_battle.TryConfirmPlanning(expectedTime).IsSuccess)
                    throw new InvalidOperationException("Prepared battle planning could not be confirmed.");

                ValidateAlignment();
                foreach (var session in _localSessions.Values)
                    session.ApplyBattleShieldOrdersForEnteredPhase();
                return true;
            }
            catch
            {
                IsFaulted = true;
                throw;
            }
        }

        public BattleMovementResult TryResolvePhase(BattleTimeSnapshot expectedTime, IEnumerable<BattleMoveRequest> requests)
        {
            var result = TryResolveSpatialPhase(expectedTime, requests, Array.Empty<BattleParticipant>(), Array.Empty<Guid>());
            if (result.FireAssessment?.FailureReason == BattleFirePhaseFailureReason.ConfirmedPlanMismatch)
                return BattleMovementResult.Rejected(Space, BattleMovementFailureReason.ConfirmedFirePlanRequired, result.FireAssessment.FailedSourceId);
            return result.PreparedMovement;
        }

        // The caller supplies existing budgets, not new orders. Missing or foreign
        // budgets are still rejected by the normal readiness preflight.
        public IReadOnlyList<BattleFireSourceRequest> CreateConfirmedFireSources(BattleTimeSnapshot expectedTime,
            IReadOnlyDictionary<Guid, PhaseGridEnergyBudget> budgets)
        {
            ValidateBoundary(expectedTime, TurnStage.ActionResolution);
            if (budgets == null) throw new ArgumentNullException(nameof(budgets));
            if (ConfirmedFirePlan == null)
                throw new InvalidOperationException("This turn has no confirmed fire plan.");

            var sources = ConfirmedFirePlan.Where(item => item.Order.ActionPhase == expectedTime.CurrentActionPhase)
                .GroupBy(item => item.Order.SourceParticipantId).OrderBy(group => group.Key)
                .Select(group => new BattleFireSourceRequest(group.First().Mapping,
                    budgets.TryGetValue(group.Key, out var budget) ? budget : null, group.Select(item => item.Order)))
                .ToArray();
            ValidateBoundary(expectedTime, TurnStage.ActionResolution);
            return Array.AsReadOnly(sources);
        }

        // Preview the firing phase after proposed translations, before publishing any movement.
        // Existing phase budgets are supplied by the caller; this method never opens them.
        public BattleFirePhaseResult AssessFirePhase(BattleTimeSnapshot expectedTime,
            IEnumerable<BattleMoveRequest> movementRequests, IEnumerable<BattleFireSourceRequest> fireSources,
            IEnumerable<BattleBrigadeTransferRequest> brigadeTransfers)
        {
            ValidateBoundary(expectedTime, TurnStage.ActionResolution);
            if (movementRequests == null) throw new ArgumentNullException(nameof(movementRequests));
            if (fireSources == null) throw new ArgumentNullException(nameof(fireSources));
            if (brigadeTransfers == null) throw new ArgumentNullException(nameof(brigadeTransfers));

            var moves = movementRequests.ToArray();
            var sources = fireSources.ToArray();
            var transfers = brigadeTransfers.ToArray();
            if (moves.Any(item => item == null))
                throw new ArgumentException("Movement requests cannot contain null.", nameof(movementRequests));
            if (sources.Any(item => item == null))
                throw new ArgumentException("Fire sources cannot contain null.", nameof(fireSources));
            if (transfers.Any(item => item == null))
                throw new ArgumentException("Brigade transfers cannot contain null.", nameof(brigadeTransfers));

            ValidateBoundary(expectedTime, TurnStage.ActionResolution);
            var external = CollectExternalBrigades();
            foreach (var move in moves.OrderBy(item => item.ParticipantId))
            {
                if (external.TryGetValue(move.ParticipantId, out Brigade brigade) && brigade.IsDisbanded)
                    return new BattleFirePhaseResult(BattleMovementResult.Rejected(Space,
                        BattleMovementFailureReason.ExternalBrigadeDisbanded, move.ParticipantId), BattleFirePhaseFailureReason.MovementRejected);
            }

            if (!TryPreparePhasePower(expectedTime, out var distributions, out Guid? incompatibleParticipantId))
            {
                var rejected = BattleMovementResult.Rejected(Space, BattleMovementFailureReason.PhasePowerBudgetIncompatible, incompatibleParticipantId);
                return new BattleFirePhaseResult(rejected, BattleFirePhaseFailureReason.PhasePowerRejected, incompatibleParticipantId);
            }

            var movement = BattleMovementBatch.Prepare(Space, moves, _profiles, distributions);
            if (!movement.IsSuccess)
                return new BattleFirePhaseResult(movement, BattleFirePhaseFailureReason.MovementRejected);

            return AssessPreparedFirePhase(expectedTime, movement, sources, transfers);
        }

        // Assessment and execution use the same read-only phase-power boundary for ALL local sessions.
        // Incompatible current budgets are ordinary rejections; a corrupted resource timeline
        // still raises an integrity error from PreviewPhasePowerDistribution.
        private bool TryPreparePhasePower(BattleTimeSnapshot time, out Dictionary<Guid, BastionPowerDistributionResult> distributions,
            out Guid? incompatibleParticipantId)
        {
            const long factor = BastionTurnSession.DefaultEnergyUnitsPerPowerUnitPerPhase;
            int phase = time.CurrentActionPhase.Value;
            distributions = new Dictionary<Guid, BastionPowerDistributionResult>();
            incompatibleParticipantId = null;

            foreach (var item in _localSessions)
            {
                if (item.Value.Bastion.HasIncompatibleCurrentPhaseBudget(time.TurnNumber, phase, factor))
                {
                    incompatibleParticipantId = item.Key;
                    return false;
                }
            }

            foreach (var item in _localSessions)
                distributions.Add(item.Key, item.Value.Bastion.PreviewPhasePowerDistribution(time.TurnNumber, phase, factor));

            return true;
        }

        // The next execution stage can reuse this preflight with the actual prepared movement.
        private BattleFirePhaseResult AssessPreparedFirePhase(BattleTimeSnapshot time, BattleMovementResult movement,
            BattleFireSourceRequest[] sources, BattleBrigadeTransferRequest[] transfers)
        {
            if (ConfirmedFirePlan != null)
            {
                var expected = ConfirmedFirePlan.Where(item => item.Order.ActionPhase == time.CurrentActionPhase)
                    .ToDictionary(item => item.Order.OrderId);
                foreach (var source in sources.OrderBy(item => item.SourceParticipantId))
                {
                    foreach (var order in source.Orders.OrderBy(item => item.OrderId))
                    {
                        if (!expected.TryGetValue(order.OrderId, out var entry) || !ReferenceEquals(entry.Order, order) ||
                            !ReferenceEquals(entry.Mapping, source.Mapping))
                            return new BattleFirePhaseResult(movement, BattleFirePhaseFailureReason.ConfirmedPlanMismatch, source.SourceParticipantId, order.OrderId);
                        expected.Remove(order.OrderId);
                    }
                }
                if (expected.Count != 0)
                {
                    var missing = expected.Values.OrderBy(item => item.Order.SourceParticipantId).ThenBy(item => item.Order.OrderId).First().Order;
                    return new BattleFirePhaseResult(movement, BattleFirePhaseFailureReason.ConfirmedPlanMismatch, missing.SourceParticipantId, missing.OrderId);
                }
            }

            var ordered = sources.OrderBy(item => item.SourceParticipantId).ToArray();
            var sourceIds = new HashSet<Guid>();
            var orderIds = new HashSet<Guid>();

            foreach (var source in ordered)
            {
                if (!sourceIds.Add(source.SourceParticipantId))
                    return new BattleFirePhaseResult(movement, BattleFirePhaseFailureReason.DuplicateSource, source.SourceParticipantId);

                foreach (var order in source.Orders.OrderBy(item => item.OrderId))
                {
                    if (!orderIds.Add(order.OrderId))
                        return new BattleFirePhaseResult(movement, BattleFirePhaseFailureReason.DuplicateOrder, source.SourceParticipantId, order.OrderId);
                }
            }

            var transferKeys = new HashSet<(Guid OwnerId, Guid BrigadeId)>();
            foreach (var transfer in transfers.OrderBy(item => item.OwnerParticipantId)
                .ThenBy(item => item.BrigadeId).ThenBy(item => item.ExternalParticipantId).ThenBy(item => item.Kind))
            {
                var reservedFire = FindFireReservationForSend(transfer, time.CurrentActionPhase.Value);
                if (reservedFire != null)
                    return new BattleFirePhaseResult(movement, BattleFirePhaseFailureReason.TransferConflict,
                        transfer.OwnerParticipantId, reservedFire.OrderId);

                // A valid return or loss completes after firing. In a confirmed
                // plan the absent/disbanded crew must fail its shot normally,
                // not prevent its own return or removal. Keep scenario requests
                // and invalid transfers subject to the original conflict check.
                if (ConfirmedFirePlan == null || transfer.Kind == BattleBrigadeTransferKind.Send ||
                    AssessBrigadeTransfer(transfer, time.CurrentActionPhase.Value) != BattleBrigadeTransferFailureReason.None)
                    transferKeys.Add((transfer.OwnerParticipantId, transfer.BrigadeId));
            }

            var approved = new List<BattleFireOrderAssessment>();
            var failed = new List<BattleFireReadinessResult>();

            foreach (var source in ordered)
            {
                if (!_localSessions.TryGetValue(
                    source.SourceParticipantId,
                    out BastionTurnSession session))
                {
                    return new BattleFirePhaseResult(
                        movement,
                        BattleFirePhaseFailureReason.SourceNotManaged,
                        source.SourceParticipantId);
                }

                foreach (var order in source.Orders.OrderBy(item => item.OrderId))
                {
                    if (order.Resources.BrigadeId.HasValue &&
                        transferKeys.Contains((
                            source.SourceParticipantId,
                            order.Resources.BrigadeId.Value)))
                    {
                        return new BattleFirePhaseResult(
                            movement,
                            BattleFirePhaseFailureReason.TransferConflict,
                            source.SourceParticipantId,
                            order.OrderId);
                    }
                }

                var pending = source.Orders.ToList();

                while (true)
                {
                    var readiness = BattleFireReadinessAssessor.Assess(
                        movement.Space,
                        time,
                        session,
                        source.Mapping,
                        pending,
                        source.Budget,
                        _profiles);

                    if (readiness.IsReady)
                    {
                        approved.AddRange(readiness.Orders);
                        break;
                    }

                    // A collective shortage has no failed order ID. All individual
                    // requests have passed preflight, so choose an affordable subset.
                    if (ConfirmedFirePlan != null && !readiness.FailedOrderId.HasValue &&
                        IsCollectiveFireEnergyShortage(readiness.ResourceBatchFailureReason,
                            readiness.ResourceSpendFailureReason, readiness.DirectGridFailureReason))
                    {
                        var affordable = SelectAffordableFireOrders(session, source, pending, failed);
                        if (affordable.Length != 0)
                        {
                            var remaining = BattleFireReadinessAssessor.Assess(movement.Space, time,
                                session, source.Mapping, affordable, source.Budget, _profiles);
                            if (!remaining.IsReady)
                                throw new InvalidOperationException("Affordable fire orders failed readiness preflight.");
                            approved.AddRange(remaining.Orders);
                        }
                        break;
                    }

                    bool canSkip = ConfirmedFirePlan != null &&
                        readiness.FailedOrderId.HasValue &&
                        IsUnavailableConfirmedFireOrder(readiness);

                    if (!canSkip)
                    {
                        return new BattleFirePhaseResult(
                            movement,
                            BattleFirePhaseFailureReason.ReadinessRejected,
                            source.SourceParticipantId,
                            readinessFailure: readiness);
                    }

                    int removed = pending.RemoveAll(
                        item => item.OrderId == readiness.FailedOrderId.Value);

                    if (removed != 1)
                    {
                        throw new InvalidOperationException(
                            "Failed fire order could not be uniquely identified.");
                    }

                    failed.Add(readiness);

                    if (pending.Count == 0)
                        break;
                }
            }

            return new BattleFirePhaseResult(
                movement,
                BattleFirePhaseFailureReason.None,
                orders: approved.ToArray(),
                failedOrders: failed.ToArray());
        }

        // Greedy pulse allocation uses module power priority, then physical
        // grid position and mount key. These are stable across scenario rebuilds.
        // Candidate batches are read-only and always include the accepted prefix,
        // so shared energy cannot be promised twice. No actual spend occurs here.
        private static BattleFireOrder[] SelectAffordableFireOrders(BastionTurnSession session,
            BattleFireSourceRequest source, IEnumerable<BattleFireOrder> pending,
            List<BattleFireReadinessResult> failed)
        {
            var bastion = session.Bastion;
            var modules = bastion.Modules.ToDictionary(module => module.Id);
            var ordered = pending.OrderBy(order => modules[order.Resources.WeaponModuleId].PowerPriority)
                .ThenBy(order => modules[order.Resources.WeaponModuleId].Position.Deck)
                .ThenBy(order => modules[order.Resources.WeaponModuleId].Position.X)
                .ThenBy(order => order.Resources.MountKey, StringComparer.Ordinal);
            var accepted = new List<BattleFireOrder>();
            foreach (var order in ordered)
            {
                var batch = WeaponActionResourceBatch.Prepare(bastion,
                    accepted.Select(item => item.Resources).Concat(new[] { order.Resources }), source.Budget);
                if (batch.IsApproved)
                {
                    accepted.Add(order);
                    continue;
                }

                if (!IsCollectiveFireEnergyShortage(batch.FailureReason,
                    batch.ResourceBatchFailureReason, batch.DirectGridFailureReason))
                    throw new InvalidOperationException("Unexpected failure during fire energy allocation: " + batch.FailureReason);

                failed.Add(new BattleFireReadinessResult(BattleFireReadinessFailureReason.ResourcesNotReady,
                    order.OrderId, resources: batch));
            }
            return accepted.ToArray();
        }

        private static bool IsCollectiveFireEnergyShortage(WeaponActionResourceBatchFailureReason reason,
            CombatResourceBatchFailureReason spendReason, WeaponDirectGridAllocationFailureReason gridReason)
        {
            return (reason == WeaponActionResourceBatchFailureReason.ResourceBatchRejected &&
                    spendReason == CombatResourceBatchFailureReason.InsufficientEnergy) ||
                (reason == WeaponActionResourceBatchFailureReason.DirectGridBatchRejected &&
                    gridReason == WeaponDirectGridAllocationFailureReason.InsufficientEnergy);
        }

        // Only ordinary changes in the world may invalidate a confirmed shot.
        // Invalid input and broken configuration remain phase-level failures.
        private static bool IsUnavailableConfirmedFireOrder(BattleFireReadinessResult readiness)
        {
            switch (readiness.FailureReason)
            {
                case BattleFireReadinessFailureReason.SpatialRejected:
                    var spatial = readiness.SpatialFailure;
                    if (spatial == null)
                        return false;

                    return spatial.FailureReason == BattleFireOrderFailureReason.SourceModuleNotFound ||
                        spatial.FailureReason == BattleFireOrderFailureReason.MountNotFound ||
                        spatial.FailureReason == BattleFireOrderFailureReason.TargetOutOfRange ||
                        spatial.FailureReason == BattleFireOrderFailureReason.TargetOutsideAimSector ||
                        spatial.FailureReason == BattleFireOrderFailureReason.UnsupportedAimKind ||
                        spatial.FailureReason == BattleFireOrderFailureReason.WeaponExteriorConnectionUnavailable ||
                        spatial.FailureReason == BattleFireOrderFailureReason.WeaponLaunchAnchorUnavailable ||
                        spatial.FailureReason == BattleFireOrderFailureReason.WeaponPathObstructed ||
                        spatial.FailureReason == BattleFireOrderFailureReason.WeaponPathUnsupported ||
                        spatial.FailureReason == BattleFireOrderFailureReason.WeaponPathGeometryInvalid ||
                        (spatial.FailureReason == BattleFireOrderFailureReason.TargetUnresolved &&
                            (spatial.ResolvedAim?.FailureReason == BattleAimFailureReason.ParticipantNotFound ||
                             spatial.ResolvedAim?.FailureReason == BattleAimFailureReason.GeometryNotConfigured ||
                             spatial.ResolvedAim?.FailureReason == BattleAimFailureReason.PointOutsideEnvelope));

                case BattleFireReadinessFailureReason.AimTargetMismatch:
                    return true;

                case BattleFireReadinessFailureReason.CrewNotReady:
                    return readiness.CrewFailureReason == WeaponActionCrewFailureReason.BrigadeNotFound ||
                        readiness.CrewFailureReason == WeaponActionCrewFailureReason.BrigadeDisbanded ||
                        readiness.CrewFailureReason == WeaponActionCrewFailureReason.InsufficientPersonnel ||
                        readiness.CrewFailureReason == WeaponActionCrewFailureReason.BrigadeNotDeployed ||
                        readiness.CrewFailureReason == WeaponActionCrewFailureReason.BrigadeInOtherModule;

                case BattleFireReadinessFailureReason.ResourcesNotReady:
                    if (readiness.ResourceBatchFailureReason != WeaponActionResourceBatchFailureReason.ActionNotReady)
                        return false;

                    var resource = readiness.ResourceFailure;
                    return resource != null &&
                        (resource.ResourceFailureReason == WeaponResourceReadinessFailureReason.WeaponNotReady ||
                            resource.ResourceFailureReason == WeaponResourceReadinessFailureReason.WeaponModuleUnavailable ||
                            resource.ResourceFailureReason == WeaponResourceReadinessFailureReason.WeaponModuleCriticalDamage ||
                            resource.ResourceFailureReason == WeaponResourceReadinessFailureReason.WeaponModuleMissing ||
                            resource.ResourceFailureReason == WeaponResourceReadinessFailureReason.MountMissing ||
                            resource.ResourceFailureReason == WeaponResourceReadinessFailureReason.MagazineNotLoaded ||
                            resource.ResourceFailureReason == WeaponResourceReadinessFailureReason.AmmunitionDeliveryModeMismatch ||
                            resource.ResourceFailureReason == WeaponResourceReadinessFailureReason.InsufficientRounds ||
                            resource.DirectGridFailureReason == WeaponDirectGridAllocationFailureReason.GridNotActive ||
                            resource.DirectGridFailureReason == WeaponDirectGridAllocationFailureReason.InsufficientEnergy ||
                            resource.CapacitorFailureReason == WeaponCapacitorAllocationFailureReason.InsufficientEnergy ||
                            resource.CapacitorFailureReason == WeaponCapacitorAllocationFailureReason.SharedConnectionBroken ||
                            resource.CapacitorFailureReason == WeaponCapacitorAllocationFailureReason.SourceModuleMissing ||
                            resource.CapacitorFailureReason == WeaponCapacitorAllocationFailureReason.SourceModuleUnavailable);

                default:
                    return false;
            }
        }

        // Arrivals enter after this phase's movement and local actions. Departures
        // may complete a final movement before leaving. No independent time transition.
        public BattleSpatialPhaseResult TryResolveSpatialPhase(BattleTimeSnapshot expectedTime,
            IEnumerable<BattleMoveRequest> requests, IEnumerable<BattleParticipant> arrivals, IEnumerable<Guid> departures)
        {
            return TryResolveSpatialPhase(expectedTime, requests, arrivals, departures, null);
        }

        public BattleSpatialPhaseResult TryResolveSpatialPhase(BattleTimeSnapshot expectedTime,
            IEnumerable<BattleMoveRequest> requests, IEnumerable<BattleParticipant> arrivals, IEnumerable<Guid> departures,
            BattleBrigadeTransferRequest brigadeTransfer)
        {
            // Legacy scenario entry point. Explicit access, when supplied, is still checked.
            return ResolveSpatialPhaseCore(expectedTime, requests, arrivals, departures,
                brigadeTransfer == null ? Array.Empty<BattleBrigadeTransferRequest>() : new[] { brigadeTransfer }, false,
                Array.Empty<BattleExternalEncounterRequest>());
        }

        // The normal batch entry point requires a geometric access contract for
        // every live transfer. CompleteLoss only removes an existing binding.
        public BattleSpatialPhaseResult TryResolveSpatialPhaseWithTransfers(BattleTimeSnapshot expectedTime,
            IEnumerable<BattleMoveRequest> requests, IEnumerable<BattleParticipant> arrivals, IEnumerable<Guid> departures,
            IEnumerable<BattleBrigadeTransferRequest> brigadeTransfers)
        {
            return ResolveSpatialPhaseCore(expectedTime, requests, arrivals, departures, brigadeTransfers, true,
                Array.Empty<BattleExternalEncounterRequest>());
        }

        // Encounters are supplied by the scenario, not inferred from proximity.
        // A live brigade may move and encounter risk, but not transfer in the same phase.
        public BattleSpatialPhaseResult TryResolveSpatialPhaseWithEncounters(BattleTimeSnapshot expectedTime,
            IEnumerable<BattleMoveRequest> requests, IEnumerable<BattleParticipant> arrivals, IEnumerable<Guid> departures,
            IEnumerable<BattleBrigadeTransferRequest> brigadeTransfers, IEnumerable<BattleExternalEncounterRequest> externalEncounters)
        {
            return ResolveSpatialPhaseCore(expectedTime, requests, arrivals, departures, brigadeTransfers, true, externalEncounters);
        }

        // Fire uses the same prepared movement, power and roster as the rest of the phase.
        public BattleSpatialPhaseResult TryResolveSpatialPhaseWithFire(BattleTimeSnapshot expectedTime,
            IEnumerable<BattleMoveRequest> requests, IEnumerable<BattleParticipant> arrivals, IEnumerable<Guid> departures,
            IEnumerable<BattleBrigadeTransferRequest> brigadeTransfers, IEnumerable<BattleExternalEncounterRequest> externalEncounters,
            IEnumerable<BattleFireSourceRequest> fireSources)
        {
            if (fireSources == null) throw new ArgumentNullException(nameof(fireSources));
            return ResolveSpatialPhaseCore(expectedTime, requests, arrivals, departures, brigadeTransfers, true, externalEncounters, fireSources);
        }

        private BattleSpatialPhaseResult ResolveSpatialPhaseCore(BattleTimeSnapshot expectedTime,
            IEnumerable<BattleMoveRequest> requests, IEnumerable<BattleParticipant> arrivals, IEnumerable<Guid> departures,
            IEnumerable<BattleBrigadeTransferRequest> brigadeTransfers, bool requireAccess, IEnumerable<BattleExternalEncounterRequest> externalEncounters,
            IEnumerable<BattleFireSourceRequest> fireSources = null)
        {
            ValidateBoundary(expectedTime, TurnStage.ActionResolution);

            if (requests == null)
                throw new ArgumentNullException(nameof(requests));

            if (arrivals == null)
                throw new ArgumentNullException(nameof(arrivals));

            if (departures == null)
                throw new ArgumentNullException(nameof(departures));

            if (brigadeTransfers == null)
                throw new ArgumentNullException(nameof(brigadeTransfers));

            if (externalEncounters == null)
                throw new ArgumentNullException(nameof(externalEncounters));

            // Materialize external input before taking any power snapshots.
            BattleMoveRequest[] moves = requests.ToArray();
            BattleParticipant[] entering = arrivals.ToArray();
            Guid[] leaving = departures.ToArray();
            BattleBrigadeTransferRequest[] transfers = brigadeTransfers.ToArray();
            BattleExternalEncounterRequest[] encounters = externalEncounters.ToArray();
            BattleFireSourceRequest[] sources = fireSources?.ToArray() ?? Array.Empty<BattleFireSourceRequest>();
            if (sources.Any(item => item == null))
                throw new ArgumentException("Fire sources cannot contain null.", nameof(fireSources));

            if (encounters.Any(item => item == null))
                throw new ArgumentException("External encounters cannot contain null.", nameof(externalEncounters));

            encounters = encounters.OrderBy(item => item.ExternalParticipantId).ThenBy(item => item.OwnerParticipantId)
                .ThenBy(item => item.BrigadeId).ToArray();

            if (transfers.Any(item => item == null))
                throw new ArgumentException("Brigade transfers cannot contain null.", nameof(brigadeTransfers));

            transfers = transfers.OrderBy(item => item.OwnerParticipantId).ThenBy(item => item.BrigadeId)
                .ThenBy(item => item.ExternalParticipantId).ThenBy(item => item.Kind).ToArray();

            if (moves.Any(item => item == null))
                throw new ArgumentException("Movement requests cannot contain null.", nameof(requests));

            if (entering.Any(item => item == null))
                throw new ArgumentException("Arrivals cannot contain null.", nameof(arrivals));

            if (leaving.Any(id => id == Guid.Empty))
                throw new ArgumentException("Departure id cannot be empty.", nameof(departures));

            ValidateBoundary(expectedTime, TurnStage.ActionResolution);
            int phase = expectedTime.CurrentActionPhase.Value;
            Dictionary<Guid, Brigade> externalBrigades = CollectExternalBrigades();

            foreach (BattleMoveRequest move in moves.OrderBy(item => item.ParticipantId))
            {
                if (externalBrigades.TryGetValue(move.ParticipantId, out Brigade externalBrigade) && externalBrigade.IsDisbanded)
                {
                    var rejected = BattleMovementResult.Rejected(Space, BattleMovementFailureReason.ExternalBrigadeDisbanded, move.ParticipantId);
                    return new BattleSpatialPhaseResult(Space, rejected, null);
                }
            }

            const long factor = BastionTurnSession.DefaultEnergyUnitsPerPowerUnitPerPhase;
            Dictionary<Guid, BastionPowerDistributionResult> distributions;

            try
            {
                if (!TryPreparePhasePower(expectedTime, out distributions, out Guid? incompatibleParticipantId))
                {
                    var rejected = BattleMovementResult.Rejected(Space, BattleMovementFailureReason.PhasePowerBudgetIncompatible, incompatibleParticipantId);
                    return new BattleSpatialPhaseResult(Space, rejected, null);
                }
            }
            catch
            {
                IsFaulted = true;
                throw;
            }

            BattleMovementResult movement = BattleMovementBatch.Prepare(Space, moves, _profiles, distributions);
            ValidateBoundary(expectedTime, TurnStage.ActionResolution);

            if (!movement.IsSuccess)
                return new BattleSpatialPhaseResult(Space, movement, null);

            foreach (Guid id in leaving.OrderBy(item => item))
            {
                if (externalBrigades.ContainsKey(id))
                {
                    var rejected = BattleRosterChangeResult.Rejected(movement.Space, BattleRosterFailureReason.ExternalBrigadeTransferRequired, id);
                    return new BattleSpatialPhaseResult(Space, movement, rejected);
                }
            }

            var brigadeKeys = new HashSet<(Guid OwnerId, Guid BrigadeId)>();
            var externalIds = new HashSet<Guid>();
            foreach (BattleBrigadeTransferRequest transfer in transfers)
            {
                if (!brigadeKeys.Add((transfer.OwnerParticipantId, transfer.BrigadeId)))
                    return new BattleSpatialPhaseResult(Space, movement, null, BattleBrigadeTransferFailureReason.DuplicateBrigade, transfer);

                if (!externalIds.Add(transfer.ExternalParticipantId))
                    return new BattleSpatialPhaseResult(Space, movement, null, BattleBrigadeTransferFailureReason.DuplicateExternalParticipant, transfer);
            }

            foreach (BattleBrigadeTransferRequest transfer in transfers)
            {
                var failure = AssessBrigadeTransfer(transfer, phase);
                if (failure == BattleBrigadeTransferFailureReason.None)
                    failure = AssessTransferAccess(transfer, movement.Space, requireAccess);

                if (failure != BattleBrigadeTransferFailureReason.None)
                    return new BattleSpatialPhaseResult(Space, movement, null, failure, transfer);
            }

            // Keep the original roster requests for a final rebuild if an accepted
            // transition becomes impossible after the world changes.
            var rawArrivals = entering;
            var rawDepartures = leaving;
            entering = entering.Concat(transfers.Where(item => item.Kind == BattleBrigadeTransferKind.Send).Select(item => item.Arrival)).ToArray();
            leaving = leaving.Concat(transfers.Where(item => item.Kind != BattleBrigadeTransferKind.Send).Select(item => item.ExternalParticipantId)).ToArray();

            var encounterResults = new List<BattleExternalEncounterResult>();
            var encounteredIds = new HashSet<Guid>();
            foreach (BattleExternalEncounterRequest encounter in encounters)
            {
                var failure = BattleExternalEncounterFailureReason.None;
                Brigade brigade = null;

                if (!encounteredIds.Add(encounter.ExternalParticipantId))
                    failure = BattleExternalEncounterFailureReason.DuplicateExternalParticipant;
                else if (externalIds.Contains(encounter.ExternalParticipantId) || brigadeKeys.Contains((encounter.OwnerParticipantId, encounter.BrigadeId)))
                    failure = BattleExternalEncounterFailureReason.TransferConflict;
                else
                    failure = AssessExternalEncounter(encounter, out brigade);

                if (failure != BattleExternalEncounterFailureReason.None)
                    return new BattleSpatialPhaseResult(Space, movement, null, encounterFailureReason: failure, failedEncounter: encounter);

                encounterResults.Add(new BattleExternalEncounterResult(encounter, expectedTime.TurnNumber, phase, brigade.CurrentPersonnel));
            }

            var encounterDepartures = encounterResults.Where(item => item.IsTotalLoss)
                .Select(item => item.Request.ExternalParticipantId).ToArray();
            leaving = leaving.Concat(encounterDepartures).ToArray();
            BattleRosterChangeResult roster = BattleRosterBatch.Prepare(movement.Space, entering, leaving);

            if (!roster.IsSuccess)
                return new BattleSpatialPhaseResult(Space, movement, roster);

            var fire = AssessPreparedFirePhase(expectedTime, movement, sources, transfers);
            if (!fire.IsReady)
                return new BattleSpatialPhaseResult(Space, movement, roster, fireAssessment: fire);

            var fireBatches = new SortedDictionary<Guid, WeaponActionResourceBatch>();

            var requestsBySource = fire.Orders
                .GroupBy(item => item.Order.SourceParticipantId)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(item => item.Order.Resources).ToArray());

            foreach (BattleFireSourceRequest source in sources)
            {
                if (!requestsBySource.TryGetValue(
                    source.SourceParticipantId,
                    out var approvedRequests))
                {
                    continue;
                }

                var batch = WeaponActionResourceBatch.Prepare(
                    _localSessions[source.SourceParticipantId].Bastion,
                    approvedRequests,
                    source.Budget);

                if (!batch.IsApproved)
                {
                    throw new InvalidOperationException(
                        "Approved fire batch could not be prepared.");
                }

                fireBatches.Add(source.SourceParticipantId, batch);
            }

            // Prepare every local journal and action before committing power, fire or any local phase.
            // Preparation errors are not commit failures: no participant has been advanced.
            var preparedLocalPhases = new SortedDictionary<Guid,
                (Action CommitWorld, Func<PhaseResolutionResult> Complete)>();
            foreach (var item in _localSessions)
            {
                var fireRequests = requestsBySource.TryGetValue(item.Key, out var intended) ? intended : Array.Empty<WeaponActionResourceRequest>();
                try
                {
                    preparedLocalPhases.Add(item.Key, item.Value.PrepareCurrentPhaseForBattle(fireRequests));
                }
                catch (Exception exception)
                {
                    throw new InvalidOperationException($"Local phase preparation failed for participant {item.Key}.", exception);
                }
            }

            var executions = new List<BattleFireExecutionRecord>();
            var spatialById = fire.Orders.ToDictionary(item => item.Order.OrderId);
            try
            {
                // Publish every approved power snapshot before any local phase.
                // Movement, continuous consumers and pulse/charging budgets agree.
                foreach (var item in _localSessions)
                    item.Value.Bastion.CommitPreparedPhasePower(expectedTime.TurnNumber, phase, factor, distributions[item.Key]);

                var recheckedFire = AssessPreparedFirePhase(
                    expectedTime,
                    movement,
                    sources,
                    transfers);

                if (!recheckedFire.IsReady ||
                    !fire.Orders
                        .Select(item => item.Order.OrderId)
                        .SequenceEqual(recheckedFire.Orders
                            .Select(item => item.Order.OrderId)) ||
                    !fire.FailedOrders
                        .Select(item => item.FailedOrderId)
                        .SequenceEqual(recheckedFire.FailedOrders
                            .Select(item => item.FailedOrderId)))
                {
                    throw new InvalidOperationException(
                        "Prepared fire readiness changed after power commit.");
                }

                foreach (var item in fireBatches)
                {
                    if (!_localSessions[item.Key].TryExecuteBattleFire(item.Value, out var failure))
                        throw new InvalidOperationException($"Prepared fire batch could not execute: {failure}.");
                    foreach (var action in item.Value.ExecutedActions)
                        executions.Add(new BattleFireExecutionRecord(spatialById[action.RequestId], action,
                            Space, movement.Space, _random));
                }

                // Every committed launch and local world action precedes impacts.
                // None of the old budgets or local clocks have closed/advanced yet.
                foreach (var item in preparedLocalPhases)
                    item.Value.CommitWorld();

                ValidateAlignment();

                // Each existing flight gets one step. A supported committed group
                // expands into individual deliveries in index order, not new fire actions.
                // All use the recorded direction; no new random draws or resource costs.
                var flightSteps = ActiveDirectFlights.Select(item => BattleDirectFlightStep.Advance(item))
                    .Concat(executions.Where(item => item.Spatial.DeliveryMode == WeaponDeliveryMode.DirectProjectile)
                        .SelectMany(item => BattleDeliveryImpactState.PhaseImpactIndices(item)
                            .Select(index => BattleDirectFlightStep.Start(item, index)))).ToArray();
                var beamSteps = executions.Where(item => item.Spatial.DeliveryMode == WeaponDeliveryMode.InstantBeam)
                    .SelectMany(item => BattleDeliveryImpactState.PhaseImpactIndices(item)
                        .Select(index => BattleInstantBeamStep.Resolve(item, index))).ToArray();
                // Contact candidates only: use one post-movement, pre-roster-change geometry snapshot.
                // Arrivals enter after this phase; departures may complete a final movement.
                var envelopeContacts = flightSteps.Select(item => item.Segment)
                    .Concat(beamSteps.Select(item => item.Segment))
                    .Where(segment => segment != null)
                    .Select(segment => BattleEnvelopeContactQuery.Assess(movement.Space, segment)).ToArray();
                // Use the same segment, source classification and pre-roster-change pose.
                // Capture every order before applying any directed contact.
                var deliveryContactOrders = envelopeContacts.Select(item => BattleDeliveryContactOrderQuery.Assess(
                    BattleDeliveryPathQuery.AssessFromEnvelope(movement.Space, item))).ToArray();
                // Power was committed for every local session, including idle defenders.
                // Read the same open budgets before old-phase recovery/closure.
                var impactBudgets = _localSessions.ToDictionary(item => item.Key,
                    item => item.Value.GetCurrentPhaseGridEnergyBudget());
                // Stable existing flight/new flight/beam order; all launches are
                // already committed. No additional clock step or hidden initiative.
                var impactResolutions = deliveryContactOrders.Select(order =>
                    ResolveDeliveryImpact(expectedTime, movement.Space, impactBudgets, order)).ToArray();
                var interiorAreaPlans = impactResolutions.Where(item => item.InteriorPayloadRelease != null)
                    .Select(item => BattleInteriorAreaPlanQuery.Assess(movement.Space, item.InteriorPayloadRelease)).ToArray();
                // Capture released areas against the same post-movement, pre-roster pose.
                // Geometry only: no extra protection consumption or time step.
                var areaEffectGeometries = impactResolutions.Where(item => item.ReleasedAreaEffect != null)
                    .Select(item => BattleAreaGeometryQuery.Assess(movement.Space, item.ReleasedAreaEffect)).ToArray();
                // Plan the independent area budget and candidate paths once in the same pose.
                var areaPropagationPlans = areaEffectGeometries.Select(item =>
                    BattleAreaPropagationQuery.Assess(movement.Space, item)).ToArray();
                // Resolve independent area shares after directed impacts, before recovery.
                var areaProtectionResolutions = areaPropagationPlans.Select(item =>
                    BattleAreaProtectionResolver.Resolve(item, movement.Space, expectedTime, impactBudgets, _localSessions)).ToArray();
                // Interior shares are resolved once, after directed and external area
                // contacts, against the same pose and before local phase completion.
                var interiorAreaProtectionResolutions = interiorAreaPlans.Select(item =>
                    BattleInteriorAreaProtectionResolver.Resolve(movement.Space, item, CommitCrewInjuries)).ToArray();
                var impactsBySegment = impactResolutions.ToDictionary(item => item.Order.Geometry.Segment);
                var contactsBySegment = envelopeContacts.ToDictionary(item => item.Segment);
                flightSteps = flightSteps.Select(item =>
                {
                    if (item.Segment == null)
                        return item;
                    var impact = impactsBySegment[item.Segment];
                    // A terminal proposal does not authorize launch history past
                    // the last committed contact. Its segment remains diagnostic.
                    var classified = impact.EndsFlight ? item :
                        item.WithSourceContacts(contactsBySegment[item.Segment].SourceContacts);
                    return classified.WithImpactResolution(impact);
                }).ToArray();
                beamSteps = beamSteps.Select(item => item.Segment == null ? item :
                    item.WithImpactResolution(impactsBySegment[item.Segment])).ToArray();
                // Project access from the committed contacts in the same pose.
                var interiorEntries = CaptureInteriorEntries(movement.Space, flightSteps, beamSteps);
                var terminalBeamModuleEffects = BattleTerminalBeamModuleEffectResolver.Resolve(
                    movement.Space, beamSteps, interiorEntries, CommitCrewInjuries);
                var nextFlights = Array.AsReadOnly(flightSteps.Where(item => item.IsActive)
                    .Select(item => item.After).ToArray());
                var nextJournal = executions.Count == 0 ? FireJournal : Array.AsReadOnly(FireJournal.Concat(executions).ToArray());

                // Recheck the accepted transitions against the post-impact world
                // while the original local phase is still current. Reservation
                // validation belongs to preflight and must not be repeated after it.
                var transferOutcomes = new List<BattleBrigadeTransferOutcome>(transfers.Length);
                var completedTransfers = new List<BattleBrigadeTransferRequest>(transfers.Length);
                foreach (var transfer in transfers)
                {
                    var failure = AssessBrigadeTransfer(transfer, phase, checkReservations: false);
                    if (failure == BattleBrigadeTransferFailureReason.None)
                    {
                        completedTransfers.Add(transfer);
                    }
                    else if (transfer.Kind == BattleBrigadeTransferKind.CompleteLoss ||
                        (failure != BattleBrigadeTransferFailureReason.ModuleUnavailable &&
                         failure != BattleBrigadeTransferFailureReason.BrigadeDisbanded))
                    {
                        throw new InvalidOperationException($"Prepared brigade transfer state changed: {failure}.");
                    }
                    transferOutcomes.Add(new BattleBrigadeTransferOutcome(transfer, failure));
                }

                if (completedTransfers.Count != transfers.Length)
                {
                    var finalArrivals = rawArrivals.Concat(completedTransfers
                        .Where(item => item.Kind == BattleBrigadeTransferKind.Send).Select(item => item.Arrival)).ToArray();
                    var finalDepartures = rawDepartures.Concat(completedTransfers
                        .Where(item => item.Kind != BattleBrigadeTransferKind.Send).Select(item => item.ExternalParticipantId))
                        .Concat(encounterDepartures).ToArray();
                    roster = BattleRosterBatch.Prepare(movement.Space, finalArrivals, finalDepartures);
                    if (!roster.IsSuccess)
                        throw new InvalidOperationException("Final brigade transfer roster could not be prepared.");
                }

                foreach (var item in preparedLocalPhases)
                {
                    var localResult = item.Value.Complete();

                    if (localResult.TurnNumber != expectedTime.TurnNumber || localResult.ActionPhase != expectedTime.CurrentActionPhase)
                        throw new InvalidOperationException("Local phase result does not match battle time.");
                }

                // Recheck all prepared encounters before applying any casualties.
                foreach (BattleExternalEncounterResult encounter in encounterResults)
                {
                    if (AssessExternalEncounter(encounter.Request, out Brigade brigade) != BattleExternalEncounterFailureReason.None ||
                        brigade.CurrentPersonnel != encounter.PersonnelBefore)
                        throw new InvalidOperationException("Prepared external encounter state changed.");
                }

                foreach (BattleExternalEncounterResult encounter in encounterResults)
                    CommitExternalEncounter(encounter);

                foreach (BattleBrigadeTransferRequest transfer in completedTransfers)
                    CommitBrigadeTransfer(transfer);

                _battle.CommitPreparedMovementPhase(expectedTime, BattleMovementResult.Approved(roster.Space));
                ValidateAlignment();
                CollectExternalBrigades();
                // Apply the new phase's commands after all previous-phase world
                // operations and clock transitions, before exposing the new phase.
                foreach (var session in _localSessions.Values)
                    session.ApplyBattleShieldOrdersForEnteredPhase();
                var result = new BattleSpatialPhaseResult(Space, movement, roster, externalEncounters: encounterResults.ToArray(),
                    fireAssessment: fire, fireExecutions: executions.ToArray(), directFlightSteps: flightSteps,
                    instantBeamSteps: beamSteps, envelopeContacts: envelopeContacts, deliveryContactOrders: deliveryContactOrders,
                    deliveryImpactResolutions: impactResolutions, areaEffectGeometries: areaEffectGeometries,
                    areaPropagationPlans: areaPropagationPlans, areaProtectionResolutions: areaProtectionResolutions,
                    interiorEntryAssessments: interiorEntries, interiorAreaPlans: interiorAreaPlans,
                    interiorAreaProtectionResolutions: interiorAreaProtectionResolutions,
                    terminalBeamModuleEffects: terminalBeamModuleEffects, transferOutcomes: transferOutcomes.ToArray());
                FireJournal = nextJournal;
                ActiveDirectFlights = nextFlights;
                LastDirectFlightSteps = result.DirectFlightSteps;
                LastInstantBeamSteps = result.InstantBeamSteps;
                LastEnvelopeContacts = result.EnvelopeContacts;
                LastDeliveryContactOrders = result.DeliveryContactOrders;
                LastDeliveryImpactResolutions = result.DeliveryImpactResolutions;
                LastInteriorEntryAssessments = result.InteriorEntryAssessments;
                LastTerminalBeamModuleEffects = result.TerminalBeamModuleEffects;
                LastInteriorAreaPlans = result.InteriorAreaPlans;
                LastInteriorAreaProtectionResolutions = result.InteriorAreaProtectionResolutions;
                LastAreaEffectGeometries = result.AreaEffectGeometries;
                LastAreaPropagationPlans = result.AreaPropagationPlans;
                LastAreaProtectionResolutions = result.AreaProtectionResolutions;
                return result;
            }
            catch
            {
                IsFaulted = true;
                throw;
            }
        }

        // Retain only the last committed phase. Adjacent flight snapshots, not
        // order ids or group indices alone, identify the individual continuation.
        private BattleInteriorEntryAssessment[] CaptureInteriorEntries(BattleSpace pose,
            BattleDirectFlightStep[] flights, BattleInstantBeamStep[] beams)
        {
            var previousSteps = LastDirectFlightSteps.Where(item => item.IsActive && item.ImpactResolution != null)
                .ToDictionary(item => item.After);
            var previousAssessments = LastInteriorEntryAssessments.ToLookup(item => item.Impact);
            var assessments = new List<BattleInteriorEntryAssessment>();

            void Capture(BattleDeliveryImpactResolution impact, BattleDirectFlightStep current = null)
            {
                if (impact?.DirectedComponents == null)
                    return;
                var segment = impact.Order.Geometry.Segment;
                BattleDirectFlightStep previous = null;
                if (current != null && !segment.IsLaunchSegment)
                    previousSteps.TryGetValue(current.Before, out previous);
                var history = previous == null ? Array.Empty<BattleInteriorEntryAssessment>() :
                    previousAssessments[previous.ImpactResolution].Where(item =>
                        item.Status == BattleInteriorEntryStatus.Assessed &&
                        (item.Entries.Count != 0 || item.Continuations.Count != 0)).ToArray();
                // Only bastions with committed structural contacts or prior
                // access need an interior geometry query. No arbitrary target.
                var ids = impact.DirectedComponents.Entries.Where(item => item.Armor != null)
                    .Select(item => item.Armor.ParticipantId)
                    .Concat(history.Select(item => item.Geometry.ParticipantId)).Distinct().OrderBy(id => id);
                foreach (var id in ids)
                {
                    if (!pose.TryGetParticipant(id, out var participant) || participant.Bastion == null)
                        continue;
                    var geometry = BattleInteriorVolumeQuery.Assess(participant, segment.Start, segment.End);
                    var prior = history.SingleOrDefault(item => item.Geometry.ParticipantId == id);
                    assessments.Add(prior == null ? BattleInteriorEntryQuery.Assess(geometry, impact) :
                        BattleInteriorEntryQuery.AssessContinuation(geometry, previous, current, prior));
                }
            }

            foreach (var flight in flights)
                Capture(flight.ImpactResolution, flight);
            foreach (var beam in beams)
                Capture(beam.ImpactResolution);
            return assessments.ToArray();
        }

        private BattleExternalEncounterFailureReason AssessExternalEncounter(BattleExternalEncounterRequest request, out Brigade brigade)
        {
            brigade = null;
            if (!_localSessions.TryGetValue(request.OwnerParticipantId, out BastionTurnSession session))
                return BattleExternalEncounterFailureReason.OwnerNotFound;

            if (!session.Bastion.TryGetBrigade(request.BrigadeId, out brigade) ||
                !session.Bastion.TryGetBrigadeOperationalState(request.BrigadeId, out BrigadeOperationalState state))
                return BattleExternalEncounterFailureReason.BrigadeNotFound;

            if (state.ExternalParticipantId != request.ExternalParticipantId)
                return BattleExternalEncounterFailureReason.ExternalBindingMismatch;

            if (brigade.IsDisbanded)
                return BattleExternalEncounterFailureReason.BrigadeDisbanded;

            return BattleExternalEncounterFailureReason.None;
        }

        private void CommitCrewInjuries(BattleParticipant participant,
            IEnumerable<CrewBrigadeInjuryAssessment> assessments)
        {
            _localSessions[participant.Id].CommitBattleCrewInjuries(participant, assessments);
        }

        private void CommitExternalEncounter(BattleExternalEncounterResult encounter)
        {
            var request = encounter.Request;
            var session = _localSessions[request.OwnerParticipantId];
            if (!session.Bastion.TryGetBrigade(request.BrigadeId, out Brigade brigade) ||
                brigade.ApplyCasualties(encounter.Casualties) != encounter.Casualties)
                throw new InvalidOperationException("Prepared external encounter could not be committed.");

            if (encounter.IsTotalLoss && !session.TryCompleteBattleExternalBrigadeLoss(request.BrigadeId, request.ExternalParticipantId))
                throw new InvalidOperationException("Prepared external loss could not be completed.");
        }

        // Spatial identity is distinct from brigade identity. Read actual owner
        // state rather than maintaining a second personnel registry.
        private Dictionary<Guid, Brigade> CollectExternalBrigades()
        {
            var result = new Dictionary<Guid, Brigade>();

            foreach (var item in _localSessions)
            {
                if (!Space.TryGetParticipant(item.Key, out BattleParticipant owner))
                    throw new InvalidOperationException("Brigade owner is absent from battle space.");

                foreach (Brigade brigade in item.Value.Bastion.Brigades)
                {
                    if (!item.Value.Bastion.TryGetBrigadeOperationalState(brigade.Id, out BrigadeOperationalState state))
                        throw new InvalidOperationException("Brigade has no operational state.");

                    if (!state.IsExternal)
                        continue;

                    Guid externalId = state.ExternalParticipantId.Value;
                    if (!Space.TryGetParticipant(externalId, out BattleParticipant external) || external.Bastion != null ||
                        external.SideId != owner.SideId || result.ContainsKey(externalId))
                        throw new InvalidOperationException("External brigade binding is inconsistent with battle space.");

                    result.Add(externalId, brigade);
                }
            }

            return result;
        }

        // Voluntary departures must respect all still-pending confirmed fire
        // assignments, just like local phase reservations. Past phases do not
        // reserve the brigade, regardless of whether the shot succeeded.
        private BattleFireOrder FindFireReservationForSend(BattleBrigadeTransferRequest request, int phase)
        {
            if (request.Kind != BattleBrigadeTransferKind.Send)
                return null;

            return ConfirmedFirePlan?.FirstOrDefault(item =>
                item.Order.SourceParticipantId == request.OwnerParticipantId &&
                item.Order.Resources.BrigadeId == request.BrigadeId &&
                item.Order.ActionPhase >= phase)?.Order;
        }

        private BattleBrigadeTransferFailureReason AssessBrigadeTransfer(BattleBrigadeTransferRequest request, int phase,
            bool checkReservations = true)
        {
            if (!_localSessions.TryGetValue(request.OwnerParticipantId, out BastionTurnSession session) ||
                !Space.TryGetParticipant(request.OwnerParticipantId, out BattleParticipant owner))
                return BattleBrigadeTransferFailureReason.OwnerNotFound;

            var bastion = session.Bastion;
            if (!bastion.TryGetBrigade(request.BrigadeId, out Brigade brigade) ||
                !bastion.TryGetBrigadeOperationalState(request.BrigadeId, out BrigadeOperationalState state))
                return BattleBrigadeTransferFailureReason.BrigadeNotFound;

            if (request.Kind == BattleBrigadeTransferKind.Send)
            {
                if (state.IsExternal)
                    return BattleBrigadeTransferFailureReason.BrigadeAlreadyExternal;

                if (request.Arrival.Bastion != null || request.Arrival.SideId != owner.SideId)
                    return BattleBrigadeTransferFailureReason.InvalidArrival;

                if (state.CurrentModuleId != request.ModuleId)
                    return BattleBrigadeTransferFailureReason.SourceModuleMismatch;

                // Do not invalidate confirmed local or fire orders, or an
                // unfinished route. Automatic work may finish the launch phase.
                if (checkReservations && (session.ConfirmedPlan.PhaseReservations.Any(item => item.BrigadeId == brigade.Id && item.ActionPhase >= phase) ||
                    FindFireReservationForSend(request, phase) != null))
                    return BattleBrigadeTransferFailureReason.BrigadeReserved;

                if (session.TryGetRoutePlan(brigade.Id, out var route) && route.IsActive)
                    return BattleBrigadeTransferFailureReason.ActiveRoute;
            }
            else
            {
                if (!state.IsExternal || state.ExternalParticipantId != request.ExternalParticipantId)
                    return BattleBrigadeTransferFailureReason.ExternalBindingMismatch;

                if (request.Kind == BattleBrigadeTransferKind.CompleteLoss)
                    return brigade.IsDisbanded ? BattleBrigadeTransferFailureReason.None : BattleBrigadeTransferFailureReason.BrigadeStillAlive;
            }

            if (brigade.IsDisbanded)
                return BattleBrigadeTransferFailureReason.BrigadeDisbanded;

            if (!bastion.TryGetModule(request.ModuleId.Value, out ModuleInstance module))
                return BattleBrigadeTransferFailureReason.ModuleNotFound;

            if (module.TechnicalState == ModuleTechnicalState.Destroyed || module.ControlState != ModuleControlState.Friendly)
                return BattleBrigadeTransferFailureReason.ModuleUnavailable;

            return BattleBrigadeTransferFailureReason.None;
        }

        private static BattleBrigadeTransferFailureReason AssessTransferAccess(BattleBrigadeTransferRequest request,
            BattleSpace movedSpace, bool requireAccess)
        {
            if (request.Kind == BattleBrigadeTransferKind.CompleteLoss)
                return BattleBrigadeTransferFailureReason.None;

            if (request.Access == null)
                return requireAccess ? BattleBrigadeTransferFailureReason.AccessRequired : BattleBrigadeTransferFailureReason.None;

            if (!movedSpace.TryGetParticipant(request.OwnerParticipantId, out BattleParticipant owner))
                return BattleBrigadeTransferFailureReason.OwnerNotFound;

            BattleParticipant external = request.Arrival;
            if (request.Kind == BattleBrigadeTransferKind.Return &&
                !movedSpace.TryGetParticipant(request.ExternalParticipantId, out external))
                return BattleBrigadeTransferFailureReason.ExternalBindingMismatch;

            return request.Access.Assess(owner, external.Position);
        }

        private void CommitBrigadeTransfer(BattleBrigadeTransferRequest request)
        {
            var session = _localSessions[request.OwnerParticipantId];
            bool success;

            switch (request.Kind)
            {
                case BattleBrigadeTransferKind.Send:
                    success = session.TrySendBattleBrigadeOutside(request.BrigadeId, request.ModuleId.Value, request.ExternalParticipantId).IsSuccess;
                    break;
                case BattleBrigadeTransferKind.Return:
                    success = session.TryReturnBattleBrigadeFromOutside(request.BrigadeId, request.ExternalParticipantId, request.ModuleId.Value).IsSuccess;
                    break;
                default:
                    success = session.TryCompleteBattleExternalBrigadeLoss(request.BrigadeId, request.ExternalParticipantId);
                    break;
            }

            if (!success)
                throw new InvalidOperationException("Prepared brigade transfer could not be committed.");
        }

        public void BeginNextTurn(BattleTimeSnapshot expectedTime)
        {
            ValidateBoundary(expectedTime, TurnStage.TurnEnd);

            if (expectedTime.TurnNumber == int.MaxValue)
                throw new OverflowException("Battle turn number cannot advance.");

            try
            {
                foreach (BastionTurnSession session in _localSessions.Values)
                {
                    if (!session.BeginNextTurnForBattle().IsSuccess)
                        throw new InvalidOperationException("Local session could not begin the next turn.");
                }

                if (!_battle.TryBeginNextTurn(expectedTime).IsSuccess)
                    throw new InvalidOperationException("Battle could not begin the next turn.");

                ValidateAlignment();
                ConfirmedFirePlan = null;
            }
            catch
            {
                IsFaulted = true;
                throw;
            }
        }

        private void ValidateBoundary(BattleTimeSnapshot expectedTime, TurnStage stage)
        {
            if (IsFaulted)
                throw new InvalidOperationException("Faulted battle cannot be advanced.");

            if (expectedTime == null)
                throw new ArgumentNullException(nameof(expectedTime));

            if (!ReferenceEquals(CurrentTime, expectedTime))
                throw new InvalidOperationException("Battle time snapshot is stale or belongs to another session.");

            if (CurrentTime.Stage != stage)
                throw new InvalidOperationException("Requested operation is not valid at this battle stage.");

            ValidateAlignment();
        }

        private void ValidateAlignment()
        {
            foreach (BastionTurnSession session in _localSessions.Values)
            {
                TurnCycle cycle = session.Cycle;
                BattleTimeSnapshot time = CurrentTime;

                if (cycle.TurnNumber != time.TurnNumber || cycle.Stage != time.Stage ||
                    cycle.ActionPhaseCount != time.ActionPhaseCount || cycle.CurrentActionPhase != time.CurrentActionPhase)
                    throw new InvalidOperationException("Local session time does not match battle time.");
            }
        }
    }
}