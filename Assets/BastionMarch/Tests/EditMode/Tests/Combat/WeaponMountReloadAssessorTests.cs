using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Resolution;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class WeaponMountReloadAssessorTests
    {
        private Bastion _bastion;
        private ModuleInstance _module;
        private Brigade _brigade;
        private WeaponMountState _mount;
        private ReloadWeaponMountOrder _order;

        [SetUp]
        public void SetUp()
        {
            ModuleDefinition source =
                InitialModuleDefinitions.CreateCatalog()
                    .GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            var weapon = new WeaponMountFeatureDefinition(
                mountKey: "main",
                weaponTypeId: "weapon.reload-test",
                deliveryMode: WeaponDeliveryMode.BallisticProjectile,
                requiredGunners: 5,
                preparationPhases: 0,
                aimingPhases: 0,
                reloadPhases: 2,
                cooldownPhases: 3,
                energyPerShot: 0);

            var definition = new ModuleDefinition(
                id: "module.reload-test",
                nameLocalizationKey: "module.reload-test",
                category: source.Category,
                type: source.Type,
                size: source.Size,
                massKg: source.MassKg,
                cost: source.Cost,
                maxDurability: source.MaxDurability,
                damagedDurabilityThreshold:
                    source.DamagedDurabilityThreshold,
                criticalDurabilityThreshold:
                    source.CriticalDurabilityThreshold,
                idlePowerConsumption: source.IdlePowerConsumption,
                activePowerConsumption: source.ActivePowerConsumption,
                heatGeneration: source.HeatGeneration,
                crewRequirement: source.CrewRequirement,
                features: new IModuleFeatureDefinition[] { weapon });

            _bastion = new Bastion("reload-test", 2, 1);

            ModulePlacementResult placement =
                _bastion.TryInstallModule(
                    definition,
                    new GridPosition(0, 0));

            Assert.That(placement.IsSuccess, Is.True);

            _module = placement.Module;

            Assert.That(
                _module.TryGetWeaponMount("main", out _mount),
                Is.True);

            _brigade = new Brigade(
                1, BrigadeType.Gunner, 6, 6);

            Assert.That(_bastion.TryAddBrigade(_brigade), Is.True);

            Assert.That(
                _bastion.TryDeployBrigadeToModule(
                    _brigade.Id, _module.Id).IsSuccess,
                Is.True);

            _order = OrderFor(_brigade.Id);
        }

        [Test]
        public void EligibleCrewCanReloadWithoutAssessmentMutation()
        {
            RecordShot();

            WeaponMountReloadFailureReason result =
                WeaponMountReloadAssessor.Assess(_bastion, _order);

            Assert.That(result,
                Is.EqualTo(WeaponMountReloadFailureReason.None));

            Assert.That(_mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(_mount.RemainingCooldownPhases, Is.EqualTo(3));

            Assert.That(_mount.TryApplyReloadPhase(), Is.True);

            Assert.That(_mount.RemainingReloadPhases, Is.EqualTo(1));
            Assert.That(_mount.RemainingCooldownPhases, Is.EqualTo(3));
        }

        [Test]
        public void MountCannotReloadBeforeShotOrAfterReloadComplete()
        {
            Assert.That(
                WeaponMountReloadAssessor.Assess(_bastion, _order),
                Is.EqualTo(
                    WeaponMountReloadFailureReason.MountNotReloading));

            RecordShot();

            Assert.That(_mount.TryApplyReloadPhase(), Is.True);
            Assert.That(_mount.TryApplyReloadPhase(), Is.True);

            Assert.That(_mount.Stage,
                Is.EqualTo(WeaponMountStage.Recovering));

            Assert.That(
                WeaponMountReloadAssessor.Assess(_bastion, _order),
                Is.EqualTo(
                    WeaponMountReloadFailureReason.MountNotReloading));
        }

        [Test]
        public void UnknownMountAndModuleAreRejected()
        {
            RecordShot();

            var missingMount = new ReloadWeaponMountOrder(
                Guid.NewGuid(),
                _brigade.Id,
                _module.Id,
                "missing");

            Assert.That(
                WeaponMountReloadAssessor.Assess(
                    _bastion, missingMount),
                Is.EqualTo(
                    WeaponMountReloadFailureReason.WeaponMountNotFound));

            var missingModule = new ReloadWeaponMountOrder(
                Guid.NewGuid(),
                _brigade.Id,
                Guid.NewGuid(),
                "main");

            Assert.That(
                WeaponMountReloadAssessor.Assess(
                    _bastion, missingModule),
                Is.EqualTo(
                    WeaponMountReloadFailureReason.ModuleNotFound));
        }

        [Test]
        public void CrewMustBeDeployedToWeaponCompartment()
        {
            RecordShot();

            var other = new Brigade(
                2, BrigadeType.Gunner, 6, 6);

            Assert.That(_bastion.TryAddBrigade(other), Is.True);

            Assert.That(
                WeaponMountReloadAssessor.Assess(
                    _bastion, OrderFor(other.Id)),
                Is.EqualTo(
                    WeaponMountReloadFailureReason.BrigadeNotDeployed));
        }

        [Test]
        public void InsufficientPersonnelCannotReload()
        {
            RecordShot();

            var smallCrew = new Brigade(
                3, BrigadeType.Gunner, 3, 3);

            Assert.That(_bastion.TryAddBrigade(smallCrew), Is.True);

            Assert.That(
                _bastion.TryDeployBrigadeToModule(
                    smallCrew.Id, _module.Id).IsSuccess,
                Is.True);

            Assert.That(
                WeaponMountReloadAssessor.Assess(
                    _bastion, OrderFor(smallCrew.Id)),
                Is.EqualTo(
                    WeaponMountReloadFailureReason.InsufficientPersonnel));

            Assert.That(_mount.RemainingReloadPhases, Is.EqualTo(2));
        }

        [Test]
        public void ResolverDoesNotSilentlyCompleteUnsupportedReload()
        {
            RecordShot();

            var cycle = new TurnCycle(
                1,
                2,
                new[]
                {
                    new TurnBrigadeParticipant(
                        _brigade.Id,
                        _brigade.Number)
                });

            var draft = new TurnPlanDraft(
                cycle.TurnNumber,
                cycle.ActionPhaseCount,
                cycle.ActiveBrigades);

            Assert.That(
                draft.TryAddOrderWithReservation(
                    _order,
                    new PhaseReservation(
                        _order.OrderId,
                        1,
                        _brigade.Id)),
                Is.True);

            ConfirmedTurnPlan plan =
                ConfirmedTurnPlan.CreateSnapshot(draft);

            Assert.That(
                cycle.TryConfirmPlanning().IsSuccess,
                Is.True);

            var resolver = new TurnPhaseResolver(
                cycle,
                plan,
                new OrderExecutionRegistry(),
                brigadeId => null,
                _bastion);

            Assert.Throws<NotSupportedException>(() =>
                resolver.ResolvePhase(1));

            Assert.That(_mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(_mount.RemainingCooldownPhases, Is.EqualTo(3));
            Assert.That(cycle.CurrentActionPhase, Is.EqualTo(1));
        }

        private ReloadWeaponMountOrder OrderFor(Guid brigadeId)
        {
            return new ReloadWeaponMountOrder(
                Guid.NewGuid(),
                brigadeId,
                _module.Id,
                "main");
        }

        private void RecordShot()
        {
            Assert.That(_mount.TryBeginPreparation(), Is.True);
            Assert.That(_mount.IsReadyToFire, Is.True);
            Assert.That(_mount.TryRecordShot(), Is.True);
        }
    }
}
