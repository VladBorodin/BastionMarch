using System;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class WeaponAccuracyCalculatorTests
    {
        [TestCase(0.5d, 0, 0d, 0d, 15d)]
        [TestCase(1d, 0, 0d, 0d, 10d)]
        [TestCase(1.25d, 100, 0d, 0d, 7.5d)]
        [TestCase(2d, 100, 0d, 0d, 7.5d)]
        [TestCase(1d, 0, 100d, 0d, 12.5d)]
        [TestCase(1d, 0, 0d, 100d, 12.5d)]
        [TestCase(1d, 0, 100d, 100d, 15d)]
        [TestCase(1d, 100, 100d, 100d, 12.5d)]
        public void CalculatesBoundedCrewAndMovementModifiers(double performance, int experience,
            double sourceTravel, double targetTravel, double expected)
        {
            var actual = WeaponAccuracyCalculator.CalculateMaximumDeviation(new WeaponAccuracyProfile(10m),
                performance, experience, sourceTravel, targetTravel);
            Assert.That(actual, Is.EqualTo((decimal)expected));
        }

        [Test]
        public void AutomatedMountUsesNeutralCrewMultiplierAndNoVeteranBonus()
        {
            var profile = new WeaponAccuracyProfile(10m);
            Assert.That(WeaponAccuracyCalculator.CalculateMaximumDeviation(profile, null, null, 0d, null), Is.EqualTo(10m));
            Assert.That(WeaponAccuracyCalculator.CalculateMaximumDeviation(profile, null, null, 100d, null), Is.EqualTo(12.5m));
        }

        [Test]
        public void UnconfiguredProfileDoesNotImplyZeroSpread()
        {
            Assert.That(WeaponAccuracyCalculator.CalculateMaximumDeviation(null, 1d, 50, 0d, null), Is.Null);
        }

        [Test]
        public void ZeroBaseSpreadCanStillHaveMovementPenalty()
        {
            var profile = new WeaponAccuracyProfile(0m);
            Assert.That(WeaponAccuracyCalculator.CalculateMaximumDeviation(profile, 1d, 0, 0d, null), Is.Zero);
            Assert.That(WeaponAccuracyCalculator.CalculateMaximumDeviation(profile, 1d, 0, 100d, null), Is.EqualTo(2.5m));
        }

        [Test]
        public void SpreadNeverExceedsHalfCircle()
        {
            var profile = new WeaponAccuracyProfile(180m);
            Assert.That(WeaponAccuracyCalculator.CalculateMaximumDeviation(profile, 0d, 0, 100d, 100d), Is.EqualTo(180m));
        }

        [Test]
        public void InvalidContextIsRejected()
        {
            var profile = new WeaponAccuracyProfile(10m);
            Assert.Throws<ArgumentOutOfRangeException>(() => WeaponAccuracyCalculator.CalculateMaximumDeviation(profile, double.NaN, 0, 0d, null));
            Assert.Throws<ArgumentOutOfRangeException>(() => WeaponAccuracyCalculator.CalculateMaximumDeviation(profile, -1d, 0, 0d, null));
            Assert.Throws<ArgumentOutOfRangeException>(() => WeaponAccuracyCalculator.CalculateMaximumDeviation(profile, 1d, 101, 0d, null));
            Assert.Throws<ArgumentOutOfRangeException>(() => WeaponAccuracyCalculator.CalculateMaximumDeviation(profile, 1d, -1, 0d, null));
            Assert.Throws<ArgumentOutOfRangeException>(() => WeaponAccuracyCalculator.CalculateMaximumDeviation(profile, 1d, 0, -1d, null));
            Assert.Throws<ArgumentOutOfRangeException>(() => WeaponAccuracyCalculator.CalculateMaximumDeviation(profile, 1d, 0, 0d, double.PositiveInfinity));
        }

        [Test]
        public void ExtremeFiniteMovementRemainsBounded()
        {
            var profile = new WeaponAccuracyProfile(10m);
            var result = WeaponAccuracyCalculator.CalculateMaximumDeviation(profile, 1d, 0, double.MaxValue, double.MaxValue);
            Assert.That(result, Is.EqualTo(20m));
        }
    }
}
