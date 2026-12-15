using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Power
{
    [TestFixture]
    public sealed class BastionAccumulatorChargingTests
    {
        private Bastion _bastion;

        [SetUp]
        public void SetUp()
        {
            _bastion = new Bastion(
                name: "Accumulator charging test",
                width: 12,
                deckCount: 3);
        }

        [Test]
        public void SurplusGeneratorPowerChargesAccumulator()
        {
            InstallGenerator();

            var module = InstallAccumulator(2);
            var accumulator = GetAccumulator(module);

            long charged = _bastion.ResolveAccumulatorCharging(
                1, 1, 1);

            Assert.That(charged, Is.EqualTo(70));
            Assert.That(
                accumulator.StoredEnergyUnits,
                Is.EqualTo(70));
        }

        [Test]
        public void AccumulatorsShareAvailableGeneratorEnergy()
        {
            InstallGenerator();

            var first = GetAccumulator(
                InstallAccumulator(2));

            var second = GetAccumulator(
                InstallAccumulator(4));

            long charged = _bastion.ResolveAccumulatorCharging(
                1, 1, 1);

            Assert.That(charged, Is.EqualTo(60));
            Assert.That(first.StoredEnergyUnits, Is.EqualTo(30));
            Assert.That(second.StoredEnergyUnits, Is.EqualTo(30));
        }

        [Test]
        public void NoGeneratorMeansNoCharging()
        {
            var accumulator = GetAccumulator(
                InstallAccumulator(2));

            long charged = _bastion.ResolveAccumulatorCharging(
                1, 1, 1);

            Assert.That(charged, Is.Zero);
            Assert.That(accumulator.StoredEnergyUnits, Is.Zero);
        }

        [Test]
        public void OfflineAccumulatorDoesNotReceiveEnergy()
        {
            InstallGenerator();

            var module = InstallAccumulator(2);

            module.SetPowerMode(ModulePowerMode.Offline);

            long charged = _bastion.ResolveAccumulatorCharging(
                1, 1, 1);

            Assert.That(charged, Is.Zero);
            Assert.That(
                GetAccumulator(module).StoredEnergyUnits,
                Is.Zero);
        }

        [Test]
        public void DestroyedAccumulatorDoesNotReceiveEnergy()
        {
            InstallGenerator();

            var module = InstallAccumulator(2);

            module.ApplyDamage(module.CurrentDurability);

            long charged = _bastion.ResolveAccumulatorCharging(
                1, 1, 1);

            Assert.That(charged, Is.Zero);
            Assert.That(
                GetAccumulator(module).StoredEnergyUnits,
                Is.Zero);
        }

        [Test]
        public void OccupiedAccumulatorDoesNotReceiveEnergy()
        {
            InstallGenerator();

            var module = InstallAccumulator(2);

            module.SetControlState(
                ModuleControlState.Occupied);

            long charged = _bastion.ResolveAccumulatorCharging(
                1, 1, 1);

            Assert.That(charged, Is.Zero);
            Assert.That(
                GetAccumulator(module).StoredEnergyUnits,
                Is.Zero);
        }

        [Test]
        public void LoadSheddingPreventsAccumulatorCharging()
        {
            InstallGenerator();

            var module = InstallAccumulator(
                2,
                idlePower: 90);

            long charged = _bastion.ResolveAccumulatorCharging(
                1, 1, 1);

            Assert.That(
                module.EffectivePowerMode,
                Is.EqualTo(ModulePowerMode.Offline));

            Assert.That(charged, Is.Zero);
            Assert.That(
                GetAccumulator(module).StoredEnergyUnits,
                Is.Zero);
        }

        [Test]
        public void GeneratorShutdownPreservesStoredEnergy()
        {
            var generator = InstallGenerator();

            var accumulator = GetAccumulator(
                InstallAccumulator(2));

            _bastion.ResolveAccumulatorCharging(1, 1, 1);

            generator.SetPowerMode(ModulePowerMode.Offline);

            long charged = _bastion.ResolveAccumulatorCharging(
                1, 2, 1);

            Assert.That(charged, Is.Zero);
            Assert.That(
                accumulator.StoredEnergyUnits,
                Is.EqualTo(70));
        }

        [Test]
        public void RepeatedResolutionCannotCreateExtraEnergy()
        {
            InstallGenerator();

            var accumulator = GetAccumulator(
                InstallAccumulator(2));

            long first = _bastion.ResolveAccumulatorCharging(
                1, 1, 1);

            long second = _bastion.ResolveAccumulatorCharging(
                1, 1, 1);

            Assert.That(first, Is.EqualTo(70));
            Assert.That(second, Is.Zero);

            Assert.That(
                accumulator.StoredEnergyUnits,
                Is.EqualTo(70));
        }

        [Test]
        public void RetainedBudgetKeepsSpentEnergyAcrossRepeatedChargingAndNextPhase()
        {
            var generator = InstallGenerator();
            var module = InstallAccumulator(2);
            var accumulator = GetAccumulator(module);
            var budget = _bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1);
            var distribution = budget.PowerDistribution;
            Assert.That(budget.InitialEnergyUnits, Is.EqualTo(70));
            Assert.That(budget.TrySpendForDirectGrid(10), Is.True);
            Assert.That(_bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1), Is.SameAs(budget));
            Assert.That(budget.PowerDistribution, Is.SameAs(distribution));
            Assert.That(budget.RemainingEnergyUnits, Is.EqualTo(60));
            Assert.That(generator.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(module.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Standby));
            Assert.That(_bastion.ResolveAccumulatorCharging(1, 1, 1), Is.EqualTo(60));
            Assert.That(budget.IsClosed, Is.True);
            Assert.That(budget.RemainingEnergyUnits, Is.Zero);
            Assert.That(_bastion.ResolveAccumulatorCharging(1, 1, 1), Is.Zero);
            Assert.That(_bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1), Is.SameAs(budget));
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(60));

            var next = _bastion.GetOrCreatePhaseGridEnergyBudget(1, 2, 1);
            Assert.That(next, Is.Not.SameAs(budget));
            Assert.That(next.TurnNumber, Is.EqualTo(1));
            Assert.That(next.ActionPhase, Is.EqualTo(2));
            Assert.That(next.RemainingEnergyUnits, Is.EqualTo(70));
            Assert.That(budget.IsClosed, Is.True);
            Assert.That(budget.TotalSpentEnergyUnits, Is.EqualTo(70));
            Assert.That(_bastion.ResolveAccumulatorCharging(1, 2, 1), Is.EqualTo(70));
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(130));
        }

        [Test]
        public void CompletedPhaseWithoutBudgetAndExhaustedBudgetShareOneTimeline()
        {
            InstallGenerator();
            Assert.That(_bastion.ResolveAccumulatorCharging(1, 1, 1), Is.Zero);
            Assert.Throws<InvalidOperationException>(() => _bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1));

            var budget = _bastion.GetOrCreatePhaseGridEnergyBudget(1, 2, 1);
            Assert.That(budget.InitialEnergyUnits, Is.EqualTo(80));
            Assert.That(budget.TrySpendForDirectGrid(80), Is.True);
            Assert.Throws<InvalidOperationException>(() => _bastion.GetOrCreatePhaseGridEnergyBudget(2, 1, 1));
            Assert.That(budget.IsClosed, Is.False);
            Assert.That(_bastion.GetOrCreatePhaseGridEnergyBudget(1, 2, 1), Is.SameAs(budget));
            Assert.That(_bastion.ResolveAccumulatorCharging(1, 2, 1), Is.Zero);
            Assert.That(_bastion.ResolveAccumulatorCharging(1, 2, 1), Is.Zero);
            Assert.That(budget.IsClosed, Is.True);
            Assert.That(budget.TotalSpentEnergyUnits, Is.EqualTo(80));
            Assert.That(budget.ChargingSpentEnergyUnits, Is.Zero);
            Assert.That(budget.ShieldChargingSpentEnergyUnits, Is.Zero);
            Assert.That(budget.RemainingEnergyUnits, Is.Zero);

            var next = _bastion.GetOrCreatePhaseGridEnergyBudget(2, 1, 1);
            Assert.That(next, Is.Not.SameAs(budget));
            Assert.That(next.InitialEnergyUnits, Is.EqualTo(80));
            Assert.That(next.TotalSpentEnergyUnits, Is.Zero);
            Assert.That(budget.IsClosed, Is.True);
            Assert.That(budget.TotalSpentEnergyUnits, Is.EqualTo(80));
        }

        [Test]
        public void EmptyPhaseCannotBeResolvedAgainAfterGeneratorStarts()
        {
            var generator = InstallGenerator();

            generator.SetPowerMode(ModulePowerMode.Offline);

            var accumulator = GetAccumulator(
                InstallAccumulator(2));

            Assert.That(
                _bastion.ResolveAccumulatorCharging(1, 1, 1),
                Is.Zero);

            generator.SetPowerMode(ModulePowerMode.Active);

            Assert.That(
                _bastion.ResolveAccumulatorCharging(1, 1, 1),
                Is.Zero);

            Assert.That(accumulator.StoredEnergyUnits, Is.Zero);

            Assert.That(
                _bastion.ResolveAccumulatorCharging(1, 2, 1),
                Is.EqualTo(70));
        }

        [Test]
        public void ChargingContinuesAcrossPhasesAndTurns()
        {
            InstallGenerator();

            var accumulator = GetAccumulator(
                InstallAccumulator(2));

            _bastion.ResolveAccumulatorCharging(1, 1, 1);
            _bastion.ResolveAccumulatorCharging(1, 2, 1);
            _bastion.ResolveAccumulatorCharging(2, 1, 1);

            Assert.That(
                accumulator.StoredEnergyUnits,
                Is.EqualTo(210));
        }

        [Test]
        public void EarlierPhaseCannotBeResolvedAgain()
        {
            InstallGenerator();

            var accumulator = GetAccumulator(
                InstallAccumulator(2));

            _bastion.ResolveAccumulatorCharging(1, 2, 1);

            Assert.Throws<InvalidOperationException>(() =>
                _bastion.ResolveAccumulatorCharging(1, 1, 1));

            Assert.That(
                accumulator.StoredEnergyUnits,
                Is.EqualTo(70));
        }

        [Test]
        public void StoredEnergyDoesNotTransferBetweenAccumulators()
        {
            var first = GetAccumulator(
                InstallAccumulator(2));

            var second = GetAccumulator(
                InstallAccumulator(4));

            Assert.That(
                first.TryChargeForPhase(1, 1, 100),
                Is.True);

            long charged = _bastion.ResolveAccumulatorCharging(
                1, 2, 1);

            Assert.That(charged, Is.Zero);
            Assert.That(first.StoredEnergyUnits, Is.EqualTo(100));
            Assert.That(second.StoredEnergyUnits, Is.Zero);
        }

        [Test]
        public void DifferentBastionsResolveChargingIndependently()
        {
            InstallGenerator();

            var first = GetAccumulator(
                InstallAccumulator(2));

            _bastion.ResolveAccumulatorCharging(1, 1, 1);

            _bastion = new Bastion(
                name: "Second bastion",
                width: 12,
                deckCount: 3);

            InstallGenerator();

            var second = GetAccumulator(
                InstallAccumulator(2));

            long charged = _bastion.ResolveAccumulatorCharging(
                1, 1, 1);

            Assert.That(charged, Is.EqualTo(70));
            Assert.That(first.StoredEnergyUnits, Is.EqualTo(70));
            Assert.That(second.StoredEnergyUnits, Is.EqualTo(70));
        }

        [Test]
        public void InvalidArgumentsDoNotConsumePhase()
        {
            InstallGenerator();

            var accumulator = GetAccumulator(
                InstallAccumulator(2));

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                _bastion.ResolveAccumulatorCharging(0, 1, 1));

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                _bastion.ResolveAccumulatorCharging(1, 0, 1));

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                _bastion.ResolveAccumulatorCharging(1, 1, 0));

            Assert.That(accumulator.StoredEnergyUnits, Is.Zero);

            Assert.That(
                _bastion.ResolveAccumulatorCharging(1, 1, 1),
                Is.EqualTo(70));
        }

        [TestCase(81, 80L, ModulePowerMode.Offline)]
        [TestCase(10, 70L, ModulePowerMode.Standby)]
        public void FailedBudgetConversionPreservesPowerModesAndAllowsRetry(
            int idlePower, long expectedReserve, ModulePowerMode expectedMode)
        {
            var generator = InstallGenerator();
            var module = InstallAccumulator(1, idlePower);
            Assert.That(module.RequestedPowerMode, Is.EqualTo(ModulePowerMode.Standby));
            Assert.That(module.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Standby));

            Assert.Throws<OverflowException>(() =>
                _bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, long.MaxValue));
            Assert.That(generator.RequestedPowerMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(generator.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(module.RequestedPowerMode, Is.EqualTo(ModulePowerMode.Standby));
            Assert.That(module.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Standby));
            Assert.That(GetAccumulator(module).StoredEnergyUnits, Is.Zero);

            var budget = _bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1);
            Assert.That(budget.InitialEnergyUnits, Is.EqualTo(expectedReserve));
            Assert.That(module.RequestedPowerMode, Is.EqualTo(ModulePowerMode.Standby));
            Assert.That(module.EffectivePowerMode, Is.EqualTo(expectedMode));
            Assert.That(budget.TrySpendForDirectGrid(10), Is.True);

            Assert.Throws<InvalidOperationException>(() =>
                _bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, long.MaxValue));
            Assert.That(_bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1), Is.SameAs(budget));
            Assert.That(budget.RemainingEnergyUnits, Is.EqualTo(expectedReserve - 10));
            Assert.That(budget.DirectGridSpentEnergyUnits, Is.EqualTo(10));
            Assert.That(module.EffectivePowerMode, Is.EqualTo(expectedMode));
        }

        private ModuleInstance InstallGenerator()
        {
            var definition = CreateDefinition(
                "generator",
                20,
                new PowerGenerationFeatureDefinition(
                    maximumPowerOutput: 100,
                    fuelConsumptionPerTurn: 0));

            var module = Install(definition, 0);

            module.SetPowerMode(ModulePowerMode.Active);

            return module;
        }

        private ModuleInstance InstallAccumulator(
            int x,
            int idlePower = 10)
        {
            var definition = CreateDefinition(
                "accumulator",
                idlePower,
                new EnergyAccumulatorFeatureDefinition(
                    accumulatorKey: "main",
                    capacityEnergyUnits: 500,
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