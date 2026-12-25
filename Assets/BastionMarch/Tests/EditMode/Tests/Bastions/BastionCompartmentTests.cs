using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionCompartmentTests
    {
        [Test]
        public void EmptyHullCellsKeepTheirAddressBeforeInstallationAndAfterRemoval()
        {
            var cells = new[]
            {
                new GridPosition(0, 0), new GridPosition(1, 0),
                new GridPosition(1, 1), new GridPosition(3, 2)
            };
            var mask = new BastionHullMask(4, 3, cells);
            var bastion = new Bastion("empty compartments", 4, 3, mask);
            var cell = cells[1];
            Assert.That(bastion.CompartmentCount, Is.EqualTo(4));
            Assert.That(bastion.ModuleCount, Is.Zero);
            Assert.That(bastion.TryGetCompartment(cell, out var before), Is.True);
            Assert.That(before.IsEmpty, Is.True);
            Assert.That(before.ModuleId, Is.Null);
            Assert.That(bastion.TryGetModuleAt(cell, out _), Is.False);
            var snapshot = bastion.CaptureCompartments();
            CollectionAssert.AreEqual(cells, snapshot.Select(item => item.Cell));
            Assert.That(snapshot.All(item => item.IsEmpty), Is.True);

            foreach (var outside in new[] { new GridPosition(2, 0), new GridPosition(4, 0) })
            {
                Assert.That(bastion.TryGetCompartment(outside, out var missing), Is.False);
                Assert.That(missing, Is.Null);
            }

            var room = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var placement = bastion.TryInstallModule(room, cell);
            Assert.That(placement.IsSuccess, Is.True);
            Assert.That(bastion.CompartmentCount, Is.EqualTo(4));
            Assert.That(bastion.TryGetCompartment(cell, out var occupied), Is.True);
            Assert.That(occupied.Cell, Is.EqualTo(before.Cell));
            Assert.That(occupied.ModuleId, Is.EqualTo(placement.Module.Id));
            Assert.That(occupied.IsEmpty, Is.False);
            Assert.That(snapshot.All(item => item.IsEmpty), Is.True);

            Assert.That(bastion.TryRemoveModule(placement.Module.Id, out _), Is.True);
            Assert.That(bastion.TryGetCompartment(cell, out var after), Is.True);
            Assert.That(after.Cell, Is.EqualTo(before.Cell));
            Assert.That(after.IsEmpty, Is.True);
            Assert.That(occupied.IsEmpty, Is.False);
            Assert.That(bastion.CompartmentCount, Is.EqualTo(4));
            Assert.That(bastion.ModuleCount, Is.Zero);
        }

        [Test]
        public void MulticellEquipmentDoesNotMergeStructuralCellAddressesOrCreateInteriorDoor()
        {
            var bastion = new Bastion("compartment footprints", 4, 2);
            var large = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.LargeMachineRoom);
            var installed = bastion.TryInstallModule(large, new GridPosition(0, 0));
            Assert.That(installed.IsSuccess, Is.True);
            var shaft = bastion.TryInstallModule(CreateShaft(), new GridPosition(2, 0));
            Assert.That(shaft.IsSuccess, Is.True);
            var cells = bastion.CaptureCompartments();
            Assert.That(cells.Count, Is.EqualTo(8));
            Assert.That(cells.Select(cell => cell.Cell).Distinct().Count(), Is.EqualTo(8));
            Assert.That(cells.Count(cell => cell.ModuleId == installed.Module.Id), Is.EqualTo(4));
            Assert.That(cells.Count(cell => cell.ModuleId == shaft.Module.Id && cell.RequiresDeckAwareTraversal), Is.EqualTo(2));
            Assert.That(cells.Count(cell => cell.IsEmpty), Is.EqualTo(2));

            Assert.That(BastionPartitionTopology.IsPartition(bastion,
                new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0))), Is.False);
            Assert.That(BastionPartitionTopology.IsPartition(bastion,
                new GridBoundarySegment(new GridPosition(2, 0), new GridPosition(3, 0))), Is.True);
            Assert.That(BastionPartitionTopology.IsPartition(bastion,
                new GridBoundarySegment(new GridPosition(3, 0), new GridPosition(3, 1))), Is.True);
            Assert.That(bastion.PassageCount, Is.Zero);
        }

        [Test]
        public void ShaftLandingsDistinguishEmptyCompartmentFromModuleAndOutsideHull()
        {
            var mask = new BastionHullMask(3, 2, new[]
            {
                new GridPosition(0, 0), new GridPosition(1, 0), new GridPosition(2, 0),
                new GridPosition(1, 1), new GridPosition(2, 1)
            });
            var bastion = new Bastion("shaft compartments", 3, 2, mask);
            var shaft = bastion.TryInstallModule(CreateShaft(), new GridPosition(1, 0));
            Assert.That(shaft.IsSuccess, Is.True);
            var room = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var installed = bastion.TryInstallModule(room, new GridPosition(2, 0));
            Assert.That(installed.IsSuccess, Is.True);

            var decks = CargoShaftDeckTopology.Capture(bastion).OrderBy(deck => deck.Deck).ToArray();
            Assert.That(decks[0].LeftLanding.HasEmptyCompartmentEndpoint, Is.True);
            Assert.That(decks[0].LeftLanding.SideBoundary.HasValue, Is.True);
            Assert.That(decks[0].RightLanding.HasEmptyCompartmentEndpoint, Is.False);
            Assert.That(decks[0].RightLanding.AdjacentModuleId, Is.EqualTo(installed.Module.Id));
            Assert.That(decks[1].LeftLanding.HasEmptyCompartmentEndpoint, Is.False);
            Assert.That(decks[1].LeftLanding.AdjacentIsHullCell, Is.False);
            Assert.That(decks[1].LeftLanding.SideBoundary.HasValue, Is.False);
            Assert.That(decks[1].RightLanding.HasEmptyCompartmentEndpoint, Is.True);
            Assert.That(bastion.TryGetCompartment(decks[1].RightCell, out var empty), Is.True);
            Assert.That(empty.IsEmpty, Is.True);
            // Geometry has not invented room-to-room passage permission.
            Assert.That(bastion.CargoShaftCorridorPassages, Is.Empty);
            Assert.That(bastion.PassageCount, Is.Zero);
        }

        private static ModuleDefinition CreateShaft() =>
            new ModuleDefinition("test.compartment-shaft", "test.compartment-shaft.name",
                ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(1, 2),
                1, 1, 100, 60, 25, 0, 0, 0, new CrewRequirement(0, 0, 0), null);
    }
}
