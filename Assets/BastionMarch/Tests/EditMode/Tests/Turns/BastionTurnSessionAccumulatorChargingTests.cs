using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Turns
{
    [TestFixture]
    public sealed class BastionTurnSessionAccumulatorChargingTests
    {
        private Bastion _bastion;

        [SetUp]
        public void SetUp()
        {
            _bastion = new Bastion(
                name: "Session accumulator charging test",
                width: 12,
                deckCount: 3);
        }

        [Test]
        public void PlanningDoesNotChargeAccumulators()
        {
            InstallGenerator();

            var accumulator = GetAccumulator(
                InstallAccumulator(2));

            var session = CreateSession();

            Assert.That(accumulator.StoredEnergyUnits, Is.Zero);

            Assert.Throws<InvalidOperationException>(() =>
                session.ResolveCurrentPhase());

            Assert.That(
                session.ConfirmPlanning().IsSuccess,
                Is.True);

            Assert.That(accumulator.StoredEnergyUnits, Is.Zero);
            Assert.That(session.LastChargedEnergyUnits, Is.Zero);
        }

        [Test]
        public void EachResolvedPhaseChargesAccumulators()
        {
            InstallGenerator();

            var accumulator = GetAccumulator(
                InstallAccumulator(2));

            var session = CreateSession();

            Assert.That(
                session.ConfirmPlanning().IsSuccess,
                Is.True);

            var first = session.ResolveCurrentPhase();

            Assert.That(first.ActionPhase, Is.EqualTo(1));
            Assert.That(accumulator.StoredEnergyUnits,
                Is.EqualTo(70));
            Assert.That(session.LastChargedEnergyUnits,
                Is.EqualTo(70));

            var second = session.ResolveCurrentPhase();

            Assert.That(second.ActionPhase, Is.EqualTo(2));
            Assert.That(accumulator.StoredEnergyUnits,
                Is.EqualTo(140));
            Assert.That(session.LastChargedEnergyUnits,
                Is.EqualTo(70));

            Assert.That(session.Cycle.Stage,
                Is.EqualTo(TurnStage.TurnEnd));
        }

        [Test]
        public void StoredEnergySurvivesTransitionToNextTurn()
        {
            InstallGenerator();

            var accumulator = GetAccumulator(
                InstallAccumulator(2));

            var session = CreateSession();

            Assert.That(
                session.ConfirmPlanning().IsSuccess,
                Is.True);

            session.ResolveCurrentPhase();
            session.ResolveCurrentPhase();

            Assert.That(
                session.BeginNextTurn().IsSuccess,
                Is.True);

            Assert.That(accumulator.StoredEnergyUnits,
                Is.EqualTo(140));
            Assert.That(session.LastChargedEnergyUnits,
                Is.Zero);

            Assert.That(
                session.ConfirmPlanning().IsSuccess,
                Is.True);

            session.ResolveCurrentPhase();

            Assert.That(accumulator.StoredEnergyUnits,
                Is.EqualTo(210));
            Assert.That(session.LastChargedEnergyUnits,
                Is.EqualTo(70));
        }

        [Test]
        public void GeneratorShutdownStopsAutomaticCharging()
        {
            var generator = InstallGenerator();

            var accumulator = GetAccumulator(
                InstallAccumulator(2));

            var session = CreateSession();

            Assert.That(
                session.ConfirmPlanning().IsSuccess,
                Is.True);

            session.ResolveCurrentPhase();

            generator.SetPowerMode(ModulePowerMode.Offline);

            session.ResolveCurrentPhase();

            Assert.That(session.LastChargedEnergyUnits,
                Is.Zero);
            Assert.That(accumulator.StoredEnergyUnits,
                Is.EqualTo(70));
        }

        [Test]
        public void SinglePhaseTurnChargesExactlyOnce()
        {
            InstallGenerator();

            var accumulator = GetAccumulator(
                InstallAccumulator(2));

            var session = CreateSession(actionPhaseCount: 1);

            Assert.That(
                session.ConfirmPlanning().IsSuccess,
                Is.True);

            session.ResolveCurrentPhase();

            Assert.That(accumulator.StoredEnergyUnits,
                Is.EqualTo(70));
            Assert.That(session.Cycle.Stage,
                Is.EqualTo(TurnStage.TurnEnd));

            Assert.Throws<InvalidOperationException>(() =>
                session.ResolveCurrentPhase());

            Assert.That(accumulator.StoredEnergyUnits,
                Is.EqualTo(70));
        }

        [Test]
        public void BastionWithoutAccumulatorsReportsZeroCharge()
        {
            InstallGenerator();

            var session = CreateSession();

            Assert.That(
                session.ConfirmPlanning().IsSuccess,
                Is.True);

            session.ResolveCurrentPhase();

            Assert.That(session.LastChargedEnergyUnits,
                Is.Zero);
            Assert.That(session.Cycle.CurrentActionPhase,
                Is.EqualTo(2));
        }

        [Test]
        public void OwnedChargingCannotBeResolvedOutsideSession()
        {
            InstallGenerator();

            var accumulator = GetAccumulator(
                InstallAccumulator(2));

            var session = CreateSession();

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.Throws<InvalidOperationException>(() =>
                _bastion.ResolveAccumulatorCharging(1, 1, 1));
            Assert.Throws<InvalidOperationException>(() =>
                _bastion.ResolveAccumulatorCharging(1, 2, 1));
            Assert.That(accumulator.StoredEnergyUnits, Is.Zero);
            Assert.That(session.Cycle.CurrentActionPhase, Is.EqualTo(1));

            session.ResolveCurrentPhase();

            Assert.That(session.LastChargedEnergyUnits, Is.EqualTo(70));
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(70));
        }

        [Test]
        public void GeneratorsAndAccumulatorsUseAbsoluteUnits()
        {
            InstallGenerator(
                x: 0,
                maximumPowerOutput: 100);

            InstallGenerator(
                x: 1,
                maximumPowerOutput: 60);

            var first = GetAccumulator(
                InstallAccumulator(2, capacity: 100));

            var second = GetAccumulator(
                InstallAccumulator(4, capacity: 500));

            var session = CreateSession();

            Assert.That(
                session.ConfirmPlanning().IsSuccess,
                Is.True);

            session.ResolveCurrentPhase();

            // Generation: 100 + 60 = 160.
            // Continuous demand: 20 + 20 + 10 + 10 = 60.
            // Surplus: 100.
            // Each accumulator receives 50 energy units.

            Assert.That(session.LastChargedEnergyUnits,
                Is.EqualTo(100));

            Assert.That(first.StoredEnergyUnits,
                Is.EqualTo(50));

            Assert.That(second.StoredEnergyUnits,
                Is.EqualTo(50));

            Assert.That(first.FreeEnergyUnits,
                Is.EqualTo(50));

            Assert.That(second.FreeEnergyUnits,
                Is.EqualTo(450));
        }

        [Test]
        public void DirectGridAndChargingConsumeSamePhaseBudget()
        {
            InstallGenerator(
                maximumPowerOutput: 300);

            var weapon = InstallDirectGridWeapon(2);

            var accumulator = GetAccumulator(
                InstallAccumulator(4));

            var session = CreateSession();

            Assert.That(
                session.ConfirmPlanning().IsSuccess,
                Is.True);

            var budget =
                session.GetCurrentPhaseGridEnergyBudget();

            var request = new WeaponDirectGridPulseRequest(
                Guid.NewGuid(),
                weapon.Id,
                "main");

            var allocation =
                WeaponDirectGridPulseAllocation.Prepare(
                    _bastion,
                    budget,
                    new[] { request });

            Assert.That(allocation.IsApproved, Is.True);

            Assert.That(
                allocation.TryCommit(out var reason),
                Is.True);

            Assert.That(
                reason,
                Is.EqualTo(
                    WeaponDirectGridAllocationFailureReason.None));

            // Generation: 300.
            // Continuous demand: 20 + 10 + 10 = 40.
            // DirectGrid: 100.
            // Remaining energy for charging: 160.

            Assert.That(budget.InitialEnergyUnits,
                Is.EqualTo(260));

            Assert.That(budget.RemainingEnergyUnits,
                Is.EqualTo(160));

            session.ResolveCurrentPhase();

            Assert.That(session.LastChargedEnergyUnits,
                Is.EqualTo(160));

            Assert.That(accumulator.StoredEnergyUnits,
                Is.EqualTo(160));

            Assert.That(budget.DirectGridSpentEnergyUnits,
                Is.EqualTo(100));

            Assert.That(budget.ChargingSpentEnergyUnits,
                Is.EqualTo(160));

            Assert.That(budget.TotalSpentEnergyUnits,
                Is.EqualTo(260));

            Assert.That(budget.RemainingEnergyUnits, Is.Zero);
            Assert.That(budget.IsClosed, Is.True);
        }

        [Test]
        public void BudgetClosesEvenWithoutAccumulators()
        {
            InstallGenerator();

            var session = CreateSession();

            Assert.That(
                session.ConfirmPlanning().IsSuccess,
                Is.True);

            var budget =
                session.GetCurrentPhaseGridEnergyBudget();

            session.ResolveCurrentPhase();

            Assert.That(budget.IsClosed, Is.True);
            Assert.That(budget.ChargingSpentEnergyUnits, Is.Zero);

            Assert.That(
                budget.TrySpendForDirectGrid(1),
                Is.False);
        }

        [Test]
        public void CompletedPhaseWithoutPreopenedBudgetIsClosedAndCannotBeRegenerated()
        {
            InstallGenerator();

            var session = CreateSession();

            Assert.That(
                session.ConfirmPlanning().IsSuccess,
                Is.True);

            session.ResolveCurrentPhase();

            var budget = _bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1);
            Assert.That(budget.IsClosed, Is.True);
            Assert.That(budget.InitialEnergyUnits, Is.EqualTo(80));
            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
            Assert.That(_bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1), Is.SameAs(budget));
            Assert.That(budget.TrySpendForDirectGrid(1), Is.False);
            Assert.Throws<InvalidOperationException>(() =>
                _bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 2));
        }

        [Test]
        public void StandalonePowerDistributionWithoutAccumulatorsIsAppliedEveryPhase()
        {
            var generator = InstallGenerator();
            var weapon = InstallDirectGridWeapon(2);
            var session = CreateSession();
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

            Assert.That(session.ResolveCurrentPhase().ActionPhase, Is.EqualTo(1));
            var first = _bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1);
            Assert.That(first.IsClosed, Is.True);
            Assert.That(first.InitialEnergyUnits, Is.EqualTo(70));
            Assert.That(weapon.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));

            generator.SetPowerMode(ModulePowerMode.Offline);
            Assert.That(weapon.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));

            Assert.That(session.ResolveCurrentPhase().ActionPhase, Is.EqualTo(2));
            var second = _bastion.GetOrCreatePhaseGridEnergyBudget(1, 2, 1);
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(second.IsClosed, Is.True);
            Assert.That(second.InitialEnergyUnits, Is.Zero);
            Assert.That(weapon.RequestedPowerMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(weapon.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Offline));
            Assert.That(session.LastChargedEnergyUnits, Is.Zero);
            Assert.That(session.Cycle.Stage, Is.EqualTo(TurnStage.TurnEnd));
        }

        [Test]
        public void StandaloneRejectsFutureAccumulatorBeforeLocalPhaseCommit()
        {
            var accumulator = GetAccumulator(InstallAccumulator(2));
            Assert.That(accumulator.TryChargeForPhase(1, 2, 10), Is.True);
            var session = CreateSession();
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

            var error = Assert.Throws<InvalidOperationException>(() => session.ResolveCurrentPhase());
            Assert.That(error.Message, Does.Contain("Cannot charge in an earlier Action Phase"));
            Assert.That(session.Cycle.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(session.LastPhaseResult, Is.Null);
            Assert.That(session.ExecutionRegistry.Count, Is.Zero);
            Assert.That(session.LastChargedEnergyUnits, Is.Zero);
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(10));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void IncompatibleBudgetDoesNotAdvanceStandalonePhase(bool closed)
        {
            InstallGenerator();
            var budget = _bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, closed ? 1 : 2);
            if (closed)
                budget.Close();
            var energy = budget.RemainingEnergyUnits;

            var session = CreateSession();
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.Throws<InvalidOperationException>(() => session.ResolveCurrentPhase());

            Assert.That(session.Cycle.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(session.LastPhaseResult, Is.Null);
            Assert.That(session.ExecutionRegistry.Count, Is.Zero);
            Assert.That(budget.IsClosed, Is.EqualTo(closed));
            Assert.That(budget.RemainingEnergyUnits, Is.EqualTo(energy));
        }

        [Test]
        public void PreopenedBudgetRetainsLiveAuthorityAndFrozenGrantAfterSessionClaim()
        {
            var generator = InstallGenerator();
            var accumulator = GetAccumulator(InstallAccumulator(2));
            var budget = _bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1);
            var distribution = budget.PowerDistribution;
            Assert.That(budget.InitialEnergyUnits, Is.EqualTo(70));
            Assert.That(budget.TrySpendForDirectGrid(15), Is.True);

            var session = CreateSession();
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.GetCurrentPhaseGridEnergyBudget(), Is.SameAs(budget));
            Assert.That(_bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1), Is.SameAs(budget));
            Assert.Throws<InvalidOperationException>(() => budget.Close());
            Assert.Throws<InvalidOperationException>(() => _bastion.ResolveAccumulatorCharging(1, 1, 1));
            Assert.That(budget.IsClosed, Is.False);
            Assert.That(budget.RemainingEnergyUnits, Is.EqualTo(55));

            generator.SetPowerMode(ModulePowerMode.Offline);
            Assert.That(_bastion.ResolvePowerDistribution(), Is.SameAs(distribution));
            Assert.That(generator.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Offline));
            Assert.That(budget.RemainingEnergyUnits, Is.EqualTo(55));
            session.ResolveCurrentPhase();
            Assert.That(budget.IsClosed, Is.True);
            Assert.That(session.LastChargedEnergyUnits, Is.EqualTo(55));
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(55));
            Assert.That(budget.DirectGridSpentEnergyUnits, Is.EqualTo(15));
            Assert.That(budget.ChargingSpentEnergyUnits, Is.EqualTo(55));
            Assert.That(budget.RemainingEnergyUnits, Is.Zero);
            Assert.That(_bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1), Is.SameAs(budget));
            Assert.Throws<InvalidOperationException>(() => _bastion.GetOrCreatePhaseGridEnergyBudget(1, 2, 1));

            var next = session.GetCurrentPhaseGridEnergyBudget();
            Assert.That(next, Is.Not.SameAs(budget));
            Assert.That(next.InitialEnergyUnits, Is.Zero);
            Assert.That(budget.TotalSpentEnergyUnits, Is.EqualTo(70));
        }

        [Test]
        public void NextPhaseReceivesNewIndependentBudget()
        {
            InstallGenerator();

            var session = CreateSession();

            Assert.That(
                session.ConfirmPlanning().IsSuccess,
                Is.True);

            var first =
                session.GetCurrentPhaseGridEnergyBudget();

            Assert.That(
                first.TrySpendForDirectGrid(30),
                Is.True);

            session.ResolveCurrentPhase();

            var second =
                session.GetCurrentPhaseGridEnergyBudget();

            Assert.That(first.IsClosed, Is.True);
            Assert.That(second, Is.Not.SameAs(first));

            Assert.That(second.TurnNumber, Is.EqualTo(1));
            Assert.That(second.ActionPhase, Is.EqualTo(2));

            Assert.That(second.InitialEnergyUnits,
                Is.EqualTo(80));

            Assert.That(second.TotalSpentEnergyUnits,
                Is.Zero);

            Assert.Throws<InvalidOperationException>(() =>
                _bastion.GetOrCreatePhaseGridEnergyBudget(
                    1, 1, 1));
        }

        [Test]
        public void PlanningCannotOpenGridEnergyBudget()
        {
            InstallGenerator();

            var session = CreateSession();

            Assert.Throws<InvalidOperationException>(() =>
                session.GetCurrentPhaseGridEnergyBudget());

            Assert.That(session.Cycle.Stage,
                Is.EqualTo(TurnStage.Planning));
        }

        [Test]
        public void GenerationSnapshotRemainsFixedUntilNextPhase()
        {
            var generator = InstallGenerator();

            var accumulator = GetAccumulator(
                InstallAccumulator(2));

            var session = CreateSession();

            Assert.That(
                session.ConfirmPlanning().IsSuccess,
                Is.True);

            var first =
                session.GetCurrentPhaseGridEnergyBudget();

            generator.SetPowerMode(ModulePowerMode.Offline);

            var repeated =
                session.GetCurrentPhaseGridEnergyBudget();

            Assert.That(repeated, Is.SameAs(first));

            Assert.That(first.InitialEnergyUnits,
                Is.EqualTo(70));

            session.ResolveCurrentPhase();

            Assert.That(accumulator.StoredEnergyUnits,
                Is.EqualTo(70));

            var second =
                session.GetCurrentPhaseGridEnergyBudget();

            Assert.That(second.InitialEnergyUnits, Is.Zero);

            session.ResolveCurrentPhase();

            Assert.That(session.LastChargedEnergyUnits,
                Is.Zero);

            Assert.That(accumulator.StoredEnergyUnits,
                Is.EqualTo(70));
        }

        private ModuleInstance InstallDirectGridWeapon(int x)
        {
            var weapon = new WeaponMountFeatureDefinition(
                mountKey: "main",
                weaponTypeId: "weapon.grid-budget-test",
                deliveryMode: WeaponDeliveryMode.InstantBeam,
                requiredGunners: 0,
                preparationPhases: 0,
                aimingPhases: 0,
                reloadPhases: 0,
                cooldownPhases: 0,
                energyPerShot: 100,
                energySupplyMode:
                    WeaponEnergySupplyMode.DirectGrid);

            var definition = CreateDefinition(
                "direct-grid-weapon",
                10,
                weapon);

            var module = Install(definition, x);

            module.SetPowerMode(ModulePowerMode.Active);

            Assert.That(
                module.TryGetWeaponMount("main", out var mount),
                Is.True);

            Assert.That(mount.TryBeginPreparation(), Is.True);
            Assert.That(mount.IsReadyToFire, Is.True);

            return module;
        }

        private BastionTurnSession CreateSession(
            int actionPhaseCount = 2)
        {
            return new BastionTurnSession(
                _bastion,
                InitialBrigadeWorkProfiles.CreateCatalog(),
                actionPhaseCount);
        }

        private ModuleInstance InstallGenerator(
            int x = 0,
            int maximumPowerOutput = 100)
        {
            var definition = CreateDefinition(
                "generator",
                20,
                new PowerGenerationFeatureDefinition(
                    maximumPowerOutput,
                    fuelConsumptionPerTurn: 0));

            var module = Install(definition, x);

            module.SetPowerMode(ModulePowerMode.Active);

            return module;
        }

        private ModuleInstance InstallAccumulator(
            int x,
            long capacity = 500)
        {
            var definition = CreateDefinition(
                "accumulator",
                10,
                new EnergyAccumulatorFeatureDefinition(
                    accumulatorKey: "main",
                    capacityEnergyUnits: capacity,
                    maxChargeUnitsPerPhase: 200,
                    maxDischargeUnitsPerAction: 500));

            return Install(definition, x);
        }

        private ModuleInstance Install(
            ModuleDefinition definition,
            int x)
        {
            var result = _bastion.TryInstallModule(
                definition,
                new GridPosition(x, 0));

            Assert.That(result.IsSuccess, Is.True);

            return result.Module;
        }

        private static EnergyAccumulatorState GetAccumulator(
            ModuleInstance module)
        {
            Assert.That(
                module.TryGetEnergyAccumulator(
                    "main",
                    out var accumulator),
                Is.True);

            return accumulator;
        }

        private static ModuleDefinition CreateDefinition(
            string id,
            int powerConsumption,
            params IModuleFeatureDefinition[] features)
        {
            var source = InitialModuleDefinitions
                .CreateCatalog()
                .GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            return new ModuleDefinition(
                id: id,
                nameLocalizationKey: id,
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
        }
    }
}