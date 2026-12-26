using System;
using System.Collections.Generic;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;
using UnityEngine;

namespace BastionMarch.Presentation.PlayModeTests
{
    [TestFixture]
    public sealed class BrigadeViewLayoutTests
    {
        private readonly List<GameObject>
            _createdObjects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (
                GameObject createdObject
                in _createdObjects)
            {
                if (createdObject != null)
                {
                    UnityEngine.Object.DestroyImmediate(
                        createdObject);
                }
            }

            _createdObjects.Clear();
        }

        [Test]
        public void ModuleSlotsAreDeterministic()
        {
            BastionGridLayout layout =
                CreateLayout();

            var modulePosition =
                new GridPosition(0, 0);

            var moduleSize =
                new GridSize(2, 1);

            Vector3 firstSlot =
                layout.GetModuleSlotCenterLocal(
                    modulePosition,
                    moduleSize,
                    slotIndex: 0,
                    slotCount: 5,
                    maxColumns: 4);

            Vector3 fifthSlot =
                layout.GetModuleSlotCenterLocal(
                    modulePosition,
                    moduleSize,
                    slotIndex: 4,
                    slotCount: 5,
                    maxColumns: 4);

            Assert.That(
                firstSlot.x,
                Is.EqualTo(0.75f)
                    .Within(0.0001f));

            Assert.That(
                firstSlot.y,
                Is.EqualTo(0.5f)
                    .Within(0.0001f));

            Assert.That(
                fifthSlot.x,
                Is.EqualTo(0.75f)
                    .Within(0.0001f));

            Assert.That(
                fifthSlot.y,
                Is.EqualTo(1.5f)
                    .Within(0.0001f));
        }

        [Test]
        public void BrigadeViewUsesAssignedModuleSlot()
        {
            BastionGridLayout layout =
                CreateLayout();

            ModulePresentationState moduleState =
                CreateModuleState(
                    new GridPosition(1, 1),
                    new GridSize(2, 1));

            BrigadePresentationState brigadeState =
                CreateBrigadeState(
                    moduleState.ModuleId,
                    isWorking: false);

            BrigadeView brigadeView =
                CreateBrigadeView();

            brigadeView.Bind(
                brigadeState,
                moduleState,
                layout,
                slotIndex: 1,
                slotCount: 3);

            Vector3 expectedFeet = layout.GetBrigadeFloorSlotLocal(
                moduleState.Position, moduleState.Size, moduleState.Position.Deck, 1, 3);

            Assert.That(
                brigadeView.State,
                Is.SameAs(
                    brigadeState));

            Assert.That(
                brigadeView.ModuleState,
                Is.SameAs(
                    moduleState));

            Assert.That(Vector3.Distance(brigadeView.CurrentFeetLocal, expectedFeet), Is.LessThan(0.001f));
            Assert.That(brigadeView.GetComponent<SpriteRenderer>().bounds.min.y,
                Is.EqualTo(expectedFeet.y).Within(0.001f));

            Assert.That(
                brigadeView.TechnicalLabel,
                Is.EqualTo(
                    "#7 Mechanic 5/6"));

            Assert.That(
                brigadeView.IsBound,
                Is.True);
        }

