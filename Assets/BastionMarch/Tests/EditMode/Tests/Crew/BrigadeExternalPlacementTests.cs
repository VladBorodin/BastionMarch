using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Crew
{
    [TestFixture]
    public sealed class BrigadeExternalPlacementTests
    {
        private Bastion _bastion;
        private Brigade _brigade;
        private ModuleInstance _source;
        private ModuleInstance _target;
        private Guid _externalId;

        [SetUp]
        public void SetUp()
        {
            _bastion = new Bastion("External placement", 4, 1);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            _source = _bastion.TryInstallModule(definition, new GridPosition(0, 0)).Module;
            _target = _bastion.TryInstallModule(definition, new GridPosition(1, 0)).Module;
            _brigade = new Brigade(1, BrigadeType.Assault, 6, 6, experience: 85, morale: 80, fatigue: 10);
            Assert.That(_bastion.TryAddBrigade(_brigade), Is.True);
            Assert.That(_bastion.TryDeployBrigadeToModule(_brigade.Id, _source.Id).IsSuccess, Is.True);
            _externalId = Guid.NewGuid();
        }

        [Test]
        public void DepartureClearsOccupancyAndWorkButPreservesOwnership()
        {
            Assert.That(_bastion.TryStartBrigadeWork(_brigade.Id).IsSuccess, Is.True);
            Send();
            CollectionAssert.DoesNotContain(_source.OccupyingBrigadeIds, _brigade.Id);
            CollectionAssert.DoesNotContain(_source.WorkingBrigadeIds, _brigade.Id);
            Assert.That(_bastion.TryGetBrigadeLocation(_brigade.Id, out _), Is.False);
            Assert.That(_bastion.TryGetBrigade(_brigade.Id, out var owned), Is.True);
            Assert.That(owned, Is.SameAs(_brigade));
            Assert.That(State().IsExternal, Is.True);
            Assert.That(State().IsDeployed, Is.False);
            Assert.That(State().IsWorking, Is.False);
            Assert.That(State().ExternalParticipantId, Is.EqualTo(_externalId));
        }

        [Test]
        public void ExternalBrigadeCannotBeDeployedOrStartInternalWork()
        {
            Send();
            Assert.That(_bastion.TryDeployBrigadeToModule(_brigade.Id, _target.Id).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.BrigadeAlreadyExternal));
            Assert.That(_bastion.TryStartBrigadeWork(_brigade.Id).IsSuccess, Is.False);
            Assert.That(_target.OccupyingBrigadeIds, Is.Empty);
            Assert.That(State().IsExternal, Is.True);
        }

        [Test]
        public void ExternalBrigadeCannotBeRemovedFromOwnerRoster()
        {
            Send();
            Assert.That(_bastion.TryRemoveBrigade(_brigade.Id, out var removed), Is.False);
            Assert.That(removed, Is.Null);
            Assert.That(_bastion.Brigades, Does.Contain(_brigade));
        }

        [Test]
        public void SameBrigadeInstanceCannotBelongToTwoBastions()
        {
            var other = new Bastion("Other", 4, 1);
            Assert.That(other.TryAddBrigade(_brigade), Is.False);
            Assert.That(other.BrigadeCount, Is.Zero);
            Assert.That(other.TryGetBrigade(_brigade.Id, out _), Is.False);
            Assert.That(_bastion.TryGetBrigade(_brigade.Id, out var original), Is.True);
            Assert.That(original, Is.SameAs(_brigade));
            Assert.That(_source.OccupyingBrigadeIds, Does.Contain(_brigade.Id));
            Assert.That(State().CurrentModuleId, Is.EqualTo(_source.Id));
        }

        [Test]
        public void RemovedBrigadeCanJoinAnotherBastionWithoutOldPlacement()
        {
            var other = new Bastion("Other", 4, 1);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var module = other.TryInstallModule(definition, new GridPosition(0, 0)).Module;
            Assert.That(_bastion.TryStartBrigadeWork(_brigade.Id).IsSuccess, Is.True);
            _brigade.ApplyCasualties(2);

            Assert.That(_bastion.TryRemoveBrigade(_brigade.Id, out var removed), Is.True);
            Assert.That(removed, Is.SameAs(_brigade));
            Assert.That(_bastion.TryGetBrigade(_brigade.Id, out _), Is.False);
            Assert.That(_source.OccupyingBrigadeIds, Is.Empty);
            Assert.That(_source.WorkingBrigadeIds, Is.Empty);
            Assert.That(other.TryAddBrigade(removed), Is.True);
            Assert.That(other.TryDeployBrigadeToModule(removed.Id, module.Id).IsSuccess, Is.True);
            Assert.That(module.OccupyingBrigadeIds, Does.Contain(removed.Id));
            Assert.That(removed.CurrentPersonnel, Is.EqualTo(4));
            Assert.That(removed.Experience, Is.EqualTo(85));
            Assert.That(_bastion.TryAddBrigade(removed), Is.False);
        }

        [Test]
        public void DuplicateIdRejectionDoesNotClaimIndependentBrigadeInstance()
        {
            var other = new Bastion("Other", 4, 1);
            var independent = new Brigade(_brigade.Id, 1, BrigadeType.Assault, 6, 6);
            Assert.That(_bastion.TryAddBrigade(independent), Is.False);
            Assert.That(other.TryAddBrigade(independent), Is.True);
            independent.ApplyCasualties(2);
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(6));
            Assert.That(independent.CurrentPersonnel, Is.EqualTo(4));
        }

        [Test]
        public void ExternalPlacementAndReturnPreserveRosterOwnership()
        {
            var other = new Bastion("Other", 4, 1);
            Send();
            Assert.That(_bastion.TryRemoveBrigade(_brigade.Id, out _), Is.False);
            Assert.That(other.TryAddBrigade(_brigade), Is.False);
            Assert.That(State().ExternalParticipantId, Is.EqualTo(_externalId));
            Assert.That(_bastion.TryReturnBrigadeFromOutside(_brigade.Id, _externalId, _target.Id).IsSuccess, Is.True);
            Assert.That(other.TryAddBrigade(_brigade), Is.False);
            Assert.That(State().CurrentModuleId, Is.EqualTo(_target.Id));
            Assert.That(other.BrigadeCount, Is.Zero);
        }

        [Test]
        public void RepeatDepartureIsRejected()
        {
            Send();
            Assert.That(_bastion.TrySendBrigadeOutside(_brigade.Id, _source.Id, Guid.NewGuid()).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.BrigadeAlreadyExternal));
            Assert.That(State().ExternalParticipantId, Is.EqualTo(_externalId));
        }

        [Test]
        public void ExternalParticipantCannotRepresentTwoIndependentBrigades()
        {
            Send();
            var other = new Brigade(2, BrigadeType.Assault, 3, 3);
            Assert.That(_bastion.TryAddBrigade(other), Is.True);
            Assert.That(_bastion.TryDeployBrigadeToModule(other.Id, _source.Id).IsSuccess, Is.True);
            Assert.That(_bastion.TrySendBrigadeOutside(other.Id, _source.Id, _externalId).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.ExternalParticipantAlreadyAssigned));
            Assert.That(_source.OccupyingBrigadeIds, Does.Contain(other.Id));
        }

        [Test]
        public void UndeployedIsNotExternalAndCannotDepartFromAnInventedLocation()
        {
            Assert.That(_bastion.TryUndeployBrigade(_brigade.Id).IsSuccess, Is.True);
            Assert.That(State().IsExternal, Is.False);
            Assert.That(_bastion.TrySendBrigadeOutside(_brigade.Id, _source.Id, _externalId).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.BrigadeNotDeployed));
        }

        [Test]
        public void WrongDepartureModuleLeavesPlacementUnchanged()
        {
            Assert.That(_bastion.TrySendBrigadeOutside(_brigade.Id, _target.Id, _externalId).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.SourceModuleMismatch));
            Assert.That(State().CurrentModuleId, Is.EqualTo(_source.Id));
        }

        [Test]
        public void DestroyedDepartureModuleIsRejected()
        {
            _source.ApplyDamage(_source.CurrentDurability);
            Assert.That(_bastion.TrySendBrigadeOutside(_brigade.Id, _source.Id, _externalId).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.ModuleUnavailable));
            Assert.That(State().CurrentModuleId, Is.EqualTo(_source.Id));
        }

        [Test]
        public void ReturnPreservesTheOriginalBrigadeAndItsLosses()
        {
            Send();
            _brigade.ApplyCasualties(2);
            _brigade.ChangeMorale(-15);
            _brigade.ChangeFatigue(20);
            var result = _bastion.TryReturnBrigadeFromOutside(_brigade.Id, _externalId, _target.Id);
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Brigade, Is.SameAs(_brigade));
            Assert.That(_brigade.CurrentPersonnel, Is.EqualTo(4));
            Assert.That(_brigade.Experience, Is.EqualTo(85));
            Assert.That(_brigade.HasVeteranTradition, Is.True);
            Assert.That(_brigade.Morale, Is.EqualTo(65));
            Assert.That(_brigade.Fatigue, Is.EqualTo(30));
            Assert.That(State().IsExternal, Is.False);
            Assert.That(State().CurrentModuleId, Is.EqualTo(_target.Id));
            Assert.That(State().IsWorking, Is.False);
            Assert.That(_target.OccupyingBrigadeIds, Does.Contain(_brigade.Id));
        }

        [Test]
        public void OfflineModulesDoNotByThemselvesPreventDepartureOrReturn()
        {
            _source.SetPowerMode(ModulePowerMode.Offline);
            _target.SetPowerMode(ModulePowerMode.Offline);
            Send();
            Assert.That(_bastion.TryReturnBrigadeFromOutside(_brigade.Id, _externalId, _target.Id).IsSuccess, Is.True);
        }

        [Test]
        public void ReturnReleasesBindingAndAllowsAnotherDeparture()
        {
            Send();
            BrigadeOperationalState previous = State();
            Assert.That(_bastion.TryReturnBrigadeFromOutside(_brigade.Id, _externalId, _target.Id).IsSuccess, Is.True);
            Assert.That(_bastion.TryReturnBrigadeFromOutside(_brigade.Id, _externalId, _source.Id).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.BrigadeNotExternal));
            Assert.That(_bastion.TrySendBrigadeOutside(_brigade.Id, _target.Id, _externalId).IsSuccess, Is.True);
            Assert.That(previous.IsExternal, Is.True);
            Assert.That(previous.ExternalParticipantId, Is.EqualTo(_externalId));
            Assert.That(State().IsExternal, Is.True);
        }

        [Test]
        public void WrongExternalIdentityCannotReturnBrigade()
        {
            Send();
            Assert.That(_bastion.TryReturnBrigadeFromOutside(_brigade.Id, Guid.NewGuid(), _target.Id).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.ExternalParticipantMismatch));
            Assert.That(State().ExternalParticipantId, Is.EqualTo(_externalId));
            Assert.That(_target.OccupyingBrigadeIds, Is.Empty);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void UnavailableReceivingModuleLeavesBrigadeOutside(bool destroyed)
        {
            Send();
            if (destroyed)
                _target.ApplyDamage(_target.CurrentDurability);
            else
                _target.SetControlState(ModuleControlState.Occupied);

            Assert.That(_bastion.TryReturnBrigadeFromOutside(_brigade.Id, _externalId, _target.Id).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.ModuleUnavailable));
            Assert.That(State().IsExternal, Is.True);
            Assert.That(_target.OccupyingBrigadeIds, Is.Empty);
        }

        [Test]
        public void MissingReceivingModuleDoesNotLoseExternalBinding()
        {
            Send();
            Assert.That(_bastion.TryReturnBrigadeFromOutside(_brigade.Id, _externalId, Guid.NewGuid()).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.ModuleNotFound));
            Assert.That(State().ExternalParticipantId, Is.EqualTo(_externalId));
        }

        [Test]
        public void TotalLossCannotReturnAndRequiresExplicitCompletion()
        {
            Send();
            _brigade.ApplyCasualties(6);
            Assert.That(_bastion.TryReturnBrigadeFromOutside(_brigade.Id, _externalId, _target.Id).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.BrigadeDisbanded));
            Assert.That(_bastion.TryCompleteExternalBrigadeLoss(_brigade.Id, Guid.NewGuid()), Is.False);
            Assert.That(_bastion.TryCompleteExternalBrigadeLoss(_brigade.Id, _externalId), Is.True);
            Assert.That(State().IsExternal, Is.False);
            Assert.That(_bastion.TryCompleteExternalBrigadeLoss(_brigade.Id, _externalId), Is.False);
            Assert.That(_brigade.CurrentPersonnel, Is.Zero);
            Assert.That(_target.OccupyingBrigadeIds, Is.Empty);
            Assert.That(_bastion.TryRemoveBrigade(_brigade.Id, out var lost), Is.True);
            Assert.That(lost, Is.SameAs(_brigade));
        }

        [Test]
        public void LivingBrigadeCannotBeMarkedAsTotalLoss()
        {
            Send();
            Assert.That(_bastion.TryCompleteExternalBrigadeLoss(_brigade.Id, _externalId), Is.False);
            Assert.That(State().IsExternal, Is.True);
        }

        [Test]
        public void NewLocalPlanningSnapshotExcludesExternalBrigades()
        {
            Send();
            var session = new BastionTurnSession(_bastion, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.That(session.Draft.Participants.Any(item => item.BrigadeId == _brigade.Id), Is.False);
            Assert.That(session.Cycle.ActiveBrigades.Any(item => item.BrigadeId == _brigade.Id), Is.False);
            Assert.That(_bastion.TryReturnBrigadeFromOutside(_brigade.Id, _externalId, _target.Id).IsSuccess, Is.True);
            // Return does not silently rewrite an already captured turn roster.
            Assert.That(session.Draft.ParticipantCount, Is.Zero);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            session.ResolveCurrentPhase();
            session.ResolveCurrentPhase();
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.Draft.Participants.Any(item => item.BrigadeId == _brigade.Id), Is.True);
        }

        [Test]
        public void ExternalStateCannotAlsoDescribeAnInternalModule()
        {
            Assert.Throws<ArgumentException>(() => new BrigadeOperationalState(_brigade.Id, _source.Id, false, _externalId));
            Assert.Throws<ArgumentException>(() => new BrigadeOperationalState(_brigade.Id, null, false, Guid.Empty));
            Assert.Throws<ArgumentException>(() => new BrigadeOperationalState(_brigade.Id, null, true, _externalId));
        }

        [Test]
        public void FailedReturnAndRetryKeepRetainedMembershipViewsConsistent()
        {
            var sourceOccupants = _source.OccupyingBrigadeIds;
            var sourceWorkers = _source.WorkingBrigadeIds;
            var targetOccupants = _target.OccupyingBrigadeIds;
            var targetWorkers = _target.WorkingBrigadeIds;
            Assert.That(_bastion.TryStartBrigadeWork(_brigade.Id).IsSuccess, Is.True);
            CollectionAssert.AreEqual(new[] { _brigade.Id }, sourceOccupants);
            CollectionAssert.AreEqual(new[] { _brigade.Id }, sourceWorkers);

            Send();
            var departed = State();
            _target.SetControlState(ModuleControlState.Occupied);
            Assert.That(_bastion.TryReturnBrigadeFromOutside(_brigade.Id, _externalId, _target.Id).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.ModuleUnavailable));
            Assert.That(State().ExternalParticipantId, Is.EqualTo(_externalId));
            Assert.That(_bastion.TryGetBrigadeLocation(_brigade.Id, out _), Is.False);
            Assert.That(sourceOccupants, Is.Empty);
            Assert.That(sourceWorkers, Is.Empty);
            Assert.That(targetOccupants, Is.Empty);
            Assert.That(targetWorkers, Is.Empty);
            Assert.That(_bastion.TryGetBrigade(_brigade.Id, out var retained), Is.True);
            Assert.That(retained, Is.SameAs(_brigade));

            _target.SetControlState(ModuleControlState.Friendly);
            Assert.That(_bastion.TryReturnBrigadeFromOutside(_brigade.Id, _externalId, _target.Id).IsSuccess, Is.True);
            Assert.That(State().IsExternal, Is.False);
            Assert.That(State().CurrentModuleId, Is.EqualTo(_target.Id));
            Assert.That(State().IsWorking, Is.False);
            Assert.That(_bastion.TryGetBrigadeLocation(_brigade.Id, out var location), Is.True);
            Assert.That(location, Is.SameAs(_target));
            CollectionAssert.AreEqual(new[] { _brigade.Id }, targetOccupants);
            Assert.That(targetWorkers, Is.Empty);
            Assert.That(sourceOccupants, Is.Empty);
            Assert.That(sourceWorkers, Is.Empty);
            Assert.That(departed.ExternalParticipantId, Is.EqualTo(_externalId));
            Assert.That(departed.IsExternal, Is.True);
            Assert.That(_bastion.TryStartBrigadeWork(_brigade.Id).IsSuccess, Is.True);
            CollectionAssert.AreEqual(new[] { _brigade.Id }, targetWorkers);
            Assert.That(State().IsWorking, Is.True);
        }

        [Test]
        public void RejectedRegistrationInDestinationDoesNotRestoreReleasedPlacement()
        {
            var other = new Bastion("Other", 4, 1);
            var independent = new Brigade(_brigade.Id, 1, BrigadeType.Assault, 6, 6);
            Assert.That(other.TryAddBrigade(independent), Is.True);
            Assert.That(_bastion.TryStartBrigadeWork(_brigade.Id).IsSuccess, Is.True);
            var occupants = _source.OccupyingBrigadeIds;
            var workers = _source.WorkingBrigadeIds;
            Assert.That(_bastion.TryRemoveBrigade(_brigade.Id, out var removed), Is.True);
            Assert.That(removed, Is.SameAs(_brigade));
            Assert.That(other.TryAddBrigade(removed), Is.False);
            Assert.That(_bastion.BrigadeCount, Is.Zero);
            Assert.That(_bastion.TryGetBrigadeOperationalState(_brigade.Id, out _), Is.False);
            Assert.That(_bastion.TryGetBrigadeLocation(_brigade.Id, out _), Is.False);
            Assert.That(occupants, Is.Empty);
            Assert.That(workers, Is.Empty);
            Assert.That(other.TryGetBrigade(_brigade.Id, out var registered), Is.True);
            Assert.That(registered, Is.SameAs(independent));

            // The failed addition did not claim the released brigade or restore its old assignment.
            Assert.That(_bastion.TryAddBrigade(removed), Is.True);
            Assert.That(_bastion.BrigadeCount, Is.EqualTo(1));
            Assert.That(State().IsDeployed || State().IsWorking || State().IsExternal, Is.False);
            Assert.That(occupants, Is.Empty);
            Assert.That(workers, Is.Empty);
            Assert.That(_bastion.TryDeployBrigadeToModule(_brigade.Id, _source.Id).IsSuccess, Is.True);
            Assert.That(_bastion.TryStartBrigadeWork(_brigade.Id).IsSuccess, Is.True);
            CollectionAssert.AreEqual(new[] { _brigade.Id }, occupants);
            CollectionAssert.AreEqual(new[] { _brigade.Id }, workers);
            Assert.That(State().CurrentModuleId, Is.EqualTo(_source.Id));
            Assert.That(State().IsWorking, Is.True);
        }

        private void Send()
        {
            Assert.That(_bastion.TrySendBrigadeOutside(_brigade.Id, _source.Id, _externalId).IsSuccess, Is.True);
        }

        private BrigadeOperationalState State()
        {
            Assert.That(_bastion.TryGetBrigadeOperationalState(_brigade.Id, out var state), Is.True);
            return state;
        }
    }
}
