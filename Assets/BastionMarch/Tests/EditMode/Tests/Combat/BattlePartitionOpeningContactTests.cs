using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattlePartitionOpeningContactTests
    {
        private static ArmorLayerDefinition Armor(string id, long integrity, long resistance) =>
            new ArmorLayerDefinition(id, integrity, resistance, resistance, 1);

        private static BattleParticipant Create(out ModulePassage passage, bool hatch = false)
        {
            var bastion = new Bastion("Hull", hatch ? 1 : 2, hatch ? 2 : 1);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var a = new GridPosition(0, 0);
            var b = hatch ? new GridPosition(0, 1) : new GridPosition(1, 0);
            var first = bastion.TryInstallModule(definition, a);
            var second = bastion.TryInstallModule(definition, b);
            Assert.That(first.IsSuccess && second.IsSuccess, Is.True);
            var installed = bastion.TryInstallPassage(first.Module.Id, second.Module.Id,
                new GridBoundarySegment(a, b), hatch ? ModulePassageType.Hatch : ModulePassageType.Door,
                ModulePassageTraversalMode.Bidirectional);
            Assert.That(installed.IsSuccess, Is.True);
            passage = installed.Passage;
            Assert.That(bastion.TryConfigurePassageProtection(passage.Id, hatch ? 0.2m : 0m, 0.6m,
                Armor("cover", 30L, 30L)), Is.True);
            return BattleParticipant.FromBastion(bastion, Guid.NewGuid(), new BattlePosition(100m, 20m),
                new BattleGeometry(hatch ? 20m : 40m, hatch ? 20m : 10m, BattleFacing.Left));
        }

        private static BattleArmorBoundaryContactAssessment Hit(BattleParticipant p, ModulePassage passage,
            decimal height, long units = 40L) => BattleArmorBoundaryDamageResolver.ResolvePartition(p,
                passage.Boundary, new BattlePosition(96m, height), new BattlePosition(104m, height),
                ArmorDirectedImpactKind.Kinetic, units);

        [Test]
        public void FloorLevelDoorTakesDamageAndUpperWallRemainsIndependent()
        {
            var p = Create(out var passage);
            var bastion = p.Bastion;
            Assert.That(bastion.TryConfigurePartitionArmor(Armor("wall", 100L, 50L)), Is.True);
            Assert.That(bastion.TryInstallPartitionReinforcement(passage.Boundary, Armor("extra", 100L, 20L)), Is.True);
            passage.SetState(ModulePassageState.Locked);
            var door = Hit(p, passage, 23m);
            Assert.That(door.Protection.Contacts.Single().LayerKind, Is.EqualTo(ArmorBoundaryLayerKind.PartitionOpeningCover));
            Assert.That(door.Protection.PartitionOpening.PassageId, Is.EqualTo(passage.Id));
            Assert.That(door.ResidualUnits, Is.EqualTo(10L));
            Assert.That(passage.State, Is.EqualTo(ModulePassageState.Destroyed));
            Assert.That(door.Protection.PartitionOpening.Cover.IsIntact, Is.True);
            Assert.That(bastion.TryGetPartitionArmor(passage.Boundary, out var wall), Is.True);
            Assert.That(wall.IsIntact, Is.True);
            Assert.That(bastion.TryGetPartitionReinforcement(passage.Boundary, out var extra), Is.True);
            Assert.That(extra.IsIntact, Is.True);
            Assert.That(Hit(p, passage, 23m).ResidualUnits, Is.EqualTo(40L));
            var above = Hit(p, passage, 28m);
            Assert.That(above.Protection.PartitionOpening, Is.Null);
            CollectionAssert.AreEqual(new[] { ArmorBoundaryLayerKind.PartitionReinforcement, ArmorBoundaryLayerKind.Partition },
                above.Protection.Contacts.Select(c => c.LayerKind));
            Assert.That(above.ResidualUnits, Is.Zero);
        }

        [Test]
        public void OpenDoorPassesEffectButBlockedOrAmbiguousContactDoesNot()
        {
            var p = Create(out var passage);
            var open = Hit(p, passage, 23m);
            Assert.That(open.ResidualUnits, Is.EqualTo(40L));
            Assert.That(open.Protection.Contacts, Is.Empty);
            passage.SetState(ModulePassageState.Blocked);
            Assert.That(Hit(p, passage, 23m).ResidualUnits, Is.Null);
            Assert.That(Hit(p, passage, 26m).ResidualUnits, Is.Null);
            Assert.That(Hit(p, passage, 28m).Protection.Status, Is.EqualTo(ArmorBoundaryContactStatus.BaseLayerNotConfigured));
            var noOffset = ArmorBoundaryContactCalculator.AssessPartition(p.Bastion, passage.Boundary,
                ArmorDirectedImpactKind.Kinetic, 40L);
            Assert.That(noOffset.ResidualUnits, Is.Null);
            Assert.That(passage.Cover.IsIntact, Is.True);
        }

        [Test]
        public void MirroredHorizontalHatchUsesLocalOffsetRatherThanWorldXOrder()
        {
            var p = Create(out var passage, hatch: true);
            passage.SetState(ModulePassageState.Closed);
            // Facing Left: world x=102 maps to local offset 0.4.
            var result = BattleArmorBoundaryDamageResolver.ResolvePartition(p, passage.Boundary,
                new BattlePosition(102m, 26m), new BattlePosition(102m, 34m), ArmorDirectedImpactKind.Thermal, 20L);
            Assert.That(result.Geometry.LocalOffset, Is.EqualTo(0.4m));
            Assert.That(result.Protection.Contacts.Single().LayerKind, Is.EqualTo(ArmorBoundaryLayerKind.PartitionOpeningCover));
            Assert.That(result.ResidualUnits, Is.Zero);
            Assert.That(passage.Cover.CurrentIntegrity, Is.EqualTo(10L));
        }
    }
}
