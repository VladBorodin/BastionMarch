using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Orders;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleTurnCoordinatorTests
    {
        private static readonly Guid FirstId = new Guid("20000000-0000-0000-0000-000000000001");
        private static readonly Guid SecondId = new Guid("20000000-0000-0000-0000-000000000002");
        private static readonly Guid SideId = new Guid("10000000-0000-0000-0000-000000000001");

        [Test]
        public void EachBastionHasOneLocalSessionAndStandaloneUnitHasNone()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var vehicle = CreateVehicle();
            var battle = Create(first, second, vehicle);
            Assert.That(Local(battle, first).Bastion, Is.SameAs(first.Bastion));
            Assert.That(Local(battle, second).Bastion, Is.SameAs(second.Bastion));
            Assert.That(Local(battle, first), Is.SameAs(Local(battle, first)));
            Assert.That(battle.TryGetLocalSession(vehicle.Id, out _), Is.False);
        }

        [Test]
        public void PlanningConfirmationAdvancesAllSessionsTogether()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var battle = Create(first, second);
            Confirm(battle);
            Assert.That(battle.CurrentTime.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(Local(battle, first).ConfirmedPlan, Is.Not.Null);
            Assert.That(Local(battle, second).ConfirmedPlan, Is.Not.Null);
            AssertAligned(battle, first, second);
        }

        [Test]
        public void InvalidLocalDraftPreventsConfirmationOfEveryPlan()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var battle = Create(first, second);
            var time = battle.CurrentTime;
            Local(battle, second).Draft.TryAddOrder(new PrepareWeaponMountOrder(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "missing"));
            Assert.That(battle.TryConfirmPlanning(time, out var failed), Is.False);
            Assert.That(failed, Is.EqualTo(second.Id));
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            Assert.That(Local(battle, first).ConfirmedPlan, Is.Null);
            Assert.That(Local(battle, second).ConfirmedPlan, Is.Null);
            AssertAligned(battle, first, second);
        }

        [Test]
        public void EmptyMovementStillResolvesEveryLocalPhase()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var battle = Create(first, second);
            Confirm(battle);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(Local(battle, first).LastPhaseResult.ActionPhase, Is.EqualTo(1));
            Assert.That(Local(battle, second).LastPhaseResult.ActionPhase, Is.EqualTo(1));
            Assert.That(battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            AssertAligned(battle, first, second);
        }

        [Test]
        public void SuccessfulMovementAndLocalPhaseShareOneTransition()
        {
            var first = CreateBastion(FirstId);
            InstallEngine(first.Bastion);
            var vehicle = CreateVehicle();
            var battle = Create(first, vehicle);
            var initial = battle.Space;
            Confirm(battle);
            var result = battle.TryResolvePhase(battle.CurrentTime, new[]
            {
                new BattleMoveRequest(first.Id, 10m), new BattleMoveRequest(vehicle.Id, 15m)
            });
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(battle.Space, Is.SameAs(result.Space));
            Assert.That(initial.TryGetParticipant(first.Id, out var original), Is.True);
            Assert.That(original.Position.X, Is.Zero);
            Assert.That(battle.Space.TryGetParticipant(first.Id, out var moved), Is.True);
            Assert.That(moved.Position.X, Is.EqualTo(10m));
            Assert.That(moved.Bastion, Is.SameAs(first.Bastion));
            Assert.That(battle.Space.TryGetParticipant(vehicle.Id, out var movedVehicle), Is.True);
            Assert.That(movedVehicle.Position.X, Is.EqualTo(485m));
            Assert.That(Local(battle, first).LastPhaseResult.ActionPhase, Is.EqualTo(1));
            AssertAligned(battle, first);
        }

        [Test]
        public void RejectedMovementLeavesAllLocalPhasesUntouchedAndAllowsRetry()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var battle = Create(first, second);
            Confirm(battle);
            var time = battle.CurrentTime;
            var space = battle.Space;
            var result = battle.TryResolvePhase(time, new[] { new BattleMoveRequest(second.Id, 10m) });
            Assert.That(result.FailureReason, Is.EqualTo(BattleMovementFailureReason.PropulsionUnavailable));
            Assert.That(battle.Space, Is.SameAs(space));
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            Assert.That(Local(battle, first).LastPhaseResult, Is.Null);
            Assert.That(Local(battle, second).LastPhaseResult, Is.Null);
            Assert.That(battle.IsFaulted, Is.False);
            Assert.That(battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            AssertAligned(battle, first, second);
        }

        [Test]
        public void StaleTimeCannotRepeatLocalPhase()
        {
            var first = CreateBastion(FirstId);
            var battle = Create(first);
            Confirm(battle);
            var time = battle.CurrentTime;
            battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>());
            var last = Local(battle, first).LastPhaseResult;
            Assert.Throws<InvalidOperationException>(() => battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(Local(battle, first).LastPhaseResult, Is.SameAs(last));
            Assert.That(battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
        }

        [Test]
        public void ManagedSessionRejectsIndependentTransitions()
        {
            var first = CreateBastion(FirstId);
            var battle = Create(first);
            var local = Local(battle, first);
            Assert.Throws<InvalidOperationException>(() => local.ConfirmPlanning());
            Confirm(battle);
            Assert.Throws<InvalidOperationException>(() => local.ResolveCurrentPhase());
            Assert.Throws<InvalidOperationException>(() => local.BeginNextTurn());
            AssertAligned(battle, first);
        }

        [Test]
        public void IndependentCycleMutationIsDetectedBeforeOtherSessionsAdvance()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var battle = Create(first, second);
            var time = battle.CurrentTime;
            Assert.That(Local(battle, second).Cycle.TryConfirmPlanning().IsSuccess, Is.True);
            Assert.Throws<InvalidOperationException>(() => battle.TryConfirmPlanning(time, out _));
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            Assert.That(Local(battle, first).Cycle.Stage, Is.EqualTo(TurnStage.Planning));
        }

        [Test]
        public void NextTurnResetsLocalDraftsAndPreservesSharedTurnNumber()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var battle = Create(first, second);
            Confirm(battle);
            battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>());
            battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>());
            Assert.That(battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            battle.BeginNextTurn(battle.CurrentTime);
            Assert.That(battle.CurrentTime.TurnNumber, Is.EqualTo(2));
            Assert.That(Local(battle, first).Draft.TurnNumber, Is.EqualTo(2));
            Assert.That(Local(battle, second).LastPhaseResult, Is.Null);
            AssertAligned(battle, first, second);
            Confirm(battle);
            battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>());
            Assert.That(Local(battle, first).LastPhaseResult.TurnNumber, Is.EqualTo(2));
        }

        [Test]
        public void UnexpectedLocalCommitErrorFaultsBattleAndPreventsReplay()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var battle = Create(first, second);
            Confirm(battle);
            // Deliberately corrupt the second local resource timeline.
            second.Bastion.ResolveAccumulatorCharging(2, 1, 1);
            var time = battle.CurrentTime;
            Assert.Throws<InvalidOperationException>(() => battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(battle.IsFaulted, Is.True);
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            Assert.That(Local(battle, first).LastPhaseResult.ActionPhase, Is.EqualTo(1));
            Assert.Throws<InvalidOperationException>(() => battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
        }

        [Test]
        public void StandaloneLocalSessionCanStillAdvanceNormally()
        {
            var local = new BastionTurnSession(new Bastion("Standalone", 4, 1), Profiles());
            Assert.That(local.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(local.ResolveCurrentPhase().ActionPhase, Is.EqualTo(1));
            Assert.That(local.ResolveCurrentPhase().ActionPhase, Is.EqualTo(2));
            Assert.That(local.BeginNextTurn().IsSuccess, Is.True);
        }

        private static BrigadeWorkProfileCatalog Profiles() => InitialBrigadeWorkProfiles.CreateCatalog();

        private static BattleTurnCoordinator Create(params BattleParticipant[] participants)
        {
            return new BattleTurnCoordinator(new BattleSpace(participants), Profiles());
        }

        private static BattleParticipant CreateBastion(Guid id)
        {
            var bastion = new Bastion(id, "Bastion", 4, 1);
            return BattleParticipant.FromBastion(bastion, SideId, default, new BattleGeometry(40m, 10m, BattleFacing.Right))
                .WithMovementLimits(new BattleMovementLimits(100m, 40m, 0m));
        }

        private static BattleParticipant CreateVehicle()
        {
            return new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Vehicle", new BattlePosition(500m, 0m),
                new BattleGeometry(5m, 2m, BattleFacing.Left)).WithMovementLimits(new BattleMovementLimits(50m, 20m, 0m));
        }

        private static void InstallEngine(Bastion bastion)
        {
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var placement = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placement.IsSuccess, Is.True);
            placement.Module.SetPowerMode(ModulePowerMode.Active);
            var crew = new Brigade(1, BrigadeType.Mechanic, 3, 3, experience: 50);
            Assert.That(bastion.TryAddBrigade(crew), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(crew.Id, placement.Module.Id).IsSuccess, Is.True);
            Assert.That(bastion.TryStartBrigadeWork(crew.Id).IsSuccess, Is.True);
        }

        private static BastionTurnSession Local(BattleTurnCoordinator battle, BattleParticipant participant)
        {
            Assert.That(battle.TryGetLocalSession(participant.Id, out var session), Is.True);
            return session;
        }

        private static void Confirm(BattleTurnCoordinator battle)
        {
            Assert.That(battle.TryConfirmPlanning(battle.CurrentTime, out var failed), Is.True);
            Assert.That(failed, Is.Null);
        }

        private static void AssertAligned(BattleTurnCoordinator battle, params BattleParticipant[] participants)
        {
            foreach (BattleParticipant participant in participants)
            {
                var cycle = Local(battle, participant).Cycle;
                Assert.That(cycle.TurnNumber, Is.EqualTo(battle.CurrentTime.TurnNumber));
                Assert.That(cycle.Stage, Is.EqualTo(battle.CurrentTime.Stage));
                Assert.That(cycle.CurrentActionPhase, Is.EqualTo(battle.CurrentTime.CurrentActionPhase));
                Assert.That(cycle.ActionPhaseCount, Is.EqualTo(battle.CurrentTime.ActionPhaseCount));
            }
        }
    }
}
