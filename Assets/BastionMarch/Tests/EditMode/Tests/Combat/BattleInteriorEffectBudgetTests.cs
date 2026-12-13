using System;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleInteriorEffectBudgetTests
    {
        [TestCase(0L, 0L, 0L, 0L, 0L)]
        [TestCase(41L, 0L, 0L, 0L, 41L)]
        [TestCase(41L, 10L, 7L, 20L, 4L)]
        [TestCase(41L, 10L, 11L, 20L, 0L)]
        [TestCase(long.MaxValue, long.MaxValue - 2L, 1L, 1L, 0L)]
        public void ExplicitAllocationConservesGameUnits(long total, long structural,
            long fragments, long pressure, long unassigned)
        {
            var budget = new BattleInteriorEffectBudget(total, structural, fragments, pressure);
            Assert.That(budget.TotalUnits, Is.EqualTo(total));
            Assert.That(budget.StructuralUnits, Is.EqualTo(structural));
            Assert.That(budget.FragmentUnits, Is.EqualTo(fragments));
            Assert.That(budget.PressureUnits, Is.EqualTo(pressure));
            Assert.That(budget.UnassignedUnits, Is.EqualTo(unassigned));
            Assert.That(budget.AssignedUnits + budget.UnassignedUnits, Is.EqualTo(total));
            Assert.That(budget.AssignedUnits, Is.EqualTo(structural + fragments + pressure));
        }

        [TestCase(-1L, 0L, 0L, 0L, "totalUnits")]
        [TestCase(10L, -1L, 0L, 0L, "structuralUnits")]
        [TestCase(10L, 0L, -1L, 0L, "fragmentUnits")]
        [TestCase(10L, 0L, 0L, -1L, "pressureUnits")]
        [TestCase(10L, 11L, 0L, 0L, "structuralUnits")]
        [TestCase(10L, 8L, 3L, 0L, "fragmentUnits")]
        [TestCase(10L, 8L, 1L, 2L, "pressureUnits")]
        [TestCase(long.MaxValue, long.MaxValue, 1L, 0L, "fragmentUnits")]
        public void InvalidAllocationIsRejected(long total, long structural,
            long fragments, long pressure, string parameter)
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
                new BattleInteriorEffectBudget(total, structural, fragments, pressure));
            Assert.That(error.ParamName, Is.EqualTo(parameter));
        }
    }
}
