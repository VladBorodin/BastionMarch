
using System;
using System.Linq;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Activities;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;

namespace BastionMarch.Simulation.Turns.Resolution
{
    /// <summary>
    /// Базовый orchestration pipeline Action Phase.
    ///
    /// Поддерживает Order execution progress,
    /// Activity selection и NoOp persistent processes.
    ///
    /// Не выполняет конкретных world actions.
    /// </summary>
    public sealed class TurnPhaseResolver
    {
        private readonly Bastion _bastion;
        private readonly TurnCycle _cycle;
        private readonly ConfirmedTurnPlan _plan;
        private readonly BrigadeWorkProfileCatalog _defaultWorkProfiles;
        private readonly OrderExecutionRegistry _registry;
        private readonly Func<Guid, IBrigadeActivity> _activityResolver;
        private readonly IPersistentWorldPhaseProcessor _persistentWorldProcessor;

        public OrderExecutionRegistry ExecutionRegistry =>
            _registry;

        public TurnPhaseResolver(
            TurnCycle cycle,
            ConfirmedTurnPlan plan,
            OrderExecutionRegistry registry,
            Func<Guid, IBrigadeActivity> activityResolver,
            Bastion bastion = null,
            BrigadeWorkProfileCatalog defaultWorkProfiles = null,
            IPersistentWorldPhaseProcessor persistentWorldProcessor = null)
        {
            _cycle = cycle ?? throw new ArgumentNullException(nameof(cycle));

            _plan = plan ?? throw new ArgumentNullException(nameof(plan));

            _registry = registry ?? throw new ArgumentNullException(nameof(registry));

            _activityResolver = activityResolver ?? throw new ArgumentNullException(nameof(activityResolver));
            
            _bastion = bastion;

            if (defaultWorkProfiles != null && _bastion == null)
            {
                throw new ArgumentException(
                    "Default work requires a Bastion context.",
                    nameof(defaultWorkProfiles));
            }

            _defaultWorkProfiles = defaultWorkProfiles;

            _persistentWorldProcessor = persistentWorldProcessor ?? NoOpPersistentWorldPhaseProcessor.Instance;

            ValidateCycleAndPlan();
        }

        public PhaseResolutionResult ResolvePhase(int expectedActionPhase)
        {
            return PreparePhase(expectedActionPhase, null, null).Commit();
        }

