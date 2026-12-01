using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat.Resources
{
    [TestFixture]
    public sealed class WeaponActionResourceAssessorTests
    {
        private Bastion _bastion;

        [SetUp]
        public void SetUp()
        {
            _bastion = new Bastion(
                "Weapon action resource tests", 12, 3);
        }

        [Test]
        public void BallisticWeaponDoesNotRequireGridEnergy()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.None,
                magazine: true);

            LoadMagazine(module);

            module.SetPowerMode(ModulePowerMode.Offline);

            Assert.That(Assess(module).IsReady, Is.True);
        }

        [Test]
        public void UnloadedBallisticWeaponIsRejected()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.None,
                magazine: true);

            var result = Assess(module);

            Assert.That(result.IsReady, Is.False);

            Assert.That(
                result.ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .MagazineNotLoaded));
        }

        [Test]
        public void ShorterBurstCanUseRemainingAmmunition()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.None,
                magazine: true);

            LoadMagazine(module);

            Assert.That(
                Mount(module).Magazine.TryConsumeRounds(1950),
                Is.True);

            Assert.That(
                Assess(module).ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .InsufficientRounds));

            Assert.That(
                Assess(module, rounds: 50).IsReady,
                Is.True);

            Assert.That(
                Mount(module).Magazine.RemainingRounds,
                Is.EqualTo(50));
        }

        [Test]
        public void UnconfiguredWeaponIsRejected()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.None);

            Assert.That(
                Assess(module).ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .ResourceProfileNotConfigured));
        }

        [Test]
        public void ChargedLocalWeaponDoesNotRequireGrid()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.LocalAccumulator);

            Charge(module, 300);

            module.SetPowerMode(ModulePowerMode.Offline);

            Assert.That(Assess(module).IsReady, Is.True);

            Assert.That(
                Accumulator(module).StoredEnergyUnits,
                Is.EqualTo(300));
        }

        [Test]
        public void EmptyLocalAccumulatorRejectsWeapon()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.LocalAccumulator);

            var result = Assess(module);

            Assert.That(result.IsReady, Is.False);

            Assert.That(
                result.CapacitorFailureReason,
                Is.EqualTo(
                    WeaponCapacitorAllocationFailureReason
                        .InsufficientEnergy));
        }

        [Test]
        public void CombinedWeaponRequiresBothResources()
        {
            var module = InstallGun(
                2,
                WeaponEnergySupplyMode.LocalAccumulator,
                magazine: true);

            Charge(module, 300);

            Assert.That(
                Assess(module).ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .MagazineNotLoaded));

            LoadMagazine(module);

            Assert.That(Assess(module).IsReady, Is.True);

            Assert.That(
                Accumulator(module).TryDischarge(250),
                Is.True);

            Assert.That(
                Assess(module).CapacitorFailureReason,
                Is.EqualTo(
                    WeaponCapacitorAllocationFailureReason
                        .InsufficientEnergy));

            Assert.That(
                Mount(module).Magazine.RemainingRounds,
                Is.EqualTo(2000));
        }

        [Test]
        public void SharedWeaponRequiresExplicitConnection()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.SharedAccumulator);

            var bank = InstallBank(4);

            Charge(bank, 300);

            Assert.That(
                Assess(module).CapacitorFailureReason,
                Is.EqualTo(
                    WeaponCapacitorAllocationFailureReason
                        .SharedConnectionMissing));
        }

        [Test]
        public void ConnectedSharedAccumulatorSuppliesWeapon()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.SharedAccumulator);

            var bank = InstallBank(4);

            Charge(bank, 300);

            var link = new WeaponCapacitorLink(
                bank.Id, "pulse", module.Id, "main");

            Assert.That(
                Assess(module, link: link).IsReady,
                Is.True);

            Assert.That(
                Accumulator(bank).StoredEnergyUnits,
                Is.EqualTo(300));

            link.TrySetConnected(false);

            Assert.That(
                Assess(module, link: link).CapacitorFailureReason,
                Is.EqualTo(
                    WeaponCapacitorAllocationFailureReason
                        .SharedConnectionBroken));
        }

        [Test]
        public void DirectGridWeaponRequiresRealPhaseBudget()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.DirectGrid);

            InstallGenerator();

            Assert.That(
                Assess(module).ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .GridBudgetMissing));
        }

        [Test]
        public void DirectGridAssessmentUsesRemainingEnergy()
        {
            InstallGenerator();

            var module = InstallGun(
                2, WeaponEnergySupplyMode.DirectGrid);

            var budget = CreateBudget();

            Assert.That(
                Assess(module, budget: budget).IsReady,
                Is.True);

            Assert.That(
                budget.TotalSpentEnergyUnits,
                Is.Zero);

            // Initial reserve: 300 - 20 - 10 = 270.
            // Leave only 70 units for the weapon.
            Assert.That(
                budget.TrySpendForDirectGrid(200),
                Is.True);

            Assert.That(
                Assess(module, budget: budget)
                    .DirectGridFailureReason,
                Is.EqualTo(
                    WeaponDirectGridAllocationFailureReason
                        .InsufficientEnergy));
        }

        [Test]
        public void ForeignBudgetCannotProvideWeaponEnergy()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.DirectGrid);

            var other = new Bastion("Other", 4, 2);

            var budget =
                other.GetOrCreatePhaseGridEnergyBudget(
                    1, 1, 1);

            Assert.That(
                Assess(module, budget: budget)
                    .DirectGridFailureReason,
                Is.EqualTo(
                    WeaponDirectGridAllocationFailureReason
                        .BudgetNotOwnedByBastion));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void UnavailableModuleCannotUseStoredResources(
            bool destroyed)
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.LocalAccumulator);

            Charge(module, 300);

            if (destroyed)
            {
                module.ApplyDamage(module.CurrentDurability);
            }
            else
            {
                module.SetControlState(
                    ModuleControlState.Occupied);
            }

            Assert.That(
                Assess(module).ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .WeaponModuleUnavailable));

            Assert.That(
                Accumulator(module).StoredEnergyUnits,
                Is.EqualTo(300));
        }

        [Test]
        public void MissingModuleAndMountAreRejected()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.LocalAccumulator);

            var missingModule =
                WeaponActionResourceAssessor.Assess(
                    _bastion,
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    "main");

            Assert.That(
                missingModule.ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .WeaponModuleMissing));

            var missingMount =
                WeaponActionResourceAssessor.Assess(
                    _bastion,
                    Guid.NewGuid(),
                    module.Id,
                    "missing");

            Assert.That(
                missingMount.ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .MountMissing));
        }

        [Test]
        public void UnpreparedWeaponIsRejected()
        {
            var module = InstallGun(
                2,
                WeaponEnergySupplyMode.LocalAccumulator,
                ready: false);

            Charge(module, 300);

            Assert.That(
                Assess(module).ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .WeaponNotReady));
        }

        [Test]
        public void LocalWeaponCannotUseExternalCapacitor()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.LocalAccumulator);

            var bank = InstallBank(4);

            Charge(bank, 300);

            var link = new WeaponCapacitorLink(
                bank.Id, "pulse", module.Id, "main");

            Assert.That(
                Assess(module, link: link).ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .UnexpectedCapacitorLink));
        }

        [Test]
        public void RepeatedAssessmentNeverConsumesResources()
        {
            var module = InstallGun(
                2,
                WeaponEnergySupplyMode.LocalAccumulator,
                magazine: true);

            LoadMagazine(module);

            Charge(module, 300);

            for (int i = 0; i < 3; i++)
            {
                Assert.That(
                    Assess(module).IsReady,
                    Is.True);
            }

            Assert.That(
                Mount(module).Magazine.RemainingRounds,
                Is.EqualTo(2000));

            Assert.That(
                Accumulator(module).StoredEnergyUnits,
                Is.EqualTo(300));

            Assert.That(
                Mount(module).RecordedShotCount,
                Is.Zero);

            Assert.That(Mount(module).IsReadyToFire, Is.True);
        }

        private WeaponActionResourceAssessment Assess(
            ModuleInstance module,
            int? rounds = null,
            PhaseGridEnergyBudget budget = null,
            WeaponCapacitorLink link = null)
        {
            return WeaponActionResourceAssessor.Assess(
                _bastion,
                Guid.NewGuid(),
                module.Id,
                "main",
                requestedRounds: rounds,
                gridBudget: budget,
                capacitorLink: link);
        }

        private PhaseGridEnergyBudget CreateBudget()
        {
            return _bastion.GetOrCreatePhaseGridEnergyBudget(
                1, 1, 1);
        }

        private ModuleInstance InstallGenerator()
        {
            var module = Install(
                0,
                20,
                new PowerGenerationFeatureDefinition(300, 0));

            module.SetPowerMode(ModulePowerMode.Active);

            return module;
        }

        private ModuleInstance InstallBank(int x)
        {
            return Install(
                x,
                10,
                NewAccumulator());
        }

        private ModuleInstance InstallGun(
            int x,
            WeaponEnergySupplyMode mode,
            bool magazine = false,
            bool ready = true)
        {
            bool usesAccumulator =
                mode == WeaponEnergySupplyMode.LocalAccumulator ||
                mode == WeaponEnergySupplyMode.SharedAccumulator;

            var weapon = new WeaponMountFeatureDefinition(
                mountKey: "main",
                weaponTypeId: "weapon.action-resource-test",
                deliveryMode:
                    mode == WeaponEnergySupplyMode.None
                        ? WeaponDeliveryMode.DirectProjectile
                        : WeaponDeliveryMode.InstantBeam,
                requiredGunners: 0,
                preparationPhases: 0,
                aimingPhases: 0,
                reloadPhases: 1,
                cooldownPhases: 1,
                energyPerShot:
                    mode == WeaponEnergySupplyMode.None ? 0 : 100,
                magazine: magazine
                    ? WeaponMagazineStateTests.MachineGunMagazine()
                    : null,
                energySupplyMode: mode,
                energyAccumulatorKey:
                    usesAccumulator ? "pulse" : null);

            var features =
                new List<IModuleFeatureDefinition> { weapon };

            if (mode == WeaponEnergySupplyMode.LocalAccumulator)
                features.Add(NewAccumulator());

            var module = Install(
                x,
                10,
                features.ToArray());

            module.SetPowerMode(ModulePowerMode.Active);

            if (ready)
            {
                Assert.That(
                    Mount(module).TryBeginPreparation(),
                    Is.True);

                Assert.That(
                    Mount(module).IsReadyToFire,
                    Is.True);
            }

            return module;
        }

        private ModuleInstance Install(
            int x,
            int powerConsumption,
            params IModuleFeatureDefinition[] features)
        {
            var source = InitialModuleDefinitions
                .CreateCatalog()
                .GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            var definition = new ModuleDefinition(
                id: "module.weapon-action-resource-test",
                nameLocalizationKey:
                    "module.weapon-action-resource-test",
                category: source.Category,
                type: source.Type,
                size: new GridSize(1, 1),
                massKg: source.MassKg,
                cost: source.Cost,
                maxDurability: source.MaxDurability,
                damagedDurabilityThreshold:
                    source.DamagedDurabilityThreshold,
                criticalDurabilityThreshold:
                    source.CriticalDurabilityThreshold,
                idlePowerConsumption: powerConsumption,
                activePowerConsumption: powerConsumption,
                heatGeneration: 0,
                crewRequirement: source.CrewRequirement,
                features: features);

            var placement = _bastion.TryInstallModule(
                definition,
                new GridPosition(x, 0));

            Assert.That(placement.IsSuccess, Is.True);

            return placement.Module;
        }

        private static EnergyAccumulatorFeatureDefinition
            NewAccumulator()
        {
            return new EnergyAccumulatorFeatureDefinition(
                "pulse", 1000, 1000, 1000);
        }

        private static WeaponMountState Mount(
            ModuleInstance module)
        {
            Assert.That(
                module.TryGetWeaponMount("main", out var mount),
                Is.True);

            return mount;
        }

        private static EnergyAccumulatorState Accumulator(
            ModuleInstance module)
        {
            Assert.That(
                module.TryGetEnergyAccumulator(
                    "pulse", out var accumulator),
                Is.True);

            return accumulator;
        }

        private static void Charge(
            ModuleInstance module,
            long energyUnits)
        {
            Assert.That(
                Accumulator(module).TryChargeForPhase(
                    1, 1, energyUnits),
                Is.True);
        }

        private static void LoadMagazine(
            ModuleInstance module)
        {
            Assert.That(
                Mount(module).Magazine.TryInstallFullPackage(
                    WeaponMagazineStateTests.BeltBox()),
                Is.True);
        }
    }
}