        [Test]
        public void RepresentativeHeightIsIndependentOfModuleFootprintAndSlotCount()
        {
            var layout = CreateLayout();
            var view = CreateBrigadeView();
            var small = CreateModuleState(new GridPosition(0, 0), new GridSize(1, 1));
            var state = CreateBrigadeState(small.ModuleId, isWorking: false);
            view.Bind(state, small, layout, slotIndex: 0, slotCount: 1);

            Vector3 scale = view.transform.localScale;
            var sprite = view.GetComponent<SpriteRenderer>().sprite;
            Assert.That(sprite.bounds.size.y * scale.y,
                Is.EqualTo(layout.DeckHeight * 0.385f).Within(0.001f));

            foreach (var size in new[] { new GridSize(2, 1), new GridSize(2, 2), new GridSize(1, 1) })
            {
                var module = CreateModuleState(new GridPosition(1, 1), size);
                var snapshot = CreateBrigadeState(module.ModuleId, false, state.BrigadeId);
                view.ApplyState(snapshot, module, slotIndex: 0, slotCount: 1);
                Assert.That(view.transform.localScale, Is.EqualTo(scale));
                view.ApplyState(snapshot, module, slotIndex: 7, slotCount: 32);
                Assert.That(view.transform.localScale, Is.EqualTo(scale));
                Assert.That(Vector3.Distance(view.CurrentFeetLocal,
                    layout.GetBrigadeFloorSlotLocal(module.Position, size, module.Position.Deck, 7, 32)),
                    Is.LessThan(0.001f));
                Assert.That(view.IsAnimatingMovement, Is.False);
            }
        }

        [TestCase(1, 1, 1)]
        [TestCase(2, 2, 3)]
        [TestCase(2, 2, 32)]
        public void TechnicalWorkPositionsStayOnTheKnownDeckAndInsideEachSlot(
            int width, int height, int slotCount)
        {
            var layout = CreateLayout();
            var position = new GridPosition(2, 1);
            var size = new GridSize(width, height);
            int deck = position.Deck + height - 1;
            var floor = layout.GetCellBottomLeftLocal(new GridPosition(position.X, deck));
            float slotWidth = layout.CellWidth * width / slotCount;
            for (int i = 0; i < slotCount; i++)
            {
                var idle = layout.GetBrigadeFloorSlotLocal(position, size, deck, i, slotCount);
                var work = layout.GetBrigadeWorkFloorSlotLocal(position, size, deck, i, slotCount);
                Assert.That(work.y, Is.EqualTo(floor.y));
                Assert.That(work.z, Is.EqualTo(floor.z));
                Assert.That(work.x, Is.GreaterThan(idle.x));
                Assert.That(work.x, Is.LessThan(floor.x + (i + 1) * slotWidth));
                Assert.That(layout.GetBrigadeWorkFloorSlotLocal(position, size, deck, i, slotCount),
                    Is.EqualTo(work));
            }
        }

        [Test]
        public void DoorPathFollowsFloorAndRejectsUnknownInternalClimb()
        {
            var layout = CreateLayout();
            var source = CreateModuleState(new GridPosition(0, 0), new GridSize(2, 2));
            var target = CreateModuleState(new GridPosition(2, 1), new GridSize(1, 1));
            var door = new PassagePresentationState(Guid.NewGuid(), source.ModuleId, target.ModuleId,
                new GridBoundarySegment(new GridPosition(1, 1), new GridPosition(2, 1)),
                ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional,
                ModulePassageState.Open, 0m, 0.55m);
            Assert.That(BrigadeFloorPath.TryGetPassageCell(source, door, out var access), Is.True);
            Assert.That(access.Deck, Is.EqualTo(1));
            Vector3 origin = layout.GetBrigadeFloorSlotLocal(source.Position, source.Size, 1, 0, 1);
            Vector3 destination = layout.GetBrigadeFloorSlotLocal(target.Position, target.Size, 1, 0, 1);

            Assert.That(BrigadeFloorPath.TryBuild(layout, source, target, door, origin, destination,
                out var points), Is.True);
            CollectionAssert.AreEqual(new[] { origin, new Vector3(6f, 2f, 0f), destination }, points);
            Assert.That(BrigadeFloorPath.TryBuild(layout, source, target, door,
                origin - Vector3.up * layout.DeckHeight, destination, out _), Is.False);
        }

