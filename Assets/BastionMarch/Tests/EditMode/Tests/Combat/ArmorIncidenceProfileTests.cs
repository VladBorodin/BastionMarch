using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class ArmorIncidenceProfileTests
    {
        private static ArmorLayerState Layer(long kinetic = 30L, long thermal = 20L) =>
            new ArmorLayerState(new ArmorLayerDefinition("test", 100L, kinetic, thermal, 1));

        [TestCase(0d, 30L)]
        [TestCase(39.9d, 30L)]
        [TestCase(40d, 45L)]
        [TestCase(89.9d, 45L)]
        public void ConfiguredGameBandChangesOnlyEffectiveResistance(double angle, long expected)
        {
            var layer = Layer();
            var context = new ArmorIncidenceContext(new ArmorIncidenceProfile(ArmorDirectedImpactKind.Kinetic, 40d, 150), angle);
            var result = ArmorDirectedContactCalculator.Assess(layer, ArmorDirectedImpactKind.Kinetic, 100L, context);
            Assert.That(result.EffectiveResistance, Is.EqualTo(expected));
            Assert.That(result.ResidualUnits, Is.EqualTo(100L - expected));
            Assert.That(result.IntegrityLoss, Is.EqualTo(expected));
            Assert.That(result.Incidence, Is.SameAs(context));
            Assert.That(layer.IsIntact, Is.True);
            Assert.That(layer.Definition.KineticResistance, Is.EqualTo(30L));
        }

        [Test]
        public void ThermalProfileIsIndependentAndRoundsDown()
        {
            var layer = Layer(30L, 19L);
            var context = new ArmorIncidenceContext(new ArmorIncidenceProfile(ArmorDirectedImpactKind.Thermal, 40d, 50), 50d);
            var result = ArmorDirectedContactCalculator.Assess(layer, ArmorDirectedImpactKind.Thermal, 100L, context);
            Assert.That(result.EffectiveResistance, Is.EqualTo(9L));
            Assert.That(result.ResidualUnits, Is.EqualTo(91L));
            var legacy = ArmorDirectedContactCalculator.Assess(layer, ArmorDirectedImpactKind.Kinetic, 100L);
            Assert.That(legacy.EffectiveResistance, Is.EqualTo(30L));
            Assert.That(legacy.Incidence, Is.Null);
            Assert.Throws<ArgumentException>(() => ArmorDirectedContactCalculator.Assess(layer,
                ArmorDirectedImpactKind.Kinetic, 100L, context));
        }

        [Test]
        public void DestroyedAndZeroResistanceRemainTransparent()
        {
            var context = new ArmorIncidenceContext(new ArmorIncidenceProfile(ArmorDirectedImpactKind.Kinetic, 40d, 400), 50d);
            var destroyed = Layer().WithIntegrityDamage(long.MaxValue);
            var result = ArmorDirectedContactCalculator.Assess(destroyed, ArmorDirectedImpactKind.Kinetic, 10L, context);
            Assert.That(result.Outcome, Is.EqualTo(ArmorDirectedContactOutcome.PassedDestroyedLayer));
            Assert.That(result.ResidualUnits, Is.EqualTo(10L));
            var zero = ArmorDirectedContactCalculator.Assess(Layer(0L), ArmorDirectedImpactKind.Kinetic, 10L, context);
            Assert.That(zero.AbsorbedUnits, Is.Zero);
            Assert.That(zero.IntegrityLoss, Is.Zero);
        }

        [Test]
        public void SaturationAndZeroInputAreSafe()
        {
            var context = new ArmorIncidenceContext(new ArmorIncidenceProfile(ArmorDirectedImpactKind.Kinetic, 40d, 400), 50d);
            var layer = Layer(long.MaxValue);
            var result = ArmorDirectedContactCalculator.Assess(layer, ArmorDirectedImpactKind.Kinetic, long.MaxValue, context);
            Assert.That(result.EffectiveResistance, Is.EqualTo(long.MaxValue));
            Assert.That(result.ResidualUnits, Is.Zero);
            Assert.That(result.IntegrityLoss, Is.EqualTo(100L));
            var zero = ArmorDirectedContactCalculator.Assess(layer, ArmorDirectedImpactKind.Kinetic, 0L, context);
            Assert.That(zero.Outcome, Is.EqualTo(ArmorDirectedContactOutcome.NoImpact));
            Assert.That(zero.After, Is.SameAs(layer));
        }

        [TestCase(ArmorExteriorContactDirection.Inward, ArmorBoundaryLayerKind.AdditionalPlate, 45L)]
        [TestCase(ArmorExteriorContactDirection.Outward, ArmorBoundaryLayerKind.BaseHull, 75L)]
        public void ExteriorPassesSameContextAndOnlyResidualToEachReachedLayer(ArmorExteriorContactDirection direction,
            ArmorBoundaryLayerKind first, long firstAbsorbed)
        {
            var bastion = new Bastion("Hull", 1, 1);
            var face = new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
            Assert.That(bastion.TryConfigureBaseArmor(new ArmorLayerDefinition("base", 100L, 50L, 20L, 1)), Is.True);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(face, Layer().Definition), Is.True);
            var context = new ArmorIncidenceContext(new ArmorIncidenceProfile(ArmorDirectedImpactKind.Kinetic, 40d, 150), 50d);
            var result = ArmorBoundaryContactCalculator.AssessExterior(bastion, face, 0.5m, direction,
                ArmorDirectedImpactKind.Kinetic, 130L, context);
            Assert.That(result.Status, Is.EqualTo(ArmorBoundaryContactStatus.Assessed));
            Assert.That(result.Incidence, Is.SameAs(context));
            Assert.That(result.Contacts.Count, Is.EqualTo(2));
            Assert.That(result.Contacts[0].LayerKind, Is.EqualTo(first));
            Assert.That(result.Contacts[0].Contact.AbsorbedUnits, Is.EqualTo(firstAbsorbed));
            Assert.That(result.Contacts[1].Contact.IncomingUnits, Is.EqualTo(130L - firstAbsorbed));
            Assert.That(result.Contacts[1].Contact.Incidence, Is.SameAs(context));
            Assert.That(result.ResidualUnits, Is.EqualTo(10L));
            Assert.That(bastion.TryGetBaseArmor(face, out var armor), Is.True);
            Assert.That(armor.IsIntact, Is.True);
        }

        [Test]
        public void PartitionAndUnresolvedOpeningRetainExplicitContext()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var edge = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0));
            Assert.That(bastion.TryConfigurePartitionArmor(Layer().Definition), Is.True);
            Assert.That(bastion.TryInstallPartitionReinforcement(edge, Layer().Definition), Is.True);
            var context = new ArmorIncidenceContext(new ArmorIncidenceProfile(ArmorDirectedImpactKind.Thermal, 40d, 200), 50d);
            var result = ArmorBoundaryContactCalculator.AssessPartition(bastion, edge, ArmorDirectedImpactKind.Thermal, 60L, context);
            Assert.That(result.Contacts.Count, Is.EqualTo(2));
            Assert.That(result.Contacts[0].Contact.AbsorbedUnits, Is.EqualTo(40L));
            Assert.That(result.Contacts[1].Contact.IncomingUnits, Is.EqualTo(20L));
            Assert.That(result.ResidualUnits, Is.Zero);
            var face = new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
            Assert.That(bastion.TryInstallExteriorOpening(new BastionExteriorOpening(Guid.NewGuid(), face,
                BastionExteriorOpeningType.Hatch, 0.25m, 0.75m)), Is.True);
            var unresolved = ArmorBoundaryContactCalculator.AssessExterior(bastion, face, 0.5m,
                ArmorExteriorContactDirection.Inward, ArmorDirectedImpactKind.Thermal, 60L, context);
            Assert.That(unresolved.Status, Is.EqualTo(ArmorBoundaryContactStatus.OpeningRequiresResolution));
            Assert.That(unresolved.ResidualUnits, Is.Null);
            Assert.That(unresolved.Incidence, Is.SameAs(context));
            Assert.That(unresolved.Contacts, Is.Empty);
        }

        [TestCase(-1d)]
        [TestCase(90d)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void InvalidAngleCannotBeUsedAsCrossing(double angle)
        {
            var profile = new ArmorIncidenceProfile(ArmorDirectedImpactKind.Kinetic, 40d, 100);
            Assert.Throws<ArgumentOutOfRangeException>(() => new ArmorIncidenceContext(profile, angle));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ArmorIncidenceProfile(ArmorDirectedImpactKind.Kinetic, angle, 100));
        }

        [Test]
        public void InvalidProfileRejectedAndZeroPercentIsExplicit()
        {
            Assert.Throws<ArgumentNullException>(() => new ArmorIncidenceContext(null, 0d));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ArmorIncidenceProfile(ArmorDirectedImpactKind.Kinetic, 0d, 100));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ArmorIncidenceProfile(ArmorDirectedImpactKind.Kinetic, 40d, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ArmorIncidenceProfile(ArmorDirectedImpactKind.Kinetic, 40d, 401));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ArmorIncidenceProfile((ArmorDirectedImpactKind)99, 40d, 100));
            var context = new ArmorIncidenceContext(new ArmorIncidenceProfile(ArmorDirectedImpactKind.Kinetic, 40d, 0), 50d);
            Assert.That(ArmorDirectedContactCalculator.Assess(Layer(), ArmorDirectedImpactKind.Kinetic, 10L, context).ResidualUnits, Is.EqualTo(10L));
        }
    }
}
