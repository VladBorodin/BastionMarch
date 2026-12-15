
using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Activities;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Resolution;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Turns.Resolution
{
    [TestFixture]
    public sealed class DefaultModuleWorkPhaseIntegrationTests
    {
        private Bastion _bastion;
        private Brigade _brigade;
        private BrigadeWorkProfileCatalog _profiles;
        private ModuleInstance _source;
        private ModuleInstance _target;
        private ModuleInstance _quarters;
        private ModulePassage _passage;
        private TurnCycle _cycle;
        private OrderExecutionRegistry _registry;

        [SetUp]
        public void SetUp()
        {
            var catalog = InitialModuleDefinitions.CreateCatalog();
            ModuleDefinition machine =
                catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            _profiles = InitialBrigadeWorkProfiles.CreateCatalog();
            _bastion = new Bastion("default-phase-test", 8, 2);

            _source = Install(machine, 0);
            _target = Install(machine, 1);

            _quarters = Install(
                catalog.GetRequired(
                    ModuleDefinitionIds.StandardCrewQuarters), 3);

            _brigade = AddBrigade(1, BrigadeType.Mechanic, _source);

            Assert.That(
                _bastion.TryGetModuleAdjacency(
                    _source.Id, _target.Id,
                    out ModuleAdjacency adjacency),
                Is.True);

            ModulePassagePlacementResult placement =
                _bastion.TryInstallPassage(
                    _source.Id,
                    _target.Id,
                    adjacency.SharedBoundaries[0],
                    ModulePassageType.Door,
                    ModulePassageTraversalMode.Bidirectional);

            Assert.That(placement.IsSuccess, Is.True);
            _passage = placement.Passage;
        }

        [Test]
        public void FreePhaseStartsDefaultWorkAndRecordsTick()
        {
            TurnPhaseResolver resolver = CreateResolver();

            PhaseResolutionResult result = resolver.ResolvePhase(1);

            Assert.That(result.SelectedActivityCount, Is.EqualTo(1));
            Assert.That(result.ModuleWorkTickCount, Is.EqualTo(1));
            Assert.That(result.ModuleWorkTicks[0].BrigadeId,
                Is.EqualTo(_brigade.Id));
            Assert.That(result.ModuleWorkTicks[0].ModuleId,
                Is.EqualTo(_source.Id));
            Assert.That(result.ModuleWorkTicks[0].WorkingPersonnel,
                Is.EqualTo(6));

            AssertWorking(_brigade, _source, true);
            Assert.That(
                _bastion.CalculateModuleStaffing(_source.Id)
                    .TotalWorkingPersonnel,
                Is.EqualTo(6));
            Assert.That(_cycle.CurrentActionPhase, Is.EqualTo(2));
        }

        [TestCase(0, 0, 6)]
        [TestCase(0, 2, 4)]
        [TestCase(0, 6, 0)]
        [TestCase(6, 0, 6)]
        public void DefaultWorkReportsOnlyCapablePersonnel(int light, int severe, int capable)
        {
            _brigade.ApplyWounds(light, severe);
            var assessment = ModuleWorkDefaultPolicy.Assess(_bastion, _brigade.Id, _profiles);
            Assert.That(assessment.IsAllowed, Is.EqualTo(capable > 0));
            if (capable == 0)
                Assert.That(assessment.FailureReason, Is.EqualTo(ModuleWorkDefaultFailureReason.InsufficientPersonnel));

            var resolver = CreateResolver();
            var result = resolver.ResolvePhase(1);
            Assert.That(result.SelectedActivityCount, Is.EqualTo(capable > 0 ? 1 : 0));
            Assert.That(result.ModuleWorkTickCount, Is.EqualTo(capable > 0 ? 1 : 0));
            if (capable > 0)
                Assert.That(result.ModuleWorkTicks.Single().WorkingPersonnel, Is.EqualTo(capable));
            AssertWorking(_brigade, _source, capable > 0);
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(6));
            Assert.That(_source.OccupyingBrigadeIds, Has.Member(_brigade.Id));
            Assert.That(_bastion.CalculateModuleStaffing(_source.Id).TotalWorkingPersonnel, Is.EqualTo(capable));
        }

        [TestCase(ModuleControlState.Friendly, true)]
        [TestCase(ModuleControlState.Contested, false)]
        [TestCase(ModuleControlState.Occupied, false)]
        public void UnavailableModuleCannotStartRoutineWork(ModuleControlState control, bool destroyed)
        {
            _source.SetControlState(control);
            if (destroyed)
                _source.ApplyDamage(_source.CurrentDurability);

            Assert.That(_bastion.TryStartBrigadeWork(_brigade.Id).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.ModuleUnavailable));
            Assert.That(ModuleWorkDefaultPolicy.Assess(_bastion, _brigade.Id, _profiles).FailureReason,
                Is.EqualTo(ModuleWorkDefaultFailureReason.ModuleUnavailable));

            var session = new BastionTurnSession(_bastion, _profiles);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            var first = session.ResolveCurrentPhase();
            Assert.That(first.ModuleWorkTickCount, Is.Zero);
            Assert.That(first.SelectedActivityCount, Is.Zero);
            AssertWorking(_brigade, _source, false);
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(6));

            _source.SetControlState(ModuleControlState.Friendly);
            if (destroyed)
                _source.RestoreDurability(_source.Definition.MaxDurability);
            var second = session.ResolveCurrentPhase();
            Assert.That(second.ModuleWorkTickCount, Is.EqualTo(1));
            AssertWorking(_brigade, _source, true);
            Assert.That(session.Cycle.Stage, Is.EqualTo(TurnStage.TurnEnd));
        }

        [TestCase(ModuleControlState.Friendly, true)]
        [TestCase(ModuleControlState.Contested, false)]
        [TestCase(ModuleControlState.Occupied, false)]
        public void UnavailableModuleSuspendsExistingWorkWithoutRemovingCrew(ModuleControlState control, bool destroyed)
        {
            Assert.That(_bastion.TryStartBrigadeWork(_brigade.Id).IsSuccess, Is.True);
            var session = new BastionTurnSession(_bastion, _profiles);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            _source.SetControlState(control);
            if (destroyed)
                _source.ApplyDamage(_source.CurrentDurability);

            Assert.That(ModuleWorkActivityResolver.Resolve(_bastion, _brigade.Id), Is.Null);
            var first = session.ResolveCurrentPhase();
            Assert.That(first.ModuleWorkTickCount, Is.Zero);
            Assert.That(first.SelectedActivityCount, Is.Zero);
            AssertWorking(_brigade, _source, true);
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(6));

            _source.SetControlState(ModuleControlState.Friendly);
            if (destroyed)
                _source.RestoreDurability(_source.Definition.MaxDurability);
            var second = session.ResolveCurrentPhase();
            Assert.That(second.ModuleWorkTickCount, Is.EqualTo(1));
            AssertWorking(_brigade, _source, true);
            Assert.That(session.Cycle.Stage, Is.EqualTo(TurnStage.TurnEnd));
        }

        [Test]
        public void MoveThenDefaultWorkCompletesTurn()
        {
            Assert.That(
                _bastion.TryStartBrigadeWork(_brigade.Id).IsSuccess,
                Is.True);

            MoveBrigadeOrder move = CreateMove();
            TurnPhaseResolver resolver = CreateResolver(move: move);

            PhaseResolutionResult first = resolver.ResolvePhase(1);

            Assert.That(first.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(first.ModuleWorkTickCount, Is.Zero);
            Assert.That(first.OrderEntries.Single().OutcomeKind,
                Is.EqualTo(OrderExecutionOutcomeKind.Completed));

            AssertWorking(_brigade, _target, false);
            Assert.That(_source.WorkingBrigadeIds,
                Has.No.Member(_brigade.Id));

            PhaseResolutionResult second = resolver.ResolvePhase(2);

            Assert.That(second.ModuleWorkTickCount, Is.EqualTo(1));
            Assert.That(second.ModuleWorkTicks[0].ModuleId,
                Is.EqualTo(_target.Id));
            AssertWorking(_brigade, _target, true);

            Assert.That(_cycle.Stage, Is.EqualTo(TurnStage.TurnEnd));

            Assert.That(
                _registry.TryGet(
                    move.OrderId, out OrderExecutionState state),
                Is.True);
            Assert.That(state.IsCompleted, Is.True);
        }

        [Test]
        public void DefaultsAreDisabledWithoutProfiles()
        {
            TurnPhaseResolver resolver =
                CreateResolver(enableDefaults: false);

            PhaseResolutionResult result = resolver.ResolvePhase(1);

            Assert.That(result.SelectedActivityCount, Is.Zero);
            Assert.That(result.ModuleWorkTickCount, Is.Zero);
            AssertWorking(_brigade, _source, false);
        }

        [Test]
        public void NonPrimarySpecialistRemainsIdle()
        {
            Assert.That(
                _bastion.TryRemoveBrigade(_brigade.Id, out _),
                Is.True);

            _brigade = AddBrigade(
                1, BrigadeType.Engineer, _source);

            TurnPhaseResolver resolver = CreateResolver();

            PhaseResolutionResult result = resolver.ResolvePhase(1);

            Assert.That(result.ModuleWorkTickCount, Is.Zero);
            Assert.That(result.SelectedActivityCount, Is.Zero);
            AssertWorking(_brigade, _source, false);
        }

        [Test]
        public void ExplicitActivityOverridesDefaultPolicy()
        {
            TurnPhaseResolver resolver = CreateResolver(
                activityResolver: id => new TestActivity(id));

            PhaseResolutionResult result = resolver.ResolvePhase(1);

            Assert.That(result.SelectedActivityCount, Is.EqualTo(1));
            Assert.That(result.ModuleWorkTickCount, Is.Zero);
            AssertWorking(_brigade, _source, false);
        }

        [Test]
        public void ExistingWorkContinuesAcrossFreePhases()
        {
            Assert.That(
                _bastion.TryStartBrigadeWork(_brigade.Id).IsSuccess,
                Is.True);

            TurnPhaseResolver resolver = CreateResolver(
                activityResolver: id =>
                    ModuleWorkActivityResolver.Resolve(_bastion, id));

            PhaseResolutionResult first = resolver.ResolvePhase(1);
            PhaseResolutionResult second = resolver.ResolvePhase(2);

            Assert.That(first.ModuleWorkTickCount, Is.EqualTo(1));
            Assert.That(second.ModuleWorkTickCount, Is.EqualTo(1));
            AssertWorking(_brigade, _source, true);
            Assert.That(_cycle.Stage, Is.EqualTo(TurnStage.TurnEnd));
        }

        [Test]
        public void FailedMoveAllowsDefaultWorkInNextFreePhase()
        {
            _passage.SetState(ModulePassageState.Locked);

            TurnPhaseResolver resolver =
                CreateResolver(move: CreateMove());

            PhaseResolutionResult first = resolver.ResolvePhase(1);

            Assert.That(first.RejectedOrderCount, Is.EqualTo(1));
            Assert.That(first.ModuleWorkTickCount, Is.Zero);
            AssertWorking(_brigade, _source, false);

            PhaseResolutionResult second = resolver.ResolvePhase(2);

            Assert.That(second.ModuleWorkTickCount, Is.EqualTo(1));
            Assert.That(second.ModuleWorkTicks[0].ModuleId,
                Is.EqualTo(_source.Id));
            AssertWorking(_brigade, _source, true);
        }

        [Test]
        public void MultipleBrigadesCanStartInSameModule()
        {
            Brigade second =
                AddBrigade(2, BrigadeType.Mechanic, _source);

            TurnPhaseResolver resolver =
                CreateResolver(second: second);

            PhaseResolutionResult result = resolver.ResolvePhase(1);

            Assert.That(result.ModuleWorkTickCount, Is.EqualTo(2));
            AssertWorking(_brigade, _source, true);
            AssertWorking(second, _source, true);

            CollectionAssert.AreEquivalent(
                new[] { _brigade.Id, second.Id },
                result.ModuleWorkTicks.Select(tick => tick.BrigadeId));
        }

        [Test]
        public void StaleWorkStartDoesNotPartiallyApplyMovement()
        {
            Brigade second =
                AddBrigade(2, BrigadeType.Mechanic, _target);

            BrigadeMoveAssessment move = _bastion.AssessBrigadeMove(
                _brigade.Id,
                _source.Id,
                _target.Id,
                _passage.Id);

            Assert.That(move.IsAllowed, Is.True);

            // После подготовки запроса другая операция
            // уже запустила работу второй бригады.
            Assert.That(
                _bastion.TryStartBrigadeWork(second.Id).IsSuccess,
                Is.True);

            Assert.Throws<InvalidOperationException>(() =>
                _bastion.CommitBrigadePhaseActions(
                    new[] { move },
                    new[]
                    {
                        new BrigadeWorkStartRequest(second.Id, _target.Id)
                    }));

            AssertWorking(_brigade, _source, false);
            AssertWorking(second, _target, true);
        }

        [Test]
        public void DuplicateWorkStartsAreRejectedBeforeMutation()
        {
            var request = new BrigadeWorkStartRequest(
                _brigade.Id, _source.Id);

            Assert.Throws<ArgumentException>(() =>
                _bastion.CommitBrigadePhaseActions(
                    Array.Empty<BrigadeMoveAssessment>(),
                    new[] { request, request }));

            AssertWorking(_brigade, _source, false);
        }

        [Test]
        public void SameBrigadeCannotMoveAndStartWorkInOneBatch()
        {
            BrigadeMoveAssessment move = _bastion.AssessBrigadeMove(
                _brigade.Id,
                _source.Id,
                _target.Id,
                _passage.Id);

            Assert.Throws<ArgumentException>(() =>
                _bastion.CommitBrigadePhaseActions(
                    new[] { move },
                    new[]
                    {
                        new BrigadeWorkStartRequest(
                            _brigade.Id, _target.Id)
                    }));

            AssertWorking(_brigade, _source, false);
        }

        [Test]
        public void CrewQuartersHaveNoAutomaticWork()
        {
            Assert.That(
                _bastion.TryUndeployBrigade(_brigade.Id).IsSuccess,
                Is.True);

            Assert.That(
                _bastion.TryDeployBrigadeToModule(
                    _brigade.Id, _quarters.Id).IsSuccess,
                Is.True);

            TurnPhaseResolver resolver = CreateResolver();

            PhaseResolutionResult result = resolver.ResolvePhase(1);

            Assert.That(result.SelectedActivityCount, Is.Zero);
            Assert.That(result.ModuleWorkTickCount, Is.Zero);
            AssertWorking(_brigade, _quarters, false);
        }

        [Test]
        public void StaleMovePreventsIndependentWorkStart()
        {
            Brigade second = AddBrigade(2, BrigadeType.Mechanic, _target);

            BrigadeMoveAssessment move = _bastion.AssessBrigadeMove(_brigade.Id, _source.Id, _target.Id, _passage.Id);

            Assert.That(move.IsAllowed, Is.True);

            _passage.SetState(ModulePassageState.Locked);

            Assert.Throws<InvalidOperationException>(() =>
                _bastion.CommitBrigadePhaseActions(
                    new[] { move },
                    new[]
                    {
                        new BrigadeWorkStartRequest(second.Id, _target.Id)
                    }));

            AssertWorking(_brigade, _source, false);
            AssertWorking(second, _target, false);

            Assert.That(_source.OccupyingBrigadeIds, Has.Member(_brigade.Id));
            Assert.That(_passage.State, Is.EqualTo(ModulePassageState.Locked));
        }

        [Test]
        public void InvalidWorkStartPreventsIndependentMove()
        {
            Brigade second = AddBrigade(2, BrigadeType.Mechanic, _target);

            BrigadeMoveAssessment move = _bastion.AssessBrigadeMove(_brigade.Id, _source.Id, _target.Id, _passage.Id);

            Assert.That(move.IsAllowed, Is.True);

            Assert.Throws<InvalidOperationException>(() =>
                _bastion.CommitBrigadePhaseActions(
                    new[] { move },
                    new[]
                    {
                        new BrigadeWorkStartRequest(second.Id, _source.Id)
                    }));

            AssertWorking(_brigade, _source, false);
            AssertWorking(second, _target, false);

            Assert.That(_source.OccupyingBrigadeIds, Has.Member(_brigade.Id));
        }

        [Test]
        public void RejectedBatchCanRetryAfterPassageReopensWithoutChangingAssignments()
        {
            Brigade second = AddBrigade(2, BrigadeType.Mechanic, _target);
            var move = _bastion.AssessBrigadeMove(_brigade.Id, _source.Id, _target.Id, _passage.Id);
            var starts = new[] { new BrigadeWorkStartRequest(second.Id, _target.Id) };
            Assert.That(move.IsAllowed, Is.True);
            Assert.That(_bastion.TryStartBrigadeWork(_brigade.Id).IsSuccess, Is.True);
            // Reassess after the work assignment, before deliberately invalidating traversal.
            move = _bastion.AssessBrigadeMove(_brigade.Id, _source.Id, _target.Id, _passage.Id);
            Assert.That(move.IsAllowed, Is.True);
            _passage.SetState(ModulePassageState.Locked);

            Assert.Throws<InvalidOperationException>(() => _bastion.CommitBrigadePhaseActions(new[] { move }, starts));
            AssertWorking(_brigade, _source, true);
            AssertWorking(second, _target, false);
            CollectionAssert.AreEquivalent(new[] { _brigade.Id }, _source.OccupyingBrigadeIds);
            CollectionAssert.AreEquivalent(new[] { second.Id }, _target.OccupyingBrigadeIds);

            _passage.SetState(ModulePassageState.Open);
            var results = _bastion.CommitBrigadePhaseActions(new[] { move }, starts);
            Assert.That(results.Count, Is.EqualTo(1));
            AssertWorking(_brigade, _target, false);
            AssertWorking(second, _target, true);
            Assert.That(_source.OccupyingBrigadeIds, Is.Empty);
            Assert.That(_source.WorkingBrigadeIds, Is.Empty);
            CollectionAssert.AreEquivalent(new[] { _brigade.Id, second.Id }, _target.OccupyingBrigadeIds);
            CollectionAssert.AreEquivalent(new[] { second.Id }, _target.WorkingBrigadeIds);
        }

        [Test]
        public void AlreadyWorkingTakesPrecedenceOverUnavailableModuleForSingleStart()
        {
            Assert.That(_bastion.TryStartBrigadeWork(_brigade.Id).IsSuccess, Is.True);
            _source.SetControlState(ModuleControlState.Occupied);
            var result = _bastion.TryStartBrigadeWork(_brigade.Id);
            Assert.That(result.FailureReason, Is.EqualTo(BrigadeOperationalFailureReason.BrigadeAlreadyWorking));
            AssertWorking(_brigade, _source, true);
            CollectionAssert.AreEquivalent(new[] { _brigade.Id }, _source.OccupyingBrigadeIds);
            CollectionAssert.AreEquivalent(new[] { _brigade.Id }, _source.WorkingBrigadeIds);
        }

        [Test]
        public void InvalidSelectedActivityDoesNotCommitMove()
        {
            Brigade second = AddBrigade(2, BrigadeType.Mechanic, _target);

            Assert.That(_bastion.TryStartBrigadeWork(second.Id).IsSuccess, Is.True);

            TurnPhaseResolver resolver = CreateResolver(
                move: CreateMove(),
                enableDefaults: false,
                activityResolver: id =>
                    new ModuleWorkActivity(id, _source.Id),
                second: second);

            Assert.Throws<InvalidOperationException>(() => resolver.ResolvePhase(1));

            AssertWorking(_brigade, _source, false);
            AssertWorking(second, _target, true);

            Assert.That(_cycle.Stage,
                Is.EqualTo(TurnStage.ActionResolution));
            Assert.That(_cycle.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(_registry.Count, Is.Zero);
        }

        [Test]
        public void ActivityResolverExceptionDoesNotAdvancePhase()
        {
            Brigade second = AddBrigade(2, BrigadeType.Mechanic, _target);

            TurnPhaseResolver resolver = CreateResolver(
                move: CreateMove(),
                enableDefaults: false,
                activityResolver: id =>
                {
                    throw new InvalidOperationException(
                        "Injected activity preparation failure.");
                },
                second: second);

            Assert.Throws<InvalidOperationException>(() => resolver.ResolvePhase(1));

            AssertWorking(_brigade, _source, false);
            AssertWorking(second, _target, false);

            Assert.That(_cycle.Stage,
                Is.EqualTo(TurnStage.ActionResolution));
            Assert.That(_cycle.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(_registry.Count, Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PreparedMoveAndDefaultWorkRemainUnchangedUntilCommit(bool changePersonnel)
        {
            Brigade second = AddBrigade(2, BrigadeType.Mechanic, _target);
            TurnPhaseResolver resolver = CreateResolver(move: CreateMove(), second: second);
            var prepared = BastionMarch.Simulation.EditModeTests.Support.PhaseTestAccess.PreparePhase(resolver, 1);

            AssertWorking(_brigade, _source, false);
            AssertWorking(second, _target, false);
            Assert.That(_source.OccupyingBrigadeIds, Does.Contain(_brigade.Id));
            Assert.That(_target.OccupyingBrigadeIds, Has.No.Member(_brigade.Id));
            Assert.That(_cycle.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(_registry.Count, Is.Zero);

            if (changePersonnel)
            {
                second.ApplyCasualties(1);
                var error = Assert.Throws<System.Reflection.TargetInvocationException>(() => prepared.CommitWorld());
                Assert.That(error.InnerException, Is.TypeOf<InvalidOperationException>());
                Assert.That(error.InnerException.Message, Does.Contain("Working personnel changed before commit."));
                AssertWorking(_brigade, _source, false);
                AssertWorking(second, _target, false);
                Assert.That(_source.OccupyingBrigadeIds, Does.Contain(_brigade.Id));
                Assert.That(_target.OccupyingBrigadeIds, Has.No.Member(_brigade.Id));
                Assert.That(_cycle.CurrentActionPhase, Is.EqualTo(1));
                Assert.That(_registry.Count, Is.Zero);
                return;
            }

            prepared.CommitWorld();
            AssertWorking(_brigade, _target, false);
            AssertWorking(second, _target, true);
            Assert.That(_source.OccupyingBrigadeIds, Has.No.Member(_brigade.Id));
            Assert.That(_target.OccupyingBrigadeIds, Does.Contain(_brigade.Id));
            Assert.That(_cycle.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(_registry.Count, Is.Zero);

            PhaseResolutionResult result = prepared.Complete();
            Assert.That(result.ModuleWorkTickCount, Is.EqualTo(1));
            Assert.That(result.ModuleWorkTicks.Single().BrigadeId, Is.EqualTo(second.Id));
            Assert.That(result.ModuleWorkTicks.Single().WorkingPersonnel, Is.EqualTo(6));
            Assert.That(_cycle.CurrentActionPhase, Is.EqualTo(2));
        }

        private TurnPhaseResolver CreateResolver(
            MoveBrigadeOrder move = null,
            bool enableDefaults = true,
            Func<Guid, IBrigadeActivity> activityResolver = null,
            Brigade second = null)
        {
            var participants = new List<TurnBrigadeParticipant>
            {
                new TurnBrigadeParticipant(_brigade.Id, _brigade.Number)
            };

            if (second != null)
            {
                participants.Add(
                    new TurnBrigadeParticipant(second.Id, second.Number));
            }

            _cycle = new TurnCycle(1, 2, participants);
            _registry = new OrderExecutionRegistry();

            var draft = new TurnPlanDraft(
                _cycle.TurnNumber,
                _cycle.ActionPhaseCount,
                _cycle.ActiveBrigades);

            if (move != null)
            {
                Assert.That(draft.TryAddOrder(move).IsSuccess, Is.True);
                Assert.That(
                    draft.TryAddReservation(
                        new PhaseReservation(
                            move.OrderId, 1, move.BrigadeId)).IsSuccess,
                    Is.True);
            }

            ConfirmedTurnPlan plan = ConfirmedTurnPlan.CreateSnapshot(draft);

            Assert.That(_cycle.TryConfirmPlanning().IsSuccess, Is.True);

            return new TurnPhaseResolver(
                _cycle,
                plan,
                _registry,
                activityResolver ?? (id => null),
                _bastion,
                enableDefaults ? _profiles : null);
        }

        private MoveBrigadeOrder CreateMove()
        {
            return new MoveBrigadeOrder(
                Guid.NewGuid(),
                _brigade.Id,
                _source.Id,
                _target.Id,
                _passage.Id);
        }

        private ModuleInstance Install(ModuleDefinition definition, int x)
        {
            ModulePlacementResult result =
                _bastion.TryInstallModule(
                    definition, new GridPosition(x, 0));

            Assert.That(result.IsSuccess, Is.True);
            return result.Module;
        }

        private Brigade AddBrigade(
            int number,
            BrigadeType type,
            ModuleInstance module)
        {
            var brigade = new Brigade(number, type, 6, 6);

            Assert.That(_bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(
                _bastion.TryDeployBrigadeToModule(
                    brigade.Id, module.Id).IsSuccess,
                Is.True);

            return brigade;
        }

        private void AssertWorking(
            Brigade brigade,
            ModuleInstance expectedModule,
            bool expectedWorking)
        {
            Assert.That(
                _bastion.TryGetBrigadeOperationalState(
                    brigade.Id, out BrigadeOperationalState state),
                Is.True);

            Assert.That(state.CurrentModuleId,
                Is.EqualTo(expectedModule.Id));
            Assert.That(state.IsWorking, Is.EqualTo(expectedWorking));

            Assert.That(
                expectedModule.WorkingBrigadeIds.Contains(brigade.Id),
                Is.EqualTo(expectedWorking));
        }

        private sealed class TestActivity : BrigadeActivity
        {
            public TestActivity(Guid brigadeId) : base(brigadeId)
            {
            }
        }
    }
}
