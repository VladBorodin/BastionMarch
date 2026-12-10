using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleArmorContactGeometryQueryTests
    {
        private static BattleParticipant Participant(BattleFacing facing = BattleFacing.Right, Bastion bastion = null) =>
            BattleParticipant.FromBastion(bastion ?? new Bastion("Hull", 2, 1), Guid.NewGuid(),
                new BattlePosition(100m, 20m), new BattleGeometry(40m, 10m, facing));

        private static BastionHullFace Face(int x, GridDirection direction) =>
            new BastionHullFace(new GridPosition(x, 0), direction);

        [TestCase(BattleFacing.Right, false)]
        [TestCase(BattleFacing.Right, true)]
        [TestCase(BattleFacing.Left, false)]
        [TestCase(BattleFacing.Left, true)]
        public void MirroredRoofRetainsLocalOffsetAndReversedContactRetainsAngle(BattleFacing facing, bool reverse)
        {
            var participant = Participant(facing);
            decimal x = facing == BattleFacing.Right ? 85m : 115m;
            var a = new BattlePosition(x - 5m, 35m);
            var b = new BattlePosition(x + 5m, 25m);
            var result = BattleArmorContactGeometryQuery.AssessExterior(participant, Face(0, GridDirection.Up),
                reverse ? b : a, reverse ? a : b);
            Assert.That(result.Status, Is.EqualTo(BattleArmorContactGeometryStatus.Resolved));
            Assert.That(result.LocalOffset, Is.EqualTo(0.25m));
            Assert.That(result.ExteriorDirection, Is.EqualTo(reverse ? ArmorExteriorContactDirection.Outward : ArmorExteriorContactDirection.Inward));
            Assert.That(result.AngleFromNormalDegrees.Value, Is.EqualTo(45d).Within(1e-10));
            Assert.That(result.Contact.Value.EntryPoint, Is.EqualTo(new BattlePosition(x, 30m)));
        }

        [TestCase(BattleFacing.Right, GridDirection.Left, false)]
        [TestCase(BattleFacing.Right, GridDirection.Right, false)]
        [TestCase(BattleFacing.Left, GridDirection.Left, false)]
        [TestCase(BattleFacing.Left, GridDirection.Right, true)]
        public void SideNormalUsesFacing(BattleFacing facing, GridDirection direction, bool reverse)
        {
            var participant = Participant(facing);
            bool worldLeft = (facing == BattleFacing.Right) == (direction == GridDirection.Left);
            decimal x = worldLeft ? 80m : 120m;
            var a = new BattlePosition(x + (worldLeft ? -5m : 5m), 24m);
            var b = new BattlePosition(x + (worldLeft ? 5m : -5m), 24m);
            var result = BattleArmorContactGeometryQuery.AssessExterior(participant,
                Face(direction == GridDirection.Left ? 0 : 1, direction), reverse ? b : a, reverse ? a : b);
            Assert.That(result.Status, Is.EqualTo(BattleArmorContactGeometryStatus.Resolved));
            Assert.That(result.LocalOffset, Is.EqualTo(0.4m));
            Assert.That(result.ExteriorDirection, Is.EqualTo(reverse ? ArmorExteriorContactDirection.Outward : ArmorExteriorContactDirection.Inward));
            Assert.That(result.AngleFromNormalDegrees, Is.Zero);
        }

        [Test]
        public void PartitionIsSymmetricAndUsesWorldScale()
        {
            var participant = Participant();
            var edge = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0));
            var a = new BattlePosition(90m, 22m);
            var b = new BattlePosition(110m, 28m);
            foreach (bool reverse in new[] { false, true })
            {
                var result = BattleArmorContactGeometryQuery.AssessPartition(participant, edge,
                    reverse ? b : a, reverse ? a : b);
                Assert.That(result.Status, Is.EqualTo(BattleArmorContactGeometryStatus.Resolved));
                Assert.That(result.ExteriorDirection, Is.Null);
                Assert.That(result.LocalOffset, Is.EqualTo(0.5m));
                Assert.That(result.AngleFromNormalDegrees.Value, Is.EqualTo(Math.Atan2(6d, 20d) * 180d / Math.PI).Within(1e-10));
            }
        }

        [TestCase(85, 35, 85, 30, BattleArmorContactGeometryStatus.NonCrossingContact)]
        [TestCase(80, 35, 80, 25, BattleArmorContactGeometryStatus.NonCrossingContact)]
        [TestCase(85, 30, 95, 30, BattleArmorContactGeometryStatus.NonCrossingContact)]
        [TestCase(85, 30, 85, 30, BattleArmorContactGeometryStatus.NonCrossingContact)]
        [TestCase(85, 35, 85, 34, BattleArmorContactGeometryStatus.NoContact)]
        public void OnlyStrictCrossingsResolveGeometry(int ax, int ay, int bx, int by, BattleArmorContactGeometryStatus expected)
        {
            var result = BattleArmorContactGeometryQuery.AssessExterior(Participant(), Face(0, GridDirection.Up),
                new BattlePosition(ax, ay), new BattlePosition(bx, by));
            Assert.That(result.Status, Is.EqualTo(expected));
            Assert.That(result.LocalOffset, Is.Null);
            Assert.That(result.ExteriorDirection, Is.Null);
            Assert.That(result.AngleFromNormalDegrees, Is.Null);
        }

        [Test]
        public void NonexistentBoundariesDoNotResolve()
        {
            var participant = Participant();
            var a = new BattlePosition(90m, 25m);
            var b = new BattlePosition(110m, 25m);
            Assert.That(BattleArmorContactGeometryQuery.AssessExterior(participant, Face(0, GridDirection.Right), a, b).Status,
                Is.EqualTo(BattleArmorContactGeometryStatus.BoundaryUnavailable));
            Assert.That(BattleArmorContactGeometryQuery.AssessPartition(participant, default, a, b).Status,
                Is.EqualTo(BattleArmorContactGeometryStatus.BoundaryUnavailable));
        }

        [Test]
        public void MultiCellModuleHidesItsInternalBoundary()
        {
            var bastion = new Bastion("Hull", 2, 2);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.LargeMachineRoom);
            Assert.That(bastion.TryInstallModule(definition, new GridPosition(0, 0)).IsSuccess, Is.True);
            var result = BattleArmorContactGeometryQuery.AssessPartition(Participant(bastion: bastion),
                new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0)),
                new BattlePosition(90m, 22m), new BattlePosition(110m, 22m));
            Assert.That(result.Status, Is.EqualTo(BattleArmorContactGeometryStatus.BoundaryUnavailable));
        }

        [Test]
        public void InvalidParticipantIsRejected()
        {
            Assert.Throws<ArgumentNullException>(() => BattleArmorContactGeometryQuery.AssessExterior(null, default, default, default));
            var participant = new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Unknown", default);
            Assert.Throws<ArgumentException>(() => BattleArmorContactGeometryQuery.AssessPartition(participant, default, default, default));
        }
    }
}
