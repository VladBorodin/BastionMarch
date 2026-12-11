using System;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class ShieldFieldCalculatorTests
    {
        private static ShieldFieldDefinition Definition() => new ShieldFieldDefinition(20L, 12L, 2L, 3L, 1L);
        private static ShieldFieldState Charged(long energy = 24L) =>
            ShieldFieldCalculator.AssessRecovery(new ShieldFieldState(Definition()), true, energy).After;

        [Test]
        public void NewFieldIsEmptyAndCannotAbsorbImpact()
        {
            var definition = Definition();
            var field = new ShieldFieldState(definition);
            var contact = ShieldFieldCalculator.AssessContact(field, true, ArmorDirectedImpactKind.Thermal, 10L);
            Assert.That(field.IsDepleted, Is.True);
            Assert.That(contact.IsFieldActive, Is.False);
            Assert.That(contact.ResidualUnits, Is.EqualTo(10L));
            Assert.That(contact.After, Is.SameAs(field));
        }

        [Test]
        public void RecoveryRespectsPaidEnergyStepAndCapacityWithoutMutatingSnapshots()
        {
            var empty = new ShieldFieldState(Definition());
            var limited = ShieldFieldCalculator.AssessRecovery(empty, true, 7L);
            Assert.That(limited.ChargeRestored, Is.EqualTo(3L));
            Assert.That(limited.EnergyUsed, Is.EqualTo(6L));
            Assert.That(limited.UnusedEnergy, Is.EqualTo(1L));
            var step = ShieldFieldCalculator.AssessRecovery(empty, true, 100L);
            Assert.That(step.ChargeRestored, Is.EqualTo(12L));
            Assert.That(step.EnergyUsed, Is.EqualTo(24L));
            var full = ShieldFieldCalculator.AssessRecovery(step.After, true, 100L);
            Assert.That(full.ChargeRestored, Is.EqualTo(8L));
            Assert.That(full.EnergyUsed, Is.EqualTo(16L));
            Assert.That(full.After.CurrentCharge, Is.EqualTo(20L));
            var unchanged = ShieldFieldCalculator.AssessRecovery(full.After, true, 100L);
            Assert.That(unchanged.EnergyUsed, Is.Zero);
            Assert.That(unchanged.After, Is.SameAs(full.After));
            Assert.That(empty.CurrentCharge, Is.Zero);
            Assert.That(step.After.CurrentCharge, Is.EqualTo(12L));
        }

        [Test]
        public void UnpoweredFieldNeitherAbsorbsNorRecoversAndRetainsStoredCharge()
        {
            var field = Charged();
            var contact = ShieldFieldCalculator.AssessContact(field, false, ArmorDirectedImpactKind.Kinetic, 10L);
            Assert.That(contact.IsFieldActive, Is.False);
            Assert.That(contact.ResidualUnits, Is.EqualTo(10L));
            Assert.That(contact.ChargeSpent, Is.Zero);
            Assert.That(contact.After, Is.SameAs(field));
            var recovery = ShieldFieldCalculator.AssessRecovery(field, false, 100L);
            Assert.That(recovery.EnergyUsed, Is.Zero);
            Assert.That(recovery.After, Is.SameAs(field));
            Assert.That(ShieldFieldCalculator.AssessContact(field, true, ArmorDirectedImpactKind.Thermal, 1L).AbsorbedUnits,
                Is.EqualTo(1L));
        }

        [Test]
        public void KineticCostsMoreChargeThanThermalAndOnlyResidualContinues()
        {
            var field = Charged();
            var thermal = ShieldFieldCalculator.AssessContact(field, true, ArmorDirectedImpactKind.Thermal, 8L);
            var kinetic = ShieldFieldCalculator.AssessContact(field, true, ArmorDirectedImpactKind.Kinetic, 8L);
            Assert.That(thermal.IsFieldActive, Is.True);
            Assert.That(thermal.AbsorbedUnits, Is.EqualTo(8L));
            Assert.That(thermal.ResidualUnits, Is.Zero);
            Assert.That(thermal.ChargeSpent, Is.EqualTo(8L));
            Assert.That(kinetic.AbsorbedUnits, Is.EqualTo(4L));
            Assert.That(kinetic.ResidualUnits, Is.EqualTo(4L));
            Assert.That(kinetic.ChargeSpent, Is.EqualTo(12L));
            Assert.That(kinetic.After.IsDepleted, Is.True);
            Assert.That(field.CurrentCharge, Is.EqualTo(12L));
            var next = ShieldFieldCalculator.AssessContact(kinetic.After, true, ArmorDirectedImpactKind.Thermal, 4L);
            Assert.That(next.ResidualUnits, Is.EqualTo(4L));
        }

        [Test]
        public void ChargeBelowChannelCostIsRetainedAndCanBeUsedByAnotherChannel()
        {
            var field = Charged(10L);
            var kinetic = ShieldFieldCalculator.AssessContact(field, true, ArmorDirectedImpactKind.Kinetic, 9L);
            Assert.That(kinetic.After.CurrentCharge, Is.EqualTo(2L));
            Assert.That(kinetic.ResidualUnits, Is.EqualTo(8L));
            var next = ShieldFieldCalculator.AssessContact(kinetic.After, true, ArmorDirectedImpactKind.Kinetic, 1L);
            Assert.That(next.AbsorbedUnits, Is.Zero);
            Assert.That(next.After, Is.SameAs(kinetic.After));
            var thermal = ShieldFieldCalculator.AssessContact(next.After, true, ArmorDirectedImpactKind.Thermal, 3L);
            Assert.That(thermal.ResidualUnits, Is.EqualTo(1L));
            Assert.That(thermal.After.IsDepleted, Is.True);
        }

        [Test]
        public void ExtremeInputsRemainBoundedAndInvalidInputsAreRejected()
        {
            var definition = new ShieldFieldDefinition(long.MaxValue, long.MaxValue, 2L, long.MaxValue, 1L);
            var empty = new ShieldFieldState(definition);
            var charged = ShieldFieldCalculator.AssessRecovery(empty, true, long.MaxValue);
            Assert.That(charged.EnergyUsed, Is.EqualTo(long.MaxValue - 1));
            Assert.That(charged.ChargeRestored, Is.EqualTo(long.MaxValue / 2));
            var kinetic = ShieldFieldCalculator.AssessContact(charged.After, true, ArmorDirectedImpactKind.Kinetic, long.MaxValue);
            Assert.That(kinetic.ResidualUnits, Is.EqualTo(long.MaxValue));
            Assert.That(kinetic.ChargeSpent, Is.Zero);
            var thermal = ShieldFieldCalculator.AssessContact(charged.After, true, ArmorDirectedImpactKind.Thermal, long.MaxValue);
            Assert.That(thermal.ResidualUnits, Is.EqualTo(long.MaxValue - charged.ChargeRestored));
            Assert.That(thermal.After.IsDepleted, Is.True);
            Assert.That(ShieldFieldCalculator.AssessContact(charged.After, true, ArmorDirectedImpactKind.Thermal, 0L).After,
                Is.SameAs(charged.After));
            Assert.That(ShieldFieldCalculator.AssessRecovery(empty, true, 0L).After, Is.SameAs(empty));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ShieldFieldDefinition(0L, 1L, 1L, 2L, 1L));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ShieldFieldDefinition(1L, 0L, 1L, 2L, 1L));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ShieldFieldDefinition(1L, 1L, 0L, 2L, 1L));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ShieldFieldDefinition(1L, 1L, 1L, 1L, 1L));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ShieldFieldDefinition(1L, 1L, 1L, 2L, 0L));
            Assert.Throws<ArgumentNullException>(() => new ShieldFieldState(null));
            Assert.Throws<ArgumentOutOfRangeException>(() => ShieldFieldCalculator.AssessRecovery(empty, true, -1L));
            Assert.Throws<ArgumentOutOfRangeException>(() => ShieldFieldCalculator.AssessContact(empty, true, ArmorDirectedImpactKind.Thermal, -1L));
            Assert.Throws<ArgumentOutOfRangeException>(() => ShieldFieldCalculator.AssessContact(empty, true, (ArmorDirectedImpactKind)99, 0L));
        }
    }
}
