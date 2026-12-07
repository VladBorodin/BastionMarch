using System;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class WeaponAimDirectionTests
    {
        private static readonly Guid Action = new Guid("00112233-4455-6677-8899-aabbccddeeff");
        private static readonly BattleRandomSource Random = new BattleRandomSource(0UL);

        [Test]
        public void DeviationMatchesStableRandomSample()
        {
            var direction = WeaponAimDirection.Resolve(default, new BattlePosition(10m, 0m),
                10m, Random, 1, 1, Action);
            const ulong raw = 0x3E1A66C16054E70FUL;
            double expected = (2d * ((raw >> 11) / 9007199254740992d) - 1d) * 10d;
            Assert.That(direction.NominalDegrees, Is.Zero);
            Assert.That(direction.SignedDeviationDegrees, Is.EqualTo(expected));
            Assert.That(direction.ActualDegrees, Is.EqualTo(expected));
        }

        [Test]
        public void DeviationWrapsAcrossRearDirection()
        {
            var direction = WeaponAimDirection.Resolve(default, new BattlePosition(-10m, 0m),
                10m, Random, 1, 1, Action);
            Assert.That(direction.NominalDegrees, Is.EqualTo(-180d));
            Assert.That(direction.SignedDeviationDegrees, Is.LessThan(0d));
            Assert.That(direction.ActualDegrees, Is.EqualTo(180d + direction.SignedDeviationDegrees).Within(1e-10));
        }

        [TestCase(1, 0, 0d)]
        [TestCase(0, 1, 90d)]
        [TestCase(-1, 0, -180d)]
        [TestCase(0, -1, -90d)]
        public void ZeroSpreadPreservesNominalWorldDirection(int x, int y, double expected)
        {
            var direction = WeaponAimDirection.Resolve(default, new BattlePosition(x, y),
                0m, Random, 1, 1, Action);
            Assert.That(direction.NominalDegrees, Is.EqualTo(expected).Within(1e-10));
            Assert.That(direction.SignedDeviationDegrees, Is.Zero);
            Assert.That(direction.ActualDegrees, Is.EqualTo(expected).Within(1e-10));
        }

        [Test]
        public void MissingProfileOrDirectionDoesNotInventDirection()
        {
            Assert.That(WeaponAimDirection.Resolve(default, new BattlePosition(1m, 0m),
                null, Random, 1, 1, Action), Is.Null);
            Assert.That(WeaponAimDirection.Resolve(default, default, 10m, Random, 1, 1, Action), Is.Null);
        }

        [Test]
        public void ExtremeCoordinatesPreserveDirection()
        {
            var direction = WeaponAimDirection.Resolve(new BattlePosition(decimal.MaxValue - 1m, 0m),
                new BattlePosition(decimal.MaxValue, 1m), 0m, Random, 1, 1, Action);
            Assert.That(direction.ActualDegrees, Is.EqualTo(45d).Within(1e-10));
            direction = WeaponAimDirection.Resolve(new BattlePosition(decimal.MinValue, 0m),
                new BattlePosition(decimal.MaxValue, 0m), 0m, Random, 1, 1, Action);
            Assert.That(direction.ActualDegrees, Is.Zero);
        }

        [TestCase(-1)]
        [TestCase(181)]
        public void InvalidSpreadIsRejected(int bound)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => WeaponAimDirection.Resolve(default,
                new BattlePosition(1m, 0m), bound, Random, 1, 1, Action));
        }
    }
}
