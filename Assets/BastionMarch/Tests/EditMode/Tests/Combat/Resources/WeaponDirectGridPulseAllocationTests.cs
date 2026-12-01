using System;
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
    public sealed class WeaponDirectGridPulseAllocationTests
    {
        private Bastion _bastion;

        [SetUp]
        public void SetUp()
        {
            _bastion = new Bastion(
                "DirectGrid allocation tests",
                12,
                3);

            var generator = Install(
                0,
                20,
                new PowerGenerationFeatureDefinition(
                    maximumPowerOutput: 300,
                    fuelConsumptionPerTurn: 0));

            generator.SetPowerMode(ModulePowerMode.Active);
        }

        [Test]
        public void PreparationDoesNotSpendEnergy()
        {
            var weapon = InstallWeapon(2);
            var budget = CreateBudget();

            var allocation = Prepare(budget, Pulse(weapon));

            Assert.That(allocation.IsApproved, Is.True);

            Assert.That(
                allocation.TotalRequiredEnergyUnits,
                Is.EqualTo(100));

            Assert.That(
                budget.DirectGridSpentEnergyUnits,
                Is.Zero);

            Assert.That(
                budget.RemainingEnergyUnits,
                Is.EqualTo(270));

            Assert.That(
                Mount(weapon).RecordedShotCount,
                Is.Zero);
        }

        [Test]
        public void CommitSpendsEnergyWithoutRecordingShot()
        {
            var weapon = InstallWeapon(2);
            var budget = CreateBudget();

            var allocation = Prepare(budget, Pulse(weapon));

            AssertCommit(allocation);

            Assert.That(
                budget.DirectGridSpentEnergyUnits,
                Is.EqualTo(100));

            Assert.That(
                budget.RemainingEnergyUnits,
                Is.EqualTo(170));

            Assert.That(Mount(weapon).IsReadyToFire, Is.True);

            Assert.That(
                Mount(weapon).RecordedShotCount,
                Is.Zero);
        }

        [Test]
        public void MultipleWeaponsShareOneBudget()
        {
            var first = InstallWeapon(2);
            var second = InstallWeapon(4);

            var budget = CreateBudget();

            var allocation = Prepare(
                budget,
                Pulse(first),
                Pulse(second));

            AssertCommit(allocation);

            Assert.That(
                budget.DirectGridSpentEnergyUnits,
                Is.EqualTo(200));

            Assert.That(
                budget.RemainingEnergyUnits,
                Is.EqualTo(60));
        }

        [Test]
        public void InsufficientEnergyRejectsEntireBatch()
        {
            var first = InstallWeapon(2, energyPerShot: 150);
            var second = InstallWeapon(4, energyPerShot: 150);

            var budget = CreateBudget();

            AssertRejected(
                Prepare(budget, Pulse(first), Pulse(second)),
                WeaponDirectGridAllocationFailureReason
                    .InsufficientEnergy);

            Assert.That(
                budget.DirectGridSpentEnergyUnits,
                Is.Zero);

            Assert.That(
                budget.RemainingEnergyUnits,
                Is.EqualTo(260));
        }

        [Test]
        public void DuplicateRequestIsRejected()
        {
            var weapon = InstallWeapon(2);
            var budget = CreateBudget();
            var request = Pulse(weapon);

            AssertRejected(
                Prepare(budget, request, request),
                WeaponDirectGridAllocationFailureReason
                    .DuplicateRequest);

            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void DuplicateWeaponIsRejected()
        {
            var weapon = InstallWeapon(2);
            var budget = CreateBudget();

            AssertRejected(
                Prepare(budget, Pulse(weapon), Pulse(weapon)),
                WeaponDirectGridAllocationFailureReason
                    .DuplicateWeapon);

            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void CommittedAllocationCannotBeCommittedAgain()
        {
            var weapon = InstallWeapon(2);
            var budget = CreateBudget();

            var allocation = Prepare(budget, Pulse(weapon));

            AssertCommit(allocation);

            Assert.That(
                allocation.TryCommit(out var reason),
                Is.False);

            Assert.That(
                reason,
                Is.EqualTo(
                    WeaponDirectGridAllocationFailureReason
                        .AlreadyCommitted));

            Assert.That(
                budget.DirectGridSpentEnergyUnits,
                Is.EqualTo(100));
        }

        [Test]
        public void NewBatchCannotAllocateSameWeaponAgain()
        {
            var weapon = InstallWeapon(2);
            var budget = CreateBudget();

            AssertCommit(
                Prepare(budget, Pulse(weapon)));

            AssertRejected(
                Prepare(budget, Pulse(weapon)),
                WeaponDirectGridAllocationFailureReason
                    .AlreadyAllocated);

            Assert.That(
                budget.DirectGridSpentEnergyUnits,
                Is.EqualTo(100));
        }

        [Test]
        public void CompetingPreparedBatchesCannotOverspendBudget()
        {
            var first = InstallWeapon(2, energyPerShot: 200);
            var second = InstallWeapon(4, energyPerShot: 200);

            var budget = CreateBudget();

            var firstAllocation =
                Prepare(budget, Pulse(first));

            var secondAllocation =
                Prepare(budget, Pulse(second));

            Assert.That(firstAllocation.IsApproved, Is.True);
            Assert.That(secondAllocation.IsApproved, Is.True);

            AssertCommit(firstAllocation);

            Assert.That(
                secondAllocation.TryCommit(out var reason),
                Is.False);

            Assert.That(
                reason,
                Is.EqualTo(
                    WeaponDirectGridAllocationFailureReason
                        .InsufficientEnergy));

            Assert.That(
                budget.DirectGridSpentEnergyUnits,
                Is.EqualTo(200));
        }

        [Test]
        public void WeaponPoweredOffAfterPreparationCannotCommit()
        {
            var weapon = InstallWeapon(2);
            var budget = CreateBudget();

            var allocation = Prepare(budget, Pulse(weapon));

            Assert.That(allocation.IsApproved, Is.True);

            weapon.SetPowerMode(ModulePowerMode.Offline);

            Assert.That(
                allocation.TryCommit(out var reason),
                Is.False);

            Assert.That(
                reason,
                Is.EqualTo(
                    WeaponDirectGridAllocationFailureReason
                        .GridNotActive));

            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void WeaponMustHaveActivePowerInDistributionSnapshot()
        {
            var weapon = InstallWeapon(2);

            weapon.SetPowerMode(ModulePowerMode.Standby);

            var budget = CreateBudget();

            // Changing the requested mode alone cannot
            // retroactively grant power in this budget.
            weapon.SetPowerMode(ModulePowerMode.Active);

            AssertRejected(
                Prepare(budget, Pulse(weapon)),
                WeaponDirectGridAllocationFailureReason
                    .GridNotActive);

            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void UnpreparedWeaponIsRejected()
        {
            var weapon = InstallWeapon(2, ready: false);
            var budget = CreateBudget();

            AssertRejected(
                Prepare(budget, Pulse(weapon)),
                WeaponDirectGridAllocationFailureReason
                    .WeaponNotReady);
        }

        [Test]
        public void DestroyedWeaponCannotCommitPreparedAllocation()
        {
            var weapon = InstallWeapon(2);
            var budget = CreateBudget();

            var allocation = Prepare(budget, Pulse(weapon));

            Assert.That(allocation.IsApproved, Is.True);

            weapon.ApplyDamage(weapon.CurrentDurability);

            Assert.That(
                allocation.TryCommit(out var reason),
                Is.False);

            Assert.That(
                reason,
                Is.EqualTo(
                    WeaponDirectGridAllocationFailureReason
                        .WeaponModuleUnavailable));

            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void OccupiedWeaponIsRejected()
        {
            var weapon = InstallWeapon(2);

            weapon.SetControlState(
                ModuleControlState.Occupied);

            var budget = CreateBudget();

            AssertRejected(
                Prepare(budget, Pulse(weapon)),
                WeaponDirectGridAllocationFailureReason
                    .WeaponModuleUnavailable);
        }

        [Test]
        public void CapacitorWeaponCannotUseDirectGridAllocation()
        {
            var weapon = InstallWeapon(
                2,
                mode: WeaponEnergySupplyMode.LocalAccumulator);

            var budget = CreateBudget();

            AssertRejected(
                Prepare(budget, Pulse(weapon)),
                WeaponDirectGridAllocationFailureReason
                    .UnsupportedEnergyMode);

            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void ClosedBudgetRejectsAllocation()
        {
            var weapon = InstallWeapon(2);
            var budget = CreateBudget();

            budget.Close();

            AssertRejected(
                Prepare(budget, Pulse(weapon)),
                WeaponDirectGridAllocationFailureReason
                    .BudgetClosed);
        }

        [Test]
        public void DirectGridSpendingReducesEnergyForCharging()
        {
            var weapon = InstallWeapon(2);
            var budget = CreateBudget();

            AssertCommit(
                Prepare(budget, Pulse(weapon)));

            Assert.That(
                budget.TrySpendForCharging(171),
                Is.False);

            Assert.That(
                budget.TrySpendForCharging(170),
                Is.True);

            Assert.That(
                budget.TotalSpentEnergyUnits,
                Is.EqualTo(270));

            Assert.That(
                budget.RemainingEnergyUnits,
                Is.Zero);
        }

        [Test]
        public void RequestIdCannotBeReusedForDifferentWeapon()
        {
            var first = InstallWeapon(2);
            var second = InstallWeapon(4);

            var budget = CreateBudget();
            var request = Pulse(first);

            AssertCommit(Prepare(budget, request));

            var repeated = new WeaponDirectGridPulseRequest(
                request.RequestId,
                second.Id,
                "main");

            AssertRejected(
                Prepare(budget, repeated),
                WeaponDirectGridAllocationFailureReason
                    .AlreadyAllocated);

            Assert.That(
                budget.DirectGridSpentEnergyUnits,
                Is.EqualTo(100));
        }

        private PhaseGridEnergyBudget CreateBudget()
        {
            return _bastion.GetOrCreatePhaseGridEnergyBudget(
                turnNumber: 1,
                actionPhase: 1,
                energyUnitsPerPowerUnitPerPhase: 1);
        }

        private WeaponDirectGridPulseAllocation Prepare(
            PhaseGridEnergyBudget budget,
            params WeaponDirectGridPulseRequest[] requests)
        {
            return WeaponDirectGridPulseAllocation.Prepare(
                _bastion,
                budget,
                requests);
        }

        private ModuleInstance InstallWeapon(
            int x,
            int energyPerShot = 100,
            bool ready = true,
            WeaponEnergySupplyMode mode =
                WeaponEnergySupplyMode.DirectGrid)
        {
            var definition =
                new WeaponMountFeatureDefinition(
                    mountKey: "main",
                    weaponTypeId: "weapon.direct-grid-test",
                    deliveryMode: WeaponDeliveryMode.InstantBeam,
                    requiredGunners: 0,
                    preparationPhases: 0,
                    aimingPhases: 0,
                    reloadPhases: 0,
                    cooldownPhases: 0,
                    energyPerShot: energyPerShot,
                    energySupplyMode: mode,
                    energyAccumulatorKey:
                        mode == WeaponEnergySupplyMode.LocalAccumulator
                            ? "breech"
                            : null);

            var module = Install( x, 10, definition);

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
                id: "module.direct-grid-test",
                nameLocalizationKey: "module.direct-grid-test",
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

        private static WeaponMountState Mount(
            ModuleInstance module)
        {
            Assert.That(
                module.TryGetWeaponMount("main", out var mount),
                Is.True);

            return mount;
        }

        private static WeaponDirectGridPulseRequest Pulse(
            ModuleInstance module)
        {
            return new WeaponDirectGridPulseRequest(
                Guid.NewGuid(),
                module.Id,
                "main");
        }

        private static void AssertCommit(
            WeaponDirectGridPulseAllocation allocation)
        {
            Assert.That(allocation.IsApproved, Is.True);

            Assert.That(
                allocation.TryCommit(out var reason),
                Is.True);

            Assert.That(
                reason,
                Is.EqualTo(
                    WeaponDirectGridAllocationFailureReason.None));

            Assert.That(allocation.IsCommitted, Is.True);
        }

        private static void AssertRejected(
            WeaponDirectGridPulseAllocation allocation,
            WeaponDirectGridAllocationFailureReason expected)
        {
            Assert.That(allocation.IsApproved, Is.False);

            Assert.That(
                allocation.FailureReason,
                Is.EqualTo(expected));

            Assert.That(
                allocation.TryCommit(out var reason),
                Is.False);

            Assert.That(reason, Is.EqualTo(expected));
        }
        
        [Test]
        public void RepeatedBudgetRequestReturnsSameInstance()
        {
            var weapon = InstallWeapon(2);

            var first = CreateBudget();

            AssertCommit(Prepare(first, Pulse(weapon)));

            var second = CreateBudget();

            Assert.That(second, Is.SameAs(first));
            Assert.That(second.DirectGridSpentEnergyUnits,
                Is.EqualTo(100));
            Assert.That(second.RemainingEnergyUnits,
                Is.EqualTo(170));
        }

        [Test]
        public void ForeignBastionBudgetIsRejected()
        {
            var weapon = InstallWeapon(2);

            var otherBastion = new Bastion(
                "Other bastion", 12, 3);

            var foreignBudget =
                otherBastion.GetOrCreatePhaseGridEnergyBudget(
                    1, 1, 1);

            AssertRejected(
                Prepare(foreignBudget, Pulse(weapon)),
                WeaponDirectGridAllocationFailureReason
                    .BudgetNotOwnedByBastion);

            Assert.That(
                foreignBudget.TotalSpentEnergyUnits,
                Is.Zero);
        }

        [Test]
        public void DetachedBudgetCannotAuthorizeWeaponAllocation()
        {
            var weapon = InstallWeapon(2);

            var detachedBudget = new PhaseGridEnergyBudget(
                _bastion.ResolvePowerDistribution(),
                1, 1, 1);

            AssertRejected(
                Prepare(detachedBudget, Pulse(weapon)),
                WeaponDirectGridAllocationFailureReason
                    .BudgetNotOwnedByBastion);

            Assert.That(
                detachedBudget.TotalSpentEnergyUnits,
                Is.Zero);
        }

        [Test]
        public void ExistingBudgetConversionCannotBeChanged()
        {
            InstallWeapon(2);

            var budget = CreateBudget();

            Assert.Throws<InvalidOperationException>(() =>
                _bastion.GetOrCreatePhaseGridEnergyBudget(
                    1, 1, 2));

            Assert.That(budget.InitialEnergyUnits,
                Is.EqualTo(270));

            Assert.That(CreateBudget(), Is.SameAs(budget));
        }
    }
}