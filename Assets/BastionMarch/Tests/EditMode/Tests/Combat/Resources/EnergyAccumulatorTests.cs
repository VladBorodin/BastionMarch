using System;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat.Resources
{
    [TestFixture]
    public sealed class EnergyAccumulatorTests
    {
        [Test]
        public void DefinitionRejectsInvalidKeyAndNonpositiveLimits()
        {
            Assert.Throws<ArgumentException>(() => MakeDefinition(" "));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                MakeDefinition(capacity: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                MakeDefinition(charge: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                MakeDefinition(discharge: -1));
        }

        [Test]
        public void NewAccumulatorStartsEmpty()
        {
            var state = NewState();
            Assert.That(state.AccumulatorKey, Is.EqualTo("main"));
            Assert.That(state.StoredEnergyUnits, Is.Zero);
            Assert.That(state.FreeEnergyUnits, Is.EqualTo(100));
        }

        [Test]
        public void ValidInitialChargeIsAllowedButInvalidIsRejected()
        {
            var definition = MakeDefinition();
            var state = new EnergyAccumulatorState(definition, 70);
            Assert.That(state.StoredEnergyUnits, Is.EqualTo(70));
            Assert.That(state.FreeEnergyUnits, Is.EqualTo(30));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new EnergyAccumulatorState(definition, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new EnergyAccumulatorState(definition, 101));
            Assert.Throws<ArgumentNullException>(() =>
                new EnergyAccumulatorState(null));
        }

        [Test]
        public void ChargingCannotExceedCapacity()
        {
            var state = NewState();
            Assert.That(state.TryChargeForPhase(1, 1, 40), Is.True);
            Assert.That(state.TryChargeForPhase(1, 2, 40), Is.True);
            Assert.That(state.TryChargeForPhase(1, 3, 21), Is.False);
            Assert.That(state.TryChargeForPhase(1, 3, 20), Is.True);
            Assert.That(state.StoredEnergyUnits, Is.EqualTo(100));
            Assert.That(state.FreeEnergyUnits, Is.Zero);
        }

        [Test]
        public void MultipleChargesInOnePhaseShareRateLimit()
        {
            var state = NewState();
            Assert.That(state.TryChargeForPhase(1, 1, 25), Is.True);
            Assert.That(state.TryChargeForPhase(1, 1, 16), Is.False);
            Assert.That(state.TryChargeForPhase(1, 1, 15), Is.True);
            Assert.That(state.TryChargeForPhase(1, 1, 1), Is.False);
            Assert.That(state.StoredEnergyUnits, Is.EqualTo(40));
            Assert.That(state.TryChargeForPhase(1, 2, 40), Is.True);
            Assert.That(state.StoredEnergyUnits, Is.EqualTo(80));
        }

        [Test]
        public void RejectedChargeDoesNotConsumePhaseAllowance()
        {
            var state = NewState();
            Assert.That(state.TryChargeForPhase(1, 1, 41), Is.False);
            Assert.That(state.StoredEnergyUnits, Is.Zero);
            Assert.That(state.TryChargeForPhase(1, 1, 40), Is.True);
            Assert.That(state.StoredEnergyUnits, Is.EqualTo(40));
        }

        [Test]
        public void OneActionCannotExceedPulseDischargeLimit()
        {
            var state = new EnergyAccumulatorState(MakeDefinition(), 100);
            Assert.That(state.TryDischarge(31), Is.False);
            Assert.That(state.StoredEnergyUnits, Is.EqualTo(100));
            Assert.That(state.TryDischarge(30), Is.True);
            Assert.That(state.StoredEnergyUnits, Is.EqualTo(70));
        }

        [Test]
        public void DischargeCannotConsumeMoreThanStored()
        {
            var state = new EnergyAccumulatorState(MakeDefinition(), 12);
            Assert.That(state.TryDischarge(13), Is.False);
            Assert.That(state.StoredEnergyUnits, Is.EqualTo(12));
            Assert.That(state.TryDischarge(12), Is.True);
            Assert.That(state.StoredEnergyUnits, Is.Zero);
        }

        [Test]
        public void RepeatedDischargeCannotDoubleSpendEnergy()
        {
            var state = new EnergyAccumulatorState(MakeDefinition(), 50);
            Assert.That(state.TryDischarge(30), Is.True);
            Assert.That(state.TryDischarge(30), Is.False);
            Assert.That(state.TryDischarge(20), Is.True);
            Assert.That(state.TryDischarge(1), Is.False);
            Assert.That(state.StoredEnergyUnits, Is.Zero);
        }

        [Test]
        public void StoredEnergySurvivesChangeOfTurn()
        {
            var state = NewState();
            Assert.That(state.TryChargeForPhase(1, 1, 40), Is.True);
            Assert.That(state.TryChargeForPhase(1, 2, 20), Is.True);
            Assert.That(state.TryDischarge(10), Is.True);
            Assert.That(state.StoredEnergyUnits, Is.EqualTo(50));
            Assert.That(state.TryChargeForPhase(2, 1, 40), Is.True);
            Assert.That(state.StoredEnergyUnits, Is.EqualTo(90));
        }

        [Test]
        public void InvalidAmountsAndTemporalArgumentsAreRejected()
        {
            var state = NewState();
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                state.TryChargeForPhase(0, 1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                state.TryChargeForPhase(1, 0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                state.TryChargeForPhase(1, 1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                state.TryChargeForPhase(1, 1, -3));
            Assert.Throws<ArgumentOutOfRangeException>(() => state.TryDischarge(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => state.TryDischarge(-1));
            Assert.That(state.StoredEnergyUnits, Is.Zero);
        }

        [Test]
        public void OldChargePhaseCannotBeReplayed()
        {
            var state = NewState();
            Assert.That(state.TryChargeForPhase(1, 2, 10), Is.True);
            Assert.Throws<InvalidOperationException>(() =>
                state.TryChargeForPhase(1, 1, 10));
            Assert.That(state.TryChargeForPhase(2, 1, 10), Is.True);
            Assert.Throws<InvalidOperationException>(() =>
                state.TryChargeForPhase(1, 2, 10));
            Assert.That(state.StoredEnergyUnits, Is.EqualTo(20));
        }

        [Test]
        public void DischargingCannotResetSamePhaseChargeBudget()
        {
            var state = NewState();
            Assert.That(state.TryChargeForPhase(1, 1, 40), Is.True);
            Assert.That(state.TryDischarge(30), Is.True);
            Assert.That(state.TryChargeForPhase(1, 1, 1), Is.False);
            Assert.That(state.StoredEnergyUnits, Is.EqualTo(10));
        }

        [Test]
        public void DifferentModuleInstancesDoNotShareStoredEnergy()
        {
            ModuleDefinition definition = WithAccumulators(MakeDefinition());
            var first = new ModuleInstance(definition, new GridPosition(0, 0));
            var second = new ModuleInstance(definition, new GridPosition(1, 0));

            Assert.That(first.TryGetEnergyAccumulator("main", out var a), Is.True);
            Assert.That(second.TryGetEnergyAccumulator("main", out var b), Is.True);
            Assert.That(a, Is.Not.SameAs(b));
            Assert.That(a.TryChargeForPhase(1, 1, 40), Is.True);
            Assert.That(a.StoredEnergyUnits, Is.EqualTo(40));
            Assert.That(b.StoredEnergyUnits, Is.Zero);
        }

        [Test]
        public void TwoAccumulatorsInOneModuleAreIndependent()
        {
            ModuleDefinition definition = WithAccumulators(
                MakeDefinition("battery", capacity: 100, charge: 20, discharge: 10),
                MakeDefinition("capacitor", capacity: 60, charge: 40, discharge: 50));
            var module = new ModuleInstance(definition, new GridPosition(0, 0));

            Assert.That(module.EnergyAccumulators.Count, Is.EqualTo(2));
            Assert.That(module.TryGetEnergyAccumulator("battery", out var battery), Is.True);
            Assert.That(module.TryGetEnergyAccumulator("capacitor", out var capacitor), Is.True);
            Assert.That(battery.TryChargeForPhase(1, 1, 20), Is.True);
            Assert.That(capacitor.TryChargeForPhase(1, 1, 40), Is.True);
            Assert.That(capacitor.TryDischarge(35), Is.True);
            Assert.That(battery.StoredEnergyUnits, Is.EqualTo(20));
            Assert.That(capacitor.StoredEnergyUnits, Is.EqualTo(5));
        }

        [Test]
        public void DuplicateAccumulatorKeysAreRejected()
        {
            ModuleDefinition definition = WithAccumulators(
                MakeDefinition("same"), MakeDefinition("same"));
            Assert.Throws<ArgumentException>(() =>
                new ModuleInstance(definition, new GridPosition(0, 0)));
        }

        [Test]
        public void OrdinaryModuleHasNoAccumulators()
        {
            ModuleDefinition definition = InitialModuleDefinitions.CreateCatalog()
                .GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var module = new ModuleInstance(definition, new GridPosition(0, 0));
            Assert.That(module.EnergyAccumulators.Count, Is.Zero);
            Assert.That(module.TryGetEnergyAccumulator("main", out _), Is.False);
            Assert.That(module.TryGetEnergyAccumulator(" ", out _), Is.False);
        }

        [Test]
        public void LargeRequestsDoNotOverflowOrChangeStoredEnergy()
        {
            var definition = MakeDefinition(
                capacity: long.MaxValue - 1,
                charge: long.MaxValue - 2,
                discharge: long.MaxValue - 3);
            var state = new EnergyAccumulatorState(definition, long.MaxValue - 5);
            Assert.That(state.TryChargeForPhase(1, 1, long.MaxValue - 2), Is.False);
            Assert.That(state.StoredEnergyUnits, Is.EqualTo(long.MaxValue - 5));
            Assert.That(state.TryChargeForPhase(1, 1, 4), Is.True);
            Assert.That(state.FreeEnergyUnits, Is.Zero);
        }

        private static EnergyAccumulatorFeatureDefinition MakeDefinition(
            string key = "main",
            long capacity = 100,
            long charge = 40,
            long discharge = 30)
        {
            return new EnergyAccumulatorFeatureDefinition(
                key, capacity, charge, discharge);
        }

        private static EnergyAccumulatorState NewState()
        {
            return new EnergyAccumulatorState(MakeDefinition());
        }

        private static ModuleDefinition WithAccumulators(
            params EnergyAccumulatorFeatureDefinition[] accumulators)
        {
            ModuleDefinition source = InitialModuleDefinitions.CreateCatalog()
                .GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            return new ModuleDefinition(
                id: "module.energy-accumulator-test",
                nameLocalizationKey: "module.energy-accumulator-test",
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
                features: accumulators);
        }
    }
}
