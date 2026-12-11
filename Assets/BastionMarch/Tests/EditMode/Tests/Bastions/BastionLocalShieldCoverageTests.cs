using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionLocalShieldCoverageTests
    {
        private static ShieldFieldDefinition Field() => new ShieldFieldDefinition(100, 10, 2, 3, 1);
        private static ModuleDefinition Module(bool global, GridPosition? offset)
        {
            var sample = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            return new ModuleDefinition("test.shield", "test.shield.name", sample.Category, sample.Type,
                new GridSize(1, 1), 1, 1, 10, 5, 2, 0, 1, 0,
                new CrewRequirement(0, 0, 0), new IModuleFeatureDefinition[]
                { new ShieldModuleFeatureDefinition(Field(), global, offset, 2, 10) });
        }

        [Test]
        public void B2CanCoverTopOrFrontWithThreeCenteredFaces()
        {
            var hull = new BastionHullMask(4, 4);
            var emitter = new GridPosition(1, 2);
            Assert.That(BastionLocalShieldCoverage.TryGetFaces(hull, emitter, GridDirection.Up, out var top), Is.True);
            Assert.That(top.Select(f => f.Cell), Is.EqualTo(new[] { new GridPosition(0, 3), new GridPosition(1, 3), new GridPosition(2, 3) }));
            Assert.That(BastionLocalShieldCoverage.TryGetFaces(hull, emitter, GridDirection.Left, out var front), Is.True);
            Assert.That(front.Select(f => f.Cell.Deck), Is.EqualTo(new[] { 1, 2, 3 }));
        }

        [Test]
        public void V2CannotCoverTopAndFrontIsNotShifted()
        {
            var hull = new BastionHullMask(4, 4);
            var emitter = new GridPosition(1, 1);
            Assert.That(BastionLocalShieldCoverage.TryGetFaces(hull, emitter, GridDirection.Up, out var top), Is.False);
            Assert.That(top, Is.Empty);
            Assert.That(BastionLocalShieldCoverage.TryGetFaces(hull, emitter, GridDirection.Left, out var front), Is.True);
            Assert.That(front.Select(f => f.Cell.Deck), Is.EqualTo(new[] { 0, 1, 2 }));
        }

        [Test]
        public void CoverageIsNotClippedOrShiftedAtCorner()
        {
            var hull = new BastionHullMask(4, 4);
            Assert.That(BastionLocalShieldCoverage.TryGetFaces(hull, new GridPosition(0, 2), GridDirection.Up, out _), Is.False);
        }

        [Test]
        public void LocalOnlyPlacementRequiresAnAvailableSideButGlobalDoesNot()
        {
            var grid = new BastionGrid(5, 5);
            var local = Module(false, new GridPosition(0, 0));
            Assert.That(grid.TryPlaceModule(local, new GridPosition(2, 2)).FailureReason,
                Is.EqualTo(ModulePlacementFailureReason.LocalShieldCoverageUnavailable));
            Assert.That(grid.ModuleCount, Is.Zero);
            Assert.That(grid.TryPlaceModule(local, new GridPosition(1, 2)).IsSuccess, Is.True);
            Assert.That(grid.TryPlaceModule(Module(true, new GridPosition(0, 0)), new GridPosition(2, 2)).IsSuccess, Is.True);
        }

        [Test]
        public void SetupAndActivationMustBePositiveAndEmitterInsideModule()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new ShieldModuleFeatureDefinition(Field(), true, null, 0, 10));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ShieldModuleFeatureDefinition(Field(), true, null, 1, 0));
            Assert.Throws<ArgumentException>(() => Module(false, new GridPosition(1, 0)));
        }
    }
}
