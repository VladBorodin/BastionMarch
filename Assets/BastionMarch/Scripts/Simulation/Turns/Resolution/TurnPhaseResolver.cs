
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

        internal PreparedPhase PreparePhase(int expectedActionPhase,
            IReadOnlyCollection<WeaponActionResourceRequest> fireRequests, object authority) =>
            PreparePhase(expectedActionPhase, fireRequests, authority, false);

        // All local assessments and journal construction precede the first world mutation.
        // Fire requests are already approved by battle preflight; they reserve activity here.
        internal PreparedPhase PreparePhase(int expectedActionPhase, IReadOnlyCollection<WeaponActionResourceRequest> fireRequests,
            object authority, bool endTurnAfterPhase)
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

            var (firingBrigades, coolingMounts) =
                LocalActionPreparation.CaptureFireAndCooldown(_bastion, fireRequests);

            var context = new PersistentWorldPhaseContext(_cycle.TurnNumber, phase, _cycle.ActionPhaseCount,
                endTurnAfterPhase);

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

                if ((intent.Order is MoveBrigadeOrder || intent.Order is MoveBrigadeOnLadderOrder ||
                        intent.Order is MoveBrigadeThroughCompartmentOrder) &&
                    _bastion == null)
                {
                    throw new NotSupportedException(
                        "MoveBrigadeOrder requires a Bastion execution context.");
                }
            }
            var (activityIntents, defaultWorkSelections, moduleWorkTicks, workStarts) =
                LocalActionPreparation.PrepareActivities(_plan, phase, _bastion,
                    _defaultWorkProfiles, _activityResolver, firingBrigades);

            var (resolutions, preparedRegistry, commits, movesToCommit, weaponsToCommit, reloadsToCommit) =
                LocalActionPreparation.PrepareOrders(_bastion, _registry, orderIntents);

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

            var weaponWorkUnits = LocalActionPreparation.PrepareWeaponWorkUnits(
                _bastion, _defaultWorkProfiles, weaponsToCommit, reloadsToCommit);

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

            void ValidatePreparedWorkTicks() =>
                LocalActionPreparation.ValidateWorkTicks(_bastion, _defaultWorkProfiles,
                    defaultWorkSelections, moduleWorkTicks);

            void CommitWorld()
            {
                RequirePreparedPhase();
                ValidatePreparedWorkTicks();

                if (movesToCommit.Count > 0 || workStarts.Count > 0)
                {
                    _bastion.CommitBrigadePhaseActions(
                        movesToCommit, workStarts, authority);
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
                TurnTransitionResult actualTransition = _cycle.TryAdvanceActionPhase(authority, endTurnAfterPhase);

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
