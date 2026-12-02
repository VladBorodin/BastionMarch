using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleGeometryTests
    {
        [Test]
        public void GeometryRequiresPositiveDimensions()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleGeometry(0m, 1m, BattleFacing.Right));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleGeometry(-1m, 1m, BattleFacing.Right));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleGeometry(1m, 0m, BattleFacing.Right));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleGeometry(1m, -1m, BattleFacing.Right));
        }

        [Test]
        public void UnsupportedFacingIsRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleGeometry(10m, 4m, (BattleFacing)99));
        }

        [Test]
        public void GeometryPreservesFractionalDimensions()
        {
            var geometry = new BattleGeometry(12.5m, 3.125m, BattleFacing.Left);
            Assert.That(geometry.Width, Is.EqualTo(12.5m));
            Assert.That(geometry.Height, Is.EqualTo(3.125m));
            Assert.That(geometry.Facing, Is.EqualTo(BattleFacing.Left));
        }

        [Test]
        public void RightFacingMapsRearAndFrontToOppositeEdges()
        {
            var participant = Create(BattleFacing.Right);
            Assert.That(participant.ToBattlePosition(new BattlePosition(0m, 0m)), Is.EqualTo(new BattlePosition(95m, 20m)));
            Assert.That(participant.ToBattlePosition(new BattlePosition(10m, 4m)), Is.EqualTo(new BattlePosition(105m, 24m)));
        }

        [Test]
        public void LeftFacingMirrorsLocalXButNotHeight()
        {
            var participant = Create(BattleFacing.Left);
            Assert.That(participant.ToBattlePosition(new BattlePosition(0m, 0m)), Is.EqualTo(new BattlePosition(105m, 20m)));
            Assert.That(participant.ToBattlePosition(new BattlePosition(10m, 4m)), Is.EqualTo(new BattlePosition(95m, 24m)));
        }

        [Test]
        public void FacingDoesNotChangeLowerCenterReference()
        {
            var localCenter = new BattlePosition(5m, 0m);
            Assert.That(Create(BattleFacing.Right).ToBattlePosition(localCenter), Is.EqualTo(new BattlePosition(100m, 20m)));
            Assert.That(Create(BattleFacing.Left).ToBattlePosition(localCenter), Is.EqualTo(new BattlePosition(100m, 20m)));
        }

        [TestCase(BattleFacing.Right)]
        [TestCase(BattleFacing.Left)]
        public void ArbitraryPointRoundTrips(BattleFacing facing)
        {
            var participant = Create(facing);
            var local = new BattlePosition(2.375m, 1.125m);
            Assert.That(participant.ToLocalPosition(participant.ToBattlePosition(local)), Is.EqualTo(local));
        }

        [Test]
        public void TranslationUsesBothAxesAndAllowsNegativeDatum()
        {
            var geometry = new BattleGeometry(10m, 4m, BattleFacing.Right);
            var origin = new BattlePosition(-20m, -3m);
            var local = new BattlePosition(2m, 1m);
            var world = geometry.ToBattlePosition(origin, local);
            Assert.That(world, Is.EqualTo(new BattlePosition(-23m, -2m)));
            Assert.That(geometry.ToLocalPosition(origin, world), Is.EqualTo(local));
        }

        [Test]
        public void EnvelopeIncludesEdgesButNotOutsidePoints()
        {
            var geometry = new BattleGeometry(10m, 4m, BattleFacing.Right);
            Assert.That(geometry.ContainsLocalPoint(new BattlePosition(0m, 0m)), Is.True);
            Assert.That(geometry.ContainsLocalPoint(new BattlePosition(10m, 4m)), Is.True);
            Assert.That(geometry.ContainsLocalPoint(new BattlePosition(-0.1m, 1m)), Is.False);
            Assert.That(geometry.ContainsLocalPoint(new BattlePosition(10.1m, 1m)), Is.False);
            Assert.That(geometry.ContainsLocalPoint(new BattlePosition(5m, -0.1m)), Is.False);
            Assert.That(geometry.ContainsLocalPoint(new BattlePosition(5m, 4.1m)), Is.False);
        }

        [TestCase(BattleFacing.Right)]
        [TestCase(BattleFacing.Left)]
        public void WorldEnvelopeDoesNotDependOnFacing(BattleFacing facing)
        {
            var participant = Create(facing);
            Assert.That(participant.ContainsBattlePoint(new BattlePosition(95m, 20m)), Is.True);
            Assert.That(participant.ContainsBattlePoint(new BattlePosition(105m, 24m)), Is.True);
            Assert.That(participant.ContainsBattlePoint(new BattlePosition(105.1m, 22m)), Is.False);
            Assert.That(participant.ContainsBattlePoint(new BattlePosition(100m, 19.9m)), Is.False);
        }

        [Test]
        public void TransformationDoesNotClampPointsOutsideEnvelope()
        {
            var participant = Create(BattleFacing.Right);
            var outside = new BattlePosition(12m, 5m);
            var world = participant.ToBattlePosition(outside);
            Assert.That(world, Is.EqualTo(new BattlePosition(107m, 25m)));
            Assert.That(participant.ToLocalPosition(world), Is.EqualTo(outside));
            Assert.That(participant.ContainsBattlePoint(world), Is.False);
        }

        [Test]
        public void StandaloneVehicleUsesSameGeometryWithoutGrid()
        {
            var participant = Create(BattleFacing.Right);
            Assert.That(participant.HasGeometry, Is.True);
            Assert.That(participant.Bastion, Is.Null);
            Assert.That(participant.Geometry.Width, Is.EqualTo(10m));
        }

        [Test]
        public void BastionGeometryIsExplicitAndIndependentOfGridDimensions()
        {
            var bastion = new Bastion("Large bastion", 2, 1);
            var geometry = new BattleGeometry(200m, 30m, BattleFacing.Left);
            var participant = BattleParticipant.FromBastion(bastion, Guid.NewGuid(), new BattlePosition(500m, 5m), geometry);
            Assert.That(participant.Id, Is.EqualTo(bastion.Id));
            Assert.That(participant.Bastion, Is.SameAs(bastion));
            Assert.That(participant.Geometry, Is.SameAs(geometry));
            Assert.That(participant.ToBattlePosition(new BattlePosition(200m, 30m)), Is.EqualTo(new BattlePosition(400m, 35m)));
        }

        [Test]
        public void LegacyParticipantHasNoInventedGeometry()
        {
            var participant = new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Legacy", default);
            Assert.That(participant.HasGeometry, Is.False);
            Assert.That(participant.Geometry, Is.Null);
            Assert.Throws<InvalidOperationException>(() => participant.ToBattlePosition(default));
            Assert.Throws<InvalidOperationException>(() => participant.ToLocalPosition(default));
            Assert.Throws<InvalidOperationException>(() => participant.ContainsBattlePoint(default));
        }

        [Test]
        public void ExplicitGeometryCannotBeNull()
        {
            Assert.Throws<ArgumentNullException>(() => new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Vehicle", default, null));
            var bastion = new Bastion("Test", 2, 1);
            Assert.Throws<ArgumentNullException>(() => BattleParticipant.FromBastion(bastion, Guid.NewGuid(), default, null));
        }

        private static BattleParticipant Create(BattleFacing facing)
        {
            var geometry = new BattleGeometry(10m, 4m, facing);
            return new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Vehicle", new BattlePosition(100m, 20m), geometry);
        }
    }
}
