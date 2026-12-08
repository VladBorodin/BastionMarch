using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionExteriorSocketCompatibilityTests
    {
        private static ExteriorSocketFeatureDefinition Socket(string key, ExteriorSocketFunction function,
            int x, int deck, GridDirection direction) => new ExteriorSocketFeatureDefinition(key, function,
                new GridPosition(x, deck), direction);

        private static BastionHullFace Face(int x, int deck, GridDirection direction) =>
            new BastionHullFace(new GridPosition(x, deck), direction);

        private static ModuleDefinition Definition(GridSize size, params IModuleFeatureDefinition[] features)
        {
            var source = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            return new ModuleDefinition(source.Id, source.NameLocalizationKey, source.Category, source.Type, size,
                source.MassKg, source.Cost, source.MaxDurability, source.DamagedDurabilityThreshold,
                source.CriticalDurabilityThreshold, source.IdlePowerConsumption, source.ActivePowerConsumption,
                source.HeatGeneration, source.CrewRequirement, features);
        }

        private static Guid Install(Bastion bastion, ModuleDefinition definition, int x, int deck)
        {
            var result = bastion.TryInstallModule(definition, new GridPosition(x, deck));
            Assert.That(result.IsSuccess, Is.True);
            return result.Module.Id;
        }

        [TestCase(ExteriorSocketFunction.WeaponMount, GridDirection.Up)]
        [TestCase(ExteriorSocketFunction.WeaponPort, GridDirection.Right)]
        [TestCase(ExteriorSocketFunction.InfantryHatch, GridDirection.Down)]
        [TestCase(ExteriorSocketFunction.GarageGate, GridDirection.Right)]
        public void ExplicitFunctionOnInstalledModuleMatchesItsExteriorFace(ExteriorSocketFunction function,
            GridDirection direction)
        {
            var bastion = new Bastion("Hull", 3, 1);
            var id = Install(bastion, Definition(new GridSize(1, 1), Socket("exit", function, 0, 0, direction)), 2, 0);
            Assert.That(BastionExteriorSocketCompatibility.Assess(bastion, id, "exit", function, Face(2, 0, direction)),
                Is.EqualTo(BastionExteriorSocketCompatibilityResult.Compatible));
        }

        [Test]
        public void ModuleWithoutCapabilityCannotHostFunctionalEquipment()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = Install(bastion, Definition(new GridSize(1, 1)), 0, 0);
            Assert.That(BastionExteriorSocketCompatibility.Assess(bastion, id, "turret", ExteriorSocketFunction.WeaponMount,
                Face(0, 0, GridDirection.Up)), Is.EqualTo(BastionExteriorSocketCompatibilityResult.SocketNotFound));
        }

        [Test]
        public void FunctionAndKeyAreNotInferredFromFreeFace()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = Install(bastion, Definition(new GridSize(1, 1), Socket("exit", ExteriorSocketFunction.InfantryHatch,
                0, 0, GridDirection.Down)), 0, 0);
            var face = Face(0, 0, GridDirection.Down);
            Assert.That(BastionExteriorSocketCompatibility.Assess(bastion, id, "exit", ExteriorSocketFunction.WeaponMount,
                face), Is.EqualTo(BastionExteriorSocketCompatibilityResult.FunctionMismatch));
            Assert.That(BastionExteriorSocketCompatibility.Assess(bastion, id, "Exit", ExteriorSocketFunction.InfantryHatch,
                face), Is.EqualTo(BastionExteriorSocketCompatibilityResult.SocketNotFound));
        }

        [Test]
        public void MultiCellSocketMatchesExactCellAndDirectionNotWholeModule()
        {
            var bastion = new Bastion("Hull", 4, 2);
            var id = Install(bastion, Definition(new GridSize(2, 2), Socket("turret", ExteriorSocketFunction.WeaponMount,
                1, 1, GridDirection.Up)), 1, 0);
            Assert.That(BastionExteriorSocketCompatibility.Assess(bastion, id, "turret", ExteriorSocketFunction.WeaponMount,
                Face(2, 1, GridDirection.Up)), Is.EqualTo(BastionExteriorSocketCompatibilityResult.Compatible));
            Assert.That(BastionExteriorSocketCompatibility.Assess(bastion, id, "turret", ExteriorSocketFunction.WeaponMount,
                Face(1, 1, GridDirection.Up)), Is.EqualTo(BastionExteriorSocketCompatibilityResult.FaceMismatch));
            Assert.That(BastionExteriorSocketCompatibility.Assess(bastion, id, "turret", ExteriorSocketFunction.WeaponMount,
                Face(2, 0, GridDirection.Down)), Is.EqualTo(BastionExteriorSocketCompatibilityResult.FaceMismatch));
        }

        [Test]
        public void ModulePerimeterIsNotNecessarilyExteriorHull()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var id = Install(bastion, Definition(new GridSize(1, 1), Socket("port", ExteriorSocketFunction.WeaponPort,
                0, 0, GridDirection.Right)), 0, 0);
            Assert.That(BastionExteriorSocketCompatibility.Assess(bastion, id, "port", ExteriorSocketFunction.WeaponPort,
                Face(0, 0, GridDirection.Right)), Is.EqualTo(BastionExteriorSocketCompatibilityResult.NotExteriorFace));
        }

        [Test]
        public void OwnershipAndRemovalAreCheckedAgainstCurrentLayout()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var definition = Definition(new GridSize(1, 1), Socket("exit", ExteriorSocketFunction.InfantryHatch,
                0, 0, GridDirection.Down));
            var first = Install(bastion, definition, 0, 0);
            var second = Install(bastion, definition, 1, 0);
            var face = Face(1, 0, GridDirection.Down);
            Assert.That(BastionExteriorSocketCompatibility.Assess(bastion, first, "exit", ExteriorSocketFunction.InfantryHatch,
                face), Is.EqualTo(BastionExteriorSocketCompatibilityResult.ModuleNotAtFace));
            Assert.That(bastion.TryRemoveModule(second, out _), Is.True);
            Assert.That(BastionExteriorSocketCompatibility.Assess(bastion, second, "exit", ExteriorSocketFunction.InfantryHatch,
                face), Is.EqualTo(BastionExteriorSocketCompatibilityResult.ModuleNotAtFace));
        }

        [Test]
        public void DuplicateKeysAndNonPerimeterSocketsAreRejectedAtDefinitionCreation()
        {
            var a = Socket("exit", ExteriorSocketFunction.InfantryHatch, 0, 0, GridDirection.Down);
            var b = Socket("exit", ExteriorSocketFunction.GarageGate, 1, 0, GridDirection.Down);
            Assert.Throws<ArgumentException>(() => Definition(new GridSize(2, 1), a, b));
            Assert.Throws<ArgumentException>(() => Definition(new GridSize(2, 2),
                Socket("inside", ExteriorSocketFunction.WeaponMount, 0, 0, GridDirection.Up)));
            Assert.Throws<ArgumentException>(() => Definition(new GridSize(1, 1),
                Socket("outside", ExteriorSocketFunction.WeaponPort, 1, 0, GridDirection.Right)));
        }

        [Test]
        public void InvalidSocketParametersAreRejected()
        {
            Assert.Throws<ArgumentException>(() => Socket(" ", ExteriorSocketFunction.WeaponMount, 0, 0, GridDirection.Up));
            Assert.Throws<ArgumentOutOfRangeException>(() => Socket("a", (ExteriorSocketFunction)999, 0, 0, GridDirection.Up));
            Assert.Throws<ArgumentOutOfRangeException>(() => Socket("a", ExteriorSocketFunction.WeaponMount, -1, 0, GridDirection.Up));
            Assert.Throws<ArgumentOutOfRangeException>(() => Socket("a", ExteriorSocketFunction.WeaponMount, 0, 0, (GridDirection)999));
        }

        [Test]
        public void CompatibilityDoesNotReserveSocketOrInstallGeometry()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = Install(bastion, Definition(new GridSize(1, 1), Socket("exit", ExteriorSocketFunction.InfantryHatch,
                0, 0, GridDirection.Down)), 0, 0);
            for (int i = 0; i < 2; i++)
                Assert.That(BastionExteriorSocketCompatibility.Assess(bastion, id, "exit", ExteriorSocketFunction.InfantryHatch,
                    Face(0, 0, GridDirection.Down)), Is.EqualTo(BastionExteriorSocketCompatibilityResult.Compatible));
            Assert.That(bastion.ExteriorOpeningCount, Is.Zero);
            Assert.That(bastion.ExteriorAttachmentCount, Is.Zero);
        }
    }
}
