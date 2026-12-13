using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Turns.Orders;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class WeaponMountPreparationOrderTests
    {
        [Test]
        public void OrderStoresIdentityAndRequiresOnePhase()
        {
            var order = new PrepareWeaponMountOrder(
                Guid.NewGuid(), Guid.NewGuid(),
                Guid.NewGuid(), "main");

            Assert.That(order.RequiredPhases, Is.EqualTo(1));
            Assert.That(order.MountKey, Is.EqualTo("main"));
            Assert.That(order.ModuleId, Is.Not.EqualTo(Guid.Empty));
        }

        [Test]
        public void OrderRejectsInvalidIdentifiers()
        {
            Guid brigadeId = Guid.NewGuid();
            Guid moduleId = Guid.NewGuid();

            Assert.Throws<ArgumentException>(() =>
                new PrepareWeaponMountOrder(
                    Guid.Empty, brigadeId, moduleId, "main"));

            Assert.Throws<ArgumentException>(() =>
                new PrepareWeaponMountOrder(
                    Guid.NewGuid(), Guid.Empty, moduleId, "main"));

            Assert.Throws<ArgumentException>(() =>
                new PrepareWeaponMountOrder(
                    Guid.NewGuid(), brigadeId, Guid.Empty, "main"));

            Assert.Throws<ArgumentException>(() =>
                new PrepareWeaponMountOrder(
                    Guid.NewGuid(), brigadeId, moduleId, ""));
        }

        [Test]
        public void ValidBrigadeCanPrepareWeaponWithoutMutation()
        {
            var setup = CreateSetup();
            var order = CreateOrder(setup);

            Assert.That(
                WeaponMountPreparationAssessor.Assess(
                    setup.Bastion, order),
                Is.EqualTo(WeaponMountPreparationFailureReason.None));

            setup.Module.TryGetWeaponMount("main", out var state);

            Assert.That(state.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(state.PreparationProgress, Is.Zero);

            // Assessment сам не начинает подготовку.
            Assert.That(
                WeaponMountPreparationAssessor.Assess(
                    setup.Bastion, order),
                Is.EqualTo(WeaponMountPreparationFailureReason.None));

            Assert.That(state.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(state.PreparationProgress, Is.Zero);
        }

        [Test]
        public void RejectsWrongLocationAndMissingModule()
        {
            var setup = CreateSetup();

            var wrongModule = new PrepareWeaponMountOrder(
                Guid.NewGuid(), setup.Brigade.Id,
                Guid.NewGuid(), "main");

            Assert.That(
                WeaponMountPreparationAssessor.Assess(
                    setup.Bastion, wrongModule),
                Is.EqualTo(
                    WeaponMountPreparationFailureReason.ModuleNotFound));

            ModuleDefinition plainDefinition =
                InitialModuleDefinitions.CreateCatalog()
                    .GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            ModuleInstance other =
                setup.Bastion.TryInstallModule(
                    plainDefinition, new GridPosition(1, 0)).Module;

            var wrongLocation = new PrepareWeaponMountOrder(
                Guid.NewGuid(), setup.Brigade.Id,
                other.Id, "main");

            Assert.That(
                WeaponMountPreparationAssessor.Assess(
                    setup.Bastion, wrongLocation),
                Is.EqualTo(
                    WeaponMountPreparationFailureReason.BrigadeInOtherModule));

            var missingMount = new PrepareWeaponMountOrder(
                Guid.NewGuid(), setup.Brigade.Id,
                setup.Module.Id, "secondary");

            Assert.That(
                WeaponMountPreparationAssessor.Assess(
                    setup.Bastion, missingMount),
                Is.EqualTo(
                    WeaponMountPreparationFailureReason.WeaponMountNotFound));
        }

        [Test]
        public void IncapacitatedLivingCrewCannotPrepareWeapon()
        {
            var setup = CreateSetup();
            setup.Brigade.ApplyWounds(0, setup.Brigade.CurrentPersonnel);
            Assert.That(setup.Brigade.IsDisbanded, Is.False);
            Assert.That(WeaponMountPreparationAssessor.Assess(setup.Bastion, CreateOrder(setup)),
                Is.EqualTo(WeaponMountPreparationFailureReason.InsufficientPersonnel));
        }

        [Test]
        public void UnderstaffedCrewCanPrepareWeapon()
        {
            var setup = CreateSetup(personnel: 3);
            var order = CreateOrder(setup);

            Assert.That(
                WeaponMountPreparationAssessor.Assess(setup.Bastion, order),
                Is.EqualTo(WeaponMountPreparationFailureReason.None));
        }

        [Test]
        public void RejectsDisbandedBrigade()
        {
            var setup = CreateSetup();
            var order = CreateOrder(setup);

            setup.Brigade.ApplyCasualties(6);

            Assert.That(
                WeaponMountPreparationAssessor.Assess(
                    setup.Bastion, order),
                Is.EqualTo(
                    WeaponMountPreparationFailureReason.BrigadeDisbanded));
        }

        [Test]
        public void RejectsDestroyedOrUncontrolledModule()
        {
            var first = CreateSetup();
            first.Module.ApplyDamage(first.Module.Definition.MaxDurability);

            Assert.That(
                WeaponMountPreparationAssessor.Assess(
                    first.Bastion, CreateOrder(first)),
                Is.EqualTo(
                    WeaponMountPreparationFailureReason.ModuleDestroyed));

            var second = CreateSetup();
            second.Module.SetControlState(ModuleControlState.Occupied);

            Assert.That(
                WeaponMountPreparationAssessor.Assess(
                    second.Bastion, CreateOrder(second)),
                Is.EqualTo(
                    WeaponMountPreparationFailureReason.ModuleNotFriendlyControlled));
        }

        [Test]
        public void ReadyOrRecoveringMountCannotReceivePreparation()
        {
            var setup = CreateSetup();
            var order = CreateOrder(setup);

            setup.Module.TryGetWeaponMount("main", out var state);

            state.TryBeginPreparation();

            Assert.That(
                WeaponMountPreparationAssessor.Assess(
                    setup.Bastion, order),
                Is.EqualTo(WeaponMountPreparationFailureReason.None));

            state.TryAdvanceActionPhase();
            state.TryAdvanceActionPhase();
            state.TryAdvanceActionPhase();

            Assert.That(state.IsReadyToFire, Is.True);

            Assert.That(
                WeaponMountPreparationAssessor.Assess(
                    setup.Bastion, order),
                Is.EqualTo(
                    WeaponMountPreparationFailureReason.MountUnavailable));

            state.TryRecordShot();

            Assert.That(
                WeaponMountPreparationAssessor.Assess(
                    setup.Bastion, order),
                Is.EqualTo(
                    WeaponMountPreparationFailureReason.MountUnavailable));
        }

        private static PrepareWeaponMountOrder CreateOrder(
            (Bastion Bastion, ModuleInstance Module, Brigade Brigade) setup)
        {
            return new PrepareWeaponMountOrder(
                Guid.NewGuid(), setup.Brigade.Id,
                setup.Module.Id, "main");
        }

        private static (
            Bastion Bastion, ModuleInstance Module, Brigade Brigade)
            CreateSetup(int personnel = 6)
        {
            ModuleDefinition source =
                InitialModuleDefinitions.CreateCatalog()
                    .GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            var mount = new WeaponMountFeatureDefinition(
                mountKey: "main",
                weaponTypeId: "weapon.test",
                deliveryMode: WeaponDeliveryMode.BallisticProjectile,
                requiredGunners: 5,
                preparationPhases: 2,
                aimingPhases: 1,
                reloadPhases: 2,
                cooldownPhases: 1,
                energyPerShot: 0);

            var definition = new ModuleDefinition(
                id: "module.test-armed",
                nameLocalizationKey: "module.test-armed",
                category: source.Category,
                type: source.Type,
                size: source.Size,
                massKg: source.MassKg,
                cost: source.Cost,
                maxDurability: source.MaxDurability,
                damagedDurabilityThreshold: source.DamagedDurabilityThreshold,
                criticalDurabilityThreshold: source.CriticalDurabilityThreshold,
                idlePowerConsumption: source.IdlePowerConsumption,
                activePowerConsumption: source.ActivePowerConsumption,
                heatGeneration: source.HeatGeneration,
                crewRequirement: source.CrewRequirement,
                features: new IModuleFeatureDefinition[] { mount });

            var bastion = new Bastion("weapon-test", 2, 1);

            ModuleInstance module = bastion.TryInstallModule(
                definition, new GridPosition(0, 0)).Module;

            var brigade = new Brigade(
                number: 1,
                type: BrigadeType.Gunner,
                currentPersonnel: personnel,
                maximumPersonnel: 6);

            Assert.That(bastion.TryAddBrigade(brigade), Is.True);

            Assert.That(
                bastion.TryDeployBrigadeToModule(
                    brigade.Id, module.Id).IsSuccess,
                Is.True);

            return (bastion, module, brigade);
        }
    }
}
