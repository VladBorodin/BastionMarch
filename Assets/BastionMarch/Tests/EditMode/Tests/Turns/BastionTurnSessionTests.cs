
using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Resolution;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Turns
{
    [TestFixture]
    public sealed class BastionTurnSessionTests
    {
        private Bastion _bastion;
        private Brigade _brigade;
        private ModuleInstance _source;
        private ModuleInstance _target;
        private ModulePassage _passage;

        [SetUp]
        public void SetUp()
        {
            _bastion = new Bastion("turn-session-test", 4, 2);

            ModuleDefinition definition =
                InitialModuleDefinitions.CreateCatalog()
                    .GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            _source = _bastion.TryInstallModule(
                definition, new GridPosition(0, 0)).Module;

            _target = _bastion.TryInstallModule(
                definition, new GridPosition(1, 0)).Module;

            _brigade = new Brigade(
                1, BrigadeType.Mechanic, 6, 6);

            Assert.That(
                _bastion.TryAddBrigade(_brigade), Is.True);

            Assert.That(
                _bastion.TryDeployBrigadeToModule(
                    _brigade.Id, _source.Id).IsSuccess,
                Is.True);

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
        public void SessionStartsInPlanning()
        {
            BastionTurnSession session = CreateSession();

            Assert.That(session.Cycle.Stage,
                Is.EqualTo(TurnStage.Planning));

            Assert.That(session.Cycle.TurnNumber, Is.EqualTo(1));
            Assert.That(session.Cycle.ActionPhaseCount, Is.EqualTo(2));

            Assert.That(session.Draft.ParticipantCount, Is.EqualTo(1));
            Assert.That(session.Draft.Participants[0].BrigadeId,
                Is.EqualTo(_brigade.Id));

            Assert.That(session.ConfirmedPlan, Is.Null);
            Assert.That(session.LastPhaseResult, Is.Null);
            Assert.That(session.ExecutionRegistry.Count, Is.Zero);
        }

        [Test]
        public void CannotResolveBeforePlanningConfirmation()
        {
            BastionTurnSession session = CreateSession();

            Assert.Throws<InvalidOperationException>(() =>
                session.ResolveCurrentPhase());

            Assert.That(session.Cycle.Stage,
                Is.EqualTo(TurnStage.Planning));

            AssertLocation(_source);
        }

        [Test]
        public void InvalidPlanDoesNotAdvanceTime()
        {
            BastionTurnSession session = CreateSession();

            // Приказ без PhaseReservation:
            // существующий validator обязан его отклонить.
            MoveBrigadeOrder order = CreateMove();

            Assert.That(
                session.Draft.TryAddOrder(order).IsSuccess,
                Is.True);

            TurnPlanningConfirmationResult result =
                session.ConfirmPlanning();

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Assessment.FailureReason,
                Is.EqualTo(TurnPlanFailureReason.OrderHasNoReservations));

            Assert.That(session.Cycle.Stage,
                Is.EqualTo(TurnStage.Planning));

            Assert.That(session.ConfirmedPlan, Is.Null);
            AssertLocation(_source);
        }

        [Test]
        public void EmptyTurnReachesTurnEndAndStartsNextTurn()
        {
            BastionTurnSession session = CreateSession();

            Assert.That(
                session.ConfirmPlanning().IsSuccess, Is.True);

            session.ResolveCurrentPhase();
            session.ResolveCurrentPhase();

            Assert.That(session.Cycle.Stage,
                Is.EqualTo(TurnStage.TurnEnd));

            Assert.That(
                session.BeginNextTurn().IsSuccess, Is.True);

            Assert.That(session.Cycle.TurnNumber, Is.EqualTo(2));
            Assert.That(session.Cycle.Stage,
                Is.EqualTo(TurnStage.Planning));

            Assert.That(session.Draft.TurnNumber, Is.EqualTo(2));
            Assert.That(session.ConfirmedPlan, Is.Null);
            Assert.That(session.LastPhaseResult, Is.Null);
        }

        [Test]
        public void IdleBrigadeStartsDefaultWorkDuringFreePhase()
        {
            BastionTurnSession session = CreateSession();

            Assert.That(
                session.ConfirmPlanning().IsSuccess, Is.True);

            PhaseResolutionResult result =
                session.ResolveCurrentPhase();

            Assert.That(result.ModuleWorkTickCount, Is.EqualTo(1));
            Assert.That(result.ModuleWorkTicks[0].ModuleId,
                Is.EqualTo(_source.Id));

            Assert.That(
                _bastion.TryGetBrigadeOperationalState(
                    _brigade.Id, out BrigadeOperationalState state),
                Is.True);

            Assert.That(state.IsWorking, Is.True);
            Assert.That(session.Cycle.CurrentActionPhase,
                Is.EqualTo(2));

            Assert.That(session.LastPhaseResult, Is.SameAs(result));
        }

        [Test]
        public void MoveThenWorkIsExecutedThroughSession()
        {
            BastionTurnSession session = CreateSession();

            MoveBrigadeOrder move = CreateMove();

            Assert.That(
                session.Draft.TryAddOrder(move).IsSuccess,
                Is.True);

            Assert.That(
                session.Draft.TryAddReservation(
                    new PhaseReservation(
                        move.OrderId, 1, _brigade.Id)).IsSuccess,
                Is.True);

            Assert.That(
                session.ConfirmPlanning().IsSuccess,
                Is.True);

            PhaseResolutionResult first =
                session.ResolveCurrentPhase();

            Assert.That(first.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(first.ModuleWorkTickCount, Is.Zero);
            AssertLocation(_target);

            PhaseResolutionResult second =
                session.ResolveCurrentPhase();

            Assert.That(second.ModuleWorkTickCount, Is.EqualTo(1));
            Assert.That(second.ModuleWorkTicks[0].ModuleId,
                Is.EqualTo(_target.Id));

            Assert.That(session.Cycle.Stage,
                Is.EqualTo(TurnStage.TurnEnd));

            Assert.That(
                session.ExecutionRegistry.TryGet(
                    move.OrderId, out OrderExecutionState state),
                Is.True);

            Assert.That(state.IsCompleted, Is.True);
        }

        [Test]
        public void NextTurnRefreshesParticipantsAndKeepsRegistry()
        {
            BastionTurnSession session = CreateSession();

            OrderExecutionRegistry registry =
                session.ExecutionRegistry;

            Assert.That(
                session.ConfirmPlanning().IsSuccess,
                Is.True);

            session.ResolveCurrentPhase();
            session.ResolveCurrentPhase();

            _brigade.ApplyCasualties(
                _brigade.CurrentPersonnel);

            Assert.That(_brigade.IsDisbanded, Is.True);

            Assert.That(
                session.BeginNextTurn().IsSuccess,
                Is.True);

            Assert.That(session.Cycle.ActiveBrigadeCount,
                Is.Zero);

            Assert.That(session.ExecutionRegistry,
                Is.SameAs(registry));

            Assert.That(session.Draft.ParticipantCount,
                Is.Zero);
        }
        
        [Test]
        public void OwnedRegistryRejectsExternalInsertion()
        {
            var session = CreateSession();
            var state = OrderExecutionState.Start(CreateMove());
            Assert.Throws<InvalidOperationException>(() => session.ExecutionRegistry.Add(state));
            Assert.That(session.ExecutionRegistry.Count, Is.Zero);
            Assert.That(session.Cycle.Stage, Is.EqualTo(TurnStage.Planning));
        }

        [Test]
        public void IndependentResolverCannotPublishIntoOwnedRegistry()
        {
            var session = CreateSession();
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            var cycle = new TurnCycle(1, session.Cycle.ActionPhaseCount, session.Cycle.ActiveBrigades);
            Assert.That(cycle.TryConfirmPlanning().IsSuccess, Is.True);
            int callbacks = 0;
            var resolver = new TurnPhaseResolver(cycle, session.ConfirmedPlan, session.ExecutionRegistry,
                _ => { callbacks++; return null; });

            Assert.Throws<InvalidOperationException>(() => resolver.ResolvePhase(1));
            Assert.That(callbacks, Is.Zero);
            Assert.That(session.ExecutionRegistry.Count, Is.Zero);
            Assert.That(cycle.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(session.Cycle.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(session.ResolveCurrentPhase().ActionPhase, Is.EqualTo(1));
        }

        [Test]
        public void PublishedRouteAndExecutionStateCannotBeChangedExternally()
        {
            var session = CreateSession();
            var planned = session.TryPlanRoute(_brigade.Id, _target.Id, 1);
            Assert.That(planned.IsSuccess, Is.True);
            var route = planned.RoutePlan;
            Assert.That(session.TryGetRoutePlan(_brigade.Id, out var fromSession), Is.True);
            Assert.That(fromSession, Is.SameAs(route));
            Assert.That(session.RoutePlans.Single(), Is.SameAs(route));
            var step = route.NextStep;
            Assert.Throws<InvalidOperationException>(() => route.TryAdvance(step.PassageId, step.FromModuleId, step.ToModuleId));
            Assert.Throws<InvalidOperationException>(() => route.TryMarkBlocked());
            Assert.That(route.CompletedStepCount, Is.Zero);
            Assert.That(route.IsBlocked, Is.False);
            AssertLocation(_source);

            var orderId = session.Draft.Orders.Single().OrderId;
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(route.IsCompleted, Is.True);
            AssertLocation(_target);
            Assert.That(session.ExecutionRegistry.TryGet(orderId, out var state), Is.True);
            Assert.That(state.IsCompleted, Is.True);
            Assert.That(Assert.Throws<InvalidOperationException>(() => state.ApplyProgressTick()).Message,
                Is.EqualTo("Published order execution state is read-only."));
            Assert.That(Assert.Throws<InvalidOperationException>(() => state.Fail()).Message,
                Is.EqualTo("Published order execution state is read-only."));
            Assert.That(state.CompletedPhases, Is.EqualTo(1));
        }

        [Test]
        public void PlanMoveAddsOrderAndReservationWithoutWorldMutation()
        {
            BastionTurnSession session = CreateSession();

            MovePlanningResult result =
                session.TryPlanMove(_brigade.Id, _target.Id, 1);

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Order, Is.Not.Null);
            Assert.That(result.Order.BrigadeId, Is.EqualTo(_brigade.Id));
            Assert.That(result.Order.SourceModuleId, Is.EqualTo(_source.Id));
            Assert.That(result.Order.TargetModuleId, Is.EqualTo(_target.Id));
            Assert.That(result.Order.PassageId, Is.EqualTo(_passage.Id));

            Assert.That(session.Draft.OrderCount, Is.EqualTo(1));
            Assert.That(session.Draft.ReservationCount, Is.EqualTo(1));

            Assert.That(session.Draft.PhaseReservations[0].OrderId,
                Is.EqualTo(result.Order.OrderId));
            Assert.That(session.Draft.PhaseReservations[0].ActionPhase,
                Is.EqualTo(1));

            AssertLocation(_source);
            Assert.That(session.Cycle.Stage, Is.EqualTo(TurnStage.Planning));
        }

        [Test]
        public void BlockedPassageDoesNotModifyDraft()
        {
            BastionTurnSession session = CreateSession();
            _passage.SetState(ModulePassageState.Locked);

            MovePlanningResult result =
                session.TryPlanMove(_brigade.Id, _target.Id, 1);

            Assert.That(result.FailureReason,
                Is.EqualTo(MovePlanningFailureReason.NoTraversablePassage));
            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(session.Draft.ReservationCount, Is.Zero);
            AssertLocation(_source);
        }

        [Test]
        public void MissingPassageDoesNotModifyDraft()
        {
            BastionTurnSession session = CreateSession();

            Assert.That(
                _bastion.TryRemovePassage(_passage.Id, out _),
                Is.True);

            MovePlanningResult result =
                session.TryPlanMove(_brigade.Id, _target.Id, 1);

            Assert.That(result.FailureReason,
                Is.EqualTo(MovePlanningFailureReason.NoTraversablePassage));
            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(session.Draft.ReservationCount, Is.Zero);
        }

        [Test]
        public void SameModuleCannotBeMoveTarget()
        {
            BastionTurnSession session = CreateSession();

            MovePlanningResult result =
                session.TryPlanMove(_brigade.Id, _source.Id, 1);

            Assert.That(result.FailureReason,
                Is.EqualTo(MovePlanningFailureReason.SameModule));
            Assert.That(session.Draft.OrderCount, Is.Zero);
        }

        [Test]
        public void OutOfRangePhaseDoesNotModifyDraft()
        {
            BastionTurnSession session = CreateSession();

            MovePlanningResult result =
                session.TryPlanMove(_brigade.Id, _target.Id, 3);

            Assert.That(result.FailureReason,
                Is.EqualTo(MovePlanningFailureReason.ActionPhaseOutOfRange));
            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(session.Draft.ReservationCount, Is.Zero);
        }

        [Test]
        public void UnknownBrigadeCannotBePlanned()
        {
            BastionTurnSession session = CreateSession();

            MovePlanningResult result =
                session.TryPlanMove(Guid.NewGuid(), _target.Id, 1);

            Assert.That(result.FailureReason,
                Is.EqualTo(MovePlanningFailureReason.BrigadeNotParticipant));
            Assert.That(session.Draft.OrderCount, Is.Zero);
        }

        [Test]
        public void ReserveJoinsOnlyAtNextTurnBoundaryAfterDeployment()
        {
            var reserve = new Brigade(2, BrigadeType.Mechanic, 6, 6);
            Assert.That(_bastion.TryAddBrigade(reserve), Is.True);
            var session = CreateSession();
            var original = new[] { _brigade.Id };
            CollectionAssert.AreEqual(original, session.Cycle.ActiveBrigades.Select(item => item.BrigadeId));
            CollectionAssert.AreEqual(original, session.Draft.Participants.Select(item => item.BrigadeId));
            Assert.That(session.TryPlanMove(reserve.Id, _target.Id, 1).FailureReason,
                Is.EqualTo(MovePlanningFailureReason.BrigadeNotParticipant));
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            var confirmed = session.ConfirmedPlan;

            Assert.That(_bastion.TryDeployBrigadeToModule(reserve.Id, _target.Id).IsSuccess, Is.True);
            CollectionAssert.AreEqual(original, session.Cycle.ActiveBrigades.Select(item => item.BrigadeId));
            CollectionAssert.AreEqual(original, confirmed.Participants.Select(item => item.BrigadeId));
            Assert.That(session.ResolveCurrentPhase().ModuleWorkTicks.Any(item => item.BrigadeId == reserve.Id), Is.False);
            Assert.That(session.ResolveCurrentPhase().ModuleWorkTicks.Any(item => item.BrigadeId == reserve.Id), Is.False);
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);

            var next = new[] { _brigade.Id, reserve.Id };
            CollectionAssert.AreEqual(next, session.Cycle.ActiveBrigades.Select(item => item.BrigadeId));
            CollectionAssert.AreEqual(next, session.Draft.Participants.Select(item => item.BrigadeId));
            CollectionAssert.AreEqual(original, confirmed.Participants.Select(item => item.BrigadeId));
            Assert.That(session.TryPlanMove(reserve.Id, _source.Id, 1).IsSuccess, Is.True);
        }

        [Test]
        public void UndeployedParticipantKeepsSnapshotButCannotPlanMove()
        {
            var session = CreateSession();
            Assert.That(_bastion.TryUndeployBrigade(_brigade.Id).IsSuccess, Is.True);
            Assert.That(session.Cycle.ActiveBrigadeCount, Is.EqualTo(1));
            Assert.That(session.Draft.ParticipantCount, Is.EqualTo(1));
            Assert.That(session.TryPlanMove(_brigade.Id, _target.Id, 1).FailureReason,
                Is.EqualTo(MovePlanningFailureReason.BrigadeNotDeployed));
            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            var confirmed = session.ConfirmedPlan;
            Assert.That(session.ResolveCurrentPhase().ModuleWorkTickCount, Is.Zero);
            Assert.That(session.ResolveCurrentPhase().ModuleWorkTickCount, Is.Zero);
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.Cycle.ActiveBrigades, Is.Empty);
            Assert.That(session.Draft.Participants, Is.Empty);
            Assert.That(confirmed.ParticipantCount, Is.EqualTo(1));
            Assert.That(_bastion.TryGetBrigade(_brigade.Id, out var owned), Is.True);
            Assert.That(owned, Is.SameAs(_brigade));
        }

        [Test]
        public void ReserveOnlyBastionCanCompleteEmptyTurn()
        {
            Assert.That(_bastion.TryUndeployBrigade(_brigade.Id).IsSuccess, Is.True);
            var session = CreateSession();
            Assert.That(session.Cycle.ActiveBrigades, Is.Empty);
            Assert.That(session.Draft.Participants, Is.Empty);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ConfirmedPlan.ParticipantCount, Is.Zero);
            Assert.That(session.ResolveCurrentPhase().ModuleWorkTickCount, Is.Zero);
            Assert.That(session.ResolveCurrentPhase().ModuleWorkTickCount, Is.Zero);
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.Cycle.ActiveBrigades, Is.Empty);
            Assert.That(_bastion.TryGetBrigade(_brigade.Id, out var owned), Is.True);
            Assert.That(owned, Is.SameAs(_brigade));
        }

        [Test]
        public void SameBrigadeCannotReceiveSecondMoveThisTurn()
        {
            BastionTurnSession session = CreateSession();

            Assert.That(
                session.TryPlanMove(_brigade.Id, _target.Id, 1).IsSuccess,
                Is.True);

            MovePlanningResult second =
                session.TryPlanMove(_brigade.Id, _target.Id, 2);

            Assert.That(second.FailureReason,
                Is.EqualTo(MovePlanningFailureReason.BrigadeMoveAlreadyPlanned));

            Assert.That(session.Draft.OrderCount, Is.EqualTo(1));
            Assert.That(session.Draft.ReservationCount, Is.EqualTo(1));
        }

        [Test]
        public void CannotPlanMoveAfterConfirmation()
        {
            BastionTurnSession session = CreateSession();

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

            MovePlanningResult result =
                session.TryPlanMove(_brigade.Id, _target.Id, 1);

            Assert.That(result.FailureReason,
                Is.EqualTo(MovePlanningFailureReason.PlanningNotActive));
            Assert.That(session.Draft.OrderCount, Is.Zero);
        }

        [Test]
        public void DifferentBrigadesCanPlanMovesInSamePhase()
        {
            var second = new Brigade(
                2, BrigadeType.Mechanic, 6, 6);

            Assert.That(_bastion.TryAddBrigade(second), Is.True);

            Assert.That(
                _bastion.TryDeployBrigadeToModule(
                    second.Id, _target.Id).IsSuccess,
                Is.True);

            BastionTurnSession session = CreateSession();

            Assert.That(
                session.TryPlanMove(_brigade.Id, _target.Id, 1).IsSuccess,
                Is.True);

            Assert.That(
                session.TryPlanMove(second.Id, _source.Id, 1).IsSuccess,
                Is.True);

            Assert.That(session.Draft.OrderCount, Is.EqualTo(2));
            Assert.That(session.Draft.ReservationCount, Is.EqualTo(2));

            Assert.That(
                session.Draft.PhaseReservations.All(r => r.ActionPhase == 1),
                Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
        }

        [Test]
        public void AtomicOrderRegistrationRejectsPhaseCollision()
        {
            BastionTurnSession session = CreateSession();

            Assert.That(
                session.TryPlanMove(_brigade.Id, _target.Id, 1).IsSuccess,
                Is.True);

            var secondOrder = CreateMove();

            var secondReservation = new PhaseReservation(
                secondOrder.OrderId,
                1,
                _brigade.Id);

            Assert.That(
                session.Draft.TryAddOrderWithReservation(
                    secondOrder, secondReservation),
                Is.False);

            Assert.That(session.Draft.OrderCount, Is.EqualTo(1));
            Assert.That(session.Draft.ReservationCount, Is.EqualTo(1));
        }

        private BastionTurnSession CreateSession()
        {
            return new BastionTurnSession(
                _bastion,
                InitialBrigadeWorkProfiles.CreateCatalog());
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

        private void AssertLocation(ModuleInstance expected)
        {
            Assert.That(
                _bastion.TryGetBrigadeLocation(
                    _brigade.Id, out ModuleInstance actual),
                Is.True);

            Assert.That(actual.Id, Is.EqualTo(expected.Id));
        }
    }
}
