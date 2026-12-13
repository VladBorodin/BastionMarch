using System;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class WeaponInteriorEffectProfileTests
    {
        [Test]
        public void LegacyProfileHasNoImplicitAllocation()
        {
            var profile = new WeaponImpactProfile(1L, 10L, 0L, 4m);
            Assert.That(profile.InteriorEffectBudget, Is.Null);
            Assert.That(profile.ExplosiveUnits, Is.EqualTo(10L));
        }

        [Test]
        public void ExplicitAllocationIsFrozenWithoutCreatingAdditionalUnits()
        {
            var budget = new BattleInteriorEffectBudget(10L, 2L, 3L, 4L);
            var profile = new WeaponImpactProfile(1L, 10L, 0L, interiorEffectBudget: budget);
            Assert.That(profile.InteriorEffectBudget, Is.SameAs(budget));
            Assert.That(profile.ExplosiveUnits, Is.EqualTo(budget.TotalUnits));
            Assert.That(profile.InteriorEffectBudget.UnassignedUnits, Is.EqualTo(1L));
            Assert.That(profile.ExplosiveRadius, Is.Null);
        }

        [Test]
        public void OriginFragmentEquipmentEffectRequiresExplicitPositiveFragmentBudget()
        {
            var budget = new BattleInteriorEffectBudget(10L, 2L, 3L, 4L);
            Assert.That(new WeaponImpactProfile(1L, 10L, 0L, interiorEffectBudget: budget)
                .AppliesOriginFragmentModuleEffect, Is.False);
            Assert.That(new WeaponImpactProfile(1L, 10L, 0L, interiorEffectBudget: budget,
                appliesOriginFragmentModuleEffect: true).AppliesOriginFragmentModuleEffect, Is.True);
            Assert.That(Assert.Throws<ArgumentException>(() => new WeaponImpactProfile(1L, 10L, 0L,
                appliesOriginFragmentModuleEffect: true)).ParamName, Is.EqualTo("appliesOriginFragmentModuleEffect"));
            Assert.That(Assert.Throws<ArgumentException>(() => new WeaponImpactProfile(1L, 10L, 0L,
                interiorEffectBudget: new BattleInteriorEffectBudget(10L, 2L, 0L, 4L),
                appliesOriginFragmentModuleEffect: true)).ParamName, Is.EqualTo("appliesOriginFragmentModuleEffect"));
        }

        [Test]
        public void NeighborFragmentProtectionRequiresExplicitOriginRule()
        {
            var budget = new BattleInteriorEffectBudget(10L, 2L, 3L, 4L);
            Assert.That(new WeaponImpactProfile(1L, 10L, 0L, interiorEffectBudget: budget,
                appliesOriginFragmentModuleEffect: true).ResolvesNeighborFragmentProtection, Is.False);
            Assert.That(new WeaponImpactProfile(1L, 10L, 0L, interiorEffectBudget: budget,
                appliesOriginFragmentModuleEffect: true, resolvesNeighborFragmentProtection: true)
                .ResolvesNeighborFragmentProtection, Is.True);
            Assert.That(Assert.Throws<ArgumentException>(() => new WeaponImpactProfile(1L, 10L, 0L,
                interiorEffectBudget: budget, resolvesNeighborFragmentProtection: true)).ParamName,
                Is.EqualTo("resolvesNeighborFragmentProtection"));
        }

        [Test]
        public void NeighborFragmentEquipmentRequiresExplicitNeighborProtection()
        {
            var budget = new BattleInteriorEffectBudget(10L, 2L, 3L, 4L);
            Assert.That(new WeaponImpactProfile(1L, 10L, 0L, interiorEffectBudget: budget,
                appliesOriginFragmentModuleEffect: true, resolvesNeighborFragmentProtection: true)
                .AppliesNeighborFragmentModuleEffect, Is.False);
            Assert.That(new WeaponImpactProfile(1L, 10L, 0L, interiorEffectBudget: budget,
                appliesOriginFragmentModuleEffect: true, resolvesNeighborFragmentProtection: true,
                appliesNeighborFragmentModuleEffect: true).AppliesNeighborFragmentModuleEffect, Is.True);
            Assert.That(Assert.Throws<ArgumentException>(() => new WeaponImpactProfile(1L, 10L, 0L,
                interiorEffectBudget: budget, appliesOriginFragmentModuleEffect: true,
                appliesNeighborFragmentModuleEffect: true)).ParamName,
                Is.EqualTo("appliesNeighborFragmentModuleEffect"));
        }

        [Test]
        public void InteriorPressureDeliveryRequiresExplicitPositivePressureBudget()
        {
            var budget = new BattleInteriorEffectBudget(10L, 2L, 3L, 4L);
            Assert.That(new WeaponImpactProfile(1L, 10L, 0L, interiorEffectBudget: budget)
                .ResolvesInteriorPressureDelivery, Is.False);
            Assert.That(new WeaponImpactProfile(1L, 10L, 0L, interiorEffectBudget: budget,
                resolvesInteriorPressureDelivery: true).ResolvesInteriorPressureDelivery, Is.True);
            Assert.That(Assert.Throws<ArgumentException>(() => new WeaponImpactProfile(1L, 10L, 0L,
                resolvesInteriorPressureDelivery: true)).ParamName, Is.EqualTo("resolvesInteriorPressureDelivery"));
            Assert.That(Assert.Throws<ArgumentException>(() => new WeaponImpactProfile(1L, 10L, 0L,
                interiorEffectBudget: new BattleInteriorEffectBudget(10L, 2L, 3L, 0L),
                resolvesInteriorPressureDelivery: true)).ParamName, Is.EqualTo("resolvesInteriorPressureDelivery"));
        }

        [Test]
        public void PressureEquipmentRequiresExplicitPressureDelivery()
        {
            var budget = new BattleInteriorEffectBudget(10L, 2L, 3L, 4L);
            Assert.That(new WeaponImpactProfile(1L, 10L, 0L, interiorEffectBudget: budget,
                resolvesInteriorPressureDelivery: true).AppliesInteriorPressureModuleEffect, Is.False);
            Assert.That(new WeaponImpactProfile(1L, 10L, 0L, interiorEffectBudget: budget,
                resolvesInteriorPressureDelivery: true, appliesInteriorPressureModuleEffect: true)
                .AppliesInteriorPressureModuleEffect, Is.True);
            Assert.That(Assert.Throws<ArgumentException>(() => new WeaponImpactProfile(1L, 10L, 0L,
                interiorEffectBudget: budget, appliesInteriorPressureModuleEffect: true)).ParamName,
                Is.EqualTo("appliesInteriorPressureModuleEffect"));
        }

        [TestCase(0L, 0L)]
        [TestCase(10L, 9L)]
        [TestCase(10L, 11L)]
        public void InvalidProfileAllocationIsRejected(long total, long allocationTotal)
        {
            var budget = new BattleInteriorEffectBudget(allocationTotal, 0L, 0L, 0L);
            var error = Assert.Throws<ArgumentException>(() =>
                new WeaponImpactProfile(1L, total, 0L, interiorEffectBudget: budget));
            Assert.That(error.ParamName, Is.EqualTo("interiorEffectBudget"));
        }
    }
}
