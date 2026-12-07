using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionHullMaskTests
    {
        [Test]
        public void LegacyGridHasEveryConstructiveCellEvenWithoutModules()
        {
            var grid = new BastionGrid(3, 2);
            Assert.That(grid.HullMask.CellCount, Is.EqualTo(6L));
            Assert.That(grid.HullMask.EnumerateCells().Count(), Is.EqualTo(6));
            Assert.That(grid.IsHullCell(new GridPosition(2, 1)), Is.True);
            Assert.That(grid.TryGetModuleAt(new GridPosition(2, 1), out _), Is.False);
            Assert.That(grid.IsHullCell(new GridPosition(3, 1)), Is.False);
        }

        [Test]
        public void RectangularMaskDoesNotRequireAllocatingAllCells()
        {
            var mask = new BastionHullMask(int.MaxValue, int.MaxValue);
            Assert.That(mask.CellCount, Is.EqualTo((long)int.MaxValue * int.MaxValue));
            Assert.That(mask.Contains(new GridPosition(int.MaxValue - 1, int.MaxValue - 1)), Is.True);
            CollectionAssert.AreEqual(new[] { new GridPosition(0, 0), new GridPosition(1, 0) },
                mask.EnumerateCells().Take(2).ToArray());
        }

        [Test]
        public void CustomMaskCopiesInputAndDistinguishesExteriorFromEmptyInterior()
        {
            var cells = new[] { new GridPosition(1, 1), new GridPosition(1, 0), new GridPosition(0, 0) };
            var mask = new BastionHullMask(2, 2, cells);
            cells[0] = new GridPosition(0, 1);
            var grid = new BastionGrid(2, 2, mask);
            Assert.That(grid.HullMask, Is.SameAs(mask));
            Assert.That(grid.IsInsideGrid(new GridPosition(0, 1)), Is.True);
            Assert.That(grid.IsHullCell(new GridPosition(0, 1)), Is.False);
            Assert.That(grid.IsHullCell(new GridPosition(1, 1)), Is.True);
            Assert.That(mask.CellCount, Is.EqualTo(3L));
            CollectionAssert.AreEqual(new[] { new GridPosition(0, 0), new GridPosition(1, 0), new GridPosition(1, 1) },
                mask.EnumerateCells().ToArray());
        }

        [TestCase(0, 2)]
        [TestCase(2, 0)]
        public void NonPositiveDimensionsAreRejected(int width, int decks)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new BastionHullMask(width, decks));
        }

        [TestCase(-1, 0)]
        [TestCase(0, -1)]
        [TestCase(2, 0)]
        [TestCase(0, 2)]
        public void OutOfBoundsHullCellIsRejected(int x, int deck)
        {
            Assert.Throws<ArgumentException>(() => new BastionHullMask(2, 2, new[] { new GridPosition(x, deck) }));
        }

        [Test]
        public void EmptyAndDuplicateMasksAreRejected()
        {
            Assert.Throws<ArgumentException>(() => new BastionHullMask(2, 2, Array.Empty<GridPosition>()));
            Assert.Throws<ArgumentException>(() => new BastionHullMask(2, 2,
                new[] { new GridPosition(0, 0), new GridPosition(0, 0) }));
        }

        [Test]
        public void GridRejectsMismatchedMaskDimensions()
        {
            Assert.Throws<ArgumentException>(() => new BastionGrid(3, 2, new BastionHullMask(2, 2)));
        }

        [Test]
        public void LargeModuleCannotExtendIntoExteriorEvenWhenOriginIsInside()
        {
            var mask = new BastionHullMask(2, 2, new[] {
                new GridPosition(0, 0), new GridPosition(1, 0), new GridPosition(0, 1) });
            var grid = new BastionGrid(2, 2, mask);
            var module = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.LargeMachineRoom);
            var result = grid.TryPlaceModule(module, new GridPosition(0, 0));
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(ModulePlacementFailureReason.OutsideHull));
            Assert.That(grid.ModuleCount, Is.Zero);
            Assert.That(grid.TryGetModuleAt(new GridPosition(0, 0), out _), Is.False);
        }

        [Test]
        public void BastionRetainsConstructiveCellAfterModuleRemoval()
        {
            var origin = new GridPosition(0, 0);
            var mask = new BastionHullMask(2, 1, new[] { origin });
            var bastion = new Bastion("Masked", 2, 1, mask);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            Assert.That(bastion.HullMask, Is.SameAs(mask));
            Assert.That(bastion.IsHullCell(origin), Is.True);
            Assert.That(bastion.IsInsideGrid(new GridPosition(1, 0)), Is.True);
            Assert.That(bastion.IsHullCell(new GridPosition(1, 0)), Is.False);
            var outside = bastion.TryInstallModule(definition, new GridPosition(1, 0));
            Assert.That(outside.FailureReason, Is.EqualTo(ModulePlacementFailureReason.OutsideHull));
            var installed = bastion.TryInstallModule(definition, origin);
            Assert.That(installed.IsSuccess, Is.True);
            Assert.That(bastion.TryRemoveModule(installed.Module.Id, out _), Is.True);
            Assert.That(bastion.ModuleCount, Is.Zero);
            Assert.That(bastion.IsHullCell(origin), Is.True);
            Assert.That(bastion.HullMask.CellCount, Is.EqualTo(1L));
        }

        [Test]
        public void PlacementNearIntegerLimitDoesNotWrapIntoGrid()
        {
            var grid = new BastionGrid(int.MaxValue, 2);
            var module = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.LargeMachineRoom);
            var result = grid.TryPlaceModule(module, new GridPosition(int.MaxValue - 1, 0));
            Assert.That(result.FailureReason, Is.EqualTo(ModulePlacementFailureReason.OutOfBounds));
            Assert.That(grid.ModuleCount, Is.Zero);
        }
    }
}
