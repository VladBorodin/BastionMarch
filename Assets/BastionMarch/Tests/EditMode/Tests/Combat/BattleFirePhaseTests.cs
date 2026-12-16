using System;
using System.Linq;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.EditModeTests.Support;
using NUnit.Framework;
using Shooter = BastionMarch.Simulation.EditModeTests.Combat.FirePhaseScenario.Shooter;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleFirePhaseTests
    {
        private FirePhaseScenario _scenario;
        private BattleTurnCoordinator _battle => _scenario.Battle;
        private Shooter _first { get => _scenario.First; set => _scenario.First = value; }
        private Shooter _second { get => _scenario.Second; set => _scenario.Second = value; }
        private BattleParticipant _target { get => _scenario.Target; set => _scenario.Target = value; }

        [SetUp]
        public void SetUp()
        {
            _scenario = new FirePhaseScenario();
        }

        [Test]
        public void IndependentScenariosDoNotShareWorldOrEnergyBudget()
        {
            Assert.That(_scenario.Battle, Is.Null);
            Assert.That(_first.Local, Is.Null);
            Assert.That(_first.Budget, Is.Null);
            Start();
            var budget = _first.Budget;
            Assert.That(budget.TrySpendForDirectGrid(10), Is.True);
            long remaining = budget.RemainingEnergyUnits;

            var other = new FirePhaseScenario();
            Assert.That(other.Battle, Is.Null);
            Assert.That(other.First.Local, Is.Null);
            Assert.That(other.First.Budget, Is.Null);
            other.Start();

            Assert.That(other.Battle, Is.Not.SameAs(_battle));
            Assert.That(other.Battle.Space, Is.Not.SameAs(_battle.Space));
            Assert.That(other.First.Participant.Bastion, Is.Not.SameAs(_first.Participant.Bastion));
            Assert.That(other.Second.Participant.Bastion, Is.Not.SameAs(_second.Participant.Bastion));
            Assert.That(other.First.Local, Is.Not.SameAs(_first.Local));
            Assert.That(other.First.Budget, Is.Not.SameAs(budget));
            Assert.That(other.Second.Budget, Is.Not.SameAs(_second.Budget));
            Assert.That(other.First.Budget.RemainingEnergyUnits, Is.EqualTo(budget.InitialEnergyUnits));
            Assert.That(budget.RemainingEnergyUnits, Is.EqualTo(remaining));
        }

        [Test]
        public void IndependentBastionsApproveInStableSourceOrderWithoutSpending()
        {
            Start();
            var first = Order(_first);
            var second = Order(_second);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var energy1 = _first.Budget.RemainingEnergyUnits;
            var energy2 = _second.Budget.RemainingEnergyUnits;
            var result = Assess(Source(_second, second), Source(_first, first));
            Assert.That(result.IsReady, Is.True);
            CollectionAssert.AreEqual(new[] { first.OrderId, second.OrderId }, result.Orders.Select(item => item.Order.OrderId));
            Assert.That(result.Orders[0].LaunchPosition, Is.EqualTo(new BattlePosition(95m, 5m)));
            Assert.That(result.Orders[1].LaunchPosition, Is.EqualTo(new BattlePosition(305m, 5m)));
            Assert.That(result.PreparedMovement.Space, Is.SameAs(space));
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(energy1));
            Assert.That(_second.Budget.RemainingEnergyUnits, Is.EqualTo(energy2));
            AssertUnchanged(time, space);
            Assert.That(Assess(Source(_first, first), Source(_second, second)).IsReady, Is.True);
        }

        [Test]
        public void AllSourcesUseTheSameProjectedTargetPosition()
        {
            Start();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var result = _battle.AssessFirePhase(time, new[] { new BattleMoveRequest(_target.Id, 10m) },
                new[] { Source(_first, Order(_first)), Source(_second, Order(_second)) }, Array.Empty<BattleBrigadeTransferRequest>());
            Assert.That(result.IsReady, Is.True);
            Assert.That(result.Orders[0].ResolvedAim.BattlePoint, Is.EqualTo(new BattlePosition(505m, 5m)));
            Assert.That(result.Orders[1].ResolvedAim.BattlePoint, Is.EqualTo(new BattlePosition(505m, 5m)));
            Assert.That(result.PreparedMovement.Space.TryGetParticipant(_target.Id, out var projected), Is.True);
            Assert.That(projected.Position.X, Is.EqualTo(510m));
            AssertUnchanged(time, space);
        }

        [Test]
        public void WorldPointDoesNotFollowMovingParticipant()
        {
            Start();
            var point = new BattlePosition(495m, 5m);
            var result = _battle.AssessFirePhase(_battle.CurrentTime, new[] { new BattleMoveRequest(_target.Id, 10m) },
                new[] { Source(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(point))) }, Array.Empty<BattleBrigadeTransferRequest>());
            Assert.That(result.IsReady, Is.True);
            Assert.That(result.Orders[0].ResolvedAim.BattlePoint, Is.EqualTo(point));
        }

        [Test]
        public void RejectedMovementDoesNotApproveFireOrAdvanceTime()
        {
            Start();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var result = _battle.AssessFirePhase(time, new[] { new BattleMoveRequest(_target.Id, 101m) },
                new[] { Source(_first, Order(_first)) }, Array.Empty<BattleBrigadeTransferRequest>());
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.MovementRejected));
            Assert.That(result.PreparedMovement.FailureReason, Is.EqualTo(BattleMovementFailureReason.MovementLimitExceeded));
            Assert.That(result.Orders, Is.Empty);
            AssertUnchanged(time, space);
        }

        [Test]
        public void AFailureInSecondBastionDoesNotPublishFirstApproval()
        {
            Start();
            Assert.That(_second.Mount.TryCancelPreparation(), Is.True);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var order = Order(_second);
            var energy1 = _first.Budget.RemainingEnergyUnits;
            var energy2 = _second.Budget.RemainingEnergyUnits;
            var result = Assess(Source(_first, Order(_first)), Source(_second, order));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ReadinessRejected));
            Assert.That(result.FailedSourceId, Is.EqualTo(_second.Participant.Id));
            Assert.That(result.FailedOrderId, Is.EqualTo(order.OrderId));
            Assert.That(result.ReadinessFailure.ResourceFailure.ResourceFailureReason, Is.EqualTo(WeaponResourceReadinessFailureReason.WeaponNotReady));
            Assert.That(result.Orders, Is.Empty);
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(energy1));
            Assert.That(_second.Budget.RemainingEnergyUnits, Is.EqualTo(energy2));
            AssertUnchanged(time, space);
        }

        [Test]
        public void DuplicateSourceIsRejectedRatherThanSplittingItsResources()
        {
            Start();
            var result = Assess(Source(_first, Order(_first)), Source(_first, Order(_first)));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.DuplicateSource));
            Assert.That(result.FailedSourceId, Is.EqualTo(_first.Participant.Id));
            Assert.That(result.Orders, Is.Empty);
        }

        [Test]
        public void DuplicateOrderIdentityAcrossBastionsIsRejected()
        {
            Start();
            var id = Guid.NewGuid();
            var result = Assess(Source(_second, Order(_second, id)), Source(_first, Order(_first, id)));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.DuplicateOrder));
            Assert.That(result.FailedSourceId, Is.EqualTo(_second.Participant.Id));
            Assert.That(result.FailedOrderId, Is.EqualTo(id));
            Assert.That(result.Orders, Is.Empty);
        }

        [Test]
        public void SourceOutsideThisBattleCannotParticipate()
        {
            Start();
            var stranger = CreateShooter(Guid.NewGuid(), 700m, BattleFacing.Right);
            var result = Assess(Source(stranger, Order(stranger)));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.SourceNotManaged));
            Assert.That(result.FailedSourceId, Is.EqualTo(stranger.Participant.Id));
        }

        [Test]
        public void MissingBudgetIsReportedWithoutOpeningOne()
        {
            Start(openBudgets: false);
            var result = Assess(Source(_first, Order(_first)));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ReadinessRejected));
            Assert.That(result.ReadinessFailure.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.BudgetMissing));
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
        }

        [Test]
        public void EnergyBudgetOfAnotherBastionCannotAuthorizeFire()
        {
            Start();
            var result = Assess(new BattleFireSourceRequest(_first.Mapping, _second.Budget, new[] { Order(_first) }));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ReadinessRejected));
            Assert.That(result.ReadinessFailure.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.BudgetMismatch));
        }

        [Test]
        public void EmptySourceBatchIsRejectedButNoFireSourcesIsValid()
        {
            Start();
            var empty = Assess();
            Assert.That(empty.IsReady, Is.True);
            Assert.That(empty.Orders, Is.Empty);
            var result = Assess(Source(_first));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ReadinessRejected));
            Assert.That(result.ReadinessFailure.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.EmptyBatch));
        }

        [Test]
        public void ABrigadeCannotFireAndTransferInTheSamePhase()
        {
            Start();
            var order = Order(_first);
            var external = new BattleParticipant(Guid.NewGuid(), _first.Participant.SideId, "Crew", default);
            var transfer = BattleBrigadeTransferRequest.Send(_first.Participant.Id, _first.Crew.Id, _first.Gun.Id, external);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var result = _battle.AssessFirePhase(time, Array.Empty<BattleMoveRequest>(),
                new[] { Source(_first, order) }, new[] { transfer });
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.TransferConflict));
            Assert.That(result.FailedOrderId, Is.EqualTo(order.OrderId));
            Assert.That(_first.Participant.Bastion.IsBrigadeExternal(_first.Crew.Id), Is.False);
            AssertUnchanged(time, space);
        }

        [Test]
        public void UnrelatedTransferDoesNotBlockAnotherBastionsFire()
        {
            Start();
            var external = new BattleParticipant(Guid.NewGuid(), _second.Participant.SideId, "Crew", default);
            var transfer = BattleBrigadeTransferRequest.Send(_second.Participant.Id, _second.Crew.Id, _second.Gun.Id, external);
            var result = _battle.AssessFirePhase(_battle.CurrentTime, Array.Empty<BattleMoveRequest>(),
                new[] { Source(_first, Order(_first)) }, new[] { transfer });
            Assert.That(result.IsReady, Is.True);
            Assert.That(result.Orders.Count, Is.EqualTo(1));
            Assert.That(_second.Participant.Bastion.IsBrigadeExternal(_second.Crew.Id), Is.False);
        }

        [Test]
        public void StaleOrForeignTimeCannotAssessCurrentBattle()
        {
            Start();
            var foreign = new BattleSession(_battle.Space);
            Assert.That(foreign.TryConfirmPlanning(foreign.CurrentTime).IsSuccess, Is.True);
            Assert.Throws<InvalidOperationException>(() => _battle.AssessFirePhase(foreign.CurrentTime,
                Array.Empty<BattleMoveRequest>(), Array.Empty<BattleFireSourceRequest>(), Array.Empty<BattleBrigadeTransferRequest>()));
            var previous = _battle.CurrentTime;
            Assert.That(_battle.TryResolvePhase(previous, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.Throws<InvalidOperationException>(() => _battle.AssessFirePhase(previous,
                Array.Empty<BattleMoveRequest>(), Array.Empty<BattleFireSourceRequest>(), Array.Empty<BattleBrigadeTransferRequest>()));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReentrantInputCannotAdvanceOrAssessTheOldPhaseAgain(bool preview)
        {
            Start();
            var time = _battle.CurrentTime;
            var oldBudget = _first.Budget;
            var originalSpace = _battle.Space;

            IEnumerable<BattleMoveRequest> AdvanceDuringEnumeration()
            {
                Assert.That(_battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
                yield break;
            }

            if (preview)
                Assert.Throws<InvalidOperationException>(() => _battle.AssessFirePhase(time,
                    AdvanceDuringEnumeration(), Array.Empty<BattleFireSourceRequest>(), Array.Empty<BattleBrigadeTransferRequest>()));
            else
                Assert.Throws<InvalidOperationException>(() => _battle.TryResolveSpatialPhase(time,
                    AdvanceDuringEnumeration(), Array.Empty<BattleParticipant>(), Array.Empty<Guid>()));

            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_first.Local.LastPhaseResult.ActionPhase, Is.EqualTo(1));
            Assert.That(_second.Local.LastPhaseResult.ActionPhase, Is.EqualTo(1));
            Assert.That(_battle.Space, Is.SameAs(originalSpace));
            Assert.That(oldBudget.IsClosed, Is.True);
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_battle.FireJournal, Is.Empty);
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void SourceRequestCopiesOrdersAndRejectsNullItems()
        {
            Start();
            var original = Order(_first);
            var array = new[] { original };
            var source = new BattleFireSourceRequest(_first.Mapping, _first.Budget, array);
            array[0] = Order(_first);
            Assert.That(source.Orders[0], Is.SameAs(original));
            Assert.Throws<ArgumentNullException>(() => new BattleFireSourceRequest(null, _first.Budget, array));
            Assert.Throws<ArgumentNullException>(() => new BattleFireSourceRequest(_first.Mapping, _first.Budget, null));
            Assert.Throws<ArgumentException>(() => new BattleFireSourceRequest(_first.Mapping, _first.Budget, new BattleFireOrder[] { null }));
        }

        [Test]
        public void AssessmentRejectsMalformedInputsBeforeMutation()
        {
            Start();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var moves = Array.Empty<BattleMoveRequest>();
            var sources = Array.Empty<BattleFireSourceRequest>();
            var transfers = Array.Empty<BattleBrigadeTransferRequest>();
            Assert.Throws<ArgumentNullException>(() => _battle.AssessFirePhase(time, null, sources, transfers));
            Assert.Throws<ArgumentNullException>(() => _battle.AssessFirePhase(time, moves, null, transfers));
            Assert.Throws<ArgumentNullException>(() => _battle.AssessFirePhase(time, moves, sources, null));
            Assert.Throws<ArgumentException>(() => _battle.AssessFirePhase(time, new BattleMoveRequest[] { null }, sources, transfers));
            Assert.Throws<ArgumentException>(() => _battle.AssessFirePhase(time, moves, new BattleFireSourceRequest[] { null }, transfers));
            Assert.Throws<ArgumentException>(() => _battle.AssessFirePhase(time, moves, sources, new BattleBrigadeTransferRequest[] { null }));
            AssertUnchanged(time, space);
        }

        [Test]
        public void WrongFactorOnStationaryShooterRejectsReadinessAndPhaseWithoutFault()
        {
            _first.Budget = _first.Participant.Bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 2);
            Start(openBudgets: false);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var energy = _first.Budget.RemainingEnergyUnits;
            var order = Order(_first);

            var local = BattleFireReadinessAssessor.Assess(space, time, _first.Local, _first.Mapping,
                new[] { order }, _first.Budget, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.That(local.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.BudgetMismatch));

            var result = Assess(Source(_first, order));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.PhasePowerRejected));
            Assert.That(result.FailedSourceId, Is.EqualTo(_first.Participant.Id));
            Assert.That(result.Orders, Is.Empty);
            AssertPhasePowerRejected(time, _first.Participant.Id);
            AssertPhasePowerRejected(time, _first.Participant.Id);
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(energy));
            Assert.That(_first.Budget.IsClosed, Is.False);
            AssertUnchanged(time, space);
        }

        [Test]
        public void IncompatibleBudgetOnIdleSecondBastionRejectsEveryPhaseEntryPoint()
        {
            _first.Budget = _first.Participant.Bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1);
            _second.Budget = _second.Participant.Bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 2);
            Start(openBudgets: false);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var firstEnergy = _first.Budget.RemainingEnergyUnits;
            var secondEnergy = _second.Budget.RemainingEnergyUnits;

            var result = Assess(Source(_first, Order(_first)));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.PhasePowerRejected));
            Assert.That(result.FailedSourceId, Is.EqualTo(_second.Participant.Id));
            Assert.That(result.Orders, Is.Empty);
            Assert.That(Assess().IsReady, Is.False);
            Assert.That(_battle.TryOpenPhaseGridEnergyBudget(time, _first.Participant.Id, out var refused), Is.False);
            Assert.That(refused, Is.Null);
            var spatial = _battle.TryResolveSpatialPhase(time, Array.Empty<BattleMoveRequest>(),
                Array.Empty<BattleParticipant>(), Array.Empty<Guid>());
            Assert.That(spatial.IsSuccess, Is.False);
            Assert.That(spatial.PreparedMovement.FailureReason, Is.EqualTo(BattleMovementFailureReason.PhasePowerBudgetIncompatible));
            Assert.That(spatial.PreparedMovement.FailedParticipantId, Is.EqualTo(_second.Participant.Id));
            Assert.That(spatial.RosterChange, Is.Null);
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(firstEnergy));
            Assert.That(_second.Budget.RemainingEnergyUnits, Is.EqualTo(secondEnergy));
            AssertUnchanged(time, space);
        }

        [Test]
        public void ClosedCurrentBudgetRejectsWithoutFaultOrRegeneration()
        {
            _first.Budget = _first.Participant.Bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1);
            _second.Budget = _second.Participant.Bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1);
            _second.Budget.Close();
            Start(openBudgets: false);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var result = Assess(Source(_first, Order(_first)));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.PhasePowerRejected));
            Assert.That(result.FailedSourceId, Is.EqualTo(_second.Participant.Id));
            AssertPhasePowerRejected(time, _second.Participant.Id);
            Assert.That(_second.Budget.IsClosed, Is.True);
            Assert.That(_first.Budget.IsClosed, Is.False);
            AssertUnchanged(time, space);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OwnedBudgetCannotBeOpenedOrClosedOutsideSession(bool preexistingBudget)
        {
            var bastion = _first.Participant.Bastion;
            if (preexistingBudget)
                _first.Budget = bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1);
            Start(openBudgets: false);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            if (!preexistingBudget)
                Assert.Throws<InvalidOperationException>(() => bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1));
            OpenBudgets();
            var energy = _first.Budget.RemainingEnergyUnits;
            Assert.That(bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1), Is.SameAs(_first.Budget));
            Assert.Throws<InvalidOperationException>(() => _first.Budget.Close());
            Assert.Throws<InvalidOperationException>(() => bastion.ResolveAccumulatorCharging(1, 1, 1));
            Assert.Throws<InvalidOperationException>(() => bastion.ResolveAccumulatorCharging(1, 2, 1));
            Assert.That(_first.Budget.IsClosed, Is.False);
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(energy));
            AssertUnchanged(time, space);
            Assert.That(ResolveFire(Source(_first, Order(_first))).IsSuccess, Is.True);
            Assert.That(_first.Budget.IsClosed, Is.True);
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.Throws<InvalidOperationException>(() => bastion.GetOrCreatePhaseGridEnergyBudget(1, 2, 1));
            OpenBudgets();
            Assert.That(ResolveFire().IsSuccess, Is.True);
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FutureAccumulatorTimelineIsDetectedBeforeAnyPhaseCommit(bool withFire)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: true);
            var bank = Install(_second.Participant.Bastion, 2,
                new EnergyAccumulatorFeatureDefinition("bank", 500, 100, 100));
            Assert.That(bank.TryGetEnergyAccumulator("bank", out var accumulator), Is.True);
            StartPlanning();
            if (withFire)
                ConfirmFire(Entry(_first));
            else
                ConfirmFire();
            OpenBudgets();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var journal = _battle.FireJournal;
            var sources = ConfirmedSources();
            long firstEnergy = _first.Budget.RemainingEnergyUnits;
            long secondEnergy = _second.Budget.RemainingEnergyUnits;

            // Inject a corrupt low-level charging timeline after budgets have
            // been opened. The aggregate's own phase marker is still valid.
            Assert.That(accumulator.TryChargeForPhase(1, 2, 10), Is.True);
            var previewError = Assert.Throws<InvalidOperationException>(() => Assess(sources));
            Assert.That(previewError.Message, Does.Contain("Cannot charge in an earlier Action Phase"));
            AssertUnchanged(time, space);

            var error = Assert.Throws<InvalidOperationException>(() => ResolveFire(sources));
            Assert.That(error.Message, Does.Contain("Cannot charge in an earlier Action Phase"));
            Assert.That(_battle.IsFaulted, Is.True);
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.Space, Is.SameAs(space));
            Assert.That(_battle.FireJournal, Is.SameAs(journal));
            Assert.That(_first.Local.Cycle.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(_second.Local.Cycle.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(_first.Local.LastPhaseResult, Is.Null);
            Assert.That(_second.Local.LastPhaseResult, Is.Null);
            Assert.That(_first.Local.ExecutionRegistry.Count, Is.Zero);
            Assert.That(_second.Local.ExecutionRegistry.Count, Is.Zero);
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(firstEnergy));
            Assert.That(_second.Budget.RemainingEnergyUnits, Is.EqualTo(secondEnergy));
            Assert.That(_first.Budget.IsClosed || _second.Budget.IsClosed, Is.False);
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(10));
            Assert.Throws<InvalidOperationException>(() => ResolveFireAt(time, Array.Empty<BattleMoveRequest>(), sources));
            Assert.That(_battle.FireJournal, Is.SameAs(journal));
        }

        [Test]
        public void BudgetOpenedBeforeBattleBindingRejectsSpendingAfterFault()
        {
            var bank = Install(_second.Participant.Bastion, 2,
                new EnergyAccumulatorFeatureDefinition("bank", 500, 100, 100));
            Assert.That(bank.TryGetEnergyAccumulator("bank", out var accumulator), Is.True);
            var retained = _first.Participant.Bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1);
            Assert.That(retained.TrySpendForDirectGrid(1), Is.True);
            Start(openBudgets: false);
            OpenBudgets();
            Assert.That(_first.Budget, Is.SameAs(retained));
            Assert.That(retained.TrySpendForCharging(1), Is.True);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var journal = _battle.FireJournal;
            Assert.That(accumulator.TryChargeForPhase(1, 2, 10), Is.True);
            Assert.Throws<InvalidOperationException>(() => ResolveFire());
            Assert.That(_battle.IsFaulted, Is.True);

            AssertFaultedBudgetRejectsWrites(retained);
            AssertFaultedBudgetRejectsWrites(_second.Budget);
            Assert.That(retained.DirectGridSpentEnergyUnits, Is.EqualTo(1));
            Assert.That(retained.ChargingSpentEnergyUnits, Is.EqualTo(1));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.Space, Is.SameAs(space));
            Assert.That(_battle.FireJournal, Is.SameAs(journal));
            Assert.Throws<InvalidOperationException>(() => ResolveFire());
            AssertFaultedBudgetRejectsWrites(retained);

            // Fault authority belongs to this battle, not to all budgets.
            var independent = new PhaseGridEnergyBudget(retained.PowerDistribution, 1, 1, 1);
            Assert.That(independent.TrySpendForDirectGrid(1), Is.True);
            Assert.That(independent.TrySpendForCharging(1), Is.True);
            independent.Close();
            Assert.That(independent.IsClosed, Is.True);
        }

        private static void AssertFaultedBudgetRejectsWrites(PhaseGridEnergyBudget budget)
        {
            var before = (budget.DirectGridSpentEnergyUnits, budget.ChargingSpentEnergyUnits,
                budget.ShieldChargingSpentEnergyUnits, budget.RemainingEnergyUnits);
            Assert.That(budget.IsClosed, Is.False);
            Assert.That(budget.RemainingEnergyUnits, Is.GreaterThan(0));
            for (int attempt = 0; attempt < 2; attempt++)
            {
                Assert.That(budget.TrySpendForDirectGrid(1), Is.False);
                Assert.That(budget.TrySpendForCharging(1), Is.False);
            }
            Assert.That((budget.DirectGridSpentEnergyUnits, budget.ChargingSpentEnergyUnits,
                budget.ShieldChargingSpentEnergyUnits, budget.RemainingEnergyUnits), Is.EqualTo(before));
            Assert.That(budget.IsClosed, Is.False);
        }

        [Test]
        public void CoordinatorOpensCanonicalBudgetAndReusesRemainingEnergy()
        {
            Start(openBudgets: false);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            Assert.That(_battle.TryOpenPhaseGridEnergyBudget(time, _first.Participant.Id, out _first.Budget), Is.True);
            Assert.That(_first.Budget.EnergyUnitsPerPowerUnitPerPhase, Is.EqualTo(BastionTurnSession.DefaultEnergyUnitsPerPowerUnitPerPhase));
            Assert.That(_first.Budget.TrySpendForDirectGrid(10), Is.True);
            var energy = _first.Budget.RemainingEnergyUnits;
            Assert.That(_battle.TryOpenPhaseGridEnergyBudget(time, _first.Participant.Id, out var reused), Is.True);
            Assert.That(reused, Is.SameAs(_first.Budget));
            Assert.That(reused.RemainingEnergyUnits, Is.EqualTo(energy));
            Assert.That(_battle.TryOpenPhaseGridEnergyBudget(time, _target.Id, out var absent), Is.False);
            Assert.That(absent, Is.Null);
            Assert.That(Assess(Source(_first, Order(_first))).IsReady, Is.True);
            AssertUnchanged(time, space);
            Assert.That(_battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(_first.Budget.IsClosed, Is.True);
            Assert.That(_battle.IsFaulted, Is.False);
            Assert.That(_battle.CurrentTime, Is.Not.SameAs(time));
            Assert.Throws<InvalidOperationException>(() => _battle.TryOpenPhaseGridEnergyBudget(time, _first.Participant.Id, out _));
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
        }

        [Test]
        public void OpeningBudgetRejectsForeignTokenBeforePowerChanges()
        {
            Start(openBudgets: false);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var other = new BattleSession(space);
            Assert.That(other.TryConfirmPlanning(other.CurrentTime).IsSuccess, Is.True);
            Assert.Throws<InvalidOperationException>(() => _battle.TryOpenPhaseGridEnergyBudget(other.CurrentTime, _first.Participant.Id, out _));
            AssertUnchanged(time, space);
            Assert.That(_battle.TryOpenPhaseGridEnergyBudget(time, _first.Participant.Id, out var budget), Is.True);
            Assert.That(budget.DirectGridSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void FirePhaseExecutesBothSourcesAndRecordsActualResources()
        {
            Start();
            var time = _battle.CurrentTime;
            var first = Order(_first);
            var second = Order(_second);
            var energy1 = _first.Budget.RemainingEnergyUnits;
            var energy2 = _second.Budget.RemainingEnergyUnits;
            var result = ResolveFire(Source(_second, second), Source(_first, first));
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireAssessment.IsReady, Is.True);
            CollectionAssert.AreEqual(new[] { first.OrderId, second.OrderId }, result.FireExecutions.Select(item => item.OrderId));
            var record = result.FireExecutions[0];
            Assert.That(record.SourceParticipantId, Is.EqualTo(_first.Participant.Id));
            Assert.That(record.Spatial.Order, Is.SameAs(first));
            Assert.That(record.Action.BrigadeId, Is.EqualTo(_first.Crew.Id));
            Assert.That(record.Action.TurnNumber, Is.EqualTo(1));
            Assert.That(record.Action.ActionPhase, Is.EqualTo(1));
            Assert.That(record.Action.ShotNumber, Is.EqualTo(1));
            Assert.That(record.Action.EnergySpent, Is.EqualTo(100));
            Assert.That(record.Action.RoundsSpent, Is.Zero);
            Assert.That(record.Action.ConsumedAmmoPackage, Is.Null);
            Assert.That(record.Action.Ammunition, Is.Null);
            Assert.That(record.Action.AmmunitionId, Is.Null);
            Assert.That(record.Action.CrewPerformanceRatio.HasValue, Is.True);
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(energy1 - 100));
            Assert.That(_second.Budget.RemainingEnergyUnits, Is.EqualTo(energy2 - 100));
            Assert.That(_first.Budget.IsClosed && _second.Budget.IsClosed, Is.True);
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_second.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_battle.CurrentTime, Is.Not.SameAs(time));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_first.Local.LastPhaseResult.ActionPhase, Is.EqualTo(1));
            Assert.That(_second.Local.LastPhaseResult.ActionPhase, Is.EqualTo(1));
        }

        [TestCase(128)]
        [TestCase(4096)]
        public void FireHistoryPublicationBaselineRetainsStablePrefixes(int initialCount)
        {
            Start();
            var resolved = ResolveFire(Source(_first, Order(_first)), Source(_second, Order(_second)));
            Assert.That(resolved.IsSuccess, Is.True);
            var records = resolved.FireExecutions.ToArray();
            Assert.That(records.Length, Is.EqualTo(2));

            // Isolate publication cost from damage, recovery and planning. Repeated
            // references are synthetic history data, not additional executed orders.
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;
            var publicationType = typeof(BattleTurnCoordinator).Assembly.GetType(
                "BastionMarch.Simulation.Combat.BattlePhasePublication", true);
            var prepare = publicationType.GetMethod("PrepareHistory", flags);
            var constructor = publicationType.GetConstructors(flags).Single();
            var deliveryConstructor = prepare.GetParameters()[0].ParameterType.GetConstructors(flags).Single();
            var delivery = deliveryConstructor.Invoke(deliveryConstructor.GetParameters()
                .Select(parameter => (object)Array.CreateInstance(parameter.ParameterType.GetElementType(), 0)).ToArray());
            IReadOnlyList<BattleDirectProjectileFlight> flights = Array.Empty<BattleDirectProjectileFlight>();
            IReadOnlyList<BattleFireExecutionRecord> initial = Array.AsReadOnly(Enumerable.Range(0, initialCount)
                .Select(index => records[index % records.Length]).ToArray());
            var publication = constructor.Invoke(new object[] { initial, flights, null });

            (IReadOnlyList<BattleDirectProjectileFlight> Flights, IReadOnlyList<BattleFireExecutionRecord> Journal)
                Prepare(object current, IReadOnlyList<BattleFireExecutionRecord> executions) =>
                ((IReadOnlyList<BattleDirectProjectileFlight>, IReadOnlyList<BattleFireExecutionRecord>))
                    prepare.Invoke(current, new object[] { delivery, executions });

            // Empty phases must retain the exact journal reference.
            Assert.That(Prepare(publication, Array.Empty<BattleFireExecutionRecord>()).Journal, Is.SameAs(initial));
            const int iterations = 128;
            var retained = new List<IReadOnlyList<BattleFireExecutionRecord>>(iterations + 1) { initial };
            var additions = records.Select(record => (IReadOnlyList<BattleFireExecutionRecord>)
                Array.AsReadOnly(new[] { record })).ToArray();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < iterations; i++)
            {
                var next = Prepare(publication, additions[i % additions.Length]);
                retained.Add(next.Journal);
                publication = constructor.Invoke(new object[] { next.Journal, next.Flights, null });
            }
            watch.Stop();
            double appendMs = watch.Elapsed.TotalMilliseconds;
            var last = retained[retained.Count - 1];
            int matching = 0;
            watch.Restart();
            for (int i = 0; i < iterations; i++)
                for (int j = 0; j < last.Count; j++)
                    if (ReferenceEquals(last[j], records[j % records.Length]))
                        matching++;
            watch.Stop();
            double readMs = watch.Elapsed.TotalMilliseconds;
            Assert.That(matching, Is.EqualTo(iterations * last.Count));
            for (int i = 0; i < retained.Count; i++)
            {
                var prefix = retained[i];
                Assert.That(prefix.Count, Is.EqualTo(initialCount + i));
                Assert.That(prefix[0], Is.SameAs(records[0]));
                Assert.That(prefix[prefix.Count - 1], Is.SameAs(records[(prefix.Count - 1) % records.Length]));
            }
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(2));
            TestContext.WriteLine($"R22.10.7 initial={initialCount} appends={iterations} retained={retained.Count} " +
                $"appendMs={appendMs:F3} indexedReadMs={readMs:F3} reads={iterations * last.Count}");
        }

        [Test]
        public void FirePhaseSpendsAmmunitionAndEnergyExactlyOnce()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: true);
            Start();
            var result = ResolveFire(Source(_first, Order(_first)));
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Single().Action.RoundsSpent, Is.EqualTo(100));
            Assert.That(result.FireExecutions.Single().Action.EnergySpent, Is.EqualTo(100));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(1900));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
        }

        [TestCase(WeaponAimModes.Point, BattleAimKind.ParticipantLocalPoint, true)]
        [TestCase(WeaponAimModes.Point, BattleAimKind.WorldPoint, true)]
        [TestCase(WeaponAimModes.Point, BattleAimKind.WorldArea, false)]
        [TestCase(WeaponAimModes.Area, BattleAimKind.ParticipantLocalPoint, false)]
        [TestCase(WeaponAimModes.Area, BattleAimKind.WorldPoint, false)]
        [TestCase(WeaponAimModes.Area, BattleAimKind.WorldArea, true)]
        [TestCase(WeaponAimModes.PointAndArea, BattleAimKind.WorldArea, true)]
        public void AimModesAreEnforcedInPlanningAndSpatialAssessment(WeaponAimModes modes, BattleAimKind kind, bool allowed)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, aimModes: modes);
            BattleAimTarget aim = kind == BattleAimKind.WorldArea
                ? BattleAimTarget.AtWorldArea(new BattleBounds(new BattlePosition(500m, 5m), new BattlePosition(510m, 10m)))
                : kind == BattleAimKind.WorldPoint
                    ? BattleAimTarget.AtWorldPoint(new BattlePosition(500m, 5m))
                    : BattleAimTarget.AtParticipant(_target.Id, new BattlePosition(5m, 5m));
            StartPlanning();
            var order = Order(_first, aim: aim);
            if (!allowed)
            {
                RejectPlan(BattleFirePlanningFailureReason.UnsupportedAimKind, Entry(_first, order));
                Assert.That(_battle.TryConfirmPlanning(_battle.CurrentTime, out _), Is.True);
                var rejected = BattleFireOrderAssessor.Assess(_battle.Space, _battle.CurrentTime, order, _first.Mapping);
                Assert.That(rejected.FailureReason, Is.EqualTo(BattleFireOrderFailureReason.UnsupportedAimKind));
                Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
                Assert.That(_battle.FireJournal, Is.Empty);
                return;
            }
            ConfirmFire(Entry(_first, order));
            OpenBudgets();
            var result = ResolveFire(ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Count, Is.EqualTo(1));
        }

        [TestCase(0)]
        [TestCase(4)]
        [TestCase(5)]
        public void InvalidAimModesAreRejected(int value)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponMountFeatureDefinition("main", "test.weapon",
                WeaponDeliveryMode.InstantBeam, 0, 0, 0, 0, 0, 100, aimModes: (WeaponAimModes)value));
        }

        [TestCase(false, 100, 100, true)]
        [TestCase(false, 100, 101, false)]
        [TestCase(false, -100, 0, false)]
        [TestCase(true, -100, 100, true)]
        [TestCase(true, 100, 0, false)]
        [TestCase(false, 0, 0, false)]
        public void AimSectorUsesHullFacingAndIncludesBoundary(bool left, int dx, int dy, bool allowed)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, left ? BattleFacing.Left : BattleFacing.Right,
                aimSector: new WeaponAimSector(0m, 45m));
            var launch = _first.Participant.ToBattlePosition(new BattlePosition(15m, 5m));
            var aim = BattleAimTarget.AtWorldPoint(new BattlePosition(launch.X + dx, launch.Y + dy));
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: aim)), Entry(_second));
            OpenBudgets();
            var result = ResolveFire(ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Count, Is.EqualTo(allowed ? 2 : 1));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(allowed ? 1 : 0));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(allowed ? 100 : 0));
            Assert.That(_second.Mount.RecordedShotCount, Is.EqualTo(1));
            if (!allowed)
                Assert.That(result.FireAssessment.FailedOrders.Single().SpatialFailure.FailureReason,
                    Is.EqualTo(BattleFireOrderFailureReason.TargetOutsideAimSector));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AreaAimSectorUsesSameNearestPointAsRange(bool allowed)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 100m),
                aimSector: new WeaponAimSector(0m, 45m));
            var launch = _first.Participant.ToBattlePosition(new BattlePosition(15m, 5m));
            var min = new BattlePosition(launch.X + 60m, launch.Y + (allowed ? 60m : 61m));
            var aim = BattleAimTarget.AtWorldArea(new BattleBounds(min, new BattlePosition(min.X + 20m, min.Y + 20m)));
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: aim)));
            OpenBudgets();
            var result = ResolveFire(ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Count, Is.EqualTo(allowed ? 1 : 0));
            if (!allowed)
                Assert.That(result.FireAssessment.FailedOrders.Single().SpatialFailure.FailureReason,
                    Is.EqualTo(BattleFireOrderFailureReason.TargetOutsideAimSector));
        }

        [TestCase(false, 99, false)]
        [TestCase(false, 100, true)]
        [TestCase(true, 99, false)]
        [TestCase(true, 100, true)]
        public void ConfiguredRangeIncludesBoundaryForPointAndArea(bool area, int range, bool inRange)
        {
            var profile = new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, range);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, deliveryProfile: profile);
            var launch = _first.Participant.ToBattlePosition(new BattlePosition(15m, 5m));
            var point = new BattlePosition(launch.X + 60m, launch.Y + 80m);
            var target = area
                ? BattleAimTarget.AtWorldArea(new BattleBounds(point, new BattlePosition(point.X + 10m, point.Y + 10m)))
                : BattleAimTarget.AtWorldPoint(point);
            StartPlanning();
            var entry = Entry(_first, Order(_first, aim: target));
            ConfirmFire(entry);
            OpenBudgets();
            var result = ResolveFire(ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Count, Is.EqualTo(inRange ? 1 : 0));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(inRange ? 100 : 0));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(inRange ? 1 : 0));
            if (!inRange)
                Assert.That(result.FireAssessment.FailedOrders.Single().SpatialFailure.FailureReason,
                    Is.EqualTo(BattleFireOrderFailureReason.TargetOutOfRange));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(1000, 100, false)]
        [TestCase(100, 1000, true)]
        public void RangeUsesActualAmmunitionRatherThanMountDefault(int mountRange, int ammoRange, bool inRange)
        {
            var baseline = new WeaponDeliveryProfile(WeaponDeliveryMode.BallisticProjectile, mountRange, 250m);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: true,
                deliveryProfile: baseline);
            StartPlanning();
            ConfirmFire(Entry(_first), Entry(_second));
            var profile = new WeaponDeliveryProfile(WeaponDeliveryMode.BallisticProjectile, ammoRange, 250m);
            ReplaceTestAmmunition(_first.Mount.Magazine, profile, "range");
            OpenBudgets();
            var result = ResolveFire(ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Count, Is.EqualTo(inRange ? 2 : 1));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(inRange ? 1900 : 2000));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(inRange ? 100 : 0));
            if (inRange)
                Assert.That(result.FireExecutions.Single(item => item.SourceParticipantId == _first.Participant.Id)
                    .Action.DeliveryProfile, Is.SameAs(profile));
            else
                Assert.That(result.FireAssessment.FailedOrders.Single().SpatialFailure.FailureReason,
                    Is.EqualTo(BattleFireOrderFailureReason.TargetOutOfRange));
            Assert.That(_second.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase("clear", BattleFireOrderFailureReason.None)]
        [TestCase("removed", BattleFireOrderFailureReason.WeaponExteriorConnectionUnavailable)]
        [TestCase("blocked", BattleFireOrderFailureReason.WeaponPathObstructed)]
        [TestCase("missing-anchor", BattleFireOrderFailureReason.WeaponLaunchAnchorUnavailable)]
        [TestCase("unsupported", BattleFireOrderFailureReason.WeaponPathUnsupported)]
        [TestCase("port-clear", BattleFireOrderFailureReason.None)]
        [TestCase("port-cover-open", BattleFireOrderFailureReason.None)]
        [TestCase("port-cover-closed", BattleFireOrderFailureReason.WeaponPathObstructed)]
        [TestCase("port-blocked", BattleFireOrderFailureReason.WeaponPathObstructed)]
        [TestCase("port-removed", BattleFireOrderFailureReason.WeaponExteriorConnectionUnavailable)]
        public void ConfiguredExteriorFireUsesAnchorAndIsolatesFailures(string scenario,
            BattleFireOrderFailureReason expected)
        {
            var profile = new WeaponDeliveryProfile(scenario == "unsupported"
                ? WeaponDeliveryMode.BallisticProjectile : WeaponDeliveryMode.DirectProjectile, 1000m, 250m);
            bool port = scenario.StartsWith("port-", StringComparison.Ordinal);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: true,
                deliveryProfile: profile, exteriorWeapon: true, configureAnchor: scenario != "missing-anchor",
                portWeapon: port);
            if (scenario == "port-cover-open" || scenario == "port-cover-closed")
            {
                var bastion = _first.Participant.Bastion;
                Assert.That(bastion.TryConfigureExteriorOpeningProtection(bastion.ExteriorOpenings.Single().Id,
                    new ArmorLayerDefinition("test.cover", 100L, 50L, 50L, 1),
                    initiallyOpen: scenario == "port-cover-open"), Is.True);
            }
            StartPlanning();
            var targetPoint = port
                ? (scenario == "port-blocked" ? new BattlePosition(500m, 5m) : new BattlePosition(95m, 40m))
                : (scenario == "blocked" ? new BattlePosition(95m, 5m) : new BattlePosition(500m, 15m));
            var aim = BattleAimTarget.AtWorldPoint(targetPoint);
            var original = Order(_first, aim: aim);
            // The supplied point is outside the module and must not override its configured anchor.
            var order = new BattleFireOrder(original.SourceParticipantId, original.Resources, original.Target,
                1, 1, default);
            ConfirmFire(Entry(_first, order), Entry(_second));
            if (scenario == "removed")
            {
                var bastion = _first.Participant.Bastion;
                Assert.That(bastion.TryRemoveExteriorAttachment(bastion.ExteriorAttachments.Single().Id, out _), Is.True);
            }
            if (scenario == "port-removed")
            {
                var bastion = _first.Participant.Bastion;
                Assert.That(bastion.TryRemoveExteriorOpening(bastion.ExteriorOpenings.Single().Id, out _), Is.True);
            }
            OpenBudgets();
            var result = ResolveFire(ConfirmedSources());
            bool clear = expected == BattleFireOrderFailureReason.None;
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Count, Is.EqualTo(clear ? 2 : 1));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(clear ? 1900 : 2000));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(clear ? 100 : 0));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(clear ? 1 : 0));
            if (clear)
                Assert.That(result.FireExecutions.Single(item => item.SourceParticipantId == _first.Participant.Id)
                    .Spatial.LaunchPosition, Is.EqualTo(new BattlePosition(95m, port ? 5m : 15m)));
            else
                Assert.That(result.FireAssessment.FailedOrders.Single().SpatialFailure.FailureReason, Is.EqualTo(expected));
            Assert.That(_second.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(WeaponDeliveryMode.DirectProjectile)]
        [TestCase(WeaponDeliveryMode.InstantBeam)]
        public void ActualSourceObstructionsAreCollectedOutsideContactEnvelope(WeaponDeliveryMode mode)
        {
            var profile = new WeaponDeliveryProfile(mode, 100m,
                mode == WeaponDeliveryMode.InstantBeam ? (decimal?)null : 100m);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: profile, accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var bastion = _first.Participant.Bastion;
            var turret = bastion.ExteriorAttachments.Single();
            var empty = Array.Empty<BastionAttachmentLocalBounds>();
            var obstruction = new BastionExteriorAttachment(Guid.NewGuid(), turret.MountingFaces, empty,
                new[] { new BastionAttachmentLocalBounds(5m, 1.4m, 6m, 1.6m) }, empty);
            Assert.That(bastion.TryInstallExteriorAttachment(obstruction), Is.True);
            StartPlanning();
            // Nominal point is before the blocker; actual delivery extends farther.
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(125m, 15m)))));
            OpenBudgets();
            var result = ResolveFire(ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            var envelope = result.EnvelopeContacts.Single();
            Assert.That(envelope.Contacts.Any(item => item.IsSource), Is.False);
            var source = envelope.SourceContacts;
            Assert.That(source.Status, Is.EqualTo(BattleSourceContactStatus.Assessed));
            Assert.That(source.Segment, Is.SameAs(envelope.Segment));
            Assert.That(source.Segment.Launch.Spatial.LaunchConnection.Attachment, Is.SameAs(turret));
            Assert.That(source.Contacts, Is.Empty);
            Assert.That(source.FireObstructions.Single().AttachmentId, Is.EqualTo(obstruction.Id));
            Assert.That(source.LaunchOpeningContacts, Is.Empty);
            Assert.That(source.Segment.IsLaunchSegment, Is.True);
            Assert.That(source.LaunchPolicyStatus, Is.EqualTo(BattleSourceLaunchPolicyStatus.InitialSegmentClassified));
            Assert.That(source.PermittedLaunchFireObstructions, Is.Empty);
            var order = result.DeliveryContactOrders.Single();
            var path = order.Geometry;
            Assert.That(path.Segment, Is.SameAs(envelope.Segment));
            Assert.That(path.SourceContacts, Is.SameAs(source));
            Assert.That(path.IsComplete, Is.True);
            Assert.That(path.IsSourcePolicyComplete, Is.True);
            Assert.That(path.UnpermittedSourceFireObstructions.Single().AttachmentId, Is.EqualTo(obstruction.Id));
            Assert.That(path.Contacts.Any(item => item.ProtectionContact?.BastionContact?.AttachmentContact?.AttachmentId == obstruction.Id), Is.False);
            Assert.That(order.Status, Is.EqualTo(BattleDeliveryContactOrderStatus.SourceFireObstruction));
            var blocker = path.UnpermittedSourceFireObstructions.Single();
            Assert.That(order.BlockingSourceFireObstructions.Single(), Is.SameAs(blocker));
            Assert.That(order.OrderedPrefix.All(item => item.EntryFraction < blocker.EntryFraction), Is.True);

            // An ordinary candidate at the same entry cannot jump ahead of
            // a source-only obstruction, even with no structural hit there.
            var bounds = blocker.Bounds;
            var coincident = new BattleParticipant(Guid.NewGuid(), _first.Participant.SideId, "Coincident unit",
                new BattlePosition((bounds.Min.X + bounds.Max.X) / 2m, bounds.Min.Y),
                new BattleGeometry(bounds.Max.X - bounds.Min.X, bounds.Max.Y - bounds.Min.Y, BattleFacing.Right));
            var tied = BattleDeliveryPathQuery.Assess(new BattleSpace(new[] { _first.Participant, coincident }), source.Segment);
            Assert.That(tied.Contacts.Single(item => item.ParticipantId == coincident.Id).EntryFraction,
                Is.EqualTo(tied.UnpermittedSourceFireObstructions.Single().EntryFraction));
            var tiedOrder = BattleDeliveryContactOrderQuery.Assess(tied);
            Assert.That(tiedOrder.Status, Is.EqualTo(BattleDeliveryContactOrderStatus.SourceFireObstruction));
            Assert.That(tiedOrder.OrderedPrefix.Any(item => item.ParticipantId == coincident.Id), Is.False);
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_battle.IsFaulted, Is.False);
            Assert.That(bastion.TryRemoveExteriorAttachment(obstruction.Id, out _), Is.True);
            Assert.That(source.FireObstructions.Count, Is.EqualTo(1));
            Assert.That(BattleSourceContactQuery.Assess(result.PreparedMovement.Space, source.Segment).FireObstructions, Is.Empty);
        }

        [TestCase(true, true)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        public void SourceObstructionReconcilesOnlyExactOrdinaryRegion(bool exact, bool sameAttachment)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 100m),
                impactProfile: new WeaponImpactProfile(2, 0, 0), accuracyProfile: new WeaponAccuracyProfile(0m),
                exteriorWeapon: true);
            var bastion = _first.Participant.Bastion;
            var faces = bastion.ExteriorAttachments.Single().MountingFaces;
            var empty = Array.Empty<BastionAttachmentLocalBounds>();
            var obstructionBounds = new[] { new BastionAttachmentLocalBounds(5m, 1.4m, 6m, 1.6m) };
            // Non-identical rectangle has the same entry/exit fractions on this path.
            var contactBounds = new[]
            {
                new BastionAttachmentLocalBounds(5m, 3m, 6m, 4m), // different list index, not intersected
                exact ? obstructionBounds[0] : new BastionAttachmentLocalBounds(5m, 1.3m, 6m, 1.7m)
            };
            var obstruction = new BastionExteriorAttachment(Guid.NewGuid(), faces,
                sameAttachment ? contactBounds : empty, obstructionBounds, empty);
            Assert.That(bastion.TryInstallExteriorAttachment(obstruction), Is.True);
            var contactId = obstruction.Id;
            if (!sameAttachment)
            {
                var separate = new BastionExteriorAttachment(Guid.NewGuid(), faces, contactBounds, empty, empty);
                Assert.That(bastion.TryInstallExteriorAttachment(separate), Is.True);
                contactId = separate.Id;
            }
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(125m, 15m)))));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var order = phase.DeliveryContactOrders.Single();
            var raw = order.Geometry.UnpermittedSourceFireObstructions.Single();
            var candidate = order.Geometry.Contacts.Single(item =>
                item.ProtectionContact?.BastionContact?.AttachmentContact?.AttachmentId == contactId);
            Assert.That(candidate.EntryFraction, Is.EqualTo(raw.EntryFraction));
            Assert.That(candidate.ExitFraction, Is.EqualTo(raw.ExitFraction));
            Assert.That(candidate.ProtectionContact.BastionContact.AttachmentContact.RegionIndex,
                Is.Not.EqualTo(raw.RegionIndex));
            var path = phase.DeliveryImpactResolutions.Single().DirectedPath;
            if (exact && sameAttachment)
            {
                Assert.That(order.Status, Is.EqualTo(BattleDeliveryContactOrderStatus.Ordered));
                Assert.That(order.ReconciledSourceFireObstructions.Single(), Is.SameAs(raw));
                Assert.That(order.BlockingSourceFireObstructions, Is.Empty);
                Assert.That(order.OrderedPrefix.Single(), Is.SameAs(candidate));
                Assert.That(path.Status, Is.EqualTo(BattleDirectedPathStatus.UnresolvedContact));
                Assert.That(path.BlockReason, Is.EqualTo(BattleDirectedContactBlockReason.ExteriorAttachmentUnsupported));
                Assert.That(path.BlockedContact, Is.SameAs(candidate));

                // Reconciliation does not resolve a tie with an independent unit.
                var bounds = raw.Bounds;
                var coincident = new BattleParticipant(Guid.NewGuid(), _first.Participant.SideId, "Coincident unit",
                    new BattlePosition((bounds.Min.X + bounds.Max.X) / 2m, bounds.Min.Y),
                    new BattleGeometry(bounds.Max.X - bounds.Min.X, bounds.Max.Y - bounds.Min.Y, BattleFacing.Right));
                var tiedOrder = BattleDeliveryContactOrderQuery.Assess(BattleDeliveryPathQuery.Assess(
                    new BattleSpace(new[] { _first.Participant, coincident }), order.Geometry.Segment));
                Assert.That(tiedOrder.Status, Is.EqualTo(BattleDeliveryContactOrderStatus.AmbiguousOrder));
                Assert.That(tiedOrder.BlockedGroup.Contacts.Count, Is.EqualTo(2));
                Assert.That(tiedOrder.OrderedPrefix, Is.Empty);
            }
            else
            {
                Assert.That(order.Status, Is.EqualTo(BattleDeliveryContactOrderStatus.SourceFireObstruction));
                Assert.That(order.ReconciledSourceFireObstructions, Is.Empty);
                Assert.That(order.BlockingSourceFireObstructions.Single(), Is.SameAs(raw));
                Assert.That(order.OrderedPrefix, Is.Empty);
                Assert.That(path.Status, Is.EqualTo(BattleDirectedPathStatus.SourceFireObstruction));
            }
            Assert.That(path.Entries, Is.Empty);
            Assert.That(path.RemainingAfterResolvedPrefix, Is.EqualTo(2L));
            Assert.That(path.ResidualUnits, Is.Null);
            Assert.That(phase.DeliveryImpactResolutions.Single().ResolvedEnd, Is.Null);
            Assert.That(phase.DirectFlightSteps.Single().After.IsTerminatedByImpact, Is.True);
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(2L)]
        [TestCase(20L)]
        public void SourceOnlyObstructionDoesNotDiscardEarlierArmorImpact(long incoming)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 193m, 192m),
                impactProfile: new WeaponImpactProfile(incoming, 0, 0), accuracyProfile: new WeaponAccuracyProfile(0m),
                exteriorWeapon: true);
            var source = _first.Participant.Bastion;
            var empty = Array.Empty<BastionAttachmentLocalBounds>();
            // The nominal aim ends at x=284. A 192-unit step from (95,15)
            // reaches x~286.73, crossing the fire-only rectangle at x=285
            // after the defender's first hull boundary at x=280.
            var blocker = new BastionExteriorAttachment(Guid.NewGuid(), source.ExteriorAttachments.Single().MountingFaces,
                empty, new[] { new BastionAttachmentLocalBounds(20.5m, 0m, 20.6m, 1m) }, empty);
            Assert.That(source.TryInstallExteriorAttachment(blocker), Is.True);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.obstruction.prefix", 100L, 5L, 5L, 1)), Is.True);
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(284m, 5m)))));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var order = phase.DeliveryContactOrders.Single();
            Assert.That(order.Status, Is.EqualTo(BattleDeliveryContactOrderStatus.SourceFireObstruction));
            Assert.That(order.BlockingSourceFireObstructions.Single().AttachmentId, Is.EqualTo(blocker.Id));
            var impact = phase.DeliveryImpactResolutions.Single();
            var path = impact.DirectedPath;
            var entry = path.Entries.Single();
            Assert.That(entry.Contact, Is.SameAs(order.OrderedPrefix.Single()));
            Assert.That(entry.Armor.ParticipantId, Is.EqualTo(_second.Participant.Id));
            Assert.That(entry.IncomingUnits, Is.EqualTo(incoming));
            Assert.That(defender.TryGetBaseArmor(entry.Armor.ExteriorFace.Value, out var damaged), Is.True);
            Assert.That(damaged.CurrentIntegrity, Is.EqualTo(100L - Math.Min(incoming, 5L)));
            Assert.That(path.RemainingAfterResolvedPrefix, Is.EqualTo(Math.Max(0L, incoming - 5L)));
            Assert.That(path.Status, Is.EqualTo(incoming <= 5L ? BattleDirectedPathStatus.Stopped :
                BattleDirectedPathStatus.SourceFireObstruction));
            if (incoming <= 5L)
                Assert.That(impact.ResolvedEnd.Value.X, Is.EqualTo(280m));
            else
            {
                Assert.That(impact.ResolvedEnd, Is.Null);
                Assert.That(path.ResidualUnits, Is.Null);
            }
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            Assert.That(ResolveFire().DirectFlightSteps, Is.Empty);
            Assert.That(defender.TryGetBaseArmor(entry.Armor.ExteriorFace.Value, out var unchanged), Is.True);
            Assert.That(unchanged.CurrentIntegrity, Is.EqualTo(damaged.CurrentIntegrity));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void SpreadCanContactOwnHullAfterSuccessfulNominalPortPreflight()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 100m),
                accuracyProfile: new WeaponAccuracyProfile(10m), exteriorWeapon: true, portWeapon: true);
            var bastion = _first.Participant.Bastion;
            var old = bastion.ExteriorOpenings.Single();
            Assert.That(bastion.TryRemoveExteriorOpening(old.Id, out _), Is.True);
            var narrow = new BastionExteriorOpening(Guid.NewGuid(), old.Face, old.Type,
                0.499999m, 0.500001m, old.SocketBinding);
            Assert.That(bastion.TryInstallExteriorOpening(narrow), Is.True);
            StartPlanning(randomSeed: 42UL);
            var order = Order(_first, id: new Guid("00112233-4455-6677-8899-aabbccddeeff"),
                aim: BattleAimTarget.AtWorldPoint(new BattlePosition(95m, 40m)));
            ConfirmFire(Entry(_first, order));
            OpenBudgets();
            var result = ResolveFire(ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            var launch = result.FireExecutions.Single();
            Assert.That(launch.Spatial.LaunchConnection.Opening, Is.SameAs(narrow));
            Assert.That(launch.AimDirection.NominalDegrees, Is.EqualTo(90d));
            Assert.That(Math.Abs(launch.AimDirection.SignedDeviationDegrees), Is.GreaterThan(0.001d));
            var source = result.EnvelopeContacts.Single().SourceContacts;
            Assert.That(source.Status, Is.EqualTo(BattleSourceContactStatus.Assessed));
            Assert.That(source.Segment, Is.SameAs(result.InstantBeamSteps.Single().Segment));
            Assert.That(source.Contacts.Any(item => item.BoundaryContact != null), Is.True);
            Assert.That(source.LaunchOpeningContacts, Is.Empty);
            Assert.That(source.PermittedLaunchContacts, Is.Empty);
            Assert.That(source.PendingPortExitAtEnd, Is.Null);
            var path = BattleDeliveryPathQuery.Assess(result.PreparedMovement.Space, source.Segment);
            Assert.That(path.IsSourcePolicyComplete, Is.True);
            Assert.That(path.IsComplete, Is.True);
            Assert.That(path.Contacts.Any(item => item.ParticipantId == _first.Participant.Id), Is.True);
            Assert.That(path.Contacts.Where(item => item.ParticipantId == _first.Participant.Id)
                .All(item => item.LaunchDisposition == BattleDeliveryLaunchDisposition.Ordinary), Is.True);
            var contactOrder = BattleDeliveryContactOrderQuery.Assess(path);
            Assert.That(contactOrder.OrderedPrefix.Any(item => item.ParticipantId == _first.Participant.Id), Is.True);
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void LaterSegmentRetainsOriginalPortIdentityWithoutExemptingReplacement()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 3m),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true, portWeapon: true);
            var bastion = _first.Participant.Bastion;
            var port = bastion.ExteriorOpenings.Single();
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(95m, 40m)))));
            OpenBudgets();
            var first = ResolveFire(ConfirmedSources());
            Assert.That(first.IsSuccess, Is.True);
            var firstContacts = first.EnvelopeContacts.Single().SourceContacts;
            Assert.That(firstContacts.Status, Is.EqualTo(BattleSourceContactStatus.Assessed));
            Assert.That(firstContacts.Contacts, Is.Empty);
            Assert.That(firstContacts.PortExitHistoryAfter.State, Is.EqualTo(BattleSourcePortExitState.AwaitingExit));
            Assert.That(firstContacts.Segment.Launch.Spatial.LaunchConnection.Opening, Is.SameAs(port));
            Assert.That(bastion.TryRemoveExteriorOpening(port.Id, out _), Is.True);
            // A replacement may reuse an Id, but it is not the frozen launch object.
            var replacement = new BastionExteriorOpening(port.Id, port.Face, port.Type,
                port.StartOffset, port.EndOffset, port.SocketBinding);
            Assert.That(bastion.TryInstallExteriorOpening(replacement), Is.True);
            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            var second = _battle.LastEnvelopeContacts.Single().SourceContacts;
            Assert.That(second.Status, Is.EqualTo(BattleSourceContactStatus.Assessed));
            Assert.That(second.Segment.Start, Is.EqualTo(new BattlePosition(95m, 8m)));
            Assert.That(second.Segment.End, Is.EqualTo(new BattlePosition(95m, 11m)));
            Assert.That(second.Segment.Launch, Is.SameAs(firstContacts.Segment.Launch));
            Assert.That(second.Contacts.Single().BoundaryContact.ExteriorOpenings.Single().Opening, Is.SameAs(replacement));
            Assert.That(second.LaunchOpeningContacts, Is.Empty);
            Assert.That(firstContacts.Segment.IsLaunchSegment, Is.True);
            Assert.That(second.Segment.IsLaunchSegment, Is.False);
            Assert.That(second.LaunchPolicyStatus, Is.EqualTo(BattleSourceLaunchPolicyStatus.LaunchContextChanged));
            Assert.That(second.PermittedLaunchContacts, Is.Empty);
            var replacementPath = BattleDeliveryPathQuery.Assess(_battle.Space, second.Segment);
            Assert.That(replacementPath.IsComplete, Is.True);
            Assert.That(replacementPath.IsSourcePolicyComplete, Is.True);
            var replacementHit = replacementPath.Contacts.Single(item => item.ParticipantId == _first.Participant.Id);
            Assert.That(replacementHit.LaunchDisposition, Is.EqualTo(BattleDeliveryLaunchDisposition.Ordinary));
            Assert.That(replacementHit.ProtectionContact.BastionContact.BoundaryContact.ExteriorOpenings.Single().Opening,
                Is.SameAs(replacement));
            var order = BattleDeliveryContactOrderQuery.Assess(replacementPath);
            Assert.That(order.OrderedPrefix.Contains(replacementHit), Is.True);
            Assert.That(second.PortExitHistoryAfter.State, Is.EqualTo(BattleSourcePortExitState.Invalidated));
            Assert.That(_battle.ActiveDirectFlights.Single().PortExitHistory, Is.SameAs(second.PortExitHistoryAfter));
            Assert.That(firstContacts.Contacts, Is.Empty);
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        [Test]
        public void IntendedPortContactIsReportedWithoutRemovingItsStructuralBoundary()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 100m),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true, portWeapon: true);
            var port = _first.Participant.Bastion.ExteriorOpenings.Single();
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(95m, 40m)))));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var source = phase.EnvelopeContacts.Single().SourceContacts;
            Assert.That(source.Status, Is.EqualTo(BattleSourceContactStatus.Assessed));
            Assert.That(source.Contacts.Single().BoundaryContact.ExteriorFace.Value, Is.EqualTo(port.Face));
            Assert.That(source.LaunchOpeningContacts.Single().Opening, Is.SameAs(port));
            Assert.That(source.LaunchOpeningContacts.Single().Contact.Kind, Is.EqualTo(BattleBoundaryContactKind.Crossing));
            Assert.That(source.LaunchPolicyStatus, Is.EqualTo(BattleSourceLaunchPolicyStatus.InitialSegmentClassified));
            Assert.That(source.PermittedLaunchContacts.Single(), Is.SameAs(source.Contacts.Single()));
            Assert.That(source.PendingPortExitAtEnd, Is.Null);
            var path = BattleDeliveryPathQuery.Assess(phase.PreparedMovement.Space, source.Segment);
            Assert.That(path.IsSourcePolicyComplete, Is.True);
            var exit = path.Contacts.Single(item => item.LaunchDisposition == BattleDeliveryLaunchDisposition.PermittedLaunchExit);
            Assert.That(exit.ProtectionContact.BastionContact, Is.SameAs(path.SourceContacts.PermittedLaunchContacts.Single()));
            Assert.That(exit.ParticipantId, Is.EqualTo(_first.Participant.Id));
            var order = BattleDeliveryContactOrderQuery.Assess(path);
            Assert.That(order.IsComplete, Is.True);
            Assert.That(order.OrderedPrefix.Contains(exit), Is.False);
            Assert.That(order.Geometry.Contacts.Contains(exit), Is.True);

            // Permission removes only the source boundary, not a different
            // participant touching the same point along the trajectory.
            var point = exit.ProtectionContact.BastionContact.BoundaryContact.Contact.EntryPoint;
            var small = new BattleParticipant(Guid.NewGuid(), _first.Participant.SideId, "Small unit", point,
                new BattleGeometry(2m, 2m, BattleFacing.Right));
            var mixed = BattleDeliveryPathQuery.Assess(new BattleSpace(new[] { _first.Participant, small }), source.Segment);
            Assert.That(mixed.ContactGroups.Single().Contacts.Count, Is.EqualTo(2));
            var mixedOrder = BattleDeliveryContactOrderQuery.Assess(mixed);
            Assert.That(mixedOrder.IsComplete, Is.True);
            Assert.That(mixedOrder.OrderedPrefix.Single().ParticipantId, Is.EqualTo(small.Id));
            Assert.Throws<NotSupportedException>(() => ((IList<BattleBastionContact>)source.Contacts).Clear());
            var absent = BattleSourceContactQuery.Assess(new BattleSpace(new[] { _target }), source.Segment);
            Assert.That(absent.Status, Is.EqualTo(BattleSourceContactStatus.SourceUnavailable));
            Assert.That(absent.Contacts, Is.Empty);
        }

        [Test]
        public void ClosingPortBeforeFlightExitInvalidatesPermissionWithoutRemovingRawContact()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 3m),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true, portWeapon: true);
            var bastion = _first.Participant.Bastion;
            var port = bastion.ExteriorOpenings.Single();
            Assert.That(bastion.TryConfigureExteriorOpeningProtection(port.Id,
                new ArmorLayerDefinition("test.cover", 100L, 50L, 50L, 1), true), Is.True);
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(95m, 40m)))));
            OpenBudgets();
            var first = ResolveFire(ConfirmedSources());
            Assert.That(first.IsSuccess, Is.True);
            var initial = first.EnvelopeContacts.Single().SourceContacts;
            Assert.That(initial.PortExitHistoryAfter.State, Is.EqualTo(BattleSourcePortExitState.AwaitingExit));
            Assert.That(bastion.TrySetExteriorOpeningCoverOpen(port.Id, false), Is.True);

            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            var next = _battle.LastEnvelopeContacts.Single().SourceContacts;
            Assert.That(next.LaunchOpeningContacts.Single().Opening, Is.SameAs(port));
            Assert.That(next.PermittedLaunchContacts, Is.Empty);
            Assert.That(next.PortExitHistoryAfter.State, Is.EqualTo(BattleSourcePortExitState.Invalidated));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            // Reopening cannot resurrect a consumed or invalidated opportunity.
            Assert.That(bastion.TrySetExteriorOpeningCoverOpen(port.Id, true), Is.True);
            Assert.That(_battle.ActiveDirectFlights.Single().PortExitHistory.State,
                Is.EqualTo(BattleSourcePortExitState.Invalidated));
        }

        [Test]
        public void PortAtPhaseEndpointIsPendingRatherThanPermittedCrossing()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 5m),
                impactProfile: new WeaponImpactProfile(12, 24, 0),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true, portWeapon: true);
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(95m, 40m)))));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var source = phase.EnvelopeContacts.Single().SourceContacts;
            Assert.That(source.Segment.End, Is.EqualTo(new BattlePosition(95m, 10m)));
            Assert.That(source.LaunchPolicyStatus, Is.EqualTo(BattleSourceLaunchPolicyStatus.InitialSegmentClassified));
            Assert.That(source.LaunchOpeningContacts.Single().Contact.Kind, Is.EqualTo(BattleBoundaryContactKind.Touch));
            Assert.That(source.PendingPortExitAtEnd, Is.SameAs(source.Contacts.Single()));
            Assert.That(source.PermittedLaunchContacts, Is.Empty);
            Assert.That(source.PortExitHistoryAfter.State, Is.EqualTo(BattleSourcePortExitState.AtPort));
            var pendingOrder = phase.DeliveryContactOrders.Single();
            var path = pendingOrder.Geometry;
            Assert.That(path.SourceContacts, Is.SameAs(source));
            Assert.That(path.Contacts.Single(item => item.LaunchDisposition == BattleDeliveryLaunchDisposition.PendingLaunchExit)
                .ProtectionContact.BastionContact, Is.SameAs(path.SourceContacts.PendingPortExitAtEnd));
            Assert.That(path.Contacts.Any(item => item.LaunchDisposition == BattleDeliveryLaunchDisposition.PermittedLaunchExit), Is.False);
            Assert.That(pendingOrder.IsComplete, Is.True);
            Assert.That(pendingOrder.OrderedPrefix, Is.Empty);
            Assert.That(pendingOrder.Geometry.SourceContacts.PortExitHistoryAfter.State, Is.EqualTo(BattleSourcePortExitState.AtPort));
            Assert.That(_battle.ActiveDirectFlights.Single().PortExitHistory, Is.SameAs(source.PortExitHistoryAfter));
            var impact = source.Segment.ImpactBefore;
            Assert.That(impact.KineticUnits, Is.EqualTo(12));
            Assert.That(_battle.ActiveDirectFlights.Single().RemainingImpact, Is.SameAs(impact));
            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            var next = _battle.LastEnvelopeContacts.Single().SourceContacts;
            Assert.That(next.Segment.ImpactBefore, Is.SameAs(impact));
            Assert.That(_battle.ActiveDirectFlights.Single().RemainingImpact, Is.SameAs(impact));
            Assert.That(next.Segment.IsLaunchSegment, Is.False);
            Assert.That(next.LaunchPolicyStatus, Is.EqualTo(BattleSourceLaunchPolicyStatus.ContinuationClassified));
            Assert.That(next.Segment.PortExitHistory, Is.SameAs(source.PortExitHistoryAfter));
            Assert.That(next.PermittedLaunchContacts.Single(), Is.SameAs(next.Contacts.Single()));
            Assert.That(next.LaunchOpeningContacts.Single().Contact.EntryFraction, Is.Zero);
            Assert.That(next.PortExitHistoryAfter.State, Is.EqualTo(BattleSourcePortExitState.Exited));
            var continuationOrder = _battle.LastDeliveryContactOrders.Single();
            var continuation = continuationOrder.Geometry;
            Assert.That(continuation.SourceContacts, Is.SameAs(next));
            Assert.That(continuation.Contacts.Single(item => item.LaunchDisposition == BattleDeliveryLaunchDisposition.PermittedLaunchExit)
                .ProtectionContact.BastionContact, Is.SameAs(continuation.SourceContacts.PermittedLaunchContacts.Single()));
            Assert.That(continuationOrder.IsComplete, Is.True);
            Assert.That(continuationOrder.OrderedPrefix, Is.Empty);
            Assert.That(next.PendingPortExitAtEnd, Is.Null);
            Assert.That(source.PendingPortExitAtEnd, Is.Not.Null);
            Assert.That(source.PortExitHistoryAfter.State, Is.EqualTo(BattleSourcePortExitState.AtPort));
        }

        [Test]
        public void SlowPortExitConsumesOpportunityOnceAndPublishesSameFlightSnapshot()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 3m),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true, portWeapon: true);
            StartPlanning(actionPhaseCount: 4);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(95m, 40m)))));
            OpenBudgets();
            var first = ResolveFire(ConfirmedSources());
            Assert.That(first.IsSuccess, Is.True);
            var oldFlight = _battle.ActiveDirectFlights.Single();
            Assert.That(oldFlight, Is.SameAs(first.DirectFlightSteps.Single().After));
            Assert.That(oldFlight.PortExitHistory.State, Is.EqualTo(BattleSourcePortExitState.AwaitingExit));

            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            var crossed = _battle.LastEnvelopeContacts.Single().SourceContacts;
            Assert.That(crossed.Segment.PortExitHistory, Is.SameAs(oldFlight.PortExitHistory));
            Assert.That(crossed.PermittedLaunchContacts.Single(), Is.SameAs(crossed.Contacts.Single()));
            Assert.That(crossed.PortExitHistoryAfter.State, Is.EqualTo(BattleSourcePortExitState.Exited));
            Assert.That(_battle.ActiveDirectFlights.Single().PortExitHistory, Is.SameAs(crossed.PortExitHistoryAfter));
            Assert.That(oldFlight.PortExitHistory.State, Is.EqualTo(BattleSourcePortExitState.AwaitingExit));

            // A changed pose before the exit cannot inherit its permission.
            var p = _first.Participant;
            var shifted = BattleParticipant.FromBastion(p.Bastion, p.SideId,
                new BattlePosition(101m, 0m), p.Geometry);
            var changed = BattleSourceContactQuery.Assess(new BattleSpace(new[] { shifted }), crossed.Segment);
            Assert.That(changed.LaunchOpeningContacts.Count, Is.EqualTo(1));
            Assert.That(changed.LaunchPolicyStatus, Is.EqualTo(BattleSourceLaunchPolicyStatus.LaunchContextChanged));
            Assert.That(changed.PermittedLaunchContacts, Is.Empty);
            Assert.That(changed.PortExitHistoryAfter.State, Is.EqualTo(BattleSourcePortExitState.Invalidated));

            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            var later = _battle.LastEnvelopeContacts.Single().SourceContacts;
            Assert.That(later.Segment.PortExitHistory.State, Is.EqualTo(BattleSourcePortExitState.Exited));
            // Supply a new pose where the same port intersects this later segment.
            // This is a query-level scenario, not a new movement mechanic.
            var shiftedAgain = BattleParticipant.FromBastion(p.Bastion, p.SideId,
                new BattlePosition(100m, 3m), p.Geometry);
            var repeated = BattleSourceContactQuery.Assess(new BattleSpace(new[] { shiftedAgain }), later.Segment);
            Assert.That(repeated.LaunchOpeningContacts.Count, Is.EqualTo(1));
            Assert.That(repeated.PermittedLaunchContacts, Is.Empty);
            Assert.That(repeated.PortExitHistoryAfter.State, Is.EqualTo(BattleSourcePortExitState.Exited));
            var path = BattleDeliveryPathQuery.Assess(new BattleSpace(new[] { shiftedAgain }), later.Segment);
            Assert.That(path.IsSourcePolicyComplete, Is.True);
            Assert.That(path.IsComplete, Is.True);
            Assert.That(path.Contacts, Is.Not.Empty);
            Assert.That(path.Contacts.Any(item => item.LaunchDisposition != BattleDeliveryLaunchDisposition.Ordinary), Is.False);
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
        }

        [Test]
        public void PortExitHistorySurvivesTurnBoundary()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 2m),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true, portWeapon: true);
            StartPlanning(actionPhaseCount: 2);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(95m, 40m)))));
            OpenBudgets();
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            var before = _battle.ActiveDirectFlights.Single();
            Assert.That(before.Position, Is.EqualTo(new BattlePosition(95m, 9m)));
            Assert.That(before.PortExitHistory.State, Is.EqualTo(BattleSourcePortExitState.AwaitingExit));
            _battle.BeginNextTurn(_battle.CurrentTime);
            ConfirmFire();
            Assert.That(_battle.ActiveDirectFlights.Single(), Is.SameAs(before));
            var phase = ResolveFire();
            Assert.That(phase.IsSuccess, Is.True);
            var source = phase.EnvelopeContacts.Single().SourceContacts;
            Assert.That(source.Segment.PortExitHistory, Is.SameAs(before.PortExitHistory));
            Assert.That(source.PermittedLaunchContacts.Single(), Is.SameAs(source.Contacts.Single()));
            Assert.That(source.PortExitHistoryAfter.State, Is.EqualTo(BattleSourcePortExitState.Exited));
        }

        [Test]
        public void ContactBeforeExitInvalidatesUnfinishedHistory()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 2m),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true, portWeapon: true);
            StartPlanning(actionPhaseCount: 4);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(95m, 40m)))));
            OpenBudgets();
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            var bastion = _first.Participant.Bastion;
            var empty = Array.Empty<BastionAttachmentLocalBounds>();
            // Explicit hypothetical obstruction added after launch. No new shot
            // is preflighted; the flight has already spent its resources.
            var blocker = new BastionExteriorAttachment(Guid.NewGuid(), new[] { bastion.ExteriorOpenings.Single().Face },
                empty, new[] { new BastionAttachmentLocalBounds(1.4m, 0.75m, 1.6m, 0.85m) }, empty);
            Assert.That(bastion.TryInstallExteriorAttachment(blocker), Is.True);
            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            var blocked = _battle.LastEnvelopeContacts.Single().SourceContacts;
            Assert.That(blocked.FireObstructions.Single().AttachmentId, Is.EqualTo(blocker.Id));
            Assert.That(blocked.PortExitHistoryAfter.State, Is.EqualTo(BattleSourcePortExitState.Invalidated));
            Assert.That(bastion.TryRemoveExteriorAttachment(blocker.Id, out _), Is.True);
            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            var next = _battle.LastEnvelopeContacts.Single().SourceContacts;
            Assert.That(next.LaunchOpeningContacts.Count, Is.EqualTo(1));
            Assert.That(next.PermittedLaunchContacts, Is.Empty);
            Assert.That(next.PortExitHistoryAfter.State, Is.EqualTo(BattleSourcePortExitState.Invalidated));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
        }

        [TestCase(WeaponDeliveryMode.DirectProjectile)]
        [TestCase(WeaponDeliveryMode.InstantBeam)]
        public void OnlyOwnInitialPointContactIsPermittedNotLaterContactWithSameAttachment(WeaponDeliveryMode mode)
        {
            var profile = new WeaponDeliveryProfile(mode, 100m,
                mode == WeaponDeliveryMode.InstantBeam ? (decimal?)null : 100m);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: profile, accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var bastion = _first.Participant.Bastion;
            var old = bastion.ExteriorAttachments.Single();
            Assert.That(bastion.TryRemoveExteriorAttachment(old.Id, out _), Is.True);
            var regions = new[] { new BastionAttachmentLocalBounds(1m, 1.4m, 1.5m, 1.6m),
                new BastionAttachmentLocalBounds(2m, 1.4m, 2.2m, 1.6m) };
            var turret = new BastionExteriorAttachment(old.Id, old.MountingFaces, regions, regions,
                Array.Empty<BastionAttachmentLocalBounds>(), old.SocketBinding);
            Assert.That(bastion.TryInstallExteriorAttachment(turret), Is.True);
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(97m, 15m)))));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var source = phase.EnvelopeContacts.Single().SourceContacts;
            Assert.That(source.LaunchPolicyStatus, Is.EqualTo(BattleSourceLaunchPolicyStatus.InitialSegmentClassified));
            Assert.That(source.Contacts.Count, Is.EqualTo(2));
            Assert.That(source.FireObstructions.Count, Is.EqualTo(2));
            Assert.That(source.PermittedLaunchContacts.Single().AttachmentContact.RegionIndex, Is.Zero);
            Assert.That(source.PermittedLaunchFireObstructions.Single().RegionIndex, Is.Zero);
            Assert.That(source.Contacts[1].AttachmentContact.RegionIndex, Is.EqualTo(1));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));

            // Replaying the query after replacement must not exempt a new object with the old Id.
            Assert.That(bastion.TryRemoveExteriorAttachment(turret.Id, out _), Is.True);
            var replacement = new BastionExteriorAttachment(turret.Id, turret.MountingFaces, regions, regions,
                Array.Empty<BastionAttachmentLocalBounds>(), turret.SocketBinding);
            Assert.That(bastion.TryInstallExteriorAttachment(replacement), Is.True);
            var replay = BattleSourceContactQuery.Assess(phase.PreparedMovement.Space, source.Segment);
            Assert.That(replay.LaunchPolicyStatus, Is.EqualTo(BattleSourceLaunchPolicyStatus.LaunchContextChanged));
            Assert.That(replay.Contacts.Count, Is.EqualTo(2));
            Assert.That(replay.PermittedLaunchContacts, Is.Empty);
            Assert.That(replay.PermittedLaunchFireObstructions, Is.Empty);
            Assert.That(source.PermittedLaunchContacts.Count, Is.EqualTo(1));
        }

        [Test]
        public void LegacySourceIsExplicitlyNotAssessedByConfiguredGeometryQuery()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 500m),
                accuracyProfile: new WeaponAccuracyProfile(0m));
            StartPlanning();
            ConfirmFire(Entry(_first));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var envelope = phase.EnvelopeContacts.Single();
            Assert.That(envelope.Contacts.Any(item => item.IsSource), Is.True);
            Assert.That(envelope.SourceContacts.Status, Is.EqualTo(BattleSourceContactStatus.LegacyLaunchNotConfigured));
            Assert.That(envelope.SourceContacts.LaunchPolicyStatus, Is.EqualTo(BattleSourceLaunchPolicyStatus.NotAssessed));
            Assert.That(envelope.SourceContacts.Contacts, Is.Empty);
            var path = BattleDeliveryPathQuery.Assess(phase.PreparedMovement.Space, envelope.Segment);
            Assert.That(path.IsComplete, Is.True);
            Assert.That(path.IsSourcePolicyComplete, Is.False);
            var order = BattleDeliveryContactOrderQuery.Assess(path);
            Assert.That(order.Status, Is.EqualTo(BattleDeliveryContactOrderStatus.SourcePolicyUnavailable));
            Assert.That(order.OrderedPrefix, Is.Empty);
            Assert.That(order.BlockingSourceFireObstructions, Is.Empty);
        }

        [Test]
        public void MovingTargetOutsideRangeDoesNotBlockIndependentConfirmedFire()
        {
            var profile = new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 400m);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, deliveryProfile: profile);
            StartPlanning();
            ConfirmFire(Entry(_first), Entry(_second));
            OpenBudgets();
            var result = ResolveFireAt(_battle.CurrentTime, new[] { new BattleMoveRequest(_target.Id, 10m) },
                ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Single().SourceParticipantId, Is.EqualTo(_second.Participant.Id));
            Assert.That(result.FireAssessment.FailedOrders.Single().SpatialFailure.FailureReason,
                Is.EqualTo(BattleFireOrderFailureReason.TargetOutOfRange));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_battle.Space.TryGetParticipant(_target.Id, out var moved), Is.True);
            Assert.That(moved.Position.X, Is.EqualTo(510m));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FireJournalCapturesConfiguredDeliveryProfile(bool projectile)
        {
            var profile = projectile
                ? new WeaponDeliveryProfile(WeaponDeliveryMode.BallisticProjectile, 1000m, 250m)
                : new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 1000m);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: projectile, deliveryProfile: profile);
            StartPlanning();
            ConfirmFire(Entry(_first));
            OpenBudgets();
            var result = ResolveFire(ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            var shot = _battle.FireJournal.Single();
            Assert.That(shot.Action.DeliveryProfile, Is.SameAs(profile));
            Assert.That(shot.Spatial.DeliveryMode, Is.EqualTo(profile.Mode));
            Assert.That(shot.Action.RoundsSpent, Is.EqualTo(projectile ? 100 : 0));
            _first.Gun.ApplyDamage(_first.Gun.CurrentDurability);
            Assert.That(shot.Action.DeliveryProfile, Is.SameAs(profile));
            Assert.That(shot.Action.DeliveryProfile.MaximumRange, Is.EqualTo(1000m));
        }

        [TestCase(false, true, false)]
        [TestCase(true, true, false)]
        [TestCase(true, true, true)]
        [TestCase(true, false, true)]
        [TestCase(true, false, false)]
        public void FireJournalCapturesActualAccuracyProfile(bool magazineFed, bool mountProfile, bool ammoProfile)
        {
            var baseline = mountProfile ? new WeaponAccuracyProfile(5m) : null;
            var overrideProfile = ammoProfile ? new WeaponAccuracyProfile(0m) : null;
            var expected = overrideProfile ?? baseline;
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: magazineFed, accuracyProfile: baseline,
                deliveryMode: magazineFed ? WeaponDeliveryMode.BallisticProjectile : WeaponDeliveryMode.InstantBeam);
            StartPlanning();
            ConfirmFire(Entry(_first));
            if (magazineFed)
            {
                if (ammoProfile)
                    ReplaceTestAmmunition(_first.Mount.Magazine, null, "accuracy", accuracyProfile: overrideProfile);
                Assert.That(_first.Mount.Magazine.TryConsumeRounds(1900), Is.True);
            }
            OpenBudgets();
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            var shot = _battle.FireJournal.Single();
            Assert.That(shot.Action.AccuracyProfile, Is.SameAs(expected));
            Assert.That(shot.Action.RoundsSpent, Is.EqualTo(magazineFed ? 100 : 0));
            Assert.That(shot.Action.EnergySpent, Is.EqualTo(100));
            if (magazineFed)
            {
                Assert.That(_first.Mount.Magazine.RemainingRounds, Is.Zero);
                ReplaceTestAmmunition(_first.Mount.Magazine, null, "next-accuracy",
                    accuracyProfile: new WeaponAccuracyProfile(10m));
            }
            _first.Gun.ApplyDamage(_first.Gun.CurrentDurability);
            Assert.That(shot.Action.AccuracyProfile, Is.SameAs(expected));
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void FireJournalCapturesActualImpactProfile(bool magazineFed, bool ammunitionOverride)
        {
            var baseline = magazineFed ? new WeaponImpactProfile(12, 0, 0) : new WeaponImpactProfile(0, 0, 18);
            var actual = ammunitionOverride ? new WeaponImpactProfile(12, 24, 0) : baseline;
            var delivery = magazineFed
                ? new WeaponDeliveryProfile(WeaponDeliveryMode.BallisticProjectile, 1000m, 250m)
                : new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 1000m);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: magazineFed, deliveryProfile: delivery, impactProfile: baseline);
            StartPlanning();
            ConfirmFire(Entry(_first));
            if (magazineFed)
            {
                if (ammunitionOverride)
                    ReplaceTestAmmunition(_first.Mount.Magazine, delivery, "impact", actual);
                Assert.That(_first.Mount.Magazine.TryConsumeRounds(1900), Is.True);
            }
            OpenBudgets();
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            var shot = _battle.FireJournal.Single();
            Assert.That(shot.Action.ImpactProfile, Is.SameAs(actual));
            Assert.That(shot.Action.RoundsSpent, Is.EqualTo(magazineFed ? 100 : 0));
            Assert.That(shot.Action.EnergySpent, Is.EqualTo(100));
            if (magazineFed)
            {
                Assert.That(_first.Mount.Magazine.RemainingRounds, Is.Zero);
                ReplaceTestAmmunition(_first.Mount.Magazine, delivery, "next-impact", new WeaponImpactProfile(1, 0, 0));
            }
            _first.Gun.ApplyDamage(_first.Gun.CurrentDurability);
            Assert.That(shot.Action.ImpactProfile, Is.SameAs(actual));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FireUsesActualAmmunitionDeliveryProfile(bool configuredMount)
        {
            var baseline = configuredMount
                ? new WeaponDeliveryProfile(WeaponDeliveryMode.BallisticProjectile, 1000m, 250m)
                : null;
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, deliveryProfile: baseline, deliveryMode: WeaponDeliveryMode.BallisticProjectile);
            var magazine = _first.Mount.Magazine;
            StartPlanning();
            ConfirmFire(Entry(_first));
            var firedProfile = new WeaponDeliveryProfile(WeaponDeliveryMode.BallisticProjectile, 800m, 200m);
            ReplaceTestAmmunition(magazine, firedProfile, "fired");
            Assert.That(magazine.TryConsumeRounds(magazine.RemainingRounds - 100), Is.True);
            OpenBudgets();
            var result = ResolveFire(ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            var shot = _battle.FireJournal.Single();
            Assert.That(shot.Action.DeliveryProfile, Is.SameAs(firedProfile));
            Assert.That(shot.Action.Ammunition.DeliveryProfile, Is.SameAs(firedProfile));
            Assert.That(shot.Action.RoundsSpent, Is.EqualTo(100));
            Assert.That(magazine.RemainingRounds, Is.Zero);
            var nextProfile = new WeaponDeliveryProfile(WeaponDeliveryMode.BallisticProjectile, 600m, 150m);
            ReplaceTestAmmunition(magazine, nextProfile, "next");
            Assert.That(magazine.InstalledPackage.Ammunition.DeliveryProfile, Is.SameAs(nextProfile));
            Assert.That(shot.Action.DeliveryProfile, Is.SameAs(firedProfile));
            Assert.That(shot.Action.DeliveryProfile.MaximumRange, Is.EqualTo(800m));
            Assert.That(shot.Action.DeliveryProfile.TravelDistancePerPhase, Is.EqualTo(200m));
        }

        [Test]
        public void IncompatibleAmmunitionDeliveryDoesNotBlockIndependentConfirmedShot()
        {
            var baseline = new WeaponDeliveryProfile(WeaponDeliveryMode.BallisticProjectile, 1000m, 250m);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, deliveryProfile: baseline);
            StartPlanning();
            var rejected = Entry(_first);
            var independent = Entry(_second);
            ConfirmFire(rejected, independent);
            ReplaceTestAmmunition(_first.Mount.Magazine,
                new WeaponDeliveryProfile(WeaponDeliveryMode.GuidedProjectile, 800m, 200m), "incompatible");
            OpenBudgets();
            var result = ResolveFire(ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Single().OrderId, Is.EqualTo(independent.Order.OrderId));
            var failure = result.FireAssessment.FailedOrders.Single();
            Assert.That(failure.FailedOrderId, Is.EqualTo(rejected.Order.OrderId));
            Assert.That(failure.ResourceFailure.ResourceFailureReason,
                Is.EqualTo(WeaponResourceReadinessFailureReason.AmmunitionDeliveryModeMismatch));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        private static void ReplaceTestAmmunition(WeaponMagazineState magazine,
            WeaponDeliveryProfile profile, string suffix, WeaponImpactProfile impactProfile = null,
            WeaponAccuracyProfile accuracyProfile = null) =>
            FirePhaseScenario.ReplaceTestAmmunition(magazine, profile, suffix, impactProfile, accuracyProfile);

        [TestCase(25)]
        [TestCase(100)]
        public void FireJournalRetainsActualAmmunitionAfterMagazineReplacement(int rounds)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: true);
            var magazine = _first.Mount.Magazine;
            var originalPackage = magazine.InstalledPackage;
            var originalAmmo = originalPackage.Ammunition;
            Assert.That(magazine.TryConsumeRounds(magazine.RemainingRounds - rounds), Is.True);

            StartPlanning();
            var intention = Order(_first);
            var resources = new WeaponActionResourceRequest(intention.OrderId, _first.Gun.Id, "main",
                requestedRounds: rounds, brigadeId: _first.Crew.Id);
            var order = new BattleFireOrder(intention.SourceParticipantId, resources, intention.Target,
                1, 1, intention.LocalLaunchPoint);
            ConfirmFire(Entry(_first, order));
            OpenBudgets();
            Assert.That(_battle.FireJournal, Is.Empty);
            var result = ResolveFire(ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            var shot = result.FireExecutions.Single();
            Assert.That(_battle.FireJournal.Single(), Is.SameAs(shot));
            Assert.That(shot.Action.RoundsSpent, Is.EqualTo(rounds));
            Assert.That(shot.Action.ConsumedAmmoPackage, Is.SameAs(originalPackage));
            Assert.That(shot.Action.Ammunition, Is.SameAs(originalAmmo));
            Assert.That(shot.Action.AmmunitionId, Is.EqualTo(originalAmmo.Id));
            Assert.That(magazine.RemainingRounds, Is.Zero);

            // A different compatible ammunition type replaces the empty box.
            var replacementAmmo = new AmmunitionDefinition("ammo.test.alternative",
                originalAmmo.CompatibilityKey, 0.003m, 13, 2);
            var replacement = new AmmoPackageDefinition("package.test.alternative", replacementAmmo,
                2000, 8, 28000, 4400, originalPackage.FeedFormatId);
            Assert.That(magazine.TryInstallFullPackage(replacement), Is.True);
            Assert.That(magazine.InstalledPackage.Ammunition, Is.SameAs(replacementAmmo));

            OpenBudgets();
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            Assert.That(_battle.FireJournal.Single(), Is.SameAs(shot));
            Assert.That(shot.Action.ConsumedAmmoPackage, Is.SameAs(originalPackage));
            Assert.That(shot.Action.Ammunition, Is.SameAs(originalAmmo));
            Assert.That(shot.Action.AmmunitionId, Is.EqualTo(originalAmmo.Id));
            Assert.That(shot.Action.Ammunition.MassPerRoundGrams, Is.EqualTo(12));
            Assert.That(shot.Action.RoundsSpent, Is.EqualTo(rounds));
            Assert.That(magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
        }

        [Test]
        public void FailedSecondShooterLeavesAllSourcesAndMovementUntouched()
        {
            Start();
            Assert.That(_second.Mount.TryCancelPreparation(), Is.True);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var result = ResolveFireAt(time, new[] { new BattleMoveRequest(_target.Id, 10m) },
                new[] { Source(_first, Order(_first)), Source(_second, Order(_second)) });
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.FireAssessment.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ReadinessRejected));
            Assert.That(result.FireAssessment.FailedSourceId, Is.EqualTo(_second.Participant.Id));
            Assert.That(result.FireExecutions, Is.Empty);
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_first.Budget.IsClosed || _second.Budget.IsClosed, Is.False);
            AssertUnchanged(time, space);
            Assert.That(_second.Mount.TryBeginPreparation(), Is.True);
            Assert.That(ResolveFire(Source(_first, Order(_first)), Source(_second, Order(_second))).IsSuccess, Is.True);
        }

        [TestCase(BattleAimKind.ParticipantLocalPoint)]
        [TestCase(BattleAimKind.WorldPoint)]
        [TestCase(BattleAimKind.WorldArea)]
        public void ConfirmedFutureFireFreezesNominalAimOnlyAtExecution(BattleAimKind kind)
        {
            var initialPoint = new BattlePosition(495m, 5m);
            var area = new BattleBounds(initialPoint, new BattlePosition(515m, 15m));
            var target = kind == BattleAimKind.ParticipantLocalPoint
                ? BattleAimTarget.AtParticipant(_target.Id, new BattlePosition(5m, 5m))
                : kind == BattleAimKind.WorldPoint
                    ? BattleAimTarget.AtWorldPoint(initialPoint)
                    : BattleAimTarget.AtWorldArea(area);
            StartPlanning(actionPhaseCount: 3);
            var order = Order(_first, aim: target, phase: 2);
            ConfirmFire(Entry(_first, order));
            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime,
                new[] { new BattleMoveRequest(_target.Id, 10m) }).IsSuccess, Is.True);
            Assert.That(_first.Mount.IsReadyToFire, Is.True);
            Assert.That(_battle.FireJournal, Is.Empty);
            OpenBudgets();
            var result = ResolveFireAt(_battle.CurrentTime,
                new[] { new BattleMoveRequest(_target.Id, 20m) }, ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            var shot = result.FireExecutions.Single();
            var expected = kind == BattleAimKind.ParticipantLocalPoint
                ? new BattlePosition(525m, 5m) : initialPoint;
            Assert.That(shot.Spatial.NominalAimPoint, Is.EqualTo(expected));
            Assert.That(shot.Spatial.Order.Target, Is.SameAs(target));
            if (kind == BattleAimKind.WorldArea)
            {
                Assert.That(shot.Spatial.ResolvedAim.BattlePoint, Is.Null);
                Assert.That(shot.Spatial.ResolvedAim.BattleArea.Value.Min, Is.EqualTo(area.Min));
                Assert.That(shot.Spatial.ResolvedAim.BattleArea.Value.Max, Is.EqualTo(area.Max));
            }
            else
                Assert.That(shot.Spatial.ResolvedAim.BattlePoint, Is.EqualTo(expected));
            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime,
                new[] { new BattleMoveRequest(_target.Id, 10m) }).IsSuccess, Is.True);
            Assert.That(shot.Spatial.NominalAimPoint, Is.EqualTo(expected));
            Assert.That(_battle.FireJournal.Single(), Is.SameAs(shot));
        }

        [TestCase(0, false)]
        [TestCase(1, false)]
        [TestCase(2, true)]
        public void PositiveAimingDurationRequiresMatchingTargetAtExecution(int preparation, bool allowed)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: true, aimingPhases: 1);
            var target = BattleAimTarget.AtParticipant(_target.Id, new BattlePosition(5m, 5m));
            var prepared = preparation == 0 ? null : preparation == 1
                ? BattleAimTarget.AtParticipant(_target.Id, new BattlePosition(6m, 5m))
                : BattleAimTarget.AtParticipant(_target.Id, new BattlePosition(5m, 5m));
            Assert.That(_first.Mount.TryApplyPreparationPhase(1m, prepared), Is.True);
            Assert.That(_first.Mount.IsReadyToFire, Is.True);
            StartPlanning();
            var entry = Entry(_first, Order(_first, aim: target));
            ConfirmFire(entry, Entry(_second));
            OpenBudgets();
            var result = ResolveFireAt(_battle.CurrentTime, new[] { new BattleMoveRequest(_target.Id, 10m) },
                ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Count, Is.EqualTo(allowed ? 2 : 1));
            Assert.That(_second.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(allowed ? 1 : 0));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(allowed ? 1900 : 2000));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(allowed ? 100 : 0));
            if (allowed)
            {
                var shot = result.FireExecutions.Single(item => item.OrderId == entry.Order.OrderId);
                Assert.That(shot.Spatial.NominalAimPoint, Is.EqualTo(new BattlePosition(505m, 5m)));
                Assert.That(_first.Mount.BoundAimTarget, Is.Null);
            }
            else
            {
                var failure = result.FireAssessment.FailedOrders.Single();
                Assert.That(failure.FailedOrderId, Is.EqualTo(entry.Order.OrderId));
                Assert.That(failure.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.AimTargetMismatch));
                Assert.That(_first.Mount.BoundAimTarget, Is.SameAs(prepared));
            }
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(BattleAimKind.ParticipantLocalPoint, false)]
        [TestCase(BattleAimKind.ParticipantLocalPoint, true)]
        [TestCase(BattleAimKind.WorldPoint, true)]
        [TestCase(BattleAimKind.WorldArea, true)]
        public void FireJournalFreezesCrewExperienceAndLaunchPhaseTravel(BattleAimKind kind, bool targetMoves)
        {
            _first.Crew.GainExperience(20);
            int experience = _first.Crew.Experience;
            var target = kind == BattleAimKind.ParticipantLocalPoint
                ? BattleAimTarget.AtParticipant(_target.Id, new BattlePosition(5m, 5m))
                : kind == BattleAimKind.WorldPoint
                    ? BattleAimTarget.AtWorldPoint(new BattlePosition(495m, 5m))
                    : BattleAimTarget.AtWorldArea(new BattleBounds(new BattlePosition(490m, 0m), new BattlePosition(510m, 10m)));
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: target)));
            OpenBudgets();
            var moves = targetMoves ? new[] { new BattleMoveRequest(_target.Id, 10m) } : Array.Empty<BattleMoveRequest>();
            var result = ResolveFireAt(_battle.CurrentTime, moves, ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            var shot = result.FireExecutions.Single();
            double? targetTravel = kind == BattleAimKind.ParticipantLocalPoint
                ? (targetMoves ? 10d : 0d) : (double?)null;
            Assert.That(shot.Action.CrewExperience, Is.EqualTo(experience));
            Assert.That(shot.SourceTravelDistance, Is.Zero);
            Assert.That(shot.TargetTravelDistance, Is.EqualTo(targetTravel));

            _first.Crew.GainExperience(10);
            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime,
                new[] { new BattleMoveRequest(_target.Id, 20m) }).IsSuccess, Is.True);
            Assert.That(shot.Action.CrewExperience, Is.EqualTo(experience));
            Assert.That(shot.SourceTravelDistance, Is.Zero);
            Assert.That(shot.TargetTravelDistance, Is.EqualTo(targetTravel));
        }

        [TestCase(WeaponDeliveryMode.InstantBeam)]
        [TestCase(WeaponDeliveryMode.DirectProjectile)]
        public void DeliveryQueryReturnsSourceIntermediateAndTargetInPathOrder(WeaponDeliveryMode mode)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(mode, 450m,
                    mode == WeaponDeliveryMode.InstantBeam ? (decimal?)null : 450m),
                accuracyProfile: new WeaponAccuracyProfile(0m));
            var unknown = new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Unknown", new BattlePosition(400m, 0m));
            StartPlanning(additionalParticipant: unknown);
            ConfirmFire(Entry(_first));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var segment = mode == WeaponDeliveryMode.InstantBeam
                ? phase.InstantBeamSteps.Single().Segment : phase.DirectFlightSteps.Single().Segment;
            var result = BattleEnvelopeContactQuery.Assess(phase.PreparedMovement.Space, segment);
            Assert.That(result.Segment, Is.SameAs(segment));
            CollectionAssert.AreEqual(new[] { _first.Participant.Id, _second.Participant.Id, _target.Id },
                result.Contacts.Select(item => item.ParticipantId));
            Assert.That(result.Contacts[0].IsSource, Is.True);
            Assert.That(result.Contacts[0].StartsInside, Is.True);
            Assert.That(result.Contacts[0].EntryFraction, Is.Zero);
            Assert.That(result.Contacts[0].ExitFraction, Is.EqualTo(25d / 450d).Within(1e-12));
            Assert.That(result.Contacts[1].IsSource, Is.False);
            Assert.That(result.Contacts[1].EntryFraction, Is.EqualTo(185d / 450d).Within(1e-12));
            Assert.That(result.Contacts[2].EntryFraction, Is.EqualTo(395d / 450d).Within(1e-12));
            Assert.That(result.Contacts[2].EndsInside, Is.False);
            CollectionAssert.AreEqual(new[] { unknown.Id }, result.UnresolvedParticipantIds);
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        [Test]
        public void PhasePublishesContactsForBeamAndFinalProjectileSegment()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 400m, 200m),
                accuracyProfile: new WeaponAccuracyProfile(0m));
            _second = CreateShooter(_second.Participant.Id, 300m, BattleFacing.Left,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 450m),
                accuracyProfile: new WeaponAccuracyProfile(0m));
            var aim = BattleAimTarget.AtWorldPoint(new BattlePosition(495m, 5m));
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: aim)), Entry(_second, Order(_second, aim: aim)));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFireAt(time, new[] { new BattleMoveRequest(_target.Id, 10m) }, ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            Assert.That(phase.EnvelopeContacts.Count, Is.EqualTo(2));
            var direct = phase.EnvelopeContacts.Single(item => item.Segment == phase.DirectFlightSteps.Single().Segment);
            var beam = phase.EnvelopeContacts.Single(item => item.Segment == phase.InstantBeamSteps.Single().Segment);
            CollectionAssert.AreEqual(new[] { _first.Participant.Id, _second.Participant.Id },
                direct.Contacts.Select(item => item.ParticipantId));
            Assert.That(direct.Contacts[0].IsSource, Is.True);
            var targetContact = beam.Contacts.Single(item => item.ParticipantId == _target.Id);
            Assert.That(targetContact.Bounds.Min.X, Is.EqualTo(500m));
            Assert.That(_battle.LastEnvelopeContacts, Is.SameAs(phase.EnvelopeContacts));
            Assert.That(phase.DeliveryContactOrders.Count, Is.EqualTo(2));
            foreach (var envelope in phase.EnvelopeContacts)
            {
                var geometry = phase.DeliveryContactOrders.Single(item => item.Geometry.Segment == envelope.Segment).Geometry;
                Assert.That(geometry.SourceContacts, Is.SameAs(envelope.SourceContacts));
            }
            Assert.That(_battle.LastDeliveryContactOrders, Is.SameAs(phase.DeliveryContactOrders));
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(_battle.LastEnvelopeContacts, Is.SameAs(phase.EnvelopeContacts));
            Assert.That(_battle.LastDeliveryContactOrders, Is.SameAs(phase.DeliveryContactOrders));
            var rejected = ResolveFireAt(_battle.CurrentTime,
                new[] { new BattleMoveRequest(_target.Id, 10000m) }, Array.Empty<BattleFireSourceRequest>());
            Assert.That(rejected.IsSuccess, Is.False);
            Assert.That(rejected.EnvelopeContacts, Is.Empty);
            Assert.That(rejected.DeliveryContactOrders, Is.Empty);
            Assert.That(_battle.LastEnvelopeContacts, Is.SameAs(phase.EnvelopeContacts));
            Assert.That(_battle.LastDeliveryContactOrders, Is.SameAs(phase.DeliveryContactOrders));

            var next = ResolveFireAt(_battle.CurrentTime,
                new[] { new BattleMoveRequest(_target.Id, -20m) }, Array.Empty<BattleFireSourceRequest>());
            Assert.That(next.IsSuccess, Is.True);
            Assert.That(next.InstantBeamSteps, Is.Empty);
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            var final = next.EnvelopeContacts.Single();
            Assert.That(final.Segment, Is.SameAs(next.DirectFlightSteps.Single().Segment));
            Assert.That(final.Contacts.Single(item => item.ParticipantId == _target.Id).Bounds.Min.X, Is.EqualTo(480m));
            Assert.That(targetContact.Bounds.Min.X, Is.EqualTo(500m));
            Assert.That(_battle.LastEnvelopeContacts, Is.SameAs(next.EnvelopeContacts));
            var finalOrder = next.DeliveryContactOrders.Single();
            Assert.That(finalOrder.Geometry.Segment, Is.SameAs(final.Segment));
            Assert.That(finalOrder.Geometry.SourceContacts, Is.SameAs(final.SourceContacts));
            Assert.That(_battle.LastDeliveryContactOrders, Is.SameAs(next.DeliveryContactOrders));
            Assert.That(phase.DeliveryContactOrders.Count, Is.EqualTo(2));
        }

        [Test]
        public void PhaseContactsUseRosterBeforeArrivalsAndDepartures()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 450m),
                accuracyProfile: new WeaponAccuracyProfile(0m));
            var arrival = new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Arrival",
                new BattlePosition(400m, 0m), new BattleGeometry(20m, 10m, BattleFacing.Right));
            var aim = BattleAimTarget.AtWorldPoint(new BattlePosition(495m, 5m));
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: aim)));
            OpenBudgets();
            var phase = _battle.TryResolveSpatialPhaseWithFire(_battle.CurrentTime,
                Array.Empty<BattleMoveRequest>(), new[] { arrival }, new[] { _target.Id },
                Array.Empty<BattleBrigadeTransferRequest>(), Array.Empty<BattleExternalEncounterRequest>(), ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var contacts = phase.EnvelopeContacts.Single().Contacts.Select(item => item.ParticipantId).ToArray();
            CollectionAssert.Contains(contacts, _target.Id);
            CollectionAssert.DoesNotContain(contacts, arrival.Id);
            Assert.That(_battle.Space.TryGetParticipant(arrival.Id, out _), Is.True);
            Assert.That(_battle.Space.TryGetParticipant(_target.Id, out _), Is.False);
            var geometry = phase.DeliveryContactOrders.Single().Geometry;
            Assert.That(geometry.SourceContacts, Is.SameAs(phase.EnvelopeContacts.Single().SourceContacts));
            Assert.That(geometry.Contacts.Any(item => item.ParticipantId == arrival.Id), Is.False);
            // Compare against the explicit pre-roster-change snapshot, including incomplete geometry.
            var expected = BattleDeliveryPathQuery.Assess(phase.PreparedMovement.Space, geometry.Segment);
            CollectionAssert.AreEqual(expected.UnresolvedParticipantIds, geometry.UnresolvedParticipantIds);
            CollectionAssert.AreEqual(expected.Contacts.Select(item => item.ParticipantId), geometry.Contacts.Select(item => item.ParticipantId));
            Assert.That(ResolveFire().IsSuccess, Is.True);
            Assert.That(_battle.LastEnvelopeContacts, Is.Empty);
            Assert.That(_battle.LastDeliveryContactOrders, Is.Empty);
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void ActualDirectedDeliveryCommitsProtectionBeforePhaseRecovery(bool projectile, bool shielded)
        {
            var delivery = projectile
                ? new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 193m, 190m)
                : new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 193m);
            var impact = projectile ? new WeaponImpactProfile(20, 0, 0) : new WeaponImpactProfile(0, 0, 20);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: projectile, deliveryProfile: delivery, impactProfile: impact,
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true, roundsPerShot: 1);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.delivery.base", 100L, 5L, 5L, 1)), Is.True);
            ModuleInstance shield = null;
            if (shielded)
                shield = Install(defender, 2, new ShieldModuleFeatureDefinition(
                    new ShieldFieldDefinition(100, 10, 1, 3, 1), true, null, 1, 10));
            StartPlanning(actionPhaseCount: 4);
            if (shielded)
                Assert.That(_battle.TryRequestShieldConfiguration(_battle.CurrentTime, _second.Participant.Id,
                    shield.Id, ShieldCoverageMode.Global, null), Is.True);
            // The exterior anchor is (95,15); this finite path crosses the
            // defender's left world hull boundary at x=280, but not x=290.
            var target = BattleAimTarget.AtWorldPoint(new BattlePosition(284m, 5m));
            ConfirmFire(Entry(_first, Order(_first, aim: target, phase: 3)));
            Assert.That(ResolveFire().IsSuccess, Is.True);
            Assert.That(ResolveFire().IsSuccess, Is.True);
            if (shielded)
                Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(10L));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var result = phase.DeliveryImpactResolutions.Single();
            Assert.That(result.Status, Is.EqualTo(BattleDeliveryImpactStatus.DirectedPathProcessed));
            Assert.That(result.Order, Is.SameAs(phase.DeliveryContactOrders.Single()));
            var path = result.DirectedPath;
            Assert.That(path.Status, Is.EqualTo(BattleDirectedPathStatus.Completed));
            Assert.That(path.IncomingUnits, Is.EqualTo(20L));
            Assert.That(path.Kind, Is.EqualTo(projectile ? ArmorDirectedImpactKind.Kinetic : ArmorDirectedImpactKind.Thermal));
            Assert.That(path.Entries.Count, Is.EqualTo(shielded ? 2 : 1));
            long expectedArmorInput = 20L;
            if (shielded)
            {
                var reaction = path.Entries[0].ShieldReaction;
                Assert.That(reaction.Contact.Status, Is.EqualTo(BattleShieldContactStatus.Assessed));
                expectedArmorInput -= projectile ? 3L : 10L;
                Assert.That(reaction.RemainingDirectedUnits, Is.EqualTo(expectedArmorInput));
                Assert.That(_second.Budget.ShieldChargingSpentEnergyUnits, Is.EqualTo(10L));
            }
            var armor = path.Entries.Last().Armor;
            Assert.That(armor.ParticipantId, Is.EqualTo(_second.Participant.Id));
            Assert.That(armor.IncomingUnits, Is.EqualTo(expectedArmorInput));
            Assert.That(defender.TryGetBaseArmor(armor.ExteriorFace.Value, out var damaged), Is.True);
            Assert.That(damaged.CurrentIntegrity, Is.LessThan(100L));
            Assert.That(path.ResidualUnits, Is.EqualTo(expectedArmorInput - 5L));
            Assert.That(result.ResolvedEnd, Is.EqualTo(result.Order.Geometry.End));
            Assert.That(result.ResolvedEndFraction, Is.EqualTo(1m));
            var volumes = BattleInteriorVolumeQuery.Assess(_second.Participant,
                result.Order.Geometry.Start, result.Order.Geometry.End);
            var access = BattleInteriorEntryQuery.Assess(volumes, result);
            Assert.That(access.Status, Is.EqualTo(BattleInteriorEntryStatus.Assessed));
            var entered = access.Entries.Single();
            Assert.That(entered.Volume.Anchor, Is.EqualTo(armor.ExteriorFace.Value.Cell));
            Assert.That(entered.Volume.IsEmptyCell, Is.True);
            Assert.That(entered.Kind, Is.EqualTo(path.Kind));
            Assert.That(entered.EnteringUnits, Is.EqualTo(expectedArmorInput - 5L));
            Assert.That(entered.PenetratedResistance, Is.True);
            Assert.That(entered.Boundary, Is.SameAs(path.Entries.Last()));
            Assert.That(entered.EntryFraction, Is.EqualTo(entered.Volume.EntryFraction));
            Assert.That(entered.EntryPosition.X, Is.EqualTo(280m));
            Assert.Throws<NotSupportedException>(() => ((IList<BattleInteriorEntry>)access.Entries).Clear());
            var wrongPath = BattleInteriorVolumeQuery.Assess(_second.Participant,
                result.Order.Geometry.End, result.Order.Geometry.Start);
            Assert.Throws<ArgumentException>(() => BattleInteriorEntryQuery.Assess(wrongPath, result));
            Assert.That(_second.Budget.IsClosed, Is.True);
            Assert.That(_battle.LastDeliveryImpactResolutions, Is.SameAs(phase.DeliveryImpactResolutions));
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(_battle.LastDeliveryImpactResolutions, Is.SameAs(phase.DeliveryImpactResolutions));
            Assert.That(defender.TryGetBaseArmor(armor.ExteriorFace.Value, out var unchanged), Is.True);
            Assert.That(unchanged.CurrentIntegrity, Is.EqualTo(damaged.CurrentIntegrity));
            if (projectile)
            {
                var step = phase.DirectFlightSteps.Single();
                Assert.That(step.ImpactResolution, Is.SameAs(result));
                Assert.That(step.IsActive, Is.True);
                Assert.That(step.Before.RemainingImpact.KineticUnits, Is.EqualTo(20L));
                Assert.That(step.After.RemainingImpact.KineticUnits, Is.EqualTo(path.ResidualUnits.Value));
                var next = ResolveFire();
                Assert.That(next.IsSuccess, Is.True);
                Assert.That(next.DirectFlightSteps.Single().Segment.ImpactBefore, Is.SameAs(step.After.RemainingImpact));
                Assert.That(next.DeliveryContactOrders.Single().Geometry.SourceContacts.LaunchPolicyStatus,
                    Is.EqualTo(BattleSourceLaunchPolicyStatus.ContinuationClassified));
                Assert.That(next.DeliveryContactOrders.Single().Geometry.SourceContacts.PermittedLaunchContacts, Is.Empty);
                Assert.That(next.DeliveryImpactResolutions.Single().DirectedPath.IncomingUnits, Is.EqualTo(path.ResidualUnits.Value));
                Assert.That(next.DeliveryImpactResolutions.Single().DirectedPath.Entries, Is.Empty);
                var continuedImpact = next.DeliveryImpactResolutions.Single();
                var continuedVolumes = BattleInteriorVolumeQuery.Assess(_second.Participant,
                    continuedImpact.Order.Geometry.Start, continuedImpact.Order.Geometry.End);
                Assert.That(continuedVolumes.Contacts.Any(item => item.Kind == BattleInteriorContactKind.InteriorSpan), Is.True);
                Assert.That(BattleInteriorEntryQuery.Assess(continuedVolumes, continuedImpact).Entries, Is.Empty);
                Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            }
            else
            {
                Assert.That(phase.InstantBeamSteps.Single().ImpactResolution, Is.SameAs(result));
                Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            }
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(2L, 1, 0, 0L)]
        [TestCase(7L, 2, 1, 0L)]
        [TestCase(12L, 2, 2, 4L)]
        public void BeamUsesThermalChannelAndPublishesConfirmedInteriorAccess(long units,
            int contactCount, int entryCount, long residual)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 204m),
                impactProfile: new WeaponImpactProfile(0L, 0L, units),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.beam.channel.hull", 100L, 50L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.beam.channel.partition", 100L, 40L, 3L, 1)), Is.True);
            StartPlanning(actionPhaseCount: 4);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m)))));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var step = phase.InstantBeamSteps.Single();
            var impact = phase.DeliveryImpactResolutions.Single();
            Assert.That(step.ImpactResolution, Is.SameAs(impact));
            var path = impact.DirectedPath;
            Assert.That(path.Kind, Is.EqualTo(ArmorDirectedImpactKind.Thermal));
            Assert.That(path.IncomingKineticUnits, Is.Zero);
            Assert.That(path.IncomingThermalUnits, Is.EqualTo(units));
            Assert.That(path.Status, Is.EqualTo(residual == 0L ? BattleDirectedPathStatus.Stopped : BattleDirectedPathStatus.Completed));
            Assert.That(path.ResidualUnits, Is.EqualTo(residual));
            Assert.That(path.Entries.Count, Is.EqualTo(contactCount));
            Assert.That(path.Entries.All(item => item.Kind == ArmorDirectedImpactKind.Thermal), Is.True);
            var hull = path.Entries[0];
            Assert.That(hull.Armor.ExteriorFace.HasValue, Is.True);
            Assert.That(hull.ResidualUnits, Is.EqualTo(Math.Max(0L, units - 5L)));
            Assert.That(defender.TryGetBaseArmor(hull.Armor.ExteriorFace.Value, out var armor), Is.True);
            Assert.That(armor.CurrentIntegrity, Is.EqualTo(100L - Math.Min(units, 5L)));
            if (contactCount == 2)
            {
                var partition = path.Entries[1];
                Assert.That(partition.Armor.Partition.HasValue, Is.True);
                Assert.That(partition.IncomingUnits, Is.EqualTo(units - 5L));
                Assert.That(defender.TryGetPartitionArmor(partition.Armor.Partition.Value, out var layer), Is.True);
                Assert.That(layer.CurrentIntegrity, Is.EqualTo(100L - Math.Min(units - 5L, 3L)));
            }
            var access = phase.InteriorEntryAssessments.Single(item => item.Geometry.ParticipantId == _second.Participant.Id);
            Assert.That(access.Impact, Is.SameAs(impact));
            Assert.That(access.Status, Is.EqualTo(BattleInteriorEntryStatus.Assessed));
            Assert.That(access.Entries.Count, Is.EqualTo(entryCount));
            Assert.That(access.Continuations, Is.Empty);
            Assert.That(access.Entries.All(item => item.Kind == ArmorDirectedImpactKind.Thermal), Is.True);
            if (entryCount > 0)
                Assert.That(access.Entries[0].Boundary, Is.SameAs(hull));
            if (entryCount == 2)
            {
                Assert.That(access.Entries[1].Boundary, Is.SameAs(path.Entries[1]));
                Assert.That(access.Entries[1].PreviousVolume, Is.SameAs(access.Entries[0].Volume));
            }
            Assert.That(impact.ResolvedEnd.Value.X, Is.EqualTo(entryCount == 0 ? 280m : entryCount == 1 ? 290m : step.Segment.End.X));
            Assert.That(phase.DirectFlightSteps, Is.Empty);
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            Assert.That(phase.ReleasedAreaEffects, Is.Empty);
            Assert.That(phase.InteriorPayloadReleases, Is.Empty);
            Assert.That(phase.InteriorAreaProtectionResolutions, Is.Empty);
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(_battle.LastInteriorEntryAssessments, Is.SameAs(phase.InteriorEntryAssessments));
            var next = ResolveFire();
            Assert.That(next.IsSuccess, Is.True);
            Assert.That(next.InstantBeamSteps, Is.Empty);
            Assert.That(next.InteriorEntryAssessments, Is.Empty);
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(defender.TryGetBaseArmor(hull.Armor.ExteriorFace.Value, out var unchanged), Is.True);
            Assert.That(unchanged.CurrentIntegrity, Is.EqualTo(armor.CurrentIntegrity));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(7L, false)]
        [TestCase(12L, true)]
        public void ConfirmedInteriorEntryFollowsSurvivingPartitionCrossing(long units, bool passesPartition)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 204m, 204m),
                impactProfile: new WeaponImpactProfile(units, 0L, 0L),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.interior.hull", 100L, 5L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.interior.partition", 100L, 3L, 3L, 1)), Is.True);
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m)))));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var impact = phase.DeliveryImpactResolutions.Single();
            var path = impact.DirectedPath;
            Assert.That(path.Status, Is.EqualTo(passesPartition ? BattleDirectedPathStatus.Completed : BattleDirectedPathStatus.Stopped));
            Assert.That(path.Entries.Count, Is.EqualTo(2));
            var hull = path.Entries[0];
            var partition = path.Entries[1];
            Assert.That(hull.Armor.ExteriorFace.HasValue, Is.True);
            Assert.That(partition.Armor.Partition.HasValue, Is.True);
            var geometry = BattleInteriorVolumeQuery.Assess(_second.Participant, impact.Order.Geometry.Start, impact.Order.Geometry.End);
            Assert.That(geometry.Contacts.Count(item => item.Kind == BattleInteriorContactKind.InteriorSpan), Is.EqualTo(2));
            var access = BattleInteriorEntryQuery.Assess(geometry, impact);
            Assert.That(access.Status, Is.EqualTo(BattleInteriorEntryStatus.Assessed));
            Assert.That(access.Entries.Count, Is.EqualTo(passesPartition ? 2 : 1));
            var first = access.Entries[0];
            Assert.That(first.Boundary, Is.SameAs(hull));
            Assert.That(first.PreviousVolume, Is.Null);
            Assert.That(first.EnteringUnits, Is.EqualTo(units - 5L));
            if (passesPartition)
            {
                var second = access.Entries[1];
                Assert.That(second.Boundary, Is.SameAs(partition));
                Assert.That(second.PreviousVolume, Is.SameAs(first.Volume));
                Assert.That(second.Volume, Is.Not.SameAs(first.Volume));
                Assert.That(second.EnteringUnits, Is.EqualTo(units - 8L));
                Assert.That(second.PenetratedResistance, Is.True);
            }
            else
                Assert.That(impact.ResolvedEnd.Value.X, Is.EqualTo(290m));
        }

        [TestCase(7L, false)]
        [TestCase(12L, true)]
        public void InteriorAccessContinuesAcrossCommittedFlightSteps(long units, bool passesPartition)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 204m, 190m),
                impactProfile: new WeaponImpactProfile(units, 0L, 0L),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.continuation.hull", 100L, 5L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.continuation.partition", 100L, 3L, 3L, 1)), Is.True);
            StartPlanning(actionPhaseCount: 4);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m)))));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var first = phase.DirectFlightSteps.Single();
            Assert.That(first.IsActive, Is.True);
            var previous = BattleInteriorEntryQuery.Assess(BattleInteriorVolumeQuery.Assess(_second.Participant,
                first.Segment.Start, first.Segment.End), first.ImpactResolution);
            var publishedPrevious = phase.InteriorEntryAssessments.Single();
            Assert.That(publishedPrevious.Impact, Is.SameAs(first.ImpactResolution));
            Assert.That(publishedPrevious.Entries.Single().Volume.Anchor, Is.EqualTo(previous.Entries.Single().Volume.Anchor));
            Assert.That(_battle.LastInteriorEntryAssessments, Is.SameAs(phase.InteriorEntryAssessments));
            Assert.That(previous.Status, Is.EqualTo(BattleInteriorEntryStatus.Assessed));
            Assert.That(previous.Continuations, Is.Empty);
            var entry = previous.Entries.Single();
            Assert.That(entry.EnteringUnits, Is.EqualTo(units - 5L));
            Assert.That(entry.Volume.ExitFraction, Is.EqualTo(1m));
            var time = _battle.CurrentTime;
            var next = ResolveFire();
            Assert.That(next.IsSuccess, Is.True);
            var second = next.DirectFlightSteps.Single();
            Assert.That(second.Before, Is.SameAs(first.After));
            var geometry = BattleInteriorVolumeQuery.Assess(_second.Participant, second.Segment.Start, second.Segment.End);
            var withoutHistory = BattleInteriorEntryQuery.Assess(geometry, second.ImpactResolution);
            Assert.That(withoutHistory.Status, Is.EqualTo(BattleInteriorEntryStatus.Assessed));
            Assert.That(withoutHistory.Entries, Is.Empty);
            Assert.That(withoutHistory.Continuations, Is.Empty);
            var access = BattleInteriorEntryQuery.AssessContinuation(geometry, first, second, previous);
            var published = next.InteriorEntryAssessments.Single();
            Assert.That(published.Impact, Is.SameAs(second.ImpactResolution));
            Assert.That(published.Status, Is.EqualTo(access.Status));
            CollectionAssert.AreEqual(access.Entries.Select(item => item.EnteringUnits),
                published.Entries.Select(item => item.EnteringUnits));
            CollectionAssert.AreEqual(access.Continuations.Select(item => item.StartingUnits),
                published.Continuations.Select(item => item.StartingUnits));
            Assert.That(_battle.LastInteriorEntryAssessments, Is.SameAs(next.InteriorEntryAssessments));
            Assert.Throws<NotSupportedException>(() => ((IList<BattleInteriorEntryAssessment>)next.InteriorEntryAssessments).Clear());
            Assert.That(access.Status, Is.EqualTo(BattleInteriorEntryStatus.Assessed));
            var continued = access.Continuations.Single();
            Assert.That(continued.Volume.Anchor, Is.EqualTo(entry.Volume.Anchor));
            Assert.That(continued.Volume.EntryFraction, Is.Zero);
            Assert.That(continued.StartingUnits, Is.EqualTo(units - 5L));
            Assert.That(continued.Kind, Is.EqualTo(entry.Kind));
            Assert.That(access.Entries.Count, Is.EqualTo(passesPartition ? 1 : 0));
            if (passesPartition)
            {
                Assert.That(access.Entries[0].PreviousVolume, Is.SameAs(continued.Volume));
                Assert.That(access.Entries[0].EnteringUnits, Is.EqualTo(units - 8L));
            }
            else
                Assert.That(second.ImpactResolution.ResolvedEnd.Value.X, Is.EqualTo(290m));
            Assert.Throws<ArgumentException>(() => BattleInteriorEntryQuery.AssessContinuation(geometry, first, first, previous));
            Assert.Throws<NotSupportedException>(() => ((IList<BattleInteriorContinuation>)access.Continuations).Clear());
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(previous.Entries.Single(), Is.SameAs(entry));
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(_battle.LastInteriorEntryAssessments, Is.SameAs(next.InteriorEntryAssessments));
            var later = ResolveFire();
            Assert.That(later.IsSuccess, Is.True);
            Assert.That(later.InteriorEntryAssessments, Is.Empty);
            Assert.That(_battle.LastInteriorEntryAssessments, Is.SameAs(later.InteriorEntryAssessments));
            Assert.That(publishedPrevious.Entries.Count, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReciprocalGroupAndBeamResolveInOnePhaseWithoutReplay(bool arrivingFromPreviousPhase)
        {
            int impactPhase = arrivingFromPreviousPhase ? 2 : 1;
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: 3,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 193m,
                    arrivingFromPreviousPhase ? 100m : 190m),
                impactProfile: new WeaponImpactProfile(2L, 0L, 0L),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            _second = CreateShooter(_second.Participant.Id, 300m, BattleFacing.Left,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 193m),
                impactProfile: new WeaponImpactProfile(0L, 0L, 20L),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var firstHull = _first.Participant.Bastion;
            var secondHull = _second.Participant.Bastion;
            Assert.That(firstHull.TryConfigureBaseArmor(new ArmorLayerDefinition("test.reciprocal.first", 100L, 5L, 5L, 1)), Is.True);
            Assert.That(secondHull.TryConfigureBaseArmor(new ArmorLayerDefinition("test.reciprocal.second", 3L, 2L, 2L, 1)), Is.True);
            StartPlanning(actionPhaseCount: 4);
            var firstOrder = Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(284m, 5m)));
            var secondOrder = Order(_second, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(116m, 5m)), phase: impactPhase);
            ConfirmFire(Entry(_second, secondOrder), Entry(_first, firstOrder));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources().Reverse().ToArray());
            Assert.That(phase.IsSuccess, Is.True);
            var firstLaunch = phase.FireExecutions.Single(item => item.SourceParticipantId == _first.Participant.Id);
            if (arrivingFromPreviousPhase)
            {
                Assert.That(phase.FireExecutions.Count, Is.EqualTo(1));
                Assert.That(phase.InstantBeamSteps, Is.Empty);
                var pending = _battle.ActiveDirectFlights.ToArray();
                Assert.That(pending.Length, Is.EqualTo(3));
                Assert.That(pending.All(item => item.RemainingImpact.KineticUnits == 2L), Is.True);
                OpenBudgets();
                time = _battle.CurrentTime;
                phase = ResolveFire(ConfirmedSources().Reverse().ToArray());
                Assert.That(phase.IsSuccess, Is.True);
                Assert.That(phase.FireExecutions.Count, Is.EqualTo(1));
                CollectionAssert.AreEqual(pending.Select(item => item.RemainingImpact),
                    phase.DirectFlightSteps.Select(item => item.Segment.ImpactBefore));
            }
            else
                Assert.That(phase.FireExecutions.Count, Is.EqualTo(2));

            var beamLaunch = phase.FireExecutions.Single(item => item.SourceParticipantId == _second.Participant.Id);
            CollectionAssert.AreEqual(new[] { firstLaunch, beamLaunch }, _battle.FireJournal);
            Assert.That(firstLaunch.Action.RoundsSpent, Is.EqualTo(3));
            Assert.That(beamLaunch.Action.RoundsSpent, Is.Zero);
            Assert.That(_battle.FireJournal.All(item => item.Action.EnergySpent == 100L), Is.True);
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(1997));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_second.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_first.Budget.IsClosed && _second.Budget.IsClosed, Is.True);
            Assert.That(_first.Local.LastPhaseResult.ActionPhase, Is.EqualTo(impactPhase));
            Assert.That(_second.Local.LastPhaseResult.ActionPhase, Is.EqualTo(impactPhase));

            var impacts = phase.DeliveryImpactResolutions;
            Assert.That(impacts.Count, Is.EqualTo(4));
            CollectionAssert.AreEqual(phase.DeliveryContactOrders, impacts.Select(item => item.Order));
            CollectionAssert.AreEqual(new int?[] { 0, 1, 2 }, impacts.Take(3)
                .Select(item => item.Order.Geometry.Segment.ImpactBefore.IndividualIndex));
            Assert.That(impacts.Take(3).All(item => ReferenceEquals(item.Order.Geometry.Segment.Launch, firstLaunch)), Is.True);
            CollectionAssert.AreEqual(new[] { 0L, 0L, 2L }, impacts.Take(3)
                .Select(item => item.DirectedPath.ResidualUnits.Value));
            var groupFace = impacts[0].DirectedPath.Entries.Single().Armor.ExteriorFace.Value;
            Assert.That(impacts.Take(3).All(item => item.DirectedPath.Entries.Single().Armor.ParticipantId == _second.Participant.Id), Is.True);
            Assert.That(secondHull.TryGetBaseArmor(groupFace, out var damagedSecond), Is.True);
            Assert.That(damagedSecond.CurrentIntegrity, Is.Zero);
            var beam = phase.InstantBeamSteps.Single();
            Assert.That(beam.ImpactResolution, Is.SameAs(impacts[3]));
            Assert.That(beam.Launch, Is.SameAs(beamLaunch));
            Assert.That(beam.ImpactResolution.DirectedPath.ResidualUnits, Is.EqualTo(15L));
            var beamArmor = beam.ImpactResolution.DirectedPath.Entries.Single().Armor;
            Assert.That(beamArmor.ParticipantId, Is.EqualTo(_first.Participant.Id));
            Assert.That(firstHull.TryGetBaseArmor(beamArmor.ExteriorFace.Value, out var damagedFirst), Is.True);
            Assert.That(damagedFirst.CurrentIntegrity, Is.EqualTo(95L));
            Assert.That(phase.ReleasedAreaEffects, Is.Empty);
            Assert.That(phase.AreaProtectionResolutions, Is.Empty);
            Assert.That(_battle.ActiveDirectFlights.Count, Is.EqualTo(arrivingFromPreviousPhase ? 0 : 1));
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(_battle.LastDeliveryImpactResolutions, Is.SameAs(impacts));
            var next = ResolveFire();
            Assert.That(next.IsSuccess, Is.True);
            Assert.That(next.FireExecutions, Is.Empty);
            Assert.That(next.InstantBeamSteps, Is.Empty);
            Assert.That(next.ReleasedAreaEffects, Is.Empty);
            Assert.That(next.DeliveryImpactResolutions.Count, Is.EqualTo(arrivingFromPreviousPhase ? 0 : 1));
            Assert.That(next.DeliveryImpactResolutions.All(item => item.DirectedPath.Entries.Count == 0), Is.True);
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            Assert.That(firstHull.TryGetBaseArmor(beamArmor.ExteriorFace.Value, out var finalFirst), Is.True);
            Assert.That(secondHull.TryGetBaseArmor(groupFace, out var finalSecond), Is.True);
            Assert.That(finalFirst.CurrentIntegrity, Is.EqualTo(95L));
            Assert.That(finalSecond.CurrentIntegrity, Is.Zero);
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(2));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(1997));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(1L, 4, 2L)]
        [TestCase(2L, 4, 1L)]
        [TestCase(20L, 4, 0L)]
        [TestCase(1L, 5, 2L)]
        public void AreaSharesUseRemainingShieldChargeBeforeRecovery(long kinetic, int radius, long absorbed)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 193m, 190m,
                    releasesPayloadOnShieldContact: true),
                impactProfile: new WeaponImpactProfile(kinetic, 40L, 0L, radius),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.area.base", 100L, 5L, 5L, 1)), Is.True);
            var shield = Install(defender, 2, new ShieldModuleFeatureDefinition(
                new ShieldFieldDefinition(100, 10, 1, 3, 1), true, null, 1, 10));
            StartPlanning(actionPhaseCount: 5);
            Assert.That(_battle.TryRequestShieldConfiguration(_battle.CurrentTime, _second.Participant.Id,
                shield.Id, ShieldCoverageMode.Global, null), Is.True);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(284m, 5m)), phase: 3)));
            Assert.That(ResolveFire().IsSuccess, Is.True);
            Assert.That(ResolveFire().IsSuccess, Is.True);
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(10L));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var result = phase.AreaProtectionResolutions.Single();
            Assert.That(result.Plan, Is.SameAs(phase.AreaPropagationPlans.Single()));
            long armorAbsorbed = radius == 5 ? 5L : 0L;
            Assert.That(result.ShieldAbsorbedUnits, Is.EqualTo(absorbed));
            Assert.That(result.ArmorAbsorbedUnits, Is.EqualTo(armorAbsorbed));
            Assert.That(result.AbsorbedUnits, Is.EqualTo(absorbed + armorAbsorbed));
            Assert.That(result.UnresolvedUnits, Is.EqualTo(40L - absorbed - armorAbsorbed));
            Assert.That(result.Samples.Sum(item => item.RemainingUnits) + result.Plan.UnassignedUnits + result.AbsorbedUnits,
                Is.EqualTo(40L));
            var origin = result.Samples.Single(item => item.Sample.IsAtOrigin);
            Assert.That(origin.ShieldContacts.Single().Status, Is.EqualTo(BattleShieldContactStatus.Assessed));
            Assert.That(origin.ShieldContacts.Single().Protection.ChargeSpent, Is.EqualTo(absorbed * 3L));
            Assert.That(origin.ShieldContacts.Single().BoundaryContact.Contact.EntryPoint, Is.EqualTo(result.Plan.Geometry.Effect.Position));
            Assert.That(origin.Status, Is.EqualTo(BattleAreaSampleStatus.ResidualUnresolved));
            if (radius == 5)
            {
                var hullSample = result.Samples.Single(item => !item.Sample.IsAtOrigin);
                Assert.That(hullSample.Status, Is.EqualTo(BattleAreaSampleStatus.ResidualUnresolved));
                Assert.That(hullSample.BlockedContact, Is.Null);
                Assert.That(hullSample.ArmorAbsorbedUnits, Is.EqualTo(5L));
                var contact = hullSample.ArmorContacts.Single();
                Assert.That(contact.Geometry.Contact.Value.Kind, Is.EqualTo(BattleBoundaryContactKind.Touch));
                Assert.That(contact.Geometry.Contact.Value.EntryFraction, Is.EqualTo(1m));
                Assert.That(BattleArmorContactGeometryQuery.AssessExterior(_second.Participant, contact.ExteriorFace.Value,
                    result.Plan.Geometry.Effect.Position, hullSample.Sample.Position).Status,
                    Is.EqualTo(BattleArmorContactGeometryStatus.NonCrossingContact));
                Assert.That(contact.IncomingUnits, Is.EqualTo(hullSample.Sample.AllocatedUnits));
                Assert.That(defender.TryGetBaseArmor(contact.ExteriorFace.Value, out var armor), Is.True);
                Assert.That(armor.CurrentIntegrity, Is.EqualTo(95L));
            }
            var impact = phase.DeliveryImpactResolutions.Single();
            Assert.That(phase.DirectFlightSteps.Single().ImpactResolution, Is.SameAs(impact));
            Assert.That(result.Plan.Geometry, Is.SameAs(phase.AreaEffectGeometries.Single()));
            Assert.That(result.Plan.Geometry.Effect, Is.SameAs(impact.ReleasedAreaEffect));
            Assert.That(phase.InteriorAreaProtectionResolutions, Is.Empty);
            Assert.That(_battle.LastAreaProtectionResolutions, Is.SameAs(phase.AreaProtectionResolutions));
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(_battle.LastAreaProtectionResolutions, Is.SameAs(phase.AreaProtectionResolutions));
            var next = ResolveFire();
            Assert.That(next.IsSuccess, Is.True);
            Assert.That(next.DeliveryImpactResolutions, Is.Empty);
            Assert.That(next.ReleasedAreaEffects, Is.Empty);
            Assert.That(next.AreaProtectionResolutions, Is.Empty);
            Assert.That(phase.DeliveryImpactResolutions.Single(), Is.SameAs(impact));
            Assert.That(phase.AreaProtectionResolutions.Single(), Is.SameAs(result));
            Assert.That(result.AbsorbedUnits, Is.EqualTo(absorbed + armorAbsorbed));
        }

        [TestCase(12L, false)]
        [TestCase(400L, true)]
        public void AreaPartitionReceivesOnlySurvivingHullResidual(long explosive, bool reachesPartition)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 193m, 190m,
                    releasesPayloadOnShieldContact: true),
                impactProfile: new WeaponImpactProfile(20L, explosive, 0L, 16m),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.area.hull", 1000L, 5L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.area.partition", 1000L, 3L, 3L, 1)), Is.True);
            var shield = Install(defender, 2, new ShieldModuleFeatureDefinition(
                new ShieldFieldDefinition(100, 10, 1, 3, 1), true, null, 1, 10));
            StartPlanning(actionPhaseCount: 5);
            Assert.That(_battle.TryRequestShieldConfiguration(_battle.CurrentTime, _second.Participant.Id,
                shield.Id, ShieldCoverageMode.Global, null), Is.True);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(284m, 5m)), phase: 3)));
            Assert.That(ResolveFire().IsSuccess, Is.True);
            Assert.That(ResolveFire().IsSuccess, Is.True);
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var area = phase.AreaProtectionResolutions.Single();
            var sample = area.Samples.Single(item => item.Sample.Candidates.Any(candidate =>
                candidate.Kind == BattleAreaCandidateKind.Partition));
            Assert.That(sample.ArmorContacts.Any(item => item.Partition.HasValue), Is.EqualTo(reachesPartition));
            Assert.That(sample.ArmorContacts.First().ExteriorFace.HasValue, Is.True);
            if (!reachesPartition)
                Assert.That(sample.Status, Is.EqualTo(BattleAreaSampleStatus.Absorbed));
            if (reachesPartition)
            {
                var hull = sample.ArmorContacts[0];
                var partition = sample.ArmorContacts[1];
                Assert.That(hull.ExteriorFace.HasValue, Is.True);
                Assert.That(partition.Partition.HasValue, Is.True);
                Assert.That(partition.IncomingUnits, Is.EqualTo(hull.ResidualUnits.Value));
                Assert.That(partition.Geometry.Contact.Value.EntryFraction, Is.EqualTo(1m));
                Assert.That(partition.ResidualUnits.Value, Is.EqualTo(partition.IncomingUnits - 3L));
            }
            Assert.That(area.ShieldAbsorbedUnits + area.ArmorAbsorbedUnits + area.UnresolvedUnits, Is.EqualTo(explosive));
            Assert.That(ResolveFire().AreaProtectionResolutions, Is.Empty);
        }

        [Test]
        public void ExplosiveRadiusIsExplicitAndIndependentOfUnits()
        {
            Assert.That(new WeaponImpactProfile(1L, 40L, 0L).ExplosiveRadius, Is.Null);
            Assert.That(new WeaponImpactProfile(1L, 40L, 0L, 5m).ExplosiveRadius, Is.EqualTo(5m));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponImpactProfile(1L, 40L, 0L, 0m));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponImpactProfile(1L, 40L, 0L, -1m));
            Assert.Throws<ArgumentException>(() => new WeaponImpactProfile(1L, 0L, 0L, 5m));
        }

        [TestCase(190, 20L, 0L, 0)]
        [TestCase(190, 20L, 20L, 4)]
        [TestCase(100, 20L, 20L, 5)]
        [TestCase(190, 0L, 20L, 5)]
        [TestCase(190, 20L, 20L, 16)]
        public void ActualShieldContactReleasesAreaEffectExactlyOnce(int travel, long kinetic, long thermal, int radius)
        {
            var delivery = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 193m, travel,
                releasesPayloadOnShieldContact: true);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: delivery, impactProfile: new WeaponImpactProfile(kinetic, 40L, thermal,
                    radius == 0 ? (decimal?)null : radius),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.release.base", 100L, 5L, 5L, 1)), Is.True);
            var shield = Install(defender, 2, new ShieldModuleFeatureDefinition(
                new ShieldFieldDefinition(100, 10, 1, 3, 1), true, null, 1, 10));
            StartPlanning(actionPhaseCount: 5);
            Assert.That(_battle.TryRequestShieldConfiguration(_battle.CurrentTime, _second.Participant.Id,
                shield.Id, ShieldCoverageMode.Global, null), Is.True);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(284m, 5m)), phase: 3)));
            Assert.That(ResolveFire().IsSuccess, Is.True);
            Assert.That(ResolveFire().IsSuccess, Is.True);
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(10L));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            if (travel == 100)
            {
                Assert.That(phase.ReleasedAreaEffects, Is.Empty);
                Assert.That(phase.AreaEffectGeometries, Is.Empty);
                Assert.That(phase.AreaPropagationPlans, Is.Empty);
                var flight = phase.DirectFlightSteps.Single();
                Assert.That(flight.IsActive, Is.True);
                Assert.That(flight.After.RemainingImpact.ExplosiveUnits, Is.EqualTo(40L));
                Assert.That(flight.ImpactResolution.RemainingExplosiveUnits, Is.EqualTo(40L));
                time = _battle.CurrentTime;
                phase = ResolveFire();
                Assert.That(phase.IsSuccess, Is.True);
                Assert.That(phase.DirectFlightSteps.Single().Segment.ImpactBefore, Is.SameAs(flight.After.RemainingImpact));
            }
            var step = phase.DirectFlightSteps.Single();
            var result = step.ImpactResolution;
            var path = result.DirectedComponents;
            Assert.That(path.Status, Is.EqualTo(BattleDirectedPathStatus.PayloadReleased));
            Assert.That(path.Entries.Count, Is.EqualTo(1));
            var reaction = path.Entries.Single().ShieldReaction;
            Assert.That(reaction.Contact.Status, Is.EqualTo(BattleShieldContactStatus.Assessed));
            Assert.That(reaction.Contact.Kind, Is.EqualTo(kinetic > 0L ? ArmorDirectedImpactKind.Kinetic : ArmorDirectedImpactKind.Thermal));
            Assert.That(reaction.Contact.Protection.ChargeSpent, Is.GreaterThan(0L));
            Assert.That(path.ResidualKineticUnits, Is.Zero);
            Assert.That(path.ResidualThermalUnits, Is.Zero);
            Assert.That(result.RemainingExplosiveUnits, Is.Zero);
            var effect = phase.ReleasedAreaEffects.Single();
            Assert.That(result.ReleasedAreaEffect, Is.SameAs(effect));
            Assert.That(effect.Trigger, Is.SameAs(path.ReleasedPayload));
            Assert.That(effect.Segment, Is.SameAs(step.Segment));
            Assert.That(effect.Launch, Is.SameAs(_battle.FireJournal.Single()));
            Assert.That(effect.ExplosiveUnits, Is.EqualTo(40L));
            Assert.That(effect.Position, Is.EqualTo(result.ResolvedEnd.Value));
            Assert.That(effect.Position.X, Is.EqualTo(275m));
            var proposedVolumes = BattleInteriorVolumeQuery.Assess(_second.Participant,
                result.Order.Geometry.Start, result.Order.Geometry.End);
            Assert.That(proposedVolumes.Contacts.Any(item => item.Kind == BattleInteriorContactKind.InteriorSpan), Is.True);
            var access = BattleInteriorEntryQuery.Assess(proposedVolumes, result);
            Assert.That(access.Status, Is.EqualTo(BattleInteriorEntryStatus.Assessed));
            Assert.That(access.Entries, Is.Empty);
            var area = phase.AreaEffectGeometries.Single();
            Assert.That(area.Effect, Is.SameAs(effect));
            Assert.That(_battle.LastAreaEffectGeometries, Is.SameAs(phase.AreaEffectGeometries));
            var plan = phase.AreaPropagationPlans.Single();
            Assert.That(plan.Geometry, Is.SameAs(area));
            Assert.That(_battle.LastAreaPropagationPlans, Is.SameAs(phase.AreaPropagationPlans));
            Assert.That(plan.AssignedUnits + plan.UnassignedUnits, Is.EqualTo(effect.ExplosiveUnits));
            if (radius == 0)
            {
                Assert.That(effect.Radius, Is.Null);
                Assert.That(area.Status, Is.EqualTo(BattleAreaGeometryStatus.RadiusMissing));
                Assert.That(area.Candidates, Is.Empty);
                Assert.That(plan.Status, Is.EqualTo(BattleAreaPropagationStatus.RadiusMissing));
                Assert.That(plan.Samples, Is.Empty);
                Assert.That(plan.UnassignedUnits, Is.EqualTo(40L));
            }
            else
            {
                Assert.That(effect.Radius, Is.EqualTo((decimal)radius));
                Assert.That(area.IsComplete, Is.True);
                Assert.That(area.UnresolvedParticipantIds, Is.Empty);
                Assert.That(area.Candidates.All(item => item.ParticipantId == _second.Participant.Id), Is.True);
                Assert.That(plan.Status, Is.EqualTo(BattleAreaPropagationStatus.Planned));
                Assert.That(plan.Samples.Count, Is.EqualTo(area.Candidates.Select(item => item.ClosestPoint).Distinct().Count()));
                CollectionAssert.AreEquivalent(area.Candidates, plan.Samples.SelectMany(item => item.Candidates));
                Assert.That(plan.Samples.Sum(item => item.AllocatedUnits), Is.EqualTo(plan.AssignedUnits));
                var origin = plan.Samples.Single(item => item.IsAtOrigin);
                Assert.That(origin.Position, Is.EqualTo(effect.Position));
                Assert.That(origin.PathOrder, Is.Null);
                foreach (var sample in plan.Samples.Where(item => !item.IsAtOrigin))
                {
                    Assert.That(sample.PathOrder.Geometry.Segment, Is.Null);
                    Assert.That(sample.PathOrder.Geometry.Start, Is.EqualTo(effect.Position));
                    Assert.That(sample.PathOrder.Geometry.End, Is.EqualTo(sample.Position));
                }
                var field = area.Candidates.First(item => item.ShieldModuleId == shield.Id);
                Assert.That(field.Kind, Is.EqualTo(BattleAreaCandidateKind.ShieldBoundary));
                Assert.That(field.Distance, Is.Zero);
                Assert.That(field.ClosestPoint, Is.EqualTo(effect.Position));
                var hullCandidates = area.Candidates.Where(item => item.Kind == BattleAreaCandidateKind.HullFace).ToArray();
                Assert.That(hullCandidates.Length > 0, Is.EqualTo(radius >= 5));
                if (radius >= 5)
                    Assert.That(hullCandidates.Min(item => item.Distance), Is.EqualTo(5d));
                var partitions = area.Candidates.Where(item => item.Kind == BattleAreaCandidateKind.Partition).ToArray();
                Assert.That(partitions.Length > 0, Is.EqualTo(radius >= 16));
                if (radius >= 16)
                    Assert.That(partitions.Min(item => item.Distance), Is.EqualTo(15d));
                Assert.That(area.Candidates.All(item => item.Distance <= radius), Is.True);

                // The same pure query may see a small unit at the area center,
                // independently of the original launch target and source side.
                var nearby = new BattleParticipant(Guid.NewGuid(), _first.Participant.SideId, "Nearby unit",
                    new BattlePosition(effect.Position.X, effect.Position.Y - 1m),
                    new BattleGeometry(2m, 2m, BattleFacing.Right));
                var unknown = new BattleParticipant(Guid.NewGuid(), _first.Participant.SideId, "Unknown unit", default);
                var diagnostic = BattleAreaGeometryQuery.Assess(new BattleSpace(new[] { nearby, unknown }), effect);
                Assert.That(diagnostic.Status, Is.EqualTo(BattleAreaGeometryStatus.GeometryUnavailable));
                Assert.That(diagnostic.UnresolvedParticipantIds.Single(), Is.EqualTo(unknown.Id));
                var candidate = diagnostic.Candidates.Single();
                Assert.That(candidate.ParticipantId, Is.EqualTo(nearby.Id));
                Assert.That(candidate.Kind, Is.EqualTo(BattleAreaCandidateKind.SmallParticipantEnvelope));
                Assert.That(candidate.Distance, Is.Zero);
                var incomplete = BattleAreaPropagationQuery.Assess(new BattleSpace(new[] { nearby, unknown }), diagnostic);
                Assert.That(incomplete.Status, Is.EqualTo(BattleAreaPropagationStatus.GeometryUnavailable));
                Assert.That(incomplete.Samples, Is.Empty);
                Assert.That(incomplete.UnassignedUnits, Is.EqualTo(40L));

                // Two coincident candidates share one sample; three distinct
                // points divide 40 units into 13 each and retain one unit.
                BattleParticipant SmallAt(decimal x) => new BattleParticipant(Guid.NewGuid(),
                    _first.Participant.SideId, "Sample unit", new BattlePosition(effect.Position.X + x,
                        effect.Position.Y - 1m), new BattleGeometry(2m, 2m, BattleFacing.Right));
                var far = SmallAt(100m);
                var sampleSpace = new BattleSpace(new[] { nearby, SmallAt(0m), SmallAt(2m), SmallAt(3m), far });
                var sampleGeometry = BattleAreaGeometryQuery.Assess(sampleSpace, effect);
                var samplePlan = BattleAreaPropagationQuery.Assess(sampleSpace, sampleGeometry);
                Assert.That(samplePlan.Status, Is.EqualTo(BattleAreaPropagationStatus.Planned));
                Assert.That(samplePlan.Samples.Count, Is.EqualTo(3));
                Assert.That(samplePlan.Samples.Single(item => item.IsAtOrigin).Candidates.Count, Is.EqualTo(2));
                Assert.That(samplePlan.Samples.All(item => item.AllocatedUnits == 13L), Is.True);
                Assert.That(samplePlan.AssignedUnits, Is.EqualTo(39L));
                Assert.That(samplePlan.UnassignedUnits, Is.EqualTo(1L));
                var farSpace = new BattleSpace(new[] { far });
                var empty = BattleAreaPropagationQuery.Assess(farSpace, sampleGeometry);
                Assert.That(empty.Status, Is.EqualTo(BattleAreaPropagationStatus.NoCandidates));
                Assert.That(empty.Samples, Is.Empty);
                Assert.That(empty.UnassignedUnits, Is.EqualTo(40L));
                Assert.That(empty.Geometry.Effect, Is.SameAs(effect));
                Assert.That(empty.Geometry.Candidates, Is.Empty);

                // Same participant ids do not mean the same spatial pose.
                var movedSpace = new BattleSpace(sampleSpace.Participants.Select(item =>
                    new BattleParticipant(item.Id, item.SideId, item.Name,
                        new BattlePosition(item.Position.X + 100m, item.Position.Y), item.Geometry)));
                var movedPlan = BattleAreaPropagationQuery.Assess(movedSpace, sampleGeometry);
                Assert.That(movedPlan.Status, Is.EqualTo(BattleAreaPropagationStatus.NoCandidates));
                Assert.That(movedPlan.UnassignedUnits, Is.EqualTo(40L));
                Assert.That(movedPlan.Geometry.Candidates, Is.Empty);

                // Equivalent independently constructed poses must still agree.
                var equivalent = new BattleSpace(sampleSpace.Participants.Select(item =>
                    new BattleParticipant(item.Id, item.SideId, item.Name, item.Position, item.Geometry)));
                var repeated = BattleAreaPropagationQuery.Assess(equivalent, sampleGeometry);
                var direct = BattleAreaPropagationQuery.AssessEffect(equivalent, effect);
                foreach (var current in new[] { repeated, direct })
                {
                    Assert.That(current.Status, Is.EqualTo(samplePlan.Status));
                    Assert.That(current.AssignedUnits, Is.EqualTo(samplePlan.AssignedUnits));
                    Assert.That(current.UnassignedUnits, Is.EqualTo(samplePlan.UnassignedUnits));
                    CollectionAssert.AreEqual(samplePlan.Samples.Select(item => item.Position),
                        current.Samples.Select(item => item.Position));
                    for (int i = 0; i < current.Samples.Count; i++)
                    {
                        var expected = samplePlan.Samples[i];
                        var actual = current.Samples[i];
                        Assert.That(actual.AllocatedUnits, Is.EqualTo(expected.AllocatedUnits));
                        CollectionAssert.AreEqual(expected.Candidates.Select(item => item.ParticipantId),
                            actual.Candidates.Select(item => item.ParticipantId));
                        if (expected.IsAtOrigin)
                            Assert.That(actual.PathOrder, Is.Null);
                        else
                        {
                            Assert.That(actual.PathOrder.Status, Is.EqualTo(expected.PathOrder.Status));
                            CollectionAssert.AreEqual(expected.PathOrder.OrderedPrefix.Select(item =>
                                (item.ParticipantId, item.EntryFraction, item.ExitFraction)),
                                actual.PathOrder.OrderedPrefix.Select(item =>
                                    (item.ParticipantId, item.EntryFraction, item.ExitFraction)));
                        }
                    }
                }
                var nowIncomplete = BattleAreaPropagationQuery.Assess(new BattleSpace(new[] { nearby, unknown }), sampleGeometry);
                Assert.That(nowIncomplete.Status, Is.EqualTo(BattleAreaPropagationStatus.GeometryUnavailable));
                Assert.That(nowIncomplete.UnassignedUnits, Is.EqualTo(40L));
                Assert.That(nowIncomplete.Samples, Is.Empty);
                Assert.That(BattleAreaPropagationQuery.Assess(sampleSpace, diagnostic).Status,
                    Is.EqualTo(BattleAreaPropagationStatus.Planned));

                if (radius == 4)
                {
                    // A standalone layout can change even under the same BattleSpace reference.
                    // The area starts on the partition between two empty cells.
                    var layout = new Bastion(Guid.NewGuid(), "Mutable layout", 2, 1);
                    var layoutParticipant = BattleParticipant.FromBastion(layout, nearby.SideId,
                        new BattlePosition(effect.Position.X, effect.Position.Y - 5m),
                        new BattleGeometry(20m, 10m, BattleFacing.Right));
                    var layoutSpace = new BattleSpace(new[] { layoutParticipant });
                    var oldLayout = BattleAreaGeometryQuery.Assess(layoutSpace, effect);
                    Assert.That(oldLayout.Candidates.Single().Kind, Is.EqualTo(BattleAreaCandidateKind.Partition));
                    var original = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
                    var merged = new ModuleDefinition("test.area.merged", "test.area.merged", original.Category, original.Type,
                        new GridSize(2, 1), original.MassKg, original.Cost, original.MaxDurability,
                        original.DamagedDurabilityThreshold, original.CriticalDurabilityThreshold, 0, 0, 0,
                        original.CrewRequirement, Array.Empty<IModuleFeatureDefinition>());
                    Assert.That(layout.TryInstallModule(merged, new GridPosition(0, 0)).IsSuccess, Is.True);
                    var changed = BattleAreaPropagationQuery.Assess(layoutSpace, oldLayout);
                    Assert.That(changed.Status, Is.EqualTo(BattleAreaPropagationStatus.NoCandidates));
                    Assert.That(changed.UnassignedUnits, Is.EqualTo(40L));
                    Assert.That(oldLayout.Candidates.Single().Kind, Is.EqualTo(BattleAreaCandidateKind.Partition));
                }
                Assert.That(sampleGeometry.Candidates.Count, Is.EqualTo(4));
                Assert.That(samplePlan.AssignedUnits, Is.EqualTo(39L));
                Assert.That(_battle.LastAreaPropagationPlans, Is.SameAs(phase.AreaPropagationPlans));
                var shieldBeforePreview = shield.Shield;
                var budgetSpent = _first.Budget.TotalSpentEnergyUnits;
                var previewTime = _battle.CurrentTime;
                var previewJournal = _battle.FireJournal;
                BattleAreaPropagationQuery.Assess(_battle.Space, area);
                BattleAreaPropagationQuery.AssessEffect(_battle.Space, effect);
                Assert.That(shield.Shield, Is.SameAs(shieldBeforePreview));
                Assert.That(_first.Budget.TotalSpentEnergyUnits, Is.EqualTo(budgetSpent));
                Assert.That(_battle.CurrentTime, Is.SameAs(previewTime));
                Assert.That(_battle.FireJournal, Is.SameAs(previewJournal));
            }
            Assert.That(step.After.Position, Is.EqualTo(effect.Position));
            Assert.That(step.After.RemainingImpact.IsDepleted, Is.True);
            Assert.That(step.IsActive, Is.False);
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            var hull = result.Order.OrderedPrefix.Single(item => item.ParticipantId == _second.Participant.Id &&
                item.ProtectionContact?.BastionContact?.BoundaryContact?.ExteriorFace != null);
            var face = hull.ProtectionContact.BastionContact.BoundaryContact.ExteriorFace.Value;
            var areaProtection = phase.AreaProtectionResolutions.Single();
            long localLoss = areaProtection.Samples.SelectMany(item => item.ArmorContacts)
                .Where(item => item.ParticipantId == _second.Participant.Id && item.ExteriorFace.HasValue &&
                    item.ExteriorFace.Value.Equals(face))
                .SelectMany(item => item.Protection.Contacts)
                .Where(item => item.LayerKind == ArmorBoundaryLayerKind.BaseHull)
                .Sum(item => item.Contact.IntegrityLoss);
            Assert.That(defender.TryGetBaseArmor(face, out var armorAfter), Is.True);
            Assert.That(armorAfter.CurrentIntegrity, Is.EqualTo(100L - localLoss));
            if (radius < 5)
                Assert.That(localLoss, Is.Zero);
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(_battle.LastDeliveryImpactResolutions, Is.SameAs(phase.DeliveryImpactResolutions));
            var next = ResolveFire();
            Assert.That(next.IsSuccess, Is.True);
            Assert.That(next.ReleasedAreaEffects, Is.Empty);
            Assert.That(next.AreaEffectGeometries, Is.Empty);
            Assert.That(next.AreaPropagationPlans, Is.Empty);
            Assert.That(_battle.LastAreaPropagationPlans, Is.SameAs(next.AreaPropagationPlans));
            Assert.That(phase.AreaPropagationPlans.Single(), Is.SameAs(plan));
            Assert.That(_battle.LastAreaEffectGeometries, Is.SameAs(next.AreaEffectGeometries));
            Assert.That(phase.AreaEffectGeometries.Single(), Is.SameAs(area));
            Assert.That(next.DirectFlightSteps, Is.Empty);
            Assert.That(phase.ReleasedAreaEffects.Single(), Is.SameAs(effect));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        [TestCase(20L)]
        [TestCase(2L)]
        public void UnspentShieldPayloadIsNotReleasedByArmor(long kinetic)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 193m, 190m,
                    releasesPayloadOnShieldContact: true),
                impactProfile: new WeaponImpactProfile(kinetic, 40L, 0L),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.unreleased.base", 100L, 5L, 5L, 1)), Is.True);
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(284m, 5m)))));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var step = phase.DirectFlightSteps.Single();
            var result = step.ImpactResolution;
            Assert.That(result.DirectedPath.Status, Is.EqualTo(kinetic > 5L ? BattleDirectedPathStatus.Completed : BattleDirectedPathStatus.Stopped));
            Assert.That(result.DirectedPath.Entries.Single().Armor, Is.Not.Null);
            Assert.That(result.ReleasedAreaEffect, Is.Null);
            Assert.That(phase.ReleasedAreaEffects, Is.Empty);
            Assert.That(result.RemainingExplosiveUnits, Is.EqualTo(40L));
            Assert.That(step.After.RemainingImpact.ExplosiveUnits, Is.EqualTo(40L));
            Assert.That(step.IsActive, Is.EqualTo(kinetic > 5L));
            var next = ResolveFire();
            Assert.That(next.IsSuccess, Is.True);
            Assert.That(next.ReleasedAreaEffects, Is.Empty);
            if (kinetic > 5L)
                Assert.That(next.DirectFlightSteps.Single().After.RemainingImpact.ExplosiveUnits, Is.EqualTo(40L));
            else
                Assert.That(next.DirectFlightSteps, Is.Empty);
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
        }

        [TestCase(20L, 20L, true, true, 12L, 14L)]
        [TestCase(20L, 20L, true, false, 12L, 14L)]
        [TestCase(2L, 20L, false, true, 0L, 15L)]
        [TestCase(2L, 2L, false, true, 0L, 0L)]
        public void MixedDirectedComponentsResolveAtEachContact(long kinetic, long thermal, bool shielded,
            bool projectile, long remainingKinetic, long remainingThermal)
        {
            var delivery = projectile
                ? new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 193m, 190m)
                : new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 193m);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: delivery, impactProfile: new WeaponImpactProfile(kinetic, 0L, thermal),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.mixed.base", 100L, 5L, 5L, 1)), Is.True);
            ModuleInstance shield = null;
            if (shielded)
                shield = Install(defender, 2, new ShieldModuleFeatureDefinition(
                    new ShieldFieldDefinition(100, 10, 1, 3, 1), true, null, 1, 10));
            StartPlanning(actionPhaseCount: 4);
            if (shielded)
                Assert.That(_battle.TryRequestShieldConfiguration(_battle.CurrentTime, _second.Participant.Id,
                    shield.Id, ShieldCoverageMode.Global, null), Is.True);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(284m, 5m)), phase: 3)));
            Assert.That(ResolveFire().IsSuccess, Is.True);
            Assert.That(ResolveFire().IsSuccess, Is.True);
            if (shielded)
                Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(10L));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var impact = phase.DeliveryImpactResolutions.Single();
            Assert.That(impact.Status, Is.EqualTo(BattleDeliveryImpactStatus.DirectedPathProcessed));
            Assert.That(impact.DirectedPath, Is.Null);
            var path = impact.DirectedComponents;
            Assert.That(path.Order, Is.SameAs(phase.DeliveryContactOrders.Single()));
            Assert.That(path.IncomingKineticUnits, Is.EqualTo(kinetic));
            Assert.That(path.IncomingThermalUnits, Is.EqualTo(thermal));
            Assert.That(path.ResidualKineticUnits, Is.EqualTo(remainingKinetic));
            Assert.That(path.ResidualThermalUnits, Is.EqualTo(remainingThermal));
            bool stopped = remainingKinetic == 0L && remainingThermal == 0L;
            Assert.That(path.Status, Is.EqualTo(stopped ? BattleDirectedPathStatus.Stopped : BattleDirectedPathStatus.Completed));
            Assert.That(path.Entries.Count, Is.EqualTo(shielded ? 4 : 2));
            if (shielded)
            {
                Assert.That(path.Entries[0].ShieldReaction.Contact.Status, Is.EqualTo(BattleShieldContactStatus.Assessed));
                Assert.That(path.Entries[1].ShieldReaction.Contact.Status, Is.EqualTo(BattleShieldContactStatus.Assessed));
                Assert.That(path.Entries[0].Contact, Is.SameAs(path.Entries[1].Contact));
                Assert.That(path.Entries[0].Kind, Is.EqualTo(ArmorDirectedImpactKind.Kinetic));
                Assert.That(path.Entries[1].Kind, Is.EqualTo(ArmorDirectedImpactKind.Thermal));
                Assert.That(path.Entries[0].ResidualUnits, Is.EqualTo(17L));
                Assert.That(path.Entries[1].ResidualUnits, Is.EqualTo(19L));
                Assert.That(_second.Budget.ShieldChargingSpentEnergyUnits, Is.EqualTo(10L));
            }
            var kineticArmor = path.Entries[path.Entries.Count - 2];
            var thermalArmor = path.Entries.Last();
            Assert.That(kineticArmor.Kind, Is.EqualTo(ArmorDirectedImpactKind.Kinetic));
            Assert.That(thermalArmor.Kind, Is.EqualTo(ArmorDirectedImpactKind.Thermal));
            Assert.That(kineticArmor.Contact, Is.SameAs(thermalArmor.Contact));
            Assert.That(kineticArmor.Armor.IncomingUnits, Is.EqualTo(shielded ? 17L : kinetic));
            Assert.That(thermalArmor.Armor.IncomingUnits, Is.EqualTo(shielded ? 19L : thermal));
            var face = kineticArmor.Armor.ExteriorFace.Value;
            Assert.That(defender.TryGetBaseArmor(face, out var damaged), Is.True);
            Assert.That(damaged.CurrentIntegrity, Is.EqualTo(100L - Math.Min(kineticArmor.IncomingUnits, 5L) -
                Math.Min(thermalArmor.IncomingUnits, 5L)));
            var volumes = BattleInteriorVolumeQuery.Assess(_second.Participant,
                impact.Order.Geometry.Start, impact.Order.Geometry.End);
            var access = BattleInteriorEntryQuery.Assess(volumes, impact);
            Assert.That(access.Status, Is.EqualTo(BattleInteriorEntryStatus.Assessed));
            CollectionAssert.AreEqual(new[] { remainingKinetic, remainingThermal }.Where(units => units > 0L),
                access.Entries.Select(item => item.EnteringUnits));
            CollectionAssert.AreEqual(new[] { kineticArmor, thermalArmor }.Where(item => item.ResidualUnits > 0L),
                access.Entries.Select(item => item.Boundary));
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(_battle.LastDeliveryImpactResolutions, Is.SameAs(phase.DeliveryImpactResolutions));
            if (projectile)
            {
                var step = phase.DirectFlightSteps.Single();
                Assert.That(step.ImpactResolution, Is.SameAs(impact));
                Assert.That(step.After.RemainingImpact.KineticUnits, Is.EqualTo(remainingKinetic));
                Assert.That(step.After.RemainingImpact.ThermalUnits, Is.EqualTo(remainingThermal));
                Assert.That(step.IsActive, Is.EqualTo(!stopped));
                if (stopped)
                    Assert.That(impact.ResolvedEnd.Value.X, Is.EqualTo(280m));
                else
                    Assert.That(impact.ResolvedEnd, Is.EqualTo(step.Segment.End));
                var next = ResolveFire();
                Assert.That(next.IsSuccess, Is.True);
                if (stopped)
                    Assert.That(next.DirectFlightSteps, Is.Empty);
                else
                {
                    var continuation = next.DirectFlightSteps.Single();
                    Assert.That(continuation.Segment.ImpactBefore, Is.SameAs(step.After.RemainingImpact));
                    var nextPath = continuation.ImpactResolution.DirectedComponents;
                    Assert.That(nextPath.Entries, Is.Empty);
                    Assert.That(nextPath.IncomingKineticUnits, Is.EqualTo(remainingKinetic));
                    Assert.That(nextPath.IncomingThermalUnits, Is.EqualTo(remainingThermal));
                }
            }
            else
            {
                Assert.That(phase.InstantBeamSteps.Single().ImpactResolution, Is.SameAs(impact));
                Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            }
            Assert.That(defender.TryGetBaseArmor(face, out var unchanged), Is.True);
            Assert.That(unchanged.CurrentIntegrity, Is.EqualTo(damaged.CurrentIntegrity));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ExpandedGroupFreezesIndependentGameDirections(bool projectile)
        {
            const ulong seed = 123UL;
            var id = new Guid("00112233-4455-6677-8899-aabbccddeeff");
            var delivery = projectile
                ? new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 450m, 200m)
                : new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 450m);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: 3, deliveryProfile: delivery,
                impactProfile: new WeaponImpactProfile(2L, 0L, 0L),
                accuracyProfile: new WeaponAccuracyProfile(5m), exteriorWeapon: true);
            StartPlanning(actionPhaseCount: 5, randomSeed: seed);
            ConfirmFire(Entry(_first, Order(_first, id: id,
                aim: BattleAimTarget.AtWorldPoint(new BattlePosition(95m, 400m)))));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var launch = phase.FireExecutions.Single();
            var directions = launch.IndividualAimDirections;
            Assert.That(directions.Count, Is.EqualTo(3));
            Assert.That(directions[0], Is.SameAs(launch.AimDirection));
            Assert.That(directions.Select(item => item.ActualDegrees).Distinct().Count(), Is.EqualTo(3));
            var random = new BattleRandomSource(seed);
            var segments = phase.DeliveryImpactResolutions.Select(item => item.Order.Geometry.Segment).ToArray();
            Assert.That(segments.Length, Is.EqualTo(3));
            var origin = launch.Spatial.LaunchPosition.Value;
            for (int i = 0; i < directions.Count; i++)
            {
                var expected = (2d * random.SampleUnit(launch.Action.TurnNumber, launch.Action.ActionPhase,
                    launch.OrderId, BattleRandomSource.AimDeviationChannel, i) - 1d) * (double)launch.MaximumDeviationDegrees.Value;
                Assert.That(directions[i].SignedDeviationDegrees, Is.EqualTo(expected));
                Assert.That(segments[i].ImpactBefore.IndividualIndex, Is.EqualTo(i));
                Assert.That(segments[i].ImpactBefore.AimDirection, Is.SameAs(directions[i]));
                Assert.That(segments[i].Start, Is.EqualTo(origin));
                Assert.That(segments[i].End.Y, Is.GreaterThan(origin.Y));
                double actual = Math.Atan2((double)(segments[i].End.Y - origin.Y),
                    (double)(segments[i].End.X - origin.X)) * (180d / Math.PI);
                Assert.That(actual, Is.EqualTo(directions[i].ActualDegrees).Within(1e-8));
            }
            Assert.That(segments.Select(item => item.End).Distinct().Count(), Is.EqualTo(3));
            if (projectile)
            {
                var next = ResolveFire();
                Assert.That(next.IsSuccess, Is.True);
                Assert.That(next.DirectFlightSteps.Count, Is.EqualTo(3));
                for (int i = 0; i < directions.Count; i++)
                {
                    var step = next.DirectFlightSteps[i];
                    Assert.That(step.Segment.Start, Is.EqualTo(segments[i].End));
                    Assert.That(step.Segment.ImpactBefore.AimDirection, Is.SameAs(directions[i]));
                    Assert.That(step.After.RemainingImpact.IndividualIndex, Is.EqualTo(i));
                    Assert.That(step.After.TravelledDistance, Is.EqualTo(400m));
                }
            }
            else
                Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            Assert.That(_battle.FireJournal.Single(), Is.SameAs(launch));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(1997));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DirectedGroupResolvesIndividualImpactsAgainstFreshArmor(bool projectile)
        {
            var delivery = projectile
                ? new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 193m, 190m)
                : new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 193m);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: 3, deliveryProfile: delivery,
                impactProfile: new WeaponImpactProfile(2L, 0L, 0L),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.group.base", 3L, 2L, 2L, 1)), Is.True);
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(284m, 5m)))));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var launch = phase.FireExecutions.Single();
            Assert.That(launch.Action.RoundsSpent, Is.EqualTo(3));
            Assert.That(launch.Action.EnergySpent, Is.EqualTo(100L));
            Assert.That(_battle.FireJournal.Single(), Is.SameAs(launch));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(1997));
            var impacts = phase.DeliveryImpactResolutions;
            Assert.That(impacts.Count, Is.EqualTo(3));
            CollectionAssert.AreEqual(new int?[] { 0, 1, 2 },
                impacts.Select(item => item.Order.Geometry.Segment.ImpactBefore.IndividualIndex));
            Assert.That(impacts.All(item => item.Order.Geometry.Segment.ImpactBefore.CanResolveIndividually &&
                ReferenceEquals(item.Order.Geometry.Segment.Launch, launch) &&
                ReferenceEquals(item.Order.Geometry.Segment.ImpactBefore.Launch, launch)), Is.True);
            CollectionAssert.AreEqual(new[] { 0L, 0L, 2L },
                impacts.Select(item => item.DirectedPath.ResidualUnits.Value));
            CollectionAssert.AreEqual(new[] { BattleDirectedPathStatus.Stopped, BattleDirectedPathStatus.Stopped,
                BattleDirectedPathStatus.Completed }, impacts.Select(item => item.DirectedPath.Status));
            var face = impacts[0].DirectedPath.Entries.Single().Armor.ExteriorFace.Value;
            Assert.That(defender.TryGetBaseArmor(face, out var destroyed), Is.True);
            Assert.That(destroyed.CurrentIntegrity, Is.Zero);
            var access = impacts.Select(item => BattleInteriorEntryQuery.Assess(
                BattleInteriorVolumeQuery.Assess(_second.Participant, item.Order.Geometry.Start, item.Order.Geometry.End), item)).ToArray();
            CollectionAssert.AreEqual(new[] { 0, 0, 1 }, access.Select(item => item.Entries.Count));
            Assert.That(access.All(item => item.Status == BattleInteriorEntryStatus.Assessed), Is.True);
            var throughDestroyedLayer = access[2].Entries.Single();
            Assert.That(throughDestroyedLayer.EnteringUnits, Is.EqualTo(2L));
            Assert.That(throughDestroyedLayer.PenetratedResistance, Is.False);
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(_battle.LastDeliveryImpactResolutions, Is.SameAs(impacts));
            if (projectile)
            {
                Assert.That(phase.DirectFlightSteps.Count, Is.EqualTo(3));
                Assert.That(phase.DirectFlightSteps.Take(2).All(item => !item.IsActive && item.After.IsTerminatedByImpact), Is.True);
                var survivor = _battle.ActiveDirectFlights.Single();
                Assert.That(survivor.RemainingImpact.IndividualIndex, Is.EqualTo(2));
                Assert.That(survivor.RemainingImpact.KineticUnits, Is.EqualTo(2L));
                var next = ResolveFire();
                Assert.That(next.IsSuccess, Is.True);
                var continued = next.DirectFlightSteps.Single();
                Assert.That(continued.Segment.ImpactBefore, Is.SameAs(survivor.RemainingImpact));
                Assert.That(continued.After.RemainingImpact.IndividualIndex, Is.EqualTo(2));
                Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            }
            else
            {
                Assert.That(phase.InstantBeamSteps.Count, Is.EqualTo(3));
                Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            }
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        [TestCase(190, 2L, 3)]
        [TestCase(100, 2L, 3)]
        [TestCase(190, 10L, 1)]
        public void GroupedShieldPayloadsReleaseIndependently(int travel, long thermal, int releaseCount)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: 3,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 193m, travel,
                    releasesPayloadOnShieldContact: true),
                impactProfile: new WeaponImpactProfile(0L, 40L, thermal, 4m),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.group.payload", 100L, 5L, 5L, 1)), Is.True);
            var shield = Install(defender, 2, new ShieldModuleFeatureDefinition(
                new ShieldFieldDefinition(100, 10, 1, 3, 1), true, null, 1, 10));
            StartPlanning(actionPhaseCount: 5);
            Assert.That(_battle.TryRequestShieldConfiguration(_battle.CurrentTime, _second.Participant.Id,
                shield.Id, ShieldCoverageMode.Global, null), Is.True);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(284m, 5m)), phase: 3)));
            Assert.That(ResolveFire().IsSuccess, Is.True);
            Assert.That(ResolveFire().IsSuccess, Is.True);
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(10L));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var launch = phase.FireExecutions.Single();
            Assert.That(launch.Action.RoundsSpent, Is.EqualTo(3));
            Assert.That(launch.Action.EnergySpent, Is.EqualTo(100L));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(1997));
            if (travel == 100)
            {
                Assert.That(phase.ReleasedAreaEffects, Is.Empty);
                var pending = _battle.ActiveDirectFlights.ToArray();
                Assert.That(pending.Length, Is.EqualTo(3));
                Assert.That(pending.All(item => item.RemainingImpact.ExplosiveUnits == 40L), Is.True);
                time = _battle.CurrentTime;
                phase = ResolveFire();
                Assert.That(phase.IsSuccess, Is.True);
                CollectionAssert.AreEqual(pending.Select(item => item.RemainingImpact),
                    phase.DirectFlightSteps.Select(item => item.Segment.ImpactBefore));
            }
            var steps = phase.DirectFlightSteps;
            CollectionAssert.AreEqual(new int?[] { 0, 1, 2 }, steps.Select(item => item.Segment.ImpactBefore.IndividualIndex));
            Assert.That(steps.All(item => ReferenceEquals(item.Launch, launch)), Is.True);
            var effects = phase.ReleasedAreaEffects;
            Assert.That(effects.Count, Is.EqualTo(releaseCount));
            CollectionAssert.AreEqual(Enumerable.Range(0, releaseCount), effects.Select(item => item.IndividualIndex));
            Assert.That(effects.All(item => ReferenceEquals(item.Launch, launch) && item.ExplosiveUnits == 40L), Is.True);
            Assert.That(effects.Select(item => item.Segment).Distinct().Count(), Is.EqualTo(releaseCount));
            for (int i = 0; i < releaseCount; i++)
            {
                var step = steps[i];
                Assert.That(step.ImpactResolution.ReleasedAreaEffect, Is.SameAs(effects[i]));
                Assert.That(step.After.RemainingImpact.IsDepleted, Is.True);
                Assert.That(step.IsActive, Is.False);
                Assert.That(step.After.Position, Is.EqualTo(effects[i].Position));
            }
            var areas = phase.AreaProtectionResolutions;
            CollectionAssert.AreEqual(effects, areas.Select(item => item.Plan.Geometry.Effect));
            Assert.That(areas.All(item => item.AbsorbedUnits + item.UnresolvedUnits == 40L), Is.True);
            long expectedAbsorbed = travel == 100 ? 4L : releaseCount == 3 ? 1L : 0L;
            Assert.That(areas.Sum(item => item.ShieldAbsorbedUnits), Is.EqualTo(expectedAbsorbed));
            if (releaseCount == 1)
            {
                Assert.That(steps.Skip(1).All(item => item.IsActive &&
                    item.After.RemainingImpact.ExplosiveUnits == 40L &&
                    item.ImpactResolution.ReleasedAreaEffect == null), Is.True);
                Assert.That(steps.Skip(1).All(item => item.ImpactResolution.DirectedPath.Entries[0]
                    .ShieldReaction.Contact.Status == BattleShieldContactStatus.Inactive), Is.True);
            }
            Assert.That(_battle.ActiveDirectFlights.Count, Is.EqualTo(3 - releaseCount));
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(_battle.LastAreaProtectionResolutions, Is.SameAs(areas));
            var next = ResolveFire();
            Assert.That(next.IsSuccess, Is.True);
            Assert.That(next.ReleasedAreaEffects, Is.Empty);
            Assert.That(next.AreaProtectionResolutions, Is.Empty);
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            Assert.That(_battle.FireJournal.Single(), Is.SameAs(launch));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(1997));
        }

        [TestCase(257, 0L)]
        [TestCase(3, 10L)]
        public void UnsupportedDirectedGroupsRemainExplicitAggregates(int rounds, long explosive)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: rounds,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 193m, 190m),
                impactProfile: new WeaponImpactProfile(2L, explosive, 0L),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.group.unsupported", 100L, 2L, 2L, 1)), Is.True);
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(284m, 5m)))));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var result = phase.DeliveryImpactResolutions.Single();
            Assert.That(result.Status, Is.EqualTo(BattleDeliveryImpactStatus.GroupedImpactUnsupported));
            Assert.That(result.Order.Geometry.Segment.ImpactBefore.RepresentedImpactCount, Is.EqualTo(rounds));
            Assert.That(result.Order.Geometry.Segment.ImpactBefore.IndividualIndex, Is.Null);
            Assert.That(result.DirectedComponents, Is.Null);
            Assert.That(phase.FireExecutions.Single().Action.RoundsSpent, Is.EqualTo(rounds));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(2000 - rounds));
        }

        [TestCase(1, 0L)]
        [TestCase(3, 0L)]
        [TestCase(3, 10L)]
        public void UnsupportedInteriorPayloadProfileDoesNotFallBackToDirectedDamage(int rounds, long explosive)
        {
            var delivery = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 193m, 190m,
                releasesPayloadOnInteriorEntry: true);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: rounds, deliveryProfile: delivery,
                impactProfile: new WeaponImpactProfile(2L, explosive, 0L),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.pending.interior", 100L, 5L, 5L, 1)), Is.True);
            var face = new BastionHullFace(new GridPosition(3, 0), GridDirection.Right);
            Assert.That(defender.TryGetBaseArmor(face, out var before), Is.True);
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(284m, 5m)))));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var launch = phase.FireExecutions.Single();
            Assert.That(launch.Action.DeliveryProfile, Is.SameAs(delivery));
            Assert.That(launch.Action.DeliveryProfile.ReleasesPayloadOnInteriorEntry, Is.True);
            Assert.That(launch.Action.DeliveryProfile.ReleasesPayloadOnShieldContact, Is.False);
            var result = phase.DeliveryImpactResolutions.Single();
            Assert.That(result.Status, Is.EqualTo(rounds == 1 ? BattleDeliveryImpactStatus.ComponentsUnsupported :
                BattleDeliveryImpactStatus.GroupedImpactUnsupported));
            Assert.That(result.DirectedComponents, Is.Null);
            Assert.That(phase.ReleasedAreaEffects, Is.Empty);
            Assert.That(phase.InteriorEntryAssessments, Is.Empty);
            Assert.That(defender.TryGetBaseArmor(face, out var after), Is.True);
            Assert.That(after.CurrentIntegrity, Is.EqualTo(before.CurrentIntegrity));
            Assert.That(launch.Action.RoundsSpent, Is.EqualTo(rounds));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(2000 - rounds));
        }

        [Test]
        public void ActualDirectedProjectileStoppedByArmorDoesNotAdvanceAgain()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 193m, 190m),
                impactProfile: new WeaponImpactProfile(2, 0, 0), accuracyProfile: new WeaponAccuracyProfile(0m),
                exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.delivery.stop", 100L, 5L, 5L, 1)), Is.True);
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(284m, 5m)))));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var step = phase.DirectFlightSteps.Single();
            Assert.That(step.ImpactResolution.DirectedPath.Status, Is.EqualTo(BattleDirectedPathStatus.Stopped));
            Assert.That(step.ImpactResolution.DirectedPath.Entries.Count, Is.EqualTo(1));
            Assert.That(step.After.RemainingImpact.IsDepleted, Is.True);
            var impact = step.ImpactResolution;
            var crossing = impact.DirectedPath.Entries.Single().Contact.ProtectionContact.BastionContact.BoundaryContact.Contact;
            Assert.That(impact.ResolvedEnd, Is.EqualTo(crossing.EntryPoint));
            Assert.That(impact.ResolvedEndFraction, Is.EqualTo(crossing.EntryFraction));
            Assert.That(step.After.Position, Is.EqualTo(crossing.EntryPoint));
            Assert.That(step.After.Position.X, Is.EqualTo(280m));
            Assert.That(step.After.Position, Is.Not.EqualTo(step.Segment.End));
            Assert.That(step.After.TravelledDistance, Is.EqualTo(190m * crossing.EntryFraction));
            Assert.That(step.After.HasResolvedPosition, Is.True);
            Assert.That(step.After.IsTerminatedByImpact, Is.True);
            Assert.That(step.After.Advance(out var unchanged), Is.EqualTo(BattleDirectFlightAdvanceStatus.ImpactTerminated));
            Assert.That(unchanged, Is.SameAs(step.After));
            Assert.That(step.After.IsExhausted, Is.False);
            Assert.That(step.IsActive, Is.False);
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            var next = ResolveFire();
            Assert.That(next.IsSuccess, Is.True);
            Assert.That(next.DirectFlightSteps, Is.Empty);
            Assert.That(next.DeliveryImpactResolutions, Is.Empty);
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        [Test]
        public void ActualDirectedProjectileWithUnclassifiedSourceHasNoResolvedEndpoint()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 450m, 200m),
                impactProfile: new WeaponImpactProfile(2, 0, 0), accuracyProfile: new WeaponAccuracyProfile(0m));
            StartPlanning();
            ConfirmFire(Entry(_first));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var step = phase.DirectFlightSteps.Single();
            var impact = step.ImpactResolution;
            Assert.That(impact.DirectedPath.Status, Is.EqualTo(BattleDirectedPathStatus.ContactOrderUnavailable));
            Assert.That(impact.DirectedPath.Entries, Is.Empty);
            Assert.That(impact.ResolvedEnd, Is.Null);
            Assert.That(impact.ResolvedEndFraction, Is.Null);
            var volumes = BattleInteriorVolumeQuery.Assess(_second.Participant,
                impact.Order.Geometry.Start, impact.Order.Geometry.End);
            var access = BattleInteriorEntryQuery.Assess(volumes, impact);
            Assert.That(access.Status, Is.EqualTo(BattleInteriorEntryStatus.ImpactUnavailable));
            Assert.That(access.Entries, Is.Empty);
            Assert.That(step.After.HasResolvedPosition, Is.False);
            Assert.That(step.After.IsTerminatedByImpact, Is.True);
            Assert.That(step.After.IsExhausted, Is.False);
            Assert.That(step.After.Advance(out var unchanged), Is.EqualTo(BattleDirectFlightAdvanceStatus.ImpactTerminated));
            Assert.That(unchanged, Is.SameAs(step.After));
            Assert.That(step.IsActive, Is.False);
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            Assert.That(ResolveFire().DirectFlightSteps, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ActualDirectedBeamStopsAtResolvedProtection(bool shielded)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 193m),
                impactProfile: new WeaponImpactProfile(0, 0, 2), accuracyProfile: new WeaponAccuracyProfile(0m),
                exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.beam.stop", 100L, 5L, 5L, 1)), Is.True);
            if (shielded)
                Install(defender, 2, new ShieldModuleFeatureDefinition(
                    new ShieldFieldDefinition(100, 10, 1, 3, 1), true, null, 1, 10));
            StartPlanning(actionPhaseCount: 4);
            if (shielded)
            {
                var shield = defender.Modules.Single(item => item.Shield != null);
                Assert.That(_battle.TryRequestShieldConfiguration(_battle.CurrentTime, _second.Participant.Id,
                    shield.Id, ShieldCoverageMode.Global, null), Is.True);
            }
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(284m, 5m)), phase: 3)));
            Assert.That(ResolveFire().IsSuccess, Is.True);
            Assert.That(ResolveFire().IsSuccess, Is.True);
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var step = phase.InstantBeamSteps.Single();
            var result = phase.DeliveryImpactResolutions.Single();
            Assert.That(step.ImpactResolution, Is.SameAs(result));
            Assert.That(result.DirectedPath.Status, Is.EqualTo(BattleDirectedPathStatus.Stopped));
            var entry = result.DirectedPath.Entries.Single();
            var crossing = shielded ? entry.ShieldReaction.Contact.BoundaryContact.Contact :
                entry.Contact.ProtectionContact.BastionContact.BoundaryContact.Contact;
            Assert.That(result.ResolvedEnd, Is.EqualTo(crossing.EntryPoint));
            Assert.That(result.ResolvedEndFraction, Is.EqualTo(crossing.EntryFraction));
            Assert.That(result.ResolvedEnd.Value.X, Is.EqualTo(shielded ? 275m : 280m));
            Assert.That(result.ResolvedEnd, Is.Not.EqualTo(step.Segment.End));
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InstantBeamCompletesFullRangeInLaunchPhase(bool reverse)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, reverse ? BattleFacing.Left : BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 450m),
                impactProfile: new WeaponImpactProfile(0, 0, 18), accuracyProfile: new WeaponAccuracyProfile(0m));
            var target = BattleAimTarget.AtWorldPoint(new BattlePosition(reverse ? -200m : 300m, 5m));
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: target)));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var sources = ConfirmedSources();
            Assert.That(_battle.AssessFirePhase(time, Array.Empty<BattleMoveRequest>(), sources,
                Array.Empty<BattleBrigadeTransferRequest>()).IsReady, Is.True);
            Assert.That(_battle.LastInstantBeamSteps, Is.Empty);
            var phase = ResolveFire(sources);
            Assert.That(phase.IsSuccess, Is.True);
            var step = phase.InstantBeamSteps.Single();
            var origin = phase.FireExecutions.Single().Spatial.LaunchPosition.Value;
            Assert.That(step.Status, Is.EqualTo(BattleInstantBeamStatus.Resolved));
            Assert.That(step.Segment.Start, Is.EqualTo(origin));
            Assert.That(step.Segment.End, Is.EqualTo(new BattlePosition(origin.X + (reverse ? -450m : 450m), origin.Y)));
            Assert.That(step.Segment.Launch, Is.SameAs(phase.FireExecutions.Single()));
            Assert.That(step.Segment.ImpactBefore.CanResolveIndividually, Is.True);
            Assert.That(step.Segment.ImpactBefore.ThermalUnits, Is.EqualTo(18));
            Assert.That(step.Segment.ImpactBefore.KineticUnits, Is.Zero);
            Assert.That(step.Segment.ImpactBefore.ExplosiveUnits, Is.Zero);
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            Assert.That(_battle.LastInstantBeamSteps, Is.SameAs(phase.InstantBeamSteps));
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(_battle.LastInstantBeamSteps, Is.SameAs(phase.InstantBeamSteps));
            Assert.That(ResolveFire().IsSuccess, Is.True);
            Assert.That(_battle.LastInstantBeamSteps, Is.Empty);
            Assert.That(phase.InstantBeamSteps.Single(), Is.SameAs(step));
        }

        [Test]
        public void BeamAndProjectileExposeIndependentSegmentsInSamePhase()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 450m, 200m),
                accuracyProfile: new WeaponAccuracyProfile(0m));
            _second = CreateShooter(_second.Participant.Id, 300m, BattleFacing.Left,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 450m),
                accuracyProfile: new WeaponAccuracyProfile(10m));
            StartPlanning(randomSeed: 42UL);
            ConfirmFire(Entry(_first), Entry(_second));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var direct = phase.DirectFlightSteps.Single();
            var beam = phase.InstantBeamSteps.Single();
            Assert.That(direct.Segment.Start, Is.EqualTo(direct.Before.Position));
            Assert.That(direct.Segment.End, Is.EqualTo(direct.After.Position));
            Assert.That(direct.Segment.Launch, Is.SameAs(direct.Launch));
            Assert.That(beam.Status, Is.EqualTo(BattleInstantBeamStatus.Resolved));
            double angle = beam.Launch.AimDirection.ActualDegrees * Math.PI / 180d;
            Assert.That((double)(beam.Segment.End.X - beam.Segment.Start.X), Is.EqualTo(450d * Math.Cos(angle)).Within(1e-8));
            Assert.That((double)(beam.Segment.End.Y - beam.Segment.Start.Y), Is.EqualTo(450d * Math.Sin(angle)).Within(1e-8));
            Assert.That(_battle.ActiveDirectFlights.Single(), Is.SameAs(direct.After));
            var next = ResolveFire();
            Assert.That(next.IsSuccess, Is.True);
            Assert.That(next.InstantBeamSteps, Is.Empty);
            Assert.That(next.DirectFlightSteps.Single().Before, Is.SameAs(direct.After));
        }

        [Test]
        public void ExistingFlightPrecedesNewBeamInSharedGeometrySnapshot()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 450m, 200m),
                accuracyProfile: new WeaponAccuracyProfile(0m));
            _second = CreateShooter(_second.Participant.Id, 300m, BattleFacing.Left,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 450m),
                accuracyProfile: new WeaponAccuracyProfile(10m));
            StartPlanning(randomSeed: 42UL);
            ConfirmFire(Entry(_first), Entry(_second, Order(_second, phase: 2)));
            OpenBudgets();
            var firstPhase = ResolveFire(ConfirmedSources());
            Assert.That(firstPhase.IsSuccess, Is.True);
            var oldStep = firstPhase.DirectFlightSteps.Single();
            Assert.That(oldStep.IsActive, Is.True);
            Assert.That(firstPhase.InstantBeamSteps, Is.Empty);
            Assert.That(firstPhase.DeliveryContactOrders.Single().Geometry.Segment, Is.SameAs(oldStep.Segment));

            OpenBudgets();
            var secondPhase = ResolveFire(ConfirmedSources());
            Assert.That(secondPhase.IsSuccess, Is.True);
            var flight = secondPhase.DirectFlightSteps.Single();
            var beam = secondPhase.InstantBeamSteps.Single();
            Assert.That(flight.Before, Is.SameAs(oldStep.After));
            Assert.That(flight.Launch, Is.SameAs(oldStep.Launch));
            Assert.That(beam.Launch, Is.SameAs(secondPhase.FireExecutions.Single()));
            CollectionAssert.AreEqual(new[] { flight.Segment, beam.Segment },
                secondPhase.EnvelopeContacts.Select(item => item.Segment));
            CollectionAssert.AreEqual(new[] { flight.Segment, beam.Segment },
                secondPhase.DeliveryContactOrders.Select(item => item.Geometry.Segment));
            Assert.That(flight.ImpactResolution, Is.SameAs(secondPhase.DeliveryImpactResolutions[0]));
            Assert.That(beam.ImpactResolution, Is.SameAs(secondPhase.DeliveryImpactResolutions[1]));
            Assert.That(firstPhase.DeliveryContactOrders.Single().Geometry.Segment, Is.SameAs(oldStep.Segment));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(2));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void UnconfiguredBeamReportsFailureWithoutUndoingCommittedFire(bool configured)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: configured ? new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 450m) : null);
            StartPlanning();
            ConfirmFire(Entry(_first));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var beam = phase.InstantBeamSteps.Single();
            Assert.That(beam.Status, Is.EqualTo(configured ? BattleInstantBeamStatus.AimDirectionMissing
                : BattleInstantBeamStatus.DeliveryProfileMissing));
            Assert.That(beam.Segment, Is.Null);
            Assert.That(beam.Launch.Action.EnergySpent, Is.EqualTo(100));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
        }

        [Test]
        public void BeamCoordinateOverflowReportsFailureWithoutFaultingBattle()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, decimal.MaxValue),
                accuracyProfile: new WeaponAccuracyProfile(0m));
            StartPlanning();
            ConfirmFire(Entry(_first));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            Assert.That(phase.InstantBeamSteps.Single().Status, Is.EqualTo(BattleInstantBeamStatus.CoordinateOverflow));
            Assert.That(phase.InstantBeamSteps.Single().Segment, Is.Null);
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void CoordinatorAdvancesFlightOncePerSuccessfulPhaseAcrossTurns()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 450m, 200m),
                impactProfile: new WeaponImpactProfile(12, 24, 3), accuracyProfile: new WeaponAccuracyProfile(0m));
            StartPlanning();
            ConfirmFire(Entry(_first));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var sources = ConfirmedSources();
            Assert.That(_battle.AssessFirePhase(time, Array.Empty<BattleMoveRequest>(), sources,
                Array.Empty<BattleBrigadeTransferRequest>()).IsReady, Is.True);
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            var first = ResolveFire(sources);
            Assert.That(first.IsSuccess, Is.True);
            var firstStep = first.DirectFlightSteps.Single();
            Assert.That(firstStep.CreationStatus, Is.EqualTo(BattleDirectFlightCreationStatus.Created));
            Assert.That(firstStep.Before.TravelledDistance, Is.Zero);
            Assert.That(firstStep.After.TravelledDistance, Is.EqualTo(200m));
            var impact = firstStep.Before.RemainingImpact;
            Assert.That(impact.CanResolveIndividually, Is.True);
            Assert.That(impact.KineticUnits, Is.EqualTo(12));
            Assert.That(impact.ExplosiveUnits, Is.EqualTo(24));
            Assert.That(impact.ThermalUnits, Is.EqualTo(3));
            Assert.That(firstStep.Segment.ImpactBefore, Is.SameAs(impact));
            Assert.That(firstStep.After.RemainingImpact, Is.SameAs(impact));
            var snapshot = _battle.ActiveDirectFlights;
            Assert.That(snapshot.Single(), Is.SameAs(firstStep.After));
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(_battle.ActiveDirectFlights, Is.SameAs(snapshot));

            var rejected = _battle.TryResolvePhase(_battle.CurrentTime,
                new[] { new BattleMoveRequest(_target.Id, 10000m) });
            Assert.That(rejected.IsSuccess, Is.False);
            Assert.That(_battle.ActiveDirectFlights, Is.SameAs(snapshot));
            Assert.That(_battle.LastDirectFlightSteps.Single(), Is.SameAs(firstStep));

            _first.Gun.ApplyDamage(_first.Gun.CurrentDurability);
            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime,
                new[] { new BattleMoveRequest(_target.Id, 20m) }).IsSuccess, Is.True);
            var second = _battle.ActiveDirectFlights.Single();
            Assert.That(second.TravelledDistance, Is.EqualTo(400m));
            Assert.That(second.Position, Is.EqualTo(new BattlePosition(495m, 5m)));
            Assert.That(second.Launch, Is.SameAs(firstStep.Launch));
            Assert.That(second.RemainingImpact, Is.SameAs(impact));
            Assert.That(_battle.LastDirectFlightSteps.Single().Segment.ImpactBefore, Is.SameAs(impact));
            Assert.That(snapshot.Single().TravelledDistance, Is.EqualTo(200m));
            _battle.BeginNextTurn(_battle.CurrentTime);
            Assert.That(_battle.ActiveDirectFlights.Single(), Is.SameAs(second));
            ConfirmFire();
            Assert.That(_battle.ActiveDirectFlights.Single(), Is.SameAs(second));
            var last = ResolveFire();
            Assert.That(last.IsSuccess, Is.True);
            var terminal = last.DirectFlightSteps.Single();
            Assert.That(terminal.CreationStatus, Is.Null);
            Assert.That(terminal.Before, Is.SameAs(second));
            Assert.That(terminal.After.TravelledDistance, Is.EqualTo(450m));
            Assert.That(terminal.After.IsExhausted, Is.True);
            Assert.That(terminal.Segment.ImpactBefore, Is.SameAs(impact));
            Assert.That(terminal.After.RemainingImpact, Is.SameAs(impact));
            Assert.That(terminal.IsActive, Is.False);
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            Assert.That(ResolveFire().DirectFlightSteps, Is.Empty);
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        [Test]
        public void FastDirectFlightCompletesInLaunchPhaseButRetainsFinalSegment()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 400m, 800m),
                accuracyProfile: new WeaponAccuracyProfile(0m));
            StartPlanning();
            ConfirmFire(Entry(_first), Entry(_second));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            Assert.That(phase.FireExecutions.Count, Is.EqualTo(2));
            var step = phase.DirectFlightSteps.Single();
            Assert.That(step.Before.TravelledDistance, Is.Zero);
            Assert.That(step.After.TravelledDistance, Is.EqualTo(400m));
            Assert.That(step.Before.RemainingImpact, Is.Null);
            Assert.That(step.Segment.ImpactBefore, Is.Null);
            Assert.That(step.After.RemainingImpact, Is.Null);
            Assert.Throws<InvalidOperationException>(() => step.After.WithRemainingImpact(0, 0, 0));
            Assert.That(step.AdvanceStatus, Is.EqualTo(BattleDirectFlightAdvanceStatus.Advanced));
            Assert.That(step.After.IsExhausted, Is.True);
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DirectFlightCreationFailureIsReportedWithoutBlockingOtherFire(bool configured)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryMode: WeaponDeliveryMode.DirectProjectile,
                deliveryProfile: configured ? new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 450m, 200m) : null);
            StartPlanning();
            ConfirmFire(Entry(_first), Entry(_second));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            Assert.That(phase.FireExecutions.Count, Is.EqualTo(2));
            var step = phase.DirectFlightSteps.Single();
            Assert.That(step.CreationStatus, Is.EqualTo(configured ? BattleDirectFlightCreationStatus.AimDirectionMissing
                : BattleDirectFlightCreationStatus.DeliveryProfileMissing));
            Assert.That(step.AdvanceStatus, Is.Null);
            Assert.That(step.Before, Is.Null);
            Assert.That(step.After, Is.Null);
            Assert.That(step.IsActive, Is.False);
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DirectFlightAdvancesIndependentlyOfSourceAndTarget(bool reverse)
        {
            var facing = reverse ? BattleFacing.Left : BattleFacing.Right;
            var delivery = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 450m, 200m);
            var impact = new WeaponImpactProfile(12, 24, 0);
            _first = CreateShooter(_first.Participant.Id, 100m, facing, magazine: true,
                deliveryProfile: delivery, impactProfile: impact, accuracyProfile: new WeaponAccuracyProfile(0m));
            var point = reverse
                ? BattleAimTarget.AtWorldPoint(new BattlePosition(-200m, 5m))
                : BattleAimTarget.AtParticipant(_target.Id, new BattlePosition(5m, 5m));
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: point)));
            OpenBudgets();
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            var shot = _battle.FireJournal.Single();
            Assert.That(BattleDirectProjectileFlight.Create(shot, out var flight),
                Is.EqualTo(BattleDirectFlightCreationStatus.Created));
            var origin = shot.Spatial.LaunchPosition.Value;
            int sign = reverse ? -1 : 1;
            Assert.That(flight.Position, Is.EqualTo(origin));
            Assert.That(flight.TravelledDistance, Is.Zero);
            Assert.That(flight.RemainingDistance, Is.EqualTo(450m));
            var grouped = flight.RemainingImpact;
            Assert.That(grouped.RepresentedImpactCount, Is.EqualTo(100));
            Assert.That(grouped.CanResolveIndividually, Is.False);
            Assert.That(grouped.KineticUnits, Is.EqualTo(12));
            Assert.That(grouped.ExplosiveUnits, Is.EqualTo(24));
            Assert.Throws<InvalidOperationException>(() => flight.WithRemainingImpact(1, 1, 0));
            Assert.That(flight.Advance(out var first), Is.EqualTo(BattleDirectFlightAdvanceStatus.Advanced));
            Assert.That(first.Position, Is.EqualTo(new BattlePosition(origin.X + sign * 200m, origin.Y)));
            Assert.That(first.Advance(out var second), Is.EqualTo(BattleDirectFlightAdvanceStatus.Advanced));
            Assert.That(second.Position, Is.EqualTo(new BattlePosition(origin.X + sign * 400m, origin.Y)));
            Assert.That(second.RemainingDistance, Is.EqualTo(50m));

            // The recorded package and impact are independent of later ammunition and source state.
            ReplaceTestAmmunition(_first.Mount.Magazine,
                new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 600m, 500m), "after-flight-launch",
                new WeaponImpactProfile(1, 0, 0));
            _first.Gun.ApplyDamage(_first.Gun.CurrentDurability);
            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime,
                new[] { new BattleMoveRequest(_target.Id, 20m) }).IsSuccess, Is.True);
            Assert.That(second.Advance(out var last), Is.EqualTo(BattleDirectFlightAdvanceStatus.Advanced));
            Assert.That(last.Position, Is.EqualTo(new BattlePosition(origin.X + sign * 450m, origin.Y)));
            Assert.That(last.IsExhausted, Is.True);
            Assert.That(last.TravelledDistance, Is.EqualTo(450m));
            Assert.That(last.RemainingDistance, Is.Zero);
            Assert.That(last.Launch, Is.SameAs(shot));
            Assert.That(last.Launch.Action.ImpactProfile, Is.SameAs(impact));
            Assert.That(last.Launch.Action.RoundsSpent, Is.EqualTo(100));
            Assert.That(last.RemainingImpact, Is.SameAs(grouped));
            Assert.That(last.SourceParticipantId, Is.EqualTo(_first.Participant.Id));
            Assert.That(last.OrderId, Is.EqualTo(shot.OrderId));
            Assert.That(last.Advance(out var unchanged), Is.EqualTo(BattleDirectFlightAdvanceStatus.RangeExhausted));
            Assert.That(unchanged, Is.SameAs(last));
            Assert.That(flight.Position, Is.EqualTo(origin));
            Assert.That(first.TravelledDistance, Is.EqualTo(200m));
            Assert.That(flight.Advance(out var repeated), Is.EqualTo(BattleDirectFlightAdvanceStatus.Advanced));
            Assert.That(repeated.Position, Is.EqualTo(first.Position));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RemainingImpactIsIndependentOfRangeAndCannotRegenerate(bool magazine)
        {
            var profile = new WeaponImpactProfile(12, 24, 3);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: magazine,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 450m, 200m),
                impactProfile: profile, accuracyProfile: new WeaponAccuracyProfile(0m), roundsPerShot: 1);
            StartPlanning();
            ConfirmFire(Entry(_first));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var original = phase.DirectFlightSteps.Single().After;
            Assert.That(original.RemainingImpact.RepresentedImpactCount, Is.EqualTo(1));
            Assert.That(original.RemainingImpact.CanResolveIndividually, Is.True);
            var reduced = original.WithRemainingImpact(5, 24, 1);
            Assert.That(reduced.Position, Is.EqualTo(original.Position));
            Assert.That(reduced.TravelledDistance, Is.EqualTo(original.TravelledDistance));
            Assert.That(reduced.PortExitHistory, Is.SameAs(original.PortExitHistory));
            Assert.That(reduced.Launch.Action.ImpactProfile, Is.SameAs(profile));
            Assert.That(reduced.WithRemainingImpact(5, 24, 1), Is.SameAs(reduced));
            Assert.Throws<ArgumentOutOfRangeException>(() => reduced.WithRemainingImpact(6, 24, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => reduced.WithRemainingImpact(5, 25, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => reduced.WithRemainingImpact(5, 24, 2));
            Assert.Throws<ArgumentOutOfRangeException>(() => reduced.WithRemainingImpact(-1, 0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => reduced.WithRemainingImpact(0, -1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => reduced.WithRemainingImpact(0, 0, -1));
            Assert.That(reduced.Advance(out var next), Is.EqualTo(BattleDirectFlightAdvanceStatus.Advanced));
            Assert.That(next.RemainingImpact, Is.SameAs(reduced.RemainingImpact));
            Assert.That(next.RemainingImpact.KineticUnits, Is.EqualTo(5));
            Assert.That(next.RemainingImpact.ExplosiveUnits, Is.EqualTo(24));
            Assert.That(next.RemainingImpact.ThermalUnits, Is.EqualTo(1));
            var depleted = reduced.WithRemainingImpact(0, 0, 0);
            Assert.That(depleted.RemainingImpact.IsDepleted, Is.True);
            Assert.That(depleted.IsExhausted, Is.False); // Range termination is independent.
            Assert.That(depleted.Advance(out var depletedNext), Is.EqualTo(BattleDirectFlightAdvanceStatus.Advanced));
            Assert.That(depletedNext.RemainingImpact, Is.SameAs(depleted.RemainingImpact));
            Assert.Throws<ArgumentOutOfRangeException>(() => depleted.WithRemainingImpact(1, 0, 0));
            Assert.That(original.RemainingImpact.KineticUnits, Is.EqualTo(12));
            Assert.That(original.RemainingImpact.ExplosiveUnits, Is.EqualTo(24));
            Assert.That(original.RemainingImpact.ThermalUnits, Is.EqualTo(3));
            Assert.That(_battle.ActiveDirectFlights.Single(), Is.SameAs(original));
        }

        [Test]
        public void DirectFlightUsesActualDirectionAndClampsFastStepToRange()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 1000m, 2000m),
                accuracyProfile: new WeaponAccuracyProfile(10m));
            StartPlanning(randomSeed: 42UL);
            ConfirmFire(Entry(_first, Order(_first, id: new Guid("00112233-4455-6677-8899-aabbccddeeff"))));
            OpenBudgets();
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            var shot = _battle.FireJournal.Single();
            Assert.That(BattleDirectProjectileFlight.Create(shot, out var flight),
                Is.EqualTo(BattleDirectFlightCreationStatus.Created));
            Assert.That(flight.Advance(out var last), Is.EqualTo(BattleDirectFlightAdvanceStatus.Advanced));
            double radians = shot.AimDirection.ActualDegrees * Math.PI / 180d;
            Assert.That((double)(last.Position.X - flight.Origin.X), Is.EqualTo(1000d * Math.Cos(radians)).Within(1e-8));
            Assert.That((double)(last.Position.Y - flight.Origin.Y), Is.EqualTo(1000d * Math.Sin(radians)).Within(1e-8));
            Assert.That(last.IsExhausted, Is.True);
            Assert.That(last.TravelledDistance, Is.EqualTo(1000m));
        }

        [Test]
        public void DirectFlightRejectsUnrepresentableFullRangeEndpoint()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, decimal.MaxValue, 100m),
                accuracyProfile: new WeaponAccuracyProfile(0m));
            StartPlanning();
            ConfirmFire(Entry(_first));
            OpenBudgets();
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            Assert.That(BattleDirectProjectileFlight.Create(_battle.FireJournal.Single(), out var flight),
                Is.EqualTo(BattleDirectFlightCreationStatus.CoordinateOverflow));
            Assert.That(flight, Is.Null);
        }

        [TestCase(WeaponDeliveryMode.InstantBeam)]
        [TestCase(WeaponDeliveryMode.BallisticProjectile)]
        [TestCase(WeaponDeliveryMode.GuidedProjectile)]
        public void DirectFlightDoesNotPretendOtherDeliveryModesAreStraight(WeaponDeliveryMode mode)
        {
            var profile = new WeaponDeliveryProfile(mode, 1000m,
                mode == WeaponDeliveryMode.InstantBeam ? (decimal?)null : 100m);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: profile, accuracyProfile: new WeaponAccuracyProfile(0m));
            StartPlanning();
            ConfirmFire(Entry(_first));
            OpenBudgets();
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            Assert.That(BattleDirectProjectileFlight.Create(_battle.FireJournal.Single(), out var flight),
                Is.EqualTo(BattleDirectFlightCreationStatus.UnsupportedDeliveryMode));
            Assert.That(flight, Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DirectFlightRequiresDeliveryAndResolvedDirection(bool configuredDelivery)
        {
            var profile = configuredDelivery
                ? new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 1000m, 100m) : null;
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: profile, deliveryMode: WeaponDeliveryMode.DirectProjectile);
            StartPlanning();
            ConfirmFire(Entry(_first));
            OpenBudgets();
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            Assert.That(BattleDirectProjectileFlight.Create(_battle.FireJournal.Single(), out var flight),
                Is.EqualTo(configuredDelivery ? BattleDirectFlightCreationStatus.AimDirectionMissing
                    : BattleDirectFlightCreationStatus.DeliveryProfileMissing));
            Assert.That(flight, Is.Null);
        }

        [TestCase(42, false)]
        [TestCase(42, true)]
        [TestCase(43, true)]
        public void FireJournalUsesSeededAimDirection(int seed, bool independentFire)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                accuracyProfile: new WeaponAccuracyProfile(10m));
            StartPlanning(randomSeed: (ulong)seed);
            var order = Order(_first, id: new Guid("00112233-4455-6677-8899-aabbccddeeff"));
            var entries = new List<BattleFirePlanEntry> { Entry(_first, order) };
            if (independentFire)
                entries.Add(Entry(_second));
            ConfirmFire(entries.ToArray());
            OpenBudgets();
            var moves = new[] { new BattleMoveRequest(_target.Id, 10m) };
            var sources = ConfirmedSources();
            for (int i = 0; i < 3; i++)
                Assert.That(_battle.AssessFirePhase(_battle.CurrentTime, moves, sources,
                    Array.Empty<BattleBrigadeTransferRequest>()).IsReady, Is.True);
            Assert.That(_battle.FireJournal, Is.Empty);
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);

            var result = ResolveFireAt(_battle.CurrentTime, moves, sources);
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Count, Is.EqualTo(independentFire ? 2 : 1));
            var shot = result.FireExecutions.Single(item => item.OrderId == order.OrderId);
            double sample = new BattleRandomSource((ulong)seed).SampleUnit(1, 1, order.OrderId,
                BattleRandomSource.AimDeviationChannel);
            double expected = (2d * sample - 1d) * (double)shot.MaximumDeviationDegrees.Value;
            Assert.That(shot.AimDirection.NominalDegrees, Is.Zero);
            Assert.That(shot.AimDirection.SignedDeviationDegrees, Is.EqualTo(expected));
            Assert.That(shot.AimDirection.ActualDegrees, Is.EqualTo(expected));
            if (independentFire)
                Assert.That(result.FireExecutions.Single(item => item.OrderId != order.OrderId).AimDirection, Is.Null);

            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime,
                new[] { new BattleMoveRequest(_target.Id, 20m) }).IsSuccess, Is.True);
            Assert.That(shot.AimDirection.ActualDegrees, Is.EqualTo(expected));
        }

        [TestCase(true, false)]
        [TestCase(true, true)]
        [TestCase(false, true)]
        public void FireJournalCapturesSituationalDeviationAtLaunch(bool trackParticipant, bool targetMoves)
        {
            var accuracy = new WeaponAccuracyProfile(10m);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, accuracyProfile: accuracy);
            _first.Crew.GainExperience(20);
            var aim = trackParticipant
                ? BattleAimTarget.AtParticipant(_target.Id, new BattlePosition(5m, 5m))
                : BattleAimTarget.AtWorldPoint(new BattlePosition(495m, 5m));
            StartPlanning();
            ConfirmFire(Entry(_first, Order(_first, aim: aim)));
            OpenBudgets();
            var moves = targetMoves ? new[] { new BattleMoveRequest(_target.Id, 10m) } : Array.Empty<BattleMoveRequest>();
            var result = ResolveFireAt(_battle.CurrentTime, moves, ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            var shot = result.FireExecutions.Single();
            Assert.That(shot.Action.AccuracyProfile, Is.SameAs(accuracy));
            Assert.That(shot.Action.CrewPerformanceRatio.HasValue, Is.True);
            Assert.That(shot.Action.CrewExperience.HasValue, Is.True);
            double? travel = trackParticipant ? (targetMoves ? 10d : 0d) : (double?)null;
            var expected = WeaponAccuracyCalculator.CalculateMaximumDeviation(accuracy,
                shot.Action.CrewPerformanceRatio, shot.Action.CrewExperience, 0d, travel);
            Assert.That(shot.MaximumDeviationDegrees, Is.EqualTo(expected));
            Assert.That(shot.MaximumDeviationDegrees.HasValue, Is.True);
            _first.Crew.GainExperience(10);
            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime,
                new[] { new BattleMoveRequest(_target.Id, 20m) }).IsSuccess, Is.True);
            Assert.That(shot.MaximumDeviationDegrees, Is.EqualTo(expected));
        }

        [Test]
        public void ExecutionFreezesAimAfterMovementAndBeforeLaterPhases()
        {
            Start();
            var result = ResolveFireAt(_battle.CurrentTime, new[] { new BattleMoveRequest(_target.Id, 10m) },
                new[] { Source(_first, Order(_first)) });
            Assert.That(result.IsSuccess, Is.True);
            var shot = result.FireExecutions.Single();
            Assert.That(shot.Spatial.ResolvedAim.BattlePoint, Is.EqualTo(new BattlePosition(505m, 5m)));
            Assert.That(_battle.Space.TryGetParticipant(_target.Id, out var moved), Is.True);
            Assert.That(moved.Position.X, Is.EqualTo(510m));
            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime, new[] { new BattleMoveRequest(_target.Id, 20m) }).IsSuccess, Is.True);
            Assert.That(shot.Spatial.ResolvedAim.BattlePoint, Is.EqualTo(new BattlePosition(505m, 5m)));
        }

        [Test]
        public void FiringSuppressesOnlyTheFiringBrigadesAutomaticWork()
        {
            Assert.That(_first.Participant.Bastion.TryStartBrigadeWork(_first.Crew.Id).IsSuccess, Is.True);
            Assert.That(_second.Participant.Bastion.TryStartBrigadeWork(_second.Crew.Id).IsSuccess, Is.True);
            Start();
            Assert.That(ResolveFire(Source(_first, Order(_first))).IsSuccess, Is.True);
            CollectionAssert.DoesNotContain(_first.Local.LastPhaseResult.SelectedActivityBrigadeIds, _first.Crew.Id);
            CollectionAssert.Contains(_second.Local.LastPhaseResult.SelectedActivityBrigadeIds, _second.Crew.Id);
            CollectionAssert.Contains(_first.Gun.WorkingBrigadeIds, _first.Crew.Id);
            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            CollectionAssert.Contains(_first.Local.LastPhaseResult.SelectedActivityBrigadeIds, _first.Crew.Id);
        }

        [Test]
        public void NewShotDoesNotConsumeItsOwnCooldownPhase()
        {
            // A separate mount is already cooling at the beginning of the phase.
            Assert.That(_second.Mount.TryRecordShot(), Is.True);
            Start();
            Assert.That(ResolveFire(Source(_first, Order(_first))).IsSuccess, Is.True);
            Assert.That(_first.Mount.RemainingCooldownPhases, Is.EqualTo(1));
            Assert.That(_first.Mount.RemainingReloadPhases, Is.EqualTo(1));
            Assert.That(_second.Mount.RemainingCooldownPhases, Is.Zero);
            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(_first.Mount.RemainingCooldownPhases, Is.Zero);
        }

        [Test]
        public void ReservedBrigadeRejectsExecutionBeforeAnySpending()
        {
            Start(plan: session =>
            {
                var order = new PrepareWeaponMountOrder(Guid.NewGuid(), _first.Crew.Id, _first.Gun.Id, "main");
                Assert.That(session.Draft.TryAddOrderWithReservation(order, new PhaseReservation(order.OrderId, 1, _first.Crew.Id)), Is.True);
            });
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var result = ResolveFire(Source(_first, Order(_first)));
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.FireAssessment.ReadinessFailure.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.BrigadeReserved));
            Assert.That(result.FireExecutions, Is.Empty);
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            AssertUnchanged(time, space);
        }

        [Test]
        public void ValidTransferStillConflictsWithFireByTheSameBrigade()
        {
            Start();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var localPoint = new BattlePosition(0m, 0m);
            var external = new BattleParticipant(Guid.NewGuid(), _first.Participant.SideId, "Crew", _first.Participant.ToBattlePosition(localPoint));
            var transfer = BattleBrigadeTransferRequest.Send(_first.Participant.Id, _first.Crew.Id, _first.Gun.Id, external,
                new BattleBrigadeTransferAccess(localPoint, 0m));
            var result = ResolveFireAt(time, Array.Empty<BattleMoveRequest>(), new[] { Source(_first, Order(_first)) }, new[] { transfer });
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.FireAssessment.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.TransferConflict));
            Assert.That(result.FireExecutions, Is.Empty);
            Assert.That(_first.Participant.Bastion.IsBrigadeExternal(_first.Crew.Id), Is.False);
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            AssertUnchanged(time, space);
        }

        [Test]
        public void RejectedRosterDoesNotExecuteApprovedFire()
        {
            Start();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var result = _battle.TryResolveSpatialPhaseWithFire(time, Array.Empty<BattleMoveRequest>(), new[] { _target },
                Array.Empty<Guid>(), Array.Empty<BattleBrigadeTransferRequest>(), Array.Empty<BattleExternalEncounterRequest>(),
                new[] { Source(_first, Order(_first)) });
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.RosterChange.IsSuccess, Is.False);
            Assert.That(result.FireExecutions, Is.Empty);
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            AssertUnchanged(time, space);
        }

        [Test]
        public void IncompatibleIdleBudgetRejectsFireExecutionBeforeSpending()
        {
            _first.Budget = _first.Participant.Bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1);
            _second.Budget = _second.Participant.Bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 2);
            Start(openBudgets: false);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var result = ResolveFire(Source(_first, Order(_first)));
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.PreparedMovement.FailureReason, Is.EqualTo(BattleMovementFailureReason.PhasePowerBudgetIncompatible));
            Assert.That(result.FireExecutions, Is.Empty);
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            AssertUnchanged(time, space);
        }

        [Test]
        public void SuccessfulFireCannotReplayTheSamePhaseToken()
        {
            Start();
            var time = _battle.CurrentTime;
            var sources = new[] { Source(_first, Order(_first)) };
            Assert.That(ResolveFireAt(time, Array.Empty<BattleMoveRequest>(), sources).IsSuccess, Is.True);
            var published = _battle.CurrentTime;
            Assert.Throws<InvalidOperationException>(() => ResolveFireAt(time, Array.Empty<BattleMoveRequest>(), sources));
            Assert.That(_battle.CurrentTime, Is.SameAs(published));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void EmptyFirePackageDoesNotCreateShots()
        {
            Start();
            var result = ResolveFire();
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions, Is.Empty);
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_second.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
        }

        [Test]
        public void ConfirmedFirePlanCopiesInputWithoutOpeningBudgetsOrFiring()
        {
            StartPlanning();
            var first = Entry(_first);
            var second = Entry(_second);
            var draft = new[] { second, first };
            ConfirmFire(draft);
            draft[0] = Entry(_first);
            CollectionAssert.AreEqual(new[] { first, second }, _battle.ConfirmedFirePlan);
            Assert.That(_battle.FireJournal, Is.Empty);
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(1));
            var sources = _battle.CreateConfirmedFireSources(_battle.CurrentTime, new Dictionary<Guid, PhaseGridEnergyBudget>());
            Assert.That(sources.Count, Is.EqualTo(2));
            Assert.That(sources[0].Budget, Is.Null);
            Assert.That(Assess(sources.ToArray()).ReadinessFailure.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.BudgetMissing));
        }

        [Test]
        public void RejectedLastFireSourcePreservesPlanningAndAllowsCorrectedRetry()
        {
            StartPlanning();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var first = Entry(_first);
            var second = Entry(_second);
            var firstDraft = _first.Local.Draft;
            var secondDraft = _second.Local.Draft;

            // Entries are validated in source order, not caller enumeration order.
            var wrongMapping = new BattleFirePlanEntry(_first.Mapping, second.Order);
            Assert.That(_battle.TryConfirmPlanningWithFire(time, new[] { wrongMapping, first },
                out var failure, out var failedId), Is.False);
            Assert.That(failure, Is.EqualTo(BattleFirePlanningFailureReason.SourceMismatch));
            Assert.That(failedId, Is.EqualTo(second.Order.OrderId));
            AssertUnchanged(time, space);
            Assert.That(_battle.ConfirmedFirePlan, Is.Null);
            Assert.That(_first.Local.ConfirmedPlan, Is.Null);
            Assert.That(_second.Local.ConfirmedPlan, Is.Null);
            Assert.That(_first.Local.Draft, Is.SameAs(firstDraft));
            Assert.That(_second.Local.Draft, Is.SameAs(secondDraft));
            Assert.That(_first.Local.Cycle.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(_second.Local.Cycle.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(_first.Local.ExecutionRegistry.Count, Is.Zero);
            Assert.That(_second.Local.ExecutionRegistry.Count, Is.Zero);
            Assert.That(_battle.FireJournal, Is.Empty);

            // A rejected attempt does not reserve the valid first order's identity.
            ConfirmFire(second, first);
            CollectionAssert.AreEqual(new[] { first, second }, _battle.ConfirmedFirePlan);
            Assert.That(_first.Local.ConfirmedPlan, Is.Not.Null);
            Assert.That(_second.Local.ConfirmedPlan, Is.Not.Null);
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_second.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_battle.FireJournal, Is.Empty);
        }

        [Test]
        public void MissingCrewProfileRejectsLastFireOrderBeforeConfirmation()
        {
            var mechanic = new Brigade(2, BrigadeType.Mechanic, 3, 6);
            Assert.That(_second.Participant.Bastion.TryAddBrigade(mechanic), Is.True);
            Assert.That(_second.Participant.Bastion.TryDeployBrigadeToModule(mechanic.Id, _second.Gun.Id).IsSuccess, Is.True);
            var profiles = new BrigadeWorkProfileCatalog(InitialBrigadeWorkProfiles.CreateCatalog().All
                .Where(profile => profile.BrigadeType != BrigadeType.Mechanic));
            StartPlanning(profiles);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var firstDraft = _first.Local.Draft;
            var secondDraft = _second.Local.Draft;
            var first = Entry(_first);
            var invalid = new BattleFireOrder(_second.Participant.Id,
                new WeaponActionResourceRequest(Guid.NewGuid(), _second.Gun.Id, "main", brigadeId: mechanic.Id),
                Order(_second).Target, 1, 1, new BattlePosition(15m, 5m));

            Assert.That(_battle.TryConfirmPlanningWithFire(time, new[] { Entry(_second, invalid), first },
                out var failure, out var failedId), Is.False);
            Assert.That(failure, Is.EqualTo(BattleFirePlanningFailureReason.WorkProfileMissing));
            Assert.That(failedId, Is.EqualTo(invalid.OrderId));
            AssertUnchanged(time, space);
            Assert.That(_battle.ConfirmedFirePlan, Is.Null);
            Assert.That(_first.Local.ConfirmedPlan, Is.Null);
            Assert.That(_second.Local.ConfirmedPlan, Is.Null);
            Assert.That(_first.Local.Draft, Is.SameAs(firstDraft));
            Assert.That(_second.Local.Draft, Is.SameAs(secondDraft));
            Assert.That(_first.Local.Cycle.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(_second.Local.Cycle.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(_first.Local.ExecutionRegistry.Count, Is.Zero);
            Assert.That(_second.Local.ExecutionRegistry.Count, Is.Zero);
            Assert.That(_battle.FireJournal, Is.Empty);
            Assert.Throws<InvalidOperationException>(() => _first.Local.GetCurrentPhaseGridEnergyBudget());
            Assert.Throws<InvalidOperationException>(() => _second.Local.GetCurrentPhaseGridEnergyBudget());

            // Correcting the intention does not require replacing the catalog.
            ConfirmFire(first);
            Assert.That(_battle.ConfirmedFirePlan.Single(), Is.SameAs(first));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FirePlanAcceptsUncrewedMountOrOtherCrewTypeWithPartialCatalog(bool needsCrew)
        {
            var module = Install(_first.Participant.Bastion, 2,
                new WeaponMountFeatureDefinition("test", "test.profile", WeaponDeliveryMode.InstantBeam,
                    needsCrew ? 5 : 0, 0, 0, 1, 1, 100, energySupplyMode: WeaponEnergySupplyMode.DirectGrid));
            Guid? brigadeId = null;
            if (needsCrew)
            {
                var mechanic = new Brigade(2, BrigadeType.Mechanic, 3, 6);
                Assert.That(_first.Participant.Bastion.TryAddBrigade(mechanic), Is.True);
                // The crew may move to the requested mount in a later phase.
                Assert.That(_first.Participant.Bastion.TryDeployBrigadeToModule(mechanic.Id, _first.Gun.Id).IsSuccess, Is.True);
                brigadeId = mechanic.Id;
            }
            var profiles = new BrigadeWorkProfileCatalog(InitialBrigadeWorkProfiles.CreateCatalog().All
                .Where(profile => needsCrew && profile.BrigadeType == BrigadeType.Mechanic));
            StartPlanning(profiles);
            var order = new BattleFireOrder(_first.Participant.Id,
                new WeaponActionResourceRequest(Guid.NewGuid(), module.Id, "test", brigadeId: brigadeId),
                Order(_first).Target, 1, 2, new BattlePosition(25m, 5m));
            ConfirmFire(Entry(_first, order));
            Assert.That(_battle.ConfirmedFirePlan.Single().Order, Is.SameAs(order));
        }

        [Test]
        public void PlanningDoesNotRequireMountAlreadyReadyForFuturePhase()
        {
            StartPlanning();
            Assert.That(_first.Mount.TryCancelPreparation(), Is.True);
            var preparation = new PrepareWeaponMountOrder(Guid.NewGuid(), _first.Crew.Id, _first.Gun.Id, "main");
            Assert.That(_first.Local.Draft.TryAddOrderWithReservation(preparation, new PhaseReservation(preparation.OrderId, 1, _first.Crew.Id)), Is.True);
            ConfirmFire(Entry(_first, Order(_first, phase: 2)));
            Assert.That(_battle.ConfirmedFirePlan.Single().Order.ActionPhase, Is.EqualTo(2));
            Assert.That(ConfirmedSources(), Is.Empty);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void PlanRejectsUnresolvedParticipantTarget(int scenario)
        {
            if (scenario == 2)
                _target = new BattleParticipant(_target.Id, _target.SideId, _target.Name, _target.Position);
            StartPlanning();
            var targetId = scenario == 0 ? Guid.NewGuid() : _target.Id;
            var point = scenario == 1 ? new BattlePosition(21m, 5m) : new BattlePosition(5m, 5m);
            var invalid = Order(_first, aim: BattleAimTarget.AtParticipant(targetId, point), phase: 2);
            var valid = Order(_second, aim: BattleAimTarget.AtWorldPoint(_target.Position));
            RejectPlan(BattleFirePlanningFailureReason.TargetUnresolved, Entry(_first, invalid), Entry(_second, valid));
            // A world point needs no participant geometry and remains a valid intention.
            ConfirmFire(Entry(_second, valid));
        }

        [TestCase(false, 1)]
        [TestCase(true, 2001)]
        public void PlanRejectsImpossibleAmmunitionDemand(bool magazine, int rounds)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: magazine);
            StartPlanning();
            var original = Order(_first, phase: 2);
            var resources = new WeaponActionResourceRequest(original.OrderId, _first.Gun.Id, "main",
                requestedRounds: rounds, brigadeId: _first.Crew.Id);
            var invalid = new BattleFireOrder(original.SourceParticipantId, resources, original.Target,
                1, 2, original.LocalLaunchPoint);
            RejectPlan(BattleFirePlanningFailureReason.InvalidResourceConfiguration, Entry(_first, invalid));
            ConfirmFire(Entry(_first, original));
        }

        [Test]
        public void PlanRejectsUnexpectedCapacitorLinkForGridWeapon()
        {
            StartPlanning();
            var original = Order(_first, phase: 2);
            var link = new WeaponCapacitorLink(Guid.NewGuid(), "bank", _first.Gun.Id, "main");
            var resources = new WeaponActionResourceRequest(original.OrderId, _first.Gun.Id, "main",
                capacitorLink: link, brigadeId: _first.Crew.Id);
            var invalid = new BattleFireOrder(original.SourceParticipantId, resources, original.Target,
                1, 2, original.LocalLaunchPoint);
            RejectPlan(BattleFirePlanningFailureReason.InvalidResourceConfiguration, Entry(_first, invalid));
            ConfirmFire(Entry(_first, original));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void PlanRequiresCompatibleSharedLinkButNotCurrentChargeOrConnection(int scenario)
        {
            var bastion = _first.Participant.Bastion;
            var bank = Install(bastion, 2, new EnergyAccumulatorFeatureDefinition("bank", 150, 150, 100));
            var gun = Install(bastion, 3,
                new WeaponMountFeatureDefinition("pulse", "test.pulse", WeaponDeliveryMode.InstantBeam,
                    0, 0, 0, 1, 1, 100, energySupplyMode: WeaponEnergySupplyMode.SharedAccumulator, energyAccumulatorKey: "bank"));
            StartPlanning();
            BattleFireOrder MakeOrder(WeaponCapacitorLink link) => new BattleFireOrder(_first.Participant.Id,
                new WeaponActionResourceRequest(Guid.NewGuid(), gun.Id, "pulse", capacitorLink: link),
                Order(_first).Target, 1, 2, new BattlePosition(35m, 5m));
            var invalidLink = scenario == 0 ? null : new WeaponCapacitorLink(bank.Id,
                scenario == 1 ? "wrong" : "bank", gun.Id, scenario == 2 ? "wrong" : "pulse");
            RejectPlan(BattleFirePlanningFailureReason.InvalidResourceConfiguration, Entry(_first, MakeOrder(invalidLink)));
            var disconnectedLink = new WeaponCapacitorLink(bank.Id, "bank", gun.Id, "pulse", isConnected: false);
            ConfirmFire(Entry(_first, MakeOrder(disconnectedLink)));
        }

        [TestCase(false, "missing-key")]
        [TestCase(false, "limit")]
        [TestCase(false, "legacy-unbound")]
        [TestCase(true, "missing-key")]
        [TestCase(true, "missing-source")]
        [TestCase(true, "limit")]
        public void PlanRejectsImpossibleAccumulatorBindingBeforeConfirmation(bool shared, string scenario)
        {
            var bastion = _first.Participant.Bastion;
            var mode = shared ? WeaponEnergySupplyMode.SharedAccumulator : WeaponEnergySupplyMode.LocalAccumulator;
            var features = new List<IModuleFeatureDefinition>
            {
                new EnergyAccumulatorFeatureDefinition("valid", 150, 150, 100)
            };
            if (scenario == "limit")
                features.Add(new EnergyAccumulatorFeatureDefinition("invalid", 150, 150, 99));
            var bank = shared ? Install(bastion, 2, features.ToArray()) : null;
            if (shared)
                features.Clear();
            bool legacy = scenario == "legacy-unbound";
            features.Add(new WeaponMountFeatureDefinition("invalid", "test.invalid", WeaponDeliveryMode.InstantBeam,
                0, 0, 0, 1, 1, 100, energySupplyMode: legacy ? (WeaponEnergySupplyMode?)null : mode,
                energyAccumulatorKey: legacy ? null : "invalid"));
            features.Add(new WeaponMountFeatureDefinition("valid", "test.valid", WeaponDeliveryMode.InstantBeam,
                0, 0, 0, 1, 1, 100, energySupplyMode: mode, energyAccumulatorKey: "valid"));
            var gun = Install(bastion, 3, features.ToArray());
            var source = shared ? bank : gun;
            Assert.That(source.TryGetEnergyAccumulator("valid", out var energy), Is.True);
            Assert.That(energy.StoredEnergyUnits, Is.Zero);
            StartPlanning();
            var time = _battle.CurrentTime;
            var independent = Entry(_second);
            BattleFireOrder MakeOrder(string key, Guid sourceId) => new BattleFireOrder(_first.Participant.Id,
                new WeaponActionResourceRequest(Guid.NewGuid(), gun.Id, key,
                    capacitorLink: shared ? new WeaponCapacitorLink(sourceId, key, gun.Id, key, isConnected: false) : null),
                Order(_first).Target, 1, 2, new BattlePosition(35m, 5m));
            var invalid = MakeOrder("invalid", scenario == "missing-source" ? Guid.NewGuid() : source.Id);
            Assert.That(_battle.TryConfirmPlanningWithFire(time, new[] { independent, Entry(_first, invalid) },
                out var failure, out var failedId), Is.False);
            Assert.That(failure, Is.EqualTo(BattleFirePlanningFailureReason.InvalidResourceConfiguration));
            Assert.That(failedId, Is.EqualTo(invalid.OrderId));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(_first.Local.Cycle.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(_second.Local.Cycle.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(_first.Local.ConfirmedPlan, Is.Null);
            Assert.That(_second.Local.ConfirmedPlan, Is.Null);
            Assert.That(_battle.ConfirmedFirePlan, Is.Null);
            Assert.That(_battle.FireJournal, Is.Empty);
            Assert.That(_battle.IsFaulted, Is.False);
            // A matching design at the exact limit is valid even while empty,
            // disconnected or not yet prepared.
            ConfirmFire(independent, Entry(_first, MakeOrder("valid", source.Id)));
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.ActionResolution));
            Assert.That(energy.StoredEnergyUnits, Is.Zero);
            Assert.That(_battle.FireJournal, Is.Empty);
        }

        [TestCase(2, 1)]
        [TestCase(1, 3)]
        public void PlanRejectsOrderOutsideCurrentTurn(int turn, int phase)
        {
            StartPlanning();
            RejectPlan(BattleFirePlanningFailureReason.WrongTurnOrPhase, Entry(_first, Order(_first, turn: turn, phase: phase)));
        }

        [Test]
        public void PlanRejectsDuplicateOrderAcrossBastions()
        {
            StartPlanning();
            Guid id = Guid.NewGuid();
            RejectPlan(BattleFirePlanningFailureReason.DuplicateOrder, Entry(_first, Order(_first, id)), Entry(_second, Order(_second, id)));
        }

        [Test]
        public void PlanRejectsDuplicateMountInSamePhase()
        {
            StartPlanning();
            RejectPlan(BattleFirePlanningFailureReason.DuplicateMount, Entry(_first), Entry(_first));
        }

        [Test]
        public void PlanAllowsSameMountAndCrewInDifferentPhases()
        {
            StartPlanning();
            ConfirmFire(Entry(_first), Entry(_first, Order(_first, phase: 2)));
            Assert.That(_battle.ConfirmedFirePlan.Count, Is.EqualTo(2));
        }

        [Test]
        public void ConfirmedFireDuringCooldownDoesNotBlockBattlePhase()
        {
            StartPlanning();

            var firstShot = Entry(_first);
            var secondShot = Entry(_first, Order(_first, phase: 2));

            ConfirmFire(firstShot, secondShot);

            OpenBudgets();

            var phaseOne = ResolveFire(ConfirmedSources());

            Assert.That(phaseOne.IsSuccess, Is.True);
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_first.Mount.RemainingCooldownPhases, Is.EqualTo(1));

            OpenBudgets();

            var phaseTwo = ResolveFire(ConfirmedSources());

            Assert.That(phaseTwo.IsSuccess, Is.True,
                "An unavailable weapon must not block battle phase progression.");

            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(_first.Mount.RemainingCooldownPhases, Is.Zero);
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(phaseTwo.FireExecutions, Is.Empty);
            Assert.That(_battle.IsFaulted, Is.False);
            Assert.That(phaseTwo.FireAssessment.FailedOrders.Count,
                Is.EqualTo(1));

            var failed = phaseTwo.FireAssessment.FailedOrders.Single();

            Assert.That(failed.FailedOrderId,
                Is.EqualTo(secondShot.Order.OrderId));

            Assert.That(failed.ResourceFailure.ResourceFailureReason,
                Is.EqualTo(WeaponResourceReadinessFailureReason.WeaponNotReady));

            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void DepartedTargetDoesNotBlockOtherConfirmedFire()
        {
            StartPlanning();
            var lostTarget = Entry(_first, Order(_first, phase: 2));
            var independent = Entry(_second, Order(_second,
                aim: BattleAimTarget.AtWorldPoint(new BattlePosition(500m, 5m)), phase: 2));
            ConfirmFire(lostTarget, independent);

            var departure = _battle.TryResolveSpatialPhase(_battle.CurrentTime,
                Array.Empty<BattleMoveRequest>(), Array.Empty<BattleParticipant>(), new[] { _target.Id });
            Assert.That(departure.IsSuccess, Is.True);
            Assert.That(_battle.Space.TryGetParticipant(_target.Id, out _), Is.False);
            OpenBudgets();

            var result = ResolveFire(ConfirmedSources());

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Single().OrderId, Is.EqualTo(independent.Order.OrderId));
            var failed = result.FireAssessment.FailedOrders.Single();
            Assert.That(failed.FailedOrderId, Is.EqualTo(lostTarget.Order.OrderId));
            Assert.That(failed.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.SpatialRejected));
            Assert.That(failed.SpatialFailure.FailureReason, Is.EqualTo(BattleFireOrderFailureReason.TargetUnresolved));
            Assert.That(failed.SpatialFailure.ResolvedAim.FailureReason, Is.EqualTo(BattleAimFailureReason.ParticipantNotFound));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(true, BattleAimFailureReason.GeometryNotConfigured)]
        [TestCase(false, BattleAimFailureReason.PointOutsideEnvelope)]
        public void ChangedTargetGeometryDoesNotBlockOtherConfirmedFire(bool missingGeometry, BattleAimFailureReason expectedFailure)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: true);
            StartPlanning(actionPhaseCount: 3);
            var lostTarget = Entry(_first, Order(_first, phase: 3));
            var independent = Entry(_second, Order(_second,
                aim: BattleAimTarget.AtWorldPoint(new BattlePosition(500m, 5m)), phase: 3));
            ConfirmFire(lostTarget, independent);

            // Depart and arrive in separate phases, as required by the roster API.
            var departure = _battle.TryResolveSpatialPhase(_battle.CurrentTime,
                Array.Empty<BattleMoveRequest>(), Array.Empty<BattleParticipant>(), new[] { _target.Id });
            Assert.That(departure.IsSuccess, Is.True);
            Assert.That(_battle.Space.TryGetParticipant(_target.Id, out _), Is.False);
            var replacement = missingGeometry
                ? new BattleParticipant(_target.Id, _target.SideId, _target.Name, _target.Position)
                : new BattleParticipant(_target.Id, _target.SideId, _target.Name, _target.Position,
                    new BattleGeometry(4m, 10m, BattleFacing.Right));
            var arrival = _battle.TryResolveSpatialPhase(_battle.CurrentTime,
                Array.Empty<BattleMoveRequest>(), new[] { replacement }, Array.Empty<Guid>());
            Assert.That(arrival.IsSuccess, Is.True);
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(3));
            Assert.That(lostTarget.Order.Target.Resolve(_battle.Space).FailureReason, Is.EqualTo(expectedFailure));

            OpenBudgets();
            var time = _battle.CurrentTime;
            var sources = ConfirmedSources();
            var preview = Assess(sources);
            Assert.That(preview.IsReady, Is.True);
            Assert.That(preview.Orders.Single().Order.OrderId, Is.EqualTo(independent.Order.OrderId));
            Assert.That(preview.FailedOrders.Single().FailedOrderId, Is.EqualTo(lostTarget.Order.OrderId));
            Assert.That(preview.FailedOrders.Single().SpatialFailure.ResolvedAim.FailureReason, Is.EqualTo(expectedFailure));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_battle.FireJournal, Is.Empty);

            var result = ResolveFire(sources);
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Single().OrderId, Is.EqualTo(independent.Order.OrderId));
            var failed = result.FireAssessment.FailedOrders.Single();
            Assert.That(failed.FailedOrderId, Is.EqualTo(lostTarget.Order.OrderId));
            Assert.That(failed.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.SpatialRejected));
            Assert.That(failed.SpatialFailure.FailureReason, Is.EqualTo(BattleFireOrderFailureReason.TargetUnresolved));
            Assert.That(failed.SpatialFailure.ResolvedAim.FailureReason, Is.EqualTo(expectedFailure));
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_second.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_first.Budget.IsClosed && _second.Budget.IsClosed, Is.True);
            Assert.That(_battle.FireJournal.Single().OrderId, Is.EqualTo(independent.Order.OrderId));
            Assert.That(_first.Local.Cycle.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(_second.Local.Cycle.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(_battle.IsFaulted, Is.False);
            Assert.Throws<InvalidOperationException>(() => ResolveFireAt(time, Array.Empty<BattleMoveRequest>(), sources));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        [Test]
        public void DestroyedWeaponDoesNotBlockConfirmedFirePhase()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: true);
            StartPlanning();
            var destroyed = Entry(_first);
            var independent = Entry(_second);
            ConfirmFire(destroyed, independent);
            _first.Gun.ApplyDamage(_first.Gun.CurrentDurability);
            Assert.That(_first.Gun.TechnicalState, Is.EqualTo(ModuleTechnicalState.Destroyed));
            OpenBudgets();

            var result = ResolveFire(ConfirmedSources());

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Single().OrderId, Is.EqualTo(independent.Order.OrderId));
            var failed = result.FireAssessment.FailedOrders.Single();
            Assert.That(failed.FailedOrderId, Is.EqualTo(destroyed.Order.OrderId));
            Assert.That(failed.ResourceFailure.ResourceFailureReason,
                Is.EqualTo(WeaponResourceReadinessFailureReason.WeaponModuleUnavailable));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void UnavailableCrewDoesNotBlockConfirmedFirePhase(bool disbanded)
        {
            StartPlanning();
            var unavailable = Entry(_first);
            var independent = Entry(_second);
            ConfirmFire(unavailable, independent);
            if (disbanded)
                _first.Crew.ApplyCasualties(_first.Crew.CurrentPersonnel);
            else
                Assert.That(_first.Participant.Bastion.TryUndeployBrigade(_first.Crew.Id).IsSuccess, Is.True);
            OpenBudgets();

            var result = ResolveFire(ConfirmedSources());

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Single().OrderId, Is.EqualTo(independent.Order.OrderId));
            var failed = result.FireAssessment.FailedOrders.Single();
            Assert.That(failed.FailedOrderId, Is.EqualTo(unavailable.Order.OrderId));
            Assert.That(failed.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.CrewNotReady));
            Assert.That(failed.CrewFailureReason, Is.EqualTo(disbanded
                ? WeaponActionCrewFailureReason.BrigadeDisbanded
                : WeaponActionCrewFailureReason.BrigadeNotDeployed));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void IncapacitatedLivingCrewDoesNotBlockConfirmedFirePhase(bool bothUnavailable)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: true);
            _second = CreateShooter(_second.Participant.Id, 300m, BattleFacing.Left, magazine: true);
            StartPlanning();
            var first = Entry(_first);
            var second = Entry(_second);
            ConfirmFire(first, second);
            _first.Crew.ApplyWounds(0, _first.Crew.CurrentPersonnel);
            if (bothUnavailable)
                _second.Crew.ApplyWounds(0, _second.Crew.CurrentPersonnel);
            OpenBudgets();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var sources = ConfirmedSources();
            var moves = Array.Empty<BattleMoveRequest>();
            var failedIds = bothUnavailable ? new[] { first.Order.OrderId, second.Order.OrderId }
                : new[] { first.Order.OrderId };
            var approvedIds = bothUnavailable ? Array.Empty<Guid>() : new[] { second.Order.OrderId };

            var preview = Assess(sources);
            Assert.That(preview.IsReady, Is.True);
            CollectionAssert.AreEquivalent(failedIds, preview.FailedOrders.Select(item => item.FailedOrderId.Value));
            CollectionAssert.AreEquivalent(approvedIds, preview.Orders.Select(item => item.Order.OrderId));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_battle.FireJournal, Is.Empty);
            AssertUnchanged(time, space);

            var result = ResolveFireAt(time, moves, sources);
            Assert.That(result.IsSuccess, Is.True);
            CollectionAssert.AreEquivalent(approvedIds, result.FireExecutions.Select(item => item.OrderId));
            CollectionAssert.AreEquivalent(failedIds, result.FireAssessment.FailedOrders.Select(item => item.FailedOrderId.Value));
            foreach (var failure in result.FireAssessment.FailedOrders)
            {
                Assert.That(failure.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.CrewNotReady));
                Assert.That(failure.CrewFailureReason, Is.EqualTo(WeaponActionCrewFailureReason.InsufficientPersonnel));
            }
            Assert.That(_first.Crew.CurrentPersonnel, Is.EqualTo(2));
            Assert.That(_first.Crew.SeverelyWoundedPersonnel, Is.EqualTo(2));
            Assert.That(_first.Crew.IsDisbanded, Is.False);
            Assert.That(_second.Crew.CurrentPersonnel, Is.EqualTo(2));
            Assert.That(_second.Crew.WorkCapablePersonnel, Is.EqualTo(bothUnavailable ? 0 : 2));
            Assert.That(_first.Participant.Bastion.TryGetBrigadeLocation(_first.Crew.Id, out var location), Is.True);
            Assert.That(location.Id, Is.EqualTo(_first.Gun.Id));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(bothUnavailable ? 0 : 100));
            Assert.That(_first.Budget.IsClosed && _second.Budget.IsClosed, Is.True);
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_first.Local.Cycle.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_second.Local.Cycle.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
            Assert.Throws<InvalidOperationException>(() => ResolveFireAt(time, moves, sources));
            AssertNoReplay();

            OpenBudgets();
            Assert.That(ConfirmedSources(), Is.Empty);
            var next = ResolveFire(ConfirmedSources());
            Assert.That(next.IsSuccess, Is.True);
            Assert.That(next.FireExecutions, Is.Empty);
            Assert.That(next.FireAssessment.FailedOrders, Is.Empty);
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            _battle.BeginNextTurn(_battle.CurrentTime);
            ConfirmFire();
            OpenBudgets();
            Assert.That(ConfirmedSources(), Is.Empty);
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            Assert.That(_battle.CurrentTime.TurnNumber, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
            AssertNoReplay();

            void AssertNoReplay()
            {
                Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(2000));
                Assert.That(_second.Mount.Magazine.RemainingRounds, Is.EqualTo(bothUnavailable ? 2000 : 1900));
                Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
                Assert.That(_second.Mount.RecordedShotCount, Is.EqualTo(bothUnavailable ? 0 : 1));
                CollectionAssert.AreEquivalent(approvedIds, _battle.FireJournal.Select(item => item.OrderId));
            }
        }

        [Test]
        public void PreviousPhaseCrewEffectsCanCancelNextConfirmedFireWithoutStalling()
        {
            var defender = _second.Participant.Bastion;
            Install(defender, 3);
            Install(defender, 2);
            var profile = new BattleTerminalBeamCrewProfile(1L, CrewImpactOutcomeKind.Severe,
                CrewImpactOutcomeKind.Severe);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 214m),
                impactProfile: new WeaponImpactProfile(0L, 0L, _second.Gun.CurrentDurability + 20L,
                    appliesTerminalBeamModuleEffect: true, terminalBeamCrewProfile: profile,
                    appliesTerminalBeamCrewEffects: true), accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.terminal.beam.hull", 100L, 50L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.terminal.beam.partition", 100L, 40L, 3L, 1)), Is.True);
            StartPlanning(actionPhaseCount: 4);
            var first = Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(304m, 5m))));
            var later = Entry(_second, Order(_second, phase: 2));
            ConfirmFire(first, later);
            Assert.That(_second.Crew.WorkCapablePersonnel, Is.EqualTo(2));
            OpenBudgets();
            var initial = ResolveFire(ConfirmedSources());
            Assert.That(initial.IsSuccess, Is.True);
            Assert.That(initial.FireExecutions.Single().OrderId, Is.EqualTo(first.Order.OrderId));
            var effect = initial.TerminalBeamModuleEffects.Single();
            Assert.That(effect.ModuleId, Is.EqualTo(_second.Gun.Id));
            Assert.That(effect.AppliedCrewUnits, Is.EqualTo(2L));
            Assert.That(_second.Crew.CurrentPersonnel, Is.EqualTo(2));
            Assert.That(_second.Crew.WorkCapablePersonnel, Is.Zero);
            Assert.That(_second.Crew.SeverelyWoundedPersonnel, Is.EqualTo(2));
            Assert.That(_second.Crew.IsDisbanded, Is.False);
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(defender.TryGetBrigadeLocation(_second.Crew.Id, out var location), Is.True);
            Assert.That(location.Id, Is.EqualTo(_second.Gun.Id));

            OpenBudgets();
            var time = _battle.CurrentTime;
            var sources = ConfirmedSources();
            var result = ResolveFire(sources);
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions, Is.Empty);
            var failure = result.FireAssessment.FailedOrders.Single();
            Assert.That(failure.FailedOrderId, Is.EqualTo(later.Order.OrderId));
            Assert.That(failure.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.CrewNotReady));
            Assert.That(failure.CrewFailureReason, Is.EqualTo(WeaponActionCrewFailureReason.InsufficientPersonnel));
            Assert.That(result.TerminalBeamModuleEffects, Is.Empty);
            Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_second.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(3));
            Assert.That(_first.Local.Cycle.CurrentActionPhase, Is.EqualTo(3));
            Assert.That(_second.Local.Cycle.CurrentActionPhase, Is.EqualTo(3));
            Assert.That(_battle.IsFaulted, Is.False);
            Assert.Throws<InvalidOperationException>(() => ResolveFireAt(time, Array.Empty<BattleMoveRequest>(), sources));
            Assert.That(_battle.FireJournal.Single().OrderId, Is.EqualTo(first.Order.OrderId));
        }

        [Test]
        public void PartiallyAvailableCrewAndIndependentSourceCompleteConfirmedFire()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: true);
            StartPlanning();
            var first = Entry(_first);
            var second = Entry(_second);
            ConfirmFire(first, second);
            _first.Crew.ApplyWounds(0, 1);
            Assert.That(_first.Crew.CurrentPersonnel, Is.EqualTo(2));
            Assert.That(_first.Crew.WorkCapablePersonnel, Is.EqualTo(1));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var sources = ConfirmedSources();
            var space = _battle.Space;
            var moves = Array.Empty<BattleMoveRequest>();
            var ids = new[] { first.Order.OrderId, second.Order.OrderId };
            var preview = Assess(sources);
            Assert.That(preview.IsReady, Is.True);
            CollectionAssert.AreEquivalent(ids, preview.Orders.Select(item => item.Order.OrderId));
            Assert.That(preview.FailedOrders, Is.Empty);
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_battle.FireJournal, Is.Empty);
            AssertUnchanged(time, space);

            var result = ResolveFireAt(time, moves, sources);

            Assert.That(result.IsSuccess, Is.True);
            CollectionAssert.AreEquivalent(ids, result.FireExecutions.Select(item => item.OrderId));
            Assert.That(result.FireAssessment.FailedOrders, Is.Empty);
            Assert.That(_first.Crew.CurrentPersonnel, Is.EqualTo(2));
            Assert.That(_first.Crew.SeverelyWoundedPersonnel, Is.EqualTo(1));
            Assert.That(_first.Crew.WorkCapablePersonnel, Is.EqualTo(1));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(1900));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_second.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(2));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_first.Local.Cycle.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_second.Local.Cycle.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
            Assert.Throws<InvalidOperationException>(() => ResolveFireAt(time, moves, sources));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(1900));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(2));
        }

        [Test]
        public void FailedMountDoesNotBlockReadyMountInSameBastion()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: true);
            var bastion = _first.Participant.Bastion;
            var otherGun = Install(bastion, 2, new WeaponMountFeatureDefinition("other", "test.other",
                WeaponDeliveryMode.InstantBeam, 5, 0, 0, 2, 2, 100,
                energySupplyMode: WeaponEnergySupplyMode.DirectGrid));
            var otherCrew = new Brigade(1, BrigadeType.Gunner, 2, 6);
            Assert.That(bastion.TryAddBrigade(otherCrew), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(otherCrew.Id, otherGun.Id).IsSuccess, Is.True);
            Assert.That(otherGun.TryGetWeaponMount("other", out var otherMount), Is.True);
            Assert.That(otherMount.TryBeginPreparation(), Is.True);

            StartPlanning();
            var unavailable = Entry(_first);
            var readyOrder = new BattleFireOrder(_first.Participant.Id,
                new WeaponActionResourceRequest(Guid.NewGuid(), otherGun.Id, "other", brigadeId: otherCrew.Id),
                unavailable.Order.Target, 1, 1, new BattlePosition(25m, 5m));
            ConfirmFire(unavailable, Entry(_first, readyOrder));
            Assert.That(_first.Mount.TryCancelPreparation(), Is.True);
            OpenBudgets();

            var result = ResolveFire(ConfirmedSources());

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Single().OrderId, Is.EqualTo(readyOrder.OrderId));
            Assert.That(result.FireAssessment.FailedOrders.Single().FailedOrderId, Is.EqualTo(unavailable.Order.OrderId));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(otherMount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(otherMount.RemainingCooldownPhases, Is.EqualTo(2));
            Assert.That(otherMount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void ConfirmedFireWithoutEnoughRoundsDoesNotBlockOtherSource()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: true);
            StartPlanning();
            var dry = Entry(_first);
            var independent = Entry(_second);
            ConfirmFire(dry, independent);
            Assert.That(_first.Mount.Magazine.TryConsumeRounds(1950), Is.True);
            OpenBudgets();

            var result = ResolveFire(ConfirmedSources());

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Single().OrderId, Is.EqualTo(independent.Order.OrderId));
            var failure = result.FireAssessment.FailedOrders.Single();
            Assert.That(failure.FailedOrderId, Is.EqualTo(dry.Order.OrderId));
            Assert.That(failure.ResourceFailure.ResourceFailureReason, Is.EqualTo(WeaponResourceReadinessFailureReason.InsufficientRounds));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(50));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
        }

        [Test]
        public void IndividuallyUnaffordableConfirmedFireDoesNotBlockPhase()
        {
            StartPlanning();
            var entry = Entry(_first);
            ConfirmFire(entry);
            OpenBudgets();
            long previousSpend = _first.Budget.RemainingEnergyUnits - 50;
            Assert.That(_first.Budget.TrySpendForDirectGrid(previousSpend), Is.True);

            var result = ResolveFire(ConfirmedSources());

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions, Is.Empty);
            var failure = result.FireAssessment.FailedOrders.Single();
            Assert.That(failure.FailedOrderId, Is.EqualTo(entry.Order.OrderId));
            Assert.That(failure.ResourceFailure.DirectGridFailureReason, Is.EqualTo(WeaponDirectGridAllocationFailureReason.InsufficientEnergy));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(previousSpend));
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CollectiveGridShortageUsesPriorityThenGridPosition(bool otherHasPriority)
        {
            var bastion = _first.Participant.Bastion;
            var otherGun = Install(bastion, 2, new WeaponMountFeatureDefinition("other", "test.other",
                WeaponDeliveryMode.InstantBeam, 5, 0, 0, 2, 2, 100,
                energySupplyMode: WeaponEnergySupplyMode.DirectGrid));
            var crew = new Brigade(1, BrigadeType.Gunner, 2, 6);
            Assert.That(bastion.TryAddBrigade(crew), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(crew.Id, otherGun.Id).IsSuccess, Is.True);
            Assert.That(otherGun.TryGetWeaponMount("other", out var otherMount), Is.True);
            Assert.That(otherMount.TryBeginPreparation(), Is.True);
            _first.Gun.SetPowerPriority(PowerPriority.Normal);
            otherGun.SetPowerPriority(otherHasPriority ? PowerPriority.High : PowerPriority.Normal);

            StartPlanning();
            var first = Entry(_first);
            var other = new BattleFireOrder(_first.Participant.Id,
                new WeaponActionResourceRequest(Guid.NewGuid(), otherGun.Id, "other", brigadeId: crew.Id),
                first.Order.Target, 1, 1, new BattlePosition(25m, 5m));
            ConfirmFire(Entry(_first, other), first);
            OpenBudgets();
            long previousSpend = _first.Budget.RemainingEnergyUnits - 150;
            Assert.That(_first.Budget.TrySpendForDirectGrid(previousSpend), Is.True);
            var sources = ConfirmedSources();
            var expected = otherHasPriority ? other.OrderId : first.Order.OrderId;
            var rejected = otherHasPriority ? first.Order.OrderId : other.OrderId;

            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var budget = _first.Budget;
            var firstMode = _first.Gun.PowerMode;
            var otherMode = otherGun.PowerMode;
            var preview = Assess(sources);
            var repeated = Assess(sources);
            Assert.That(preview.IsReady, Is.True);
            Assert.That(preview.Orders.Single().Order.OrderId, Is.EqualTo(expected));
            Assert.That(preview.FailedOrders.Single().FailedOrderId, Is.EqualTo(rejected));
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(150));
            Assert.That(_battle.FireJournal, Is.Empty);

            Assert.That(repeated.IsReady, Is.True);
            CollectionAssert.AreEqual(preview.Orders.Select(item => item.Order.OrderId),
                repeated.Orders.Select(item => item.Order.OrderId));
            Assert.That(repeated.FailedOrders.Single().FailedOrderId, Is.EqualTo(rejected));
            Assert.That(repeated.FailedOrders.Single().ResourceBatchFailureReason,
                Is.EqualTo(preview.FailedOrders.Single().ResourceBatchFailureReason));
            Assert.That(repeated.FailedOrders.Single().DirectGridFailureReason,
                Is.EqualTo(preview.FailedOrders.Single().DirectGridFailureReason));
            Assert.That(_first.Gun.PowerMode, Is.EqualTo(firstMode));
            Assert.That(otherGun.PowerMode, Is.EqualTo(otherMode));
            Assert.That(_first.Budget, Is.SameAs(budget));
            Assert.That(budget.DirectGridSpentEnergyUnits, Is.EqualTo(previousSpend));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.Space, Is.SameAs(space));
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(otherMount.RecordedShotCount, Is.Zero);

            var result = ResolveFire(sources);
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Single().OrderId, Is.EqualTo(expected));
            CollectionAssert.AreEqual(preview.Orders.Select(item => item.Order.OrderId),
                result.FireAssessment.Orders.Select(item => item.Order.OrderId));
            var failure = result.FireAssessment.FailedOrders.Single();
            Assert.That(failure.ResourceBatchFailureReason, Is.EqualTo(preview.FailedOrders.Single().ResourceBatchFailureReason));
            Assert.That(failure.DirectGridFailureReason, Is.EqualTo(preview.FailedOrders.Single().DirectGridFailureReason));
            Assert.That(failure.FailedOrderId, Is.EqualTo(rejected));
            Assert.That(failure.ResourceBatchFailureReason, Is.EqualTo(WeaponActionResourceBatchFailureReason.DirectGridBatchRejected));
            Assert.That(failure.DirectGridFailureReason, Is.EqualTo(WeaponDirectGridAllocationFailureReason.InsufficientEnergy));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(previousSpend + 100));
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(50));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(otherHasPriority ? 0 : 1));
            Assert.That(otherMount.RecordedShotCount, Is.EqualTo(otherHasPriority ? 1 : 0));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.Throws<InvalidOperationException>(() => ResolveFireAt(time, Array.Empty<BattleMoveRequest>(), sources));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        // Diagnostic baseline for R22.10.6. No timing threshold: editor load and
        // machine speed are not gameplay invariants. Each case owns a fresh world.
        [TestCase(8, false)]
        [TestCase(8, true)]
        [TestCase(32, false)]
        [TestCase(32, true)]
        public void FireSelectionBaselineMeasuresNormalAndShortage(int count, bool shortage)
        {
            const int pulse = 5;
            const int iterations = 20;
            var keys = Enumerable.Range(0, count).Select(i => "measure." + i.ToString("D3")).ToArray();
            var features = keys.Select(key => (IModuleFeatureDefinition)new WeaponMountFeatureDefinition(
                key, "test." + key, WeaponDeliveryMode.InstantBeam, 0, 0, 0, 1, 1, pulse,
                energySupplyMode: WeaponEnergySupplyMode.DirectGrid)).ToArray();
            var bastion = _first.Participant.Bastion;
            var module = Install(bastion, 2, features);
            foreach (var key in keys)
            {
                Assert.That(module.TryGetWeaponMount(key, out var mount), Is.True);
                Assert.That(mount.TryBeginPreparation(), Is.True);
            }

            StartPlanning();
            var aim = Order(_first).Target;
            var orders = keys.Select(key => new BattleFireOrder(_first.Participant.Id,
                new WeaponActionResourceRequest(Guid.NewGuid(), module.Id, key), aim, 1, 1,
                new BattlePosition(25m, 5m))).ToArray();
            ConfirmFire(orders.Reverse().Select(order => Entry(_first, order)).ToArray());
            OpenBudgets();
            int acceptedCount = shortage ? count / 2 : count;
            long available = acceptedCount * pulse;
            var budget = _first.Budget;
            Assert.That(budget.RemainingEnergyUnits, Is.GreaterThanOrEqualTo(available));
            long previousSpend = budget.RemainingEnergyUnits - available;
            if (previousSpend > 0L)
                Assert.That(budget.TrySpendForDirectGrid(previousSpend), Is.True);
            var sources = ConfirmedSources();
            var time = _battle.CurrentTime;
            var space = _battle.Space;

            // Warm up the same read-only path before measuring. Do not mix in
            // world construction, confirmation, assertions or actual firing.
            var preview = Assess(sources);
            Assert.That(preview.IsReady, Is.True);
            Assert.That(Assess(sources).IsReady, Is.True);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < iterations; i++)
                preview = Assess(sources);
            watch.Stop();
            TestContext.WriteLine($"R22.10.6 count={count} shortage={shortage} " +
                $"iterations={iterations} elapsedMs={watch.Elapsed.TotalMilliseconds:F3} " +
                $"msPerAssessment={watch.Elapsed.TotalMilliseconds / iterations:F3}");

            Assert.That(preview.IsReady, Is.True);
            CollectionAssert.AreEqual(orders.Take(acceptedCount).Select(order => order.OrderId),
                preview.Orders.Select(item => item.Order.OrderId));
            CollectionAssert.AreEqual(orders.Skip(acceptedCount).Select(order => order.OrderId),
                preview.FailedOrders.Select(item => item.FailedOrderId.Value));
            foreach (var failure in preview.FailedOrders)
            {
                Assert.That(failure.ResourceBatchFailureReason,
                    Is.EqualTo(WeaponActionResourceBatchFailureReason.DirectGridBatchRejected));
                Assert.That(failure.DirectGridFailureReason,
                    Is.EqualTo(WeaponDirectGridAllocationFailureReason.InsufficientEnergy));
            }
            Assert.That(budget.RemainingEnergyUnits, Is.EqualTo(available));
            Assert.That(budget.DirectGridSpentEnergyUnits, Is.EqualTo(previousSpend));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.Space, Is.SameAs(space));
            Assert.That(_battle.FireJournal, Is.Empty);
            foreach (var key in keys)
            {
                Assert.That(module.TryGetWeaponMount(key, out var mount), Is.True);
                Assert.That(mount.RecordedShotCount, Is.Zero);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FireJournalCapturesSharedConnectionWithoutFreezingLiveOrder(bool disconnectBeforeExecution)
        {
            var bastion = _first.Participant.Bastion;
            var bank = Install(bastion, 2, new EnergyAccumulatorFeatureDefinition("bank", 150, 150, 100));
            var gun = Install(bastion, 3,
                new WeaponMountFeatureDefinition("pulse", "test.pulse", WeaponDeliveryMode.InstantBeam,
                    0, 0, 0, 1, 1, 100, energySupplyMode: WeaponEnergySupplyMode.SharedAccumulator,
                    energyAccumulatorKey: "bank"));
            Assert.That(bank.TryGetEnergyAccumulator("bank", out var accumulator), Is.True);
            Assert.That(accumulator.TryChargeForPhase(1, 1, 150), Is.True);
            Assert.That(gun.TryGetWeaponMount("pulse", out var mount), Is.True);
            Assert.That(mount.TryBeginPreparation(), Is.True);
            var link = new WeaponCapacitorLink(bank.Id, "bank", gun.Id, "pulse");
            StartPlanning();
            var order = new BattleFireOrder(_first.Participant.Id,
                new WeaponActionResourceRequest(Guid.NewGuid(), gun.Id, "pulse", capacitorLink: link),
                Order(_first).Target, 1, 1, new BattlePosition(35m, 5m));
            ConfirmFire(Entry(_first, order));
            OpenBudgets();

            if (disconnectBeforeExecution)
                Assert.That(link.TrySetConnected(false), Is.True);
            var result = ResolveFire(ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            if (disconnectBeforeExecution)
            {
                Assert.That(result.FireExecutions, Is.Empty);
                Assert.That(_battle.FireJournal, Is.Empty);
                Assert.That(mount.RecordedShotCount, Is.Zero);
                return;
            }

            var shot = result.FireExecutions.Single();
            Assert.That(_battle.FireJournal.Single(), Is.SameAs(shot));
            var recorded = shot.Spatial.Order.Resources.CapacitorLink;
            Assert.That(recorded, Is.Not.SameAs(link));
            Assert.That(recorded.SourceModuleId, Is.EqualTo(bank.Id));
            Assert.That(recorded.AccumulatorKey, Is.EqualTo("bank"));
            Assert.That(recorded.WeaponModuleId, Is.EqualTo(gun.Id));
            Assert.That(recorded.MountKey, Is.EqualTo("pulse"));
            Assert.That(shot.OrderId, Is.EqualTo(order.OrderId));
            Assert.That(shot.Action.EnergySpent, Is.EqualTo(100));
            Assert.That(mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(link.TrySetConnected(false), Is.True);
            Assert.That(order.Resources.CapacitorLink.IsConnected, Is.False);
            Assert.That(recorded.IsConnected, Is.True);
            Assert.That(recorded.TrySetConnected(false), Is.False);
            Assert.That(recorded.IsConnected, Is.True);
            Assert.That(link.TrySetConnected(true), Is.True);
            Assert.That(link.IsConnected, Is.True);
            Assert.That(_battle.FireJournal.Single().Spatial.Order.Resources.CapacitorLink, Is.SameAs(recorded));
        }

        [Test]
        public void CollectiveAccumulatorShortageDoesNotBlockIndependentGridFire()
        {
            var bastion = _first.Participant.Bastion;
            var gun = Install(bastion, 2,
                new EnergyAccumulatorFeatureDefinition("pulse", 150, 150, 100),
                new WeaponMountFeatureDefinition("a", "test.a", WeaponDeliveryMode.InstantBeam,
                    0, 0, 0, 1, 1, 100, energySupplyMode: WeaponEnergySupplyMode.LocalAccumulator, energyAccumulatorKey: "pulse"),
                new WeaponMountFeatureDefinition("b", "test.b", WeaponDeliveryMode.InstantBeam,
                    0, 0, 0, 1, 1, 100, energySupplyMode: WeaponEnergySupplyMode.LocalAccumulator, energyAccumulatorKey: "pulse"));
            Assert.That(gun.TryGetEnergyAccumulator("pulse", out var accumulator), Is.True);
            Assert.That(accumulator.TryChargeForPhase(1, 1, 150), Is.True);
            Assert.That(gun.TryGetWeaponMount("a", out var a), Is.True);
            Assert.That(gun.TryGetWeaponMount("b", out var b), Is.True);
            Assert.That(a.TryBeginPreparation(), Is.True);
            Assert.That(b.TryBeginPreparation(), Is.True);
            StartPlanning();
            var independent = Entry(_first);
            BattleFireOrder MakeOrder(string key) => new BattleFireOrder(_first.Participant.Id,
                new WeaponActionResourceRequest(Guid.NewGuid(), gun.Id, key), independent.Order.Target,
                1, 1, new BattlePosition(25m, 5m));
            var first = MakeOrder("a");
            var second = MakeOrder("b");
            ConfirmFire(Entry(_first, second), independent, Entry(_first, first));
            OpenBudgets();

            var result = ResolveFire(ConfirmedSources());

            Assert.That(result.IsSuccess, Is.True);
            CollectionAssert.AreEquivalent(new[] { independent.Order.OrderId, first.OrderId }, result.FireExecutions.Select(item => item.OrderId));
            var failure = result.FireAssessment.FailedOrders.Single();
            Assert.That(failure.FailedOrderId, Is.EqualTo(second.OrderId));
            Assert.That(failure.ResourceBatchFailureReason, Is.EqualTo(WeaponActionResourceBatchFailureReason.ResourceBatchRejected));
            Assert.That(failure.ResourceSpendFailureReason, Is.EqualTo(CombatResourceBatchFailureReason.InsufficientEnergy));
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(50));
            Assert.That(a.RecordedShotCount, Is.EqualTo(1));
            Assert.That(b.RecordedShotCount, Is.Zero);
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(0, 100, 150)]
        [TestCase(120, 50, 100)]
        public void GridAndAccumulatorFireSharePhaseWithFinalCharging(
            long previousGridSpend, long expectedCharge, long expectedStoredEnergy)
        {
            var bastion = _first.Participant.Bastion;
            var gun = Install(bastion, 2,
                new EnergyAccumulatorFeatureDefinition("pulse", 150, 150, 100),
                new WeaponMountFeatureDefinition("pulse", "test.pulse", WeaponDeliveryMode.InstantBeam,
                    0, 0, 0, 1, 1, 100, energySupplyMode: WeaponEnergySupplyMode.LocalAccumulator, energyAccumulatorKey: "pulse"));
            Assert.That(gun.TryGetEnergyAccumulator("pulse", out var accumulator), Is.True);
            Assert.That(gun.TryGetWeaponMount("pulse", out var mount), Is.True);
            Assert.That(mount.TryBeginPreparation(), Is.True);

            StartPlanning();
            var gridOrder = Order(_first, phase: 2);
            var pulseOrder = new BattleFireOrder(_first.Participant.Id,
                new WeaponActionResourceRequest(Guid.NewGuid(), gun.Id, "pulse"),
                gridOrder.Target, 1, 2, new BattlePosition(25m, 5m));
            ConfirmFire(Entry(_first, gridOrder), Entry(_first, pulseOrder));

            // The first phase fills the accumulator without executing future fire.
            OpenBudgets();
            var firstBudget = _first.Budget;
            Assert.That(firstBudget.InitialEnergyUnits, Is.EqualTo(270));
            var firstPhase = ResolveFire(ConfirmedSources());
            Assert.That(firstPhase.IsSuccess, Is.True);
            Assert.That(firstPhase.FireExecutions, Is.Empty);
            Assert.That(firstBudget.ChargingSpentEnergyUnits, Is.EqualTo(150));
            Assert.That(firstBudget.IsClosed, Is.True);
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(150));
            Assert.That(_battle.FireJournal, Is.Empty);
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));

            OpenBudgets();
            var budget = _first.Budget;
            Assert.That(budget, Is.Not.SameAs(firstBudget));
            Assert.That(budget.InitialEnergyUnits, Is.EqualTo(270));
            if (previousGridSpend > 0)
                Assert.That(budget.TrySpendForDirectGrid(previousGridSpend), Is.True);

            var time = _battle.CurrentTime;
            var sources = ConfirmedSources();
            var preview = Assess(sources);
            Assert.That(preview.IsReady, Is.True);
            Assert.That(preview.Orders.Count, Is.EqualTo(2));
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(150));
            Assert.That(budget.DirectGridSpentEnergyUnits, Is.EqualTo(previousGridSpend));
            Assert.That(budget.ChargingSpentEnergyUnits, Is.Zero);

            var result = ResolveFire(sources);
            Assert.That(result.IsSuccess, Is.True);
            CollectionAssert.AreEquivalent(new[] { gridOrder.OrderId, pulseOrder.OrderId },
                result.FireExecutions.Select(item => item.OrderId));
            Assert.That(result.FireAssessment.FailedOrders, Is.Empty);
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(expectedStoredEnergy));
            Assert.That(budget.DirectGridSpentEnergyUnits, Is.EqualTo(previousGridSpend + 100));
            Assert.That(budget.ChargingSpentEnergyUnits, Is.EqualTo(expectedCharge));
            Assert.That(budget.RemainingEnergyUnits, Is.EqualTo(270 - previousGridSpend - 100 - expectedCharge));
            Assert.That(_first.Local.LastChargedEnergyUnits, Is.EqualTo(expectedCharge));
            Assert.That(budget.IsClosed && _second.Budget.IsClosed, Is.True);
            Assert.That(_first.Local.Cycle.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(_second.Local.Cycle.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);

            Assert.Throws<InvalidOperationException>(() => ResolveFireAt(time, Array.Empty<BattleMoveRequest>(), sources));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(2));
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(expectedStoredEnergy));
            Assert.That(budget.ChargingSpentEnergyUnits, Is.EqualTo(expectedCharge));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RedistributingOpenPhasePowerDoesNotChangeConfirmedFireReadiness(bool shutDownWeapon)
        {
            StartPlanning();
            var first = Entry(_first);
            var second = Entry(_second);
            ConfirmFire(first, second);
            OpenBudgets();
            var bastion = _first.Participant.Bastion;
            var generator = bastion.Modules.Single(module => module.Position.X == 0);
            var budget = _first.Budget;
            var snapshot = budget.PowerDistribution;
            var energy = budget.RemainingEnergyUnits;

            (shutDownWeapon ? _first.Gun : generator).SetPowerMode(ModulePowerMode.Offline);
            Assert.That(bastion.ResolvePowerDistribution(), Is.SameAs(snapshot));
            Assert.That(budget.RemainingEnergyUnits, Is.EqualTo(energy));
            Assert.That(_first.Gun.EffectivePowerMode, Is.EqualTo(shutDownWeapon
                ? ModulePowerMode.Offline : ModulePowerMode.Active));
            var sources = ConfirmedSources();
            var preview = Assess(sources);
            Assert.That(preview.IsReady, Is.True);
            Assert.That(preview.Orders.Count, Is.EqualTo(shutDownWeapon ? 1 : 2));
            Assert.That(preview.FailedOrders.Count, Is.EqualTo(shutDownWeapon ? 1 : 0));
            if (shutDownWeapon)
            {
                Assert.That(preview.FailedOrders.Single().FailedOrderId, Is.EqualTo(first.Order.OrderId));
                Assert.That(preview.FailedOrders.Single().ResourceFailure.DirectGridFailureReason,
                    Is.EqualTo(WeaponDirectGridAllocationFailureReason.GridNotActive));
            }
            var result = ResolveFire(sources);
            Assert.That(result.IsSuccess, Is.True);
            CollectionAssert.AreEqual(preview.Orders.Select(item => item.Order.OrderId),
                result.FireExecutions.Select(item => item.OrderId));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(shutDownWeapon ? 1 : 2));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(shutDownWeapon ? 0 : 1));
            Assert.That(_second.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(budget.DirectGridSpentEnergyUnits, Is.EqualTo(shutDownWeapon ? 0 : 100));
            Assert.That(budget.IsClosed, Is.True);
            Assert.That(_battle.IsFaulted, Is.False);
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));

            OpenBudgets();
            Assert.That(_first.Budget, Is.Not.SameAs(budget));
            Assert.That(_first.Gun.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Offline));
            if (!shutDownWeapon)
                Assert.That(_first.Budget.InitialEnergyUnits, Is.Zero);
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void RecoveredWeaponUsesProjectedModeRatherThanStaleEffectiveMode()
        {
            StartPlanning();
            var entry = Entry(_first);
            ConfirmFire(entry);
            OpenBudgets();
            var bastion = _first.Participant.Bastion;
            _first.Gun.SetControlState(ModuleControlState.Occupied);
            Assert.That(bastion.ResolvePowerDistribution(), Is.SameAs(_first.Budget.PowerDistribution));
            Assert.That(_first.Gun.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Offline));
            _first.Gun.SetControlState(ModuleControlState.Friendly);
            Assert.That(_first.Gun.RequestedPowerMode, Is.EqualTo(ModulePowerMode.Active));
            var sources = ConfirmedSources();
            Assert.That(Assess(sources).Orders.Single().Order.OrderId, Is.EqualTo(entry.Order.OrderId));
            var result = ResolveFire(sources);
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Single().OrderId, Is.EqualTo(entry.Order.OrderId));
            Assert.That(_first.Gun.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void MissingBudgetStillRejectsUnavailableConfirmedWeapon()
        {
            StartPlanning();
            var order = Entry(_first);
            ConfirmFire(order);
            Assert.That(_first.Mount.TryCancelPreparation(), Is.True);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var sources = _battle.CreateConfirmedFireSources(time,
                new Dictionary<Guid, PhaseGridEnergyBudget>()).ToArray();

            var result = ResolveFire(sources);

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.FireAssessment.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ReadinessRejected));
            Assert.That(result.FireAssessment.ReadinessFailure.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.BudgetMissing));
            Assert.That(result.FireAssessment.FailedOrders, Is.Empty);
            Assert.That(_battle.FireJournal, Is.Empty);
            AssertUnchanged(time, space);
        }

        [TestCase(1)]
        [TestCase(2)]
        public void SendCannotInvalidateCurrentOrFutureConfirmedFire(int firePhase)
        {
            StartPlanning();
            var entry = Entry(_first, Order(_first, phase: firePhase));
            ConfirmFire(entry);
            OpenBudgets();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var sources = ConfirmedSources();
            var localPoint = new BattlePosition(0m, 0m);
            var external = new BattleParticipant(Guid.NewGuid(), _first.Participant.SideId, "Crew",
                _first.Participant.ToBattlePosition(localPoint));
            var send = BattleBrigadeTransferRequest.Send(_first.Participant.Id, _first.Crew.Id, _first.Gun.Id,
                external, new BattleBrigadeTransferAccess(localPoint, 0m));

            var preview = _battle.AssessFirePhase(time, Array.Empty<BattleMoveRequest>(), sources, new[] { send });
            Assert.That(preview.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.TransferConflict));
            Assert.That(preview.FailedOrderId, Is.EqualTo(entry.Order.OrderId));
            var rejected = ResolveFireAt(time, Array.Empty<BattleMoveRequest>(), sources, new[] { send });
            Assert.That(rejected.IsSuccess, Is.False);
            Assert.That(rejected.TransferFailureReason, Is.EqualTo(BattleBrigadeTransferFailureReason.BrigadeReserved));
            Assert.That(rejected.FailedTransfer, Is.SameAs(send));
            Assert.That(_first.Participant.Bastion.IsBrigadeExternal(_first.Crew.Id), Is.False);
            Assert.That(_battle.Space.TryGetParticipant(external.Id, out _), Is.False);
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_battle.FireJournal, Is.Empty);
            AssertUnchanged(time, space);

            var result = ResolveFire(sources);
            Assert.That(result.IsSuccess, Is.True);
            if (firePhase == 2)
            {
                Assert.That(result.FireExecutions, Is.Empty);
                OpenBudgets();
                result = ResolveFire(ConfirmedSources());
            }
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Single().OrderId, Is.EqualTo(entry.Order.OrderId));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void SendAfterLastConfirmedFirePhaseIsAllowed()
        {
            StartPlanning();
            ConfirmFire(Entry(_first));
            OpenBudgets();
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            var time = _battle.CurrentTime;
            var localPoint = new BattlePosition(0m, 0m);
            var external = new BattleParticipant(Guid.NewGuid(), _first.Participant.SideId, "Crew",
                _first.Participant.ToBattlePosition(localPoint));
            var send = BattleBrigadeTransferRequest.Send(_first.Participant.Id, _first.Crew.Id, _first.Gun.Id,
                external, new BattleBrigadeTransferAccess(localPoint, 0m));
            var sources = ConfirmedSources();

            Assert.That(_battle.AssessFirePhase(time, Array.Empty<BattleMoveRequest>(), sources, new[] { send }).IsReady, Is.True);
            var result = ResolveFireAt(time, Array.Empty<BattleMoveRequest>(), sources, new[] { send });

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions, Is.Empty);
            Assert.That(_first.Participant.Bastion.IsBrigadeExternal(_first.Crew.Id), Is.True);
            Assert.That(_battle.Space.TryGetParticipant(external.Id, out _), Is.True);
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(_first.Mount.RemainingCooldownPhases, Is.Zero);
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ExternalCrewReturnOrLossDoesNotBlockConfirmedFirePhase(bool completeLoss)
        {
            var localPoint = new BattlePosition(0m, 0m);
            var external = new BattleParticipant(Guid.NewGuid(), _first.Participant.SideId, "Crew",
                _first.Participant.ToBattlePosition(localPoint));
            StartPlanning(additionalParticipant: external);
            var unavailable = Entry(_first);
            var independent = Entry(_second);
            var later = Entry(_first, Order(_first, phase: 2));
            if (completeLoss)
                ConfirmFire(unavailable, independent);
            else
                ConfirmFire(unavailable, independent, later);

            // Simulate a forced world-state change after planning. Voluntary
            // departure through the coordinator is forbidden by the test above.
            var bastion = _first.Participant.Bastion;
            Assert.That(PhaseTestAccess.ForceExternalPlacement(_first.Local, _first.Crew.Id,
                _first.Gun.Id, external.Id).IsSuccess, Is.True);
            if (completeLoss)
                _first.Crew.ApplyCasualties(_first.Crew.CurrentPersonnel);
            var transfer = completeLoss
                ? BattleBrigadeTransferRequest.CompleteLoss(_first.Participant.Id, _first.Crew.Id, external.Id)
                : BattleBrigadeTransferRequest.Return(_first.Participant.Id, _first.Crew.Id, external.Id, _first.Gun.Id,
                    new BattleBrigadeTransferAccess(localPoint, 0m));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var sources = ConfirmedSources();

            var preview = _battle.AssessFirePhase(time, Array.Empty<BattleMoveRequest>(), sources, new[] { transfer });
            Assert.That(preview.IsReady, Is.True);
            Assert.That(preview.FailedOrders.Single().FailedOrderId, Is.EqualTo(unavailable.Order.OrderId));
            Assert.That(bastion.IsBrigadeExternal(_first.Crew.Id), Is.True);
            var result = ResolveFireAt(time, Array.Empty<BattleMoveRequest>(), sources, new[] { transfer });

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Single().OrderId, Is.EqualTo(independent.Order.OrderId));
            var failure = result.FireAssessment.FailedOrders.Single();
            Assert.That(failure.FailedOrderId, Is.EqualTo(unavailable.Order.OrderId));
            Assert.That(failure.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.CrewNotReady));
            Assert.That(failure.CrewFailureReason, Is.EqualTo(completeLoss
                ? WeaponActionCrewFailureReason.BrigadeDisbanded : WeaponActionCrewFailureReason.BrigadeNotDeployed));
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_battle.Space.TryGetParticipant(external.Id, out _), Is.False);
            Assert.That(bastion.IsBrigadeExternal(_first.Crew.Id), Is.False);
            Assert.That(_first.Crew.IsDisbanded, Is.EqualTo(completeLoss));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));

            OpenBudgets();
            var next = ResolveFire(ConfirmedSources());
            Assert.That(next.IsSuccess, Is.True);
            if (completeLoss)
                Assert.That(next.FireExecutions, Is.Empty);
            else
                Assert.That(next.FireExecutions.Single().OrderId, Is.EqualTo(later.Order.OrderId));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(completeLoss ? 1 : 2));
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ManagedFireBatchRequiresCoordinatorAuthority(bool confirmedShot)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: true);
            StartPlanning();
            var entry = Entry(_first);
            if (confirmedShot)
                ConfirmFire(entry);
            else
                ConfirmFire();
            OpenBudgets();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var energy = _first.Budget.RemainingEnergyUnits;
            var batch = WeaponActionResourceBatch.Prepare(_first.Participant.Bastion,
                new[] { entry.Order.Resources }, _first.Budget);
            Assert.That(batch.IsApproved, Is.True);
            Assert.That(batch.TryCommit(out var commitFailure), Is.False);
            Assert.That(commitFailure, Is.EqualTo(WeaponActionResourceBatchFailureReason.BattleAuthorityRequired));
            Assert.That(batch.TryExecute(out var executeFailure, InitialBrigadeWorkProfiles.CreateCatalog()), Is.False);
            Assert.That(executeFailure, Is.EqualTo(WeaponActionResourceBatchFailureReason.BattleAuthorityRequired));
            Assert.That(batch.IsCommitted, Is.False);
            Assert.That(batch.ExecutedActions, Is.Empty);
            Assert.That(_first.Mount.IsReadyToFire, Is.True);
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(energy));
            Assert.That(_battle.FireJournal, Is.Empty);
            AssertUnchanged(time, space);

            var result = ResolveFire(ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Count, Is.EqualTo(confirmedShot ? 1 : 0));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(confirmedShot ? 1 : 0));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(confirmedShot ? 1900 : 2000));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(confirmedShot ? 100 : 0));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(confirmedShot ? 1 : 0));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void ManagedDirectGridAllocationRequiresCoordinatorAuthority(
            bool preparedBeforeOwnership, bool reuseConfirmedRequestId)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: true);
            var bastion = _first.Participant.Bastion;
            var entry = Entry(_first);
            var resources = entry.Order.Resources;
            var request = new WeaponDirectGridPulseRequest(
                reuseConfirmedRequestId ? resources.RequestId : Guid.NewGuid(),
                resources.WeaponModuleId, resources.MountKey);
            WeaponDirectGridPulseAllocation allocation = null;
            PhaseGridEnergyBudget preexistingBudget = null;
            if (preparedBeforeOwnership)
            {
                preexistingBudget = bastion.GetOrCreatePhaseGridEnergyBudget(1, 1,
                    BastionTurnSession.DefaultEnergyUnitsPerPowerUnitPerPhase);
                allocation = WeaponDirectGridPulseAllocation.Prepare(bastion,
                    preexistingBudget, new[] { request });
                Assert.That(allocation.IsApproved, Is.True);
            }

            StartPlanning();
            ConfirmFire(entry);
            OpenBudgets();
            if (preparedBeforeOwnership)
                Assert.That(_first.Budget, Is.SameAs(preexistingBudget));
            else
                allocation = WeaponDirectGridPulseAllocation.Prepare(bastion,
                    _first.Budget, new[] { request });

            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var energy = _first.Budget.RemainingEnergyUnits;
            Assert.That(allocation.IsApproved, Is.True);
            Assert.That(allocation.TotalRequiredEnergyUnits, Is.EqualTo(100));
            for (int attempt = 0; attempt < 2; attempt++)
            {
                Assert.That(allocation.TryCommit(out var failure), Is.False);
                Assert.That(failure, Is.EqualTo(
                    WeaponDirectGridAllocationFailureReason.BattleAuthorityRequired));
                Assert.That(allocation.IsCommitted, Is.False);
            }

            // Reassessment must see neither an occupied request ID nor mount.
            Assert.That(WeaponDirectGridPulseAllocation.Prepare(bastion,
                _first.Budget, new[] { request }).IsApproved, Is.True);
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(energy));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_first.Mount.IsReadyToFire, Is.True);
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(_battle.FireJournal, Is.Empty);
            AssertUnchanged(time, space);

            var result = ResolveFire(ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Count, Is.EqualTo(1));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(1900));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(energy - 100));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void PlanRejectsWrongSourceMapping()
        {
            StartPlanning();
            RejectPlan(BattleFirePlanningFailureReason.SourceMismatch, new BattleFirePlanEntry(_second.Mapping, Order(_first)));
        }

        [Test]
        public void PlanRejectsInconsistentMappingsForSameSource()
        {
            StartPlanning();
            var other = new BastionBattleGridMapping(_first.Participant, 10m, 10m, default);
            RejectPlan(BattleFirePlanningFailureReason.SourceMappingConflict, Entry(_first),
                new BattleFirePlanEntry(other, Order(_first, phase: 2)));
        }

        [TestCase(BattleFacing.Right, false)]
        [TestCase(BattleFacing.Right, true)]
        [TestCase(BattleFacing.Left, false)]
        [TestCase(BattleFacing.Left, true)]
        public void ExteriorFirePlanRejectsPartialMappingBeforeEitherClockAdvances(BattleFacing facing, bool offset)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, facing,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 1000m),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            StartPlanning();
            var time = _battle.CurrentTime;
            var order = Order(_first);
            var partial = new BastionBattleGridMapping(_first.Participant, 5m, 10m,
                new BattlePosition(offset ? 5m : 0m, 0m));

            RejectPlan(BattleFirePlanningFailureReason.SourceMappingConflict, new BattleFirePlanEntry(partial, order));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(_first.Local.Cycle.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(_second.Local.Cycle.Stage, Is.EqualTo(TurnStage.Planning));

            ConfirmFire(Entry(_first, order));
            Assert.That(_battle.ConfirmedFirePlan.Single().Mapping, Is.SameAs(_first.Mapping));
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.ActionResolution));
            Assert.That(_first.Local.Cycle.Stage, Is.EqualTo(TurnStage.ActionResolution));
            Assert.That(_second.Local.Cycle.Stage, Is.EqualTo(TurnStage.ActionResolution));
            OpenBudgets();
            var result = Assess(new BattleFireSourceRequest(partial, _first.Budget, new[] { order }));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ConfirmedPlanMismatch));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_battle.FireJournal, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ScenarioExteriorFireRejectsPartialMappingWithoutSpending(bool offset)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 1000m),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            Start();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var partial = new BastionBattleGridMapping(_first.Participant, 5m, 10m,
                new BattlePosition(offset ? 5m : 0m, 0m));
            var sources = new[] { new BattleFireSourceRequest(partial, _first.Budget, new[] { Order(_first) }) };
            var preview = Assess(sources);
            Assert.That(preview.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ReadinessRejected));
            Assert.That(preview.ReadinessFailure.SpatialFailure.FailureReason,
                Is.EqualTo(BattleFireOrderFailureReason.SourceMappingInvalid));
            Assert.That(ResolveFire(sources).IsSuccess, Is.False);
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_battle.FireJournal, Is.Empty);
            AssertUnchanged(time, space);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LegacyLocalLaunchStillAcceptsPartialMapping(bool offset)
        {
            StartPlanning();
            var partial = new BastionBattleGridMapping(_first.Participant, 8m, 10m,
                new BattlePosition(offset ? 4m : 0m, 0m));
            var order = Order(_first);
            ConfirmFire(new BattleFirePlanEntry(partial, order));
            OpenBudgets();
            var result = ResolveFire(ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Single().OrderId, Is.EqualTo(order.OrderId));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void PlanRejectsMissingRequiredCrew()
        {
            StartPlanning();
            var original = Order(_first);
            var resources = new WeaponActionResourceRequest(original.OrderId, _first.Gun.Id, "main");
            var order = new BattleFireOrder(original.SourceParticipantId, resources, original.Target, 1, 1, original.LocalLaunchPoint);
            RejectPlan(BattleFirePlanningFailureReason.CrewAssignmentMismatch, Entry(_first, order));
        }

        [Test]
        public void PlanRejectsCrewWithReservedLocalActionBeforeEitherClockAdvances()
        {
            StartPlanning();
            var preparation = new PrepareWeaponMountOrder(Guid.NewGuid(), _first.Crew.Id, _first.Gun.Id, "main");
            Assert.That(_first.Local.Draft.TryAddOrderWithReservation(preparation, new PhaseReservation(preparation.OrderId, 1, _first.Crew.Id)), Is.True);
            RejectPlan(BattleFirePlanningFailureReason.BrigadeReserved, Entry(_first));
            ConfirmFire(Entry(_second));
        }

        [Test]
        public void PlanRejectsOrderIdCollisionWithLocalPlan()
        {
            StartPlanning();
            var order = Order(_first);
            var preparation = new PrepareWeaponMountOrder(order.OrderId, _first.Crew.Id, _first.Gun.Id, "main");
            Assert.That(_first.Local.Draft.TryAddOrderWithReservation(preparation, new PhaseReservation(preparation.OrderId, 2, _first.Crew.Id)), Is.True);
            RejectPlan(BattleFirePlanningFailureReason.LocalOrderConflict, Entry(_first, order));
        }

        [Test]
        public void PlannedFireCannotBeOmittedThroughMovementOnlyApi()
        {
            StartPlanning();
            var entry = Entry(_first);
            ConfirmFire(entry);
            OpenBudgets();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var movement = _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>());
            Assert.That(movement.IsSuccess, Is.False);
            Assert.That(movement.FailureReason, Is.EqualTo(BattleMovementFailureReason.ConfirmedFirePlanRequired));
            Assert.That(movement.FailedParticipantId, Is.EqualTo(_first.Participant.Id));
            Assert.That(ResolveFire().FireAssessment.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ConfirmedPlanMismatch));
            Assert.That(_battle.FireJournal, Is.Empty);
            AssertUnchanged(time, space);
        }

        [Test]
        public void ConfirmedOrderCannotBeReplacedWithSameIdAndDifferentTarget()
        {
            StartPlanning();
            var entry = Entry(_first);
            ConfirmFire(entry);
            OpenBudgets();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var changed = Order(_first, entry.Order.OrderId, BattleAimTarget.AtWorldPoint(default));
            var result = ResolveFire(Source(_first, changed));
            Assert.That(result.FireAssessment.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ConfirmedPlanMismatch));
            Assert.That(result.FireAssessment.FailedOrderId, Is.EqualTo(entry.Order.OrderId));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            AssertUnchanged(time, space);
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
        }

        [Test]
        public void ConfirmedOrderCannotUseSubstitutedMapping()
        {
            StartPlanning();
            var entry = Entry(_first);
            ConfirmFire(entry);
            OpenBudgets();
            var other = new BastionBattleGridMapping(_first.Participant, 10m, 10m, default);
            var result = Assess(new BattleFireSourceRequest(other, _first.Budget, new[] { entry.Order }));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ConfirmedPlanMismatch));
        }

        [Test]
        public void EmptyConfirmedPlanRejectsUnplannedFire()
        {
            StartPlanning();
            ConfirmFire();
            OpenBudgets();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            Assert.That(ResolveFire(Source(_first, Order(_first))).FireAssessment.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ConfirmedPlanMismatch));
            AssertUnchanged(time, space);
            Assert.That(ResolveFire().IsSuccess, Is.True);
            Assert.That(_battle.FireJournal, Is.Empty);
        }

        [Test]
        public void ConfirmedSourcesExecuteOnlyCurrentPhaseAndPublishStableJournalSnapshots()
        {
            StartPlanning(actionPhaseCount: 3);
            Assert.That(_battle.FireJournal, Is.Empty);
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            Assert.That(_battle.LastDirectFlightSteps, Is.Empty);
            Assert.That(_battle.LastInstantBeamSteps, Is.Empty);
            Assert.That(_battle.LastEnvelopeContacts, Is.Empty);
            Assert.That(_battle.LastDeliveryContactOrders, Is.Empty);
            Assert.That(_battle.LastDeliveryImpactResolutions, Is.Empty);
            Assert.That(_battle.LastInteriorEntryAssessments, Is.Empty);
            Assert.That(_battle.LastTerminalBeamModuleEffects, Is.Empty);
            Assert.That(_battle.LastInteriorAreaPlans, Is.Empty);
            Assert.That(_battle.LastInteriorAreaProtectionResolutions, Is.Empty);
            Assert.That(_battle.LastAreaEffectGeometries, Is.Empty);
            Assert.That(_battle.LastAreaPropagationPlans, Is.Empty);
            Assert.That(_battle.LastAreaProtectionResolutions, Is.Empty);
            var first = Entry(_first);
            var second = Entry(_second, Order(_second, phase: 2));
            ConfirmFire(second, first);
            OpenBudgets();
            var empty = _battle.FireJournal;
            var phaseOne = ResolveFire(ConfirmedSources());
            Assert.That(phaseOne.IsSuccess, Is.True);
            AssertPublishedPhase(phaseOne);
            Assert.That(empty, Is.Empty);
            var history = _battle.FireJournal;
            Assert.That(history.Single(), Is.SameAs(phaseOne.FireExecutions.Single()));
            Assert.That(history.Single().OrderId, Is.EqualTo(first.Order.OrderId));
            OpenBudgets();
            var flights = _battle.ActiveDirectFlights;
            var rejected = ResolveFireAt(_battle.CurrentTime,
                new[] { new BattleMoveRequest(_target.Id, 10000m) }, ConfirmedSources());
            Assert.That(rejected.IsSuccess, Is.False);
            AssertPublishedPhase(phaseOne);
            Assert.That(_battle.FireJournal, Is.SameAs(history));
            Assert.That(_battle.ActiveDirectFlights, Is.SameAs(flights));
            var phaseTwo = ResolveFire(ConfirmedSources());
            Assert.That(phaseTwo.IsSuccess, Is.True);
            AssertPublishedPhase(phaseTwo);
            Assert.That(history.Count, Is.EqualTo(1));
            CollectionAssert.AreEqual(new[] { first.Order.OrderId, second.Order.OrderId }, _battle.FireJournal.Select(item => item.OrderId));
            Assert.That(_battle.FireJournal[1], Is.SameAs(phaseTwo.FireExecutions.Single()));
            var finalHistory = _battle.FireJournal;
            var phaseThree = ResolveFire();
            Assert.That(phaseThree.IsSuccess, Is.True);
            AssertPublishedPhase(phaseThree);
            Assert.That(phaseThree.FireExecutions, Is.Empty);
            Assert.That(phaseThree.InstantBeamSteps, Is.Empty);
            Assert.That(phaseThree.DirectFlightSteps, Is.Empty);
            Assert.That(phaseThree.DeliveryImpactResolutions, Is.Empty);
            Assert.That(phaseThree.ReleasedAreaEffects, Is.Empty);
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            Assert.That(_battle.FireJournal, Is.SameAs(finalHistory));
            Assert.That(phaseTwo.InstantBeamSteps.Count, Is.EqualTo(1));
            _battle.BeginNextTurn(_battle.CurrentTime);
            Assert.That(_battle.ConfirmedFirePlan, Is.Null);
            Assert.That(_battle.FireJournal, Is.SameAs(finalHistory));
            AssertPublishedPhase(phaseThree);
        }

        private void AssertPublishedPhase(BattleSpatialPhaseResult result)
        {
            Assert.That(_battle.LastDirectFlightSteps, Is.SameAs(result.DirectFlightSteps));
            Assert.That(_battle.LastInstantBeamSteps, Is.SameAs(result.InstantBeamSteps));
            Assert.That(_battle.LastEnvelopeContacts, Is.SameAs(result.EnvelopeContacts));
            Assert.That(_battle.LastDeliveryContactOrders, Is.SameAs(result.DeliveryContactOrders));
            Assert.That(_battle.LastDeliveryImpactResolutions, Is.SameAs(result.DeliveryImpactResolutions));
            Assert.That(_battle.LastInteriorEntryAssessments, Is.SameAs(result.InteriorEntryAssessments));
            Assert.That(_battle.LastTerminalBeamModuleEffects, Is.SameAs(result.TerminalBeamModuleEffects));
            Assert.That(_battle.LastInteriorAreaPlans, Is.SameAs(result.InteriorAreaPlans));
            Assert.That(_battle.LastInteriorAreaProtectionResolutions, Is.SameAs(result.InteriorAreaProtectionResolutions));
            Assert.That(_battle.LastAreaEffectGeometries, Is.SameAs(result.AreaEffectGeometries));
            Assert.That(_battle.LastAreaPropagationPlans, Is.SameAs(result.AreaPropagationPlans));
            Assert.That(_battle.LastAreaProtectionResolutions, Is.SameAs(result.AreaProtectionResolutions));
        }

        [Test]
        public void FailedPlannedFireDoesNotBlockIndependentSource()
        {
            StartPlanning();

            var first = Entry(_first);
            var second = Entry(_second);

            ConfirmFire(first, second);
            OpenBudgets();

            Assert.That(_second.Mount.TryCancelPreparation(), Is.True);

            var history = _battle.FireJournal;
            var time = _battle.CurrentTime;
            var sources = ConfirmedSources();

            var result = ResolveFire(sources);

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Count, Is.EqualTo(1));
            Assert.That(result.FireExecutions.Single().OrderId,
                Is.EqualTo(first.Order.OrderId));

            Assert.That(result.FireAssessment.FailedOrders.Count,
                Is.EqualTo(1));

            var failed = result.FireAssessment.FailedOrders.Single();

            Assert.That(failed.FailedOrderId,
                Is.EqualTo(second.Order.OrderId));

            Assert.That(failed.ResourceFailure.ResourceFailureReason,
                Is.EqualTo(WeaponResourceReadinessFailureReason.WeaponNotReady));

            Assert.That(history, Is.Empty);
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));

            Assert.That(_first.Budget.DirectGridSpentEnergyUnits,
                Is.EqualTo(100));

            Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.Zero);

            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_second.Mount.RecordedShotCount, Is.Zero);

            Assert.That(_battle.CurrentTime.CurrentActionPhase,
                Is.EqualTo(2));

            Assert.That(_battle.IsFaulted, Is.False);

            Assert.Throws<InvalidOperationException>(() =>
                ResolveFireAt(
                    time,
                    Array.Empty<BattleMoveRequest>(),
                    sources));

            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        [Test]
        public void OrdinaryConfirmationCannotDowngradePlannedBattleOnNextTurn()
        {
            StartPlanning();
            ConfirmFire();
            Assert.That(ResolveFire().IsSuccess, Is.True);
            Assert.That(ResolveFire().IsSuccess, Is.True);
            _battle.BeginNextTurn(_battle.CurrentTime);
            Assert.That(_battle.TryConfirmPlanning(_battle.CurrentTime, out _), Is.True);
            Assert.That(_battle.ConfirmedFirePlan, Is.Empty);
            OpenBudgets();
            Assert.That(ResolveFire(Source(_first, Order(_first, turn: 2))).FireAssessment.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ConfirmedPlanMismatch));
            Assert.That(_battle.FireJournal, Is.Empty);
        }

        [Test]
        public void PlannedOrderIdCannotReuseAnAlreadyJournaledIdInLaterTurn()
        {
            StartPlanning();
            var entry = Entry(_first);
            ConfirmFire(entry);
            OpenBudgets();
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            Assert.That(ResolveFire().IsSuccess, Is.True);
            _battle.BeginNextTurn(_battle.CurrentTime);
            var time = _battle.CurrentTime;
            Assert.That(_battle.TryConfirmPlanningWithFire(time, new[] { Entry(_first, Order(_first, entry.Order.OrderId, turn: 2)) },
                out var failure, out var failedId), Is.False);
            Assert.That(failure, Is.EqualTo(BattleFirePlanningFailureReason.DuplicateOrder));
            Assert.That(failedId, Is.EqualTo(entry.Order.OrderId));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SecondLocalPreparationFailureDoesNotCommitFirstParticipant(bool withFire)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: true);
            var missingProfile = new Brigade(2, BrigadeType.Mechanic, 3, 6);
            Assert.That(_second.Participant.Bastion.TryAddBrigade(missingProfile), Is.True);
            Assert.That(_second.Participant.Bastion.TryDeployBrigadeToModule(missingProfile.Id, _second.Gun.Id).IsSuccess, Is.True);

            // Without a generator the second gun would be shed on power commit.
            _second.Participant.Bastion.Modules.Single(module => module.Position.X == 0).SetPowerMode(ModulePowerMode.Offline);
            var profiles = new BrigadeWorkProfileCatalog(InitialBrigadeWorkProfiles.CreateCatalog().All
                .Where(profile => profile.BrigadeType != BrigadeType.Mechanic));
            StartPlanning(profiles);

            PrepareWeaponMountOrder preparation = null;
            if (!withFire)
            {
                Assert.That(_first.Mount.TryCancelPreparation(), Is.True);
                preparation = new PrepareWeaponMountOrder(Guid.NewGuid(), _first.Crew.Id, _first.Gun.Id, "main");
                Assert.That(_first.Local.Draft.TryAddOrderWithReservation(preparation,
                    new PhaseReservation(preparation.OrderId, 1, _first.Crew.Id)), Is.True);
            }

            Assert.That(_battle.TryConfirmPlanning(_battle.CurrentTime, out _), Is.True);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            Assert.That(_battle.TryOpenPhaseGridEnergyBudget(time, _first.Participant.Id, out _first.Budget), Is.True);
            var energy = _first.Budget.RemainingEnergyUnits;
            var journal = _battle.FireJournal;
            var moves = new[] { new BattleMoveRequest(_target.Id, 10m) };
            var sources = withFire ? new[] { Source(_first, Order(_first)) } : Array.Empty<BattleFireSourceRequest>();

            var failure = Assert.Throws<InvalidOperationException>(() => ResolveFireAt(time, moves, sources));
            Assert.That(failure.InnerException, Is.TypeOf<KeyNotFoundException>());
            Assert.That(failure.Message, Does.Contain(_second.Participant.Id.ToString()));
            AssertUnchanged(time, space);
            Assert.That(_battle.FireJournal, Is.SameAs(journal));
            Assert.That(_first.Local.Cycle.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(_second.Local.Cycle.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(_first.Local.ExecutionRegistry.Count, Is.Zero);
            Assert.That(_second.Local.ExecutionRegistry.Count, Is.Zero);
            Assert.That(_first.Mount.Stage, Is.EqualTo(withFire ? WeaponMountStage.ReadyToFire : WeaponMountStage.Idle));
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(energy));
            Assert.That(_first.Budget.IsClosed, Is.False);
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(_second.Gun.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));

            Assert.That(_battle.IsFaulted, Is.False);
            Assert.That(_first.Local.GetCurrentPhaseGridEnergyBudget(), Is.SameAs(_first.Budget));

            // Correct the scenario and retry the exact same time token and intentions.
            Assert.That(_second.Participant.Bastion.TryUndeployBrigade(missingProfile.Id).IsSuccess, Is.True);
            var result = ResolveFireAt(time, moves, sources);
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_second.Gun.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Offline));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(withFire ? 1 : 0));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(withFire ? 1900 : 2000));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(withFire ? 1 : 0));
            if (!withFire)
                Assert.That(_first.Local.ExecutionRegistry.TryGet(preparation.OrderId, out var state) && state.IsCompleted, Is.True);

            var last = _first.Local.LastPhaseResult;
            Assert.Throws<InvalidOperationException>(() => ResolveFireAt(time, moves, sources));
            Assert.That(_first.Local.LastPhaseResult, Is.SameAs(last));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(withFire ? 1 : 0));
        }

        [Test]
        public void FailureAfterCommittedFirePreservesPreviousPublicationAndPreventsReplay()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: true);
            StartPlanning(actionPhaseCount: 4);
            var earlier = Entry(_second);
            var interrupted = Entry(_first, Order(_first, phase: 2));
            ConfirmFire(earlier, interrupted);
            OpenBudgets();
            var previousPublication = ResolveFire(ConfirmedSources());
            Assert.That(previousPublication.IsSuccess, Is.True);
            AssertPublishedPhase(previousPublication);
            Assert.That(_battle.FireJournal.Single().OrderId, Is.EqualTo(earlier.Order.OrderId));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));

            OpenBudgets();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var journal = _battle.FireJournal;
            var flights = _battle.ActiveDirectFlights;
            var lastFlightSteps = _battle.LastDirectFlightSteps;
            var lastBeamSteps = _battle.LastInstantBeamSteps;
            var lastFirst = _first.Local.LastPhaseResult;
            var lastSecond = _second.Local.LastPhaseResult;
            var sources = ConfirmedSources();
            var moves = new[] { new BattleMoveRequest(_target.Id, 10m) };
            var energy = _first.Budget.RemainingEnergyUnits;
            var secondEnergy = _second.Budget.RemainingEnergyUnits;
            Assert.That(_battle.AssessFirePhase(time, moves, sources,
                Array.Empty<BattleBrigadeTransferRequest>()).Orders.Single().Order.OrderId,
                Is.EqualTo(interrupted.Order.OrderId));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_battle.IsFaulted, Is.False);

            // Only a test may inject an impossible flight. The phase owner
            // consumes it after weapon execution, not during preflight.
            BastionMarch.Simulation.EditModeTests.Support.PhaseTestAccess.SetActiveDirectFlights(_battle,
                Array.AsReadOnly(new BattleDirectProjectileFlight[] { null }));
            Assert.Catch(() => ResolveFireAt(time, moves, sources));

            AssertFaultedState();
            // Remove the injected corruption. The already committed action
            // still makes replay unsafe, even with valid flight state again.
            BastionMarch.Simulation.EditModeTests.Support.PhaseTestAccess.SetActiveDirectFlights(_battle, flights);
            Assert.Throws<InvalidOperationException>(() => ResolveFireAt(time, moves, sources));
            AssertFaultedState();
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, moves));
            AssertFaultedState();

            // The already issued budgets remain inspectable, but reopening through
            // either retained local session is forbidden after the fault.
            Assert.Throws<InvalidOperationException>(() => _first.Local.GetCurrentPhaseGridEnergyBudget());
            Assert.Throws<InvalidOperationException>(() => _second.Local.GetCurrentPhaseGridEnergyBudget());
            AssertFaultedBudgetRejectsWrites(_first.Budget);
            AssertFaultedBudgetRejectsWrites(_second.Budget);
            AssertFaultedState();

            void AssertFaultedState()
            {
                Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
                Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(energy - 100));
                Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(1900));
                Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
                Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.Zero);
                Assert.That(_second.Budget.RemainingEnergyUnits, Is.EqualTo(secondEnergy));
                Assert.That(_second.Mount.RecordedShotCount, Is.EqualTo(1));
                Assert.That(_battle.IsFaulted, Is.True);
                Assert.That(_battle.CurrentTime, Is.SameAs(time));
                Assert.That(_battle.Space, Is.SameAs(space));
                Assert.That(_battle.FireJournal, Is.SameAs(journal));
                Assert.That(journal.Single().OrderId, Is.EqualTo(earlier.Order.OrderId));
                Assert.That(_battle.LastDirectFlightSteps, Is.SameAs(lastFlightSteps));
                Assert.That(_battle.LastInstantBeamSteps, Is.SameAs(lastBeamSteps));
                AssertPublishedPhase(previousPublication);
                Assert.That(_first.Local.LastPhaseResult, Is.SameAs(lastFirst));
                Assert.That(_second.Local.LastPhaseResult, Is.SameAs(lastSecond));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InvalidRouteProgressIsDetectedBeforeAnyBattlePhaseCommit(bool withFire)
        {
            var bastion = _second.Participant.Bastion;
            var middle = Install(bastion, 2);
            var end = Install(bastion, 3);
            void Connect(ModuleInstance from, ModuleInstance to)
            {
                Assert.That(bastion.TryGetModuleAdjacency(from.Id, to.Id, out ModuleAdjacency adjacency), Is.True);
                Assert.That(bastion.TryInstallPassage(from.Id, to.Id, adjacency.SharedBoundaries[0],
                    ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional).IsSuccess, Is.True);
            }
            Connect(_second.Gun, middle);
            Connect(middle, end);
            StartPlanning();
            var planning = _second.Local.TryPlanRoute(_second.Crew.Id, end.Id, 1);
            Assert.That(planning.IsSuccess, Is.True);
            var route = planning.RoutePlan;
            Assert.That(route.TotalStepCount, Is.EqualTo(2));
            if (withFire)
                ConfirmFire(Entry(_first));
            else
                ConfirmFire();
            OpenBudgets();

            // Simulate inconsistent persisted bookkeeping without introducing
            // a new public mutation API. The actual brigade is still at step 0.
            PhaseTestAccess.SetRouteCompletedStepCount(route, 1);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var journal = _battle.FireJournal;
            long firstEnergy = _first.Budget.RemainingEnergyUnits;
            long secondEnergy = _second.Budget.RemainingEnergyUnits;
            var sources = ConfirmedSources();
            var moves = new[] { new BattleMoveRequest(_target.Id, 10m) };

            var error = Assert.Throws<InvalidOperationException>(() => ResolveFireAt(time, moves, sources));
            Assert.That(error.Message, Does.Contain(_second.Participant.Id.ToString()));
            Assert.That(error.InnerException.Message, Does.Contain("Prepared move does not match route progress"));
            AssertUnchanged(time, space);
            Assert.That(_battle.FireJournal, Is.SameAs(journal));
            Assert.That(_first.Local.Cycle.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(_second.Local.Cycle.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(_first.Local.ExecutionRegistry.Count, Is.Zero);
            Assert.That(_second.Local.ExecutionRegistry.Count, Is.Zero);
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(firstEnergy));
            Assert.That(_second.Budget.RemainingEnergyUnits, Is.EqualTo(secondEnergy));
            Assert.That(_first.Budget.IsClosed || _second.Budget.IsClosed, Is.False);
            Assert.That(bastion.TryGetBrigadeLocation(_second.Crew.Id, out var before), Is.True);
            Assert.That(before, Is.SameAs(_second.Gun));
            Assert.That(route.CompletedStepCount, Is.EqualTo(1));

            // Restore the corrupt bookkeeping and retry the unchanged phase.
            PhaseTestAccess.SetRouteCompletedStepCount(route, 0);
            Assert.That(ResolveFireAt(time, moves, sources).IsSuccess, Is.True);
            Assert.That(route.CompletedStepCount, Is.EqualTo(1));
            Assert.That(bastion.TryGetBrigadeLocation(_second.Crew.Id, out var actual), Is.True);
            Assert.That(actual, Is.SameAs(middle));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(withFire ? 1 : 0));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(withFire ? 1 : 0));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_first.Budget.IsClosed && _second.Budget.IsClosed, Is.True);

            OpenBudgets();
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            Assert.That(route.IsCompleted, Is.True);
            Assert.That(bastion.TryGetBrigadeLocation(_second.Crew.Id, out var final), Is.True);
            Assert.That(final, Is.SameAs(end));
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void InvalidWorkStartOnSecondParticipantIsDetectedBeforeAnyFireCommit()
        {
            var mechanic = new Brigade(2, BrigadeType.Mechanic, 3, 6);
            Assert.That(_second.Participant.Bastion.TryAddBrigade(mechanic), Is.True);
            Assert.That(_second.Participant.Bastion.TryDeployBrigadeToModule(mechanic.Id, _second.Gun.Id).IsSuccess, Is.True);
            Start();

            // Deliberately corrupt one side of the occupancy relation via test-only access.
            Assert.That(BastionMarch.Simulation.EditModeTests.Support.PhaseTestAccess.SetModuleOccupancy(_second.Gun, mechanic.Id, false), Is.True);
            Assert.That(_second.Gun.OccupyingBrigadeIds, Has.No.Member(mechanic.Id));
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var journal = _battle.FireJournal;
            var energy = _first.Budget.RemainingEnergyUnits;
            var source = Source(_first, Order(_first));

            var error = Assert.Throws<InvalidOperationException>(() => ResolveFire(source));
            Assert.That(error.Message, Does.Contain(_second.Participant.Id.ToString()));
            Assert.That(error.InnerException.Message, Does.Contain("Work-start occupancy or working state is invalid"));
            AssertUnchanged(time, space);
            Assert.That(_battle.FireJournal, Is.SameAs(journal));
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(energy));
            Assert.That(_first.Budget.IsClosed || _second.Budget.IsClosed, Is.False);
            Assert.That(_first.Local.ExecutionRegistry.Count, Is.Zero);
            Assert.That(_second.Local.ExecutionRegistry.Count, Is.Zero);

            Assert.That(BastionMarch.Simulation.EditModeTests.Support.PhaseTestAccess.SetModuleOccupancy(_second.Gun, mechanic.Id, true), Is.True);
            Assert.That(ResolveFire(source).IsSuccess, Is.True);
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            CollectionAssert.Contains(_second.Gun.WorkingBrigadeIds, mechanic.Id);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FireAndIndependentWeaponWorkAdvanceTogetherWithinOneBastion(bool reloading)
        {
            var bastion = _first.Participant.Bastion;
            // Zero nominal gunners gives exactly one work unit for this fixture.
            // The second mount deliberately has different timing from the first.
            var slowGun = Install(bastion, 2, new WeaponMountFeatureDefinition("slow", "test.slow", WeaponDeliveryMode.InstantBeam,
                0, 2, 2, 3, 2, 0));
            var crew = new Brigade(2, BrigadeType.Gunner, 3, 6);
            Assert.That(bastion.TryAddBrigade(crew), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(crew.Id, slowGun.Id).IsSuccess, Is.True);
            Assert.That(slowGun.TryGetWeaponMount("slow", out var slow), Is.True);

            if (reloading)
            {
                Assert.That(slow.TryBeginPreparation(), Is.True);
                for (int i = 0; i < 4; i++)
                    Assert.That(slow.TryAdvanceActionPhase(), Is.True);
                Assert.That(slow.TryRecordShot(), Is.True);
            }

            Start(plan: session =>
            {
                for (int phase = 1; phase <= 2; phase++)
                {
                    ITurnOrder order = reloading
                        ? (ITurnOrder)new ReloadWeaponMountOrder(Guid.NewGuid(), crew.Id, slowGun.Id, "slow")
                        : new PrepareWeaponMountOrder(Guid.NewGuid(), crew.Id, slowGun.Id, "slow");
                    Assert.That(session.Draft.TryAddOrderWithReservation(order,
                        new PhaseReservation(order.OrderId, phase, crew.Id)), Is.True);
                }
            });

            var firstPhase = ResolveFire(Source(_first, Order(_first)));
            Assert.That(firstPhase.IsSuccess, Is.True);
            Assert.That(firstPhase.FireExecutions.Count, Is.EqualTo(1));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_first.Mount.RemainingCooldownPhases, Is.EqualTo(1));
            Assert.That(_first.Local.LastPhaseResult.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(slow.IsReadyToFire, Is.False);
            if (reloading)
            {
                Assert.That(slow.RemainingReloadPhases, Is.EqualTo(2));
                Assert.That(slow.RemainingCooldownPhases, Is.EqualTo(1));
            }
            else
            {
                Assert.That(slow.Stage, Is.EqualTo(WeaponMountStage.Preparing));
                Assert.That(slow.PreparationProgress, Is.EqualTo(1));
            }

            Assert.That(_battle.TryResolvePhase(_battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(_first.Mount.RemainingCooldownPhases, Is.Zero);
            Assert.That(_first.Local.LastPhaseResult.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(slow.IsReadyToFire, Is.False);
            if (reloading)
            {
                Assert.That(slow.RemainingReloadPhases, Is.EqualTo(1));
                Assert.That(slow.RemainingCooldownPhases, Is.Zero);
            }
            else
            {
                Assert.That(slow.Stage, Is.EqualTo(WeaponMountStage.Aiming));
                Assert.That(slow.PreparationProgress, Is.EqualTo(2));
                Assert.That(slow.AimingProgress, Is.Zero);
            }
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        [Test]
        public void MixedConfirmedFireFailuresPreserveMovementAndIndependentShots()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right, magazine: true);
            var bastion = _first.Participant.Bastion;
            var gun = Install(bastion, 2,
                new WeaponMountFeatureDefinition("a", "test.a", WeaponDeliveryMode.InstantBeam,
                    0, 0, 0, 1, 1, 100, energySupplyMode: WeaponEnergySupplyMode.DirectGrid),
                new WeaponMountFeatureDefinition("b", "test.b", WeaponDeliveryMode.InstantBeam,
                    0, 0, 0, 1, 1, 100, energySupplyMode: WeaponEnergySupplyMode.DirectGrid));
            Assert.That(gun.TryGetWeaponMount("a", out var a), Is.True);
            Assert.That(gun.TryGetWeaponMount("b", out var b), Is.True);
            Assert.That(a.TryBeginPreparation(), Is.True);
            Assert.That(b.TryBeginPreparation(), Is.True);
            StartPlanning();
            var dry = Entry(_first);
            var independent = Entry(_second);
            BattleFireOrder MakeOrder(string key) => new BattleFireOrder(_first.Participant.Id,
                new WeaponActionResourceRequest(Guid.NewGuid(), gun.Id, key), dry.Order.Target,
                1, 1, new BattlePosition(25m, 5m));
            var preferred = MakeOrder("a");
            var competing = MakeOrder("b");
            ConfirmFire(Entry(_first, competing), independent, dry, Entry(_first, preferred));
            Assert.That(_first.Mount.Magazine.TryConsumeRounds(1950), Is.True);
            OpenBudgets();
            long previousSpend = _first.Budget.RemainingEnergyUnits - 150;
            Assert.That(_first.Budget.TrySpendForDirectGrid(previousSpend), Is.True);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var sources = ConfirmedSources();
            var moves = new[] { new BattleMoveRequest(_target.Id, 10m) };
            var approvedIds = new[] { preferred.OrderId, independent.Order.OrderId };
            var failedIds = new[] { dry.Order.OrderId, competing.OrderId };

            foreach (var input in new[] { sources, sources.Reverse().ToArray() })
            {
                var preview = _battle.AssessFirePhase(time, moves, input, Array.Empty<BattleBrigadeTransferRequest>());
                Assert.That(preview.IsReady, Is.True);
                CollectionAssert.AreEquivalent(approvedIds, preview.Orders.Select(item => item.Order.OrderId));
                CollectionAssert.AreEquivalent(failedIds, preview.FailedOrders.Select(item => item.FailedOrderId.Value));
                Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(150));
                Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.Zero);
                Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(50));
                Assert.That(a.RecordedShotCount + b.RecordedShotCount, Is.Zero);
                Assert.That(_battle.FireJournal, Is.Empty);
                AssertUnchanged(time, space);
            }

            var result = ResolveFireAt(time, moves, sources.Reverse().ToArray());
            Assert.That(result.IsSuccess, Is.True);
            CollectionAssert.AreEquivalent(approvedIds, result.FireExecutions.Select(item => item.OrderId));
            CollectionAssert.AreEquivalent(approvedIds, _battle.FireJournal.Select(item => item.OrderId));
            CollectionAssert.AreEquivalent(failedIds, result.FireAssessment.FailedOrders.Select(item => item.FailedOrderId.Value));
            var failures = result.FireAssessment.FailedOrders.ToDictionary(item => item.FailedOrderId.Value);
            Assert.That(failures[dry.Order.OrderId].ResourceFailure.ResourceFailureReason,
                Is.EqualTo(WeaponResourceReadinessFailureReason.InsufficientRounds));
            Assert.That(failures[competing.OrderId].DirectGridFailureReason,
                Is.EqualTo(WeaponDirectGridAllocationFailureReason.InsufficientEnergy));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(50));
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(a.RecordedShotCount, Is.EqualTo(1));
            Assert.That(b.RecordedShotCount, Is.Zero);
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(previousSpend + 100));
            Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_battle.Space.TryGetParticipant(_target.Id, out var moved), Is.True);
            Assert.That(moved.Position.X, Is.EqualTo(510m));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_first.Local.Cycle.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_second.Local.Cycle.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
            Assert.Throws<InvalidOperationException>(() => ResolveFireAt(time, moves, sources));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(2));
        }

        [Test]
        public void AllFailedConfirmedShotsAreNotRetriedInLaterPhasesOrTurns()
        {
            StartPlanning();
            var first = Entry(_first);
            var second = Entry(_second);
            ConfirmFire(first, second);
            Assert.That(_first.Mount.TryCancelPreparation(), Is.True);
            Assert.That(_second.Mount.TryCancelPreparation(), Is.True);
            OpenBudgets();
            var time = _battle.CurrentTime;
            var sources = ConfirmedSources();

            var failedPhase = ResolveFire(sources);
            Assert.That(failedPhase.IsSuccess, Is.True);
            Assert.That(failedPhase.FireExecutions, Is.Empty);
            CollectionAssert.AreEquivalent(new[] { first.Order.OrderId, second.Order.OrderId },
                failedPhase.FireAssessment.FailedOrders.Select(item => item.FailedOrderId.Value));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_first.Budget.IsClosed && _second.Budget.IsClosed, Is.True);
            Assert.That(_first.Local.LastPhaseResult.ActionPhase, Is.EqualTo(1));
            Assert.That(_second.Local.LastPhaseResult.ActionPhase, Is.EqualTo(1));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.Throws<InvalidOperationException>(() => ResolveFireAt(time, Array.Empty<BattleMoveRequest>(), sources));

            Assert.That(_second.Mount.TryBeginPreparation(), Is.True);
            OpenBudgets();
            Assert.That(ConfirmedSources(), Is.Empty);
            var nextPhase = ResolveFire(ConfirmedSources());
            Assert.That(nextPhase.IsSuccess, Is.True);
            Assert.That(nextPhase.FireExecutions, Is.Empty);
            Assert.That(nextPhase.FireAssessment.FailedOrders, Is.Empty);
            Assert.That(_second.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_battle.FireJournal, Is.Empty);
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));

            _battle.BeginNextTurn(_battle.CurrentTime);
            var newOrder = Entry(_second, Order(_second, turn: 2));
            ConfirmFire(newOrder);
            OpenBudgets();
            var result = ResolveFire(ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Single().OrderId, Is.EqualTo(newOrder.Order.OrderId));
            Assert.That(result.FireAssessment.FailedOrders, Is.Empty);
            Assert.That(_battle.FireJournal.Single().OrderId, Is.EqualTo(newOrder.Order.OrderId));
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_second.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_battle.CurrentTime.TurnNumber, Is.EqualTo(2));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void UnavailableConfirmedOrderCannotBeOmittedFromExecutionPackage()
        {
            StartPlanning();
            var unavailable = Entry(_first);
            var independent = Entry(_second);
            ConfirmFire(unavailable, independent);
            Assert.That(_first.Mount.TryCancelPreparation(), Is.True);
            OpenBudgets();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var incomplete = new[] { Source(_second, independent.Order) };
            var moves = new[] { new BattleMoveRequest(_target.Id, 10m) };

            var preview = _battle.AssessFirePhase(time, moves, incomplete, Array.Empty<BattleBrigadeTransferRequest>());
            Assert.That(preview.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ConfirmedPlanMismatch));
            Assert.That(preview.FailedOrderId, Is.EqualTo(unavailable.Order.OrderId));
            var rejected = ResolveFireAt(time, moves, incomplete);
            Assert.That(rejected.IsSuccess, Is.False);
            Assert.That(rejected.FireAssessment.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ConfirmedPlanMismatch));
            Assert.That(rejected.FireAssessment.FailedOrders, Is.Empty);
            Assert.That(rejected.FireExecutions, Is.Empty);
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_first.Budget.IsClosed || _second.Budget.IsClosed, Is.False);
            Assert.That(_battle.FireJournal, Is.Empty);
            AssertUnchanged(time, space);

            var result = ResolveFireAt(time, moves, ConfirmedSources());
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireAssessment.FailedOrders.Single().FailedOrderId, Is.EqualTo(unavailable.Order.OrderId));
            Assert.That(result.FireExecutions.Single().OrderId, Is.EqualTo(independent.Order.OrderId));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(_battle.Space.TryGetParticipant(_target.Id, out var moved), Is.True);
            Assert.That(moved.Position.X, Is.EqualTo(510m));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void ManagedBastionRejectsAnotherSessionWithoutAdvancingCooldown()
        {
            StartPlanning();
            ConfirmFire(Entry(_first));
            OpenBudgets();
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            var time = _battle.CurrentTime;
            var profiles = InitialBrigadeWorkProfiles.CreateCatalog();
            var bastion = _first.Participant.Bastion;
            Assert.That(_first.Mount.RemainingCooldownPhases, Is.EqualTo(1));

            Assert.Throws<InvalidOperationException>(() => new BastionTurnSession(bastion, profiles));
            Assert.Throws<InvalidOperationException>(() => new BattleTurnCoordinator(_battle.Space, profiles));

            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_first.Local.Cycle.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_first.Mount.RemainingCooldownPhases, Is.EqualTo(1));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            Assert.That(_first.Mount.RemainingCooldownPhases, Is.Zero);
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(_first.Local.Cycle.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void StandaloneBastionCannotBeClaimedBySecondSessionOrBattle()
        {
            var profiles = InitialBrigadeWorkProfiles.CreateCatalog();
            var bastion = _second.Participant.Bastion;
            var standalone = new BastionTurnSession(bastion, profiles);
            Assert.Throws<InvalidOperationException>(() => new BastionTurnSession(bastion, profiles));
            Assert.Throws<InvalidOperationException>(() => StartPlanning());

            // The first participant was free before the rejected battle.
            var first = new BastionTurnSession(_first.Participant.Bastion, profiles);
            Assert.That(first.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(first.ResolveCurrentPhase().ActionPhase, Is.EqualTo(1));
            Assert.That(standalone.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(standalone.ResolveCurrentPhase().ActionPhase, Is.EqualTo(1));
        }

        private static void AssertPublishedInjuryCannotBeApplied(Brigade crew, CrewBrigadeInjuryAssessment assessment) =>
            FirePhaseScenario.AssertPublishedInjuryCannotBeApplied(crew, assessment);

        [TestCase(false)]
        [TestCase(true)]
        public void BattleInjuryBatchRejectsInvalidLastAssessmentWithoutChangingFirst(bool foreign)
        {
            var first = _first.Crew;
            var second = new Brigade(11, BrigadeType.Mechanic, 3, 3);
            Assert.That(_first.Participant.Bastion.TryAddBrigade(second), Is.True);
            var profile = new CrewCasualtyMoraleProfile(10, 30, 60);
            var firstAssessment = CrewBrigadeInjuryAssessment.Assess(first, new CrewCasualtyCounts(0, 1, 0), profile);
            var lastCrew = foreign ? _second.Crew : second;
            var lastAssessment = CrewBrigadeInjuryAssessment.Assess(lastCrew, new CrewCasualtyCounts(0, 1, 0), profile);
            StartPlanning();
            ConfirmFire();
            if (!foreign)
                second.ChangeMorale(-1);

            // Deliberately invoke the internal batch boundary to test its
            // preflight independently of the event planners.
            var before = (first.CurrentPersonnel, first.LightlyWoundedPersonnel, first.SeverelyWoundedPersonnel, first.Morale);
            var lastBefore = (lastCrew.CurrentPersonnel, lastCrew.LightlyWoundedPersonnel, lastCrew.SeverelyWoundedPersonnel, lastCrew.Morale);
            var error = Assert.Throws<System.Reflection.TargetInvocationException>(() =>
                PhaseTestAccess.CommitBattleCrewInjuries(_first.Local, _first.Participant,
                    new[] { firstAssessment, lastAssessment }));
            Assert.That(error.InnerException, Is.TypeOf<InvalidOperationException>());
            Assert.That((first.CurrentPersonnel, first.LightlyWoundedPersonnel, first.SeverelyWoundedPersonnel, first.Morale),
                Is.EqualTo(before));
            Assert.That((lastCrew.CurrentPersonnel, lastCrew.LightlyWoundedPersonnel, lastCrew.SeverelyWoundedPersonnel, lastCrew.Morale),
                Is.EqualTo(lastBefore));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void ManagedBrigadeRejectsMatchingAssessmentFromIndependentSimulation()
        {
            var crew = _first.Crew;
            var independent = new Brigade(crew.Id, crew.Number, crew.Type, crew.CurrentPersonnel, crew.MaximumPersonnel);
            var assessment = CrewBrigadeInjuryAssessment.Assess(independent, new CrewCasualtyCounts(0, 1, 0));
            StartPlanning();
            ConfirmFire();
            AssertPublishedInjuryCannotBeApplied(crew, assessment);
            independent.ApplyInjuryAssessment(assessment);
            Assert.That(independent.SeverelyWoundedPersonnel, Is.EqualTo(1));
        }

        [Test]
        public void FailedBattleConstructionReleasesUnpublishedSessionOwners()
        {
            var external = new BattleParticipant(Guid.NewGuid(), _first.Participant.SideId, "Crew", default);
            Assert.That(_first.Participant.Bastion.TrySendBrigadeOutside(_first.Crew.Id, _first.Gun.Id, external.Id).IsSuccess, Is.True);

            // A missing external participant invalidates the battle after its
            // local sessions were created. Retry with the correct spatial roster.
            Assert.Throws<InvalidOperationException>(() => StartPlanning());
            var assessment = CrewBrigadeInjuryAssessment.Assess(_first.Crew, new CrewCasualtyCounts(1, 0, 0));
            _first.Crew.ApplyInjuryAssessment(assessment);
            Assert.That(_first.Crew.LightlyWoundedPersonnel, Is.EqualTo(1));
            StartPlanning(additionalParticipant: external);
            ConfirmFire(Entry(_second));
            OpenBudgets();
            Assert.That(ResolveFire(ConfirmedSources()).IsSuccess, Is.True);
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void InvalidSessionConstructorDoesNotClaimBastion()
        {
            var bastion = _first.Participant.Bastion;
            var profiles = InitialBrigadeWorkProfiles.CreateCatalog();
            Assert.Throws<ArgumentNullException>(() => new BastionTurnSession(bastion, null));
            var valid = new BastionTurnSession(bastion, profiles);
            Assert.That(valid.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(valid.ResolveCurrentPhase().ActionPhase, Is.EqualTo(1));
        }

        [Test]
        public void SeparateBastionInstancesWithSameIdHaveIndependentOwners()
        {
            var profiles = InitialBrigadeWorkProfiles.CreateCatalog();
            var id = Guid.NewGuid();
            var first = new BastionTurnSession(new Bastion(id, "First", 1, 1), profiles);
            var second = new BastionTurnSession(new Bastion(id, "Second", 1, 1), profiles);
            Assert.That(first.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(first.ResolveCurrentPhase().ActionPhase, Is.EqualTo(1));
            Assert.That(second.Cycle.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(second.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(second.ResolveCurrentPhase().ActionPhase, Is.EqualTo(1));
        }

        private BattleSpatialPhaseResult ResolveFire(params BattleFireSourceRequest[] sources) =>
            _scenario.ResolveFire(sources);

        private BattleSpatialPhaseResult ResolveFireAt(BattleTimeSnapshot time, BattleMoveRequest[] moves,
            BattleFireSourceRequest[] sources, BattleBrigadeTransferRequest[] transfers = null) =>
            _scenario.ResolveFireAt(time, moves, sources, transfers);

        private void AssertPhasePowerRejected(BattleTimeSnapshot time, Guid participantId) =>
            _scenario.AssertPhasePowerRejected(time, participantId);

        private void Start(bool openBudgets = true, Action<BastionTurnSession> plan = null) =>
            _scenario.Start(openBudgets, plan);

        private void StartPlanning(BrigadeWorkProfileCatalog profiles = null, BattleParticipant additionalParticipant = null,
            int actionPhaseCount = TurnCycle.DefaultActionPhaseCount, ulong randomSeed = 0UL) =>
            _scenario.StartPlanning(profiles, additionalParticipant, actionPhaseCount, randomSeed);

        private void OpenBudgets() => _scenario.OpenBudgets();

        private BattleFirePlanEntry Entry(Shooter shooter, BattleFireOrder order = null) => _scenario.Entry(shooter, order);

        private void ConfirmFire(params BattleFirePlanEntry[] entries) => _scenario.ConfirmFire(entries);

        private void RejectPlan(BattleFirePlanningFailureReason expected, params BattleFirePlanEntry[] entries) =>
            _scenario.RejectPlan(expected, entries);

        private BattleFireSourceRequest[] ConfirmedSources() => _scenario.ConfirmedSources();

        private BattleFirePhaseResult Assess(params BattleFireSourceRequest[] sources) => _scenario.Assess(sources);

        private BattleFireOrder Order(Shooter source, Guid? id = null, BattleAimTarget aim = null, int turn = 1, int phase = 1) =>
            _scenario.Order(source, id, aim, turn, phase);

        private static BattleFireSourceRequest Source(Shooter shooter, params BattleFireOrder[] orders) =>
            FirePhaseScenario.Source(shooter, orders);

        private void AssertUnchanged(BattleTimeSnapshot time, BattleSpace space) => _scenario.AssertUnchanged(time, space);

        private static Shooter CreateShooter(Guid id, decimal x, BattleFacing facing, bool magazine = false,
            WeaponDeliveryProfile deliveryProfile = null, WeaponDeliveryMode deliveryMode = WeaponDeliveryMode.InstantBeam,
            WeaponImpactProfile impactProfile = null, WeaponAimSector aimSector = null,
            WeaponAimModes aimModes = WeaponAimModes.PointAndArea, int aimingPhases = 0,
            WeaponAccuracyProfile accuracyProfile = null, bool exteriorWeapon = false, bool configureAnchor = true,
            bool portWeapon = false, int roundsPerShot = 100) =>
            FirePhaseScenario.CreateShooter(id, x, facing, magazine, deliveryProfile, deliveryMode, impactProfile,
                aimSector, aimModes, aimingPhases, accuracyProfile, exteriorWeapon, configureAnchor, portWeapon, roundsPerShot);

        private static ModuleInstance Install(Bastion bastion, int x, params IModuleFeatureDefinition[] features) =>
            FirePhaseScenario.Install(bastion, x, features);
    }
}
