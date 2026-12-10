using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleArmorBoundaryContactQueryTests
    {
        private static ArmorLayerDefinition Armor(string id, long resistance) =>
            new ArmorLayerDefinition(id, 100L, resistance, resistance, 1);
        private static BastionHullFace Roof => new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
        private static BattleParticipant Participant(Bastion bastion) => BattleParticipant.FromBastion(bastion,
            Guid.NewGuid(), new BattlePosition(100m, 20m), new BattleGeometry(40m, 10m, BattleFacing.Left));

        [TestCase(false, ArmorBoundaryLayerKind.AdditionalPlate, 45L)]
        [TestCase(true, ArmorBoundaryLayerKind.BaseHull, 75L)]
        public void MirroredExteriorUsesResolvedAngleAndDirection(bool reverse, ArmorBoundaryLayerKind first, long absorbed)
        {
            var bastion = new Bastion("Hull", 2, 1);
            Assert.That(bastion.TryConfigureBaseArmor(Armor("base", 50L)), Is.True);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Roof, Armor("plate", 30L)), Is.True);
            var participant = Participant(bastion);
            var a = new BattlePosition(110m, 35m);
            var b = new BattlePosition(120m, 25m);
            var profile = new ArmorIncidenceProfile(ArmorDirectedImpactKind.Kinetic, 40d, 150);
            var result = BattleArmorBoundaryContactQuery.AssessExterior(participant, Roof,
                reverse ? b : a, reverse ? a : b, ArmorDirectedImpactKind.Kinetic, 130L, profile);
            Assert.That(result.IsResolved, Is.True);
            Assert.That(result.ParticipantId, Is.EqualTo(participant.Id));
            Assert.That(result.ExteriorFace, Is.EqualTo(Roof));
            Assert.That(result.Geometry.LocalOffset, Is.EqualTo(0.25m));
            Assert.That(result.Protection.Incidence.AngleFromNormalDegrees, Is.EqualTo(45d).Within(1e-10));
            Assert.That(result.Protection.Contacts[0].LayerKind, Is.EqualTo(first));
            Assert.That(result.Protection.Contacts[0].Contact.AbsorbedUnits, Is.EqualTo(absorbed));
            Assert.That(result.Protection.Contacts[1].Contact.IncomingUnits, Is.EqualTo(130L - absorbed));
            Assert.That(result.ResidualUnits, Is.EqualTo(10L));
            Assert.That(bastion.TryGetBaseArmor(Roof, out var armor), Is.True);
            Assert.That(armor.IsIntact, Is.True);
            Assert.That(bastion.TryGetAdditionalArmorPlate(Roof, out var plate), Is.True);
            Assert.That(plate.IsIntact, Is.True);
        }

        [Test]
        public void PartitionUsesThermalContextWithoutExteriorDirectionAndLegacyRemainsNeutral()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var edge = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0));
            Assert.That(bastion.TryConfigurePartitionArmor(Armor("partition", 30L)), Is.True);
            var participant = Participant(bastion);
            var a = new BattlePosition(96m, 21m);
            var b = new BattlePosition(104m, 29m);
            var profile = new ArmorIncidenceProfile(ArmorDirectedImpactKind.Thermal, 40d, 200);
            var result = BattleArmorBoundaryContactQuery.AssessPartition(participant, edge, a, b,
                ArmorDirectedImpactKind.Thermal, 100L, profile);
            Assert.That(result.IsResolved, Is.True);
            Assert.That(result.Partition, Is.EqualTo(edge));
            Assert.That(result.Geometry.ExteriorDirection, Is.Null);
            Assert.That(result.ResidualUnits, Is.EqualTo(40L));
            var legacy = BattleArmorBoundaryContactQuery.AssessPartition(participant, edge, a, b,
                ArmorDirectedImpactKind.Thermal, 100L);
            Assert.That(legacy.Protection.Incidence, Is.Null);
            Assert.That(legacy.ResidualUnits, Is.EqualTo(70L));
        }

        [Test]
        public void GeometryAndProtectionFailuresRemainDistinctAndDoNotYieldResidual()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var participant = Participant(bastion);
            var a = new BattlePosition(115m, 35m);
            var b = new BattlePosition(115m, 25m);
            var profile = new ArmorIncidenceProfile(ArmorDirectedImpactKind.Kinetic, 40d, 150);
            var touch = BattleArmorBoundaryContactQuery.AssessExterior(participant, Roof, a,
                new BattlePosition(115m, 30m), ArmorDirectedImpactKind.Kinetic, 100L, profile);
            Assert.That(touch.Geometry.Status, Is.EqualTo(BattleArmorContactGeometryStatus.NonCrossingContact));
            Assert.That(touch.Protection, Is.Null);
            Assert.That(touch.ResidualUnits, Is.Null);
            var unconfigured = BattleArmorBoundaryContactQuery.AssessExterior(participant, Roof, a, b,
                ArmorDirectedImpactKind.Kinetic, 100L, profile);
            Assert.That(unconfigured.Geometry.Status, Is.EqualTo(BattleArmorContactGeometryStatus.Resolved));
            Assert.That(unconfigured.Protection.Status, Is.EqualTo(ArmorBoundaryContactStatus.BaseLayerNotConfigured));
            Assert.That(unconfigured.ResidualUnits, Is.Null);
            Assert.That(bastion.TryConfigureBaseArmor(Armor("base", 50L)), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(new BastionExteriorOpening(Guid.NewGuid(), Roof,
                BastionExteriorOpeningType.Hatch, 0.2m, 0.4m)), Is.True);
            var opening = BattleArmorBoundaryContactQuery.AssessExterior(participant, Roof, a, b,
                ArmorDirectedImpactKind.Kinetic, 100L, profile);
            Assert.That(opening.Geometry.LocalOffset, Is.EqualTo(0.25m));
            Assert.That(opening.Protection.Status, Is.EqualTo(ArmorBoundaryContactStatus.OpeningRequiresResolution));
            Assert.That(opening.IsResolved, Is.False);
            Assert.That(opening.ResidualUnits, Is.Null);
        }

        [Test]
        public void InvalidImpactCannotHideBehindUnresolvedGeometry()
        {
            var participant = Participant(new Bastion("Hull", 2, 1));
            var profile = new ArmorIncidenceProfile(ArmorDirectedImpactKind.Thermal, 40d, 150);
            Assert.Throws<ArgumentException>(() => BattleArmorBoundaryContactQuery.AssessExterior(participant,
                Roof, default, default, ArmorDirectedImpactKind.Kinetic, 100L, profile));
            Assert.Throws<ArgumentOutOfRangeException>(() => BattleArmorBoundaryContactQuery.AssessPartition(participant,
                default, default, default, ArmorDirectedImpactKind.Thermal, -1L, profile));
        }
    }
}
