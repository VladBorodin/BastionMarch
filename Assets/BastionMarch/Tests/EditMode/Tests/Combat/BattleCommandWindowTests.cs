using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleCommandWindowTests
    {
        private sealed class Side
        {
            public FirstMarchBattery Battery { get; } = FirstMarchBattery.Create();
            public BattleParticipant Participant { get; }
            public Guid Id => Participant.Id;
            public Guid Gunner => Battery.Gun.WorkingBrigadeIds.Single();
            public BastionTurnSession Session { get; set; }
            public BastionBattleGridMapping Mapping { get; }

            public Side(decimal x, BattleFacing facing)
            {
                _ = new FirstMarchCrew(Battery);
                Participant = BattleParticipant.FromBastion(Battery.Hull, Guid.NewGuid(), new BattlePosition(x, 0m),
                    new BattleGeometry(48m, 8m, facing)).WithMovementLimits(new BattleMovementLimits(6m, 6m, 2m));
                Mapping = new BastionBattleGridMapping(Participant, 3m, 2m, default);
            }

            public BattleFirePlanEntry Shot(BattleAimTarget aim, int phase) =>
                new BattleFirePlanEntry(Mapping, new BattleFireOrder(Id,
                    new WeaponActionResourceRequest(Guid.NewGuid(), Battery.Gun.Id, "projectile", brigadeId: Gunner),
                    aim, Session.Cycle.TurnNumber, phase, default));

            public void Prepare(BattleAimTarget aim, int phase) =>
                Assert.That(Session.TryPlanWeaponPreparation(Gunner, Battery.Gun.Id, "projectile", phase, aim).IsSuccess, Is.True);
        }

        private sealed class Duel
        {
            public Side Left { get; } = new Side(-65m, BattleFacing.Right);
            public Side Right { get; } = new Side(65m, BattleFacing.Left);
            public BattleTurnCoordinator Battle { get; }

            public Duel(int count)
            {
                Battle = new BattleTurnCoordinator(new BattleSpace(new[] { Left.Participant, Right.Participant }),
                    InitialBrigadeWorkProfiles.CreateCatalog(), count, randomSeed: 0UL);
                foreach (var side in new[] { Left, Right })
                {
                    Assert.That(Battle.TryGetLocalSession(side.Id, out var session), Is.True);
                    side.Session = session;
                }
            }

            public void Confirm(params BattleFirePlanEntry[] plan) =>
                Assert.That(Battle.TryConfirmPlanningWithFire(Battle.CurrentTime, plan, out var reason, out _),
                    Is.True, reason.ToString());

            public void Advance(params BattleMoveRequest[] moves)
            {
                var time = Battle.CurrentTime;
                var budgets = new Dictionary<Guid, PhaseGridEnergyBudget>();
                foreach (var source in Battle.ConfirmedFirePlan.Where(p => p.Order.ActionPhase == time.CurrentActionPhase)
                    .Select(p => p.Order.SourceParticipantId).Distinct())
                {
                    Assert.That(Battle.TryOpenPhaseGridEnergyBudget(time, source, out var budget), Is.True);
                    budgets.Add(source, budget);
                }
                var fire = Battle.CreateConfirmedFireSources(time, budgets);
                var result = Battle.TryResolveSpatialPhaseWithFire(time, moves, Array.Empty<BattleParticipant>(),
                    Array.Empty<Guid>(), Array.Empty<BattleBrigadeTransferRequest>(),
                    Array.Empty<BattleExternalEncounterRequest>(), fire);
                Assert.That(result.IsSuccess, Is.True, result.FireAssessment?.FailureReason.ToString());
            }
        }

        [TestCase(1, 5)]
        [TestCase(3, 1)]
        public void NewDurationAppliesToAllParticipantsAndOldOverloadRetainsIt(int first, int next)
        {
            var duel = new Duel(first);
            var battle = duel.Battle;
            duel.Confirm();
            for (int i = 0; i < first; i++) duel.Advance();
            var end = battle.CurrentTime;
            Assert.That(end.ResolvedActionPhaseCount, Is.EqualTo(first));
            Assert.Throws<ArgumentOutOfRangeException>(() => battle.BeginNextTurn(end, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => battle.BeginNextTurn(end, -1));
            Assert.That(battle.IsFaulted, Is.False);
            Assert.That(battle.CurrentTime, Is.SameAs(end));

            battle.BeginNextTurn(end, next);
            Assert.Throws<InvalidOperationException>(() => battle.BeginNextTurn(end, first));
            Assert.That(end.ActionPhaseCount, Is.EqualTo(first));
            Assert.That(battle.CurrentTime.ResolvedActionPhaseCount, Is.Zero);
            Assert.That(battle.CurrentTime.Stage, Is.EqualTo(TurnStage.Planning));
            foreach (var side in new[] { duel.Left, duel.Right })
            {
                Assert.That(side.Session.Cycle.ActionPhaseCount, Is.EqualTo(next));
                Assert.That(side.Session.Draft.ActionPhaseCount, Is.EqualTo(next));
            }
            duel.Confirm();
            for (int i = 0; i < next; i++) duel.Advance();
            Assert.That(battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            battle.BeginNextTurn(battle.CurrentTime);
            Assert.That(battle.CurrentTime.TurnNumber, Is.EqualTo(3));
            Assert.That(battle.CurrentTime.ActionPhaseCount, Is.EqualTo(next));
        }

        [Test]
        public void OnlyCurrentActionTokenCanRequestAndLastPhaseHasNothingToCancel()
        {
            var duel = new Duel(2);
            var battle = duel.Battle;
            var planning = battle.CurrentTime;
            Assert.Throws<InvalidOperationException>(() => battle.TryRequestInterruption(planning));
            duel.Confirm();
            var first = battle.CurrentTime;
            var other = new Duel(2);
            other.Confirm();
            Assert.Throws<InvalidOperationException>(() => battle.TryRequestInterruption(other.Battle.CurrentTime));
            Assert.Throws<InvalidOperationException>(() => battle.TryRequestInterruption(planning));
            Assert.Throws<ArgumentNullException>(() => battle.TryRequestInterruption(null));
            duel.Advance();
            Assert.Throws<InvalidOperationException>(() => battle.TryRequestInterruption(first));
            Assert.That(battle.TryRequestInterruption(battle.CurrentTime), Is.False);
            Assert.That(battle.InterruptionRequested, Is.False);
            duel.Advance();
            Assert.Throws<InvalidOperationException>(() => battle.TryRequestInterruption(battle.CurrentTime));
            Assert.That(battle.CurrentTime.ResolvedActionPhaseCount, Is.EqualTo(2));
        }

        [Test]
        public void RejectedMovementDoesNotConsumeReactionThenOnePhaseAdvancesBothSidesExactlyOnce()
        {
            var duel = new Duel(6);
            var battle = duel.Battle;
            duel.Confirm();
            duel.Advance();
            var time = battle.CurrentTime;
            var space = battle.Space;
            Assert.That(battle.TryOpenPhaseGridEnergyBudget(time, duel.Left.Id, out var budget), Is.True);
            long available = budget.RemainingEnergyUnits;
            Assert.That(battle.TryRequestInterruption(time), Is.True);
            Assert.That(battle.TryRequestInterruption(time), Is.False);
            Assert.That(battle.TryResolvePhase(time, new[] { new BattleMoveRequest(duel.Left.Id, 999m) }).IsSuccess, Is.False);
            Assert.That(battle.InterruptionRequested, Is.True);
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            Assert.That(battle.Space, Is.SameAs(space));
            Assert.That(time.ResolvedActionPhaseCount, Is.EqualTo(1));
            Assert.That(budget.IsClosed, Is.False);
            Assert.That(budget.RemainingEnergyUnits, Is.EqualTo(available));
            duel.Advance(new BattleMoveRequest(duel.Left.Id, 1m), new BattleMoveRequest(duel.Right.Id, 1m));
            Assert.That(budget.IsClosed, Is.True);
            Assert.That(battle.InterruptionRequested, Is.False);
            Assert.That(battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(battle.CurrentTime.ResolvedActionPhaseCount, Is.EqualTo(2));
            Assert.That(battle.CurrentTime.ActionPhaseCount, Is.EqualTo(6));
            Assert.That(battle.CurrentTime.CurrentActionPhase, Is.Null);
            foreach (var side in new[] { duel.Left, duel.Right })
            {
                Assert.That(side.Session.Cycle.Stage, Is.EqualTo(TurnStage.TurnEnd));
                Assert.That(side.Session.Cycle.ResolvedActionPhaseCount, Is.EqualTo(2));
                Assert.That(side.Session.LastPhaseResult.ActionPhase, Is.EqualTo(2));
                Assert.That(side.Session.LastPhaseResult.Transition.CurrentStage, Is.EqualTo(TurnStage.TurnEnd));
                var position = battle.Space.Participants.Single(p => p.Id == side.Id).Position;
                Assert.That(position, Is.EqualTo(new BattlePosition(side == duel.Left ? -64m : 64m, 0m)));
            }
            Assert.Throws<InvalidOperationException>(() => battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            battle.BeginNextTurn(battle.CurrentTime);
            Assert.That(battle.CurrentTime.ActionPhaseCount, Is.EqualTo(6));
        }

        [Test]
        public void ReactionFiresBothSidesDiscardsLaterShotsAndCarriesFlightsAcrossShortTurns()
        {
            var duel = new Duel(5);
            var battle = duel.Battle;
            var plan = new List<BattleFirePlanEntry>();
            foreach (var side in new[] { duel.Left, duel.Right })
            {
                var other = side == duel.Left ? duel.Right : duel.Left;
                var aim = BattleAimTarget.AtParticipant(other.Id, new BattlePosition(46.5m, 1m));
                side.Prepare(aim, 1);
                side.Prepare(aim, 2);
                plan.Add(side.Shot(aim, 3));
                plan.Add(side.Shot(aim, 5));
            }
            duel.Confirm(plan.ToArray());
            duel.Advance();
            duel.Advance();
            Assert.That(battle.TryRequestInterruption(battle.CurrentTime), Is.True);
            duel.Advance();
            Assert.That(battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(battle.FireJournal.Select(r => r.OrderId), Is.EquivalentTo(
                plan.Where(p => p.Order.ActionPhase == 3).Select(p => p.Order.OrderId)));
            foreach (var side in new[] { duel.Left, duel.Right })
            {
                Assert.That(side.Battery.Gun.TryGetWeaponMount("projectile", out var mount), Is.True);
                Assert.That(mount.RecordedShotCount, Is.EqualTo(1));
                Assert.That(mount.Magazine.RemainingRounds, Is.EqualTo(6));
            }
            var flights = battle.ActiveDirectFlights.ToArray();
            Assert.That(flights, Has.Length.EqualTo(4));
            Assert.That(flights.All(f => f.TravelledDistance == 30m), Is.True);
            var left = duel.Left;
            var gun = left.Battery.Gun.WeaponMounts.Single();
            Assert.That(gun.RemainingReloadPhases, Is.EqualTo(2));
            battle.BeginNextTurn(battle.CurrentTime, 2);
            Assert.That(battle.ActiveDirectFlights, Is.EquivalentTo(flights));
            for (int i = 1; i <= 2; i++)
                Assert.That(left.Session.TryPlanWeaponReload(left.Gunner, left.Battery.Gun.Id, gun.MountKey, i).IsSuccess, Is.True);
            duel.Confirm();
            Assert.That(battle.TryRequestInterruption(battle.CurrentTime), Is.True);
            duel.Advance();
            Assert.That(gun.RemainingReloadPhases, Is.EqualTo(1));
            Assert.That(battle.ActiveDirectFlights.Select(f => f.OrderId), Is.EquivalentTo(flights.Select(f => f.OrderId)));
            Assert.That(battle.ActiveDirectFlights.All(f => f.TravelledDistance == 60m), Is.True);
            Assert.That(flights.All(f => f.TravelledDistance == 30m), Is.True);
            battle.BeginNextTurn(battle.CurrentTime, 1);
            Assert.That(gun.RemainingReloadPhases, Is.EqualTo(1));
            Assert.That(left.Session.Draft.OrderCount, Is.Zero);
            Assert.That(left.Session.TryPlanWeaponReload(left.Gunner, left.Battery.Gun.Id, gun.MountKey, 1).IsSuccess, Is.True);
            duel.Confirm();
            duel.Advance();
            Assert.That(gun.RemainingReloadPhases, Is.Zero);
            Assert.That(gun.Magazine.RemainingRounds, Is.EqualTo(6));
            Assert.That(battle.ActiveDirectFlights, Is.Empty);
            Assert.That(battle.LastDeliveryImpactResolutions, Has.Count.EqualTo(4));
            Assert.That(battle.FireJournal, Has.Count.EqualTo(2));
        }

        [Test]
        public void IncompletePreparationRetainsWorkButRequiresNewOrders()
        {
            var duel = new Duel(4);
            var battle = duel.Battle;
            var left = duel.Left;
            var aim = BattleAimTarget.AtParticipant(duel.Right.Id, new BattlePosition(46.5m, 1m));
            left.Prepare(aim, 1);
            left.Prepare(aim, 2);
            duel.Confirm(left.Shot(aim, 3));
            Assert.That(battle.TryRequestInterruption(battle.CurrentTime), Is.True);
            duel.Advance();
            Assert.That(left.Battery.Gun.TryGetWeaponMount("projectile", out var mount), Is.True);
            Assert.That(mount.PreparationProgress, Is.EqualTo(1));
            Assert.That(mount.IsReadyToFire, Is.False);
            battle.BeginNextTurn(battle.CurrentTime, 2);
            Assert.That(left.Session.Draft.OrderCount, Is.Zero);
            Assert.That(mount.PreparationProgress, Is.EqualTo(1));
            left.Prepare(aim, 1);
            duel.Confirm(left.Shot(aim, 2));
            duel.Advance();
            Assert.That(mount.IsReadyToFire, Is.True);
            duel.Advance();
            Assert.That(mount.RecordedShotCount, Is.EqualTo(1));
        }

        [Test]
        public void ReservedAutomaticFeedResumesWithoutLosingOrDuplicatingThePackage()
        {
            var duel = new Duel(4);
            var battle = duel.Battle;
            var left = duel.Left;
            Assert.That(left.Battery.Gun.TryGetWeaponMount("projectile", out var mount), Is.True);
            Assert.That(mount.Magazine.TryConsumeRounds(8), Is.True);
            // Start at the far end of the two-cell store to span two command windows.
            var battery = left.Battery;
            var line = new AmmoFeedLineState(new AmmoFeedLineDefinition("test.window.feed",
                battery.Store.Id, battery.Gun.Id, "projectile",
                new[] { battery.Store.Position, new GridPosition(14, 0), battery.Gun.Position }, 1, 2));
            int packages = battery.Store.AmmoStorage.GetFullPackageCount(battery.Package.Id);
            var result = left.Session.TryPlanAmmoFeedDelivery(line, battery.Package, out var job);
            Assert.That(result, Is.EqualTo(AmmoFeedDeliveryStartFailureReason.None));
            duel.Confirm();
            Assert.That(battle.TryRequestInterruption(battle.CurrentTime), Is.True);
            duel.Advance();
            Assert.That(job.CompletedPhases, Is.EqualTo(1));
            Assert.That(job.IsActive, Is.True);
            Assert.That(battery.Store.AmmoStorage.GetFullPackageCount(battery.Package.Id), Is.EqualTo(packages));
            for (int i = 1; i < job.RequiredPhases; i++)
            {
                battle.BeginNextTurn(battle.CurrentTime, 1);
                Assert.That(left.Session.ActiveAmmoFeedDeliveryJobs.Single(), Is.SameAs(job));
                Assert.That(job.CompletedPhases, Is.EqualTo(i));
                duel.Confirm();
                duel.Advance();
            }
            Assert.That(job.IsDelivered, Is.True);
            Assert.That(left.Session.ActiveAmmoFeedDeliveryJobs, Is.Empty);
            Assert.That(mount.Magazine.RemainingRounds, Is.EqualTo(8));
            Assert.That(battery.Store.AmmoStorage.GetFullPackageCount(battery.Package.Id), Is.EqualTo(packages - 1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void InterruptedRouteKeepsTheStepOnlyNaturalEndCarriesIntent(bool interrupt)
        {
            var duel = new Duel(interrupt ? 3 : 1);
            var battle = duel.Battle;
            var left = duel.Left;
            var mechanic = left.Battery.Shops.WorkingBrigadeIds.Single();
            Assert.That(left.Session.TryPlanRoute(mechanic, left.Battery.Gun.Id, 1).IsSuccess, Is.True);
            var route = left.Session.RoutePlans.Single();
            duel.Confirm();
            if (interrupt) Assert.That(battle.TryRequestInterruption(battle.CurrentTime), Is.True);
            duel.Advance();
            Assert.That(route.CompletedStepCount, Is.EqualTo(1));
            Assert.That(route.IsBlocked, Is.False);
            Assert.That(route.IsCancelled, Is.EqualTo(interrupt));
            Assert.That(route.IsActive, Is.EqualTo(!interrupt));
            battle.BeginNextTurn(battle.CurrentTime, 2);
            Assert.That(left.Session.Draft.OrderCount, Is.EqualTo(interrupt ? 0 : 2));
        }

        [Test]
        public void SkippedShieldOrderDoesNotApplyAtEarlyEndOrLeakIntoNewDraft()
        {
            var hull = new Bastion(Guid.NewGuid(), "Shield", 4, 4);
            var sample = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition("test.window.shield", "test.window.shield.name",
                sample.Category, sample.Type, new GridSize(1, 1), 1, 1, 10, 5, 2, 0, 1, 0,
                new CrewRequirement(0, 0, 0), new IModuleFeatureDefinition[]
                {
                    new ShieldModuleFeatureDefinition(new ShieldFieldDefinition(100, 10, 1, 3, 1),
                        false, new GridPosition(0, 0), 2, 10)
                });
            var shield = hull.TryInstallModule(definition, new GridPosition(1, 2)).Module;
            var side = BattleParticipant.FromBastion(hull, Guid.NewGuid(), default, new BattleGeometry(40, 40, BattleFacing.Right));
            var battle = new BattleTurnCoordinator(new BattleSpace(new[] { side }), InitialBrigadeWorkProfiles.CreateCatalog(), 3);
            Assert.That(battle.TryGetLocalSession(side.Id, out var local), Is.True);
            Assert.That(battle.TryScheduleShieldConfiguration(battle.CurrentTime, side.Id, shield.Id, 2,
                ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            Assert.That(battle.TryConfirmPlanning(battle.CurrentTime, out _), Is.True);
            Assert.That(battle.TryRequestInterruption(battle.CurrentTime), Is.True);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(local.ShieldConfigurationJournal, Is.Empty);
            battle.BeginNextTurn(battle.CurrentTime, 2);
            Assert.That(local.PlannedShieldConfigurationOrders, Is.Empty);
            Assert.That(battle.TryConfirmPlanning(battle.CurrentTime, out _), Is.True);
            for (int i = 0; i < 2; i++)
                Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(local.ShieldConfigurationJournal, Is.Empty);
        }
    }
}