        [TestCase(ModulePassageType.Ladder)]
        [TestCase(ModulePassageType.Elevator)]
        [TestCase(ModulePassageType.Stairway)]
        public void VerticalPathUsesKnownTransitionAndReversesExactly(ModulePassageType type)
        {
            var layout = CreateLayout();
            var lower = CreateModuleState(new GridPosition(0, 0), new GridSize(2, 1));
            var upper = CreateModuleState(new GridPosition(1, 1), new GridSize(1, 1));
            var passage = new PassagePresentationState(Guid.NewGuid(), lower.ModuleId, upper.ModuleId,
                new GridBoundarySegment(new GridPosition(1, 0), new GridPosition(1, 1)),
                type, ModulePassageTraversalMode.Bidirectional, ModulePassageState.Open);
            Vector3 origin = layout.GetBrigadeFloorSlotLocal(lower.Position, lower.Size, 0, 0, 1);
            Vector3 destination = layout.GetBrigadeFloorSlotLocal(upper.Position, upper.Size, 1, 0, 1);
            Assert.That(BrigadeFloorPath.TryBuild(layout, lower, upper, passage, origin, destination,
                out var ascent), Is.True);
            Assert.That(BrigadeFloorPath.TryBuild(layout, upper, lower, passage, destination, origin,
                out var descent), Is.True);
            Array.Reverse(descent);
            CollectionAssert.AreEqual(ascent, descent);
            Assert.That(ascent[0], Is.EqualTo(origin));
            Assert.That(ascent[ascent.Length - 1], Is.EqualTo(destination));
            for (int i = 1; i < ascent.Length; i++)
            {
                // All segments are horizontal or vertical, never diagonal
                // through a wall, and are within the known deck levels.
                Vector3 delta = ascent[i] - ascent[i - 1];
                Assert.That(Mathf.Abs(delta.x) < 0.0001f || Mathf.Abs(delta.y) < 0.0001f, Is.True);
            }
            if (type != ModulePassageType.Stairway)
            {
                CollectionAssert.AreEqual(new[] { origin, new Vector3(4.5f, 0f, 0f),
                    destination }, ascent);
            }
        }