        // All local assessments and journal construction precede the first world mutation.
        // Fire requests are already approved by battle preflight; they reserve activity here.
        internal PreparedPhase PreparePhase(int expectedActionPhase, IReadOnlyCollection<WeaponActionResourceRequest> fireRequests, object authority)
        {
            _bastion?.RequireTurnSessionAuthority(authority);
            _cycle.RequireTransitionAuthority(authority);
            _registry.RequireMutationAuthority(authority);
            ValidateCycleAndPlan();

            if (_cycle.CurrentActionPhase != expectedActionPhase)
            {
                throw new InvalidOperationException(
                    "Requested action phase is not active.");
            }

            int phase = expectedActionPhase;

            var firedMounts = new HashSet<(Guid ModuleId, string MountKey)>();
            var firingBrigades = new HashSet<Guid>();
            foreach (var request in fireRequests ?? Array.Empty<WeaponActionResourceRequest>())
            {
                if (request == null || !firedMounts.Add((request.WeaponModuleId, request.MountKey)))
                    throw new InvalidOperationException("Invalid or duplicate prepared fire request.");
                if (request.BrigadeId.HasValue && !firingBrigades.Add(request.BrigadeId.Value))
                    throw new InvalidOperationException("Duplicate prepared firing brigade.");
            }

            // Only previously cooling mounts receive a passive cooldown tick.
            List<WeaponMountState> coolingMounts =
                _bastion == null
                    ? new List<WeaponMountState>()
                    : _bastion.Modules
                        .SelectMany(module => module.WeaponMounts.Where(mount => mount.IsCoolingDown &&
                            !firedMounts.Contains((module.Id, mount.MountKey))))
                        .ToList();

            var context = new PersistentWorldPhaseContext(_cycle.TurnNumber, phase, _cycle.ActionPhaseCount);

            // Build Order intents before any mutations.
            IReadOnlyList<OrderPhaseIntent> orderIntents = OrderPhaseIntentFactory.CreateForPhase(_plan, phase);
            foreach (OrderPhaseIntent intent in orderIntents)
            {
                if (intent.Order is ReloadWeaponMountOrder &&
                    _bastion == null)
                {
                    throw new NotSupportedException(
                        "Weapon reload requires a Bastion execution context.");
                }
                if (intent.Order is PrepareWeaponMountOrder &&
                    _bastion == null)
                {
                    throw new NotSupportedException(
                        "Weapon preparation requires a Bastion execution context.");
                }

                if (intent.Order is MoveBrigadeOrder && _bastion == null)
                {
                    throw new NotSupportedException(
                        "MoveBrigadeOrder requires a Bastion execution context.");
                }
            }
            
            var defaultWorkSelections = new Dictionary<Guid, ModuleWorkDefaultAssessment>();

            IReadOnlyList<BrigadeActivityPhaseIntent> activityIntents =
                BrigadeActivityPhaseIntentFactory.CreateForPhase(_plan, phase, brigadeId =>
                    {
                        if (firingBrigades.Contains(brigadeId))
                            return null;

                        IBrigadeActivity activity = _activityResolver(brigadeId);

                        if (activity != null || _defaultWorkProfiles == null)
                        {
                            return activity;
                        }

                        ModuleWorkDefaultAssessment assessment = ModuleWorkDefaultPolicy.Assess(_bastion, brigadeId, _defaultWorkProfiles);

                        if (!assessment.IsAllowed)
                        {
                            return null;
                        }

                        defaultWorkSelections.Add(brigadeId, assessment);

                        return new ModuleWorkActivity(brigadeId, assessment.ModuleId);
                    });

            
            var moduleWorkTicks = new List<ModuleWorkActivityTick>();
            var workStarts = new List<BrigadeWorkStartRequest>();

            foreach (BrigadeActivityPhaseIntent intent in activityIntents)
            {
                if (!(intent.Activity is ModuleWorkActivity activity))
                {
                    continue;
                }

                if (_bastion == null)
                {
                    throw new NotSupportedException(
                        "ModuleWorkActivity requires a Bastion context.");
                }

                if (defaultWorkSelections.TryGetValue(
                        intent.BrigadeId, out ModuleWorkDefaultAssessment selectedDefault))
                {
                    ModuleWorkDefaultAssessment current =
                        ModuleWorkDefaultPolicy.Assess(
                            _bastion,
                            intent.BrigadeId,
                            _defaultWorkProfiles);

                    if (!current.IsAllowed ||
                        current.ModuleId != selectedDefault.ModuleId ||
                        current.WorkType != selectedDefault.WorkType ||
                        activity.ModuleId != current.ModuleId)
                    {
                        throw new InvalidOperationException(
                            "Default work eligibility changed during preparation.");
                    }

                    if (!_bastion.TryGetBrigade(
                            intent.BrigadeId, out Brigade brigade) ||
                        brigade.WorkCapablePersonnel == 0)
                    {
                        throw new InvalidOperationException(
                            "Default work brigade is unavailable.");
                    }

                    workStarts.Add(new BrigadeWorkStartRequest(
                        intent.BrigadeId, activity.ModuleId));

                    moduleWorkTicks.Add(new ModuleWorkActivityTick(
                        intent.BrigadeId,
                        activity.ModuleId,
                        intent.ActionPhase,
                        brigade.WorkCapablePersonnel));
                }
                else
                {
                    moduleWorkTicks.Add(
                        ModuleWorkActivityTickProcessor.Prepare(intent, _bastion));
                }
            }

            var assessed = new List<AssessedOrderPhaseIntent>();

            var allowedMoves = new Dictionary<Guid, BrigadeMoveAssessment>();

            foreach (OrderPhaseIntent intent in orderIntents)
            {
                _registry.TryGet(
                    intent.OrderId,
                    out OrderExecutionState state);

                OrderPhaseAssessment assessment =
                    OrderPhaseExecutionAssessor.Assess(intent, state);

                // Проверка перемещения бригады.
                if (assessment.IsAllowed &&
                    intent.Order is MoveBrigadeOrder)
                {
                    BrigadeMoveAssessment moveAssessment =
                        MoveBrigadeOrderAssessor.Assess(
                            intent,
                            _bastion);

                    if (moveAssessment.IsAllowed)
                    {
                        allowedMoves.Add(
                            intent.OrderId,
                            moveAssessment);
                    }
                    else
                    {
                        assessment = OrderPhaseAssessment.RejectedMove(
                            intent.OrderId,
                            intent.ActionPhase,
                            moveAssessment);
                    }
                }

                // Проверка подготовки оружия.
                if (assessment.IsAllowed &&
                    intent.Order is PrepareWeaponMountOrder weapon)
                {
                    if (intent.ReservedBrigadeCount != 1 ||
                        intent.ReservedBrigadeIds[0] != weapon.BrigadeId)
                    {
                        throw new ArgumentException(
                            "Weapon preparation requires one reservation " +
                            "for its own brigade.");
                    }

                    WeaponMountPreparationFailureReason reason =
                        WeaponMountPreparationAssessor.Assess(
                            _bastion,
                            weapon);

                    if (reason != WeaponMountPreparationFailureReason.None)
                    {
                        assessment = OrderPhaseAssessment.RejectedWeapon(
                            intent.OrderId,
                            intent.ActionPhase,
                            reason);
                    }
                }

                // Проверка перезарядки оружия.
                if (assessment.IsAllowed &&
                    intent.Order is ReloadWeaponMountOrder reload)
                {
                    if (intent.ReservedBrigadeCount != 1 ||
                        intent.ReservedBrigadeIds[0] != reload.BrigadeId)
                    {
                        throw new ArgumentException(
                            "Weapon reload requires one reservation " +
                            "for its own brigade.");
                    }

                    WeaponMountReloadFailureReason reason =
                        WeaponMountReloadAssessor.Assess(
                            _bastion,
                            reload);

                    if (reason != WeaponMountReloadFailureReason.None)
                    {
                        assessment = OrderPhaseAssessment.RejectedReload(
                            intent.OrderId,
                            intent.ActionPhase,
                            reason);
                    }
                }

                // Только теперь фиксируем итоговый assessment.
                assessed.Add(
                    new AssessedOrderPhaseIntent(
                        intent,
                        assessment));
            }

            IReadOnlyList<ResolvedOrderPhaseIntent> resolutions =
                OrderPhaseConflictResolver.Resolve(assessed);

            // All execution mutations are staged on a copy.
            OrderExecutionRegistry preparedRegistry = _registry.CreateCopy();

            var commits = new List<OrderPhaseCommitResult>();
            var movesToCommit = new List<BrigadeMoveAssessment>();
            var weaponsToCommit = new List<PrepareWeaponMountOrder>();
            var reloadsToCommit = new List<ReloadWeaponMountOrder>();

            foreach (ResolvedOrderPhaseIntent resolution in resolutions)
            {
                if (!resolution.IsApproved)
                {
                    if (resolution.Assessment.FailureReason ==
                        OrderPhaseAssessmentFailureReason.MoveDomainRejected)
                    {
                        commits.Add(OrderPhaseCommitter.RecordMoveFailure(
                            resolution, preparedRegistry));
                    }

                    if (resolution.Assessment.FailureReason ==
                        OrderPhaseAssessmentFailureReason.WeaponPreparationRejected)
                    {
                        commits.Add(
                            OrderPhaseCommitter.RecordWeaponPreparationFailure(
                                resolution,
                                preparedRegistry));
                    }

                    if (resolution.Assessment.FailureReason ==
                        OrderPhaseAssessmentFailureReason.WeaponReloadRejected)
                    {
                        commits.Add(
                            OrderPhaseCommitter.RecordWeaponReloadFailure(
                                resolution,
                                preparedRegistry));
                    }

                    continue;
                }

                // Ниже обрабатываем только одобренные приказы.
                commits.Add(OrderPhaseCommitter.Commit(
                    resolution, preparedRegistry));

                if (resolution.Intent.Order is MoveBrigadeOrder)
                {
                    movesToCommit.Add(allowedMoves[resolution.OrderId]);
                }

                if (resolution.Intent.Order is PrepareWeaponMountOrder weapon)
                {
                    weaponsToCommit.Add(weapon);
                }

                if (resolution.Intent.Order is ReloadWeaponMountOrder reload)
                {
                    reloadsToCommit.Add(reload);
                }
            }

            // Read-only preparation before any world mutation.
            // Real persistent world commit is not implemented yet.
            PersistentWorldPhaseResult persistentResult =
                _persistentWorldProcessor.PreparePhase(context);

            if (persistentResult == null)
            {
                throw new InvalidOperationException(
                    "Persistent phase preparation returned null.");
            }

            // Prepare the expected temporal transition
            // without changing TurnCycle.
            TurnTransitionResult expectedTransition =
                TurnTransitionResult.Success(
                    turnNumber: context.TurnNumber,
                    previousStage: TurnStage.ActionResolution,
                    currentStage: context.IsLastActionPhase
                        ? TurnStage.TurnEnd
                        : TurnStage.ActionResolution,
                    previousActionPhase: phase,
                    currentActionPhase: context.IsLastActionPhase
                        ? (int?)null
                        : phase + 1);

            // Validate and build the complete journal
            // before publishing any mutation.
            PhaseResolutionResult result =
                PhaseResolutionResult.Create(
                    context,
                    resolutions,
                    commits,
                    activityIntents,
                    persistentResult,
                    expectedTransition,
                    moduleWorkTicks);

            // Recheck after all preparation callbacks.
            ValidateCycleAndPlan();

            if (_cycle.CurrentActionPhase != expectedActionPhase)
            {
                throw new InvalidOperationException(
                    "Action phase changed during preparation.");
            }

            
            ValidatePreparedWorkTicks();

            var weaponWorkUnits = new Dictionary<Guid, decimal>();

            BrigadeWorkProfileCatalog weaponProfiles = _defaultWorkProfiles;

            if (weaponsToCommit.Count > 0 || reloadsToCommit.Count > 0)
                weaponProfiles = weaponProfiles ?? InitialBrigadeWorkProfiles.CreateCatalog();
            
            var preparedMountKeys = new HashSet<(Guid ModuleId, string MountKey)>();

            foreach (PrepareWeaponMountOrder weapon in weaponsToCommit)
            {
                if (!preparedMountKeys.Add((weapon.ModuleId, weapon.MountKey)))
                    throw new InvalidOperationException("Duplicate weapon preparation in one phase.");

                var reason = WeaponMountPreparationAssessor.Assess(_bastion, weapon);

                if (reason != WeaponMountPreparationFailureReason.None)
                    throw new InvalidOperationException("Weapon preparation preconditions changed before commit.");

                weaponWorkUnits.Add(
                    weapon.OrderId,
                    CalculateWeaponWorkUnits(
                        weapon.BrigadeId, weapon.ModuleId, weapon.MountKey, weaponProfiles));
            }

            var preparedReloadKeys = new HashSet<(Guid ModuleId, string MountKey)>();

            foreach (ReloadWeaponMountOrder reload in reloadsToCommit)
            {
                var key = (reload.ModuleId, reload.MountKey);

                if (!preparedReloadKeys.Add(key))
                    throw new InvalidOperationException("Duplicate weapon reload in one phase.");

                if (preparedMountKeys.Contains(key))
                    throw new InvalidOperationException("Weapon mount cannot be prepared and reloaded in the same phase.");

                var reason = WeaponMountReloadAssessor.Assess(_bastion, reload);

                if (reason != WeaponMountReloadFailureReason.None)
                    throw new InvalidOperationException("Weapon reload preconditions changed before commit.");

                weaponWorkUnits.Add(
                    reload.OrderId,
                    CalculateWeaponWorkUnits(
                        reload.BrigadeId, reload.ModuleId, reload.MountKey, weaponProfiles));
            }

            // Validate all brigade phase actions before the battle begins its commit.
            // CommitBrigadePhaseActions repeats this same validation at execution.
            if (movesToCommit.Count > 0 || workStarts.Count > 0)
                _bastion.PrepareBrigadePhaseActions(movesToCommit, workStarts);

            return new PreparedPhase(result, CommitWorld, Complete);

            void RequirePreparedPhase()
            {
                _bastion?.RequireTurnSessionAuthority(authority);
                _cycle.RequireTransitionAuthority(authority);
                _registry.RequireMutationAuthority(authority);
                ValidateCycleAndPlan();
                if (_cycle.TurnNumber != context.TurnNumber || _cycle.CurrentActionPhase != phase)
                    throw new InvalidOperationException("Prepared local phase is no longer active.");
            }

            void ValidatePreparedWorkTicks()
            {
                foreach (ModuleWorkActivityTick tick in moduleWorkTicks)
                {
                    if (defaultWorkSelections.TryGetValue(tick.BrigadeId, out var selectedDefault))
                    {
                        var current = ModuleWorkDefaultPolicy.Assess(_bastion, tick.BrigadeId, _defaultWorkProfiles);
                        if (!current.IsAllowed || current.ModuleId != selectedDefault.ModuleId ||
                            current.WorkType != selectedDefault.WorkType)
                            throw new InvalidOperationException("Default work eligibility changed before commit.");
                    }
                    else
                    {
                        var current = ModuleWorkActivityResolver.Resolve(_bastion, tick.BrigadeId);
                        if (current == null || current.ModuleId != tick.ModuleId)
                            throw new InvalidOperationException("Selected module work changed before commit.");
                    }

                    if (!_bastion.TryGetBrigade(tick.BrigadeId, out var brigade) ||
                        brigade.WorkCapablePersonnel != tick.WorkingPersonnel)
                        throw new InvalidOperationException("Working personnel changed before commit.");
                }
            }

            void CommitWorld()
            {
                RequirePreparedPhase();
                ValidatePreparedWorkTicks();

                if (movesToCommit.Count > 0 || workStarts.Count > 0)
                {
                    _bastion.CommitBrigadePhaseActions(
                        movesToCommit, workStarts);
                }

                // Исполнение разрешённых приказов подготовки оружия.
                foreach (PrepareWeaponMountOrder weapon in weaponsToCommit)
                {
                    if (!_bastion.TryGetModule(
                            weapon.ModuleId, out ModuleInstance module) ||
                        !module.TryGetWeaponMount(
                            weapon.MountKey, out WeaponMountState mount) ||
                        !mount.TryApplyPreparationPhase(weaponWorkUnits[weapon.OrderId], weapon.Target))
                    {
                        throw new InvalidOperationException(
                            "Prepared weapon action could not be committed.");
                    }
                }

                // Исполнение разрешённых приказов перезарядки.
                foreach (ReloadWeaponMountOrder reload in reloadsToCommit)
                {
                    if (!_bastion.TryGetModule(
                            reload.ModuleId, out ModuleInstance module) ||
                        !module.TryGetWeaponMount(
                            reload.MountKey, out WeaponMountState mount) ||
                        !mount.TryApplyReloadPhase(weaponWorkUnits[reload.OrderId]))
                    {
                        throw new InvalidOperationException(
                            "Prepared weapon reload could not be committed.");
                    }
                }

                // Пассивное охлаждение всех установок,
                // которые уже охлаждались в начале фазы.
                // Не зависит от наличия приказов.
                foreach (WeaponMountState mount in coolingMounts)
                {
                    mount.TryAdvancePassiveCooldownPhase();
                }

            }

            PhaseResolutionResult Complete()
            {
                // The battle owner may resolve impacts after all local world
                // actions, while the old phase and its budgets are still active.
                RequirePreparedPhase();
                TurnTransitionResult actualTransition = _cycle.TryAdvanceActionPhase(authority);

                if (!actualTransition.IsSuccess)
                {
                    throw new InvalidOperationException(
                        "Could not advance action phase.");
                }

                // Publish prepared execution progress only
                // after the phase transition succeeds.
                _registry.ReplaceFrom(preparedRegistry, authority);

                return result;
            }
        }

