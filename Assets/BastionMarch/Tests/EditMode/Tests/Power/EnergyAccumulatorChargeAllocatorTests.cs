using System;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Power
{
    [TestFixture]
    public sealed class EnergyAccumulatorChargeAllocatorTests
    {
        [Test]
        public void RemainingPowerIsSharedBetweenAccumulators()
        {
            var first = NewAccumulator();
            var second = NewAccumulator();

            var result = EnergyAccumulatorChargeAllocator.Calculate(
                Power(100, 60),
                new[] { first, second },
                1, 1, 2);

            Assert.That(result, Is.EqualTo(new long[] { 40, 40 }));

            Assert.That(first.StoredEnergyUnits, Is.Zero);
            Assert.That(second.StoredEnergyUnits, Is.Zero);
        }

        [Test]
        public void UnusedShareIsRedistributed()
        {
            var first = NewAccumulator(stored: 90);
            var second = NewAccumulator();
            var third = NewAccumulator();

            var result = EnergyAccumulatorChargeAllocator.Calculate(
                Power(100, 0),
                new[] { first, second, third },
                1, 1, 1);

            Assert.That(result, Is.EqualTo(new long[] { 10, 45, 45 }));
        }

        [Test]
        public void PreviousChargeReducesRemainingPhaseLimit()
        {
            var accumulator = NewAccumulator(charge: 40);

            Assert.That(
                accumulator.TryChargeForPhase(1, 1, 30),
                Is.True);

            var samePhase =
                EnergyAccumulatorChargeAllocator.Calculate(
                    Power(100, 0),
                    new[] { accumulator },
                    1, 1, 1);

            var nextPhase =
                EnergyAccumulatorChargeAllocator.Calculate(
                    Power(100, 0),
                    new[] { accumulator },
                    1, 2, 1);

            Assert.That(samePhase[0], Is.EqualTo(10));
            Assert.That(nextPhase[0], Is.EqualTo(40));

            Assert.That(
                accumulator.StoredEnergyUnits,
                Is.EqualTo(30));
        }

        [TestCase(100, 100)]
        [TestCase(50, 60)]
        public void NoPositiveReserveProducesNoCharge(
            long generation,
            long demand)
        {
            var accumulator = NewAccumulator();

            var result = EnergyAccumulatorChargeAllocator.Calculate(
                Power(generation, demand),
                new[] { accumulator },
                1, 1, 1);

            Assert.That(result[0], Is.Zero);
            Assert.That(accumulator.StoredEnergyUnits, Is.Zero);
        }

        [Test]
        public void IndivisibleRemainderUsesStableInputOrder()
        {
            var result = EnergyAccumulatorChargeAllocator.Calculate(
                Power(10, 0),
                new[]
                {
                    NewAccumulator(),
                    NewAccumulator(),
                    NewAccumulator()
                },
                1, 1, 1);

            Assert.That(result, Is.EqualTo(new long[] { 4, 3, 3 }));
        }

        [Test]
        public void DuplicateAccumulatorIsRejected()
        {
            var accumulator = NewAccumulator();

            Assert.Throws<ArgumentException>(() =>
                EnergyAccumulatorChargeAllocator.Calculate(
                    Power(100, 0),
                    new[] { accumulator, accumulator },
                    1, 1, 1));

            Assert.That(accumulator.StoredEnergyUnits, Is.Zero);
        }

        [Test]
        public void ConversionOverflowIsRejected()
        {
            var accumulator = NewAccumulator();

            Assert.Throws<OverflowException>(() =>
                EnergyAccumulatorChargeAllocator.Calculate(
                    Power(long.MaxValue, 0),
                    new[] { accumulator },
                    1, 1, 2));

            Assert.That(accumulator.StoredEnergyUnits, Is.Zero);
        }

        [Test]
        public void EarlierPhaseCannotBeReplayed()
        {
            var accumulator = NewAccumulator();

            Assert.That(
                accumulator.TryChargeForPhase(1, 2, 10),
                Is.True);

            Assert.Throws<InvalidOperationException>(() =>
                EnergyAccumulatorChargeAllocator.Calculate(
                    Power(100, 0),
                    new[] { accumulator },
                    1, 1, 1));

            Assert.That(
                accumulator.StoredEnergyUnits,
                Is.EqualTo(10));
        }

        [Test]
        public void InvalidConversionFactorIsRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                EnergyAccumulatorChargeAllocator.Calculate(
                    Power(100, 0),
                    new[] { NewAccumulator() },
                    1, 1, 0));
        }

        private static EnergyAccumulatorState NewAccumulator(
            long capacity = 100,
            long charge = 100,
            long stored = 0)
        {
            var definition =
                new EnergyAccumulatorFeatureDefinition(
                    "capacitor",
                    capacity,
                    charge,
                    100);

            return new EnergyAccumulatorState(
                definition,
                stored);
        }

        private static BastionPowerDistributionResult Power(
            long generation,
            long demand)
        {
            return new BastionPowerDistributionResult(
                generation,
                demand,
                demand,
                Array.Empty<ModulePowerAllocation>());
        }
    }
}