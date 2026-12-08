using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionHullFaceTests
    {
        [TestCase(1, 1, 4)]
        [TestCase(1, 4, 10)]
        [TestCase(4, 1, 10)]
        [TestCase(3, 3, 12)]
        public void RectangleContainsOnlyUniquePerimeterFaces(int width, int decks, int expected)
        {
            var mask = new BastionHullMask(width, decks);
            var faces = mask.EnumerateExteriorFaces().ToArray();
            Assert.That(faces.Length, Is.EqualTo(expected));
            Assert.That(faces.Distinct().Count(), Is.EqualTo(expected));
            Assert.That(faces.All(mask.IsExteriorFace), Is.True);
            Assert.That(faces.All(face => !mask.Contains(face.AdjacentCell)), Is.True);
            CollectionAssert.AreEqual(faces.OrderBy(face => face.Cell.Deck)
                .ThenBy(face => face.Cell.X).ThenBy(face => face.Direction), faces);
        }

        [Test]
        public void ConcaveShapeIncludesRecessFacesAndExcludesSharedFaces()
        {
            var cells = new[] { new GridPosition(0, 0), new GridPosition(1, 0), new GridPosition(0, 1) };
            var mask = new BastionHullMask(2, 2, cells.Reverse());
            var faces = mask.EnumerateExteriorFaces().ToArray();
            Assert.That(faces.Length, Is.EqualTo(8));
            Assert.That(faces, Does.Contain(new BastionHullFace(new GridPosition(1, 0), GridDirection.Up)));
            Assert.That(faces, Does.Contain(new BastionHullFace(new GridPosition(0, 1), GridDirection.Right)));
            Assert.That(mask.IsExteriorFace(new BastionHullFace(new GridPosition(0, 0), GridDirection.Right)), Is.False);
            Assert.That(mask.IsExteriorFace(new BastionHullFace(new GridPosition(1, 1), GridDirection.Right)), Is.False);
            CollectionAssert.AreEqual(new BastionHullMask(2, 2, cells).EnumerateExteriorFaces(), faces);
        }

        [Test]
        public void EnclosedVoidHasFourAdditionalFaces()
        {
            var cells = new BastionHullMask(3, 3).EnumerateCells()
                .Where(cell => cell != new GridPosition(1, 1));
            var mask = new BastionHullMask(3, 3, cells);
            var faces = mask.EnumerateExteriorFaces().ToArray();
            Assert.That(faces.Length, Is.EqualTo(16));
            Assert.That(faces.Count(face => face.AdjacentCell == new GridPosition(1, 1)), Is.EqualTo(4));
        }

        [Test]
        public void ModulePlacementAndRemovalDoNotAlterExteriorFaceIdentity()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var before = bastion.HullMask.EnumerateExteriorFaces().ToArray();
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var placed = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placed.IsSuccess, Is.True);
            CollectionAssert.AreEqual(before, bastion.HullMask.EnumerateExteriorFaces());
            Assert.That(bastion.TryRemoveModule(placed.Module.Id, out _), Is.True);
            CollectionAssert.AreEqual(before, bastion.HullMask.EnumerateExteriorFaces());
        }

        [Test]
        public void FaceIdentityUsesBothCellAndDirection()
        {
            var cell = new GridPosition(1, 1);
            var face = new BastionHullFace(cell, GridDirection.Left);
            var same = new BastionHullFace(cell, GridDirection.Left);
            Assert.That(face == same, Is.True);
            Assert.That(face.GetHashCode(), Is.EqualTo(same.GetHashCode()));
            Assert.That(face != new BastionHullFace(cell, GridDirection.Right), Is.True);
            Assert.That(face != new BastionHullFace(new GridPosition(0, 1), GridDirection.Right), Is.True);
            Assert.That(face.AdjacentCell, Is.EqualTo(new GridPosition(0, 1)));
        }

        [Test]
        public void ExtremeGridIndicesHaveRepresentableNeighbors()
        {
            var mask = new BastionHullMask(int.MaxValue, int.MaxValue);
            var last = new GridPosition(int.MaxValue - 1, int.MaxValue - 1);
            var right = new BastionHullFace(last, GridDirection.Right);
            var up = new BastionHullFace(last, GridDirection.Up);
            Assert.That(right.AdjacentCell.X, Is.EqualTo(int.MaxValue));
            Assert.That(up.AdjacentCell.Deck, Is.EqualTo(int.MaxValue));
            Assert.That(mask.IsExteriorFace(right), Is.True);
            Assert.That(mask.IsExteriorFace(up), Is.True);
            Assert.That(mask.EnumerateExteriorFaces().Take(2).Count(), Is.EqualTo(2));
        }

        [Test]
        public void InvalidFaceValuesAreRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new BastionHullFace(new GridPosition(-1, 0), GridDirection.Left));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BastionHullFace(new GridPosition(0, int.MaxValue), GridDirection.Up));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BastionHullFace(default, (GridDirection)100));
        }
    }
}
