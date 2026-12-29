using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class ShowcaseScenarioTests
    {
        [Test]
        public void ThreeDeckHullPreservesSteppedArmorRealMountsAndRoomToExpand()
        {
            var s = ShowcaseScenario.Create();
            var hull = s.Hull;
            Assert.That((hull.Width, hull.DeckCount, hull.CompartmentCount, hull.ModuleCount),
                Is.EqualTo((12, 3, 28L, 12)));
            Assert.That(hull.CalculateDesignStatistics().OccupiedCellCount, Is.EqualTo(20));
            Assert.That(hull.HullMask.EnumerateCells().Where(c => !hull.TryGetModuleAt(c, out _)),
                Is.EquivalentTo(new[]
                {
                    new GridPosition(0, 0), new GridPosition(1, 0),
                    new GridPosition(7, 0), new GridPosition(8, 0),
                    new GridPosition(2, 1),
                    new GridPosition(6, 2), new GridPosition(7, 2), new GridPosition(8, 2)
                }));
            Assert.That(s.Shaft.Position, Is.EqualTo(new GridPosition(5, 0)));
            Assert.That(s.Shaft.Definition.Size, Is.EqualTo(new GridSize(1, 3)));
            Assert.That(s.Catalog.GetRequired(ShowcaseBattery.ThreeDeckShaftId), Is.SameAs(s.Shaft.Definition));
            Assert.That(s.Catalog.GetRequired(ModuleDefinitionIds.TwoDeckCargoShaft).Size.Height, Is.EqualTo(2));
            Assert.That(GameModuleDefinitions.CreateCatalog().TryGet(ShowcaseBattery.ThreeDeckShaftId, out _), Is.False);
            Assert.That(s.Gun.Position, Is.EqualTo(new GridPosition(11, 0)));
            Assert.That(s.Beam.Position, Is.EqualTo(new GridPosition(11, 1)));
            Assert.That(s.Store.Position, Is.EqualTo(new GridPosition(9, 0)));
            Assert.That(s.Generator.Position, Is.EqualTo(new GridPosition(9, 1)));
            var tracks = hull.ExteriorAttachments.Where(t =>
                    t.Kind == BastionExteriorAttachmentKind.TrackedRunningGear)
                .OrderBy(t => t.SocketBinding.Face.Cell.X).ToArray();
            Assert.That(tracks.Select(t => t.SocketBinding.ModuleId), Is.EqualTo(s.Drives.Select(d => d.Id)));
            Assert.That(tracks[0].MountingFaces.Select(f => f.Cell.X), Is.EquivalentTo(Enumerable.Range(0, 5)));
            Assert.That(tracks[1].MountingFaces.Select(f => f.Cell.X), Is.EquivalentTo(Enumerable.Range(6, 6)));
            Assert.That(s.Report.Contour.HasBaseArmor, Is.True);
            Assert.That(s.Report.Contour.SlopedPanelCount, Is.EqualTo(3));
            Assert.That(s.Report.Contour.AddedSectionArea, Is.EqualTo(2.5m));
        }

        [Test]
        public void PostedBrigadesAndQuartersAgreeWithWhatTheCutawayCanShow()
        {
            var s = ShowcaseScenario.Create();
            var hull = s.Hull;
            Assert.That(hull.BrigadeCount, Is.EqualTo(6));
            Assert.That(hull.CalculateCrewRosterSummary().TotalPersonnel, Is.EqualTo(18));
            Assert.That(hull.CalculateCrewCapacity().NominalSupportedPersonnel, Is.EqualTo(24));
            void At(ModuleInstance module, BrigadeType type, int number)
            {
                Assert.That(hull.TryGetBrigade(module.OccupyingBrigadeIds.Single(), out var crew), Is.True);
                Assert.That((crew.Number, crew.Type, crew.CurrentPersonnel), Is.EqualTo((number, type, 3)));
            }

            At(s.Quarters, BrigadeType.Gunner, 1);
            At(s.UpperQuarters, BrigadeType.Gunner, 2);
            At(s.Generator, BrigadeType.Engineer, 3);
            At(s.Store, BrigadeType.Logistics, 4);
            At(s.Drives[0], BrigadeType.Mechanic, 5);
            At(s.Drives[1], BrigadeType.Mechanic, 6);
            Assert.That(s.Report.Issues.Count, Is.EqualTo(2));
            Assert.That(s.Report.Issues.All(i => i.Code == BastionDesignIssueCode.UnsafeQuarters &&
                i.Severity == BastionDesignSeverity.Warning && i.ModuleId == s.Quarters.Id &&
                i.Restrictions == HabitationRestriction.CheckInsulation), Is.True);
        }

        [TestCase(false, false, false)]
        [TestCase(false, false, true)]
        [TestCase(false, true, false)]
        [TestCase(false, true, true)]
        [TestCase(true, false, false)]
        [TestCase(true, false, true)]
        [TestCase(true, true, false)]
        [TestCase(true, true, true)]
        public void AccessAndPowerHaveIndependentConsequences(bool blocked, bool doorOpen, bool powered)
        {
            var s = ShowcaseScenario.Create();
            s.SetLadderBlocked(blocked);
            s.SetStoreDoorOpen(doorOpen);
            s.SetGeneratorOnline(powered);
            bool access = !blocked || doorOpen;
            Assert.That((s.LadderBlocked, s.StoreDoorOpen, s.GeneratorOnline), Is.EqualTo((blocked, doorOpen, powered)));
            Assert.That(s.Report.CanApply && s.Report.MissionChecked, Is.True);
            Assert.That(s.Report.CanDeploy, Is.EqualTo(access && powered));
            Assert.That(s.Report.Propulsion.AvailableHorsePower, Is.EqualTo(powered ? 2400m : 0m));
            Assert.That(s.Report.Power.PowerReserve, Is.EqualTo(powered ? 4 : 0));
            Assert.That(s.HasCrewRoute, Is.EqualTo(access));
            Assert.That(s.CrewRoute.Count, Is.EqualTo(access ? 10 : 0));
            Assert.That(s.PhaseEnds, Is.EqualTo(access ? new[] { 3, 5, 6, 8, 9 } : Array.Empty<int>()));
            Assert.That(s.TravelPhases, Is.EqualTo(access ? 5 : (int?)null));

            // Check the larger graph too. Reserved cells beneath the passage must
            // not constitute a loophole around the closed door and blocked ladder.
            bool full = BrigadeTraversalRouteFinder.TryFindWithCompartments(s.Hull,
                BrigadeTraversalPosition.InModule(s.Quarters.Id), BrigadeTraversalPosition.InModule(s.Gun.Id),
                out _);
            Assert.That(full, Is.EqualTo(access));
            Assert.That(s.Report.Issues.Any(i =>
                i.Code == BastionDesignIssueCode.NoRoute && i.ModuleId == s.Gun.Id), Is.EqualTo(!access));
            Assert.That(s.FeedRoute, Is.EqualTo(new[] { new GridPosition(10, 0), new GridPosition(11, 0) }));
            Assert.That(s.FeedAvailable, Is.True);
            Assert.That(s.DeliveryPhases, Is.EqualTo(1));
            Assert.That(s.StoredPackages, Is.EqualTo(2));
            Assert.That(s.LoadedRounds, Is.Zero);
        }

        [Test]
        public void RouteTracesTheWideRoomsAndTheLiftCorridorWithoutMovingPeople()
        {
            var s = ShowcaseScenario.Create();
            var start = s.Quarters.OccupyingBrigadeIds.Single();
            var primary = s.CrewRoute;
            var middleDeck = Enumerable.Range(3, 8).Select(x => new GridPosition(x, 1));
            Assert.That(primary, Is.EqualTo(middleDeck.Concat(new[]
                { new GridPosition(11, 1), new GridPosition(11, 0) })));
            Assert.Throws<NotSupportedException>(() => ((IList<GridPosition>)primary).Clear());
            s.SetLadderBlocked(true);
            Assert.That(s.HasCrewRoute, Is.False);
            Assert.That(s.CrewRoute, Is.Empty);
            s.SetStoreDoorOpen(true);
            Assert.That(s.CrewRoute, Is.EqualTo(middleDeck.Concat(new[]
                { new GridPosition(10, 0), new GridPosition(11, 0) })));
            Assert.That(s.TravelPhases, Is.EqualTo(5));
            Assert.That(primary[8], Is.EqualTo(new GridPosition(11, 1)));
            Assert.That(s.Quarters.OccupyingBrigadeIds.Single(), Is.EqualTo(start));
            Assert.That(s.Gun.OccupyingBrigadeIds, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ActualGunCrewMatchesTheFivePhasePreviewAcrossThreeTurns(bool detour)
        {
            var s = ShowcaseScenario.Create();
            s.SetLadderBlocked(detour);
            s.SetStoreDoorOpen(detour);
            var crew = s.Quarters.OccupyingBrigadeIds.Single();
            var preview = new List<Guid>();
            foreach (var cell in s.CrewRoute)
            {
                Assert.That(s.Hull.TryGetModuleAt(cell, out var module), Is.True);
                if (module != s.Quarters && module != s.Shaft &&
                    (preview.Count == 0 || preview[preview.Count - 1] != module.Id))
                    preview.Add(module.Id);
            }

            Assert.That(s.Hull.TryGetModuleAt(new GridPosition(6, 1), out var workshop), Is.True);
            Assert.That(preview, Is.EqualTo(new[] { workshop.Id, s.Vent.Id, s.Generator.Id,
                detour ? s.Store.Id : s.Beam.Id, s.Gun.Id }));
            Assert.That(s.TravelPhases, Is.EqualTo(preview.Count));

            // Run a fresh local battle on the prepared hull. No showcase control
            // may change the assembly after the coordinator takes ownership.
            var participant = BattleParticipant.FromBastion(s.Hull, Guid.NewGuid(), default,
                new BattleGeometry(36m, 6m, BattleFacing.Right));
            var battle = new BattleTurnCoordinator(new BattleSpace(new[] { participant }),
                InitialBrigadeWorkProfiles.CreateCatalog(), actionPhaseCount: 2);
            Assert.That(battle.TryGetLocalSession(participant.Id, out var session), Is.True);
            var plan = session.TryPlanRoute(crew, s.Gun.Id, 1);
            Assert.That(plan.IsSuccess, Is.True, plan.FailureReason.ToString());

            for (int phase = 0; phase < preview.Count; phase++)
            {
                if (phase % 2 == 0)
                {
                    if (phase > 0)
                        battle.BeginNextTurn(battle.CurrentTime);
                    Assert.That(battle.TryConfirmPlanning(battle.CurrentTime, out _), Is.True);
                }
                Assert.That(battle.CurrentTime.TurnNumber, Is.EqualTo(1 + phase / 2));
                Assert.That(battle.CurrentTime.CurrentActionPhase, Is.EqualTo(1 + phase % 2));
                Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess,
                    Is.True);
                Assert.That(s.Hull.TryGetBrigadeOperationalState(crew, out var state), Is.True);
                Assert.That(state.CurrentModuleId, Is.EqualTo(preview[phase]));
                Assert.That(s.Hull.TryGetModuleAt(s.CrewRoute[s.PhaseEnds[phase]], out var arrival), Is.True);
                Assert.That(arrival.Id, Is.EqualTo(state.CurrentModuleId));
                Assert.That(plan.RoutePlan.IsCompleted, Is.EqualTo(phase == preview.Count - 1));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ClosedStoreDoorDoesNotConsumeOrBlockTheSingleFeedExercise(bool blockLadder)
        {
            var s = ShowcaseScenario.Create();
            s.SetLadderBlocked(blockLadder);
            Assert.That(s.StoreDoorOpen || s.FeedCompleted, Is.False);
            Assert.That(s.TryFeed(), Is.True);
            Assert.That(s.FeedAvailable, Is.False);
            Assert.That(s.FeedCompleted, Is.True);
            Assert.That(s.TryFeed(), Is.False);
            s.Refresh();
            Assert.That(s.Report.CanDeploy, Is.EqualTo(!blockLadder));
            Assert.That(s.HasCrewRoute, Is.EqualTo(!blockLadder));
            Assert.That(s.StoreDoorOpen, Is.False);
            Assert.That(s.StoredPackages, Is.EqualTo(1));
            Assert.That(s.LoadedRounds, Is.EqualTo(8));
            Assert.That(s.StoredPackages * s.Package.RoundsPerPackage + s.LoadedRounds, Is.EqualTo(16));
        }

        [Test]
        public void DamagedFeedLineCannotSupplyAReadyGunEvenWithAnOpenDoor()
        {
            var s = ShowcaseScenario.Create();
            s.SetStoreDoorOpen(true);
            Assert.That(s.Line.TryDamage(), Is.True);
            s.Refresh();
            Assert.That(s.HasCrewRoute, Is.True);
            Assert.That(s.Report.CanApply, Is.True);
            Assert.That(s.Report.CanDeploy || s.FeedAvailable, Is.False);
            Assert.That(s.TryFeed(), Is.False);
            Assert.That(s.StoredPackages, Is.EqualTo(2));
            Assert.That(s.LoadedRounds, Is.Zero);
            Assert.That(s.Report.Issues.Any(i => i.FireCode == BastionFireIssueCode.DamagedFeedLine), Is.True);
        }

        [Test]
        public void RestartingTheGeneratorRestoresTheDrivesWithoutResettingTheRouteOrAmmunition()
        {
            var s = ShowcaseScenario.Create();
            s.SetLadderBlocked(true);
            s.SetStoreDoorOpen(true);
            Assert.That(s.TryFeed(), Is.True);
            var bypass = s.CrewRoute;
            s.SetGeneratorOnline(false);
            Assert.That(s.Report.Issues.Any(i => i.FireCode == BastionFireIssueCode.InsufficientGridReserve), Is.True);
            Assert.That(s.Drives.All(m => m.EffectivePowerMode != ModulePowerMode.Active), Is.True);
            Assert.That(s.Report.Propulsion.AvailableHorsePower, Is.Zero);
            s.SetGeneratorOnline(true);
            Assert.That(s.Report.CanDeploy, Is.True);
            Assert.That(s.Report.Propulsion.AvailableHorsePower, Is.EqualTo(2400m));
            Assert.That(s.Drives.All(m => m.EffectivePowerMode == ModulePowerMode.Active), Is.True);
            Assert.That(s.CrewRoute, Is.EqualTo(bypass));
            Assert.That(s.LoadedRounds, Is.EqualTo(8));
            Assert.That(s.StoredPackages, Is.EqualTo(1));
        }

        [Test]
        public void ANewDrillHasItsOwnInventoryCrewAndControlState()
        {
            var first = ShowcaseScenario.Create();
            first.SetGeneratorOnline(false);
            first.SetLadderBlocked(true);
            Assert.That(first.TryFeed(), Is.True);
            var next = ShowcaseScenario.Create();
            Assert.That(next.Hull.Id, Is.Not.EqualTo(first.Hull.Id));
            Assert.That(next.Quarters.OccupyingBrigadeIds.Single(),
                Is.Not.EqualTo(first.Quarters.OccupyingBrigadeIds.Single()));
            Assert.That(next.LadderBlocked || next.StoreDoorOpen || next.FeedCompleted, Is.False);
            Assert.That(next.GeneratorOnline && next.FeedAvailable && next.Report.CanDeploy, Is.True);
            Assert.That(next.StoredPackages, Is.EqualTo(2));
            Assert.That(next.LoadedRounds, Is.Zero);
            Assert.That(first.Report.CanDeploy, Is.False);
        }

        [Test]
        public void DrillControlsCannotMutateABastionAcquiredByATurnSession()
        {
            var s = ShowcaseScenario.Create();
            _ = new BastionTurnSession(s.Hull, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.Throws<InvalidOperationException>(() => s.SetLadderBlocked(true));
            Assert.Throws<InvalidOperationException>(() => s.SetStoreDoorOpen(true));
            Assert.Throws<InvalidOperationException>(() => s.SetGeneratorOnline(false));
            Assert.Throws<InvalidOperationException>(() => s.TryFeed());
            Assert.That(s.LadderBlocked || s.StoreDoorOpen || s.FeedCompleted, Is.False);
            Assert.That(s.GeneratorOnline, Is.True);
            Assert.That(s.StoredPackages, Is.EqualTo(2));
        }
    }
}
