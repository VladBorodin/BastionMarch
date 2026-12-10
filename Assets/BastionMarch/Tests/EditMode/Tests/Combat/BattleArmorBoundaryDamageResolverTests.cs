using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleArmorBoundaryDamageResolverTests
    {
        private static BastionHullFace Roof => new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
        private static BattleParticipant Participant(Bastion bastion) => BattleParticipant.FromBastion(bastion,
            Guid.NewGuid(), new BattlePosition(100m, 20m), new BattleGeometry(40m, 10m, BattleFacing.Left));
        private static ArmorLayerDefinition Armor(string id, long integrity, long resistance) =>
            new ArmorLayerDefinition(id, integrity, resistance, resistance, 1);
        private static BattlePosition Outside => new BattlePosition(115m, 35m);
        private static BattlePosition Inside => new BattlePosition(115m, 25m);

        [Test]
        public void RepeatedContactsReadCurrentArmorAndLeaveOtherFacesAndSnapshotsUnchanged()
        {
            var bastion = new Bastion("Hull", 2, 1);
            Assert.That(bastion.TryConfigureBaseArmor(Armor("base", 100L, 50L)), Is.True);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Roof, Armor("plate", 30L, 30L)), Is.True);
            var participant = Participant(bastion);
            var preview = BattleArmorBoundaryContactQuery.AssessExterior(participant, Roof, Outside, Inside,
                ArmorDirectedImpactKind.Kinetic, 80L);
            var first = BattleArmorBoundaryDamageResolver.ResolveExterior(participant, Roof, Outside, Inside,
                ArmorDirectedImpactKind.Kinetic, 80L);
            Assert.That(first.IsResolved, Is.True);
            Assert.That(first.ResidualUnits, Is.Zero);
            Assert.That(bastion.TryGetAdditionalArmorPlate(Roof, out var plate), Is.True);
            Assert.That(plate.IsDestroyed, Is.True);
            Assert.That(bastion.TryGetBaseArmor(Roof, out var armor), Is.True);
            Assert.That(armor.CurrentIntegrity, Is.EqualTo(50L));
            var second = BattleArmorBoundaryDamageResolver.ResolveExterior(participant, Roof, Outside, Inside,
                ArmorDirectedImpactKind.Kinetic, 60L);
            Assert.That(second.ResidualUnits, Is.EqualTo(10L));
            Assert.That(second.Protection.Contacts[0].Contact.Outcome,
                Is.EqualTo(ArmorDirectedContactOutcome.PassedDestroyedLayer));
            Assert.That(bastion.TryGetBaseArmor(Roof, out var destroyed), Is.True);
            Assert.That(destroyed.IsDestroyed, Is.True);
            var third = BattleArmorBoundaryDamageResolver.ResolveExterior(participant, Roof, Outside, Inside,
                ArmorDirectedImpactKind.Kinetic, 60L);
            Assert.That(third.ResidualUnits, Is.EqualTo(60L));
            Assert.That(preview.Protection.Contacts[0].Contact.Before.IsIntact, Is.True);
            Assert.That(first.Protection.Contacts[1].Contact.After.CurrentIntegrity, Is.EqualTo(50L));
            var other = new BastionHullFace(new GridPosition(1, 0), GridDirection.Up);
            Assert.That(bastion.TryGetBaseArmor(other, out var untouched), Is.True);
            Assert.That(untouched.IsIntact, Is.True);
        }

        [Test]
        public void OutwardContactStoppedByBaseDoesNotDamageOuterPlate()
        {
            var bastion = new Bastion("Hull", 2, 1);
            Assert.That(bastion.TryConfigureBaseArmor(Armor("base", 100L, 50L)), Is.True);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Roof, Armor("plate", 30L, 30L)), Is.True);
            var result = BattleArmorBoundaryDamageResolver.ResolveExterior(Participant(bastion), Roof, Inside, Outside,
                ArmorDirectedImpactKind.Thermal, 20L);
            Assert.That(result.ResidualUnits, Is.Zero);
            Assert.That(result.Protection.Contacts.Count, Is.EqualTo(1));
            Assert.That(bastion.TryGetBaseArmor(Roof, out var armor), Is.True);
            Assert.That(armor.CurrentIntegrity, Is.EqualTo(80L));
            Assert.That(bastion.TryGetAdditionalArmorPlate(Roof, out var plate), Is.True);
            Assert.That(plate.IsIntact, Is.True);
        }

        [Test]
        public void PartitionDamageUsesCanonicalBoundaryAndBothReachedLayers()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var edge = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0));
            var reverse = new GridBoundarySegment(edge.CellB, edge.CellA);
            Assert.That(bastion.TryConfigurePartitionArmor(Armor("base", 100L, 30L)), Is.True);
            Assert.That(bastion.TryInstallPartitionReinforcement(edge, Armor("reinforcement", 100L, 20L)), Is.True);
            var result = BattleArmorBoundaryDamageResolver.ResolvePartition(Participant(bastion), reverse,
                new BattlePosition(96m, 25m), new BattlePosition(104m, 25m), ArmorDirectedImpactKind.Thermal, 60L);
            Assert.That(result.IsResolved, Is.True);
            Assert.That(result.ResidualUnits, Is.EqualTo(10L));
            Assert.That(bastion.TryGetPartitionArmor(edge, out var armor), Is.True);
            Assert.That(armor.CurrentIntegrity, Is.EqualTo(70L));
            Assert.That(bastion.TryGetPartitionReinforcement(edge, out var reinforcement), Is.True);
            Assert.That(reinforcement.CurrentIntegrity, Is.EqualTo(80L));
        }

        [Test]
        public void ClosedCoverAbsorbsThenDestroyedCoverPassesWithoutDamagingHull()
        {
            var bastion = new Bastion("Hull", 2, 1);
            Assert.That(bastion.TryConfigureBaseArmor(Armor("base", 100L, 50L)), Is.True);
            var opening = new BastionExteriorOpening(Guid.NewGuid(), Roof,
                BastionExteriorOpeningType.Hatch, 0.2m, 0.4m);
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);
            Assert.That(bastion.TryConfigureExteriorOpeningProtection(opening.Id, Armor("cover", 30L, 30L), false), Is.True);
            var participant = Participant(bastion);
            var preview = BattleArmorBoundaryContactQuery.AssessExterior(participant, Roof, Outside, Inside,
                ArmorDirectedImpactKind.Kinetic, 30L);
            Assert.That(preview.Protection.OpeningProtection.Cover.IsIntact, Is.True);
            Assert.That(bastion.TryGetExteriorOpeningProtection(opening.Id, out var before), Is.True);
            Assert.That(before.Cover.IsIntact, Is.True);
            var first = BattleArmorBoundaryDamageResolver.ResolveExterior(participant, Roof, Outside, Inside,
                ArmorDirectedImpactKind.Kinetic, 30L);
            Assert.That(first.ResidualUnits, Is.Zero);
            Assert.That(first.Protection.Contacts.Count, Is.EqualTo(1));
            Assert.That(first.Protection.Contacts[0].LayerKind, Is.EqualTo(ArmorBoundaryLayerKind.ExteriorOpeningCover));
            Assert.That(bastion.TryGetExteriorOpeningProtection(opening.Id, out var destroyed), Is.True);
            Assert.That(destroyed.Status, Is.EqualTo(BastionExteriorOpeningProtectionStatus.Destroyed));
            var second = BattleArmorBoundaryDamageResolver.ResolveExterior(participant, Roof, Outside, Inside,
                ArmorDirectedImpactKind.Kinetic, 30L);
            Assert.That(second.ResidualUnits, Is.EqualTo(30L));
            Assert.That(second.Protection.Contacts, Is.Empty);
            Assert.That(bastion.TryGetBaseArmor(Roof, out var armor), Is.True);
            Assert.That(armor.IsIntact, Is.True);
            Assert.That(before.Cover.IsIntact, Is.True);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OpenOrUncoveredIntervalDoesNotRequireBaseArmor(bool hasCover)
        {
            var bastion = new Bastion("Hull", 2, 1);
            var opening = new BastionExteriorOpening(Guid.NewGuid(), Roof,
                BastionExteriorOpeningType.WeaponPort, 0.2m, 0.4m);
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);
            Assert.That(bastion.TryConfigureExteriorOpeningProtection(opening.Id,
                hasCover ? Armor("cover", 100L, 30L) : null, true), Is.True);
            var participant = Participant(bastion);
            var result = BattleArmorBoundaryDamageResolver.ResolveExterior(participant, Roof, Inside, Outside,
                ArmorDirectedImpactKind.Thermal, 40L);
            Assert.That(result.IsResolved, Is.True);
            Assert.That(result.ResidualUnits, Is.EqualTo(40L));
            Assert.That(result.Protection.Contacts, Is.Empty);
            Assert.That(result.Protection.OpeningProtection.Status, Is.EqualTo(hasCover
                ? BastionExteriorOpeningProtectionStatus.Open : BastionExteriorOpeningProtectionStatus.Uncovered));
            if (hasCover)
                Assert.That(result.Protection.OpeningProtection.Cover.IsIntact, Is.True);
            var outsideInterval = ArmorBoundaryContactCalculator.AssessExterior(bastion, Roof, 0.8m,
                ArmorExteriorContactDirection.Inward, ArmorDirectedImpactKind.Thermal, 40L);
            Assert.That(outsideInterval.Status, Is.EqualTo(ArmorBoundaryContactStatus.BaseLayerNotConfigured));
        }

        [Test]
        public void ConfiguredOpeningEndpointsRemainUnresolvedAndAdjacentHullUsesBaseArmor()
        {
            var bastion = new Bastion("Hull", 2, 1);
            Assert.That(bastion.TryConfigureBaseArmor(Armor("base", 100L, 50L)), Is.True);
            var opening = new BastionExteriorOpening(Guid.NewGuid(), Roof,
                BastionExteriorOpeningType.GarageGate, 0.2m, 0.4m);
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);
            Assert.That(bastion.TryConfigureExteriorOpeningProtection(opening.Id, null, true), Is.True);
            foreach (var offset in new[] { opening.StartOffset, opening.EndOffset })
            {
                var edge = ArmorBoundaryContactCalculator.AssessExterior(bastion, Roof, offset,
                    ArmorExteriorContactDirection.Inward, ArmorDirectedImpactKind.Kinetic, 80L);
                Assert.That(edge.Status, Is.EqualTo(ArmorBoundaryContactStatus.OpeningRequiresResolution));
                Assert.That(edge.ResidualUnits, Is.Null);
            }
            var hull = ArmorBoundaryContactCalculator.AssessExterior(bastion, Roof, 0.6m,
                ArmorExteriorContactDirection.Inward, ArmorDirectedImpactKind.Kinetic, 80L);
            Assert.That(hull.ResidualUnits, Is.EqualTo(30L));
            Assert.That(hull.Contacts[0].LayerKind, Is.EqualTo(ArmorBoundaryLayerKind.BaseHull));
            Assert.That(hull.OpeningProtection, Is.Null);
        }

        [Test]
        public void UnresolvedOpeningOrTouchDoesNotMutateArmorOrReleaseResidual()
        {
            var bastion = new Bastion("Hull", 2, 1);
            Assert.That(bastion.TryConfigureBaseArmor(Armor("base", 100L, 50L)), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(new BastionExteriorOpening(Guid.NewGuid(), Roof,
                BastionExteriorOpeningType.Hatch, 0.2m, 0.4m)), Is.True);
            var participant = Participant(bastion);
            var opening = BattleArmorBoundaryDamageResolver.ResolveExterior(participant, Roof, Outside, Inside,
                ArmorDirectedImpactKind.Kinetic, 100L);
            Assert.That(opening.Protection.Status, Is.EqualTo(ArmorBoundaryContactStatus.OpeningRequiresResolution));
            Assert.That(opening.ResidualUnits, Is.Null);
            var touch = BattleArmorBoundaryDamageResolver.ResolveExterior(participant, Roof, Outside,
                new BattlePosition(115m, 30m), ArmorDirectedImpactKind.Kinetic, 100L);
            Assert.That(touch.Protection, Is.Null);
            Assert.That(touch.ResidualUnits, Is.Null);
            Assert.That(bastion.TryGetBaseArmor(Roof, out var armor), Is.True);
            Assert.That(armor.IsIntact, Is.True);
        }
    }
}
