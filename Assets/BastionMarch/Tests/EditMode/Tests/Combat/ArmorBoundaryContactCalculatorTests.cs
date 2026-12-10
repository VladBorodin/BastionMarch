using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class ArmorBoundaryContactCalculatorTests
    {
        private static ArmorLayerDefinition Base() => new ArmorLayerDefinition("base", 100L, 50L, 10L, 50);
        private static ArmorLayerDefinition Extra() => new ArmorLayerDefinition("extra", 100L, 30L, 20L, 20);
        private static BastionHullFace Face() => new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
        private static GridBoundarySegment Edge() => new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0));

        [TestCase(ArmorExteriorContactDirection.Inward, ArmorBoundaryLayerKind.AdditionalPlate, 30L)]
        [TestCase(ArmorExteriorContactDirection.Outward, ArmorBoundaryLayerKind.BaseHull, 50L)]
        public void ExteriorOrderDependsOnDirection(ArmorExteriorContactDirection direction,
            ArmorBoundaryLayerKind first, long firstAbsorbed)
        {
            var bastion = new Bastion("Hull", 1, 1);
            Assert.That(bastion.TryConfigureBaseArmor(Base()), Is.True);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Face(), Extra()), Is.True);
            var result = ArmorBoundaryContactCalculator.AssessExterior(bastion, Face(), 0.5m, direction,
                ArmorDirectedImpactKind.Kinetic, 100L);
            Assert.That(result.Status, Is.EqualTo(ArmorBoundaryContactStatus.Assessed));
            Assert.That(result.Contacts.Count, Is.EqualTo(2));
            Assert.That(result.Contacts[0].LayerKind, Is.EqualTo(first));
            Assert.That(result.Contacts[0].Contact.AbsorbedUnits, Is.EqualTo(firstAbsorbed));
            Assert.That(result.Contacts[1].Contact.IncomingUnits, Is.EqualTo(100L - firstAbsorbed));
            Assert.That(result.ResidualUnits, Is.EqualTo(20L));
            Assert.That(result.AbsorbedUnits, Is.EqualTo(80L));
            Assert.That(bastion.TryGetBaseArmor(Face(), out var armor), Is.True);
            Assert.That(bastion.TryGetAdditionalArmorPlate(Face(), out var plate), Is.True);
            Assert.That(armor.IsIntact && plate.IsIntact, Is.True);
            Assert.Throws<NotSupportedException>(() => ((IList<ArmorBoundaryLayerContact>)result.Contacts).Clear());
        }

        [Test]
        public void StoppedImpactNeverReachesNextLayer()
        {
            var bastion = new Bastion("Hull", 1, 1);
            Assert.That(bastion.TryConfigureBaseArmor(Base()), Is.True);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Face(), Extra()), Is.True);
            var result = ArmorBoundaryContactCalculator.AssessExterior(bastion, Face(), 0.5m,
                ArmorExteriorContactDirection.Inward, ArmorDirectedImpactKind.Kinetic, 30L);
            Assert.That(result.Contacts.Single().LayerKind, Is.EqualTo(ArmorBoundaryLayerKind.AdditionalPlate));
            Assert.That(result.ResidualUnits, Is.Zero);
        }

        [Test]
        public void DestroyedPlateRemainsRecordedButDoesNotAbsorb()
        {
            var bastion = new Bastion("Hull", 1, 1);
            Assert.That(bastion.TryConfigureBaseArmor(Base()), Is.True);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Face(), Extra()), Is.True);
            Assert.That(bastion.TryApplyAdditionalArmorDamage(Face(), 100L, out _), Is.True);
            var result = ArmorBoundaryContactCalculator.AssessExterior(bastion, Face(), 0.5m,
                ArmorExteriorContactDirection.Inward, ArmorDirectedImpactKind.Thermal, 25L);
            Assert.That(result.Contacts[0].Contact.Outcome, Is.EqualTo(ArmorDirectedContactOutcome.PassedDestroyedLayer));
            Assert.That(result.Contacts[1].Contact.IncomingUnits, Is.EqualTo(25L));
            Assert.That(result.ResidualUnits, Is.EqualTo(15L));
        }

        [TestCase(0.25, ArmorBoundaryContactStatus.OpeningRequiresResolution)]
        [TestCase(0.5, ArmorBoundaryContactStatus.OpeningRequiresResolution)]
        [TestCase(0.75, ArmorBoundaryContactStatus.OpeningRequiresResolution)]
        [TestCase(0.1, ArmorBoundaryContactStatus.Assessed)]
        [TestCase(0.0, ArmorBoundaryContactStatus.EdgeContactRequiresResolution)]
        public void OpeningAndEdgeContactsDoNotInventProtection(double offset, ArmorBoundaryContactStatus expected)
        {
            var bastion = new Bastion("Hull", 1, 1);
            Assert.That(bastion.TryConfigureBaseArmor(Base()), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(new BastionExteriorOpening(Guid.NewGuid(), Face(),
                BastionExteriorOpeningType.Hatch, 0.25m, 0.75m)), Is.True);
            var result = ArmorBoundaryContactCalculator.AssessExterior(bastion, Face(), (decimal)offset,
                ArmorExteriorContactDirection.Inward, ArmorDirectedImpactKind.Kinetic, 100L);
            Assert.That(result.Status, Is.EqualTo(expected));
            if (expected == ArmorBoundaryContactStatus.Assessed)
                Assert.That(result.ResidualUnits, Is.EqualTo(50L));
            else
            {
                Assert.That(result.ResidualUnits, Is.Null);
                Assert.That(result.AbsorbedUnits, Is.Null);
                Assert.That(result.Contacts, Is.Empty);
            }
        }

        [Test]
        public void PartitionReinforcementIsSymmetricAndUsesOnlyResidual()
        {
            var bastion = new Bastion("Hull", 2, 1);
            Assert.That(bastion.TryConfigurePartitionArmor(Base()), Is.True);
            Assert.That(bastion.TryInstallPartitionReinforcement(Edge(), Extra()), Is.True);
            var reverse = new GridBoundarySegment(Edge().CellB, Edge().CellA);
            foreach (var edge in new[] { Edge(), reverse })
            {
                var result = ArmorBoundaryContactCalculator.AssessPartition(bastion, edge, ArmorDirectedImpactKind.Thermal, 40L);
                CollectionAssert.AreEqual(new[] { ArmorBoundaryLayerKind.PartitionReinforcement, ArmorBoundaryLayerKind.Partition },
                    result.Contacts.Select(item => item.LayerKind));
                Assert.That(result.ResidualUnits, Is.EqualTo(10L));
            }
            Assert.That(bastion.TryGetPartitionReinforcement(Edge(), out var state), Is.True);
            Assert.That(state.IsIntact, Is.True);
        }

        [TestCase(ModulePassageState.Open)]
        [TestCase(ModulePassageState.Closed)]
        public void InternalPassageNeedsSeparateProtectionPolicy(ModulePassageState passageState)
        {
            var bastion = new Bastion("Hull", 2, 1);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var left = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            var right = bastion.TryInstallModule(definition, new GridPosition(1, 0));
            Assert.That(left.IsSuccess && right.IsSuccess, Is.True);
            Assert.That(bastion.TryConfigurePartitionArmor(Base()), Is.True);
            var passage = bastion.TryInstallPassage(left.Module.Id, right.Module.Id, Edge(),
                ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional);
            Assert.That(passage.IsSuccess, Is.True);
            passage.Passage.SetState(passageState);
            var result = ArmorBoundaryContactCalculator.AssessPartition(bastion, Edge(), ArmorDirectedImpactKind.Kinetic, 100L);
            Assert.That(result.Status, Is.EqualTo(ArmorBoundaryContactStatus.OpeningRequiresResolution));
            Assert.That(result.ResidualUnits, Is.Null);
            Assert.That(result.Contacts, Is.Empty);
        }

        [Test]
        public void MissingBaseAndAbsentPartitionAreUnresolvedNotFreePassage()
        {
            var bastion = new Bastion("Hull", 2, 2);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Face(), Extra()), Is.False); // interior roof
            var exterior = new BastionHullFace(new GridPosition(0, 1), GridDirection.Up);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(exterior, Extra()), Is.True);
            var missing = ArmorBoundaryContactCalculator.AssessExterior(bastion, exterior, 0.5m,
                ArmorExteriorContactDirection.Inward, ArmorDirectedImpactKind.Kinetic, 100L);
            Assert.That(missing.Status, Is.EqualTo(ArmorBoundaryContactStatus.BaseLayerNotConfigured));
            Assert.That(missing.ResidualUnits, Is.Null);
            Assert.That(bastion.TryConfigurePartitionArmor(Base()), Is.True);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.LargeMachineRoom);
            Assert.That(bastion.TryInstallModule(definition, new GridPosition(0, 0)).IsSuccess, Is.True);
            var absent = ArmorBoundaryContactCalculator.AssessPartition(bastion, Edge(), ArmorDirectedImpactKind.Kinetic, 100L);
            Assert.That(absent.Status, Is.EqualTo(ArmorBoundaryContactStatus.BoundaryNotFound));
            Assert.That(absent.ResidualUnits, Is.Null);
        }

        [Test]
        public void ZeroInputDoesNotContactLayersAndMaximumInputDoesNotOverflow()
        {
            var bastion = new Bastion("Hull", 1, 1);
            Assert.That(bastion.TryConfigureBaseArmor(Base()), Is.True);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Face(), Extra()), Is.True);
            var zero = ArmorBoundaryContactCalculator.AssessExterior(bastion, Face(), 0.5m,
                ArmorExteriorContactDirection.Inward, ArmorDirectedImpactKind.Kinetic, 0L);
            Assert.That(zero.Contacts, Is.Empty);
            Assert.That(zero.ResidualUnits, Is.Zero);
            var large = ArmorBoundaryContactCalculator.AssessExterior(bastion, Face(), 0.5m,
                ArmorExteriorContactDirection.Inward, ArmorDirectedImpactKind.Kinetic, long.MaxValue);
            Assert.That(large.ResidualUnits, Is.EqualTo(long.MaxValue - 80L));
        }
    }
}
