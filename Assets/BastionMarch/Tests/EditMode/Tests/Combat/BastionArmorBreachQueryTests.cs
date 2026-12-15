using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BastionArmorBreachQueryTests
    {
        private static ArmorLayerDefinition Armor(string id, long integrity, long resistance) =>
            new ArmorLayerDefinition(id, integrity, resistance, resistance, 1);
        private static BastionHullFace Roof => new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);

        [Test]
        public void DestroyingLastLayerCanStopCurrentImpactButLaterContactPasses()
        {
            var bastion = new Bastion("Hull", 2, 1);
            Assert.That(bastion.TryConfigureBaseArmor(Armor("base", 50L, 50L)), Is.True);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Roof, Armor("plate", 30L, 30L)), Is.True);
            var participant = BattleParticipant.FromBastion(bastion, Guid.NewGuid(),
                new BattlePosition(100m, 20m), new BattleGeometry(40m, 10m, BattleFacing.Left));
            var outside = new BattlePosition(115m, 35m);
            var inside = new BattlePosition(115m, 25m);
            var initial = BastionArmorBreachQuery.AssessExterior(bastion, Roof);
            Assert.That(initial.Status, Is.EqualTo(BastionArmorBreachStatus.Intact));
            var first = BattleArmorBoundaryDamageResolver.ResolveExterior(participant, Roof, outside, inside,
                ArmorDirectedImpactKind.Thermal, 30L);
            Assert.That(first.ResidualUnits, Is.Zero);
            var damaged = BastionArmorBreachQuery.AssessExterior(bastion, Roof);
            Assert.That(damaged.Status, Is.EqualTo(BastionArmorBreachStatus.Damaged));
            Assert.That(damaged.AdditionalLayer.IsDestroyed, Is.True);
            Assert.That(damaged.BaseLayer.IsIntact, Is.True);
            var second = BattleArmorBoundaryDamageResolver.ResolveExterior(participant, Roof, outside, inside,
                ArmorDirectedImpactKind.Thermal, 50L);
            Assert.That(second.ResidualUnits, Is.Zero);
            var breached = BastionArmorBreachQuery.AssessExterior(bastion, Roof);
            Assert.That(breached.IsBreached, Is.True);
            Assert.That(breached.BastionId, Is.EqualTo(bastion.Id));
            Assert.That(breached.ExteriorFace, Is.EqualTo(Roof));
            Assert.That(initial.Status, Is.EqualTo(BastionArmorBreachStatus.Intact));
            Assert.That(damaged.BaseLayer.IsIntact, Is.True);
            var third = BattleArmorBoundaryDamageResolver.ResolveExterior(participant, Roof, outside, inside,
                ArmorDirectedImpactKind.Thermal, 10L);
            Assert.That(third.ResidualUnits, Is.EqualTo(10L));
            var other = new BastionHullFace(new GridPosition(1, 0), GridDirection.Up);
            Assert.That(BastionArmorBreachQuery.AssessExterior(bastion, other).Status,
                Is.EqualTo(BastionArmorBreachStatus.Intact));
        }

        [Test]
        public void RemainingAdditionalPlatePreventsFullArmorBreach()
        {
            var bastion = new Bastion("Hull", 1, 1);
            Assert.That(bastion.TryConfigureBaseArmor(Armor("base", 50L, 50L)), Is.True);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Roof, Armor("plate", 30L, 30L)), Is.True);
            Assert.That(bastion.TryApplyBaseArmorDamage(Roof, 50L, out _), Is.True);
            var state = BastionArmorBreachQuery.AssessExterior(bastion, Roof);
            Assert.That(state.Status, Is.EqualTo(BastionArmorBreachStatus.Damaged));
            Assert.That(state.BaseLayer.IsDestroyed, Is.True);
            Assert.That(state.AdditionalLayer.IsIntact, Is.True);
        }

        [Test]
        public void HiddenPartitionDoesNotExposeBreachAndReappearsWithHistory()
        {
            var bastion = new Bastion("Hull", 2, 2);
            var edge = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0));
            Assert.That(bastion.TryConfigurePartitionArmor(Armor("base", 30L, 30L)), Is.True);
            Assert.That(bastion.TryInstallPartitionReinforcement(edge, Armor("reinforcement", 20L, 20L)), Is.True);
            Assert.That(bastion.TryApplyPartitionArmorDamage(edge, 30L, out _), Is.True);
            Assert.That(BastionArmorBreachQuery.AssessPartition(bastion, edge).IsBreached, Is.False);
            Assert.That(bastion.TryApplyPartitionReinforcementDamage(edge, 20L, out _), Is.True);
            var reverse = new GridBoundarySegment(edge.CellB, edge.CellA);
            Assert.That(BastionArmorBreachQuery.AssessPartition(bastion, reverse).IsBreached, Is.True);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.LargeMachineRoom);
            var placed = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placed.IsSuccess, Is.True);
            Assert.That(BastionArmorBreachQuery.AssessPartition(bastion, edge).Status,
                Is.EqualTo(BastionArmorBreachStatus.BoundaryUnavailable));
            Assert.That(bastion.TryRemoveModule(placed.Module.Id, out _), Is.True);
            Assert.That(BastionArmorBreachQuery.AssessPartition(bastion, edge).IsBreached, Is.True);
        }

        [Test]
        public void EmergencySealKeepsArmorBreachAndDoesNotAffectOtherFaces()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var other = new BastionHullFace(new GridPosition(1, 0), GridDirection.Up);
            Assert.That(bastion.TryConfigureBaseArmor(Armor("base", 50L, 50L)), Is.True);
            Assert.That(bastion.TryApplyBaseArmorDamage(Roof, 50L, out _), Is.True);
            var before = BastionArmorBreachQuery.AssessExterior(bastion, Roof);
            Assert.That(bastion.TryInstallEmergencySeal(Roof, 12L, out var seal), Is.True);
            var after = BastionArmorBreachQuery.AssessExterior(bastion, Roof);
            Assert.That(after.IsBreached && after.IsEmergencySealed, Is.True);
            Assert.That(after.BaseLayer.IsDestroyed, Is.True);
            Assert.That(after.EmergencySeal, Is.SameAs(seal));
            Assert.That(before.EmergencySeal, Is.Null);
            Assert.That(bastion.TryGetEmergencySeal(other, out _), Is.False);
            Assert.That(BastionArmorBreachQuery.AssessExterior(bastion, other).Status,
                Is.EqualTo(BastionArmorBreachStatus.Intact));
            var participant = BattleParticipant.FromBastion(bastion, Guid.NewGuid(),
                new BattlePosition(100m, 20m), new BattleGeometry(40m, 10m, BattleFacing.Left));
            var contact = BattleArmorBoundaryContactQuery.AssessExterior(participant, Roof,
                new BattlePosition(115m, 35m), new BattlePosition(115m, 25m),
                ArmorDirectedImpactKind.Kinetic, 20L);
            Assert.That(contact.ResidualUnits, Is.EqualTo(20L));
            Assert.That(seal.CurrentIntegrity, Is.EqualTo(12L));
        }

        [Test]
        public void EmergencySealDamagePreservesOldSnapshotsAndRequiresNewRepairAfterDestruction()
        {
            var bastion = new Bastion("Hull", 1, 1);
            Assert.That(bastion.TryConfigureBaseArmor(Armor("base", 50L, 50L)), Is.True);
            Assert.That(bastion.TryApplyBaseArmorDamage(Roof, 50L, out _), Is.True);
            Assert.That(bastion.TryInstallEmergencySeal(Roof, 12L, out var initial), Is.True);
            Assert.That(bastion.TryApplyEmergencySealDamage(Roof, 3L, out var damaged), Is.True);
            Assert.That(damaged.CurrentIntegrity, Is.EqualTo(9L));
            Assert.That(bastion.TryInstallEmergencySeal(Roof, 20L, out _), Is.False);
            Assert.That(bastion.TryApplyEmergencySealDamage(Roof, long.MaxValue, out var destroyed), Is.True);
            Assert.That(destroyed.CurrentIntegrity, Is.Zero);
            var breach = BastionArmorBreachQuery.AssessExterior(bastion, Roof);
            Assert.That(breach.IsBreached, Is.True);
            Assert.That(breach.IsEmergencySealed, Is.False);
            Assert.That(breach.EmergencySeal, Is.SameAs(destroyed));
            Assert.That(bastion.TryApplyEmergencySealDamage(Roof, 1L, out _), Is.False);
            Assert.That(bastion.TryInstallEmergencySeal(Roof, 8L, out var replacement), Is.True);
            Assert.That(replacement.CurrentIntegrity, Is.EqualTo(8L));
            Assert.That(initial.CurrentIntegrity, Is.EqualTo(12L));
            Assert.That(damaged.CurrentIntegrity, Is.EqualTo(9L));
            Assert.That(destroyed.IsDestroyed, Is.True);
        }

        [Test]
        public void EmergencySealRequiresKnownCompleteBreachWithoutDeclaredOpening()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var other = new BastionHullFace(new GridPosition(1, 0), GridDirection.Up);
            var invalid = new BastionHullFace(new GridPosition(2, 0), GridDirection.Up);
            Assert.That(bastion.TryInstallEmergencySeal(Roof, 10L, out _), Is.False);
            Assert.That(bastion.TryConfigureBaseArmor(Armor("base", 50L, 50L)), Is.True);
            Assert.That(bastion.TryInstallEmergencySeal(Roof, 10L, out _), Is.False);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Roof, Armor("plate", 20L, 20L)), Is.True);
            Assert.That(bastion.TryApplyBaseArmorDamage(Roof, 50L, out _), Is.True);
            Assert.That(bastion.TryInstallEmergencySeal(Roof, 10L, out _), Is.False);
            Assert.That(bastion.TryApplyAdditionalArmorDamage(Roof, 20L, out _), Is.True);
            Assert.That(bastion.TryInstallEmergencySeal(Roof, 10L, out _), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(new BastionExteriorOpening(Guid.NewGuid(), other,
                BastionExteriorOpeningType.Hatch, 0.2m, 0.4m)), Is.True);
            Assert.That(bastion.TryApplyBaseArmorDamage(other, 50L, out _), Is.True);
            Assert.That(bastion.TryInstallEmergencySeal(other, 10L, out _), Is.False);
            Assert.That(bastion.TryInstallEmergencySeal(invalid, 10L, out _), Is.False);
            Assert.Throws<ArgumentOutOfRangeException>(() => bastion.TryInstallEmergencySeal(Roof, 0L, out _));
            Assert.Throws<ArgumentOutOfRangeException>(() => bastion.TryApplyEmergencySealDamage(Roof, -1L, out _));
            Assert.That(bastion.TryApplyEmergencySealDamage(other, 1L, out _), Is.False);
        }

        [Test]
        public void ActiveEmergencySealCannotBeCoveredByNewPlateOrOpening()
        {
            var bastion = new Bastion("Hull", 1, 1);
            Assert.That(bastion.TryConfigureBaseArmor(Armor("base", 50L, 50L)), Is.True);
            Assert.That(bastion.TryApplyBaseArmorDamage(Roof, 50L, out _), Is.True);
            Assert.That(bastion.TryInstallEmergencySeal(Roof, 10L, out _), Is.True);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Roof, Armor("plate", 20L, 20L)), Is.False);
            Assert.That(bastion.TryInstallExteriorOpening(new BastionExteriorOpening(Guid.NewGuid(), Roof,
                BastionExteriorOpeningType.Hatch, 0.2m, 0.4m)), Is.False);
            Assert.That(BastionArmorBreachQuery.AssessExterior(bastion, Roof).IsEmergencySealed, Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DestroyedSealAllowsConstructionWithoutResettingArmorHistory(bool installOpening)
        {
            var bastion = new Bastion("Hull", 1, 1);
            Assert.That(bastion.TryConfigureBaseArmor(Armor("base", 50L, 50L)), Is.True);
            Assert.That(bastion.TryApplyBaseArmorDamage(Roof, 50L, out var baseDamage), Is.True);
            Assert.That(bastion.TryInstallEmergencySeal(Roof, 10L, out var seal), Is.True);
            var sealedBreach = BastionArmorBreachQuery.AssessExterior(bastion, Roof);
            var opening = new BastionExteriorOpening(Guid.NewGuid(), Roof,
                BastionExteriorOpeningType.Hatch, 0.2m, 0.4m);
            var plate = Armor("plate", 20L, 20L);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Roof, plate), Is.False);
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.False);
            Assert.That(bastion.TryApplyEmergencySealDamage(Roof, 10L, out var destroyed), Is.True);
            Assert.That(destroyed.IsDestroyed, Is.True);
            if (installOpening)
            {
                Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);
                Assert.That(bastion.TryInstallAdditionalArmorPlate(Roof, plate), Is.False);
                Assert.That(bastion.TryRemoveExteriorOpening(opening.Id, out var removed), Is.True);
                Assert.That(removed, Is.SameAs(opening));
            }
            else
            {
                Assert.That(bastion.TryInstallAdditionalArmorPlate(Roof, plate), Is.True);
                Assert.That(bastion.TryInstallExteriorOpening(opening), Is.False);
                Assert.That(bastion.TryRemoveAdditionalArmorPlate(Roof, out var removed), Is.True);
                Assert.That(removed.Definition, Is.SameAs(plate));
            }
            Assert.That(bastion.TryGetBaseArmor(Roof, out var retained), Is.True);
            Assert.That(retained, Is.SameAs(baseDamage));
            Assert.That(bastion.TryGetEmergencySeal(Roof, out var retainedSeal), Is.True);
            Assert.That(retainedSeal, Is.SameAs(destroyed));
            Assert.That(sealedBreach.IsEmergencySealed, Is.True);
            Assert.That(seal.CurrentIntegrity, Is.EqualTo(10L));
            Assert.That(BastionArmorBreachQuery.AssessExterior(bastion, Roof).IsEmergencySealed, Is.False);
            Assert.That(bastion.TryInstallEmergencySeal(Roof, 15L, out var replacement), Is.True);
            Assert.That(replacement.CurrentIntegrity, Is.EqualTo(15L));
            Assert.That(bastion.TryGetBaseArmor(Roof, out retained), Is.True);
            Assert.That(retained, Is.SameAs(baseDamage));
        }

        [TestCase(ArmorDirectedImpactKind.Kinetic, false)]
        [TestCase(ArmorDirectedImpactKind.Thermal, false)]
        [TestCase(ArmorDirectedImpactKind.Kinetic, true)]
        [TestCase(ArmorDirectedImpactKind.Thermal, true)]
        public void DirectedContactDamagesSealWithoutAbsorbingImpact(ArmorDirectedImpactKind kind, bool outward)
        {
            var bastion = new Bastion("Hull", 2, 1);
            Assert.That(bastion.TryConfigureBaseArmor(Armor("base", 50L, 50L)), Is.True);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Roof, Armor("plate", 20L, 20L)), Is.True);
            Assert.That(bastion.TryApplyBaseArmorDamage(Roof, 50L, out _), Is.True);
            Assert.That(bastion.TryApplyAdditionalArmorDamage(Roof, 20L, out _), Is.True);
            Assert.That(bastion.TryInstallEmergencySeal(Roof, 12L, out var initial), Is.True);
            var participant = BattleParticipant.FromBastion(bastion, Guid.NewGuid(),
                new BattlePosition(100m, 20m), new BattleGeometry(40m, 10m, BattleFacing.Left));
            var outside = new BattlePosition(115m, 35m);
            var inside = new BattlePosition(115m, 25m);
            var start = outward ? inside : outside;
            var end = outward ? outside : inside;

            var preview = BattleArmorBoundaryContactQuery.AssessExterior(participant, Roof, start, end, kind, 5L);
            Assert.That(preview.IsResolved, Is.True);
            Assert.That(preview.ResidualUnits, Is.EqualTo(5L));
            Assert.That(preview.Protection.AbsorbedUnits, Is.Zero);
            Assert.That(preview.Protection.Contacts.Count, Is.EqualTo(2));
            var sealPreview = preview.Protection.EmergencySealContact;
            Assert.That(sealPreview.Before, Is.SameAs(initial));
            Assert.That(sealPreview.IntegrityLoss, Is.EqualTo(5L));
            Assert.That(sealPreview.After.CurrentIntegrity, Is.EqualTo(7L));
            Assert.That(bastion.TryGetEmergencySeal(Roof, out var unchanged), Is.True);
            Assert.That(unchanged, Is.SameAs(initial));

            var first = BattleArmorBoundaryDamageResolver.ResolveExterior(participant, Roof, start, end, kind, 5L);
            Assert.That(first.ResidualUnits, Is.EqualTo(5L));
            Assert.That(bastion.TryGetEmergencySeal(Roof, out var damaged), Is.True);
            Assert.That(damaged.CurrentIntegrity, Is.EqualTo(7L));
            Assert.That(BastionArmorBreachQuery.AssessExterior(bastion, Roof).IsEmergencySealed, Is.True);

            var second = BattleArmorBoundaryDamageResolver.ResolveExterior(participant, Roof, start, end, kind, 20L);
            Assert.That(second.ResidualUnits, Is.EqualTo(20L));
            Assert.That(second.Protection.EmergencySealContact.Before, Is.SameAs(damaged));
            Assert.That(second.Protection.EmergencySealContact.IntegrityLoss, Is.EqualTo(7L));
            Assert.That(second.Protection.EmergencySealContact.After.IsDestroyed, Is.True);
            var breach = BastionArmorBreachQuery.AssessExterior(bastion, Roof);
            Assert.That(breach.IsBreached, Is.True);
            Assert.That(breach.IsEmergencySealed, Is.False);
            Assert.That(breach.BaseLayer.IsDestroyed && breach.AdditionalLayer.IsDestroyed, Is.True);
            Assert.That(breach.EmergencySeal.IsDestroyed, Is.True);
            Assert.That(initial.CurrentIntegrity, Is.EqualTo(12L));
            Assert.That(sealPreview.After.CurrentIntegrity, Is.EqualTo(7L));

            var later = BattleArmorBoundaryDamageResolver.ResolveExterior(participant, Roof, start, end, kind, 10L);
            Assert.That(later.ResidualUnits, Is.EqualTo(10L));
            Assert.That(later.Protection.EmergencySealContact, Is.Null);
            Assert.That(bastion.TryGetEmergencySeal(Roof, out var destroyed), Is.True);
            Assert.That(destroyed, Is.SameAs(breach.EmergencySeal));
        }

        [Test]
        public void ZeroUnresolvedAndOtherFaceContactsLeaveSealUntouched()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var other = new BastionHullFace(new GridPosition(1, 0), GridDirection.Up);
            Assert.That(bastion.TryConfigureBaseArmor(Armor("base", 50L, 50L)), Is.True);
            Assert.That(bastion.TryApplyBaseArmorDamage(Roof, 50L, out _), Is.True);
            Assert.That(bastion.TryInstallEmergencySeal(Roof, 12L, out var seal), Is.True);
            var participant = BattleParticipant.FromBastion(bastion, Guid.NewGuid(),
                new BattlePosition(100m, 20m), new BattleGeometry(40m, 10m, BattleFacing.Left));
            var outside = new BattlePosition(115m, 35m);
            var inside = new BattlePosition(115m, 25m);
            var zero = BattleArmorBoundaryDamageResolver.ResolveExterior(participant, Roof, outside, inside,
                ArmorDirectedImpactKind.Kinetic, 0L);
            Assert.That(zero.IsResolved, Is.True);
            Assert.That(zero.Protection.EmergencySealContact, Is.Null);
            var miss = BattleArmorBoundaryDamageResolver.ResolveExterior(participant, Roof, outside,
                new BattlePosition(115m, 36m), ArmorDirectedImpactKind.Thermal, 20L);
            Assert.That(miss.IsResolved, Is.False);
            var edge = ArmorBoundaryContactCalculator.AssessExterior(bastion, Roof, 0m,
                ArmorExteriorContactDirection.Inward, ArmorDirectedImpactKind.Kinetic, 20L);
            Assert.That(edge.Status, Is.EqualTo(ArmorBoundaryContactStatus.EdgeContactRequiresResolution));
            Assert.That(edge.EmergencySealContact, Is.Null);
            var otherContact = ArmorBoundaryContactCalculator.AssessExterior(bastion, other, 0.5m,
                ArmorExteriorContactDirection.Inward, ArmorDirectedImpactKind.Kinetic, 20L);
            Assert.That(otherContact.ResidualUnits, Is.Zero);
            Assert.That(otherContact.EmergencySealContact, Is.Null);
            Assert.That(bastion.TryGetEmergencySeal(Roof, out var unchanged), Is.True);
            Assert.That(unchanged, Is.SameAs(seal));
        }

        [Test]
        public void MissingBaseOrDeclaredOpeningDoesNotInventBreach()
        {
            var bastion = new Bastion("Hull", 1, 1);
            Assert.That(bastion.TryInstallExteriorOpening(new BastionExteriorOpening(Guid.NewGuid(), Roof,
                BastionExteriorOpeningType.Hatch, 0.2m, 0.4m)), Is.True);
            var unknown = BastionArmorBreachQuery.AssessExterior(bastion, Roof);
            Assert.That(unknown.Status, Is.EqualTo(BastionArmorBreachStatus.BaseLayerNotConfigured));
            Assert.That(unknown.HasOpening, Is.True);
            Assert.That(unknown.IsBreached, Is.False);
            Assert.That(bastion.TryConfigureBaseArmor(Armor("base", 30L, 30L)), Is.True);
            var intact = BastionArmorBreachQuery.AssessExterior(bastion, Roof);
            Assert.That(intact.Status, Is.EqualTo(BastionArmorBreachStatus.Intact));
            Assert.That(intact.HasOpening, Is.True);
            var invalid = new BastionHullFace(new GridPosition(1, 0), GridDirection.Up);
            Assert.That(BastionArmorBreachQuery.AssessExterior(bastion, invalid).Status,
                Is.EqualTo(BastionArmorBreachStatus.BoundaryUnavailable));
        }
    }
}
