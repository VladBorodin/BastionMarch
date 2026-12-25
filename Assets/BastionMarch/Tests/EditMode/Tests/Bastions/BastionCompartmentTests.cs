using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Orders;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionCompartmentTests
    {
        [Test]
        public void MandatoryDoorsRespectFootprintAndHullAndKeepTheirIdentity()
        {
            // A two-by-two module retains doors along its outer wall on both
            // decks. Its own internal grid lines are not partitions.
            var bastion = new Bastion("standard perimeter", 4, 2, new BastionHullMask(4, 2,
                new[] { new GridPosition(0, 0), new GridPosition(1, 0), new GridPosition(2, 0),
                    new GridPosition(0, 1), new GridPosition(1, 1), new GridPosition(2, 1),
                    new GridPosition(3, 1) }));
            GridBoundarySegment Wall(int x, int deck) => new GridBoundarySegment(
                new GridPosition(x, deck), new GridPosition(x + 1, deck));
            Assert.That(bastion.CompartmentDoors.Count, Is.EqualTo(5));
            Assert.That(bastion.TryGetCompartmentDoorAtBoundary(Wall(1, 0), out var retained), Is.True);
            retained.SetState(ModulePassageState.Closed);
            var merged = bastion.TryInstallModule(InitialModuleDefinitions.CreateCatalog()
                .GetRequired(ModuleDefinitionIds.LargeMachineRoom), new GridPosition(0, 0));
            Assert.That(merged.IsSuccess, Is.True);
            Assert.That(bastion.CompartmentDoors.Count, Is.EqualTo(3));
            Assert.That(bastion.TryGetCompartmentDoorAtBoundary(Wall(0, 0), out _), Is.False);
            Assert.That(bastion.TryGetCompartmentDoorAtBoundary(Wall(0, 1), out _), Is.False);
            Assert.That(bastion.TryGetCompartmentDoorAtBoundary(Wall(2, 0), out _), Is.False);
            Assert.That(bastion.TryGetCompartmentDoorAtBoundary(Wall(1, 0), out var same), Is.True);
            Assert.That(same, Is.SameAs(retained));
            Assert.That(same.State, Is.EqualTo(ModulePassageState.Closed));
            Assert.That(bastion.TryGetCompartmentDoorAtBoundary(Wall(1, 1), out var upstairs), Is.True);
            Assert.That(upstairs.IsStandard, Is.True);
            Assert.That(bastion.TryGetCompartmentDoorAtBoundary(
                new GridBoundarySegment(new GridPosition(2, 0), new GridPosition(2, 1)), out _), Is.False);

            Assert.That(bastion.TryRemoveModule(merged.Module.Id, out _), Is.True);
            Assert.That(bastion.CompartmentDoors.Count, Is.EqualTo(5));
            Assert.That(bastion.TryGetCompartmentDoorAtBoundary(Wall(0, 0), out var restored), Is.True);
            Assert.That(restored.IsStandard, Is.True);
            Assert.That(bastion.TryGetCompartmentDoorAtBoundary(Wall(1, 0), out same), Is.True);
            Assert.That(same, Is.SameAs(retained));
        }

        [Test]
        public void ExplicitModuleDoorReplacesDefaultWithoutParallelRouteAndRemovalRestoresDefault()
        {
            var bastion = new Bastion("standard replacement", 2, 1);
            var left = InstallRoom(bastion, new GridPosition(0, 0));
            var right = InstallRoom(bastion, new GridPosition(1, 0));
            var boundary = new GridBoundarySegment(left.Position, right.Position);
            var from = BrigadeTraversalPosition.InModule(left.Id);
            var to = BrigadeTraversalPosition.InModule(right.Id);
            Assert.That(bastion.TryGetCompartmentDoorAtBoundary(boundary, out var standard), Is.True);
            Assert.That(standard.IsStandard, Is.True);
            Assert.That(BrigadeTraversalRouteFinder.TryFindForMovement(bastion, from, to, out var initial), Is.True);
            Assert.That(initial.Steps.Single().CompartmentStep.DoorId, Is.EqualTo(standard.Id));
            var replacement = bastion.TryInstallPassage(left.Id, right.Id, boundary,
                ModulePassageType.Door, ModulePassageTraversalMode.SourceToTargetOnly);
            Assert.That(replacement.IsSuccess, Is.True);
            Assert.That(bastion.TryGetCompartmentDoorAtBoundary(boundary, out _), Is.False);
            Assert.That(bastion.CompartmentDoors, Is.Empty);
            Assert.That(bastion.TryGetCompartmentDoor(standard.Id, out _), Is.False);
            Assert.That(BrigadeTraversalRouteFinder.IsStepCurrent(bastion, initial.Steps.Single()), Is.False);
            replacement.Passage.SetState(ModulePassageState.Open);
            Assert.That(BrigadeTraversalRouteFinder.TryFindForMovement(bastion, from, to, out var upgraded), Is.True);
            Assert.That(upgraded.Steps.Single().ModuleStep.PassageId, Is.EqualTo(replacement.Passage.Id));
            Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(bastion, to, from, out _), Is.False);
            replacement.Passage.SetState(ModulePassageState.Closed);
            Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(bastion, from, to, out _), Is.False);

            Assert.That(bastion.TryRemovePassage(replacement.Passage.Id, out _), Is.True);
            Assert.That(bastion.TryGetCompartmentDoorAtBoundary(boundary, out var restored), Is.True);
            Assert.That(restored.Id, Is.Not.EqualTo(standard.Id));
            Assert.That(restored.IsStandard, Is.True);
            Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(bastion, to, from, out _), Is.True);
        }

        [Test]
        public void PlayerCanMoveBetweenRoomsThroughMandatoryDoorsAndEmptyCells()
        {
            var bastion = new Bastion("standard movement", 4, 1);
            var left = InstallRoom(bastion, new GridPosition(0, 0));
            var middle = InstallRoom(bastion, new GridPosition(1, 0));
            var right = InstallRoom(bastion, new GridPosition(3, 0));
            var brigade = DeployRecruit(bastion, left.Id);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);

            var result = session.TryPlanMovementRoute(brigade.Id, right.Id, 1);
            Assert.That(result.IsSuccess, Is.True, result.FailureReason.ToString());
            Assert.That(result.TraversalRoutePlan.TotalStepCount, Is.EqualTo(3));
            Assert.That(session.Draft.Orders.All(order => order is MoveBrigadeThroughCompartmentOrder), Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var firstRoom), Is.True);
            Assert.That(firstRoom.Id, Is.EqualTo(middle.Id));
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            AssertEmptyPlacement(bastion, brigade, new GridPosition(2, 0));
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var arrived), Is.True);
            Assert.That(arrived.Id, Is.EqualTo(right.Id));
        }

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

        [Test]
        public void EmptyRouteHasStandardDoorsAndHonorsReplacementStateAndDirection()
        {
            var bastion = new Bastion("empty route", 4, 1);
            var cells = Enumerable.Range(0, 4).Select(x => new GridPosition(x, 0)).ToArray();
            var source = InstallRoom(bastion, cells[0]);
            var target = InstallRoom(bastion, cells[3]);
            var from = BrigadeTraversalPosition.InModule(source.Id);
            var to = BrigadeTraversalPosition.InModule(target.Id);
            Assert.That(bastion.CompartmentDoors.Count, Is.EqualTo(3));
            Assert.That(bastion.CompartmentDoors.All(door => door.IsStandard &&
                door.TraversalMode == ModulePassageTraversalMode.Bidirectional), Is.True);
            Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(bastion, from, to, out var initial), Is.True);
            Assert.That(initial.PhaseCount, Is.EqualTo(3));
            var first = InstallDoor(bastion, cells[0], cells[1], ModulePassageTraversalMode.SourceToTargetOnly);
            var middle = InstallDoor(bastion, cells[1], cells[2]);
            var last = InstallDoor(bastion, cells[2], cells[3]);

            Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(bastion, from, to, out var route), Is.True);
            Assert.That(route.PhaseCount, Is.EqualTo(3));
            CollectionAssert.AreEqual(new[] { first.Id, middle.Id, last.Id },
                route.Steps.Select(step => step.CompartmentStep.DoorId.Value));
            Assert.That(route.Steps[0].To, Is.EqualTo(BrigadeTraversalPosition.InEmptyCompartment(cells[1])));
            Assert.That(route.Steps[1].To, Is.EqualTo(BrigadeTraversalPosition.InEmptyCompartment(cells[2])));
            CollectionAssert.AreEqual(new[] { cells[1], cells[2] }, route.Steps[1].CompartmentStep.PathCells);
            Assert.That(route.Steps.All(step => BrigadeTraversalRouteFinder.IsStepCurrent(bastion, step)), Is.True);
            Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(bastion, to, from, out _), Is.False);
            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, from, to, out _), Is.False);
            Assert.That(bastion.PassageCount, Is.Zero);

            middle.SetState(ModulePassageState.Closed);
            Assert.That(BrigadeTraversalRouteFinder.IsStepCurrent(bastion, route.Steps[1]), Is.False);
            Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(bastion, from, to, out _), Is.False);
            middle.SetState(ModulePassageState.Blocked);
            Assert.That(BrigadeTraversalRouteFinder.IsStepCurrent(bastion, route.Steps[1]), Is.False);
            Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(bastion, from, to, out _), Is.False);
            middle.SetState(ModulePassageState.Open);
            Assert.That(BrigadeTraversalRouteFinder.IsStepCurrent(bastion, route.Steps[1]), Is.True);

            var empty = BrigadeTraversalPosition.InEmptyCompartment(cells[1]);
            Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(bastion, empty, empty, out var stay), Is.True);
            Assert.That(stay.PhaseCount, Is.Zero);
            var outside = BrigadeTraversalPosition.InEmptyCompartment(new GridPosition(4, 0));
            Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(bastion, outside, outside, out _), Is.False);
        }

        [Test]
        public void CompartmentDoorKeepsItsAddressUntilConstructionRemovesThePartition()
        {
            var bastion = new Bastion("door identity", 4, 2);
            var a = new GridPosition(0, 0);
            var b = new GridPosition(1, 0);
            var boundary = new GridBoundarySegment(a, b);
            var door = InstallDoor(bastion, a, b);
            var from = BrigadeTraversalPosition.InEmptyCompartment(a);
            var to = BrigadeTraversalPosition.InEmptyCompartment(b);
            Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(bastion, from, to, out var original), Is.True);
            door.SetState(ModulePassageState.Blocked);
            var first = InstallRoom(bastion, a);
            var second = InstallRoom(bastion, b);
            Assert.That(bastion.TryGetCompartmentDoorAtBoundary(boundary, out var retained), Is.True);
            Assert.That(retained, Is.SameAs(door));
            Assert.That(retained.State, Is.EqualTo(ModulePassageState.Blocked));
            Assert.That(bastion.TryInstallPassage(first.Id, second.Id, boundary,
                ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional).IsSuccess, Is.False);
            retained.SetState(ModulePassageState.Open);
            Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(bastion,
                BrigadeTraversalPosition.InModule(first.Id), BrigadeTraversalPosition.InModule(second.Id),
                out var occupied), Is.True);
            Assert.That(occupied.Steps.Single().CompartmentStep.DoorId, Is.EqualTo(door.Id));
            Assert.That(BrigadeTraversalRouteFinder.IsStepCurrent(bastion, original.Steps[0]), Is.False);

            Assert.That(bastion.TryRemoveModule(first.Id, out _), Is.True);
            Assert.That(bastion.TryRemoveModule(second.Id, out _), Is.True);
            Assert.That(BrigadeTraversalRouteFinder.IsStepCurrent(bastion, original.Steps[0]), Is.True);
            var large = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.LargeMachineRoom);
            var merged = bastion.TryInstallModule(large, a);
            Assert.That(merged.IsSuccess, Is.True);
            Assert.That(bastion.TryGetCompartmentDoor(door.Id, out _), Is.False);
            Assert.That(bastion.TryGetCompartmentDoorAtBoundary(boundary, out _), Is.False);
            Assert.That(bastion.TryRemoveModule(merged.Module.Id, out _), Is.True);
            Assert.That(bastion.TryGetCompartmentDoorAtBoundary(boundary, out var standard), Is.True);
            Assert.That(standard.IsStandard, Is.True);
            Assert.That(standard.Id, Is.Not.EqualTo(door.Id));
            Assert.That(BrigadeTraversalRouteFinder.IsStepCurrent(bastion, original.Steps[0]), Is.False);
            var replacement = InstallDoor(bastion, a, b);
            Assert.That(replacement.Id, Is.Not.EqualTo(door.Id));
            Assert.That(bastion.TryRemoveCompartmentDoor(replacement.Id, out var removed), Is.True);
            Assert.That(removed, Is.SameAs(replacement));
            Assert.That(bastion.TryGetCompartmentDoorAtBoundary(boundary, out var restored), Is.True);
            Assert.That(restored.IsStandard, Is.True);
            Assert.That(restored.Id, Is.Not.EqualTo(standard.Id));
            Assert.That(restored.Id, Is.Not.EqualTo(replacement.Id));
            Assert.That(bastion.TryRemoveCompartmentDoor(restored.Id, out _), Is.False);
        }

        [Test]
        public void CompartmentDoorsCannotBeInstalledInExteriorVoidOrShaft()
        {
            var mask = new BastionHullMask(5, 2, new[]
            {
                new GridPosition(0, 0), new GridPosition(1, 0), new GridPosition(2, 0),
                new GridPosition(0, 1), new GridPosition(2, 1), new GridPosition(4, 0)
            });
            var bastion = new Bastion("masked doors", 5, 2, mask);
            var a = new GridPosition(0, 0);
            var b = new GridPosition(1, 0);
            var mode = ModulePassageTraversalMode.Bidirectional;
            var shaft = bastion.TryInstallModule(CreateShaft(), new GridPosition(2, 0));
            Assert.That(shaft.IsSuccess, Is.True);
            Assert.That(bastion.TryInstallCompartmentDoor(a, new GridPosition(-1, 0), mode, out _), Is.False);
            Assert.That(bastion.TryInstallCompartmentDoor(a, new GridPosition(0, 1), mode, out _), Is.False);
            Assert.That(bastion.TryInstallCompartmentDoor(a, new GridPosition(1, 1), mode, out _), Is.False);
            Assert.That(bastion.TryInstallCompartmentDoor(new GridPosition(0, 1), new GridPosition(1, 1), mode, out _), Is.False);
            Assert.That(bastion.TryInstallCompartmentDoor(b, new GridPosition(2, 0), mode, out _), Is.False);
            Assert.That(bastion.TryInstallCompartmentDoor(b, new GridPosition(4, 0), mode, out _), Is.False);
            var door = InstallDoor(bastion, a, b);
            Assert.That(bastion.TryInstallCompartmentDoor(b, a, mode, out _), Is.False);
            Assert.That(bastion.CompartmentDoors.Single(), Is.SameAs(door));

            var rooms = new Bastion("legacy door", 2, 1);
            InstallRoom(rooms, a);
            InstallRoom(rooms, b);
            Assert.That(rooms.TryInstallCompartmentDoor(a, b, mode, out var explicitDoor), Is.True);
            Assert.That(explicitDoor.IsStandard, Is.False);
        }

        [Test]
        public void EmptyCompartmentsConnectDoorsLadderAndSameDeckCorridorWithoutChangingCrewLocation()
        {
            var cells = new[]
            {
                new GridPosition(0, 0), new GridPosition(1, 0), new GridPosition(2, 0),
                new GridPosition(2, 1), new GridPosition(1, 2), new GridPosition(2, 2),
                new GridPosition(3, 2), new GridPosition(4, 2)
            };
            var bastion = new Bastion("mixed empty traversal", 5, 3, new BastionHullMask(5, 3, cells));
            var source = InstallRoom(bastion, cells[0]);
            var target = InstallRoom(bastion, cells[7]);
            var shaftResult = bastion.TryInstallModule(CreateShaft(3), cells[2]);
            Assert.That(shaftResult.IsSuccess, Is.True);
            var shaft = shaftResult.Module;
            var first = InstallDoor(bastion, cells[0], cells[1]);
            var last = InstallDoor(bastion, cells[6], cells[7]);
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, source.Id).IsSuccess, Is.True);
            var from = BrigadeTraversalPosition.InModule(source.Id);
            var to = BrigadeTraversalPosition.InModule(target.Id);

            Assert.That(BrigadeTraversalRouteFinder.TryFind(bastion, from, to, out _), Is.False);
            Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(bastion, from, to, out var route), Is.True);
            Assert.That(route.PhaseCount, Is.EqualTo(5));
            Assert.That(route.Steps[0].CompartmentStep.DoorId, Is.EqualTo(first.Id));
            Assert.That(route.Steps[1].LadderStep.IsClimb, Is.True);
            Assert.That(route.Steps[1].To, Is.EqualTo(BrigadeTraversalPosition.OnLadder(
                new CargoShaftLandingAddress(shaft.Id, 1, CargoShaftSide.Left))));
            CollectionAssert.AreEqual(new[] { cells[1], cells[2], cells[3] }, route.Steps[1].LadderStep.PathCells);
            Assert.That(route.Steps[2].To, Is.EqualTo(BrigadeTraversalPosition.InEmptyCompartment(cells[4])));
            Assert.That(route.Steps[3].CompartmentStep.ShaftModuleId, Is.EqualTo(shaft.Id));
            CollectionAssert.AreEqual(new[] { cells[4], cells[5], cells[6] }, route.Steps[3].CompartmentStep.PathCells);
            Assert.That(route.Steps[4].CompartmentStep.DoorId, Is.EqualTo(last.Id));
            Assert.That(route.Steps.All(step => BrigadeTraversalRouteFinder.IsStepCurrent(bastion, step)), Is.True);
            Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var actual), Is.True);
            Assert.That(actual, Is.EqualTo(from));
            Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);

            var lowerEmpty = BrigadeTraversalPosition.InEmptyCompartment(cells[1]);
            var baseLanding = BrigadeTraversalPosition.OnLadder(
                new CargoShaftLandingAddress(shaft.Id, 0, CargoShaftSide.Left));
            Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(bastion, lowerEmpty, baseLanding,
                out var access), Is.True);
            Assert.That(access.PhaseCount, Is.EqualTo(1));
            Assert.That(access.Steps[0].LadderStep.IsClimb, Is.False);
            CollectionAssert.AreEqual(new[] { cells[1], cells[2] }, access.Steps[0].LadderStep.PathCells);
            Assert.That(BrigadeTraversalRouteFinder.IsStepCurrent(bastion, access.Steps[0]), Is.True);
            Assert.That(CargoShaftLadderPhaseRouter.TryFind(bastion, shaft.Id, CargoShaftSide.Left,
                lowerEmpty, baseLanding, out var ladderAccess), Is.True);
            Assert.That(ladderAccess.PhaseCount, Is.EqualTo(1));
            var voidCell = BrigadeTraversalPosition.InEmptyCompartment(new GridPosition(3, 0));
            Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(bastion, from, voidCell, out _), Is.False);

            last.SetState(ModulePassageState.Blocked);
            Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(bastion, from, to, out _), Is.False);
            last.SetState(ModulePassageState.Open);
            InstallRoom(bastion, cells[4]);
            Assert.That(BrigadeTraversalRouteFinder.IsStepCurrent(bastion, route.Steps[2]), Is.False);
            Assert.That(BrigadeTraversalRouteFinder.IsStepCurrent(bastion, route.Steps[3]), Is.False);
        }

        [Test]
        public void OwnedPhaseSchedulerCommitsEmptyPlacementAndRetainsItAcrossTurns()
        {
            var bastion = new Bastion("empty placement", 2, 1);
            var source = InstallRoom(bastion, new GridPosition(0, 0));
            var empty = new GridPosition(1, 0);
            var door = InstallDoor(bastion, source.Position, empty);
            var brigade = DeployRecruit(bastion, source.Id);
            var from = BrigadeTraversalPosition.InModule(source.Id);
            var to = BrigadeTraversalPosition.InEmptyCompartment(empty);

            Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(bastion, from, to, out var candidate), Is.True);
            var step = candidate.Steps.Single().CompartmentStep;
            Assert.That(bastion.AssessCompartmentMove(brigade.Id, step).IsAllowed, Is.False);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);

            // Retained read-only assessments have no independent commit authority.
            var assessment = bastion.AssessCompartmentMove(brigade.Id, step);
            Assert.That(assessment.IsAllowed, Is.True);
            Assert.Throws<InvalidOperationException>(() => bastion.CommitAssessedBrigadeMoves(new[] { assessment }));
            Assert.That(bastion.TryRemoveCompartmentDoor(door.Id, out _), Is.False);

            var result = session.TryPlanTraversalRoute(brigade.Id, to, 2);
            Assert.That(result.IsSuccess, Is.True, result.FailureReason.ToString());
            var plan = result.TraversalRoutePlan;
            Assert.That(session.Draft.Orders.Single(), Is.TypeOf<MoveBrigadeThroughCompartmentOrder>());
            Assert.That(session.Draft.PhaseReservations.Single().ActionPhase, Is.EqualTo(2));
            Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var actual), Is.True);
            Assert.That(actual, Is.EqualTo(from));
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.Zero);
            Assert.That(source.OccupyingBrigadeIds, Does.Contain(brigade.Id));
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(plan.IsCompleted, Is.True);
            AssertEmptyPlacement(bastion, brigade, empty);
            Assert.That(source.OccupyingBrigadeIds, Is.Empty);
            Assert.That(source.WorkingBrigadeIds, Is.Empty);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, source.Id).IsSuccess, Is.False);
            Assert.That(bastion.TryStartBrigadeWork(brigade.Id).IsSuccess, Is.False);
            AssertEmptyPlacement(bastion, brigade, empty);

            var room = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            Assert.That(bastion.TryInstallModule(room, empty).IsSuccess, Is.False);
            Assert.That(bastion.TryGetCompartment(empty, out var stillEmpty), Is.True);
            Assert.That(stillEmpty.IsEmpty, Is.True);

            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.Cycle.ActiveBrigades.Select(item => item.BrigadeId), Does.Contain(brigade.Id));
            Assert.That(session.TryPlanMovementRoute(brigade.Id, source.Id, 1).IsSuccess, Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var returned), Is.True);
            Assert.That(returned.Id, Is.EqualTo(source.Id));
            Assert.That(source.OccupyingBrigadeIds.Single(), Is.EqualTo(brigade.Id));
            Assert.That(bastion.TryInstallModule(room, empty).IsSuccess, Is.True);
        }

        [Test]
        public void MixedEmptyRouteCommitsDoorLadderAndCorridorAcrossThreeTurns()
        {
            var cells = new[]
            {
                new GridPosition(0, 0), new GridPosition(1, 0), new GridPosition(2, 0),
                new GridPosition(2, 1), new GridPosition(1, 2), new GridPosition(2, 2),
                new GridPosition(3, 2), new GridPosition(4, 2)
            };
            var bastion = new Bastion("mixed execution", 5, 3, new BastionHullMask(5, 3, cells));
            var source = InstallRoom(bastion, cells[0]);
            var target = InstallRoom(bastion, cells[7]);
            var shaftResult = bastion.TryInstallModule(CreateShaft(3), cells[2]);
            Assert.That(shaftResult.IsSuccess, Is.True);
            var shaft = shaftResult.Module;
            InstallDoor(bastion, cells[0], cells[1]);
            InstallDoor(bastion, cells[6], cells[7]);
            var brigade = DeployRecruit(bastion, source.Id);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);

            var planResult = session.TryPlanTraversalRoute(brigade.Id, BrigadeTraversalPosition.InModule(target.Id), 1);
            Assert.That(planResult.IsSuccess, Is.True, planResult.FailureReason.ToString());
            var plan = planResult.TraversalRoutePlan;
            Assert.That(plan.TotalStepCount, Is.EqualTo(5));

            Assert.That(session.Draft.Orders.Count(), Is.EqualTo(2));
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            AssertEmptyPlacement(bastion, brigade, cells[1]);
            Assert.That(plan.CompletedStepCount, Is.EqualTo(1));
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var onLadder), Is.True);
            Assert.That(onLadder, Is.EqualTo(BrigadeTraversalPosition.OnLadder(
                new CargoShaftLandingAddress(shaft.Id, 1, CargoShaftSide.Left))));
            Assert.That(plan.CompletedStepCount, Is.EqualTo(2));
            Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);

            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.Draft.Orders.Count(), Is.EqualTo(2));
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            AssertEmptyPlacement(bastion, brigade, cells[4]);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            AssertEmptyPlacement(bastion, brigade, cells[6]);
            Assert.That(plan.CompletedStepCount, Is.EqualTo(4));

            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.Cycle.ActiveBrigades.Select(item => item.BrigadeId), Does.Contain(brigade.Id));
            Assert.That(session.Draft.Orders.Single(), Is.TypeOf<MoveBrigadeThroughCompartmentOrder>());
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(plan.IsCompleted, Is.True);
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var actual), Is.True);
            Assert.That(actual.Id, Is.EqualTo(target.Id));
            Assert.That(target.OccupyingBrigadeIds.Single(), Is.EqualTo(brigade.Id));
            Assert.That(source.OccupyingBrigadeIds, Is.Empty);
            Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);
        }

        [Test]
        public void ClosingDoorDuringExecutionStopsAtLastCommittedEmptyCell()
        {
            var bastion = new Bastion("blocked empty route", 3, 1);
            var source = InstallRoom(bastion, new GridPosition(0, 0));
            var empty = new GridPosition(1, 0);
            var target = InstallRoom(bastion, new GridPosition(2, 0));
            InstallDoor(bastion, source.Position, empty);
            var last = InstallDoor(bastion, empty, target.Position);
            var brigade = DeployRecruit(bastion, source.Id);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            var targetPosition = BrigadeTraversalPosition.InModule(target.Id);
            var result = session.TryPlanTraversalRoute(brigade.Id, targetPosition, 1);
            Assert.That(result.IsSuccess, Is.True);
            var plan = result.TraversalRoutePlan;
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            AssertEmptyPlacement(bastion, brigade, empty);

            last.SetState(ModulePassageState.Closed);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.Zero);
            Assert.That(plan.IsBlocked, Is.True);
            Assert.That(plan.CompletedStepCount, Is.EqualTo(1));
            AssertEmptyPlacement(bastion, brigade, empty);
            Assert.That(target.OccupyingBrigadeIds, Is.Empty);

            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(session.TryPlanTraversalRoute(brigade.Id, targetPosition, 1).IsSuccess, Is.False);
            last.SetState(ModulePassageState.Open);
            Assert.That(session.TryPlanTraversalRoute(brigade.Id, targetPosition, 1).IsSuccess, Is.True);
            Assert.That(session.TryCancelTraversalRoute(brigade.Id), Is.True);
            Assert.That(session.Draft.OrderCount, Is.Zero);
            AssertEmptyPlacement(bastion, brigade, empty);

            Assert.That(session.TryPlanTraversalRoute(brigade.Id, targetPosition, 1).IsSuccess, Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var actual), Is.True);
            Assert.That(actual.Id, Is.EqualTo(target.Id));
        }

        private static Brigade DeployRecruit(Bastion bastion, Guid moduleId)
        {
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, moduleId).IsSuccess, Is.True);
            return brigade;
        }

        private static void AssertEmptyPlacement(Bastion bastion, Brigade brigade, GridPosition cell)
        {
            Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var actual), Is.True);
            Assert.That(actual, Is.EqualTo(BrigadeTraversalPosition.InEmptyCompartment(cell)));
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out _), Is.False);
            Assert.That(bastion.TryGetBrigadeOperationalState(brigade.Id, out var state), Is.True);
            Assert.That(state.IsDeployed, Is.True);
            Assert.That(state.IsExternal, Is.False);
            Assert.That(state.IsWorking, Is.False);
            Assert.That(state.EmptyCompartment, Is.EqualTo(cell));
            Assert.That(state.CurrentModuleId, Is.Null);
            Assert.That(state.LadderLanding, Is.Null);
            Assert.That(bastion.Modules.All(module => !module.OccupyingBrigadeIds.Contains(brigade.Id)), Is.True);
        }

        private static ModuleInstance InstallRoom(Bastion bastion, GridPosition cell)
        {
            var result = bastion.TryInstallModule(
                InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom), cell);
            Assert.That(result.IsSuccess, Is.True);
            return result.Module;
        }

        private static CompartmentDoor InstallDoor(Bastion bastion, GridPosition from, GridPosition to,
            ModulePassageTraversalMode mode = ModulePassageTraversalMode.Bidirectional)
        {
            Assert.That(bastion.TryInstallCompartmentDoor(from, to, mode, out var door), Is.True);
            return door;
        }

        private static ModuleDefinition CreateShaft(int height = 2) =>
            new ModuleDefinition("test.compartment-shaft", "test.compartment-shaft.name",
                ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(1, height),
                1, 1, 100, 60, 25, 0, 0, 0, new CrewRequirement(0, 0, 0), null);
    }
}
