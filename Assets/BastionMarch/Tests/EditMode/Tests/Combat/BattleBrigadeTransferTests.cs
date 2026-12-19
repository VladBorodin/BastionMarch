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
        public void SetUp() => CreateScenario(1);

        private void CreateScenario(int decks)
        {
            _bastion = new Bastion("Transfer test", 4, decks);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            _source = _bastion.TryInstallModule(definition, new GridPosition(0, 0)).Module;
            _target = _bastion.TryInstallModule(definition, new GridPosition(1, 0)).Module;
            _brigade = new Brigade(1, BrigadeType.Assault, 6, 6, experience: 85);
            Assert.That(_bastion.TryAddBrigade(_brigade), Is.True);
            Assert.That(_bastion.TryDeployBrigadeToModule(_brigade.Id, _source.Id).IsSuccess, Is.True);
            _owner = BattleParticipant.FromBastion(_bastion, Guid.NewGuid(), default);
            _unit = CreateUnit(_owner.SideId);
            // Configure the scenario before claiming its single turn session.
            _battle = null;
        }

        [Test]
        public void ManagedBattleRejectsDirectSendWithoutChangingPlacement()
        {
            Confirm();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            Assert.That(_bastion.TrySendBrigadeOutside(_brigade.Id, _source.Id, _unit.Id).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.BattleAuthorityRequired));
            Assert.That(State().CurrentModuleId, Is.EqualTo(_source.Id));
            Assert.That(State().IsExternal, Is.False);
            CollectionAssert.Contains(_source.OccupyingBrigadeIds, _brigade.Id);
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.Space, Is.SameAs(space));
            Assert.That(Local().LastPhaseResult, Is.Null);
            Assert.That(space.TryGetParticipant(_unit.Id, out _), Is.False);

            Assert.That(Resolve(SendRequest()).IsSuccess, Is.True);
            Assert.That(State().ExternalParticipantId, Is.EqualTo(_unit.Id));
            Assert.That(_battle.Space.TryGetParticipant(_unit.Id, out _), Is.True);
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void ManagedBattleRejectsDirectReturnWithoutRemovingExternalBinding()
        {
            ConfirmAndSend();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var phase = Local().LastPhaseResult;
            Assert.That(_bastion.TryReturnBrigadeFromOutside(_brigade.Id, _unit.Id, _target.Id).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.BattleAuthorityRequired));
            Assert.That(State().ExternalParticipantId, Is.EqualTo(_unit.Id));
            Assert.That(State().IsDeployed, Is.False);
            Assert.That(_target.OccupyingBrigadeIds, Is.Empty);
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.Space, Is.SameAs(space));
            Assert.That(Local().LastPhaseResult, Is.SameAs(phase));
            Assert.That(space.TryGetParticipant(_unit.Id, out _), Is.True);

            Assert.That(Resolve(ReturnRequest()).IsSuccess, Is.True);
            Assert.That(State().CurrentModuleId, Is.EqualTo(_target.Id));
            Assert.That(State().IsExternal, Is.False);
            Assert.That(_battle.Space.TryGetParticipant(_unit.Id, out _), Is.False);
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void ManagedBattleRejectsDirectLossCompletionWithoutRemovingExternalBinding()
        {
            ConfirmAndSend();
            _brigade.ApplyCasualties(_brigade.CurrentPersonnel);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var phase = Local().LastPhaseResult;
            Assert.That(_bastion.TryCompleteExternalBrigadeLoss(_brigade.Id, _unit.Id), Is.False);
            Assert.That(State().ExternalParticipantId, Is.EqualTo(_unit.Id));
            Assert.That(_brigade.IsDisbanded, Is.True);
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.Space, Is.SameAs(space));
            Assert.That(Local().LastPhaseResult, Is.SameAs(phase));
            Assert.That(space.TryGetParticipant(_unit.Id, out _), Is.True);

            Assert.That(Resolve(LossRequest()).IsSuccess, Is.True);
            Assert.That(State().IsExternal, Is.False);
            Assert.That(_brigade.IsDisbanded, Is.True);
            Assert.That(_battle.Space.TryGetParticipant(_unit.Id, out _), Is.False);
            Assert.That(_battle.IsFaulted, Is.False);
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
            Assert.That(result.TransferOutcomes.Count, Is.EqualTo(1));
            AssertCompletedOutcome(result.TransferOutcomes.Single(), SendRequest());
            Assert.Throws<NotSupportedException>(() =>
                ((System.Collections.Generic.IList<BattleBrigadeTransferOutcome>)result.TransferOutcomes).Clear());
        }

        [Test]
        public void PhaseWithoutTransfersPublishesEmptyOutcomes()
        {
            Confirm();
            var result = Resolve();
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.TransferOutcomes, Is.Empty);
            Assert.That(result.FailedTransfer, Is.Null);
            Assert.That(result.TransferFailureReason, Is.EqualTo(BattleBrigadeTransferFailureReason.None));
        }

        [Test]
        public void TransferOutcomesRemainUnchangedAfterReturn()
        {
            Confirm();
            var send = SendRequest();
            var sent = Resolve(send);
            Assert.That(sent.IsSuccess, Is.True);
            var snapshot = sent.TransferOutcomes;
            AssertCompletedOutcome(snapshot.Single(), send);

            var receive = ReturnRequest();
            var returned = Resolve(receive);
            Assert.That(returned.IsSuccess, Is.True);
            AssertCompletedOutcome(returned.TransferOutcomes.Single(), receive);
            Assert.That(State().CurrentModuleId, Is.EqualTo(_target.Id));
            Assert.That(sent.TransferOutcomes, Is.SameAs(snapshot));
            Assert.That(snapshot.Count, Is.EqualTo(1));
            AssertCompletedOutcome(snapshot.Single(), send);
        }

        private static void AssertCompletedOutcome(BattleBrigadeTransferOutcome outcome, BattleBrigadeTransferRequest request)
        {
            Assert.That(outcome.Kind, Is.EqualTo(request.Kind));
            Assert.That(outcome.OwnerParticipantId, Is.EqualTo(request.OwnerParticipantId));
            Assert.That(outcome.BrigadeId, Is.EqualTo(request.BrigadeId));
            Assert.That(outcome.ExternalParticipantId, Is.EqualTo(request.ExternalParticipantId));
            Assert.That(outcome.ModuleId, Is.EqualTo(request.ModuleId));
            Assert.That(outcome.Status, Is.EqualTo(BattleBrigadeTransferOutcomeStatus.Completed));
            Assert.That(outcome.FailureReason, Is.EqualTo(BattleBrigadeTransferFailureReason.None));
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
        public void CargoShaftReturnRequiresKnownLandingBeforeManagedCommit()
        {
            CreateScenario(2);
            var definition = new ModuleDefinition("test.cargo-shaft", "test.cargo-shaft.name",
                ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(1, 2),
                1, 1, 100, 60, 25, 0, 0, 0, new CrewRequirement(0, 0, 0), null);
            var installed = _bastion.TryInstallModule(definition, new GridPosition(2, 0));
            Assert.That(installed.IsSuccess, Is.True);
            ConfirmAndSend();
            var request = BattleBrigadeTransferRequest.Return(_owner.Id, _brigade.Id, _unit.Id, installed.Module.Id);
            AssertTransferRejected(request, BattleBrigadeTransferFailureReason.ModuleUnavailable);
            Assert.That(State().IsExternal, Is.True);
            Assert.That(_battle.Space.TryGetParticipant(_unit.Id, out _), Is.True);
            Assert.That(installed.Module.OccupyingBrigadeIds, Is.Empty);
            Assert.That(_battle.IsFaulted, Is.False);
            Assert.That(Resolve(ReturnRequest()).IsSuccess, Is.True);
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
            var error = Assert.Throws<InvalidOperationException>(() => CreateBattle(_owner));
            Assert.That(error.Message, Is.EqualTo("External brigade binding is inconsistent with battle space."));
            _battle = CreateBattle(_owner, _unit);
            Assert.That(Local().Draft.ParticipantCount, Is.Zero);
            Confirm();
            Assert.That(Resolve(ReturnRequest()).IsSuccess, Is.True);
        }

        [Test]
        public void BatchSendsTwoBrigadesAndAdvancesOnlyOnePhase()
        {
            var second = AddSecondBrigade();
            UseGeometry();
            var secondUnit = UnitAt(21m);
            Confirm();
            var first = SendWithAccess();
            var other = BattleBrigadeTransferRequest.Send(_owner.Id, second.Id, _source.Id, secondUnit, Access());
            var result = ResolveBatch(new[] { other, first });
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FailedTransfer, Is.Null);
            Assert.That(result.TransferOutcomes.Count, Is.EqualTo(2));
            AssertCompletedOutcome(result.TransferOutcomes.Single(item => item.BrigadeId == first.BrigadeId), first);
            AssertCompletedOutcome(result.TransferOutcomes.Single(item => item.BrigadeId == other.BrigadeId), other);
            Assert.That(_battle.Space.ParticipantCount, Is.EqualTo(3));
            Assert.That(_battle.Space.TryGetParticipant(secondUnit.Id, out _), Is.True);
            Assert.That(_bastion.IsBrigadeExternal(second.Id), Is.True);
            Assert.That(State().ExternalParticipantId, Is.EqualTo(_unit.Id));
            Assert.That(_source.OccupyingBrigadeIds, Is.Empty);
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(Local().LastPhaseResult.ActionPhase, Is.EqualTo(1));
        }

        [Test]
        public void InvalidTransferRejectsEntireBatchBeforeLocalExecution()
        {
            var second = AddSecondBrigade();
            UseGeometry();
            Confirm();
            var invalid = BattleBrigadeTransferRequest.Send(_owner.Id, second.Id, _source.Id, UnitAt(100m), Access());
            var result = AssertBatchRejected(new[] { SendWithAccess(), invalid }, BattleBrigadeTransferFailureReason.AccessOutOfRange);
            Assert.That(result.FailedTransfer, Is.SameAs(invalid));
            Assert.That(result.TransferOutcomes, Is.Empty);
            Assert.That(_source.OccupyingBrigadeIds.Count, Is.EqualTo(2));
            Assert.That(_bastion.IsBrigadeExternal(second.Id), Is.False);
            Assert.That(State().IsExternal, Is.False);
            Assert.That(ResolveBatch(new[] { SendWithAccess() }).IsSuccess, Is.True);
        }

        [Test]
        public void DuplicateBrigadeRejectsBatchEvenWithDifferentExternalIds()
        {
            UseGeometry();
            Confirm();
            var duplicate = BattleBrigadeTransferRequest.Send(_owner.Id, _brigade.Id, _source.Id, UnitAt(21m), Access());
            AssertBatchRejected(new[] { SendWithAccess(), duplicate }, BattleBrigadeTransferFailureReason.DuplicateBrigade);
            Assert.That(State().IsExternal, Is.False);
        }

        [Test]
        public void DuplicateExternalIdentityRejectsDifferentBrigades()
        {
            var second = AddSecondBrigade();
            UseGeometry();
            Confirm();
            var duplicate = BattleBrigadeTransferRequest.Send(_owner.Id, second.Id, _source.Id, _unit, Access());
            AssertBatchRejected(new[] { SendWithAccess(), duplicate }, BattleBrigadeTransferFailureReason.DuplicateExternalParticipant);
            Assert.That(State().IsExternal, Is.False);
            Assert.That(_bastion.IsBrigadeExternal(second.Id), Is.False);
        }

        [Test]
        public void BatchRequiresExplicitAccessForLiveTransfers()
        {
            UseGeometry();
            Confirm();
            AssertBatchRejected(new[] { SendRequest() }, BattleBrigadeTransferFailureReason.AccessRequired);
            Assert.That(ResolveBatch(new[] { SendWithAccess() }).IsSuccess, Is.True);
            AssertBatchRejected(new[] { ReturnRequest() }, BattleBrigadeTransferFailureReason.AccessRequired);
        }

        [Test]
        public void AccessRequiresOwnerGeometry()
        {
            Confirm();
            AssertBatchRejected(new[] { SendWithAccess() }, BattleBrigadeTransferFailureReason.OwnerGeometryMissing);
        }

        [TestCase(20, 5)]
        [TestCase(41, 0)]
        [TestCase(-1, 0)]
        public void AccessMustBeOnLocalEnvelopeBoundary(int x, int y)
        {
            UseGeometry();
            Confirm();
            var access = new BattleBrigadeTransferAccess(new BattlePosition(x, y), 100m);
            var request = BattleBrigadeTransferRequest.Send(_owner.Id, _brigade.Id, _source.Id, _unit, access);
            AssertBatchRejected(new[] { request }, BattleBrigadeTransferFailureReason.InvalidAccessPoint);
        }

        [Test]
        public void LegacySingleTransferAlsoChecksSuppliedAccess()
        {
            UseGeometry();
            Confirm();
            var request = BattleBrigadeTransferRequest.Send(_owner.Id, _brigade.Id, _source.Id, UnitAt(23m), Access());
            AssertTransferRejected(request, BattleBrigadeTransferFailureReason.AccessOutOfRange);
        }

        [Test]
        public void AccessIncludesExactMaximumDistance()
        {
            UseGeometry();
            Confirm();
            var request = BattleBrigadeTransferRequest.Send(_owner.Id, _brigade.Id, _source.Id, UnitAt(22m), Access());
            Assert.That(ResolveBatch(new[] { request }).IsSuccess, Is.True);
        }

        [Test]
        public void AccessRespectsOwnerFacingAndTranslation()
        {
            UseGeometry(BattleFacing.Left, new BattlePosition(100m, 5m));
            Confirm();
            var unit = new BattleParticipant(Guid.NewGuid(), _owner.SideId, "Unit", new BattlePosition(80m, 5m));
            var request = BattleBrigadeTransferRequest.Send(_owner.Id, _brigade.Id, _source.Id, unit, Access(0m));
            Assert.That(ResolveBatch(new[] { request }).IsSuccess, Is.True);
        }

        [Test]
        public void ReturnChecksPositionAfterFinalMovement()
        {
            UseGeometry();
            Confirm();
            var unit = UnitAt(24m);
            var launch = BattleBrigadeTransferRequest.Send(_owner.Id, _brigade.Id, _source.Id, unit, Access(4m));
            Assert.That(ResolveBatch(new[] { launch }).IsSuccess, Is.True);
            var request = BattleBrigadeTransferRequest.Return(_owner.Id, _brigade.Id, unit.Id, _target.Id, Access());
            AssertBatchRejected(new[] { request }, BattleBrigadeTransferFailureReason.AccessOutOfRange);
            _brigade.ApplyCasualties(2);
            var result = ResolveBatch(new[] { request }, new[] { new BattleMoveRequest(unit.Id, -2m) });
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_battle.Space.TryGetParticipant(unit.Id, out _), Is.False);
            Assert.That(State().CurrentModuleId, Is.EqualTo(_target.Id));
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(4));
        }

        [Test]
        public void MovementAwayFromAccessRejectsReturnAndMovementTogether()
        {
            UseGeometry();
            Confirm();
            Assert.That(ResolveBatch(new[] { SendWithAccess() }).IsSuccess, Is.True);
            var request = ReturnWithAccess();
            AssertBatchRejected(new[] { request }, BattleBrigadeTransferFailureReason.AccessOutOfRange,
                new[] { new BattleMoveRequest(_unit.Id, 3m) });
            Assert.That(_battle.Space.TryGetParticipant(_unit.Id, out var actual), Is.True);
            Assert.That(actual.Position, Is.EqualTo(_unit.Position));
            Assert.That(State().IsExternal, Is.True);
            Assert.That(ResolveBatch(new[] { request }).IsSuccess, Is.True);
        }

        [Test]
        public void ReturnAndLossCanCompleteInOnePhase()
        {
            var second = AddSecondBrigade();
            UseGeometry();
            Confirm();
            var secondUnit = UnitAt(21m);
            var send = BattleBrigadeTransferRequest.Send(_owner.Id, second.Id, _source.Id, secondUnit, Access());
            Assert.That(ResolveBatch(new[] { SendWithAccess(), send }).IsSuccess, Is.True);
            second.ApplyCasualties(second.CurrentPersonnel);
            var loss = BattleBrigadeTransferRequest.CompleteLoss(_owner.Id, second.Id, secondUnit.Id);
            var receive = ReturnWithAccess();
            var result = ResolveBatch(new[] { receive, loss });
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.TransferOutcomes.Count, Is.EqualTo(2));
            AssertCompletedOutcome(result.TransferOutcomes.Single(item => item.BrigadeId == receive.BrigadeId), receive);
            AssertCompletedOutcome(result.TransferOutcomes.Single(item => item.BrigadeId == loss.BrigadeId), loss);
            Assert.That(_battle.Space.ParticipantCount, Is.EqualTo(1));
            Assert.That(State().CurrentModuleId, Is.EqualTo(_target.Id));
            Assert.That(_bastion.IsBrigadeExternal(second.Id), Is.False);
            Assert.That(second.IsDisbanded, Is.True);
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
        }

        [Test]
        public void SendAndReturnCanShareOnePhase()
        {
            var second = AddSecondBrigade();
            UseGeometry();
            Confirm();
            Assert.That(ResolveBatch(new[] { SendWithAccess() }).IsSuccess, Is.True);
            var secondUnit = UnitAt(21m);
            var send = BattleBrigadeTransferRequest.Send(_owner.Id, second.Id, _source.Id, secondUnit, Access());
            Assert.That(ResolveBatch(new[] { ReturnWithAccess(), send }).IsSuccess, Is.True);
            Assert.That(_battle.Space.TryGetParticipant(_unit.Id, out _), Is.False);
            Assert.That(_battle.Space.TryGetParticipant(secondUnit.Id, out _), Is.True);
            Assert.That(State().CurrentModuleId, Is.EqualTo(_target.Id));
            Assert.That(_bastion.IsBrigadeExternal(second.Id), Is.True);
        }

        [Test]
        public void RawRosterConflictRejectsBatchBeforePlacementChanges()
        {
            UseGeometry();
            Confirm();
            var time = _battle.CurrentTime;
            var result = _battle.TryResolveSpatialPhaseWithTransfers(time, Array.Empty<BattleMoveRequest>(),
                new[] { _unit }, Array.Empty<Guid>(), new[] { SendWithAccess() });
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.RosterChange.FailureReason, Is.EqualTo(BattleRosterFailureReason.DuplicateArrival));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(State().CurrentModuleId, Is.EqualTo(_source.Id));
            Assert.That(Local().LastPhaseResult, Is.Null);
        }

        [Test]
        public void MalformedBatchCannotAdvanceBattle()
        {
            UseGeometry();
            Confirm();
            var time = _battle.CurrentTime;
            Assert.Throws<ArgumentNullException>(() => ResolveBatch(null));
            Assert.Throws<ArgumentException>(() => ResolveBatch(new BattleBrigadeTransferRequest[] { null }));
            Assert.Throws<ArgumentOutOfRangeException>(() => Access(-1m));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(Local().LastPhaseResult, Is.Null);
        }

        [Test]
        public void OverflowInAccessPointIsRejectedWithoutCommitting()
        {
            UseGeometry(BattleFacing.Right, new BattlePosition(decimal.MaxValue, 0m));
            Confirm();
            AssertBatchRejected(new[] { SendWithAccess() }, BattleBrigadeTransferFailureReason.AccessCoordinateOverflow);
        }

        [TestCase(0, 0, false)]
        [TestCase(100, 99, true)]
        [TestCase(50, 50, false)]
        [TestCase(50, 49, true)]
        public void EncounterUsesExplicitProbabilityAndSample(int probabilityPercent, int samplePercent, bool occurred)
        {
            ConfirmAndSend();
            var request = Encounter(probabilityPercent / 100m, samplePercent / 100m, 2);
            var result = ResolveEncounters(new[] { request });
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.ExternalEncounters.Count, Is.EqualTo(1));
            var outcome = result.ExternalEncounters[0];
            Assert.That(outcome.Request, Is.SameAs(request));
            Assert.That(outcome.EncounterOccurred, Is.EqualTo(occurred));
            Assert.That(outcome.PersonnelBefore, Is.EqualTo(6));
            Assert.That(outcome.Casualties, Is.EqualTo(occurred ? 2 : 0));
            Assert.That(outcome.PersonnelAfter, Is.EqualTo(occurred ? 4 : 6));
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(outcome.PersonnelAfter));
            Assert.That(outcome.TurnNumber, Is.EqualTo(1));
            Assert.That(outcome.ActionPhase, Is.EqualTo(2));
            Assert.That(State().IsExternal, Is.True);
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
        }

        [Test]
        public void EncounterMayOccurWithoutPersonnelLoss()
        {
            ConfirmAndSend();
            var result = ResolveEncounters(new[] { Encounter(1m, 0m, 0) });
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.ExternalEncounters[0].EncounterOccurred, Is.True);
            Assert.That(result.ExternalEncounters[0].Casualties, Is.Zero);
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(6));
        }

        [Test]
        public void SurvivingBrigadeCanMoveAndRetainsIdentityAndExperience()
        {
            ConfirmAndSend();
            var result = ResolveEncounters(new[] { Encounter(1m, 0m, 2) }, moves: new[] { new BattleMoveRequest(_unit.Id, 3m) });
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_battle.Space.TryGetParticipant(_unit.Id, out var moved), Is.True);
            Assert.That(moved.Position.X, Is.EqualTo(_unit.Position.X + 3m));
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(4));
            Assert.That(_brigade.Experience, Is.EqualTo(85));
            Assert.That(State().ExternalParticipantId, Is.EqualTo(_unit.Id));
            Assert.That(_bastion.TryGetBrigade(_brigade.Id, out var owned), Is.True);
            Assert.That(owned, Is.SameAs(_brigade));
        }

        [Test]
        public void TotalLossCapsCasualtiesAndRemovesExternalParticipantInSamePhase()
        {
            ConfirmAndSend();
            var oldSpace = _battle.Space;
            var result = ResolveEncounters(new[] { Encounter(1m, 0m, 99) });
            Assert.That(result.IsSuccess, Is.True);
            var outcome = result.ExternalEncounters[0];
            Assert.That(outcome.Casualties, Is.EqualTo(6));
            Assert.That(outcome.IsTotalLoss, Is.True);
            Assert.That(_brigade.IsDisbanded, Is.True);
            Assert.That(State().IsExternal, Is.False);
            Assert.That(State().IsDeployed, Is.False);
            Assert.That(_battle.Space.TryGetParticipant(_unit.Id, out _), Is.False);
            Assert.That(oldSpace.TryGetParticipant(_unit.Id, out _), Is.True);
            Assert.That(_bastion.TryGetBrigade(_brigade.Id, out var owned), Is.True);
            Assert.That(owned, Is.SameAs(_brigade));
            _battle.BeginNextTurn(_battle.CurrentTime);
            Assert.That(Local().Draft.Participants.Any(item => item.BrigadeId == _brigade.Id), Is.False);
        }

        [Test]
        public void SurvivorsReturnInLaterPhaseAndOutcomeRemainsImmutable()
        {
            UseGeometry();
            Confirm();
            Assert.That(ResolveBatch(new[] { SendWithAccess() }).IsSuccess, Is.True);
            var result = ResolveEncounters(new[] { Encounter(1m, 0m, 2) });
            Assert.That(result.IsSuccess, Is.True);
            _battle.BeginNextTurn(_battle.CurrentTime);
            Confirm();
            Assert.That(ResolveBatch(new[] { ReturnWithAccess() }).IsSuccess, Is.True);
            Assert.That(State().CurrentModuleId, Is.EqualTo(_target.Id));
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(4));
            _brigade.Reinforce(1);
            Assert.That(result.ExternalEncounters[0].PersonnelAfter, Is.EqualTo(4));
        }

        [Test]
        public void DuplicateEncounterRejectsEntireBatchBeforeCasualties()
        {
            ConfirmAndSend();
            var request = Encounter(1m, 0m, 2);
            AssertEncounterRejected(new[] { request, request }, BattleExternalEncounterFailureReason.DuplicateExternalParticipant);
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(6));
            Assert.That(ResolveEncounters(new[] { request }).IsSuccess, Is.True);
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(4));
        }

        [TestCase(0, BattleExternalEncounterFailureReason.OwnerNotFound)]
        [TestCase(1, BattleExternalEncounterFailureReason.BrigadeNotFound)]
        [TestCase(2, BattleExternalEncounterFailureReason.ExternalBindingMismatch)]
        public void UnknownEncounterIdentityIsRejected(int wrongId, BattleExternalEncounterFailureReason reason)
        {
            ConfirmAndSend();
            var request = new BattleExternalEncounterRequest(wrongId == 0 ? Guid.NewGuid() : _owner.Id,
                wrongId == 1 ? Guid.NewGuid() : _brigade.Id, wrongId == 2 ? Guid.NewGuid() : _unit.Id, 1m, 0m, 3);
            AssertEncounterRejected(new[] { request }, reason);
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(6));
        }

        [Test]
        public void AlreadyDisbandedExternalBrigadeCannotEncounterAgain()
        {
            ConfirmAndSend();
            _brigade.ApplyCasualties(6);
            AssertEncounterRejected(new[] { Encounter(1m, 0m, 3) }, BattleExternalEncounterFailureReason.BrigadeDisbanded);
            Assert.That(State().IsExternal, Is.True);
            Assert.That(Resolve(LossRequest()).IsSuccess, Is.True);
        }

        [Test]
        public void InternalBrigadeCannotEncounterExternalRisk()
        {
            Confirm();
            AssertEncounterRejected(new[] { Encounter(1m, 0m, 2) }, BattleExternalEncounterFailureReason.ExternalBindingMismatch);
            Assert.That(State().CurrentModuleId, Is.EqualTo(_source.Id));
        }

        [Test]
        public void SamePhaseLaunchAndEncounterConflict()
        {
            UseGeometry();
            Confirm();
            AssertEncounterRejected(new[] { Encounter(1m, 0m, 2) }, BattleExternalEncounterFailureReason.TransferConflict,
                new[] { SendWithAccess() });
            Assert.That(State().IsExternal, Is.False);
        }

        [Test]
        public void SamePhaseReturnAndEncounterConflict()
        {
            UseGeometry();
            Confirm();
            Assert.That(ResolveBatch(new[] { SendWithAccess() }).IsSuccess, Is.True);
            AssertEncounterRejected(new[] { Encounter(1m, 0m, 2) }, BattleExternalEncounterFailureReason.TransferConflict,
                new[] { ReturnWithAccess() });
            Assert.That(State().IsExternal, Is.True);
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(6));
        }

        [Test]
        public void IndependentReturnEncounterLossAndRawArrivalPublishOneConsistentRoster()
        {
            var second = AddSecondBrigade();
            UseGeometry();
            var secondUnit = UnitAt(21m);
            var rawArrival = UnitAt(100m);
            Confirm();
            var send = BattleBrigadeTransferRequest.Send(_owner.Id, second.Id, _source.Id, secondUnit, Access());
            Assert.That(ResolveBatch(new[] { SendWithAccess(), send }).IsSuccess, Is.True);
            var previousSpace = _battle.Space;
            var receive = ReturnWithAccess();
            var encounter = new BattleExternalEncounterRequest(_owner.Id, second.Id, secondUnit.Id, 1m, 0m, 99);

            var result = ResolveEncounters(new[] { encounter }, new[] { receive }, arrivals: new[] { rawArrival });

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.RosterChange.Space, Is.SameAs(_battle.Space));
            Assert.That(result.TransferOutcomes.Count, Is.EqualTo(1));
            AssertCompletedOutcome(result.TransferOutcomes.Single(), receive);
            var loss = result.ExternalEncounters.Single();
            Assert.That(loss.Request, Is.SameAs(encounter));
            Assert.That(loss.IsTotalLoss, Is.True);
            Assert.That(loss.Casualties, Is.EqualTo(6));
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(6));
            Assert.That(State().CurrentModuleId, Is.EqualTo(_target.Id));
            Assert.That(State().IsExternal, Is.False);
            Assert.That(second.IsDisbanded, Is.True);
            Assert.That(_bastion.IsBrigadeExternal(second.Id), Is.False);
            Assert.That(_battle.Space.ParticipantCount, Is.EqualTo(2));
            Assert.That(_battle.Space.TryGetParticipant(rawArrival.Id, out _), Is.True);
            Assert.That(_battle.Space.TryGetParticipant(_unit.Id, out _), Is.False);
            Assert.That(_battle.Space.TryGetParticipant(secondUnit.Id, out _), Is.False);
            Assert.That(previousSpace.TryGetParticipant(_unit.Id, out _), Is.True);
            Assert.That(previousSpace.TryGetParticipant(secondUnit.Id, out _), Is.True);
            Assert.That(previousSpace.TryGetParticipant(rawArrival.Id, out _), Is.False);
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
        }

        [Test]
        public void RejectedRosterDoesNotApplyPreparedCasualties()
        {
            ConfirmAndSend();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var result = ResolveEncounters(new[] { Encounter(1m, 0m, 6) }, arrivals: new[] { _unit });
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.RosterChange.FailureReason, Is.EqualTo(BattleRosterFailureReason.ConflictingChange));
            Assert.That(result.ExternalEncounters, Is.Empty);
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(6));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.Space, Is.SameAs(space));
            Assert.That(State().IsExternal, Is.True);
        }

        [Test]
        public void RejectedMovementDoesNotApplyPreparedCasualties()
        {
            ConfirmAndSend();
            var time = _battle.CurrentTime;
            var result = ResolveEncounters(new[] { Encounter(1m, 0m, 3) }, moves: new[] { new BattleMoveRequest(_unit.Id, 11m) });
            Assert.That(result.PreparedMovement.FailureReason, Is.EqualTo(BattleMovementFailureReason.MovementLimitExceeded));
            Assert.That(result.ExternalEncounters, Is.Empty);
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(6));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
        }

        [Test]
        public void TwoExternalBrigadesResolveDifferentOutcomesTogether()
        {
            var second = AddSecondBrigade();
            UseGeometry();
            var secondUnit = UnitAt(21m);
            Confirm();
            var send = BattleBrigadeTransferRequest.Send(_owner.Id, second.Id, _source.Id, secondUnit, Access());
            Assert.That(ResolveBatch(new[] { SendWithAccess(), send }).IsSuccess, Is.True);
            var other = new BattleExternalEncounterRequest(_owner.Id, second.Id, secondUnit.Id, 1m, 0m, 99);
            var result = ResolveEncounters(new[] { other, Encounter(1m, 0m, 2) });
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.ExternalEncounters.Count, Is.EqualTo(2));
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(4));
            Assert.That(second.IsDisbanded, Is.True);
            Assert.That(_bastion.IsBrigadeExternal(second.Id), Is.False);
            Assert.That(_battle.Space.TryGetParticipant(secondUnit.Id, out _), Is.False);
            Assert.That(_battle.Space.TryGetParticipant(_unit.Id, out _), Is.True);
            Assert.That(_battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
        }

        [Test]
        public void StaleTimeCannotApplyEncounterTwice()
        {
            ConfirmAndSend();
            var time = _battle.CurrentTime;
            var request = Encounter(1m, 0m, 2);
            Assert.That(ResolveEncounters(new[] { request }).IsSuccess, Is.True);
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolveSpatialPhaseWithEncounters(time,
                Array.Empty<BattleMoveRequest>(), Array.Empty<BattleParticipant>(), Array.Empty<Guid>(),
                Array.Empty<BattleBrigadeTransferRequest>(), new[] { request }));
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(4));
        }

        [Test]
        public void EncounterInputRejectsInvalidProbabilitySampleOrCasualties()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Encounter(-0.01m, 0m, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => Encounter(1.01m, 0m, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => Encounter(1m, -0.01m, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => Encounter(1m, 1m, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => Encounter(1m, 0m, -1));
        }

        [Test]
        public void MalformedEncounterCollectionLeavesPhaseUntouched()
        {
            ConfirmAndSend();
            var time = _battle.CurrentTime;
            Assert.Throws<ArgumentNullException>(() => ResolveEncounters(null));
            Assert.Throws<ArgumentException>(() => ResolveEncounters(new BattleExternalEncounterRequest[] { null }));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(6));
        }

        private BattleExternalEncounterRequest Encounter(decimal probability, decimal sample, int casualties)
        {
            return new BattleExternalEncounterRequest(_owner.Id, _brigade.Id, _unit.Id, probability, sample, casualties);
        }

        private BattleSpatialPhaseResult ResolveEncounters(BattleExternalEncounterRequest[] encounters,
            BattleBrigadeTransferRequest[] transfers = null, BattleMoveRequest[] moves = null, BattleParticipant[] arrivals = null)
        {
            return _battle.TryResolveSpatialPhaseWithEncounters(_battle.CurrentTime, moves ?? Array.Empty<BattleMoveRequest>(),
                arrivals ?? Array.Empty<BattleParticipant>(), Array.Empty<Guid>(), transfers ?? Array.Empty<BattleBrigadeTransferRequest>(), encounters);
        }

        private void AssertEncounterRejected(BattleExternalEncounterRequest[] requests, BattleExternalEncounterFailureReason reason,
            BattleBrigadeTransferRequest[] transfers = null)
        {
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var last = Local().LastPhaseResult;
            var result = ResolveEncounters(requests, transfers);
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.EncounterFailureReason, Is.EqualTo(reason));
            Assert.That(result.FailedEncounter, Is.Not.Null);
            Assert.That(result.ExternalEncounters, Is.Empty);
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.Space, Is.SameAs(space));
            Assert.That(Local().LastPhaseResult, Is.SameAs(last));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        private Brigade AddSecondBrigade()
        {
            var brigade = new Brigade(2, BrigadeType.Assault, 6, 6);
            Assert.That(_bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(_bastion.TryDeployBrigadeToModule(brigade.Id, _source.Id).IsSuccess, Is.True);
            return brigade;
        }

        private void UseGeometry(BattleFacing facing = BattleFacing.Right, BattlePosition position = default)
        {
            Assert.That(_battle, Is.Null, "Configure geometry before creating the battle.");
            _owner = BattleParticipant.FromBastion(_bastion, _owner.SideId, position, new BattleGeometry(40m, 10m, facing));
        }

        private BattleParticipant UnitAt(decimal x)
        {
            return new BattleParticipant(Guid.NewGuid(), _owner.SideId, "External brigade", new BattlePosition(x, 0m),
                new BattleGeometry(2m, 2m, BattleFacing.Right)).WithMovementLimits(new BattleMovementLimits(10m, 10m, 0m));
        }

        private static BattleBrigadeTransferAccess Access(decimal distance = 2m) => new BattleBrigadeTransferAccess(new BattlePosition(40m, 0m), distance);

        private BattleBrigadeTransferRequest SendWithAccess() => BattleBrigadeTransferRequest.Send(_owner.Id, _brigade.Id, _source.Id, _unit, Access());
        private BattleBrigadeTransferRequest ReturnWithAccess() => BattleBrigadeTransferRequest.Return(_owner.Id, _brigade.Id, _unit.Id, _target.Id, Access());

        private BattleSpatialPhaseResult ResolveBatch(BattleBrigadeTransferRequest[] requests, BattleMoveRequest[] moves = null)
        {
            return _battle.TryResolveSpatialPhaseWithTransfers(_battle.CurrentTime, moves ?? Array.Empty<BattleMoveRequest>(),
                Array.Empty<BattleParticipant>(), Array.Empty<Guid>(), requests);
        }

        private BattleSpatialPhaseResult AssertBatchRejected(BattleBrigadeTransferRequest[] requests,
            BattleBrigadeTransferFailureReason reason, BattleMoveRequest[] moves = null)
        {
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var last = Local().LastPhaseResult;
            var result = ResolveBatch(requests, moves);
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.TransferFailureReason, Is.EqualTo(reason));
            Assert.That(result.FailedTransfer, Is.Not.Null);
            Assert.That(result.Space, Is.SameAs(space));
            Assert.That(_battle.Space, Is.SameAs(space));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(Local().LastPhaseResult, Is.SameAs(last));
            Assert.That(_battle.IsFaulted, Is.False);
            return result;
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
            _battle ??= CreateBattle(_owner);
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
            _battle ??= CreateBattle(_owner);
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
