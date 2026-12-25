using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Orders;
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

        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void CapturesTwoAddressedLaddersFromFirstToLastShaftDeck(int height)
        {
            var bastion = new Bastion("addressed ladder stops", 3, 5);
            var shaft = bastion.TryInstallModule(CreateShaft(1, height), new GridPosition(1, 1)).Module;
            for (int deck = 1; deck <= height; deck++)
            {
                Assert.That(bastion.TryInstallModule(SmallRoom(), new GridPosition(0, deck)).IsSuccess, Is.True);
                Assert.That(bastion.TryInstallModule(SmallRoom(), new GridPosition(2, deck)).IsSuccess, Is.True);
            }

            var decks = CargoShaftDeckTopology.Capture(bastion);
            Assert.That(decks.Count, Is.EqualTo(height));
            foreach (var deck in decks)
            {
                Assert.That(deck.LeftLanding.Address, Is.EqualTo(
                    new CargoShaftLandingAddress(shaft.Id, deck.Deck, CargoShaftSide.Left)));
                Assert.That(deck.RightLanding.Address, Is.EqualTo(
                    new CargoShaftLandingAddress(shaft.Id, deck.Deck, CargoShaftSide.Right)));
                Assert.That(deck.LeftLanding.Address, Is.Not.EqualTo(deck.RightLanding.Address));
                Assert.That(deck.LeftLanding.ShaftCell, Is.EqualTo(deck.RightLanding.ShaftCell));
                Assert.That(deck.LeftLanding.AdjacentModuleId, Is.EqualTo(deck.LeftModuleId));
                Assert.That(deck.RightLanding.AdjacentModuleId, Is.EqualTo(deck.RightModuleId));
                Assert.That(deck.LeftLanding.SideBoundary, Is.EqualTo(deck.LeftBoundary));
                Assert.That(deck.RightLanding.SideBoundary, Is.EqualTo(deck.RightBoundary));
            }
            Assert.That(decks.SelectMany(deck => new[] { deck.LeftLanding.Address, deck.RightLanding.Address })
                .Distinct().Count(), Is.EqualTo(2 * height));

            var ladders = CargoShaftDeckTopology.CaptureLadders(bastion);
            Assert.That(ladders.Count, Is.EqualTo(2 * (height - 1)));
            var partitions = BastionPartitionTopology.Capture(bastion);
            foreach (var ladder in ladders)
            {
                Assert.That(ladder.ShaftModuleId, Is.EqualTo(shaft.Id));
                Assert.That(ladder.Lower.Address.Side, Is.EqualTo(ladder.Upper.Address.Side));
                Assert.That(ladder.Upper.Address.Deck, Is.EqualTo(ladder.Lower.Address.Deck + 1));
                Assert.That(ladder.ClimbBoundary.IsVerticalPassage, Is.True);
                Assert.That(partitions.Contains(ladder.ClimbBoundary), Is.False);
                Assert.That(bastion.TryGetPassageAtBoundary(ladder.ClimbBoundary, out _), Is.False);
                Assert.That(ladder.SupportsModuleOnlyTransition, Is.True);

                var from = ladder.Lower.AdjacentCell;
                var to = ladder.Upper.AdjacentCell;
                Assert.That(ladder.TryGetModuleEndpointPath(from, to, out var path), Is.True);
                CollectionAssert.AreEqual(new[] { from, ladder.Lower.ShaftCell, ladder.Upper.ShaftCell, to }, path);
                Assert.That(ladder.TryGetModuleEndpointPath(to, from, out var reverse), Is.True);
                CollectionAssert.AreEqual(path.Reverse().ToArray(), reverse);
                Assert.That(ladder.TryGetModuleEndpointPath(from, new GridPosition(to.X, to.Deck + 1),
                    out var skipped), Is.False);
                Assert.That(skipped, Is.Empty);

                var route = bastion.FindModuleRoute(ladder.Lower.AdjacentModuleId.Value,
                    ladder.Upper.AdjacentModuleId.Value);
                Assert.That(route.IsSuccess, Is.True);
                Assert.That(route.Route.StepCount, Is.EqualTo(1));
                var step = route.Route.Steps.Single();
                Assert.That(step.PassageType, Is.EqualTo(ModulePassageType.Ladder));
                Assert.That(step.LadderSection.Lower.Address, Is.EqualTo(ladder.Lower.Address));
                Assert.That(step.LadderSection.Upper.Address, Is.EqualTo(ladder.Upper.Address));
                Assert.That(bastion.TryGetPassage(step.PassageId, out var logical), Is.True);
                Assert.That(logical.IsCargoShaftLadder, Is.True);
            }

            foreach (var side in new[] { CargoShaftSide.Left, CargoShaftSide.Right })
            {
                var bottom = new CargoShaftLandingAddress(shaft.Id, 1, side);
                var top = new CargoShaftLandingAddress(shaft.Id, height, side);
                Assert.That(ladders.Count(ladder => ladder.Side == side), Is.EqualTo(height - 1));
                Assert.That(CargoShaftDeckTopology.TryGetLadderPath(bastion, bottom, top, out var stops), Is.True);
                CollectionAssert.AreEqual(Enumerable.Range(1, height), stops.Select(stop => stop.Address.Deck));
                Assert.That(stops.All(stop => stop.Address.Side == side), Is.True);
                var route = bastion.FindModuleRoute(stops[0].AdjacentModuleId.Value,
                    stops[stops.Count - 1].AdjacentModuleId.Value);
                Assert.That(route.IsSuccess, Is.True);
                Assert.That(route.Route.StepCount, Is.EqualTo(height - 1));
                Assert.That(route.Route.Steps.All(step => step.LadderSection != null &&
                    step.LadderSection.Side == side), Is.True);
                Assert.That(CargoShaftDeckTopology.TryGetLadderPath(bastion, top, bottom, out var down), Is.True);
                CollectionAssert.AreEqual(stops.Select(stop => stop.Address).Reverse(),
                    down.Select(stop => stop.Address));
                Assert.That(CargoShaftDeckTopology.TryGetLadderPath(bastion, bottom, bottom, out var stationary),
                    Is.True);
                Assert.That(stationary.Count, Is.EqualTo(1));
            }
            Assert.That(CargoShaftDeckTopology.TryGetLadderPath(bastion, decks[0].LeftLanding.Address,
                decks[height - 1].RightLanding.Address, out var cross), Is.False);
            Assert.That(cross, Is.Empty);
            var outside = new CargoShaftLandingAddress(shaft.Id, height + 1, CargoShaftSide.Left);
            Assert.That(CargoShaftDeckTopology.TryGetLadderPath(bastion, decks[0].LeftLanding.Address,
                outside, out var nonexistent), Is.False);
            Assert.That(nonexistent, Is.Empty);
            Assert.That(CargoShaftDeckTopology.TryGetLadderPath(bastion, default,
                default, out var uninitialized), Is.False);
            Assert.That(uninitialized, Is.Empty);
            Assert.That(bastion.CargoShaftCorridorPassages.Count, Is.EqualTo(height));
            Assert.That(bastion.CargoShaftLadderPassages.Count, Is.EqualTo(2 * (height - 1)));
            Assert.That(bastion.PassageCount, Is.Zero);
            Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);
        }

        [Test]
        public void LadderStopsRemainAcrossEmptyDeckAndCabinDamageWithoutInventingRoomAccess()
        {
            var bastion = new Bastion("independent ladder stops", 3, 3);
            // Shaft against the left edge: the left ladder still exists inside
            // the shaft, but it must not offer an exit beyond the hull.
            var shaft = bastion.TryInstallModule(CreateShaft(1, 3), new GridPosition(0, 0)).Module;
            var lower = bastion.TryInstallModule(SmallRoom(), new GridPosition(1, 0)).Module;
            var upper = bastion.TryInstallModule(SmallRoom(), new GridPosition(1, 2)).Module;

            var before = CargoShaftDeckTopology.CaptureLadders(bastion);
            Assert.That(before.Count, Is.EqualTo(4));
            Assert.That(before.All(segment => !segment.SupportsModuleOnlyTransition), Is.True);
            Assert.That(before.Where(segment => segment.Side == CargoShaftSide.Left)
                .All(segment => !segment.Lower.AdjacentIsHullCell &&
                    !segment.Upper.AdjacentIsHullCell &&
                    !segment.Lower.SideBoundary.HasValue && !segment.Upper.SideBoundary.HasValue), Is.True);

            var start = new CargoShaftLandingAddress(shaft.Id, 0, CargoShaftSide.Right);
            var end = new CargoShaftLandingAddress(shaft.Id, 2, CargoShaftSide.Right);
            Assert.That(CargoShaftDeckTopology.TryGetLadderPath(bastion, start, end, out var stops), Is.True);
            Assert.That(stops[0].AdjacentModuleId, Is.EqualTo(lower.Id));
            Assert.That(stops[1].AdjacentIsHullCell, Is.True);
            Assert.That(stops[1].AdjacentModuleId, Is.Null);
            Assert.That(stops[1].SupportsModuleOnlyEndpoint, Is.False);
            Assert.That(stops[2].AdjacentModuleId, Is.EqualTo(upper.Id));
            Assert.That(bastion.FindModuleRoute(lower.Id, upper.Id).IsSuccess, Is.False);

            shaft.SetPowerMode(ModulePowerMode.Offline);
            shaft.ApplyDamage(shaft.Definition.MaxDurability);
            Assert.That(CargoShaftDeckTopology.TryGetLadderPath(bastion, start, end, out var disabled), Is.True);
            CollectionAssert.AreEqual(stops.Select(stop => stop.Address), disabled.Select(stop => stop.Address));
            Assert.That(CargoShaftDeckTopology.CaptureLadders(bastion).Count, Is.EqualTo(4));

            var middle = bastion.TryInstallModule(SmallRoom(), new GridPosition(1, 1)).Module;
            var complete = CargoShaftDeckTopology.CaptureLadders(bastion);
            Assert.That(complete.Where(segment => segment.Side == CargoShaftSide.Right)
                .All(segment => segment.SupportsModuleOnlyTransition), Is.True);
            Assert.That(complete.Where(segment => segment.Side == CargoShaftSide.Left)
                .All(segment => !segment.SupportsModuleOnlyTransition), Is.True);
            var route = bastion.FindModuleRoute(lower.Id, upper.Id);
            Assert.That(route.IsSuccess, Is.True);
            Assert.That(route.Route.StepCount, Is.EqualTo(2));
            var first = bastion.CargoShaftLadderPassages.Single(passage => passage.SourceModuleId == lower.Id);
            var second = bastion.CargoShaftLadderPassages.Single(passage => passage.TargetModuleId == upper.Id);
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, lower.Id).IsSuccess, Is.True);

            first.SetState(ModulePassageState.Blocked);
            Assert.That(bastion.FindModuleRoute(lower.Id, upper.Id).FailureReason,
                Is.EqualTo(ModuleRouteFailureReason.TraversalBlocked));
            Assert.That(bastion.TryMoveBrigade(brigade.Id, lower.Id, middle.Id, first.Id).IsSuccess, Is.False);
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var stayed), Is.True);
            Assert.That(stayed.Id, Is.EqualTo(lower.Id));
            first.SetState(ModulePassageState.Open);
            Assert.That(bastion.TryMoveBrigade(brigade.Id, lower.Id, upper.Id, first.Id).IsSuccess, Is.False);
            Assert.That(bastion.TryMoveBrigade(brigade.Id, lower.Id, middle.Id, first.Id).IsSuccess, Is.True);
            Assert.That(bastion.TryMoveBrigade(brigade.Id, middle.Id, upper.Id, second.Id).IsSuccess, Is.True);
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var arrived), Is.True);
            Assert.That(arrived.Id, Is.EqualTo(upper.Id));
            Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var typedArrival), Is.True);
            Assert.That(typedArrival, Is.EqualTo(BrigadeTraversalPosition.InModule(upper.Id)));
            Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);
            Assert.That(bastion.PassageCount, Is.Zero);

            Assert.That(bastion.TryRemoveModule(middle.Id, out _), Is.True);
            Assert.That(bastion.CargoShaftLadderPassages, Is.Empty);
            Assert.That(bastion.TryGetPassage(first.Id, out _), Is.False);
            Assert.That(bastion.TryGetPassage(second.Id, out _), Is.False);
            Assert.That(bastion.FindModuleRoute(lower.Id, upper.Id).IsSuccess, Is.False);
            Assert.That(CargoShaftDeckTopology.CaptureLadders(bastion)
                .All(segment => !segment.SupportsModuleOnlyTransition), Is.True);
            // Earlier captures are immutable.
            Assert.That(complete.Count(segment => segment.SupportsModuleOnlyTransition), Is.EqualTo(2));

            Assert.That(bastion.TryInstallModule(SmallRoom(), new GridPosition(1, 1)).IsSuccess, Is.True);
            var rebuiltIds = bastion.CargoShaftLadderPassages.Select(passage => passage.Id).ToArray();
            Assert.That(rebuiltIds.Length, Is.EqualTo(2));
            Assert.That(rebuiltIds.Contains(first.Id), Is.False);
            Assert.That(rebuiltIds.Contains(second.Id), Is.False);
            Assert.That(bastion.TryInstallModule(SmallRoom(), new GridPosition(2, 0)).IsSuccess, Is.True);
            CollectionAssert.AreEquivalent(rebuiltIds,
                bastion.CargoShaftLadderPassages.Select(passage => passage.Id));
            Assert.That(bastion.TryRemoveModule(shaft.Id, out _), Is.True);
            Assert.That(bastion.CargoShaftLadderPassages, Is.Empty);
            Assert.That(rebuiltIds.All(id => !bastion.TryGetPassage(id, out _)), Is.True);
            Assert.That(CargoShaftDeckTopology.CaptureLadders(bastion), Is.Empty);
            Assert.That(CargoShaftDeckTopology.TryGetLadderPath(bastion, start, end, out var removed), Is.False);
            Assert.That(removed, Is.Empty);
        }

        [Test]
        public void LadderAddressesDoNotConflateTallRoomsOrAdjacentShafts()
        {
            var bastion = new Bastion("ambiguous ladder endpoints", 5, 2);
            var tall = bastion.TryInstallModule(InitialModuleDefinitions.CreateCatalog()
                .GetRequired(ModuleDefinitionIds.LargeMachineRoom), new GridPosition(0, 0)).Module;
            var shaft = bastion.TryInstallModule(CreateShaft(1, 2), new GridPosition(2, 0)).Module;
            var other = bastion.TryInstallModule(CreateShaft(1, 2), new GridPosition(3, 0)).Module;
            var left = CargoShaftDeckTopology.CaptureLadders(bastion).Single(item =>
                item.ShaftModuleId == shaft.Id && item.Side == CargoShaftSide.Left);
            var right = CargoShaftDeckTopology.CaptureLadders(bastion).Single(item =>
                item.ShaftModuleId == shaft.Id && item.Side == CargoShaftSide.Right);
            Assert.That(left.Lower.AdjacentModuleId, Is.EqualTo(tall.Id));
            Assert.That(left.Upper.AdjacentModuleId, Is.EqualTo(tall.Id));
            Assert.That(left.Lower.HasOrdinaryModuleEndpoint, Is.True);
            Assert.That(left.Lower.SupportsModuleOnlyEndpoint, Is.False);
            Assert.That(left.SupportsModuleOnlyTransition, Is.False);
            Assert.That(right.Lower.AdjacentModuleId, Is.EqualTo(other.Id));
            Assert.That(right.Lower.HasOrdinaryModuleEndpoint, Is.False);
            Assert.That(right.SupportsModuleOnlyTransition, Is.False);
            var otherAddress = new CargoShaftLandingAddress(other.Id, 1, CargoShaftSide.Right);
            Assert.That(CargoShaftDeckTopology.TryGetLadderPath(bastion, right.Lower.Address, otherAddress,
                out var cross), Is.False);
            Assert.That(cross, Is.Empty);
        }

        [TestCase(3)]
        [TestCase(4)]
        public void AddressedPhaseRouteKeepsEveryIntermediateLandingEvenWithoutRooms(int height)
        {
            var bastion = new Bastion("addressed phase route", 3, height + 1);
            var shaft = bastion.TryInstallModule(CreateShaft(1, height), new GridPosition(1, 1)).Module;
            var lower = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 1)).Module;
            var upper = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, height)).Module;
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out _), Is.False);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, lower.Id).IsSuccess, Is.True);
            Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var from), Is.True);
            Assert.That(from.ModuleId, Is.EqualTo(lower.Id));
            Assert.That(from.LadderLanding.HasValue, Is.False);
            var to = BrigadeTraversalPosition.InModule(upper.Id);
            var side = CargoShaftSide.Left;

            Assert.That(bastion.CargoShaftLadderPassages, Is.Empty);
            Assert.That(bastion.FindModuleRoute(lower.Id, upper.Id).IsSuccess, Is.False);
            Assert.That(CargoShaftLadderPhaseRouter.TryFind(bastion, shaft.Id, side, from, to, out var route), Is.True);
            Assert.That(route.PhaseCount, Is.EqualTo(height - 1));
            Assert.That(route.Source, Is.EqualTo(from));
            Assert.That(route.Target, Is.EqualTo(to));
            Assert.That(route.Steps[0].From, Is.EqualTo(from));
            Assert.That(route.Steps[height - 2].To, Is.EqualTo(to));

            var current = from;
            for (int i = 0; i < route.PhaseCount; i++)
            {
                var step = route.Steps[i];
                Assert.That(step.From, Is.EqualTo(current));
                Assert.That(step.IsClimb, Is.True);
                Assert.That(step.Entry.Address.Deck, Is.EqualTo(i + 1));
                Assert.That(step.Exit.Address.Deck, Is.EqualTo(i + 2));
                Assert.That(step.Entry.Address.Side, Is.EqualTo(side));
                Assert.That(step.Exit.Address.Side, Is.EqualTo(side));
                Assert.That(CargoShaftLadderPhaseRouter.IsStepCurrent(bastion, step), Is.True);

                var expected = new System.Collections.Generic.List<GridPosition>();
                if (i == 0)
                    expected.Add(new GridPosition(0, 1));
                expected.Add(new GridPosition(1, i + 1));
                expected.Add(new GridPosition(1, i + 2));
                if (i == route.PhaseCount - 1)
                    expected.Add(new GridPosition(0, height));
                CollectionAssert.AreEqual(expected, step.PathCells);

                if (i < route.PhaseCount - 1)
                {
                    Assert.That(step.To.ModuleId.HasValue, Is.False);
                    Assert.That(step.To.LadderLanding.Value, Is.EqualTo(
                        new CargoShaftLandingAddress(shaft.Id, i + 2, side)));
                }
                current = step.To;
            }

            // The same exact sections in reverse, without a room stop in the middle.
            Assert.That(CargoShaftLadderPhaseRouter.TryFind(bastion, shaft.Id, side, to, from, out var reverse), Is.True);
            CollectionAssert.AreEqual(route.Steps.Select(step => step.Exit.Address).Reverse(),
                reverse.Steps.Select(step => step.Entry.Address));
            for (int i = 0; i < route.PhaseCount; i++)
            {
                var forward = route.Steps[i];
                var back = reverse.Steps[reverse.PhaseCount - 1 - i];
                Assert.That(back.From, Is.EqualTo(forward.To));
                Assert.That(back.To, Is.EqualTo(forward.From));
                CollectionAssert.AreEqual(forward.PathCells.Reverse(), back.PathCells);
            }

            // Captures are proposals, not movement or a work assignment.
            shaft.SetPowerMode(ModulePowerMode.Offline);
            shaft.ApplyDamage(shaft.Definition.MaxDurability);
            Assert.That(route.Steps.All(step => CargoShaftLadderPhaseRouter.IsStepCurrent(bastion, step)), Is.True);
            Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var stillThere), Is.True);
            Assert.That(stillThere, Is.EqualTo(from));
            Assert.That(lower.OccupyingBrigadeIds.Contains(brigade.Id), Is.True);
            Assert.That(upper.OccupyingBrigadeIds, Is.Empty);
            Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);
            Assert.That(bastion.PassageCount, Is.Zero);

            Assert.That(bastion.TryUndeployBrigade(brigade.Id).IsSuccess, Is.True);
            Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out _), Is.False);
            Assert.That(lower.OccupyingBrigadeIds, Is.Empty);
        }

        [Test]
        public void AddressedPhaseRouteDistinguishesLandingAccessAndRejectsCrossSideOrInventedExits()
        {
            var bastion = new Bastion("landing access", 5, 3);
            var shaft = bastion.TryInstallModule(CreateShaft(1, 3), new GridPosition(1, 0)).Module;
            var otherShaft = bastion.TryInstallModule(CreateShaft(1, 3), new GridPosition(4, 0)).Module;
            var lower = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).Module;
            var unrelated = bastion.TryInstallModule(SmallRoom(), new GridPosition(3, 2)).Module;

            var room = BrigadeTraversalPosition.InModule(lower.Id);
            var landing = BrigadeTraversalPosition.OnLadder(new CargoShaftLandingAddress(shaft.Id, 0, CargoShaftSide.Left));
            var empty = BrigadeTraversalPosition.OnLadder(new CargoShaftLandingAddress(shaft.Id, 1, CargoShaftSide.Left));
            var opposite = BrigadeTraversalPosition.OnLadder(new CargoShaftLandingAddress(shaft.Id, 1, CargoShaftSide.Right));
            var other = BrigadeTraversalPosition.OnLadder(new CargoShaftLandingAddress(otherShaft.Id, 1, CargoShaftSide.Left));
            var beyond = BrigadeTraversalPosition.OnLadder(new CargoShaftLandingAddress(shaft.Id, 3, CargoShaftSide.Left));

            Assert.That(room.IsValid && landing.IsValid && empty.IsValid, Is.True);
            Assert.That(default(BrigadeTraversalPosition).IsValid, Is.False);
            Assert.That(landing, Is.Not.EqualTo(room));
            Assert.That(empty, Is.Not.EqualTo(opposite));
            Assert.That(empty, Is.Not.EqualTo(other));
            Assert.Throws<ArgumentException>(() => BrigadeTraversalPosition.InModule(Guid.Empty));
            Assert.Throws<ArgumentException>(() => BrigadeTraversalPosition.OnLadder(default));

            bool TryRoute(BrigadeTraversalPosition from, BrigadeTraversalPosition to, out CargoShaftLadderPhaseRoute route) =>
                CargoShaftLadderPhaseRouter.TryFind(bastion, shaft.Id, CargoShaftSide.Left, from, to, out route);

            Assert.That(TryRoute(room, landing, out var access), Is.True);
            Assert.That(access.PhaseCount, Is.EqualTo(1));
            Assert.That(access.Steps[0].IsClimb, Is.False);
            CollectionAssert.AreEqual(new[] { new GridPosition(0, 0), new GridPosition(1, 0) },
                access.Steps[0].PathCells);
            Assert.That(TryRoute(landing, room, out var leave), Is.True);
            CollectionAssert.AreEqual(access.Steps[0].PathCells.Reverse(), leave.Steps[0].PathCells);

            Assert.That(TryRoute(empty, room, out var descend), Is.True);
            Assert.That(descend.PhaseCount, Is.EqualTo(1));
            Assert.That(descend.Steps[0].IsClimb, Is.True);
            Assert.That(TryRoute(empty, empty, out var stationary), Is.True);
            Assert.That(stationary.PhaseCount, Is.Zero);

            foreach (var invalid in new[] { opposite, other, beyond,
                BrigadeTraversalPosition.InModule(unrelated.Id), BrigadeTraversalPosition.InModule(shaft.Id),
                default(BrigadeTraversalPosition) })
            {
                Assert.That(TryRoute(empty, invalid, out var missing), Is.False);
                Assert.That(missing, Is.Null);
            }

            // A large room cannot be entered at an arbitrary deck by module id.
            var tall = bastion.TryInstallModule(InitialModuleDefinitions.CreateCatalog()
                .GetRequired(ModuleDefinitionIds.LargeMachineRoom), new GridPosition(2, 0)).Module;
            Assert.That(tall, Is.Not.Null);
            Assert.That(CargoShaftLadderPhaseRouter.TryFind(bastion, shaft.Id, CargoShaftSide.Right,
                opposite, BrigadeTraversalPosition.InModule(tall.Id), out _), Is.False);
        }

        [Test]
        public void AddressedPhaseRouteRevalidatesAdapterStateAndRemovedEndpoints()
        {
            var bastion = new Bastion("landing revalidation", 3, 3);
            var shaft = bastion.TryInstallModule(CreateShaft(1, 3), new GridPosition(1, 0)).Module;
            var lower = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).Module;
            var middle = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 1)).Module;
            var upper = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 2)).Module;
            var from = BrigadeTraversalPosition.InModule(lower.Id);
            var to = BrigadeTraversalPosition.InModule(upper.Id);
            Assert.That(CargoShaftLadderPhaseRouter.TryFind(bastion, shaft.Id, CargoShaftSide.Left,
                from, to, out var proposed), Is.True);
            Assert.That(proposed.PhaseCount, Is.EqualTo(2));
            Assert.That(proposed.Steps[0].To.ModuleId.HasValue, Is.False);
            Assert.That(proposed.Steps[0].To.LadderLanding.Value.Deck, Is.EqualTo(1));

            var blocked = bastion.CargoShaftLadderPassages.Single(passage => passage.SourceModuleId == lower.Id);
            blocked.SetState(ModulePassageState.Blocked);
            Assert.That(CargoShaftLadderPhaseRouter.TryFind(bastion, shaft.Id, CargoShaftSide.Left,
                from, to, out _), Is.False);
            Assert.That(CargoShaftLadderPhaseRouter.IsStepCurrent(bastion, proposed.Steps[0]), Is.False);
            Assert.That(CargoShaftLadderPhaseRouter.IsStepCurrent(bastion, proposed.Steps[1]), Is.True);
            blocked.SetState(ModulePassageState.Open);
            Assert.That(CargoShaftLadderPhaseRouter.IsStepCurrent(bastion, proposed.Steps[0]), Is.True);

            // Removing the intermediate room must not remove the landing or
            // turn it into a phantom room; removing the destination must stop the exit.
            Assert.That(bastion.TryRemoveModule(middle.Id, out _), Is.True);
            Assert.That(proposed.Steps.All(step => CargoShaftLadderPhaseRouter.IsStepCurrent(bastion, step)), Is.True);
            Assert.That(bastion.TryRemoveModule(upper.Id, out _), Is.True);
            Assert.That(CargoShaftLadderPhaseRouter.IsStepCurrent(bastion, proposed.Steps[1]), Is.False);
            Assert.That(CargoShaftLadderPhaseRouter.IsStepCurrent(bastion, proposed.Steps[0]), Is.True);
            Assert.That(bastion.TryRemoveModule(shaft.Id, out _), Is.True);
            Assert.That(CargoShaftLadderPhaseRouter.IsStepCurrent(bastion, proposed.Steps[0]), Is.False);

            // Previously captured phase positions are immutable.
            Assert.That(proposed.Steps[0].To.LadderLanding.Value.Deck, Is.EqualTo(1));
        }

        [Test]
        public void OwnedPhaseRouteKeepsBrigadeOnLandingAcrossTurnsAndPreventsRoomWork()
        {
            var bastion = new Bastion("phase landing occupancy", 3, 4);
            var shaft = bastion.TryInstallModule(CreateShaft(1, 4), new GridPosition(1, 0)).Module;
            var lower = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).Module;
            var upper = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 3)).Module;
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, lower.Id).IsSuccess, Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            var target = BrigadeTraversalPosition.InModule(upper.Id);
            var side = CargoShaftSide.Left;

            Assert.That(session.TryPlanCargoShaftLadderRoute(brigade.Id, shaft.Id, side, target, 2,
                out var route, out int scheduled), Is.True);
            Assert.That(route.PhaseCount, Is.EqualTo(3));
            Assert.That(scheduled, Is.EqualTo(1));
            Assert.That(session.TryGetLadderRoutePlan(brigade.Id, out var progress), Is.True);
            Assert.That(progress.Route, Is.SameAs(route));
            Assert.That(progress.CompletedStepCount, Is.Zero);
            Assert.That(progress.IsActive, Is.True);
            Assert.That(session.Draft.Orders.OfType<MoveBrigadeOnLadderOrder>().Count(), Is.EqualTo(1));
            Assert.That(session.TryPlanCargoShaftLadderRoute(brigade.Id, shaft.Id, side, target, 1,
                out _, out _), Is.False);
            var assessed = bastion.AssessCargoShaftLadderMove(brigade.Id, route.Steps[0]);
            Assert.That(assessed.IsAllowed, Is.True);
            Assert.Throws<InvalidOperationException>(() => bastion.CommitAssessedBrigadeMoves(new[] { assessed }));
            Assert.That(lower.OccupyingBrigadeIds.Contains(brigade.Id), Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.Zero);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var firstLanding), Is.True);
            Assert.That(firstLanding, Is.EqualTo(BrigadeTraversalPosition.OnLadder(
                new CargoShaftLandingAddress(shaft.Id, 1, side))));
            Assert.That(progress.CompletedStepCount, Is.EqualTo(1));
            Assert.That(progress.CurrentPosition, Is.EqualTo(firstLanding));
            Assert.That(progress.RemainingStepCount, Is.EqualTo(2));
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out _), Is.False);
            Assert.That(bastion.TryGetBrigadeOperationalState(brigade.Id, out var here), Is.True);
            Assert.That(here.IsDeployed, Is.True);
            Assert.That(here.IsExternal || here.IsWorking || here.CurrentModuleId.HasValue, Is.False);
            Assert.That(here.LadderLanding, Is.EqualTo(firstLanding.LadderLanding));
            Assert.That(lower.OccupyingBrigadeIds, Is.Empty);
            Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);
            Assert.That(bastion.TryStartBrigadeWork(brigade.Id).FailureReason,
                Is.EqualTo(BrigadeOperationalFailureReason.ModuleUnavailable));
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, upper.Id).IsSuccess, Is.False);
            Assert.That(bastion.TryRemoveModule(shaft.Id, out _), Is.False);

            // The cabin remains independent, and the next turn includes a
            // living brigade on the landing even though it has no module id.
            shaft.SetPowerMode(ModulePowerMode.Offline);
            shaft.ApplyDamage(shaft.Definition.MaxDurability);
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.Cycle.ActiveBrigades.Any(item => item.BrigadeId == brigade.Id), Is.True);
            // The original command survives the turn boundary. No second
            // player command is needed, and no movement has occurred yet.
            Assert.That(session.TryGetLadderRoutePlan(brigade.Id, out var samePlan), Is.True);
            Assert.That(samePlan, Is.SameAs(progress));
            Assert.That(progress.CompletedStepCount, Is.EqualTo(1));
            Assert.That(session.Draft.Orders.OfType<MoveBrigadeOnLadderOrder>().Count(), Is.EqualTo(2));
            CollectionAssert.AreEqual(new[] { 1, 2 }, session.Draft.PhaseReservations.Select(item => item.ActionPhase));
            Assert.That(session.TryPlanCargoShaftLadderRoute(brigade.Id, shaft.Id, side, target, 1,
                out _, out _), Is.False);
            Assert.That(session.TryPlanRoute(brigade.Id, upper.Id, 1).IsSuccess, Is.False);
            Assert.That(session.TryPlanMove(brigade.Id, upper.Id, 1).IsSuccess, Is.False);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var secondLanding), Is.True);
            Assert.That(secondLanding.LadderLanding.Value.Deck, Is.EqualTo(2));
            Assert.That(progress.CompletedStepCount, Is.EqualTo(2));
            Assert.That(progress.CurrentPosition, Is.EqualTo(secondLanding));
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(progress.CompletedStepCount, Is.EqualTo(3));
            Assert.That(progress.IsCompleted, Is.True);
            Assert.That(progress.IsActive, Is.False);
            Assert.That(progress.CurrentPosition, Is.EqualTo(target));
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var arrived), Is.True);
            Assert.That(arrived.Id, Is.EqualTo(upper.Id));
            Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var finalPosition), Is.True);
            Assert.That(finalPosition, Is.EqualTo(target));
            Assert.That(upper.OccupyingBrigadeIds.Contains(brigade.Id), Is.True);
            Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);
            Assert.That(bastion.TryRemoveModule(shaft.Id, out _), Is.True);
        }

        [Test]
        public void PlayerMoveFallsBackToAddressedLadderAndCanReplanFromLanding()
        {
            // The opposite room really is isolated: empty hull cells are
            // walkable now, so absent landing neighbors must be outside hull.
            var cells = Enumerable.Range(0, 4).Select(deck => new GridPosition(1, deck))
                .Concat(new[] { new GridPosition(0, 0), new GridPosition(0, 3), new GridPosition(2, 2) }).ToArray();
            var bastion = new Bastion("player ladder move", 3, 4, new BastionHullMask(3, 4, cells));
            var shaft = bastion.TryInstallModule(CreateShaft(1, 4), new GridPosition(1, 0)).Module;
            var lower = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).Module;
            var upper = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 3)).Module;
            // Keep the opposite room on a deck with no cross-shaft corridor:
            // a real corridor at the upper room is now a valid mixed route.
            var opposite = bastion.TryInstallModule(SmallRoom(), new GridPosition(2, 2)).Module;
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, lower.Id).IsSuccess, Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);

            Assert.That(bastion.FindModuleRoute(lower.Id, upper.Id).IsSuccess, Is.False);
            Assert.That(session.TryPlanMovementRoute(brigade.Id, opposite.Id, 2).IsSuccess, Is.False);
            Assert.That(session.TryPlanMovementRoute(brigade.Id, shaft.Id, 2).IsSuccess, Is.False);
            Assert.That(session.Draft.OrderCount, Is.Zero);

            var result = session.TryPlanMovementRoute(brigade.Id, upper.Id, 2);
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.RoutePlan, Is.Null);
            var plan = result.LadderRoutePlan;
            Assert.That(plan, Is.Not.Null);
            Assert.That(plan.TotalStepCount, Is.EqualTo(3));
            Assert.That(session.Draft.Orders.OfType<MoveBrigadeOnLadderOrder>().Count(), Is.EqualTo(1));
            Assert.That(session.TryPlanMovementRoute(brigade.Id, upper.Id, 2).IsSuccess, Is.False);
            Assert.That(session.Draft.OrderCount, Is.EqualTo(1));
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            session.ResolveCurrentPhase();
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(plan.CurrentPosition.LadderLanding.Value.Deck, Is.EqualTo(1));
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.Draft.OrderCount, Is.EqualTo(2));
            Assert.That(session.TryCancelCargoShaftLadderRoute(brigade.Id), Is.True);
            Assert.That(plan.IsCancelled, Is.True);
            Assert.That(session.Draft.OrderCount, Is.Zero);

            var back = session.TryPlanMovementRoute(brigade.Id, lower.Id, 1);
            Assert.That(back.IsSuccess, Is.True);
            Assert.That(back.RoutePlan, Is.Null);
            Assert.That(back.LadderRoutePlan.CurrentPosition, Is.EqualTo(plan.CurrentPosition));
            Assert.That(back.LadderRoutePlan.TotalStepCount, Is.EqualTo(1));
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var actual), Is.True);
            Assert.That(actual.Id, Is.EqualTo(lower.Id));
            Assert.That(back.LadderRoutePlan.IsCompleted, Is.True);
        }

        [Test]
        public void PlayerMoveKeepsOrdinaryCorridorRouteWhenAvailable()
        {
            var bastion = new Bastion("player corridor move", 3, 2);
            bastion.TryInstallModule(CreateShaft(1, 2), new GridPosition(1, 0));
            var left = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).Module;
            var right = bastion.TryInstallModule(SmallRoom(), new GridPosition(2, 0)).Module;
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, left.Id).IsSuccess, Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);

            var result = session.TryPlanMovementRoute(brigade.Id, right.Id, 1);
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.RoutePlan, Is.Not.Null);
            Assert.That(result.LadderRoutePlan, Is.Null);
            Assert.That(session.Draft.Orders.Single(), Is.TypeOf<MoveBrigadeOrder>());
        }

        [Test]
        public void RejectedAddressedMoveDoesNotTeleportAndCanRecoverFromLanding()
        {
            var bastion = new Bastion("phase landing recovery", 3, 3);
            var shaft = bastion.TryInstallModule(CreateShaft(1, 3), new GridPosition(1, 0)).Module;
            var lower = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).Module;
            var upper = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 2)).Module;
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, lower.Id).IsSuccess, Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            Assert.That(session.TryPlanCargoShaftLadderRoute(brigade.Id, shaft.Id, CargoShaftSide.Left,
                BrigadeTraversalPosition.InModule(upper.Id), 1, out _, out _), Is.True);
            Assert.That(session.TryGetLadderRoutePlan(brigade.Id, out var blocked), Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(bastion.TryRemoveModule(upper.Id, out _), Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.Zero);
            Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var position), Is.True);
            Assert.That(position.LadderLanding.Value.Deck, Is.EqualTo(1));
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out _), Is.False);
            Assert.That(blocked.IsBlocked, Is.True);
            Assert.That(blocked.CompletedStepCount, Is.EqualTo(1));
            Assert.That(blocked.CurrentPosition, Is.EqualTo(position));

            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(session.TryPlanCargoShaftLadderRoute(brigade.Id, shaft.Id, CargoShaftSide.Left,
                BrigadeTraversalPosition.InModule(lower.Id), 1, out _, out int scheduled), Is.True);
            Assert.That(scheduled, Is.EqualTo(1));
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var returned), Is.True);
            Assert.That(returned.Id, Is.EqualTo(lower.Id));
            Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);
        }

        [Test]
        public void CancellingContinuedLadderRouteKeepsPositionAndOnlyReleasesItsOwnReservations()
        {
            var bastion = new Bastion("cancel ladder route", 3, 4);
            var shaft = bastion.TryInstallModule(CreateShaft(1, 4), new GridPosition(1, 0)).Module;
            var lower = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).Module;
            var upper = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 3)).Module;
            var one = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            var two = new Brigade(2, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            foreach (var brigade in new[] { one, two })
            {
                Assert.That(bastion.TryAddBrigade(brigade), Is.True);
                Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, lower.Id).IsSuccess, Is.True);
            }
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            var target = BrigadeTraversalPosition.InModule(upper.Id);
            var side = CargoShaftSide.Left;
            foreach (var brigade in new[] { one, two })
                Assert.That(session.TryPlanCargoShaftLadderRoute(brigade.Id, shaft.Id, side, target, 2,
                    out _, out _), Is.True);
            Assert.That(session.TryGetLadderRoutePlan(one.Id, out var cancelled), Is.True);
            Assert.That(session.TryGetLadderRoutePlan(two.Id, out var retained), Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.TryCancelCargoShaftLadderRoute(one.Id), Is.False);
            session.ResolveCurrentPhase();
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(2));
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.Draft.OrderCount, Is.EqualTo(4));

            var oldPosition = cancelled.CurrentPosition;
            var keptOrders = session.Draft.Orders.OfType<MoveBrigadeOnLadderOrder>()
                .Where(order => order.BrigadeId == two.Id).Select(order => order.OrderId).ToArray();
            Assert.That(session.TryCancelCargoShaftLadderRoute(one.Id), Is.True);
            Assert.That(session.TryCancelCargoShaftLadderRoute(one.Id), Is.False);
            Assert.That(cancelled.IsCancelled, Is.True);
            Assert.That(cancelled.IsActive, Is.False);
            Assert.That(cancelled.CompletedStepCount, Is.EqualTo(1));
            Assert.That(session.Draft.OrderCount, Is.EqualTo(2));
            CollectionAssert.AreEquivalent(keptOrders, session.Draft.Orders.Select(order => order.OrderId));
            Assert.That(session.Draft.PhaseReservations.All(item => item.BrigadeId == two.Id), Is.True);
            Assert.That(session.Draft.PhaseReservations.Count, Is.EqualTo(2));
            Assert.That(bastion.TryGetBrigadeTraversalPosition(one.Id, out var actual), Is.True);
            Assert.That(actual, Is.EqualTo(oldPosition));

            // The cancelled brigade can receive a new route back down without
            // affecting the independently continuing second brigade.
            Assert.That(session.TryPlanCargoShaftLadderRoute(one.Id, shaft.Id, side,
                BrigadeTraversalPosition.InModule(lower.Id), 1, out _, out int scheduled), Is.True);
            Assert.That(scheduled, Is.EqualTo(1));
            Assert.That(session.TryGetLadderRoutePlan(one.Id, out var replacement), Is.True);
            Assert.That(replacement, Is.Not.SameAs(cancelled));
            Assert.That(replacement.CurrentPosition, Is.EqualTo(oldPosition));
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(2));
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(replacement.IsCompleted && retained.IsCompleted, Is.True);
            Assert.That(bastion.TryGetBrigadeLocation(one.Id, out var firstRoom), Is.True);
            Assert.That(firstRoom.Id, Is.EqualTo(lower.Id));
            Assert.That(bastion.TryGetBrigadeLocation(two.Id, out var secondRoom), Is.True);
            Assert.That(secondRoom.Id, Is.EqualTo(upper.Id));
            Assert.That(cancelled.CompletedStepCount, Is.EqualTo(1));
        }

        [Test]
        public void ContinuationBlocksBeforeDraftingIfNextLandingExitDisappeared()
        {
            var bastion = new Bastion("stale continuation", 3, 3);
            var shaft = bastion.TryInstallModule(CreateShaft(1, 3), new GridPosition(1, 0)).Module;
            var lower = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).Module;
            var upper = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 2)).Module;
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, lower.Id).IsSuccess, Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            Assert.That(session.TryPlanCargoShaftLadderRoute(brigade.Id, shaft.Id, CargoShaftSide.Left,
                BrigadeTraversalPosition.InModule(upper.Id), 2, out _, out _), Is.True);
            Assert.That(session.TryGetLadderRoutePlan(brigade.Id, out var plan), Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            session.ResolveCurrentPhase();
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(plan.CompletedStepCount, Is.EqualTo(1));
            Assert.That(bastion.TryRemoveModule(upper.Id, out _), Is.True);
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(plan.IsBlocked, Is.True);
            Assert.That(plan.IsActive, Is.False);
            Assert.That(plan.CompletedStepCount, Is.EqualTo(1));
            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(session.Draft.PhaseReservations, Is.Empty);
            Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var current), Is.True);
            Assert.That(current, Is.EqualTo(plan.CurrentPosition));
            Assert.That(current.LadderLanding.Value.Deck, Is.EqualTo(1));
            Assert.That(session.TryPlanCargoShaftLadderRoute(brigade.Id, shaft.Id, CargoShaftSide.Left,
                BrigadeTraversalPosition.InModule(lower.Id), 1, out _, out _), Is.True);
        }

        [Test]
        public void BlockedFirstLadderPhaseNeverAdvancesLaterScheduledSteps()
        {
            var bastion = new Bastion("blocked ladder sequence", 3, 4);
            var shaft = bastion.TryInstallModule(CreateShaft(1, 4), new GridPosition(1, 0)).Module;
            var rooms = Enumerable.Range(0, 4).Select(deck =>
                bastion.TryInstallModule(SmallRoom(), new GridPosition(0, deck)).Module).ToArray();
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, rooms[0].Id).IsSuccess, Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 3);
            Assert.That(session.TryPlanCargoShaftLadderRoute(brigade.Id, shaft.Id, CargoShaftSide.Left,
                BrigadeTraversalPosition.InModule(rooms[3].Id), 1, out _, out int scheduled), Is.True);
            Assert.That(scheduled, Is.EqualTo(3));
            Assert.That(session.TryGetLadderRoutePlan(brigade.Id, out var plan), Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            var blocked = bastion.CargoShaftLadderPassages.Single(passage => passage.SourceModuleId == rooms[0].Id);
            blocked.SetState(ModulePassageState.Blocked);
            for (int i = 0; i < 3; i++)
            {
                Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.Zero);
                Assert.That(plan.CompletedStepCount, Is.Zero);
                Assert.That(plan.IsBlocked, Is.True);
                Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var current), Is.True);
                Assert.That(current.Id, Is.EqualTo(rooms[0].Id));
            }
            blocked.SetState(ModulePassageState.Open);
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(plan.IsBlocked, Is.True);
        }

        [Test]
        public void UnifiedRouteCombinesDoorEmptyDeckLadderCorridorAndDoor()
        {
            var bastion = new Bastion("mixed traversal", 5, 4);
            var shaft = bastion.TryInstallModule(CreateShaft(1, 4), new GridPosition(2, 0)).Module;
            var source = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).Module;
            var lower = bastion.TryInstallModule(SmallRoom(), new GridPosition(1, 0)).Module;
            var upper = bastion.TryInstallModule(SmallRoom(), new GridPosition(1, 3)).Module;
            var opposite = bastion.TryInstallModule(SmallRoom(), new GridPosition(3, 3)).Module;
            var target = bastion.TryInstallModule(SmallRoom(), new GridPosition(4, 3)).Module;
            var firstDoor = bastion.TryInstallPassage(source.Id, lower.Id,
                new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0)),
                ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional).Passage;
            var lastDoor = bastion.TryInstallPassage(opposite.Id, target.Id,
                new GridBoundarySegment(new GridPosition(3, 3), new GridPosition(4, 3)),
                ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional).Passage;
            Assert.That(firstDoor, Is.Not.Null);
            Assert.That(lastDoor, Is.Not.Null);
            firstDoor.SetState(ModulePassageState.Open);
            lastDoor.SetState(ModulePassageState.Open);
            var corridor = bastion.CargoShaftCorridorPassages.Single();
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, source.Id).IsSuccess, Is.True);

            var from = BrigadeTraversalPosition.InModule(source.Id);
            var to = BrigadeTraversalPosition.InModule(target.Id);
            Assert.That(bastion.FindModuleRoute(source.Id, target.Id).IsSuccess, Is.False);
            Assert.That(CargoShaftLadderPhaseRouter.TryFindToModule(bastion, from, target.Id, out _), Is.False);
            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, from, to, out var route), Is.True);
            Assert.That(route.PhaseCount, Is.EqualTo(6));
            Assert.That(route.Source, Is.EqualTo(from));
            Assert.That(route.Target, Is.EqualTo(to));
            CollectionAssert.AreEqual(new[]
            {
                BrigadeTraversalPosition.InModule(lower.Id),
                BrigadeTraversalPosition.OnLadder(new CargoShaftLandingAddress(shaft.Id, 1, CargoShaftSide.Left)),
                BrigadeTraversalPosition.OnLadder(new CargoShaftLandingAddress(shaft.Id, 2, CargoShaftSide.Left)),
                BrigadeTraversalPosition.InModule(upper.Id),
                BrigadeTraversalPosition.InModule(opposite.Id),
                to
            }, route.Steps.Select(step => step.To));
            CollectionAssert.AreEqual(new[] { firstDoor.Id, corridor.Id, lastDoor.Id },
                route.Steps.Where(step => step.ModuleStep != null).Select(step => step.ModuleStep.PassageId));
            Assert.That(route.Steps.Skip(1).Take(3).All(step =>
                step.LadderStep != null && step.LadderStep.IsClimb), Is.True);
            Assert.That(route.Steps.All(step => (step.ModuleStep == null) != (step.LadderStep == null)), Is.True);
            CollectionAssert.AreEqual(new[] { from }.Concat(route.Steps.Take(5).Select(step => step.To)),
                route.Steps.Select(step => step.From));
            Assert.That(route.Steps.All(step => BrigadeTraversalRouteFinder.IsStepCurrent(bastion, step)), Is.True);
            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, from, to, out var repeated), Is.True);
            CollectionAssert.AreEqual(route.Steps.Select(step => step.To), repeated.Steps.Select(step => step.To));

            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, route.Steps[1].To, to,
                out var remaining), Is.True);
            Assert.That(remaining.PhaseCount, Is.EqualTo(4));
            CollectionAssert.AreEqual(route.Steps.Skip(2).Select(step => step.To),
                remaining.Steps.Select(step => step.To));

            corridor.SetState(ModulePassageState.Blocked);
            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, from, to, out _), Is.False);
            Assert.That(BrigadeTraversalRouteFinder.IsStepCurrent(bastion, route.Steps[4]), Is.False);
            corridor.SetState(ModulePassageState.Open);
            firstDoor.SetState(ModulePassageState.Blocked);
            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, from, to, out _), Is.False);
            Assert.That(BrigadeTraversalRouteFinder.IsStepCurrent(bastion, route.Steps[0]), Is.False);
            firstDoor.SetState(ModulePassageState.Open);
            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, to, from, out var reverse), Is.True);
            Assert.That(reverse.PhaseCount, Is.EqualTo(6));

            Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var unchanged), Is.True);
            Assert.That(unchanged, Is.EqualTo(from));
            Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);
            Assert.That(bastion.PassageCount, Is.EqualTo(2));
        }

        [Test]
        public void UnifiedRouteConnectsTwoIndependentShaftsOnlyThroughRealRoom()
        {
            var bastion = new Bastion("two shafts", 5, 4);
            var first = bastion.TryInstallModule(CreateShaft(1, 3), new GridPosition(1, 0)).Module;
            var second = bastion.TryInstallModule(CreateShaft(1, 2), new GridPosition(3, 2)).Module;
            var source = bastion.TryInstallModule(SmallRoom(), new GridPosition(2, 0)).Module;
            var connection = bastion.TryInstallModule(SmallRoom(), new GridPosition(2, 2)).Module;
            var target = bastion.TryInstallModule(SmallRoom(), new GridPosition(2, 3)).Module;
            var from = BrigadeTraversalPosition.InModule(source.Id);
            var to = BrigadeTraversalPosition.InModule(target.Id);

            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, from, to, out var route), Is.True);
            Assert.That(route.PhaseCount, Is.EqualTo(3));
            Assert.That(route.Steps[0].To, Is.EqualTo(BrigadeTraversalPosition.OnLadder(
                new CargoShaftLandingAddress(first.Id, 1, CargoShaftSide.Right))));
            Assert.That(route.Steps[1].To, Is.EqualTo(BrigadeTraversalPosition.InModule(connection.Id)));
            // The final adjacent-room transition preserves the existing module adapter.
            Assert.That(route.Steps[2].ModuleStep.LadderSection.ShaftModuleId, Is.EqualTo(second.Id));
            Assert.That(route.Steps[2].ModuleStep.LadderSection.Side, Is.EqualTo(CargoShaftSide.Left));
            Assert.That(route.Steps[2].To, Is.EqualTo(to));

            Assert.That(bastion.TryRemoveModule(connection.Id, out _), Is.True);
            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, from, to, out _), Is.False);
            Assert.That(BrigadeTraversalRouteFinder.IsStepCurrent(bastion, route.Steps[1]), Is.False);
            Assert.That(BrigadeTraversalRouteFinder.IsStepCurrent(bastion, route.Steps[2]), Is.False);
        }

        [Test]
        public void UnifiedRouteHonorsBlockedAdapterEvenBetweenAddressedLandings()
        {
            var bastion = new Bastion("blocked unified section", 3, 3);
            var shaft = bastion.TryInstallModule(CreateShaft(1, 3), new GridPosition(1, 0)).Module;
            var lower = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).Module;
            var middle = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 1)).Module;
            var upper = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 2)).Module;
            var from = BrigadeTraversalPosition.InModule(lower.Id);
            var to = BrigadeTraversalPosition.InModule(upper.Id);
            var bottomLanding = BrigadeTraversalPosition.OnLadder(
                new CargoShaftLandingAddress(shaft.Id, 0, CargoShaftSide.Left));
            var topLanding = BrigadeTraversalPosition.OnLadder(
                new CargoShaftLandingAddress(shaft.Id, 2, CargoShaftSide.Left));

            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, from, to, out var rooms), Is.True);
            Assert.That(rooms.PhaseCount, Is.EqualTo(2));
            Assert.That(rooms.Steps.All(step => step.ModuleStep?.LadderSection != null), Is.True);
            Assert.That(rooms.Steps[0].To, Is.EqualTo(BrigadeTraversalPosition.InModule(middle.Id)));
            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, bottomLanding, topLanding, out var landings), Is.True);
            Assert.That(landings.PhaseCount, Is.EqualTo(2));
            var blocked = bastion.CargoShaftLadderPassages.Single(passage => passage.SourceModuleId == lower.Id);
            blocked.SetState(ModulePassageState.Blocked);
            Assert.That(BrigadeTraversalRouteFinder.IsStepCurrent(bastion, rooms.Steps[0]), Is.False);
            Assert.That(BrigadeTraversalRouteFinder.IsStepCurrent(bastion, landings.Steps[0]), Is.False);
            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, from, to, out _), Is.False);
            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, bottomLanding, topLanding, out _), Is.False);
            blocked.SetState(ModulePassageState.Open);
            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, bottomLanding, topLanding, out _), Is.True);
        }

        [Test]
        public void UnifiedRouteRejectsPhantomNodesAndDoesNotGuessDeckInsideTallRoom()
        {
            var bastion = new Bastion("unified endpoints", 5, 3);
            var shaft = bastion.TryInstallModule(CreateShaft(1, 3), new GridPosition(1, 0)).Module;
            var lower = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).Module;
            var tall = bastion.TryInstallModule(InitialModuleDefinitions.CreateCatalog()
                .GetRequired(ModuleDefinitionIds.LargeMachineRoom), new GridPosition(2, 0)).Module;
            var from = BrigadeTraversalPosition.InModule(lower.Id);
            var landing = BrigadeTraversalPosition.OnLadder(
                new CargoShaftLandingAddress(shaft.Id, 0, CargoShaftSide.Left));
            var opposite = BrigadeTraversalPosition.OnLadder(
                new CargoShaftLandingAddress(shaft.Id, 0, CargoShaftSide.Right));

            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, from, landing, out var access), Is.True);
            Assert.That(access.PhaseCount, Is.EqualTo(1));
            Assert.That(access.Steps[0].LadderStep.IsClimb, Is.False);
            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, opposite, opposite, out var stationary), Is.True);
            Assert.That(stationary.Steps, Is.Empty);
            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, from, opposite, out _), Is.False);
            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, opposite,
                BrigadeTraversalPosition.InModule(tall.Id), out _), Is.False);

            foreach (var invalid in new[]
            {
                default(BrigadeTraversalPosition),
                BrigadeTraversalPosition.InModule(shaft.Id),
                BrigadeTraversalPosition.InModule(Guid.NewGuid()),
                BrigadeTraversalPosition.OnLadder(new CargoShaftLandingAddress(shaft.Id, 3, CargoShaftSide.Left))
            })
            {
                Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, from, invalid, out var missing), Is.False);
                Assert.That(missing, Is.Null);
                Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, invalid, invalid, out _), Is.False);
            }
        }

        [Test]
        public void UnifiedRouteDoesNotReverseOneWayDoor()
        {
            var bastion = new Bastion("one way mixed route", 3, 3);
            bastion.TryInstallModule(CreateShaft(1, 3), new GridPosition(2, 0));
            var source = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).Module;
            var lower = bastion.TryInstallModule(SmallRoom(), new GridPosition(1, 0)).Module;
            var upper = bastion.TryInstallModule(SmallRoom(), new GridPosition(1, 2)).Module;
            var door = bastion.TryInstallPassage(source.Id, lower.Id,
                new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0)),
                ModulePassageType.Door, ModulePassageTraversalMode.SourceToTargetOnly);
            Assert.That(door.IsSuccess, Is.True);

            var from = BrigadeTraversalPosition.InModule(source.Id);
            var to = BrigadeTraversalPosition.InModule(upper.Id);
            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, from, to, out var route), Is.True);
            Assert.That(route.PhaseCount, Is.EqualTo(3));
            Assert.That(route.Steps[0].ModuleStep.PassageId, Is.EqualTo(door.Passage.Id));
            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, to, from, out _), Is.False);
        }

        [Test]
        public void PlayerMixedRouteCommitsBothOrderTypesOverFourTurns()
        {
            var fixture = CreateMixedTraversalFixture();
            var bastion = fixture.Bastion;
            var brigade = DeployRecruit(bastion, fixture.Source.Id, 1);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);

            var result = session.TryPlanMovementRoute(brigade.Id, fixture.Target.Id, 2);
            Assert.That(result.IsSuccess, Is.True, result.FailureReason.ToString());
            var plan = result.TraversalRoutePlan;
            Assert.That(plan, Is.Not.Null);
            Assert.That(result.RoutePlan, Is.Null);
            Assert.That(result.LadderRoutePlan, Is.Null);
            Assert.That(plan.TotalStepCount, Is.EqualTo(6));
            Assert.That(session.TryGetTraversalRoutePlan(brigade.Id, out var owned), Is.True);
            Assert.That(owned, Is.SameAs(plan));
            Assert.That(session.Draft.Orders.Single(), Is.TypeOf<MoveBrigadeOrder>());
            Assert.That(session.Draft.PhaseReservations.Single().ActionPhase, Is.EqualTo(2));
            Assert.That(session.TryPlanRoute(brigade.Id, fixture.Lower.Id, 1).IsSuccess, Is.False);
            Assert.That(session.TryPlanMove(brigade.Id, fixture.Lower.Id, 1).IsSuccess, Is.False);
            Assert.That(session.TryPlanCargoShaftLadderRoute(brigade.Id, fixture.Shaft.Id, CargoShaftSide.Left,
                BrigadeTraversalPosition.InModule(fixture.Upper.Id), 1, out _, out _), Is.False);
            Assert.That(session.TryPlanTraversalRoute(brigade.Id,
                BrigadeTraversalPosition.InModule(fixture.Lower.Id), 1).IsSuccess, Is.False);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.TryCancelTraversalRoute(brigade.Id), Is.False);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.Zero);
            Assert.That(plan.CompletedStepCount, Is.Zero);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(plan.CurrentPosition, Is.EqualTo(BrigadeTraversalPosition.InModule(fixture.Lower.Id)));

            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.Draft.Orders.Count(), Is.EqualTo(2));
            Assert.That(session.Draft.Orders.All(order => order is MoveBrigadeOnLadderOrder), Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            for (int deck = 1; deck <= 2; deck++)
            {
                Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
                var expected = BrigadeTraversalPosition.OnLadder(
                    new CargoShaftLandingAddress(fixture.Shaft.Id, deck, CargoShaftSide.Left));
                Assert.That(plan.CurrentPosition, Is.EqualTo(expected));
                Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var actual), Is.True);
                Assert.That(actual, Is.EqualTo(expected));
                Assert.That(fixture.Shaft.OccupyingBrigadeIds, Is.Empty);
            }

            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            CollectionAssert.AreEqual(new[] { typeof(MoveBrigadeOnLadderOrder), typeof(MoveBrigadeOrder) },
                session.Draft.PhaseReservations.OrderBy(item => item.ActionPhase)
                    .Select(item => session.Draft.Orders.Single(order => order.OrderId == item.OrderId).GetType()));
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(plan.CurrentPosition, Is.EqualTo(BrigadeTraversalPosition.InModule(fixture.Upper.Id)));
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(plan.CurrentPosition, Is.EqualTo(BrigadeTraversalPosition.InModule(fixture.Opposite.Id)));

            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.Draft.Orders.Single(), Is.TypeOf<MoveBrigadeOrder>());
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(plan.IsCompleted, Is.True);
            Assert.That(plan.CompletedStepCount, Is.EqualTo(6));
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var destination), Is.True);
            Assert.That(destination.Id, Is.EqualTo(fixture.Target.Id));
        }

        [Test]
        public void CancelMixedRouteAtLandingKeepsOtherBrigadesAndAllowsMixedReturn()
        {
            var fixture = CreateMixedTraversalFixture();
            var bastion = fixture.Bastion;
            var one = DeployRecruit(bastion, fixture.Source.Id, 1);
            var two = DeployRecruit(bastion, fixture.Source.Id, 2);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            var first = session.TryPlanMovementRoute(one.Id, fixture.Target.Id, 1).TraversalRoutePlan;
            var second = session.TryPlanMovementRoute(two.Id, fixture.Target.Id, 1).TraversalRoutePlan;
            Assert.That(first, Is.Not.Null);
            Assert.That(second, Is.Not.Null);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(2));
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(2));
            Assert.That(first.CurrentPosition.LadderLanding.Value.Deck, Is.EqualTo(1));
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            var kept = session.Draft.PhaseReservations.Where(item => item.BrigadeId == two.Id)
                .Select(item => item.OrderId).ToArray();

            Assert.That(session.TryCancelTraversalRoute(one.Id), Is.True);
            Assert.That(session.TryCancelTraversalRoute(one.Id), Is.False);
            Assert.That(first.IsCancelled, Is.True);
            Assert.That(first.CompletedStepCount, Is.EqualTo(2));
            CollectionAssert.AreEquivalent(kept, session.Draft.Orders.Select(order => order.OrderId));
            Assert.That(session.Draft.PhaseReservations.All(item => item.BrigadeId == two.Id), Is.True);

            var replacement = session.TryPlanMovementRoute(one.Id, fixture.Source.Id, 1).TraversalRoutePlan;
            Assert.That(replacement, Is.Not.Null);
            Assert.That(replacement.CurrentPosition, Is.EqualTo(first.CurrentPosition));
            Assert.That(replacement.TotalStepCount, Is.EqualTo(2));
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(2));
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(2));
            Assert.That(replacement.IsCompleted, Is.True);
            Assert.That(second.CompletedStepCount, Is.EqualTo(4));
            Assert.That(second.IsActive, Is.True);
            Assert.That(first.CompletedStepCount, Is.EqualTo(2));
            Assert.That(bastion.TryGetBrigadeLocation(one.Id, out var returned), Is.True);
            Assert.That(returned.Id, Is.EqualTo(fixture.Source.Id));
        }

        [Test]
        public void RejectedMixedDoorStepDoesNotAdvanceLaterLadderOrRestartNextTurn()
        {
            var fixture = CreateMixedTraversalFixture();
            var bastion = fixture.Bastion;
            var brigade = DeployRecruit(bastion, fixture.Source.Id, 1);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            var plan = session.TryPlanMovementRoute(brigade.Id, fixture.Target.Id, 1).TraversalRoutePlan;
            Assert.That(plan, Is.Not.Null);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            fixture.FirstDoor.SetState(ModulePassageState.Blocked);
            for (int phase = 1; phase <= 2; phase++)
            {
                Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.Zero);
                Assert.That(plan.IsBlocked, Is.True);
                Assert.That(plan.CompletedStepCount, Is.Zero);
                Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var current), Is.True);
                Assert.That(current.Id, Is.EqualTo(fixture.Source.Id));
            }
            fixture.FirstDoor.SetState(ModulePassageState.Open);
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(session.Draft.PhaseReservations, Is.Empty);
            Assert.That(plan.IsBlocked, Is.True);
            var replacement = session.TryPlanMovementRoute(brigade.Id, fixture.Target.Id, 1);
            Assert.That(replacement.IsSuccess, Is.True);
            Assert.That(replacement.TraversalRoutePlan, Is.Not.SameAs(plan));
        }

        [Test]
        public void MixedRouteStopsBeforeNextTurnWhenCorridorBecomesBlocked()
        {
            var fixture = CreateMixedTraversalFixture();
            var bastion = fixture.Bastion;
            var brigade = DeployRecruit(bastion, fixture.Source.Id, 1);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            var plan = session.TryPlanMovementRoute(brigade.Id, fixture.Target.Id, 1).TraversalRoutePlan;
            Assert.That(plan, Is.Not.Null);
            for (int turn = 1; turn <= 2; turn++)
            {
                Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
                Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
                Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
                if (turn == 1)
                    Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            }
            Assert.That(plan.CompletedStepCount, Is.EqualTo(4));
            Assert.That(plan.CurrentPosition, Is.EqualTo(BrigadeTraversalPosition.InModule(fixture.Upper.Id)));
            fixture.Corridor.SetState(ModulePassageState.Blocked);
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(plan.IsBlocked, Is.True);
            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(session.Draft.PhaseReservations, Is.Empty);
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var current), Is.True);
            Assert.That(current.Id, Is.EqualTo(fixture.Upper.Id));
            fixture.Corridor.SetState(ModulePassageState.Open);
            var resumed = session.TryPlanMovementRoute(brigade.Id, fixture.Target.Id, 1);
            Assert.That(resumed.IsSuccess, Is.True);
            Assert.That(resumed.RoutePlan, Is.Not.Null);
            Assert.That(plan.CompletedStepCount, Is.EqualTo(4));
        }

        [Test]
        public void ExplicitTraversalCanEndAtExactLandingWithoutOccupyingShaft()
        {
            var fixture = CreateMixedTraversalFixture();
            var brigade = DeployRecruit(fixture.Bastion, fixture.Source.Id, 1);
            var session = new BastionTurnSession(fixture.Bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            var target = BrigadeTraversalPosition.OnLadder(
                new CargoShaftLandingAddress(fixture.Shaft.Id, 1, CargoShaftSide.Left));
            var result = session.TryPlanTraversalRoute(brigade.Id, target, 1);
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.TraversalRoutePlan.TotalStepCount, Is.EqualTo(2));
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(result.TraversalRoutePlan.IsCompleted, Is.True);
            Assert.That(fixture.Bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var actual), Is.True);
            Assert.That(actual, Is.EqualTo(target));
            Assert.That(fixture.Shaft.OccupyingBrigadeIds, Is.Empty);
        }

        private static (Bastion Bastion, ModuleInstance Shaft, ModuleInstance Source, ModuleInstance Lower,
            ModuleInstance Upper, ModuleInstance Opposite, ModuleInstance Target, ModulePassage FirstDoor,
            ModulePassage Corridor) CreateMixedTraversalFixture()
        {
            var bastion = new Bastion("mixed traversal execution", 5, 4);
            var shaft = bastion.TryInstallModule(CreateShaft(1, 4), new GridPosition(2, 0)).Module;
            var source = bastion.TryInstallModule(SmallRoom(), new GridPosition(0, 0)).Module;
            var lower = bastion.TryInstallModule(SmallRoom(), new GridPosition(1, 0)).Module;
            var upper = bastion.TryInstallModule(SmallRoom(), new GridPosition(1, 3)).Module;
            var opposite = bastion.TryInstallModule(SmallRoom(), new GridPosition(3, 3)).Module;
            var target = bastion.TryInstallModule(SmallRoom(), new GridPosition(4, 3)).Module;
            var first = bastion.TryInstallPassage(source.Id, lower.Id,
                new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0)),
                ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional);
            var last = bastion.TryInstallPassage(opposite.Id, target.Id,
                new GridBoundarySegment(new GridPosition(3, 3), new GridPosition(4, 3)),
                ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional);
            Assert.That(first.IsSuccess && last.IsSuccess, Is.True);
            return (bastion, shaft, source, lower, upper, opposite, target,
                first.Passage, bastion.CargoShaftCorridorPassages.Single());
        }

        private static Brigade DeployRecruit(Bastion bastion, Guid moduleId, int number)
        {
            var brigade = new Brigade(number, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, moduleId).IsSuccess, Is.True);
            return brigade;
        }

        private static ModuleDefinition CreateShaft(int width, int height) =>
            new ModuleDefinition("test.cargo-shaft", "test.cargo-shaft.name",
                ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(width, height),
                1, 1, 100, 60, 25, 0, 0, 0, new CrewRequirement(0, 0, 0), null);

        private static ModuleDefinition SmallRoom() =>
            InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
    }
}
