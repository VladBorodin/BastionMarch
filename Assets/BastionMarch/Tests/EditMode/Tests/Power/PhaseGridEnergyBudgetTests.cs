using System;
using BastionMarch.Simulation.Power;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Power
{
    [TestFixture]
    public sealed class PhaseGridEnergyBudgetTests
    {
        [Test]
        public void BudgetUsesSurplusPowerAndConversionFactor()
        {
            var budget = CreateBudget(
                generation: 1000,
                demand: 660,
                conversion: 2);

            Assert.That(
                budget.InitialPowerReserve,
                Is.EqualTo(340));

            Assert.That(
                budget.InitialEnergyUnits,
                Is.EqualTo(680));

            Assert.That(
                budget.RemainingEnergyUnits,
                Is.EqualTo(680));

            Assert.That(
                budget.TotalSpentEnergyUnits,
                Is.Zero);
        }

        [TestCase(100, 100)]
        [TestCase(50, 100)]
        public void NoPositiveReserveProducesEmptyBudget(
            long generation,
            long demand)
        {
            var budget = CreateBudget(
                generation: generation,
                demand: demand);

            Assert.That(budget.InitialEnergyUnits, Is.Zero);

            Assert.That(
                budget.TrySpendForDirectGrid(1),
                Is.False);

            Assert.That(
                budget.TrySpendForCharging(1),
                Is.False);
        }

        [Test]
        public void DirectGridAndChargingShareOneBudget()
        {
            var budget = CreateBudget();

            Assert.That(
                budget.TrySpendForDirectGrid(100),
                Is.True);

            Assert.That(
                budget.RemainingEnergyUnits,
                Is.EqualTo(240));

            Assert.That(
                budget.TrySpendForCharging(240),
                Is.True);

            Assert.That(
                budget.DirectGridSpentEnergyUnits,
                Is.EqualTo(100));

            Assert.That(
                budget.ChargingSpentEnergyUnits,
                Is.EqualTo(240));

            Assert.That(
                budget.TotalSpentEnergyUnits,
                Is.EqualTo(340));

            Assert.That(
                budget.RemainingEnergyUnits,
                Is.Zero);
        }

        [Test]
        public void ChargingReducesAvailableGridEnergy()
        {
            var budget = CreateBudget();

            Assert.That(
                budget.TrySpendForCharging(300),
                Is.True);

            Assert.That(
                budget.TrySpendForDirectGrid(41),
                Is.False);

            Assert.That(
                budget.TrySpendForDirectGrid(40),
                Is.True);

            Assert.That(
                budget.RemainingEnergyUnits,
                Is.Zero);
        }

        [Test]
        public void RejectedRequestDoesNotConsumeEnergy()
        {
            var budget = CreateBudget();

            Assert.That(
                budget.TrySpendForDirectGrid(341),
                Is.False);

            Assert.That(
                budget.TrySpendForCharging(341),
                Is.False);

            Assert.That(
                budget.DirectGridSpentEnergyUnits,
                Is.Zero);

            Assert.That(
                budget.ChargingSpentEnergyUnits,
                Is.Zero);

            Assert.That(
                budget.RemainingEnergyUnits,
                Is.EqualTo(340));
        }

        [Test]
        public void MultipleRequestsCannotOverspendBudget()
        {
            var budget = CreateBudget();

            Assert.That(
                budget.TrySpendForDirectGrid(100),
                Is.True);

            Assert.That(
                budget.TrySpendForDirectGrid(100),
                Is.True);

            Assert.That(
                budget.TrySpendForDirectGrid(100),
                Is.True);

            Assert.That(
                budget.TrySpendForDirectGrid(100),
                Is.False);

            Assert.That(
                budget.TrySpendForCharging(40),
                Is.True);

            Assert.That(
                budget.TotalSpentEnergyUnits,
                Is.EqualTo(340));

            Assert.That(
                budget.RemainingEnergyUnits,
                Is.Zero);
        }

        [Test]
        public void ClosedBudgetRejectsFurtherSpending()
        {
            var budget = CreateBudget();

            Assert.That(
                budget.TrySpendForDirectGrid(100),
                Is.True);

            budget.Close();

            Assert.That(budget.IsClosed, Is.True);

            Assert.That(
                budget.TrySpendForDirectGrid(1),
                Is.False);

            Assert.That(
                budget.TrySpendForCharging(1),
                Is.False);

            Assert.That(
                budget.TotalSpentEnergyUnits,
                Is.EqualTo(100));

            Assert.That(
                budget.RemainingEnergyUnits,
                Is.EqualTo(240));
        }

        [Test]
        public void DifferentPhaseBudgetsAreIndependent()
        {
            var first = CreateBudget(
                turnNumber: 1,
                actionPhase: 1);

            Assert.That(
                first.TrySpendForDirectGrid(100),
                Is.True);

            first.Close();

            var second = CreateBudget(
                turnNumber: 1,
                actionPhase: 2);

            Assert.That(first.ActionPhase, Is.EqualTo(1));
            Assert.That(second.ActionPhase, Is.EqualTo(2));

            Assert.That(
                first.RemainingEnergyUnits,
                Is.EqualTo(240));

            Assert.That(
                second.RemainingEnergyUnits,
                Is.EqualTo(340));

            Assert.That(second.IsClosed, Is.False);
        }

        [Test]
        public void InvalidSpendingAmountsAreRejected()
        {
            var budget = CreateBudget();

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                budget.TrySpendForDirectGrid(0));

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                budget.TrySpendForDirectGrid(-1));

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                budget.TrySpendForCharging(0));

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                budget.TrySpendForCharging(-1));

            Assert.That(
                budget.TotalSpentEnergyUnits,
                Is.Zero);
        }

        [Test]
        public void InvalidBudgetArgumentsAreRejected()
        {
            Assert.Throws<ArgumentNullException>(() =>
                new PhaseGridEnergyBudget(
                    null, 1, 1, 1));

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                CreateBudget(turnNumber: 0));

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                CreateBudget(actionPhase: 0));

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                CreateBudget(conversion: 0));
        }

        [Test]
        public void EnergyConversionOverflowIsRejected()
        {
            Assert.Throws<OverflowException>(() =>
                CreateBudget(
                    generation: long.MaxValue,
                    demand: 0,
                    conversion: 2));
        }

        [Test]
        public void LargeEnergyAmountsDoNotOverflowBudget()
        {
            var budget = CreateBudget(
                generation: long.MaxValue,
                demand: 0);

            Assert.That(
                budget.TrySpendForDirectGrid(
                    long.MaxValue - 10),
                Is.True);

            Assert.That(
                budget.TrySpendForCharging(11),
                Is.False);

            Assert.That(
                budget.TrySpendForCharging(10),
                Is.True);

            Assert.That(
                budget.TotalSpentEnergyUnits,
                Is.EqualTo(long.MaxValue));

            Assert.That(
                budget.RemainingEnergyUnits,
                Is.Zero);
        }

        private static PhaseGridEnergyBudget CreateBudget(
            long generation = 1000,
            long demand = 660,
            long conversion = 1,
            int turnNumber = 1,
            int actionPhase = 1)
        {
            var distribution =
                new BastionPowerDistributionResult(
                    grossPowerGeneration: generation,
                    totalRequestedDemand: demand,
                    totalGrantedDemand: demand,
                    allocations:
                        Array.Empty<ModulePowerAllocation>());

            return new PhaseGridEnergyBudget(
                distribution,
                turnNumber,
                actionPhase,
                conversion);
        }
    }
}