using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleBrigadeTransferTests
    {
        private Bastion _bastion;
        private Brigade _brigade;
        private ModuleInstance _source;
        private ModuleInstance _target;
        private BattleParticipant _owner;
        private BattleParticipant _unit;
        private BattleTurnCoordinator _battle;

        [SetUp]
        public void SetUp()
        {
            _bastion = new Bastion("Transfer test", 4, 1);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            _source = _bastion.TryInstallModule(definition, new GridPosition(0, 0)).Module;
            _target = _bastion.TryInstallModule(definition, new GridPosition(1, 0)).Module;
            _brigade = new Brigade(1, BrigadeType.Assault, 6, 6, experience: 85);
            Assert.That(_bastion.TryAddBrigade(_brigade), Is.True);
            Assert.That(_bastion.TryDeployBrigadeToModule(_brigade.Id, _source.Id).IsSuccess, Is.True);
            _owner = BattleParticipant.FromBastion(_bastion, Guid.NewGuid(), default);
            _unit = CreateUnit(_owner.SideId);
            _battle = CreateBattle(_owner);
        }

        [Test]
        public void SendPublishesOneExternalObjectAndPreservesBrigade()
        {
            Confirm();
            var previous = _battle.Space;
            var result = Resolve(SendRequest());
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Space, Is.SameAs(_battle.Space));
            Assert.That(previous.TryGetParticipant(_unit.Id, out _), Is.False);
            Assert.That(_battle.Space.TryGetParticipant(_unit.Id, out var participant), Is.True);
            Assert.That(participant, Is.SameAs(_unit));
            Assert.That(State().ExternalParticipantId, Is.EqualTo(_unit.Id));
            Assert.That(State().IsDeployed, Is.False);
            CollectionAssert.DoesNotContain(_source.OccupyingBrigadeIds, _brigade.Id);
            CollectionAssert.DoesNotContain(_source.WorkingBrigadeIds, _brigade.Id);
            Assert.That(_bastion.TryGetBrigade(_brigade.Id, out var owned), Is.True);
            Assert.That(owned, Is.SameAs(_brigade));
            Assert.That(Local().LastPhaseResult.ActionPhase, Is.EqualTo(1));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
        }

        [Test]
        public void NewParticipantCannotMoveDuringLaunchPhase()
        {
            Confirm();
            var time = _battle.CurrentTime;
            var result = Resolve(SendRequest(), new[] { new BattleMoveRequest(_unit.Id, 1m) });
            Assert.That(result.PreparedMovement.FailureReason, Is.EqualTo(BattleMovementFailureReason.ParticipantNotFound));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(State().CurrentModuleId, Is.EqualTo(_source.Id));
            Assert.That(Resolve(SendRequest()).IsSuccess, Is.True);
            Assert.That(Resolve(moves: new[] { new BattleMoveRequest(_unit.Id, 1m) }).IsSuccess, Is.True);
            Assert.That(_battle.Space.TryGetParticipant(_unit.Id, out var moved), Is.True);
            Assert.That(moved.Position.X, Is.EqualTo(_unit.Position.X + 1m));
        }

        [Test]
        public void ReturnMayFinishMovementAndRetainsSurvivors()
        {
            ConfirmAndSend();
            _brigade.ApplyCasualties(2);
            var result = Resolve(ReturnRequest(), new[] { new BattleMoveRequest(_unit.Id, 2m) });
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.PreparedMovement.Space.TryGetParticipant(_unit.Id, out var moved), Is.True);
            Assert.That(moved.Position.X, Is.EqualTo(_unit.Position.X + 2m));
            Assert.That(_battle.Space.TryGetParticipant(_unit.Id, out _), Is.False);
            Assert.That(State().CurrentModuleId, Is.EqualTo(_target.Id));
            Assert.That(State().IsExternal, Is.False);
            Assert.That(State().IsWorking, Is.False);
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(4));
            Assert.That(_brigade.Experience, Is.EqualTo(85));
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            _battle.BeginNextTurn(_battle.CurrentTime);
            Assert.That(Local().Draft.Participants.Any(item => item.BrigadeId == _brigade.Id), Is.True);
        }

        [Test]
        public void OutsideBrigadeIsExcludedFromNextLocalPlanUntilReturn()
        {
            ConfirmAndSend();
            Assert.That(Resolve().IsSuccess, Is.True);
            _battle.BeginNextTurn(_battle.CurrentTime);
            Assert.That(Local().Draft.ParticipantCount, Is.Zero);
            Confirm();
            Assert.That(Resolve(ReturnRequest()).IsSuccess, Is.True);
            Assert.That(Local().ConfirmedPlan.ParticipantCount, Is.Zero);
            Assert.That(Resolve().IsSuccess, Is.True);
            _battle.BeginNextTurn(_battle.CurrentTime);
            Assert.That(Local().Draft.ParticipantCount, Is.EqualTo(1));
        }

        [Test]
        public void CompleteLossRemovesExternalObjectWithoutRevivingBrigade()
        {
            ConfirmAndSend();
            _brigade.ApplyCasualties(_brigade.CurrentPersonnel);
            Assert.That(Resolve(LossRequest()).IsSuccess, Is.True);
            Assert.That(_battle.Space.TryGetParticipant(_unit.Id, out _), Is.False);
            Assert.That(State().IsExternal, Is.False);
            Assert.That(State().IsDeployed, Is.False);
            Assert.That(_brigade.IsDisbanded, Is.True);
            Assert.That(_bastion.TryGetBrigade(_brigade.Id, out var original), Is.True);
            Assert.That(original, Is.SameAs(_brigade));
        }

        [Test]
        public void DisbandedExternalBrigadeCannotMove()
        {
            ConfirmAndSend();
            _brigade.ApplyCasualties(6);
            var time = _battle.CurrentTime;
            var result = Resolve(LossRequest(), new[] { new BattleMoveRequest(_unit.Id, 1m) });
            Assert.That(result.PreparedMovement.FailureReason, Is.EqualTo(BattleMovementFailureReason.ExternalBrigadeDisbanded));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(State().IsExternal, Is.True);
            Assert.That(Resolve(LossRequest()).IsSuccess, Is.True);
        }

        [Test]
        public void DisbandedBrigadeCannotReturn()
        {
            ConfirmAndSend();
            _brigade.ApplyCasualties(6);
            AssertTransferRejected(ReturnRequest(), BattleBrigadeTransferFailureReason.BrigadeDisbanded);
            Assert.That(State().IsExternal, Is.True);
        }

        [Test]
        public void LivingBrigadeCannotBeCompletedAsLoss()
        {
            ConfirmAndSend();
            AssertTransferRejected(LossRequest(), BattleBrigadeTransferFailureReason.BrigadeStillAlive);
            Assert.That(State().IsExternal, Is.True);
        }

        [Test]
        public void WrongExternalIdentityCannotReturn()
        {
            ConfirmAndSend();
            var request = BattleBrigadeTransferRequest.Return(_owner.Id, _brigade.Id, Guid.NewGuid(), _target.Id);
            AssertTransferRejected(request, BattleBrigadeTransferFailureReason.ExternalBindingMismatch);
            Assert.That(State().ExternalParticipantId, Is.EqualTo(_unit.Id));
        }

        [Test]
        public void ArrivalMustBelongToOwnerSide()
        {
            Confirm();
            var request = BattleBrigadeTransferRequest.Send(_owner.Id, _brigade.Id, _source.Id, CreateUnit(Guid.NewGuid()));
            AssertTransferRejected(request, BattleBrigadeTransferFailureReason.InvalidArrival);
            Assert.That(State().CurrentModuleId, Is.EqualTo(_source.Id));
        }

        [Test]
        public void DestroyedSourceRejectsLaunchBeforeLocalExecution()
        {
            Confirm();
            _source.ApplyDamage(_source.CurrentDurability);
            AssertTransferRejected(SendRequest(), BattleBrigadeTransferFailureReason.ModuleUnavailable);
            Assert.That(State().IsExternal, Is.False);
        }

        [Test]
        public void DestroyedReceiverDoesNotRemoveExternalBrigade()
        {
            ConfirmAndSend();
            _target.ApplyDamage(_target.CurrentDurability);
            AssertTransferRejected(ReturnRequest(), BattleBrigadeTransferFailureReason.ModuleUnavailable);
            Assert.That(State().IsExternal, Is.True);
            Assert.That(_battle.Space.TryGetParticipant(_unit.Id, out _), Is.True);
        }

        [Test]
        public void DuplicateArrivalRejectsTransferBeforeChangingPlacement()
        {
            Confirm();
            var time = _battle.CurrentTime;
            var result = Resolve(SendRequest(), arrivals: new[] { _unit });
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.RosterChange.FailureReason, Is.EqualTo(BattleRosterFailureReason.DuplicateArrival));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(Local().LastPhaseResult, Is.Null);
            Assert.That(State().CurrentModuleId, Is.EqualTo(_source.Id));
        }

        [Test]
        public void RawDepartureCannotRemoveBrigadeRepresentation()
        {
            ConfirmAndSend();
            var time = _battle.CurrentTime;
            var result = Resolve(departures: new[] { _unit.Id });
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.RosterChange.FailureReason, Is.EqualTo(BattleRosterFailureReason.ExternalBrigadeTransferRequired));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(State().IsExternal, Is.True);
            Assert.That(Resolve(ReturnRequest()).IsSuccess, Is.True);
        }

        [TestCase(1)]
        [TestCase(2)]
        public void CurrentOrFutureReservationBlocksLaunch(int actionPhase)
        {
            Assert.That(_bastion.TryGetModuleAdjacency(_source.Id, _target.Id, out ModuleAdjacency adjacency), Is.True);
            var passage = _bastion.TryInstallPassage(_source.Id, _target.Id, adjacency.SharedBoundaries[0],
                ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional);
            Assert.That(passage.IsSuccess, Is.True);
            Assert.That(Local().TryPlanMove(_brigade.Id, _target.Id, actionPhase).IsSuccess, Is.True);
            Confirm();
            AssertTransferRejected(SendRequest(), BattleBrigadeTransferFailureReason.BrigadeReserved);
            Assert.That(State().CurrentModuleId, Is.EqualTo(_source.Id));
        }

        [Test]
        public void UnknownOwnerDoesNotExecuteLocalPhase()
        {
            Confirm();
            var request = BattleBrigadeTransferRequest.Send(Guid.NewGuid(), _brigade.Id, _source.Id, _unit);
            AssertTransferRejected(request, BattleBrigadeTransferFailureReason.OwnerNotFound);
        }

        [Test]
        public void OldTimeTokenCannotRepeatTransfer()
        {
            Confirm();
            var time = _battle.CurrentTime;
            Assert.That(Resolve(SendRequest()).IsSuccess, Is.True);
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolveSpatialPhase(time, Array.Empty<BattleMoveRequest>(),
                Array.Empty<BattleParticipant>(), Array.Empty<Guid>(), SendRequest()));
            Assert.That(_battle.Space.ParticipantCount, Is.EqualTo(2));
            Assert.That(State().IsExternal, Is.True);
        }

        [Test]
        public void ExistingExternalBindingRequiresSpatialParticipant()
        {
            Assert.That(_bastion.TrySendBrigadeOutside(_brigade.Id, _source.Id, _unit.Id).IsSuccess, Is.True);
            Assert.Throws<InvalidOperationException>(() => CreateBattle(_owner));
            _battle = CreateBattle(_owner, _unit);
            Assert.That(Local().Draft.ParticipantCount, Is.Zero);
            Confirm();
            Assert.That(Resolve(ReturnRequest()).IsSuccess, Is.True);
        }

        private static BattleParticipant CreateUnit(Guid sideId)
        {
            return new BattleParticipant(Guid.NewGuid(), sideId, "External brigade", new BattlePosition(20m, 0m),
                new BattleGeometry(2m, 2m, BattleFacing.Right)).WithMovementLimits(new BattleMovementLimits(10m, 10m, 0m));
        }

        private static BattleTurnCoordinator CreateBattle(params BattleParticipant[] participants)
        {
            return new BattleTurnCoordinator(new BattleSpace(participants), InitialBrigadeWorkProfiles.CreateCatalog());
        }

        private BastionTurnSession Local()
        {
            Assert.That(_battle.TryGetLocalSession(_owner.Id, out var session), Is.True);
            return session;
        }

        private BrigadeOperationalState State()
        {
            Assert.That(_bastion.TryGetBrigadeOperationalState(_brigade.Id, out var state), Is.True);
            return state;
        }

        private void Confirm()
        {
            Assert.That(_battle.TryConfirmPlanning(_battle.CurrentTime, out _), Is.True);
        }

        private void ConfirmAndSend()
        {
            Confirm();
            Assert.That(Resolve(SendRequest()).IsSuccess, Is.True);
        }

        private BattleBrigadeTransferRequest SendRequest() => BattleBrigadeTransferRequest.Send(_owner.Id, _brigade.Id, _source.Id, _unit);
        private BattleBrigadeTransferRequest ReturnRequest() => BattleBrigadeTransferRequest.Return(_owner.Id, _brigade.Id, _unit.Id, _target.Id);
        private BattleBrigadeTransferRequest LossRequest() => BattleBrigadeTransferRequest.CompleteLoss(_owner.Id, _brigade.Id, _unit.Id);

        private BattleSpatialPhaseResult Resolve(BattleBrigadeTransferRequest transfer = null, BattleMoveRequest[] moves = null,
            BattleParticipant[] arrivals = null, Guid[] departures = null)
        {
            return _battle.TryResolveSpatialPhase(_battle.CurrentTime, moves ?? Array.Empty<BattleMoveRequest>(),
                arrivals ?? Array.Empty<BattleParticipant>(), departures ?? Array.Empty<Guid>(), transfer);
        }

        private void AssertTransferRejected(BattleBrigadeTransferRequest transfer, BattleBrigadeTransferFailureReason reason)
        {
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var last = Local().LastPhaseResult;
            var result = Resolve(transfer);
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.TransferFailureReason, Is.EqualTo(reason));
            Assert.That(result.Space, Is.SameAs(space));
            Assert.That(_battle.Space, Is.SameAs(space));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(Local().LastPhaseResult, Is.SameAs(last));
            Assert.That(_battle.IsFaulted, Is.False);
        }
    }
}
