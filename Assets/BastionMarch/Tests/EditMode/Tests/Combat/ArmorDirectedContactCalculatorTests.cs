using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class ArmorDirectedContactCalculatorTests
    {
        private static ArmorLayerState Layer(long integrity = 100L) =>
            new ArmorLayerState(new ArmorLayerDefinition("test", 100L, 30L, 10L, 50), integrity);

        [TestCase(ArmorDirectedImpactKind.Kinetic, 20L, 20L, 0L, ArmorDirectedContactOutcome.Stopped)]
        [TestCase(ArmorDirectedImpactKind.Kinetic, 30L, 30L, 0L, ArmorDirectedContactOutcome.Stopped)]
        [TestCase(ArmorDirectedImpactKind.Kinetic, 50L, 30L, 20L, ArmorDirectedContactOutcome.Penetrated)]
        [TestCase(ArmorDirectedImpactKind.Thermal, 5L, 5L, 0L, ArmorDirectedContactOutcome.Stopped)]
        [TestCase(ArmorDirectedImpactKind.Thermal, 10L, 10L, 0L, ArmorDirectedContactOutcome.Stopped)]
        [TestCase(ArmorDirectedImpactKind.Thermal, 50L, 10L, 40L, ArmorDirectedContactOutcome.Penetrated)]
        public void ChannelSelectsResistanceAndConservesDirectedUnits(ArmorDirectedImpactKind kind,
            long incoming, long absorbed, long residual, ArmorDirectedContactOutcome outcome)
        {
            var layer = Layer();
            var result = ArmorDirectedContactCalculator.Assess(layer, kind, incoming);
            Assert.That(result.Kind, Is.EqualTo(kind));
            Assert.That(result.Outcome, Is.EqualTo(outcome));
            Assert.That(result.IncomingUnits, Is.EqualTo(incoming));
            Assert.That(result.EffectiveResistance, Is.EqualTo(kind == ArmorDirectedImpactKind.Kinetic ? 30L : 10L));
            Assert.That(result.AbsorbedUnits, Is.EqualTo(absorbed));
            Assert.That(result.ResidualUnits, Is.EqualTo(residual));
            Assert.That(result.AbsorbedUnits + result.ResidualUnits, Is.EqualTo(incoming));
            Assert.That(result.IntegrityLoss, Is.EqualTo(absorbed));
            Assert.That(result.After.CurrentIntegrity, Is.EqualTo(100L - absorbed));
            Assert.That(result.After.Definition, Is.SameAs(layer.Definition));
            Assert.That(result.Before, Is.SameAs(layer));
            Assert.That(layer.IsIntact, Is.True);
            Assert.That(result.DestroyedByContact, Is.False);
        }

        [Test]
        public void StoppedEffectMayDestroyLayerWithoutRefundingAbsorbedUnits()
        {
            var first = ArmorDirectedContactCalculator.Assess(Layer(5L), ArmorDirectedImpactKind.Kinetic, 20L);
            Assert.That(first.Outcome, Is.EqualTo(ArmorDirectedContactOutcome.Stopped));
            Assert.That(first.DestroyedByContact, Is.True);
            Assert.That(first.After.IsDestroyed, Is.True);
            Assert.That(first.IntegrityLoss, Is.EqualTo(5L));
            Assert.That(first.AbsorbedUnits, Is.EqualTo(20L));
            Assert.That(first.ResidualUnits, Is.Zero);
            var next = ArmorDirectedContactCalculator.Assess(first.After, ArmorDirectedImpactKind.Kinetic, 20L);
            Assert.That(next.Outcome, Is.EqualTo(ArmorDirectedContactOutcome.PassedDestroyedLayer));
            Assert.That(next.EffectiveResistance, Is.Zero);
            Assert.That(next.AbsorbedUnits, Is.Zero);
            Assert.That(next.ResidualUnits, Is.EqualTo(20L));
            Assert.That(next.IntegrityLoss, Is.Zero);
            Assert.That(next.After, Is.SameAs(first.After));
            Assert.That(next.DestroyedByContact, Is.False);
        }

        [Test]
        public void DamagedButIntactLayerRetainsNominalResistanceAndCanBePenetrated()
        {
            var layer = Layer(40L);
            var result = ArmorDirectedContactCalculator.Assess(layer, ArmorDirectedImpactKind.Kinetic, 50L);
            Assert.That(result.EffectiveResistance, Is.EqualTo(30L));
            Assert.That(result.ResidualUnits, Is.EqualTo(20L));
            Assert.That(result.After.CurrentIntegrity, Is.EqualTo(10L));
            Assert.That(result.DestroyedByContact, Is.False);
            var next = ArmorDirectedContactCalculator.Assess(result.After, ArmorDirectedImpactKind.Kinetic, 50L);
            Assert.That(next.Outcome, Is.EqualTo(ArmorDirectedContactOutcome.Penetrated));
            Assert.That(next.ResidualUnits, Is.EqualTo(20L));
            Assert.That(next.DestroyedByContact, Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NoImpactLeavesStateUnchanged(bool destroyed)
        {
            var layer = Layer(destroyed ? 0L : 100L);
            var result = ArmorDirectedContactCalculator.Assess(layer, ArmorDirectedImpactKind.Thermal, 0L);
            Assert.That(result.Outcome, Is.EqualTo(ArmorDirectedContactOutcome.NoImpact));
            Assert.That(result.After, Is.SameAs(layer));
            Assert.That(result.AbsorbedUnits, Is.Zero);
            Assert.That(result.ResidualUnits, Is.Zero);
            Assert.That(result.IntegrityLoss, Is.Zero);
        }

        [Test]
        public void ZeroResistanceIsExplicitChannelTransparencyNotDestruction()
        {
            var layer = new ArmorLayerState(new ArmorLayerDefinition("transparent", 100L, 30L, 0L, 50));
            var result = ArmorDirectedContactCalculator.Assess(layer, ArmorDirectedImpactKind.Thermal, 50L);
            Assert.That(result.Outcome, Is.EqualTo(ArmorDirectedContactOutcome.Penetrated));
            Assert.That(result.AbsorbedUnits, Is.Zero);
            Assert.That(result.ResidualUnits, Is.EqualTo(50L));
            Assert.That(result.After, Is.SameAs(layer));
            Assert.That(result.DestroyedByContact, Is.False);
        }

        [Test]
        public void SuccessiveLayersReceiveOnlyResidualAndKeepSeparateIntegrity()
        {
            var outer = Layer();
            var inner = Layer();
            var first = ArmorDirectedContactCalculator.Assess(outer, ArmorDirectedImpactKind.Kinetic, 45L);
            var second = ArmorDirectedContactCalculator.Assess(inner, first.Kind, first.ResidualUnits);
            Assert.That(first.AbsorbedUnits, Is.EqualTo(30L));
            Assert.That(second.IncomingUnits, Is.EqualTo(15L));
            Assert.That(second.AbsorbedUnits, Is.EqualTo(15L));
            Assert.That(second.ResidualUnits, Is.Zero);
            Assert.That(first.After.CurrentIntegrity, Is.EqualTo(70L));
            Assert.That(second.After.CurrentIntegrity, Is.EqualTo(85L));
            Assert.That(outer.IsIntact && inner.IsIntact, Is.True);
        }

        [Test]
        public void MaximumLongValuesRemainBounded()
        {
            var layer = new ArmorLayerState(new ArmorLayerDefinition("max", long.MaxValue, long.MaxValue, 0L, 0));
            var result = ArmorDirectedContactCalculator.Assess(layer, ArmorDirectedImpactKind.Kinetic, long.MaxValue);
            Assert.That(result.AbsorbedUnits, Is.EqualTo(long.MaxValue));
            Assert.That(result.IntegrityLoss, Is.EqualTo(long.MaxValue));
            Assert.That(result.ResidualUnits, Is.Zero);
            Assert.That(result.DestroyedByContact, Is.True);
        }

        [Test]
        public void InvalidInputIsRejectedWithoutChangingLayer()
        {
            var layer = Layer();
            Assert.Throws<ArgumentNullException>(() => ArmorDirectedContactCalculator.Assess(null, ArmorDirectedImpactKind.Kinetic, 1L));
            Assert.Throws<ArgumentOutOfRangeException>(() => ArmorDirectedContactCalculator.Assess(layer, ArmorDirectedImpactKind.Kinetic, -1L));
            Assert.Throws<ArgumentOutOfRangeException>(() => ArmorDirectedContactCalculator.Assess(layer, (ArmorDirectedImpactKind)99, 1L));
            Assert.That(layer.IsIntact, Is.True);
        }
    }
}
