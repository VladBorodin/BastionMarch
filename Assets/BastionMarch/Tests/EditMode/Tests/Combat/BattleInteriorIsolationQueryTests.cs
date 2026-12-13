using System;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleInteriorIsolationQueryTests
    {
        [TestCase(BattleInteriorIsolationState.Isolated, BattleInteriorPressureDisposition.Localized, 4L)]
        [TestCase(BattleInteriorIsolationState.NotIsolated, BattleInteriorPressureDisposition.NotLocalized, 0L)]
        [TestCase(BattleInteriorIsolationState.Unknown, BattleInteriorPressureDisposition.IsolationUnknown, 0L)]
        public void ClassificationRetainsIndependentCategoriesAndBudget(BattleInteriorIsolationState state,
            BattleInteriorPressureDisposition disposition, long localized)
        {
            var budget = new BattleInteriorEffectBudget(10L, 2L, 3L, 4L);
            var result = BattleInteriorIsolationQuery.Assess(budget, state);
            Assert.That(result.Budget, Is.SameAs(budget));
            Assert.That(result.State, Is.EqualTo(state));
            Assert.That(result.PressureDisposition, Is.EqualTo(disposition));
            Assert.That(result.LocalizedPressureUnits, Is.EqualTo(localized));
            Assert.That(result.PendingPressureUnits, Is.EqualTo(4L - localized));
            Assert.That(result.PendingUnits, Is.EqualTo(10L - localized));
            Assert.That(result.PendingUnits, Is.EqualTo(budget.StructuralUnits + budget.FragmentUnits +
                budget.UnassignedUnits + result.PendingPressureUnits));
            Assert.That(result.PendingUnits + result.LocalizedPressureUnits, Is.EqualTo(budget.TotalUnits));
            Assert.That(budget.PressureUnits, Is.EqualTo(4L));
        }

        [TestCase(BattleInteriorIsolationState.Isolated)]
        [TestCase(BattleInteriorIsolationState.NotIsolated)]
        [TestCase(BattleInteriorIsolationState.Unknown)]
        public void NoPressureDoesNotCreateUnits(BattleInteriorIsolationState state)
        {
            var result = BattleInteriorIsolationQuery.Assess(new BattleInteriorEffectBudget(3L, 1L, 2L, 0L), state);
            Assert.That(result.PressureDisposition, Is.EqualTo(BattleInteriorPressureDisposition.NoUnits));
            Assert.That(result.LocalizedPressureUnits, Is.Zero);
            Assert.That(result.PendingPressureUnits, Is.Zero);
            Assert.That(result.PendingUnits, Is.EqualTo(3L));
        }

        [Test]
        public void UnknownIsDefaultAndInvalidStateIsRejected()
        {
            var budget = new BattleInteriorEffectBudget(1L, 0L, 0L, 1L);
            Assert.That(BattleInteriorIsolationQuery.Assess(budget, default(BattleInteriorIsolationState))
                .PressureDisposition, Is.EqualTo(BattleInteriorPressureDisposition.IsolationUnknown));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                BattleInteriorIsolationQuery.Assess(budget, (BattleInteriorIsolationState)99));
            Assert.Throws<ArgumentNullException>(() =>
                BattleInteriorIsolationQuery.Assess(null, BattleInteriorIsolationState.Unknown));
        }

        [Test]
        public void ExtremeBudgetIsConservedWithoutOverflow()
        {
            var budget = new BattleInteriorEffectBudget(long.MaxValue, 0L, 0L, long.MaxValue);
            var result = BattleInteriorIsolationQuery.Assess(budget, BattleInteriorIsolationState.Isolated);
            Assert.That(result.LocalizedPressureUnits, Is.EqualTo(long.MaxValue));
            Assert.That(result.PendingUnits, Is.Zero);
            Assert.That(result.PendingPressureUnits, Is.Zero);
        }
    }
}
