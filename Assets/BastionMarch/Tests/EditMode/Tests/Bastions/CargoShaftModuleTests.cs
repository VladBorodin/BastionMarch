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

        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void CapturesIndependentHorizontalCorridorOnEveryShaftDeck(int height)
        {
            var bastion = new Bastion("cargo shaft corridor", 3, 5);
            var shaft = bastion.TryInstallModule(CreateShaft(1, height), new GridPosition(1, 1)).Module;
            for (int deck = 1; deck <= height; deck++)
            {
                Assert.That(bastion.TryInstallModule(SmallRoom(), new GridPosition(0, deck)).IsSuccess, Is.True);
                Assert.That(bastion.TryInstallModule(SmallRoom(), new GridPosition(2, deck)).IsSuccess, Is.True);
            }

            var sections = CargoShaftDeckTopology.Capture(bastion);
            Assert.That(sections.Count, Is.EqualTo(height));
            var partitions = BastionPartitionTopology.Capture(bastion);
            foreach (var section in sections)
            {
                int deck = section.Deck;
                Assert.That(deck, Is.InRange(1, height));
                Assert.That(section.ShaftModuleId, Is.EqualTo(shaft.Id));
                Assert.That(section.ShaftCell, Is.EqualTo(new GridPosition(1, deck)));
                Assert.That(section.LeftIsHullCell && section.RightIsHullCell, Is.True);
                Assert.That(section.LeftModuleId, Is.Not.Null);
                Assert.That(section.RightModuleId, Is.Not.Null);
                Assert.That(section.HasOrdinaryModuleEndpoints, Is.True);
                Assert.That(partitions.Contains(section.LeftBoundary.Value), Is.True);
                Assert.That(partitions.Contains(section.RightBoundary.Value), Is.True);

                Assert.That(section.TryGetHorizontalBypass(section.LeftCell, section.RightCell,
                    out var forward), Is.True);
                CollectionAssert.AreEqual(new[] { section.LeftCell, section.ShaftCell, section.RightCell }, forward);
                Assert.That(section.TryGetHorizontalBypass(section.RightCell, section.LeftCell,
                    out var reverse), Is.True);
                CollectionAssert.AreEqual(forward.Reverse().ToArray(), reverse);
                Assert.That(section.TryGetHorizontalBypass(section.LeftCell,
                    new GridPosition(2, deck + 1), out var invalid), Is.False);
                Assert.That(invalid, Is.Empty);

                // The logical path is usable without a physical aperture or
                // a stop in the cargo module.
                Assert.That(section.SupportsModuleOnlyBypass, Is.True);
                var route = bastion.FindModuleRoute(section.LeftModuleId.Value, section.RightModuleId.Value);
                Assert.That(route.IsSuccess, Is.True);
                Assert.That(route.Route.StepCount, Is.EqualTo(1));
                var step = route.Route.Steps.Single();
                Assert.That(step.PassageType, Is.EqualTo(ModulePassageType.CargoShaftCorridor));
                Assert.That(step.CorridorSection.ShaftCell, Is.EqualTo(section.ShaftCell));
                Assert.That(bastion.TryGetPassageAtBoundary(section.LeftBoundary.Value, out _), Is.False);
                Assert.That(bastion.TryGetPassageAtBoundary(section.RightBoundary.Value, out _), Is.False);
            }

            Assert.That(bastion.PassageCount, Is.Zero);
            Assert.That(bastion.CargoShaftCorridorPassages.Count, Is.EqualTo(height));
            Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);
        }

        [Test]
        public void CorridorMovesBrigadeAcrossOneDeckWithoutOccupyingShaftAndCanBeBlocked()
        {
            var bastion = new Bastion("corridor movement", 3, 3);
            var shaft = bastion.TryInstallModule(CreateShaft(1, 3), new GridPosition(1, 0)).Module;
            var left = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).Module;
            var right = bastion.TryInstallModule(SmallRoom(), new GridPosition(2, 0)).Module;
            var upper = bastion.TryInstallModule(SmallRoom(), new GridPosition(2, 2)).Module;
            var corridor = bastion.CargoShaftCorridorPassages.Single();
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, left.Id).IsSuccess, Is.True);
            Assert.That(bastion.FindModuleRoute(left.Id, upper.Id).IsSuccess, Is.False);
            Assert.That(bastion.TryConfigurePassageProtection(corridor.Id, 0m, 1m,
                new ArmorLayerDefinition("corridor-cover", 100, 0, 0, 0)), Is.False);

            corridor.SetState(ModulePassageState.Blocked);
            Assert.That(bastion.TryMoveBrigade(brigade.Id, left.Id, right.Id, corridor.Id).IsSuccess, Is.False);
            Assert.That(bastion.FindModuleRoute(left.Id, right.Id).FailureReason,
                Is.EqualTo(ModuleRouteFailureReason.TraversalBlocked));
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var same), Is.True);
            Assert.That(same.Id, Is.EqualTo(left.Id));

            corridor.SetState(ModulePassageState.Open);
            shaft.ApplyDamage(shaft.Definition.MaxDurability);
            Assert.That(bastion.TryMoveBrigade(brigade.Id, left.Id, right.Id, corridor.Id).IsSuccess, Is.True);
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var arrived), Is.True);
            Assert.That(arrived.Id, Is.EqualTo(right.Id));
            Assert.That(left.OccupyingBrigadeIds, Is.Empty);
            Assert.That(right.OccupyingBrigadeIds.Contains(brigade.Id), Is.True);
            Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);
            Assert.That(bastion.TryMoveBrigade(brigade.Id, right.Id, left.Id, corridor.Id).IsSuccess, Is.True);

            Assert.That(bastion.TryRemoveModule(shaft.Id, out _), Is.True);
            Assert.That(bastion.CargoShaftCorridorPassages, Is.Empty);
            Assert.That(bastion.TryGetPassage(corridor.Id, out _), Is.False);
            Assert.That(bastion.TryMoveBrigade(brigade.Id, left.Id, right.Id, corridor.Id).IsSuccess, Is.False);
        }

        [Test]
        public void TallRoomDoesNotBecomeAnAmbiguousModuleOnlyCorridorEndpoint()
        {
            var bastion = new Bastion("tall endpoint", 4, 2);
            var tall = bastion.TryInstallModule(InitialModuleDefinitions.CreateCatalog()
                .GetRequired(ModuleDefinitionIds.LargeMachineRoom), new GridPosition(0, 0)).Module;
            Assert.That(bastion.TryInstallModule(CreateShaft(1, 2), new GridPosition(2, 0)).IsSuccess, Is.True);
            var right = bastion.TryInstallModule(SmallRoom(), new GridPosition(3, 0)).Module;
            var sections = CargoShaftDeckTopology.Capture(bastion);
            Assert.That(sections[0].HasOrdinaryModuleEndpoints, Is.True);
            Assert.That(sections[0].SupportsModuleOnlyBypass, Is.False);
            Assert.That(bastion.CargoShaftCorridorPassages, Is.Empty);
            Assert.That(bastion.FindModuleRoute(tall.Id, right.Id).IsSuccess, Is.False);
        }

        [Test]
        public void CorridorTopologySurvivesShaftDamageButReflectsNeighborRemoval()
        {
            var bastion = new Bastion("corridor changes", 3, 2);
            var shaft = bastion.TryInstallModule(CreateShaft(1, 2), new GridPosition(1, 0)).Module;
            var left = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).Module;
            var right = bastion.TryInstallModule(SmallRoom(), new GridPosition(2, 0)).Module;
            var before = CargoShaftDeckTopology.Capture(bastion);
            Assert.That(before[0].HasOrdinaryModuleEndpoints, Is.True);
            Assert.That(before[1].HasOrdinaryModuleEndpoints, Is.False);
            Assert.That(before[1].LeftIsHullCell && before[1].RightIsHullCell, Is.True);

            shaft.ApplyDamage(shaft.Definition.MaxDurability);
            var damaged = CargoShaftDeckTopology.Capture(bastion);
            Assert.That(damaged[0].HasOrdinaryModuleEndpoints, Is.True);
            Assert.That(damaged[0].LeftModuleId, Is.EqualTo(left.Id));
            Assert.That(damaged[0].RightModuleId, Is.EqualTo(right.Id));
            Assert.That(bastion.TryRemoveModule(right.Id, out _), Is.True);
            var after = CargoShaftDeckTopology.Capture(bastion);
            Assert.That(after[0].RightIsHullCell, Is.True);
            Assert.That(after[0].RightModuleId, Is.Null);
            Assert.That(after[0].TryGetHorizontalBypass(after[0].LeftCell, after[0].RightCell, out _), Is.False);
            Assert.That(before[0].RightModuleId, Is.EqualTo(right.Id));
        }

        [Test]
        public void CorridorDoesNotInferAnEndpointOutsideHullOrInsideAnotherShaft()
        {
            var mask = new BastionHullMask(3, 2, new[]
            {
                new GridPosition(0, 0), new GridPosition(1, 0), new GridPosition(2, 0),
                new GridPosition(1, 1), new GridPosition(2, 1)
            });
            var bastion = new Bastion("corridor hull mask", 3, 2, mask);
            var shaft = bastion.TryInstallModule(CreateShaft(1, 2), new GridPosition(1, 0)).Module;
            var adjacentShaft = bastion.TryInstallModule(CreateShaft(1, 2), new GridPosition(2, 0)).Module;
            Assert.That(bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).IsSuccess, Is.True);
            var sections = CargoShaftDeckTopology.Capture(bastion)
                .Where(item => item.ShaftModuleId == shaft.Id).ToArray();
            Assert.That(sections[0].RightModuleId, Is.EqualTo(adjacentShaft.Id));
            Assert.That(sections[0].HasOrdinaryModuleEndpoints, Is.False);
            Assert.That(sections[1].LeftIsHullCell, Is.False);
            Assert.That(sections[1].LeftModuleId, Is.Null);
            Assert.That(sections[1].LeftBoundary, Is.Null);
            foreach (var section in sections)
                Assert.That(section.TryGetHorizontalBypass(section.LeftCell, section.RightCell, out _), Is.False);
        }

        private static ModuleDefinition CreateShaft(int width, int height) =>
            new ModuleDefinition("test.cargo-shaft", "test.cargo-shaft.name",
                ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(width, height),
                1, 1, 100, 60, 25, 0, 0, 0, new CrewRequirement(0, 0, 0), null);

        private static ModuleDefinition SmallRoom() =>
            InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
    }
}