        // Internal, single-use commit handle. Never expose a staged mutation to Presentation.
        internal sealed class PreparedPhase
        {
            private Action _commitWorld;
            private Func<PhaseResolutionResult> _complete;
            private bool _worldCommitted;

            // Immutable preview of the journal, not a published phase result.
            internal PhaseResolutionResult Result { get; }

            internal PreparedPhase(PhaseResolutionResult result, Action commitWorld,
                Func<PhaseResolutionResult> complete)
            {
                Result = result ?? throw new ArgumentNullException(nameof(result));
                _commitWorld = commitWorld ?? throw new ArgumentNullException(nameof(commitWorld));
                _complete = complete ?? throw new ArgumentNullException(nameof(complete));
            }

            internal void CommitWorld()
            {
                var commit = _commitWorld ?? throw new InvalidOperationException("Prepared local world actions were already attempted.");
                // A failed partial mutation is not replayable.
                _commitWorld = null;
                commit();
                _worldCommitted = true;
            }

            internal PhaseResolutionResult Complete()
            {
                if (!_worldCommitted)
                    throw new InvalidOperationException("Prepared local world actions have not completed.");
                var complete = _complete ?? throw new InvalidOperationException("Prepared local phase completion was already attempted.");
                _complete = null;
                return complete();
            }

