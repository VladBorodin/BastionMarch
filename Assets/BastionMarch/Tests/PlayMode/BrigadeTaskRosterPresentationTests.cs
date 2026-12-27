using System;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Bastions.State;
using UnityEngine;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Presentation.PlayModeTests
{
    [TestFixture]
    public sealed class BrigadeTaskRosterPresentationTests
    {
        [Test]
        public void OwnedBattleCapturesWorkAndRegisteredModuleRouteAcrossTurns()
        {
            Guid owner = Guid.NewGuid();
            var bastion = new Bastion("Tasks", 4, 1);
            var first = InstallRoom(bastion, 0);
            var middle = InstallRoom(bastion, 1);
            var target = InstallRoom(bastion, 2);
            var station = InstallRoom(bastion, 3);
            var door1 = InstallPassage(bastion, first, middle);
            var door2 = InstallPassage(bastion, middle, target);
            var mover = Deploy(bastion, first, 1, BrigadeType.Recruit);
            var worker = Deploy(bastion, station, 2, BrigadeType.Mechanic);
            Assert.That(bastion.TryStartBrigadeWork(worker.Id).IsSuccess, Is.True);

            var own = BattleParticipant.FromBastion(bastion, owner, new BattlePosition(0m, 0m),
                new BattleGeometry(40m, 10m, BattleFacing.Right));
            var enemy = BattleParticipant.FromBastion(new Bastion("Foreign", 1, 1), Guid.NewGuid(),
                new BattlePosition(100m, 0m), new BattleGeometry(10m, 10m, BattleFacing.Left));
            var battle = new BattleTurnCoordinator(new BattleSpace(new[] { own, enemy }),
                InitialBrigadeWorkProfiles.CreateCatalog(), 1);
            Assert.That(battle.TryGetLocalSession(own.Id, out var session), Is.True);

            BrigadeTaskRosterPresentationState Capture()
            {
                var snapshot = OwnedBattlePresentationState.Capture(battle, owner, Array.Empty<Guid>());
                Assert.That(snapshot.Bastions.Count, Is.EqualTo(1));
                var state = snapshot.Bastions.Single();
                Assert.That(snapshot.TryGetBastion(enemy.Id, out _), Is.False);
                Assert.That(state.BrigadeTasks.BastionId, Is.EqualTo(bastion.Id));
                Assert.That(state.BrigadeTasks.TurnNumber, Is.EqualTo(snapshot.Phase.TurnNumber));
                Assert.That(state.BrigadeTasks.Stage, Is.EqualTo(snapshot.Phase.Stage));
                Assert.That(state.BrigadeTasks.CurrentActionPhase, Is.EqualTo(snapshot.Phase.CurrentActionPhase));
                return state.BrigadeTasks;
            }

            // Merely finding a route is not an accepted command.
            Assert.That(bastion.FindModuleRoute(first.Id, target.Id).IsSuccess, Is.True);
            var previewOnly = Capture();
            Assert.That(Task(previewOnly, mover).RouteForDisplay, Is.Null);
            Assert.That(Task(previewOnly, mover).ScheduledActions, Is.Empty);
            Assert.That(Task(previewOnly, worker).AssignedWorkModuleId, Is.EqualTo(station.Id));
            Assert.That(Task(previewOnly, worker).CanPerformAssignedWork, Is.True);

            Assert.That(session.TryPlanRoute(mover.Id, target.Id, 1).IsSuccess, Is.True);
            int orderCount = session.Draft.OrderCount;
            var draft = Capture();
            var planned = Task(draft, mover);
            Assert.That(session.Draft.OrderCount, Is.EqualTo(orderCount));
            Assert.That(planned.ActualPosition, Is.EqualTo(BrigadeTraversalPosition.InModule(first.Id)));
            Assert.That(planned.ModuleRoute.Status, Is.EqualTo(BrigadeRouteProgressStatus.Active));
            Assert.That(planned.TraversalRoute, Is.Null);
            Assert.That(planned.RouteForDisplay.RemainingPath.Select(step => step.ModuleStep.PassageId),
                Is.EqualTo(new[] { door1.Id, door2.Id }));
            Assert.That(planned.RouteForDisplay.UnexecutedStepCount, Is.EqualTo(2));
            Assert.That(planned.ScheduledActions.Single().IsConfirmed, Is.False);
            Assert.That(planned.ScheduledActions.Single().Target, Is.EqualTo(BrigadeTraversalPosition.InModule(middle.Id)));
            Assert.That(planned.ScheduledActions.Single().ReservedPhases, Is.EqualTo(new[] { 1 }));
            Assert.That(Task(draft, worker).AssignedWorkModuleId, Is.EqualTo(station.Id));

            var selection = new TechnicalBattleBrigadeSelection();
            selection.Reconcile(draft);
            Assert.That(selection.TrySetRouteVisible(true), Is.False);
            Assert.That(selection.TrySelect(Guid.NewGuid()), Is.False);
            Assert.That(selection.TrySelect(mover.Id), Is.True);
            Assert.That(selection.RouteVisible, Is.False);
            Assert.That(selection.TrySetRouteVisible(true), Is.True);
            Assert.That(selection.TrySelect(worker.Id), Is.True);
            Assert.That(selection.RouteVisible, Is.False);
            Assert.That(selection.TrySetRouteVisible(true), Is.False);
            Assert.That(selection.TrySelect(mover.Id), Is.True);
            Assert.That(selection.TrySetRouteVisible(true), Is.True);

            var grid = new GameObject("Registered route geometry");
            try
            {
                var layout = grid.AddComponent<BastionGridLayout>();
                Assert.That(TechnicalBattleRegisteredRouteGeometry.TryBuild(
                    BastionPresentationStateFactory.Capture(bastion), layout, planned, out var points), Is.True);
                Assert.That(points.First(), Is.EqualTo(layout.GetModuleCenterLocal(first.Position, first.Definition.Size)));
                Assert.That(points.Last(), Is.EqualTo(layout.GetModuleCenterLocal(target.Position, target.Definition.Size)));
                Assert.That(points, Does.Contain(layout.GetModuleCenterLocal(middle.Position, middle.Definition.Size)));
                Assert.That(TechnicalBattleRegisteredRouteGeometry.TryBuild(
                    BastionPresentationStateFactory.Capture(bastion), layout, Task(draft, worker), out var absent), Is.False);
                Assert.That(absent, Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(grid);
            }

            Assert.That(battle.TryConfirmPlanning(battle.CurrentTime, out _), Is.True);
            Assert.That(Task(Capture(), mover).ScheduledActions.Single().IsConfirmed, Is.True);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            var atEnd = Task(Capture(), mover);
            Assert.That(atEnd.ActualPosition, Is.EqualTo(BrigadeTraversalPosition.InModule(middle.Id)));
            Assert.That(atEnd.RouteForDisplay.CompletedStepCount, Is.EqualTo(1));
            Assert.That(atEnd.RouteForDisplay.Target, Is.EqualTo(BrigadeTraversalPosition.InModule(target.Id)));
            Assert.That(atEnd.RouteForDisplay.RemainingPath.Single().ModuleStep.PassageId, Is.EqualTo(door2.Id));
            Assert.That(atEnd.ScheduledActions, Is.Empty);
            Assert.That(planned.RouteForDisplay.CompletedStepCount, Is.Zero);
            Assert.That(planned.RouteForDisplay.RemainingPath.Count, Is.EqualTo(2));

            battle.BeginNextTurn(battle.CurrentTime);
            var next = Task(Capture(), mover);
            Assert.That(next.RouteForDisplay.RemainingPath.Count, Is.EqualTo(1));
            Assert.That(next.ScheduledActions.Single().ReservedPhases, Is.EqualTo(new[] { 1 }));
            Assert.That(battle.TryConfirmPlanning(battle.CurrentTime, out _), Is.True);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            var completed = Task(Capture(), mover);
            Assert.That(completed.ActualPosition, Is.EqualTo(BrigadeTraversalPosition.InModule(target.Id)));
            Assert.That(completed.ModuleRoute.Status, Is.EqualTo(BrigadeRouteProgressStatus.Completed));
            Assert.That(completed.ModuleRoute.CompletedStepCount, Is.EqualTo(2));
            Assert.That(completed.RouteForDisplay, Is.Null);
            selection.Reconcile(Capture());
            Assert.That(selection.SelectedId, Is.EqualTo(mover.Id));
            Assert.That(selection.RouteVisible, Is.False);
            Assert.That(completed.ModuleRoute.RemainingPath, Is.Empty);
            Assert.That(completed.ScheduledActions, Is.Empty);
        }

        [Test]
        public void SingleMoveHasReservationButNoInventedRoutePlan()
        {
            var bastion = new Bastion("Direct move", 2, 1);
            var first = InstallRoom(bastion, 0);
            var target = InstallRoom(bastion, 1);
            var door = InstallPassage(bastion, first, target);
            var brigade = Deploy(bastion, first, 1, BrigadeType.Recruit);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);

            Assert.That(session.TryPlanMove(brigade.Id, target.Id, 2).IsSuccess, Is.True);
            var before = Task(BrigadeTaskRosterPresentationState.Capture(session), brigade);
            Assert.That(before.RouteForDisplay, Is.Null);
            Assert.That(before.ScheduledActions.Single().PassageId, Is.EqualTo(door.Id));
            Assert.That(before.ScheduledActions.Single().Source, Is.EqualTo(BrigadeTraversalPosition.InModule(first.Id)));
            Assert.That(before.ScheduledActions.Single().Target, Is.EqualTo(BrigadeTraversalPosition.InModule(target.Id)));
            Assert.That(before.ScheduledActions.Single().ReservedPhases, Is.EqualTo(new[] { 2 }));
            Assert.That(before.ScheduledActions.Single().IsConfirmed, Is.False);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.Zero);
            var pending = Task(BrigadeTaskRosterPresentationState.Capture(session), brigade);
            Assert.That(pending.ScheduledActions.Single().IsConfirmed, Is.True);
            Assert.That(pending.ScheduledActions.Single().ReservedPhases, Is.EqualTo(new[] { 2 }));
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            var finished = Task(BrigadeTaskRosterPresentationState.Capture(session), brigade);
            Assert.That(finished.ActualPosition, Is.EqualTo(BrigadeTraversalPosition.InModule(target.Id)));
            Assert.That(finished.ScheduledActions, Is.Empty);
            Assert.That(finished.RouteForDisplay, Is.Null);
            Assert.That(before.ScheduledActions.Single().IsConfirmed, Is.False);
        }

        [Test]
        public void AddressedRouteClearsDisplayOnCancellationAndBlockedPhase()
        {
            var bastion = new Bastion("Empty route tasks", 3, 1);
            var room = InstallRoom(bastion, 0);
            var secondCell = new GridPosition(1, 0);
            var targetCell = new GridPosition(2, 0);
            Assert.That(bastion.TryInstallCompartmentDoor(new GridPosition(0, 0), secondCell,
                ModulePassageTraversalMode.Bidirectional, out var firstDoor), Is.True);
            Assert.That(bastion.TryInstallCompartmentDoor(secondCell, targetCell,
                ModulePassageTraversalMode.Bidirectional, out var secondDoor), Is.True);
            var brigade = Deploy(bastion, room, 1, BrigadeType.Recruit);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 1);

            Assert.That(session.TryPlanTraversalRoute(brigade.Id,
                BrigadeTraversalPosition.InEmptyCompartment(targetCell), 1).IsSuccess, Is.True);
            var initial = Task(BrigadeTaskRosterPresentationState.Capture(session), brigade);
            Assert.That(initial.RouteForDisplay.RemainingPath.Select(step => step.CompartmentDoorId),
                Is.EqualTo(new Guid?[] { firstDoor.Id, secondDoor.Id }));
            Assert.That(initial.RouteForDisplay.RemainingPath[0].PathCells,
                Is.EqualTo(new[] { new GridPosition(0, 0), secondCell }));
            Assert.That(initial.ScheduledActions.Single().Target,
                Is.EqualTo(BrigadeTraversalPosition.InEmptyCompartment(secondCell)));
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            var midway = Task(BrigadeTaskRosterPresentationState.Capture(session), brigade);
            Assert.That(midway.ActualPosition, Is.EqualTo(BrigadeTraversalPosition.InEmptyCompartment(secondCell)));
            Assert.That(midway.RouteForDisplay.CompletedStepCount, Is.EqualTo(1));
            Assert.That(midway.RouteForDisplay.RemainingPath.Single().CompartmentDoorId, Is.EqualTo(secondDoor.Id));
            var grid = new GameObject("Compartment route geometry");
            try
            {
                var layout = grid.AddComponent<BastionGridLayout>();
                var current = BastionPresentationStateFactory.Capture(bastion);
                Assert.That(TechnicalBattleRegisteredRouteGeometry.TryBuild(current, layout, initial, out var stale), Is.False);
                Assert.That(stale, Is.Empty);
                Assert.That(TechnicalBattleRegisteredRouteGeometry.TryBuild(current, layout, midway, out var points), Is.True);
                Assert.That(points.First(), Is.EqualTo(layout.GetCellCenterLocal(secondCell)));
                Assert.That(points.Last(), Is.EqualTo(layout.GetCellCenterLocal(targetCell)));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(grid);
            }

            Assert.That(session.TryCancelTraversalRoute(brigade.Id), Is.True);
            var cancelled = Task(BrigadeTaskRosterPresentationState.Capture(session), brigade);
            Assert.That(cancelled.TraversalRoute.Status, Is.EqualTo(BrigadeRouteProgressStatus.Cancelled));
            Assert.That(cancelled.TraversalRoute.UnexecutedStepCount, Is.EqualTo(1));
            Assert.That(cancelled.TraversalRoute.RemainingPath, Is.Empty);
            Assert.That(cancelled.RouteForDisplay, Is.Null);
            Assert.That(cancelled.ScheduledActions, Is.Empty);

            Assert.That(session.TryPlanTraversalRoute(brigade.Id,
                BrigadeTraversalPosition.InEmptyCompartment(targetCell), 1).IsSuccess, Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            secondDoor.SetState(ModulePassageState.Closed);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.Zero);
            var blocked = Task(BrigadeTaskRosterPresentationState.Capture(session), brigade);
            Assert.That(blocked.TraversalRoute.Status, Is.EqualTo(BrigadeRouteProgressStatus.Blocked));
            Assert.That(blocked.TraversalRoute.RemainingPath, Is.Empty);
            Assert.That(blocked.RouteForDisplay, Is.Null);
            Assert.That(blocked.ActualPosition, Is.EqualTo(midway.ActualPosition));
            Assert.That(initial.RouteForDisplay.RemainingPath.Count, Is.EqualTo(2));
            Assert.That(midway.RouteForDisplay.RemainingPath.Count, Is.EqualTo(1));
        }

        [Test]
        public void SpecializedLadderPlanIsCapturedOnceWithExactLandingAddresses()
        {
            var bastion = new Bastion("Ladder task", 3, 3);
            var shaftDefinition = new ModuleDefinition("test.task-shaft", "test.task-shaft.name",
                ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(1, 3),
                1, 1, 100, 60, 25, 0, 0, 0, new CrewRequirement(0, 0, 0), null);
            var shaft = bastion.TryInstallModule(shaftDefinition, new GridPosition(1, 0)).Module;
            Assert.That(shaft, Is.Not.Null);
            var room = InstallRoom(bastion, 0);
            var brigade = Deploy(bastion, room, 1, BrigadeType.Recruit);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            var target = BrigadeTraversalPosition.OnLadder(new CargoShaftLandingAddress(shaft.Id, 2, CargoShaftSide.Left));

            Assert.That(session.TryPlanCargoShaftLadderRoute(brigade.Id, shaft.Id, CargoShaftSide.Left,
                target, 1, out var route, out _), Is.True);
            var task = Task(BrigadeTaskRosterPresentationState.Capture(session), brigade);
            Assert.That(task.ModuleRoute, Is.Null);
            Assert.That(task.TraversalRoute, Is.SameAs(task.RouteForDisplay));
            Assert.That(task.RouteForDisplay.Target, Is.EqualTo(target));
            Assert.That(task.RouteForDisplay.RemainingPath.Count, Is.EqualTo(route.PhaseCount));
            Assert.That(task.RouteForDisplay.RemainingPath.First().LadderEntry, Is.EqualTo(route.Steps.First().Entry.Address));
            Assert.That(task.RouteForDisplay.RemainingPath.Last().LadderExit, Is.EqualTo(route.Steps.Last().Exit.Address));
            Assert.That(task.RouteForDisplay.RemainingPath.First().PathCells, Is.EqualTo(route.Steps.First().PathCells));
            Assert.That(task.ScheduledActions.Count, Is.EqualTo(Math.Min(2, route.PhaseCount)));
            var grid = new GameObject("Ladder registered route geometry");
            try
            {
                var layout = grid.AddComponent<BastionGridLayout>();
                Assert.That(TechnicalBattleRegisteredRouteGeometry.TryBuild(
                    BastionPresentationStateFactory.Capture(bastion), layout, task, out var points), Is.True);
                var cell = new GridPosition(shaft.Position.X, 2);
                var expected = layout.GetCellCenterLocal(cell);
                expected.x -= 0.32f * layout.CellWidth;
                Assert.That(points.Last(), Is.EqualTo(expected));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(grid);
            }
        }

        private static BrigadeTaskPresentationState Task(BrigadeTaskRosterPresentationState state, Brigade brigade)
        {
            Assert.That(state.TryGetTask(brigade.Id, out var task), Is.True);
            return task;
        }

        private static ModuleInstance InstallRoom(Bastion bastion, int x)
        {
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var installed = bastion.TryInstallModule(definition, new GridPosition(x, 0));
            Assert.That(installed.IsSuccess, Is.True);
            return installed.Module;
        }

        private static ModulePassage InstallPassage(Bastion bastion, ModuleInstance first, ModuleInstance second)
        {
            var result = bastion.TryInstallPassage(first.Id, second.Id,
                new GridBoundarySegment(first.Position, second.Position),
                ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional);
            Assert.That(result.IsSuccess, Is.True);
            return result.Passage;
        }

        private static Brigade Deploy(Bastion bastion, ModuleInstance module, int number, BrigadeType type)
        {
            var brigade = new Brigade(number, type, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, module.Id).IsSuccess, Is.True);
            return brigade;
        }
    }
}
