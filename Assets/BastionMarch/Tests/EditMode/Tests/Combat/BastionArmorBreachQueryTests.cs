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
