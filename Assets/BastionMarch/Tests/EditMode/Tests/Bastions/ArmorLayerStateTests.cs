using System;
using BastionMarch.Simulation.Bastions;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class ArmorLayerStateTests
    {
        private static ArmorLayerDefinition Definition() =>
            new ArmorLayerDefinition("test.armor", 100L, 70L, 25L, 400);

        [Test]
        public void NewLayerIsIntactAndRetainsIndependentCharacteristics()
        {
            var definition = Definition();
            var layer = new ArmorLayerState(definition);
            Assert.That(layer.Definition, Is.SameAs(definition));
            Assert.That(layer.CurrentIntegrity, Is.EqualTo(100L));
            Assert.That(layer.IsIntact, Is.True);
            Assert.That(layer.IsDestroyed, Is.False);
            Assert.That(definition.KineticResistance, Is.EqualTo(70L));
            Assert.That(definition.ThermalResistance, Is.EqualTo(25L));
            Assert.That(definition.MassKg, Is.EqualTo(400));
        }

        [Test]
        public void SharedDefinitionDoesNotShareLocalDamage()
        {
            var definition = Definition();
            var first = new ArmorLayerState(definition);
            var second = new ArmorLayerState(definition);
            var damaged = first.WithIntegrityDamage(35L);
            Assert.That(damaged.CurrentIntegrity, Is.EqualTo(65L));
            Assert.That(damaged.IsIntact, Is.False);
            Assert.That(damaged.IsDestroyed, Is.False);
            Assert.That(first.CurrentIntegrity, Is.EqualTo(100L));
            Assert.That(second.CurrentIntegrity, Is.EqualTo(100L));
            Assert.That(damaged.Definition, Is.SameAs(definition));
            Assert.That(damaged.Definition.KineticResistance, Is.EqualTo(70L));
            Assert.That(damaged.Definition.ThermalResistance, Is.EqualTo(25L));
            Assert.That(damaged.Definition.MassKg, Is.EqualTo(400));
        }

        [TestCase(40L)]
        [TestCase(41L)]
        [TestCase(long.MaxValue)]
        public void DamageSaturatesAtZeroAndNeverChangesEarlierSnapshots(long damage)
        {
            var full = new ArmorLayerState(Definition());
            var partial = full.WithIntegrityDamage(60L);
            var destroyed = partial.WithIntegrityDamage(damage);
            Assert.That(destroyed.CurrentIntegrity, Is.Zero);
            Assert.That(destroyed.IsDestroyed, Is.True);
            Assert.That(destroyed.IsIntact, Is.False);
            Assert.That(destroyed.WithIntegrityDamage(long.MaxValue), Is.SameAs(destroyed));
            Assert.That(partial.CurrentIntegrity, Is.EqualTo(40L));
            Assert.That(full.CurrentIntegrity, Is.EqualTo(100L));
        }

        [Test]
        public void ZeroDamageIsNoOpAndNegativeDamageIsNotRepair()
        {
            var layer = new ArmorLayerState(Definition(), 10L);
            Assert.That(layer.WithIntegrityDamage(0L), Is.SameAs(layer));
            Assert.Throws<ArgumentOutOfRangeException>(() => layer.WithIntegrityDamage(-1L));
            Assert.That(layer.CurrentIntegrity, Is.EqualTo(10L));
        }

        [TestCase(-1L)]
        [TestCase(101L)]
        public void RestoredSnapshotMustHaveRepresentableIntegrity(long integrity)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new ArmorLayerState(Definition(), integrity));
        }

        [Test]
        public void ZeroIntegritySnapshotIsDestroyedAndNullDefinitionIsRejected()
        {
            var destroyed = new ArmorLayerState(Definition(), 0L);
            Assert.That(destroyed.IsDestroyed, Is.True);
            Assert.Throws<ArgumentNullException>(() => new ArmorLayerState(null));
            Assert.Throws<ArgumentNullException>(() => new ArmorLayerState(null, 0L));
        }

        [TestCase(0L, 1L, 1L, 1)]
        [TestCase(-1L, 1L, 1L, 1)]
        [TestCase(1L, -1L, 1L, 1)]
        [TestCase(1L, 1L, -1L, 1)]
        [TestCase(1L, 1L, 1L, -1)]
        public void InvalidDefinitionQuantitiesAreRejected(long integrity, long kinetic, long thermal, int mass)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new ArmorLayerDefinition("test", integrity, kinetic, thermal, mass));
        }

        [Test]
        public void DefinitionIdentityMustBeNonblankButZeroResistanceIsAllowed()
        {
            Assert.Throws<ArgumentException>(() => new ArmorLayerDefinition(" ", 1L, 0L, 0L, 0));
            Assert.Throws<ArgumentException>(() => new ArmorLayerDefinition(null, 1L, 0L, 0L, 0));
            var definition = new ArmorLayerDefinition("test.structural", 1L, 0L, 0L, 0);
            Assert.That(new ArmorLayerState(definition).IsIntact, Is.True);
        }
    }
}