            // Standalone resolution retains its original synchronous contract.
            internal PhaseResolutionResult Commit()
            {
                CommitWorld();
                return Complete();
            }
        }

        private decimal CalculateWeaponWorkUnits(
            Guid brigadeId,
            Guid moduleId,
            string mountKey,
            BrigadeWorkProfileCatalog profiles)
        {
            if (!_bastion.TryGetBrigade(brigadeId, out Brigade brigade) ||
                !_bastion.TryGetModule(moduleId, out ModuleInstance module) ||
                !module.TryGetWeaponMount(mountKey, out WeaponMountState mount))
            {
                throw new InvalidOperationException("Weapon work participants are unavailable.");
            }

            return WeaponCrewPerformanceCalculator.CalculateWorkUnits(
                _bastion, module, mount, brigade, profiles);
        }

        private void ValidateCycleAndPlan()
        {
            if (_cycle.Stage != TurnStage.ActionResolution ||
                !_cycle.CurrentActionPhase.HasValue)
            {
                throw new InvalidOperationException(
                    "Action resolution is not active.");
            }

            if (_cycle.TurnNumber != _plan.TurnNumber ||
                _cycle.ActionPhaseCount != _plan.ActionPhaseCount)
            {
                throw new ArgumentException(
                    "Confirmed plan does not match TurnCycle.");
            }

            if (_cycle.ActiveBrigades.Count !=
                _plan.Participants.Count)
            {
                throw new ArgumentException(
                    "Participant snapshots do not match.");
            }

            for (int i = 0; i < _plan.Participants.Count; i++)
            {
                TurnBrigadeParticipant planned =
                    _plan.Participants[i];

                TurnBrigadeParticipant active =
                    _cycle.ActiveBrigades[i];

                if (planned.BrigadeId != active.BrigadeId ||
                    planned.BrigadeNumber != active.BrigadeNumber)
                {
                    throw new ArgumentException(
                        "Participant snapshots do not match.");
                }
            }
        }
    }
}
