using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Turns.Activities;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Resolution;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Turns
{
    /// <summary>
    /// Управляет жизненным циклом хода одного Bastion.
    ///
    /// Не содержит Unity API и не управляет View.
    /// M1: одна игровая машина.
    /// </summary>
    public sealed class BastionTurnSession
    {
        /// <summary>
        /// Prototype conversion from continuous power
        /// to energy generated during one Action Phase.
        /// Not a physical unit or final balance value.
        /// </summary>
        public const long DefaultEnergyUnitsPerPowerUnitPerPhase = 1;
        private readonly BrigadeWorkProfileCatalog _profiles;

        // Persistent automatic feed tasks. These jobs are NOT brigade orders.
        private readonly AmmoFeedDeliveryManager _ammoDeliveryManager;
        private readonly Dictionary<Guid, AmmoFeedDeliveryJob> _ammoDeliveryJobs =
            new Dictionary<Guid, AmmoFeedDeliveryJob>();

        public IReadOnlyCollection<AmmoFeedDeliveryJob> ActiveAmmoFeedDeliveryJobs =>
            _ammoDeliveryJobs.Values
                .Where(job => job.IsActive)
                .OrderBy(job => job.JobId)
                .ToArray();

        public IReadOnlyList<AmmoFeedPhaseEntry> LastAmmoFeedPhaseEntries { get; private set; } =
            Array.Empty<AmmoFeedPhaseEntry>();

        private readonly TurnPlanningCoordinator _planningCoordinator =
            new TurnPlanningCoordinator();

        private TurnPhaseResolver _resolver;
        private bool _managedByBattle;
        private Func<bool> _isBattleFaulted;
        private readonly object _clockAuthority = new object();

        private readonly Dictionary<Guid, ShieldConfigurationOrder> _plannedShieldOrders =
            new Dictionary<Guid, ShieldConfigurationOrder>();

        public IReadOnlyList<ShieldConfigurationOrder> PlannedShieldConfigurationOrders =>
            Array.AsReadOnly(_plannedShieldOrders.Values.OrderBy(order => order.ActionPhase)
                .ThenBy(order => order.ModuleId).ToArray());

        public IReadOnlyList<ShieldConfigurationOrder> ConfirmedShieldConfigurationOrders { get; private set; } =
            Array.Empty<ShieldConfigurationOrder>();

        private readonly List<ShieldConfigurationExecution> _shieldConfigurationJournal =
            new List<ShieldConfigurationExecution>();

        public IReadOnlyList<ShieldConfigurationExecution> ShieldConfigurationJournal =>
            Array.AsReadOnly(_shieldConfigurationJournal.ToArray());

        internal void BindToBattle(Func<bool> isBattleFaulted)
        {
            if (_managedByBattle)
                throw new InvalidOperationException("Local session is already managed by a battle.");

            if (isBattleFaulted == null)
                throw new ArgumentNullException(nameof(isBattleFaulted));

            Bastion.BindBattleAuthority(_clockAuthority);
            _isBattleFaulted = isBattleFaulted;
            _managedByBattle = true;
            Draft.BindMutationGuard(RequireOperationalBattle);
        }

        internal bool TryExecuteBattleFire(WeaponActionResourceBatch batch,
            out WeaponActionResourceBatchFailureReason failure)
        {
            RequireBattleOwnership();
            return batch.TryExecute(out failure, _profiles, _clockAuthority);
        }

        internal void CommitBattleCrewInjuries(BattleParticipant participant,
            IEnumerable<CrewBrigadeInjuryAssessment> assessments)
        {
            RequireBattleOwnership();
            if (participant == null || !ReferenceEquals(participant.Bastion, Bastion))
                throw new ArgumentException("Injury participant must belong to this session.", nameof(participant));
            if (Cycle.Stage != TurnStage.ActionResolution || !Cycle.CurrentActionPhase.HasValue)
                throw new InvalidOperationException("Injury commit requires an active Action Phase.");
            BattleCrewInjuryCommitter.Apply(Bastion, assessments, _clockAuthority);
        }

        // Transfers are committed after local phase completion, before the
        // coordinator publishes the spatial roster. Do not advance clocks here.
        internal BrigadeOperationalResult TrySendBattleBrigadeOutside(Guid brigadeId, Guid sourceModuleId,
            Guid externalParticipantId)
        {
            RequireBattleOwnership();
            return Bastion.TrySendBrigadeOutside(brigadeId, sourceModuleId, externalParticipantId, _clockAuthority);
        }

        internal BrigadeOperationalResult TryReturnBattleBrigadeFromOutside(Guid brigadeId, Guid externalParticipantId,
            Guid targetModuleId)
        {
            RequireBattleOwnership();
            return Bastion.TryReturnBrigadeFromOutside(brigadeId, externalParticipantId, targetModuleId, _clockAuthority);
        }

        internal bool TryCompleteBattleExternalBrigadeLoss(Guid brigadeId, Guid externalParticipantId)
        {
            RequireBattleOwnership();
            return Bastion.TryCompleteExternalBrigadeLoss(brigadeId, externalParticipantId, _clockAuthority);
        }

        /// <summary>Planning-boundary configuration, not an Action Phase step.</summary>
        public bool TryRequestShieldConfiguration(Guid moduleId, ShieldCoverageMode mode,
            GridDirection? direction)
        {
            RequireStandalone();
            return RequestShieldConfigurationCore(moduleId, mode, direction);
        }

        internal bool TryRequestBattleShieldConfiguration(Guid moduleId, ShieldCoverageMode mode,
            GridDirection? direction)
        {
            RequireBattleOwnership();
            return RequestShieldConfigurationCore(moduleId, mode, direction);
        }

        private bool RequestShieldConfigurationCore(Guid moduleId, ShieldCoverageMode mode,
            GridDirection? direction)
        {
            if (Cycle.Stage != TurnStage.Planning)
                throw new InvalidOperationException("Shield configuration is only accepted during planning.");
            return Bastion.TryRequestShieldConfiguration(moduleId, mode, direction, _clockAuthority);
        }

        /// <summary>Draft a module-scoped command without changing its live field.</summary>
        public bool TryScheduleShieldConfiguration(Guid moduleId, int actionPhase,
            ShieldCoverageMode mode, GridDirection? direction)
        {
            RequireStandalone();
            return ScheduleShieldConfigurationCore(moduleId, actionPhase, mode, direction);
        }

        internal bool TryScheduleBattleShieldConfiguration(Guid moduleId, int actionPhase,
            ShieldCoverageMode mode, GridDirection? direction)
        {
            RequireBattleOwnership();
            return ScheduleShieldConfigurationCore(moduleId, actionPhase, mode, direction);
        }

        private bool ScheduleShieldConfigurationCore(Guid moduleId, int actionPhase,
            ShieldCoverageMode mode, GridDirection? direction)
        {
            RequireShieldPlanning();
            if (actionPhase < 1 || actionPhase > Cycle.ActionPhaseCount ||
                !Bastion.TryGetModule(moduleId, out var module) || module.Shield == null ||
                module.TechnicalState == ModuleTechnicalState.Destroyed ||
                module.ControlState != ModuleControlState.Friendly ||
                (direction.HasValue && !Enum.IsDefined(typeof(GridDirection), direction.Value)))
                return false;

            // Validate static capability/geometry independently of current setup
            // progress. Live state will be revalidated at the scheduled phase.
            var validation = new ShieldModuleState(module.Shield.Definition);
            if (!validation.TryRequestConfiguration(Bastion.HullMask, module.Position, mode, direction, out _))
                return false;

            // One draft command per module per turn. Editing replaces it, not
            // the field itself; a rejected edit leaves the previous command intact.
            _plannedShieldOrders[moduleId] = new ShieldConfigurationOrder(Cycle.TurnNumber,
                actionPhase, moduleId, mode, direction);
            return true;
        }

        public bool TryCancelScheduledShieldConfiguration(Guid moduleId)
        {
            RequireStandalone();
            RequireShieldPlanning();
            return _plannedShieldOrders.Remove(moduleId);
        }

        internal bool TryCancelScheduledBattleShieldConfiguration(Guid moduleId)
        {
            RequireBattleOwnership();
            RequireShieldPlanning();
            return _plannedShieldOrders.Remove(moduleId);
        }

        private void RequireShieldPlanning()
        {
            if (Cycle.Stage != TurnStage.Planning)
                throw new InvalidOperationException("Shield orders can only be edited during planning.");
        }

        // Managed sessions enter a phase only after the battle and ALL local
        // clocks agree. No preview or explicit budget opening executes orders.
        internal void ApplyBattleShieldOrdersForEnteredPhase()
        {
            RequireBattleOwnership();
            ApplyShieldOrdersForEnteredPhase();
        }

        private void ApplyShieldOrdersForEnteredPhase()
        {
            Bastion.RequireTurnSessionAuthority(_clockAuthority);
            if (Cycle.Stage != TurnStage.ActionResolution || !Cycle.CurrentActionPhase.HasValue)
                return;

            foreach (var order in ConfirmedShieldConfigurationOrders)
            {
                if (order.TurnNumber != Cycle.TurnNumber || order.ActionPhase != Cycle.CurrentActionPhase.Value ||
                    _shieldConfigurationJournal.Any(entry => ReferenceEquals(entry.Order, order)))
                    continue;

                Bastion.TryGetModule(order.ModuleId, out var module);
                var before = module?.Shield;
                // Recheck the live module, geometry and setup progress using the
                // same authoritative configuration operation as immediate requests.
                bool accepted = Bastion.TryRequestShieldConfiguration(order.ModuleId, order.Mode,
                    order.Direction, _clockAuthority);
                var after = module?.Shield;
                var status = !accepted ? ShieldConfigurationExecutionStatus.Rejected :
                    ReferenceEquals(before, after) ? ShieldConfigurationExecutionStatus.Unchanged :
                    ShieldConfigurationExecutionStatus.Applied;
                _shieldConfigurationJournal.Add(new ShieldConfigurationExecution(order, status, before, after));
            }
        }

        // Synchronous owner operation for a single new contact, not a phase
        // transition. The caller must establish delivery identity and ordering.
        internal BattleShieldContactAssessment ResolveBattleShieldContact(BattleParticipant participant,
            Guid moduleId, PhaseGridEnergyBudget budget, BattlePosition start, BattlePosition end,
            int boundaryIndex, ArmorDirectedImpactKind kind, long incomingUnits, Guid? sourceParticipantId = null,
            WeaponDeliveryProfile deliveryProfile = null, bool areaSample = false)
        {
            RequireBattleOwnership();
            Bastion.RequireTurnSessionAuthority(_clockAuthority);
            if (Cycle.Stage != TurnStage.ActionResolution || !Cycle.CurrentActionPhase.HasValue)
                throw new InvalidOperationException("Shield contact requires an active Action Phase.");
            if (participant == null || !ReferenceEquals(participant.Bastion, Bastion))
                throw new ArgumentException("Contact participant must belong to this session.", nameof(participant));
            // A detached, closed or wrong-phase budget must never authorize damage.
            if (budget != null && (budget.TurnNumber != Cycle.TurnNumber ||
                budget.ActionPhase != Cycle.CurrentActionPhase.Value))
                throw new InvalidOperationException("Shield contact budget belongs to a different phase.");
            var assessment = areaSample
                ? BattleShieldContactQuery.AssessArea(participant, moduleId, budget, start, end, boundaryIndex, incomingUnits)
                : BattleShieldContactQuery.Assess(participant, moduleId, budget, start, end,
                    boundaryIndex, kind, incomingUnits, sourceParticipantId, deliveryProfile);
            if (assessment.Status == BattleShieldContactStatus.Assessed)
            {
                if (!Bastion.TryGetModule(moduleId, out var module))
                    throw new InvalidOperationException("Shield module disappeared during contact resolution.");
                module.ApplyShieldContact(budget, assessment);
            }
            return assessment;
        }

        // The owner supplies a shield-only segment, bounded by the next other
        // obstacle. The full delivery traversal must interleave all contact types.
        internal BattleShieldPathResolution ResolveBattleShieldPath(BattleParticipant participant,
            PhaseGridEnergyBudget budget, BattlePosition start, BattlePosition end,
            ArmorDirectedImpactKind kind, long incomingUnits, Guid? sourceParticipantId = null,
            WeaponDeliveryProfile deliveryProfile = null, WeaponImpactProfile impactProfile = null)
        {
            RequireBattleOwnership();
            Bastion.RequireTurnSessionAuthority(_clockAuthority);
            if (Cycle.Stage != TurnStage.ActionResolution || !Cycle.CurrentActionPhase.HasValue)
                throw new InvalidOperationException("Shield path requires an active Action Phase.");
            if (participant == null || !ReferenceEquals(participant.Bastion, Bastion))
                throw new ArgumentException("Path participant must belong to this session.", nameof(participant));
            if (kind != ArmorDirectedImpactKind.Kinetic && kind != ArmorDirectedImpactKind.Thermal)
                throw new ArgumentOutOfRangeException(nameof(kind));
            if (incomingUnits < 0)
                throw new ArgumentOutOfRangeException(nameof(incomingUnits));

            // Reject invalid payload definitions before any contact can spend charge.
            BattleShieldPayloadQuery.ValidateProfiles(deliveryProfile, impactProfile);

            var geometry = BattleShieldPathQuery.Assess(participant, start, end);
            var contacts = new List<BattleShieldContactAssessment>();
            long remaining = incomingUnits;
            if (budget == null || budget.IsClosed || !Bastion.OwnsPhaseGridEnergyBudget(budget) ||
                budget.TurnNumber != Cycle.TurnNumber || budget.ActionPhase != Cycle.CurrentActionPhase.Value)
                return new BattleShieldPathResolution(geometry, BattleShieldPathResolutionStatus.BudgetUnavailable,
                    kind, incomingUnits, remaining, contacts);
            if (!geometry.IsComplete)
                return new BattleShieldPathResolution(geometry, BattleShieldPathResolutionStatus.GeometryUnavailable,
                    kind, incomingUnits, remaining, contacts);

            foreach (var candidate in geometry.Contacts)
            {
                if (remaining == 0)
                    break;
                if (!Bastion.TryGetModule(candidate.ModuleId, out var module) || module.Shield == null)
                    throw new InvalidOperationException("Shield disappeared during path resolution.");
                // A corner group must never become two hits, or one arbitrarily
                // selected hit. Inactive or explicitly bypassed fields can pass
                // without resolving an absorbing boundary; the raw group stays in Geometry.
                if (!candidate.IsStrictCrossing && deliveryProfile?.BypassesShields != true &&
                    module.Shield.IsFieldActive(module.HasShieldMaintenancePower(budget)))
                    return new BattleShieldPathResolution(geometry, BattleShieldPathResolutionStatus.UnresolvedContact,
                        kind, incomingUnits, remaining, contacts, candidate);

                // Always assess against the live field, not the geometry snapshot:
                // a prior crossing may already have depleted this same module.
                var assessment = ResolveBattleShieldContact(participant, candidate.ModuleId, budget, start, end,
                    candidate.Contacts[0].BoundaryIndex, kind, remaining, sourceParticipantId, deliveryProfile);
                if (!assessment.IsResolved)
                    return new BattleShieldPathResolution(geometry, BattleShieldPathResolutionStatus.UnresolvedContact,
                        kind, incomingUnits, remaining, contacts, candidate);
                contacts.Add(assessment);
                var reaction = BattleShieldPayloadQuery.Assess(assessment, deliveryProfile, impactProfile);
                remaining = reaction.RemainingDirectedUnits.Value;
                if (reaction.Status == BattleShieldPayloadStatus.PayloadReleased)
                {
                    // The original directed path is finished. The separate area
                    // effect belongs to a later delivery owner, not to this loop.
                    return new BattleShieldPathResolution(geometry, BattleShieldPathResolutionStatus.PayloadReleased,
                        kind, incomingUnits, remaining, contacts, releasedPayload: reaction);
                }
            }
            var status = remaining == 0 ? BattleShieldPathResolutionStatus.Stopped : BattleShieldPathResolutionStatus.Completed;
            return new BattleShieldPathResolution(geometry, status, kind, incomingUnits, remaining, contacts);
        }

        private void RequireStandalone()
        {
            if (_managedByBattle)
                throw new InvalidOperationException("Use the battle coordinator to advance this local session.");
        }

        private void RequireBattleOwnership()
        {
            if (!_managedByBattle)
                throw new InvalidOperationException("Local session is not managed by a battle.");
            RequireOperationalBattle();
        }

        // The coordinator owns the only fault flag. Retained session references
        // must not authorize new writes after an irreversible phase failure.
        private void RequireOperationalBattle()
        {
            if (_managedByBattle && _isBattleFaulted())
                throw new InvalidOperationException("Faulted battle cannot be modified.");
        }

        public Bastion Bastion { get; }

        public TurnCycle Cycle { get; }

        public TurnPlanDraft Draft { get; private set; }

        public ConfirmedTurnPlan ConfirmedPlan { get; private set; }

        public OrderExecutionRegistry ExecutionRegistry { get; }
        /// <summary>
        /// Total energy added to installed accumulators
        /// during the last successfully resolved Action Phase.
        /// </summary>
        public long LastChargedEnergyUnits { get; private set; }
        public PhaseResolutionResult LastPhaseResult { get; private set; }
        private readonly Dictionary<Guid, BrigadeRoutePlan> _routePlans =
            new Dictionary<Guid, BrigadeRoutePlan>();

        private readonly Dictionary<Guid, MoveBrigadeOrder> _scheduledRouteMoves =
            new Dictionary<Guid, MoveBrigadeOrder>();

        public IReadOnlyList<BrigadeRoutePlan> RoutePlans =>
            _routePlans.Values
                .OrderBy(plan => plan.BrigadeId)
                .ToArray();

        public bool TryGetRoutePlan(
            Guid brigadeId,
            out BrigadeRoutePlan routePlan)
        {
            return _routePlans.TryGetValue(brigadeId, out routePlan);
        }

        public BastionTurnSession(
            Bastion bastion,
            BrigadeWorkProfileCatalog profiles,
            int actionPhaseCount = TurnCycle.DefaultActionPhaseCount)
        {
            Bastion = bastion ??
                throw new ArgumentNullException(nameof(bastion));
            Bastion.EnsureTurnSessionAvailable();

            _ammoDeliveryManager = new AmmoFeedDeliveryManager(Bastion.ResourceSupplyGrid);

            _profiles = profiles ??
                throw new ArgumentNullException(nameof(profiles));

            Cycle = new TurnCycle(
                TurnCycle.FirstTurnNumber,
                actionPhaseCount,
                CaptureParticipants());

            ExecutionRegistry = new OrderExecutionRegistry(_clockAuthority);

            Draft = CreateDraft();

            // Claim only after all constructor validation has succeeded.
            Cycle.BindTransitionOwner(_clockAuthority);
            Bastion.ClaimTurnSession(_clockAuthority);
        }

        internal void ReleaseOwnershipAfterFailedConstruction()
        {
            Bastion.ReleaseTurnSessionAfterFailedConstruction(_clockAuthority);
        }

        /// <summary>
        /// Plan one automatic, crew-independent full-package delivery.
        /// No package is withdrawn until the final successful Action Phase.
        /// This is not a brigade Order and needs no brigade phase reservation.
        /// </summary>
        public AmmoFeedDeliveryStartFailureReason TryPlanAmmoFeedDelivery(
            AmmoFeedLineState line,
            AmmoPackageDefinition package,
            out AmmoFeedDeliveryJob job)
        {
            RequireOperationalBattle();

            job = null;
            if (Cycle.Stage != TurnStage.Planning)
                return AmmoFeedDeliveryStartFailureReason.PlanningNotActive;

            AmmoFeedDeliveryStartFailureReason reason =
                _ammoDeliveryManager.TryStart(line, package, out job);

            if (reason == AmmoFeedDeliveryStartFailureReason.None)
                _ammoDeliveryJobs.Add(job.JobId, job);

            return reason;
        }

        /// <summary>
        /// Cancel an automatic feed task during Planning; releases reservation.
        /// Active Action Resolution cannot be silently edited.
        /// </summary>
        public bool TryCancelAmmoFeedDelivery(Guid jobId)
        {
            RequireOperationalBattle();

            return Cycle.Stage == TurnStage.Planning &&
                _ammoDeliveryManager.TryCancel(jobId);
        }

        public MovePlanningResult TryPlanMove(
            Guid brigadeId,
            Guid targetModuleId,
            int actionPhase)
        {
            RequireOperationalBattle();

            MovePlanningResult Reject(MovePlanningFailureReason reason)
            {
                return MovePlanningResult.Rejected(reason);
            }

            if (Cycle.Stage != TurnStage.Planning)
                return Reject(MovePlanningFailureReason.PlanningNotActive);

            if (actionPhase < 1 ||
                actionPhase > Cycle.ActionPhaseCount)
            {
                return Reject(
                    MovePlanningFailureReason.ActionPhaseOutOfRange);
            }

            if (!Cycle.ActiveBrigades.Any(p =>
                    p.BrigadeId == brigadeId))
            {
                return Reject(
                    MovePlanningFailureReason.BrigadeNotParticipant);
            }

            if (!Bastion.TryGetBrigade(
                    brigadeId, out Brigade brigade) ||
                brigade.IsDisbanded)
            {
                return Reject(
                    MovePlanningFailureReason.BrigadeUnavailable);
            }

            if (_routePlans.TryGetValue(
                    brigadeId, out BrigadeRoutePlan activeRoute) &&
                activeRoute.IsActive)
            {
                return Reject(
                    MovePlanningFailureReason.BrigadeMoveAlreadyPlanned);
            }

            if (Draft.Orders.OfType<MoveBrigadeOrder>()
                .Any(order => order.BrigadeId == brigadeId))
            {
                return Reject(
                    MovePlanningFailureReason.BrigadeMoveAlreadyPlanned);
            }

            if (Draft.PhaseReservations.Any(r =>
                    r.BrigadeId == brigadeId &&
                    r.ActionPhase == actionPhase))
            {
                return Reject(
                    MovePlanningFailureReason.BrigadePhaseReserved);
            }

            if (!Bastion.TryGetBrigadeLocation(
                    brigadeId, out ModuleInstance source))
            {
                return Reject(
                    MovePlanningFailureReason.BrigadeNotDeployed);
            }

            if (source.Id == targetModuleId)
                return Reject(MovePlanningFailureReason.SameModule);

            if (targetModuleId == Guid.Empty ||
                !Bastion.TryGetModule(targetModuleId, out _))
            {
                return Reject(
                    MovePlanningFailureReason.TargetModuleNotFound);
            }

            // Один MoveBrigadeOrder = один прямой переход.
            // Многошаговый маршрут здесь не разворачиваем.
            ModulePassage selectedPassage = null;

            foreach (ModulePassage passage in
                    Bastion.Passages.OrderBy(p => p.Id))
            {
                if (!passage.ConnectsModule(source.Id) ||
                    !passage.ConnectsModule(targetModuleId))
                {
                    continue;
                }

                BrigadeMoveAssessment assessment =
                    Bastion.AssessBrigadeMove(
                        brigadeId,
                        source.Id,
                        targetModuleId,
                        passage.Id);

                if (assessment.IsAllowed)
                {
                    selectedPassage = passage;
                    break;
                }
            }

            if (selectedPassage == null)
            {
                return Reject(
                    MovePlanningFailureReason.NoTraversablePassage);
            }

            var order = new MoveBrigadeOrder(
                Guid.NewGuid(),
                brigadeId,
                source.Id,
                targetModuleId,
                selectedPassage.Id);

            var reservation = new PhaseReservation(
                order.OrderId,
                actionPhase,
                brigadeId);

            if (!Draft.TryAddOrderWithReservation(order, reservation))
            {
                return Reject(
                    MovePlanningFailureReason.PlanRegistrationFailed);
            }

            return MovePlanningResult.Success(order);
        }

        public WeaponPreparationPlanningResult TryPlanWeaponPreparation(
            Guid brigadeId,
            Guid moduleId,
            string mountKey,
            int actionPhase)
        {
            RequireOperationalBattle();

            WeaponPreparationPlanningResult Reject(
                WeaponPreparationPlanningFailureReason reason)
            {
                return WeaponPreparationPlanningResult.Rejected(reason);
            }

            if (Cycle.Stage != TurnStage.Planning)
            {
                return Reject(
                    WeaponPreparationPlanningFailureReason.PlanningNotActive);
            }

            if (actionPhase < 1 ||
                actionPhase > Cycle.ActionPhaseCount)
            {
                return Reject(
                    WeaponPreparationPlanningFailureReason.ActionPhaseOutOfRange);
            }

            if (!Cycle.ActiveBrigades.Any(
                    participant => participant.BrigadeId == brigadeId))
            {
                return Reject(
                    WeaponPreparationPlanningFailureReason.BrigadeNotParticipant);
            }

            if (Draft.PhaseReservations.Any(
                    reservation =>
                        reservation.BrigadeId == brigadeId &&
                        reservation.ActionPhase == actionPhase))
            {
                return Reject(
                    WeaponPreparationPlanningFailureReason.BrigadePhaseReserved);
            }

            if (moduleId == Guid.Empty)
            {
                return WeaponPreparationPlanningResult.RejectedDomain(
                    WeaponMountPreparationFailureReason.ModuleNotFound);
            }

            if (string.IsNullOrWhiteSpace(mountKey))
            {
                return WeaponPreparationPlanningResult.RejectedDomain(
                    WeaponMountPreparationFailureReason.WeaponMountNotFound);
            }

            var order = new PrepareWeaponMountOrder(
                Guid.NewGuid(),
                brigadeId,
                moduleId,
                mountKey);

            WeaponMountPreparationFailureReason domainReason =
                WeaponMountPreparationAssessor.Assess(
                    Bastion,
                    order);

            if (domainReason != WeaponMountPreparationFailureReason.None)
            {
                return WeaponPreparationPlanningResult.RejectedDomain(
                    domainReason);
            }

            var reservation = new PhaseReservation(
                order.OrderId,
                actionPhase,
                brigadeId);

            if (!Draft.TryAddOrderWithReservation(order, reservation))
            {
                return Reject(
                    WeaponPreparationPlanningFailureReason.PlanRegistrationFailed);
            }

            return WeaponPreparationPlanningResult.Success(order);
        }

        public WeaponReloadPlanningResult TryPlanWeaponReload(
            Guid brigadeId,
            Guid moduleId,
            string mountKey,
            int actionPhase)
        {
            RequireOperationalBattle();

            WeaponReloadPlanningResult Reject(
                WeaponReloadPlanningFailureReason reason)
            {
                return WeaponReloadPlanningResult.Rejected(reason);
            }

            if (Cycle.Stage != TurnStage.Planning)
            {
                return Reject(
                    WeaponReloadPlanningFailureReason.PlanningNotActive);
            }

            if (actionPhase < 1 ||
                actionPhase > Cycle.ActionPhaseCount)
            {
                return Reject(
                    WeaponReloadPlanningFailureReason.ActionPhaseOutOfRange);
            }

            if (!Cycle.ActiveBrigades.Any(
                    participant => participant.BrigadeId == brigadeId))
            {
                return Reject(
                    WeaponReloadPlanningFailureReason.BrigadeNotParticipant);
            }

            if (Draft.PhaseReservations.Any(
                    reservation =>
                        reservation.BrigadeId == brigadeId &&
                        reservation.ActionPhase == actionPhase))
            {
                return Reject(
                    WeaponReloadPlanningFailureReason.BrigadePhaseReserved);
            }

            if (moduleId == Guid.Empty)
            {
                return WeaponReloadPlanningResult.RejectedDomain(
                    WeaponMountReloadFailureReason.ModuleNotFound);
            }

            if (string.IsNullOrWhiteSpace(mountKey))
            {
                return WeaponReloadPlanningResult.RejectedDomain(
                    WeaponMountReloadFailureReason.WeaponMountNotFound);
            }

            var order = new ReloadWeaponMountOrder(
                Guid.NewGuid(),
                brigadeId,
                moduleId,
                mountKey);

            WeaponMountReloadFailureReason domainReason =
                WeaponMountReloadAssessor.Assess(
                    Bastion,
                    order);

            if (domainReason != WeaponMountReloadFailureReason.None)
            {
                return WeaponReloadPlanningResult.RejectedDomain(
                    domainReason);
            }

            var reservation = new PhaseReservation(
                order.OrderId,
                actionPhase,
                brigadeId);

            if (!Draft.TryAddOrderWithReservation(order, reservation))
            {
                return Reject(
                    WeaponReloadPlanningFailureReason.PlanRegistrationFailed);
            }

            return WeaponReloadPlanningResult.Success(order);
        }

        public RoutePlanningResult TryPlanRoute(
            Guid brigadeId,
            Guid targetModuleId,
            int startActionPhase)
        {
            RequireOperationalBattle();

            RoutePlanningResult Reject(MovePlanningFailureReason reason)
            {
                return RoutePlanningResult.Rejected(reason);
            }

            if (Cycle.Stage != TurnStage.Planning)
                return Reject(MovePlanningFailureReason.PlanningNotActive);

            if (startActionPhase < 1 ||
                startActionPhase > Cycle.ActionPhaseCount)
            {
                return Reject(
                    MovePlanningFailureReason.ActionPhaseOutOfRange);
            }

            if (!Cycle.ActiveBrigades.Any(p => p.BrigadeId == brigadeId))
            {
                return Reject(
                    MovePlanningFailureReason.BrigadeNotParticipant);
            }

            if (!Bastion.TryGetBrigade(brigadeId, out Brigade brigade) ||
                brigade.IsDisbanded)
            {
                return Reject(
                    MovePlanningFailureReason.BrigadeUnavailable);
            }

            if (_routePlans.TryGetValue(brigadeId, out BrigadeRoutePlan existing) &&
                existing.IsActive)
            {
                return Reject(
                    MovePlanningFailureReason.BrigadeMoveAlreadyPlanned);
            }

            // Пока одна бригада получает либо один обычный Move,
            // либо один маршрут за ход.
            if (Draft.Orders.OfType<IBrigadeScopedOrder>()
                    .Any(order => order.BrigadeId == brigadeId) ||
                Draft.PhaseReservations.Any(
                    reservation => reservation.BrigadeId == brigadeId))
            {
                return Reject(
                    MovePlanningFailureReason.BrigadeMoveAlreadyPlanned);
            }

            if (!Bastion.TryGetBrigadeLocation(
                    brigadeId, out ModuleInstance source))
            {
                return Reject(
                    MovePlanningFailureReason.BrigadeNotDeployed);
            }

            if (source.Id == targetModuleId)
                return Reject(MovePlanningFailureReason.SameModule);

            if (targetModuleId == Guid.Empty ||
                !Bastion.TryGetModule(targetModuleId, out _))
            {
                return Reject(
                    MovePlanningFailureReason.TargetModuleNotFound);
            }

            ModuleRouteSearchResult search =
                Bastion.FindModuleRoute(source.Id, targetModuleId);

            if (!search.IsSuccess || search.Route.StepCount == 0)
            {
                return Reject(
                    MovePlanningFailureReason.NoTraversablePassage);
            }

            var routePlan = new BrigadeRoutePlan(
                brigadeId,
                search.Route);

            if (!TryScheduleRouteSteps(routePlan, startActionPhase))
            {
                return Reject(
                    MovePlanningFailureReason.PlanRegistrationFailed);
            }

            // Публикуем маршрут только после регистрации приказов.
            routePlan.BindOwner(_clockAuthority);
            _routePlans[brigadeId] = routePlan;

            return RoutePlanningResult.Success(routePlan);
        }

        public TurnPlanningConfirmationResult ConfirmPlanning()
        {
            RequireStandalone();
            return ConfirmPlanningCore();
        }

        internal TurnPlanningConfirmationResult ConfirmPlanningForBattle()
        {
            RequireBattleOwnership();
            return ConfirmPlanningCore();
        }

        private TurnPlanningConfirmationResult ConfirmPlanningCore()
        {
            TurnPlanningConfirmationResult result =
                _planningCoordinator.TryConfirmPlan(Cycle, Draft, _clockAuthority);

            if (!result.IsSuccess)
            {
                return result;
            }

            ConfirmedPlan = result.ConfirmedPlan;
            ConfirmedShieldConfigurationOrders = PlannedShieldConfigurationOrders;

            _resolver = new TurnPhaseResolver(
                Cycle,
                ConfirmedPlan,
                ExecutionRegistry,
                brigadeId => ModuleWorkActivityResolver.Resolve(
                    Bastion, brigadeId),
                Bastion,
                _profiles);

            if (!_managedByBattle)
                ApplyShieldOrdersForEnteredPhase();

            return result;
        }

        /// <summary>
        /// Provides the single grid energy budget of the active phase.
        /// Planning and TurnEnd cannot open an energy budget.
        /// </summary>
        public PhaseGridEnergyBudget GetCurrentPhaseGridEnergyBudget()
        {
            RequireOperationalBattle();

            if (_resolver == null ||
                Cycle.Stage != TurnStage.ActionResolution ||
                !Cycle.CurrentActionPhase.HasValue)
            {
                throw new InvalidOperationException(
                    "No active Action Phase for grid energy allocation.");
            }

            return Bastion.GetOrCreatePhaseGridEnergyBudget(
                Cycle.TurnNumber,
                Cycle.CurrentActionPhase.Value,
                DefaultEnergyUnitsPerPowerUnitPerPhase,
                _clockAuthority);
        }

        public PhaseResolutionResult ResolveCurrentPhase()
        {
            RequireStandalone();
            var prepared = PrepareCurrentPhaseCore();
            prepared.CommitWorld();
            return prepared.Complete();
        }

        internal (Action CommitWorld, Func<PhaseResolutionResult> Complete) PrepareCurrentPhaseForBattle(
            IReadOnlyCollection<WeaponActionResourceRequest> fireRequests)
        {
            RequireBattleOwnership();
            return PrepareCurrentPhaseCore(fireRequests);
        }

        private (Action CommitWorld, Func<PhaseResolutionResult> Complete) PrepareCurrentPhaseCore(
            IReadOnlyCollection<WeaponActionResourceRequest> fireRequests = null)
        {
            if (_resolver == null ||
                Cycle.Stage != TurnStage.ActionResolution ||
                !Cycle.CurrentActionPhase.HasValue)
            {
                throw new InvalidOperationException(
                    "No active Action Phase to resolve.");
            }

            // ResolvePhase advances TurnCycle, so capture the phase FIRST.
            int resolvedTurn = Cycle.TurnNumber;
            int resolvedActionPhase = Cycle.CurrentActionPhase.Value;

            // The battle coordinator prepares and commits power for all participants.
            // Standalone sessions must use the same boundary, including phases
            // without accumulators or a pre-opened grid budget.
            var distribution = _managedByBattle ? null : Bastion.PreviewPhasePowerDistribution(
                resolvedTurn, resolvedActionPhase, DefaultEnergyUnitsPerPowerUnitPerPhase);

            var prepared = _resolver.PreparePhase(resolvedActionPhase, fireRequests, _clockAuthority);
            ValidatePreparedRouteProgress(prepared.Result);
            return (CommitWorld, Complete);

            void CommitWorld()
            {
                if (distribution != null)
                    Bastion.CommitPreparedPhasePower(resolvedTurn, resolvedActionPhase,
                        DefaultEnergyUnitsPerPowerUnitPerPhase, distribution);

                prepared.CommitWorld();
            }

            PhaseResolutionResult Complete() =>
                CompletePreparedPhase(prepared.Complete(), resolvedTurn, resolvedActionPhase);
        }

        // Route bookkeeping must agree with the already prepared movement journal
        // before any power, weapons or world actions are committed.
        private void ValidatePreparedRouteProgress(PhaseResolutionResult result)
        {
            foreach (OrderPhaseJournalEntry entry in result.OrderEntries)
            {
                if (!_scheduledRouteMoves.TryGetValue(entry.OrderId, out MoveBrigadeOrder move))
                    continue;

                if (move == null || move.OrderId != entry.OrderId ||
                    !ConfirmedPlan.Orders.Any(order => ReferenceEquals(order, move)) ||
                    !_routePlans.TryGetValue(move.BrigadeId, out BrigadeRoutePlan routePlan))
                    throw new InvalidOperationException("Scheduled move does not match its confirmed route order.");

                // A failed transition is a normal gameplay outcome. The existing
                // completion logic marks the route blocked, without advancing it.
                if (!routePlan.IsActive || !entry.WasCommitted ||
                    entry.OutcomeKind != OrderExecutionOutcomeKind.Completed)
                    continue;

                ModuleRouteStep step = routePlan.NextStep;
                if (step.PassageId != move.PassageId ||
                    step.FromModuleId != move.SourceModuleId ||
                    step.ToModuleId != move.TargetModuleId)
                    throw new InvalidOperationException("Prepared move does not match route progress.");
            }
        }

        private PhaseResolutionResult CompletePreparedPhase(PhaseResolutionResult result, int resolvedTurn, int resolvedActionPhase)
        {
            foreach (OrderPhaseJournalEntry entry in result.OrderEntries)
            {
                if (!_scheduledRouteMoves.TryGetValue(
                        entry.OrderId, out MoveBrigadeOrder move))
                {
                    continue;
                }

                BrigadeRoutePlan routePlan = _routePlans[move.BrigadeId];

                if (!routePlan.IsActive)
                    continue;

                if (!entry.WasCommitted ||
                    entry.OutcomeKind != OrderExecutionOutcomeKind.Completed)
                {
                    routePlan.TryMarkBlocked(_clockAuthority);
                    continue;
                }

                // Сверяем итоговый мир с ожидаемым переходом.
                if (!Bastion.TryGetBrigadeLocation(
                        move.BrigadeId, out ModuleInstance actual) ||
                    actual.Id != move.TargetModuleId)
                {
                    throw new InvalidOperationException(
                        "Completed move does not match Bastion location.");
                }

                if (!routePlan.TryAdvance(
                        move.PassageId,
                        move.SourceModuleId,
                        move.TargetModuleId,
                        _clockAuthority))
                {
                    throw new InvalidOperationException(
                        "Completed move does not match route progress.");
                }
            }

            // Advance automatic mechanized deliveries only after a SUCCESSFUL
            // world phase. Use the phase that was just resolved, not the next one.
            // Fixed ordering is important for shared warehouse throughput.
            var feedEntries = new List<AmmoFeedPhaseEntry>();
            foreach (AmmoFeedDeliveryJob job in _ammoDeliveryJobs.Values
                .Where(item => item.IsActive)
                .OrderBy(item => item.Line.Definition.LineKey, StringComparer.Ordinal)
                .ThenBy(item => item.JobId))
            {
                AmmoFeedDeliveryResult feedResult = _ammoDeliveryManager.Advance(
                    job.JobId, resolvedTurn, resolvedActionPhase);
                feedEntries.Add(new AmmoFeedPhaseEntry(
                    job.JobId, resolvedTurn, resolvedActionPhase, feedResult));
            }
            LastAmmoFeedPhaseEntries = feedEntries.AsReadOnly();

            LastChargedEnergyUnits =
                Bastion.ResolveAccumulatorCharging(
                    resolvedTurn,
                    resolvedActionPhase,
                    DefaultEnergyUnitsPerPowerUnitPerPhase,
                    _clockAuthority);

            LastPhaseResult = result;
            // Old-phase recharge/closure is complete. Only now may a new
            // configuration begin, so it cannot consume a setup phase early.
            if (!_managedByBattle)
                ApplyShieldOrdersForEnteredPhase();

            return result;
        }

        public TurnTransitionResult BeginNextTurn()
        {
            RequireStandalone();
            return BeginNextTurnCore();
        }

        internal TurnTransitionResult BeginNextTurnForBattle()
        {
            RequireBattleOwnership();
            return BeginNextTurnCore();
        }

        private TurnTransitionResult BeginNextTurnCore()
        {
            TurnTransitionResult transition =
                Cycle.TryBeginNextTurn(CaptureParticipants(), _clockAuthority);

            if (!transition.IsSuccess)
            {
                return transition;
            }

            Draft = CreateDraft();
            ConfirmedPlan = null;
            _plannedShieldOrders.Clear();
            ConfirmedShieldConfigurationOrders = Array.Empty<ShieldConfigurationOrder>();
            _shieldConfigurationJournal.Clear();
            LastPhaseResult = null;
            LastChargedEnergyUnits = 0;
            LastAmmoFeedPhaseEntries = Array.Empty<AmmoFeedPhaseEntry>();
            _resolver = null;

            // Старые приказы уже относятся к предыдущему ходу.
            _scheduledRouteMoves.Clear();

            // Продолжаем только активные, незавершённые маршруты.
            foreach (BrigadeRoutePlan routePlan in
                    _routePlans.Values
                        .Where(plan => plan.IsActive)
                        .OrderBy(plan => plan.BrigadeId)
                        .ToArray())
            {
                if (!TryScheduleRouteSteps(routePlan, firstActionPhase: 1))
                {
                    // Например, бригада исчезла, сменила положение
                    // или её следующий переход перестал быть доступным.
                    routePlan.TryMarkBlocked(_clockAuthority);
                }
            }

            return transition;
        }

        private bool TryScheduleRouteSteps(
            BrigadeRoutePlan routePlan,
            int firstActionPhase)
        {
            if (routePlan == null)
                throw new ArgumentNullException(nameof(routePlan));

            if (!routePlan.IsActive ||
                firstActionPhase < 1 ||
                firstActionPhase > Cycle.ActionPhaseCount)
            {
                return false;
            }

            // Сверяем ожидаемую позицию с реальным Bastion.
            if (!Bastion.TryGetBrigadeLocation(
                    routePlan.BrigadeId, out ModuleInstance current) ||
                current.Id != routePlan.CurrentModuleId)
            {
                return false;
            }

            // Только первый шаг можно проверить целиком сейчас.
            // Последующие должны проверяться в момент исполнения.
            ModuleRouteStep firstStep = routePlan.NextStep;

            BrigadeMoveAssessment firstAssessment =
                Bastion.AssessBrigadeMove(
                    routePlan.BrigadeId,
                    firstStep.FromModuleId,
                    firstStep.ToModuleId,
                    firstStep.PassageId);

            if (!firstAssessment.IsAllowed)
                return false;

            int availablePhases =
                Cycle.ActionPhaseCount - firstActionPhase + 1;

            int stepCount = Math.Min(
                routePlan.RemainingStepCount,
                availablePhases);

            var registrations =
                new List<(ITurnOrder Order, PhaseReservation Reservation)>();

            for (int offset = 0; offset < stepCount; offset++)
            {
                ModuleRouteStep step = routePlan.Route.Steps[
                    routePlan.CompletedStepCount + offset];

                var order = new MoveBrigadeOrder(
                    Guid.NewGuid(),
                    routePlan.BrigadeId,
                    step.FromModuleId,
                    step.ToModuleId,
                    step.PassageId);

                var reservation = new PhaseReservation(
                    order.OrderId,
                    firstActionPhase + offset,
                    routePlan.BrigadeId);

                registrations.Add((order, reservation));
            }

            if (!Draft.TryAddOrdersWithReservations(registrations))
                return false;

            foreach (var registration in registrations)
            {
                var order = (MoveBrigadeOrder)registration.Order;
                _scheduledRouteMoves.Add(order.OrderId, order);
            }

            return true;
        }

        private TurnPlanDraft CreateDraft()
        {
            var draft = new TurnPlanDraft(
                Cycle.TurnNumber,
                Cycle.ActionPhaseCount,
                Cycle.ActiveBrigades);
            if (_managedByBattle)
                draft.BindMutationGuard(RequireOperationalBattle);
            return draft;
        }

        private TurnBrigadeParticipant[] CaptureParticipants()
        {
            // One deployment policy for the initial and subsequent turn snapshots.
            return TurnBrigadeParticipantFactory.CaptureActive(Bastion).ToArray();
        }
    }
}
