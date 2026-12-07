using System;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class WeaponAimSectorTests
    {
        [Test]
        public void InvalidAnglesAreRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponAimSector(-181m, 10m));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponAimSector(181m, 10m));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponAimSector(0m, -1m));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponAimSector(0m, 181m));
        }

        [Test]
        public void RearSectorWrapsAcrossSignedAngleBoundary()
        {
            var sector = new WeaponAimSector(180m, 45m);
            var origin = new BattlePosition(0m, 0m);
            Assert.That(sector.ContainsDirection(origin, new BattlePosition(-1m, 1m), BattleFacing.Right), Is.True);
            Assert.That(sector.ContainsDirection(origin, new BattlePosition(-1m, -1m), BattleFacing.Right), Is.True);
            Assert.That(sector.ContainsDirection(origin, new BattlePosition(1m, -1m), BattleFacing.Right), Is.False);
            Assert.That(sector.ContainsDirection(origin, new BattlePosition(1m, -1m), BattleFacing.Left), Is.True);
        }

        [Test]
        public void FixedAndFullCircleSectorsRemainDistinct()
        {
            var fixedSector = new WeaponAimSector(90m, 0m);
            var fullSector = new WeaponAimSector(0m, 180m);
            var origin = new BattlePosition(0m, 0m);
            Assert.That(fixedSector.ContainsDirection(origin, new BattlePosition(0m, 1m), BattleFacing.Right), Is.True);
            Assert.That(fixedSector.ContainsDirection(origin, new BattlePosition(1m, 1m), BattleFacing.Right), Is.False);
            Assert.That(fullSector.ContainsDirection(origin, new BattlePosition(-1m, 0m), BattleFacing.Right), Is.True);
            Assert.That(fullSector.ContainsDirection(origin, origin, BattleFacing.Right), Is.False);
        }

        [Test]
        public void DirectionHandlesExtremeCoordinates()
        {
            var sector = new WeaponAimSector(0m, 0m);
            Assert.That(sector.ContainsDirection(new BattlePosition(decimal.MinValue, 0m),
                new BattlePosition(decimal.MaxValue, 0m), BattleFacing.Right), Is.True);
            Assert.That(sector.ContainsDirection(new BattlePosition(decimal.MaxValue - 1m, 0m),
                new BattlePosition(decimal.MaxValue, 0m), BattleFacing.Right), Is.True);
        }
    }
}