        [Test]
        public void StandaloneHatchDoesNotInventFreeFloatingClimb()
        {
            var layout = CreateLayout();
            var lower = CreateModuleState(new GridPosition(0, 0), new GridSize(1, 1));
            var upper = CreateModuleState(new GridPosition(0, 1), new GridSize(1, 1));
            var hatch = new PassagePresentationState(Guid.NewGuid(), lower.ModuleId, upper.ModuleId,
                new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(0, 1)),
                ModulePassageType.Hatch, ModulePassageTraversalMode.Bidirectional,
                ModulePassageState.Open, 0.225m, 0.775m);
            Assert.That(BrigadeFloorPath.TryBuild(layout, lower, upper, hatch,
                new Vector3(1.5f, 0f, 0f), new Vector3(1.5f, 2f, 0f), out _), Is.False);
        }

        [Test]
        public void BrigadeViewUpdatesWorkStateWithoutRecreation()
        {
            BastionGridLayout layout =
                CreateLayout();

            ModulePresentationState moduleState =
                CreateModuleState(
                    new GridPosition(0, 0),
                    new GridSize(1, 1));

            BrigadePresentationState idleState =
                CreateBrigadeState(
                    moduleState.ModuleId,
                    isWorking: false);

            BrigadeView brigadeView =
                CreateBrigadeView();

            brigadeView.Bind(
                idleState,
                moduleState,
                layout,
                slotIndex: 0,
                slotCount: 1);

            SpriteRenderer renderer =
                brigadeView.GetComponent<
                    SpriteRenderer>();

            Color idleColor =
                renderer.color;
            var idleFeet = brigadeView.CurrentFeetLocal;
            var scale = brigadeView.transform.localScale;
            var sprite = renderer.sprite;
            Assert.That(brigadeView.VisualActivity, Is.EqualTo(BrigadeVisualActivity.Waiting));

            BrigadePresentationState workingState =
                CreateBrigadeState(
                    moduleState.ModuleId,
                    isWorking: true,
                    brigadeId:
                        idleState.BrigadeId);

            brigadeView.ApplyState(
                workingState,
                moduleState,
                slotIndex: 0,
                slotCount: 1);

            Assert.That(
                brigadeView.BrigadeId,
                Is.EqualTo(
                    idleState.BrigadeId));

            Assert.That(
                brigadeView.State,
                Is.SameAs(
                    workingState));

            Assert.That(
                renderer.color,
                Is.EqualTo(
                    idleColor), "A work status must not tint the person in the cutaway.");
            Assert.That(brigadeView.VisualActivity, Is.EqualTo(BrigadeVisualActivity.Working));
            Assert.That(Vector3.Distance(brigadeView.CurrentFeetLocal, layout.GetBrigadeWorkFloorSlotLocal(
                moduleState.Position, moduleState.Size, moduleState.Position.Deck, 0, 1)), Is.LessThan(0.001f));
            Assert.That(brigadeView.CurrentFeetLocal, Is.Not.EqualTo(idleFeet));
            Assert.That(brigadeView.CurrentFeetLocal.y, Is.EqualTo(idleFeet.y).Within(0.001f));
            Assert.That(brigadeView.IsAnimatingMovement, Is.False);
            brigadeView.ApplyState(idleState, moduleState, 0, 1);
            Assert.That(brigadeView.CurrentFeetLocal, Is.EqualTo(idleFeet));
            Assert.That(brigadeView.transform.localScale, Is.EqualTo(scale));
            Assert.That(renderer.sprite, Is.SameAs(sprite));
            Assert.That(renderer.color, Is.EqualTo(idleColor));
        }

        [Test]
        public void WorkAssignmentStaysAtStationWhenRoutineWorkIsSuspended()
        {
            var bastion = new Bastion("work presentation", 2, 2);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var placement = bastion.TryInstallModule(definition, new GridPosition(0, 1));
            Assert.That(placement.IsSuccess, Is.True);
            var module = placement.Module;
            var brigade = new Brigade(7, BrigadeType.Mechanic, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, module.Id).IsSuccess, Is.True);
            Assert.That(bastion.TryStartBrigadeWork(brigade.Id).IsSuccess, Is.True);

            var view = CreateBrigadeView();
            var layout = CreateLayout();
            var initial = BastionPresentationStateFactory.CaptureBrigade(bastion, brigade);
            Assert.That(initial.IsWorking && initial.CanPerformAssignedWork, Is.True);
            view.Bind(initial, BastionPresentationStateFactory.CaptureModule(module), layout, 0, 1);
            var station = view.CurrentFeetLocal;
            var renderer = view.GetComponent<SpriteRenderer>();
            var workingColor = renderer.color;

            void AssertPaused()
            {
                var snapshot = BastionPresentationStateFactory.CaptureBrigade(bastion, brigade);
                Assert.That(snapshot.IsWorking, Is.True, "Suspension must keep the actual assignment.");
                Assert.That(snapshot.CanPerformAssignedWork, Is.False);
                view.ApplyState(snapshot, BastionPresentationStateFactory.CaptureModule(module), 0, 1);
                Assert.That(view.VisualActivity, Is.EqualTo(BrigadeVisualActivity.WorkSuspended));
                Assert.That(view.CurrentFeetLocal, Is.EqualTo(station));
                Assert.That(view.VisualDeck, Is.EqualTo(module.Position.Deck));
                Assert.That(view.IsAnimatingMovement, Is.False);
                Assert.That(renderer.color, Is.EqualTo(workingColor),
                    "Work suspension belongs in the roster, not the sprite.");
                Assert.That(module.WorkingBrigadeIds, Does.Contain(brigade.Id));
                Assert.That(initial.CanPerformAssignedWork, Is.True, "Prior snapshots must not change.");
            }

            module.SetControlState(ModuleControlState.Contested);
            AssertPaused();
            module.SetControlState(ModuleControlState.Friendly);
            module.ApplyDamage(module.Definition.MaxDurability);
            AssertPaused();
            module.RestoreDurability(module.Definition.MaxDurability);
            var resumed = BastionPresentationStateFactory.CaptureBrigade(bastion, brigade);
            Assert.That(resumed.CanPerformAssignedWork, Is.True);
            view.ApplyState(resumed, BastionPresentationStateFactory.CaptureModule(module), 0, 1);
            Assert.That(view.VisualActivity, Is.EqualTo(BrigadeVisualActivity.Working));
            Assert.That(view.CurrentFeetLocal, Is.EqualTo(station));
            Assert.That(renderer.color, Is.EqualTo(workingColor));

            brigade.ApplyWounds(0, 3);
            AssertPaused();
            Assert.That(bastion.TryStopBrigadeWork(brigade.Id).IsSuccess, Is.True);
            var stopped = BastionPresentationStateFactory.CaptureBrigade(bastion, brigade);
            Assert.That(stopped.IsWorking || stopped.CanPerformAssignedWork, Is.False);
            view.ApplyState(stopped, BastionPresentationStateFactory.CaptureModule(module), 0, 1);
            Assert.That(view.VisualActivity, Is.EqualTo(BrigadeVisualActivity.NoWorkCapablePersonnel));
            Assert.That(stopped.SeverelyWoundedPersonnel, Is.EqualTo(3));
            Assert.That(stopped.WorkCapablePersonnel, Is.Zero);
            Assert.That(renderer.enabled, Is.True, "Living wounded personnel remain represented.");
            Assert.That(renderer.color, Is.EqualTo(workingColor));
            Assert.That(Vector3.Distance(view.CurrentFeetLocal, layout.GetBrigadeFloorSlotLocal(
                module.Position, module.Definition.Size, module.Position.Deck, 0, 1)), Is.LessThan(0.001f));
            Assert.That(module.WorkingBrigadeIds, Is.Empty);
        }

        [Test]
        public void AggregateInjurySnapshotValidatesCountsWithoutInventingLosses()
        {
            var id = Guid.NewGuid();
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateBrigadeState(id, false,
                lightlyWoundedPersonnel: -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateBrigadeState(id, false,
                severelyWoundedPersonnel: -1));
            Assert.Throws<ArgumentException>(() => CreateBrigadeState(id, false,
                lightlyWoundedPersonnel: 3, severelyWoundedPersonnel: 3));

            var snapshot = CreateBrigadeState(id, false, lightlyWoundedPersonnel: 2, severelyWoundedPersonnel: 1);
            Assert.That(snapshot.CurrentPersonnel, Is.EqualTo(5));
            Assert.That(snapshot.HealthyPersonnel, Is.EqualTo(2));
            Assert.That(snapshot.WorkCapablePersonnel, Is.EqualTo(4));
            Assert.That(snapshot.VacantPersonnelSlots, Is.EqualTo(1));
            Assert.That(snapshot.GetVisualActivity(), Is.EqualTo(BrigadeVisualActivity.Waiting));
        }

        [TestCase(CargoShaftSide.Left)]
        [TestCase(CargoShaftSide.Right)]
        public void CommittedLandingSnapshotUsesExactRailAndRemainsVisible(CargoShaftSide side)
        {
            var bastion = new Bastion("landing display", 3, 3);
            var shaftDefinition = new ModuleDefinition("test.landing-display", "test.landing-display.name",
                ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(1, 3),
                1, 1, 100, 60, 25, 0, 0, 0, new CrewRequirement(0, 0, 0), null);
            var shaft = bastion.TryInstallModule(shaftDefinition, new GridPosition(1, 0)).Module;
            var room = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            int roomX = side == CargoShaftSide.Left ? 0 : 2;
            var lower = bastion.TryInstallModule(room, new GridPosition(roomX, 0)).Module;
            var upper = bastion.TryInstallModule(room, new GridPosition(roomX, 2)).Module;
            var brigade = new Brigade(7, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, lower.Id).IsSuccess, Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            var layout = CreateLayout();
            var view = CreateBrigadeView();
            var initial = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(initial.TryGetBrigade(brigade.Id, out var brigadeState), Is.True);
            Assert.That(initial.TryGetModule(lower.Id, out var roomState), Is.True);
            view.Bind(brigadeState, roomState, layout, 0, 1);

            Assert.That(session.TryPlanCargoShaftLadderRoute(brigade.Id, shaft.Id, side,
                BrigadeTraversalPosition.InModule(upper.Id), 1, out _, out _), Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));

            var snapshot = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(snapshot.TryGetBrigade(brigade.Id, out var landingState), Is.True);
            Assert.That(snapshot.TryGetModule(shaft.Id, out var shaftState), Is.True);
            Assert.That(landingState.IsDeployed, Is.True);
            Assert.That(landingState.CurrentModuleId.HasValue || landingState.IsWorking, Is.False);
            Assert.That(shaftState.OccupyingBrigadeCount, Is.Zero);
            view.ApplyState(landingState, shaftState, 0, 1);
            Assert.That(view.VisualActivity, Is.EqualTo(BrigadeVisualActivity.Waiting));
            Assert.That(view.VisualDeck, Is.EqualTo(1));
            float direction = side == CargoShaftSide.Left ? -1f : 1f;
            Vector3 expected = layout.GetCellBottomLeftLocal(new GridPosition(1, 1)) +
                Vector3.right * layout.CellWidth * (0.5f + 0.32f * direction);
            Assert.That(Vector3.Distance(view.CurrentFeetLocal, expected), Is.LessThan(0.001f));
            var renderer = view.GetComponent<SpriteRenderer>();
            Assert.That(renderer.color.a, Is.EqualTo(0.4f).Within(0.001f));

            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            var arrived = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(arrived.TryGetBrigade(brigade.Id, out var arrivedState), Is.True);
            Assert.That(arrived.TryGetModule(upper.Id, out var upperState), Is.True);
            Assert.That(arrivedState.LadderLanding.HasValue, Is.False);
            view.ApplyState(arrivedState, upperState, 0, 1);
            Assert.That(view.VisualDeck, Is.EqualTo(2));
            Assert.That(renderer.color.a, Is.EqualTo(1f).Within(0.001f));
        }

        [Test]
        public void CommittedEmptyCompartmentIsCapturedAsDeployedWithoutAModule()
        {
            var bastion = new Bastion("empty compartment snapshot", 2, 1);
            var room = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var sourceResult = bastion.TryInstallModule(room, new GridPosition(0, 0));
            Assert.That(sourceResult.IsSuccess, Is.True);
            var source = sourceResult.Module;
            var empty = new GridPosition(1, 0);
            Assert.That(bastion.TryInstallCompartmentDoor(source.Position, empty,
                ModulePassageTraversalMode.Bidirectional, out _), Is.True);
            var brigade = new Brigade(7, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, source.Id).IsSuccess, Is.True);
            var before = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(before.TryGetBrigade(brigade.Id, out var previous), Is.True);
            Assert.That(previous.CurrentModuleId, Is.EqualTo(source.Id));
            Assert.That(previous.EmptyCompartment, Is.Null);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);

            Assert.That(session.TryPlanTraversalRoute(brigade.Id,
                BrigadeTraversalPosition.InEmptyCompartment(empty), 1).IsSuccess, Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            var after = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(after.TryGetBrigade(brigade.Id, out var state), Is.True);
            Assert.That(state.IsDeployed, Is.True);
            Assert.That(state.EmptyCompartment, Is.EqualTo(empty));
            Assert.That(state.CurrentModuleId, Is.Null);
            Assert.That(state.LadderLanding, Is.Null);
            Assert.That(state.IsWorking, Is.False);
            Assert.That(after.TryGetModule(source.Id, out var sourceState), Is.True);
            Assert.That(sourceState.OccupyingBrigadeCount, Is.Zero);
            Assert.That(previous.CurrentModuleId, Is.EqualTo(source.Id));
            Assert.That(previous.EmptyCompartment, Is.Null);

            var layout = CreateLayout();
            var view = CreateBrigadeView();
            view.Bind(state, null, layout, 0, 2);
            Assert.That(view.IsBound, Is.True);
            Assert.That(view.VisualActivity, Is.EqualTo(BrigadeVisualActivity.Waiting));
            Assert.That(view.ModuleState, Is.Null);
            Assert.That(view.VisualDeck, Is.EqualTo(empty.Deck));
            var floor = layout.GetCellBottomLeftLocal(empty);
            Assert.That(Vector3.Distance(view.CurrentFeetLocal, floor + Vector3.right * layout.CellWidth * 0.25f),
                Is.LessThan(0.001f));
            view.ApplyState(state, null, 1, 2);
            Assert.That(Vector3.Distance(view.CurrentFeetLocal, floor + Vector3.right * layout.CellWidth * 0.75f),
                Is.LessThan(0.001f));
            Assert.That(view.GetComponent<SpriteRenderer>().color.a, Is.EqualTo(1f).Within(0.001f));
        }

        private BastionGridLayout CreateLayout()
        {
            var gameObject =
                new GameObject(
                    "TestBastionGridLayout");

            _createdObjects.Add(
                gameObject);

            return gameObject.AddComponent<
                BastionGridLayout>();
        }

        private BrigadeView CreateBrigadeView()
        {
            var gameObject =
                new GameObject(
                    "TestBrigadeView");

            _createdObjects.Add(
                gameObject);

            gameObject.AddComponent<
                SpriteRenderer>();

            return gameObject.AddComponent<
                BrigadeView>();
        }

        private static ModulePresentationState
            CreateModuleState(
                GridPosition position,
                GridSize size)
        {
            return new ModulePresentationState(
                moduleId:
                    Guid.NewGuid(),
                definitionId:
                    "test.module",
                nameLocalizationKey:
                    "module.test.name",
                category:
                    default,
                type:
                    default,
                position:
                    position,
                size:
                    size,
                currentDurability:
                    100,
                maximumDurability:
                    100,
                technicalState:
                    ModuleTechnicalState.Operational,
                controlState:
                    ModuleControlState.Friendly,
                requestedPowerMode:
                    ModulePowerMode.Active,
                effectivePowerMode:
                    ModulePowerMode.Active,
                powerPriority:
                    default,
                occupyingBrigadeCount:
                    1,
                workingBrigadeCount:
                    0);
        }

        private static BrigadePresentationState
            CreateBrigadeState(
                Guid moduleId,
                bool isWorking,
                Guid? brigadeId = null,
                int lightlyWoundedPersonnel = 0,
                int severelyWoundedPersonnel = 0)
        {
            return new BrigadePresentationState(
                brigadeId:
                    brigadeId ?? Guid.NewGuid(),
                number:
                    7,
                type:
                    BrigadeType.Mechanic,
                currentPersonnel:
                    5,
                maximumUsefulPersonnel:
                    6,
                experience:
                    50,
                peakExperience:
                    60,
                morale:
                    80,
                fatigue:
                    10,
                nickname:
                    "Test Brigade",
                hasVeteranTradition:
                    false,
                isDisbanded:
                    false,
                currentModuleId:
                    moduleId,
                isWorking:
                    isWorking,
                lightlyWoundedPersonnel: lightlyWoundedPersonnel,
                severelyWoundedPersonnel: severelyWoundedPersonnel);
        }
    }
}