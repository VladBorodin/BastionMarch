using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class CargoShaftModuleTests
    {
        [TestCase(1, 1)]
        [TestCase(2, 1)]
        [TestCase(2, 2)]
        [TestCase(3, 4)]
        public void RejectsNonVerticalOrSingleDeckFootprint(int width, int height)
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>(() => CreateShaft(width, height));
            Assert.That(error.ParamName, Is.EqualTo("size"));
        }

        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void PlacesOneContinuousShaftAtChosenDeck(int height)
        {
            var bastion = new Bastion("cargo shaft", 3, 5);
            var definition = CreateShaft(1, height);
            Assert.That(definition.Type, Is.EqualTo(ModuleType.CargoShaft));
            Assert.That(definition.RequiresDeckAwareTraversal, Is.True);
            Assert.That(definition.Size.CellCount, Is.EqualTo(height));
            var installed = bastion.TryInstallModule(definition, new GridPosition(1, 1));
            Assert.That(installed.IsSuccess, Is.True);
            Assert.That(bastion.ModuleCount, Is.EqualTo(1));
            var module = installed.Module;

            for (int deck = 1; deck <= height; deck++)
            {
                Assert.That(bastion.TryGetModuleAt(new GridPosition(1, deck), out var cellModule), Is.True);
                Assert.That(cellModule, Is.SameAs(module));
                Assert.That(bastion.TryGetModuleAt(new GridPosition(0, deck), out _), Is.False);
                Assert.That(bastion.TryGetModuleAt(new GridPosition(2, deck), out _), Is.False);
            }

            Assert.That(bastion.TryGetModuleAt(new GridPosition(1, 0), out _), Is.False);
            var occupied = bastion.TryInstallModule(SmallRoom(), new GridPosition(1, height));
            Assert.That(occupied.FailureReason, Is.EqualTo(ModulePlacementFailureReason.Occupied));

            var armor = new ArmorLayerDefinition("shaft-test-armor", 100, 0, 0, 0);
            Assert.That(bastion.TryConfigurePartitionArmor(armor), Is.True);
            var partitions = BastionPartitionTopology.Capture(bastion);
            for (int deck = 1; deck < height; deck++)
            {
                var interior = new GridBoundarySegment(new GridPosition(1, deck), new GridPosition(1, deck + 1));
                Assert.That(partitions.Contains(interior), Is.False);
                Assert.That(bastion.TryGetPartitionArmor(interior, out _), Is.False);
            }
            var side = new GridBoundarySegment(new GridPosition(0, 1), new GridPosition(1, 1));
            Assert.That(partitions.Contains(side), Is.True);
            Assert.That(bastion.TryGetPartitionArmor(side, out _), Is.True);
        }

        [Test]
        public void RejectsShaftOutsideHullHeightAndAllowsOrdinaryOneCellModules()
        {
            var bastion = new Bastion("shaft height", 3, 2);
            var rejected = bastion.TryInstallModule(CreateShaft(1, 2), new GridPosition(1, 1));
            Assert.That(rejected.FailureReason, Is.EqualTo(ModulePlacementFailureReason.OutOfBounds));
            Assert.That(bastion.ModuleCount, Is.Zero);
            Assert.That(SmallRoom().RequiresDeckAwareTraversal, Is.False);
            Assert.That(bastion.TryInstallModule(SmallRoom(), new GridPosition(1, 1)).IsSuccess, Is.True);
        }

        [Test]
        public void ModuleOnlyPassagesCannotConnectDifferentShaftLandings()
        {
            var bastion = new Bastion("shaft routing isolation", 3, 3);
            var shaft = bastion.TryInstallModule(CreateShaft(1, 3), new GridPosition(1, 0)).Module;
            var lower = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).Module;
            var upper = bastion.TryInstallModule(SmallRoom(), new GridPosition(2, 2)).Module;
            var lowerWall = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0));
            var upperWall = new GridBoundarySegment(new GridPosition(1, 2), new GridPosition(2, 2));
            foreach (var (source, target, boundary) in new[]
            {
                (lower.Id, shaft.Id, lowerWall), (shaft.Id, lower.Id, lowerWall),
                (shaft.Id, upper.Id, upperWall), (upper.Id, shaft.Id, upperWall)
            })
            {
                var result = bastion.TryInstallPassage(source, target, boundary, ModulePassageType.Door,
                    ModulePassageTraversalMode.Bidirectional);
                Assert.That(result.FailureReason, Is.EqualTo(ModulePassagePlacementFailureReason.RequiresDeckAwareTraversal));
            }
            Assert.That(bastion.PassageCount, Is.Zero);
            Assert.That(bastion.FindModuleRoute(lower.Id, upper.Id).IsSuccess, Is.False);
            Assert.That(bastion.FindModuleRoute(upper.Id, lower.Id).IsSuccess, Is.False);
        }

        [Test]
        public void ModuleOnlyDeployAndExteriorReturnCannotChooseAnUnknownShaftDeck()
        {
            var bastion = new Bastion("shaft brigade isolation", 3, 2);
            var shaft = bastion.TryInstallModule(CreateShaft(1, 2), new GridPosition(1, 0)).Module;
            var room = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).Module;
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);

            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, shaft.Id).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.ModuleUnavailable));
            Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out _), Is.False);

            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, room.Id).IsSuccess, Is.True);
            Guid external = Guid.NewGuid();
            Assert.That(bastion.TrySendBrigadeOutside(brigade.Id, room.Id, external).IsSuccess, Is.True);
            Assert.That(bastion.TryReturnBrigadeFromOutside(brigade.Id, external, shaft.Id).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.ModuleUnavailable));
            Assert.That(bastion.IsBrigadeExternal(brigade.Id), Is.True);
            Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out _), Is.False);
            Assert.That(bastion.TryReturnBrigadeFromOutside(brigade.Id, external, room.Id).IsSuccess, Is.True);
        }

        private static ModuleDefinition CreateShaft(int width, int height) =>
            new ModuleDefinition("test.cargo-shaft", "test.cargo-shaft.name",
                ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(width, height),
                1, 1, 100, 60, 25, 0, 0, 0, new CrewRequirement(0, 0, 0), null);

        private static ModuleDefinition SmallRoom() =>
            InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
    }
}
