using System;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Resolution;
using NUnit.Framework;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class TechnicalBattlePhaseProgressionTests
    {
        private static readonly BattlePosition Target = new BattlePosition(43m, 4m);

        private static OwnedBattleBastionState Own(TechnicalBattleScenarioSnapshot snapshot) =>
            snapshot.Owned.Bastions.Single();

        private static OwnedWeaponPresentationState Loaded(TechnicalBattleScenarioSnapshot snapshot) =>
            Own(snapshot).WeaponRoster.Weapons.Single(item => item.HasAmmunitionForDefaultAction);

        private static TechnicalBattleAimDraft Point(TechnicalBattleScenarioSnapshot snapshot,
            OwnedWeaponPresentationState weapon)
        {
            var selection = new TechnicalBattleAimSelection();
            selection.Reconcile(Own(snapshot), weapon, snapshot.Intel, null);
            Assert.That(selection.TrySetPoint(Target), Is.True);
            return selection.Draft;
        }

        private static TechnicalBattleScenarioSnapshot Advance(TechnicalBattleScenario scenario,
            TechnicalBattleScenarioSnapshot before)
        {
            Assert.That(scenario.TryAdvancePhase(before), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            Assert.That(scenario.TryAdvancePhase(before), Is.EqualTo(TechnicalBattlePlanningFailure.StaleSnapshot));
            return scenario.Capture();
        }

        private static TechnicalBattleScenarioSnapshot Confirm(TechnicalBattleScenario scenario,
            TechnicalBattleScenarioSnapshot before)
        {
            Assert.That(scenario.TryConfirmPlanning(before), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            return scenario.Capture();
        }

        private static TechnicalBattleScenarioSnapshot NextTurn(TechnicalBattleScenario scenario,
            TechnicalBattleScenarioSnapshot before)
        {
            Assert.That(scenario.TryBeginNextTurn(before), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            Assert.That(scenario.TryBeginNextTurn(before), Is.EqualTo(TechnicalBattlePlanningFailure.StaleSnapshot));
            return scenario.Capture();
        }

        [Test]
        public void UnreadyConfirmedOrderIsSkippedWithoutFreezingThePhaseOrRefreshingIntel()
        {
            var scenario = TechnicalBattleScenario.CreateWeaponSelectionScenario(demoBrigadeRoute: true);
            var before = scenario.Capture();
            var weapon = Loaded(before);
            var contact = before.Intel.Contacts.Single();
            var foreign = TechnicalBattleScenario.CreateWeaponSelectionScenario().Capture();
            Assert.That(scenario.TryAdvancePhase(foreign), Is.EqualTo(TechnicalBattlePlanningFailure.StaleSnapshot));
            Assert.That(scenario.TryAdvancePhase(before), Is.EqualTo(TechnicalBattlePlanningFailure.WrongStage));
            Assert.That(scenario.TryBeginNextTurn(before), Is.EqualTo(TechnicalBattlePlanningFailure.WrongStage));
            Assert.That(scenario.TryQueueFire(before, Point(before, weapon), 1), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var queued = scenario.Capture();
            var order = queued.OwnFirePlan.Single();
            var active = Confirm(scenario, queued);
            Assert.That(active.OwnFireOutcomes, Is.Empty);

            var phase2 = Advance(scenario, active);
            Assert.That(phase2.Owned.Phase.CurrentActionPhase, Is.EqualTo(2));
            var skipped = phase2.OwnFireOutcomes.Single();
            Assert.That(skipped.OrderId, Is.EqualTo(order.OrderId));
            Assert.That(skipped.Outcome, Is.EqualTo(TechnicalBattleFireOutcome.Skipped));
            Assert.That(skipped.ActionPhase, Is.EqualTo(1));
            Assert.That(Loaded(phase2).RecordedShotCount, Is.Zero);
            Assert.That(Loaded(phase2).RemainingRounds, Is.EqualTo(8));
            Assert.That(phase2.Intel.ReferenceActionPhase, Is.EqualTo(2));
            Assert.That(phase2.Intel.Contacts.Single().Freshness, Is.EqualTo(BattleContactFreshness.LastKnown));
            Assert.That(phase2.Intel.Contacts.Single().ObservedPosition, Is.EqualTo(contact.ObservedPosition));
            Assert.That(active.Intel.ReferenceActionPhase, Is.EqualTo(1));
            Assert.That(active.OwnFireOutcomes, Is.Empty);

            var end = Advance(scenario, phase2);
            Assert.That(end.Owned.Phase.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(end.OwnFireOutcomes.Single().OrderId, Is.EqualTo(order.OrderId));
            var next = NextTurn(scenario, end);
            Assert.That(next.Owned.Phase.TurnNumber, Is.EqualTo(2));
            Assert.That(next.Owned.Phase.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(next.IsFirePlanConfirmed, Is.False);
            Assert.That(next.OwnFirePlan, Is.Empty);
            Assert.That(next.OwnFireOutcomes, Is.Empty);
            Assert.That(next.Intel.ReferenceTurnNumber, Is.EqualTo(2));
            Assert.That(next.Intel.Contacts.Single().ObservedTurnNumber, Is.EqualTo(1));
            Assert.That(end.OwnFireOutcomes.Count, Is.EqualTo(1));
        }

        [Test]
        public void ActualPreparationAndAimingAcrossPhasesEnableASingleRealProjectileAction()
        {
            var scenario = TechnicalBattleScenario.CreateWeaponExecutionScenario();
            var start = scenario.Capture();
            var weapon = Loaded(start);
            var own = Own(start);
            var gunner = own.Bastion.Brigades.Single(item => item.CurrentModuleId == weapon.ModuleId);
            var aim = Point(start, weapon);
            Assert.That(weapon.RequiredGunners, Is.EqualTo(3));
            Assert.That(weapon.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(scenario.TryQueuePreparation(start, aim, 1, gunner.BrigadeId),
                Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var one = scenario.Capture();
            Assert.That(one.OwnWeaponWork.Single().Target.HasSameIntent(aim.Target), Is.True);
            Assert.That(Loaded(one).Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(scenario.TryQueueFire(one, aim, 1, gunner.BrigadeId),
                Is.EqualTo(TechnicalBattlePlanningFailure.DuplicateMount));
            Assert.That(scenario.TryQueuePreparation(one, aim, 1, gunner.BrigadeId),
                Is.EqualTo(TechnicalBattlePlanningFailure.DuplicateMount));
            Assert.That(scenario.TryCancelWeaponWork(one, one.OwnWeaponWork.Single().OrderId),
                Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var cancelled = scenario.Capture();
            Assert.That(cancelled.OwnWeaponWork, Is.Empty);
            Assert.That(scenario.TryQueuePreparation(cancelled, aim, 1, gunner.BrigadeId),
                Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var again = scenario.Capture();
            Assert.That(scenario.TryQueuePreparation(again, aim, 2, gunner.BrigadeId),
                Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var planned = scenario.Capture();
            Assert.That(planned.OwnWeaponWork.Select(item => item.ActionPhase), Is.EqualTo(new[] { 1, 2 }));

            var active = Confirm(scenario, planned);
            Assert.That(Loaded(active).Stage, Is.EqualTo(WeaponMountStage.Idle));
            var afterPrep = Advance(scenario, active);
            Assert.That(Loaded(afterPrep).Stage, Is.EqualTo(WeaponMountStage.Aiming));
            var afterAim = Advance(scenario, afterPrep);
            Assert.That(Loaded(afterAim).Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));
            Assert.That(Loaded(afterAim).RemainingRounds, Is.EqualTo(8));

            var next = NextTurn(scenario, afterAim);
            Assert.That(next.OwnWeaponWork, Is.Empty);
            var readyGun = Loaded(next);
            var fireAim = Point(next, readyGun);
            Assert.That(TechnicalBattleWeaponReadinessState.Assess(next.Owned, own.ParticipantId, next.Intel,
                readyGun, fireAim).Aim, Is.EqualTo(TechnicalBattleAimCheck.Compatible));
            Assert.That(scenario.TryQueueFire(next, fireAim, 1, gunner.BrigadeId),
                Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var firePlan = scenario.Capture();
            var order = firePlan.OwnFirePlan.Single();
            Assert.That(order.BrigadeId, Is.EqualTo(gunner.BrigadeId));
            var firing = Confirm(scenario, firePlan);
            Assert.That(Loaded(firing).RemainingRounds, Is.EqualTo(8));
            var afterShot = Advance(scenario, firing);
            var outcome = afterShot.OwnFireOutcomes.Single();
            Assert.That(outcome.OrderId, Is.EqualTo(order.OrderId));
            Assert.That(outcome.Outcome, Is.EqualTo(TechnicalBattleFireOutcome.Fired));
            Assert.That(Loaded(afterShot).RemainingRounds, Is.EqualTo(6));
            Assert.That(Loaded(afterShot).RecordedShotCount, Is.EqualTo(1));
            Assert.That(Loaded(afterShot).Stage, Is.EqualTo(WeaponMountStage.Recovering));
            Assert.That(Loaded(firing).RecordedShotCount, Is.Zero);

            var end = Advance(scenario, afterShot);
            Assert.That(end.OwnFireOutcomes.Count, Is.EqualTo(1));
            Assert.That(Loaded(end).RecordedShotCount, Is.EqualTo(1));
            var reload = NextTurn(scenario, end);
            Assert.That(scenario.TryQueueReload(reload, own.ParticipantId, weapon.ModuleId, weapon.MountKey, 1, gunner.BrigadeId),
                Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var reloadPlan = scenario.Capture();
            Assert.That(reloadPlan.OwnWeaponWork.Single().Kind, Is.EqualTo(TechnicalBattleWeaponWorkKind.Reload));
            Assert.That(scenario.TryQueueReload(reloadPlan, own.ParticipantId, weapon.ModuleId, weapon.MountKey, 2, gunner.BrigadeId),
                Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var recovering = Confirm(scenario, scenario.Capture());
            var reload1 = Advance(scenario, recovering);
            Assert.That(Loaded(reload1).RemainingReloadPhases, Is.EqualTo(1));
            var reload2 = Advance(scenario, reload1);
            Assert.That(Loaded(reload2).Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(Loaded(reload2).RemainingRounds, Is.EqualTo(6));
            Assert.That(Loaded(reload2).RecordedShotCount, Is.EqualTo(1));
        }

        private static OwnedWeaponPresentationState EmptyGun(TechnicalBattleScenarioSnapshot snapshot) =>
            Own(snapshot).WeaponRoster.Weapons.Single(item => item.HasMagazine && item.LoadedAmmunitionId == null);

        private static Guid Crew(TechnicalBattleScenarioSnapshot snapshot, OwnedWeaponPresentationState gun) =>
            Own(snapshot).Bastion.Brigades.Single(item => item.CurrentModuleId == gun.ModuleId).BrigadeId;

        private static TechnicalBattleScenarioSnapshot Prepare(TechnicalBattleScenario scenario,
            TechnicalBattleScenarioSnapshot snapshot, OwnedWeaponPresentationState gun, int phase)
        {
            Assert.That(scenario.TryQueuePreparation(snapshot, Point(snapshot, gun), phase, Crew(snapshot, gun)),
                Is.EqualTo(TechnicalBattlePlanningFailure.None));
            return scenario.Capture();
        }

        private static TechnicalBattleScenarioSnapshot Fire(TechnicalBattleScenario scenario,
            TechnicalBattleScenarioSnapshot snapshot, OwnedWeaponPresentationState gun, int phase)
        {
            Assert.That(scenario.TryQueueFire(snapshot, Point(snapshot, gun), phase, Crew(snapshot, gun)),
                Is.EqualTo(TechnicalBattlePlanningFailure.None));
            return scenario.Capture();
        }

        [Test]
        public void IndependentMountsProgressAcrossTurnsWithoutMutatingEachOther()
        {
            var scenario = TechnicalBattleScenario.CreateWeaponExecutionScenario();
            var state = scenario.Capture();
            state = Prepare(scenario, state, Loaded(state), 1);
            state = Prepare(scenario, state, Loaded(state), 2);
            state = Advance(scenario, Confirm(scenario, state));
            Assert.That(Loaded(state).Stage, Is.EqualTo(WeaponMountStage.Aiming));
            Assert.That(EmptyGun(state).Stage, Is.EqualTo(WeaponMountStage.Idle));
            state = NextTurn(scenario, Advance(scenario, state));

            state = Fire(scenario, state, Loaded(state), 1);
            state = Prepare(scenario, state, EmptyGun(state), 1);
            state = Prepare(scenario, state, EmptyGun(state), 2);
            state = Confirm(scenario, state);
            Assert.That(state.OwnWeaponWork.Count, Is.EqualTo(2));
            Assert.That(state.OwnWeaponWork.All(item => item.SourceParticipantId == Own(state).ParticipantId &&
                item.ModuleId == EmptyGun(state).ModuleId && item.MountKey == EmptyGun(state).MountKey), Is.True);
            Assert.That(Loaded(state).Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));
            Assert.That(Loaded(state).RemainingRounds, Is.EqualTo(8));
            Assert.That(EmptyGun(state).Stage, Is.EqualTo(WeaponMountStage.Idle));

            var afterShot = Advance(scenario, state);
            Assert.That(afterShot.OwnFireOutcomes.Single().Outcome, Is.EqualTo(TechnicalBattleFireOutcome.Fired));
            Assert.That(Loaded(afterShot).RemainingRounds, Is.EqualTo(6));
            Assert.That(Loaded(afterShot).RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(EmptyGun(afterShot).Stage, Is.EqualTo(WeaponMountStage.Aiming));
            state = NextTurn(scenario, Advance(scenario, afterShot));
            Assert.That(EmptyGun(state).Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));
            Assert.That(Loaded(state).RemainingReloadPhases, Is.EqualTo(2));

            var gun = Loaded(state);
            Assert.That(scenario.TryQueueReload(state, Own(state).ParticipantId, gun.ModuleId, gun.MountKey,
                1, Crew(state, gun)), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            state = scenario.Capture();
            Assert.That(state.OwnWeaponWork.Single().SourceParticipantId, Is.EqualTo(Own(state).ParticipantId));
            state = Fire(scenario, state, EmptyGun(state), 1);
            state = Advance(scenario, Confirm(scenario, state));
            Assert.That(state.OwnFireOutcomes.Single().FailureReason, Is.EqualTo(TechnicalBattleFireFailureReason.MagazineNotLoaded));
            Assert.That(EmptyGun(state).RecordedShotCount, Is.Zero);
            Assert.That(Loaded(state).RemainingReloadPhases, Is.EqualTo(1));
            Assert.That(Loaded(state).RemainingRounds, Is.EqualTo(6));
            Assert.That(Loaded(afterShot).RemainingReloadPhases, Is.EqualTo(2));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LoadedAndEmptyPreparedMountsResolveFireIndependently(bool emptyFirst)
        {
            var scenario = TechnicalBattleScenario.CreateWeaponExecutionScenario(intelMode: TechnicalBattleIntelMode.Unobserved);
            var state = scenario.Capture();
            for (int phase = 1; phase <= 2; phase++)
            {
                state = Prepare(scenario, state, Loaded(state), phase);
                state = Prepare(scenario, state, EmptyGun(state), phase);
            }
            state = Advance(scenario, Confirm(scenario, state));
            state = NextTurn(scenario, Advance(scenario, state));
            var loaded = Loaded(state);
            var empty = EmptyGun(state);
            Assert.That(loaded.MountKey, Is.EqualTo(empty.MountKey));
            Assert.That(loaded.ModuleId, Is.Not.EqualTo(empty.ModuleId));
            Assert.That(loaded.Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));
            Assert.That(empty.Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));
            state = Fire(scenario, state, emptyFirst ? empty : loaded, 1);
            state = Fire(scenario, state, emptyFirst ? Loaded(state) : EmptyGun(state), 1);
            var active = Confirm(scenario, state);
            var resolved = Advance(scenario, active);
            Assert.That(resolved.Owned.Phase.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(resolved.Intel.Contacts, Is.Empty);
            Assert.That(resolved.OwnFireOutcomes.Count, Is.EqualTo(2));
            foreach (var order in active.OwnFirePlan)
            {
                var result = resolved.OwnFireOutcomes.Single(item => item.OrderId == order.OrderId);
                Assert.That(result.SourceParticipantId, Is.EqualTo(Own(active).ParticipantId));
                Assert.That(result.ModuleId, Is.EqualTo(order.ModuleId));
                Assert.That(result.MountKey, Is.EqualTo(order.MountKey));
                Assert.That(result.TurnNumber, Is.EqualTo(2));
                Assert.That(result.ActionPhase, Is.EqualTo(1));
                bool fired = order.ModuleId == loaded.ModuleId;
                Assert.That(result.Outcome, Is.EqualTo(fired ? TechnicalBattleFireOutcome.Fired : TechnicalBattleFireOutcome.Skipped));
                Assert.That(result.FailureReason, Is.EqualTo(fired ? TechnicalBattleFireFailureReason.None :
                    TechnicalBattleFireFailureReason.MagazineNotLoaded));
            }
            Assert.That(Loaded(active).RemainingRounds, Is.EqualTo(8));
            Assert.That(Loaded(resolved).RemainingRounds, Is.EqualTo(6));
            Assert.That(Loaded(resolved).RecordedShotCount, Is.EqualTo(1));
            Assert.That(EmptyGun(resolved).RemainingRounds, Is.Zero);
            Assert.That(EmptyGun(resolved).RecordedShotCount, Is.Zero);
            Assert.That(EmptyGun(resolved).Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));
            Assert.That(EmptyGun(resolved).RemainingReloadPhases, Is.Zero);
            Assert.That(NextTurn(scenario, Advance(scenario, resolved)).OwnFireOutcomes, Is.Empty);
            Assert.That(resolved.OwnFireOutcomes.Count, Is.EqualTo(2));
        }

        [Test]
        public void SameModuleAndRepeatedMountKeepFailuresByOrderId()
        {
            var scenario = TechnicalBattleScenario.CreateWeaponExecutionScenario();
            var state = scenario.Capture();
            var gun = Loaded(state);
            var beam = Own(state).WeaponRoster.Weapons.Single(item =>
                item.ModuleId == gun.ModuleId && item.MountKey != gun.MountKey);
            var aim = new TechnicalBattleAimSelection();
            aim.Reconcile(Own(state), beam, state.Intel, null);
            Assert.That(aim.TrySetPoint(new BattlePosition(500m, 4m)), Is.True);
            Assert.That(scenario.TryQueueFire(state, aim.Draft, 1, Crew(state, beam)),
                Is.EqualTo(TechnicalBattlePlanningFailure.None));
            state = scenario.Capture();
            // The assigned crew belongs to the other module. Deployment is checked at execution.
            Assert.That(scenario.TryQueueFire(state, Point(state, Loaded(state)), 1, Crew(state, EmptyGun(state))),
                Is.EqualTo(TechnicalBattlePlanningFailure.None));
            state = scenario.Capture();
            state = Fire(scenario, state, Loaded(state), 2);
            var active = Confirm(scenario, state);
            var first = Advance(scenario, active);
            Assert.That(first.OwnFireOutcomes.Count, Is.EqualTo(2));
            var end = Advance(scenario, first);
            var results = end.OwnFireOutcomes.ToDictionary(item => item.OrderId);
            Assert.That(results.Count, Is.EqualTo(3));
            foreach (var order in active.OwnFirePlan)
            {
                var result = results[order.OrderId];
                Assert.That(result.Outcome, Is.EqualTo(TechnicalBattleFireOutcome.Skipped));
                Assert.That(result.ActionPhase, Is.EqualTo(order.ActionPhase));
                Assert.That(result.ModuleId, Is.EqualTo(gun.ModuleId));
                Assert.That(result.MountKey, Is.EqualTo(order.MountKey));
                var expected = order.MountKey == beam.MountKey ? TechnicalBattleFireFailureReason.OutOfRange :
                    order.ActionPhase == 1 ? TechnicalBattleFireFailureReason.CrewInOtherModule :
                    TechnicalBattleFireFailureReason.WeaponNotReady;
                Assert.That(result.FailureReason, Is.EqualTo(expected));
            }
            Assert.That(Loaded(end).RemainingRounds, Is.EqualTo(8));
            Assert.That(Own(end).WeaponRoster.Weapons.All(item => item.RecordedShotCount == 0), Is.True);
            Assert.That(end.Owned.Phase.Stage, Is.EqualTo(TurnStage.TurnEnd));
        }

        [Test]
        public void SkippedFirePreservesAuthoritativeFailureReason()
        {
            // The empty gun is still aiming in phase 1. Phase 2 removes that blocker,
            // leaving an unloaded magazine. Reassessing the new snapshot would misreport phase 1.
            var scenario = TechnicalBattleScenario.CreateWeaponExecutionScenario();
            var state = scenario.Capture();
            state = Prepare(scenario, state, EmptyGun(state), 1);
            state = Advance(scenario, Confirm(scenario, state));
            state = NextTurn(scenario, Advance(scenario, state));
            Assert.That(EmptyGun(state).Stage, Is.EqualTo(WeaponMountStage.Aiming));
            state = Fire(scenario, state, EmptyGun(state), 1);
            state = Prepare(scenario, state, EmptyGun(state), 2);
            var active = Confirm(scenario, state);
            var afterSkip = Advance(scenario, active);
            var failure = afterSkip.OwnFireOutcomes.Single();
            Assert.That(failure.OrderId, Is.EqualTo(active.OwnFirePlan.Single().OrderId));
            Assert.That(failure.Outcome, Is.EqualTo(TechnicalBattleFireOutcome.Skipped));
            Assert.That(failure.FailureReason, Is.EqualTo(TechnicalBattleFireFailureReason.WeaponNotReady));
            var end = Advance(scenario, afterSkip);
            Assert.That(end.Owned.Phase.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(EmptyGun(end).Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));
            Assert.That(EmptyGun(end).HasAmmunitionForDefaultAction, Is.False);
            Assert.That(EmptyGun(end).RecordedShotCount, Is.Zero);
            Assert.That(Loaded(end).RemainingRounds, Is.EqualTo(8));
            Assert.That(end.OwnFireOutcomes.Single().FailureReason, Is.EqualTo(TechnicalBattleFireFailureReason.WeaponNotReady));
            Assert.That(scenario.Capture().OwnFireOutcomes.Single().OrderId, Is.EqualTo(failure.OrderId));
        }

        private static TechnicalBattleScenarioSnapshot Reload(TechnicalBattleScenario scenario,
            TechnicalBattleScenarioSnapshot state, OwnedWeaponPresentationState gun, int phase)
        {
            Assert.That(scenario.TryQueueReload(state, Own(state).ParticipantId, gun.ModuleId, gun.MountKey,
                phase, Crew(state, gun)), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            return scenario.Capture();
        }

        private static void CheckWork(TechnicalBattleScenarioSnapshot state, int phase,
            OrderPhaseAssessmentFailureReason expected = OrderPhaseAssessmentFailureReason.None)
        {
            var work = state.OwnWeaponWork.Single(item => item.ActionPhase == phase);
            Assert.That(work.SourceParticipantId, Is.EqualTo(Own(state).ParticipantId));
            Assert.That(work.Result, Is.Not.Null);
            Assert.That(work.Result.OrderId, Is.EqualTo(work.OrderId));
            Assert.That(work.Result.TurnNumber, Is.EqualTo(state.Owned.Phase.TurnNumber));
            Assert.That(work.Result.ActionPhase, Is.EqualTo(phase));
            Assert.That(work.Result.WasCommitted, Is.EqualTo(expected == OrderPhaseAssessmentFailureReason.None));
            Assert.That(work.Result.AssessmentFailureReason, Is.EqualTo(expected));
        }

        [Test]
        public void RedundantAimFailsWithoutBlockingAnotherShotOrChangingEarlierWork()
        {
            var scenario = TechnicalBattleScenario.CreateWeaponExecutionScenario(demoBrigadeRoute: true);
            var state = scenario.Capture();
            state = Prepare(scenario, state, Loaded(state), 1);
            state = Prepare(scenario, state, Loaded(state), 2);
            state = Prepare(scenario, state, EmptyGun(state), 1);
            state = Advance(scenario, Confirm(scenario, state));
            Assert.That(state.OwnWeaponWork.Count, Is.EqualTo(3));
            Assert.That(state.OwnWeaponWork.Count(item => item.Result != null), Is.EqualTo(2));
            state = NextTurn(scenario, Advance(scenario, state));
            Assert.That(EmptyGun(state).Stage, Is.EqualTo(WeaponMountStage.Aiming));

            state = Prepare(scenario, state, EmptyGun(state), 1);
            state = Prepare(scenario, state, EmptyGun(state), 2);
            state = Fire(scenario, state, Loaded(state), 2);
            var confirmed = Confirm(scenario, state);
            Assert.That(confirmed.OwnWeaponWork.All(item => item.Result == null), Is.True);
            var first = Advance(scenario, confirmed);
            Assert.That(EmptyGun(first).Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));
            CheckWork(first, 1);
            Assert.That(first.OwnFireOutcomes, Is.Empty);

            var end = Advance(scenario, first);
            CheckWork(end, 1);
            CheckWork(end, 2, OrderPhaseAssessmentFailureReason.WeaponPreparationRejected);
            var rejected = end.OwnWeaponWork.Single(item => item.ActionPhase == 2);
            Assert.That(rejected.ModuleId, Is.EqualTo(EmptyGun(end).ModuleId));
            Assert.That(rejected.Result.PreparationFailureReason, Is.EqualTo(WeaponMountPreparationFailureReason.MountUnavailable));
            Assert.That(rejected.Result.ReloadFailureReason, Is.Null);
            Assert.That(end.OwnFireOutcomes.Single().Outcome, Is.EqualTo(TechnicalBattleFireOutcome.Fired));
            Assert.That(Loaded(end).RemainingRounds, Is.EqualTo(6));
            Assert.That(EmptyGun(end).RecordedShotCount, Is.Zero);
            Assert.That(first.OwnWeaponWork.Single(item => item.ActionPhase == 2).Result, Is.Null);
            Assert.That(confirmed.OwnWeaponWork.All(item => item.Result == null), Is.True);
        }

        [Test]
        public void ReloadResultsSurviveRecaptureWithoutRefillingOrPublishingCancelledOrders()
        {
            var scenario = TechnicalBattleScenario.CreateWeaponExecutionScenario();
            TechnicalBattleScenarioSnapshot PlayTurn(TechnicalBattleScenarioSnapshot draftPlan)
            {
                var firstPhase = Advance(scenario, Confirm(scenario, draftPlan));
                return NextTurn(scenario, Advance(scenario, firstPhase));
            }

            var state = scenario.Capture();
            state = Prepare(scenario, state, Loaded(state), 1);
            state = PlayTurn(Prepare(scenario, state, Loaded(state), 2));
            state = PlayTurn(Fire(scenario, state, Loaded(state), 1));
            state = PlayTurn(Reload(scenario, state, Loaded(state), 1));
            Assert.That(Loaded(state).RemainingReloadPhases, Is.EqualTo(1));

            var draft = Reload(scenario, state, Loaded(state), 2);
            var cancelled = draft.OwnWeaponWork.Single().OrderId;
            Assert.That(scenario.TryCancelWeaponWork(draft, cancelled), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            Assert.That(scenario.TryCancelWeaponWork(draft, cancelled), Is.EqualTo(TechnicalBattlePlanningFailure.StaleSnapshot));
            state = scenario.Capture();
            Assert.That(state.OwnWeaponWork, Is.Empty);
            state = Reload(scenario, state, Loaded(state), 1);
            state = Reload(scenario, state, Loaded(state), 2);
            var first = Advance(scenario, Confirm(scenario, state));
            Assert.That(Loaded(first).Stage, Is.EqualTo(WeaponMountStage.Idle));
            var end = Advance(scenario, first);
            var repeated = scenario.Capture();
            Assert.That(scenario.TryBeginNextTurn(end), Is.EqualTo(TechnicalBattlePlanningFailure.StaleSnapshot));
            Assert.That(NextTurn(scenario, repeated).OwnWeaponWork, Is.Empty);
            foreach (var snapshot in new[] { end, repeated })
            {
                Assert.That(snapshot.OwnWeaponWork.Count, Is.EqualTo(2));
                Assert.That(snapshot.OwnWeaponWork.All(item => item.OrderId != cancelled && item.Target == null &&
                    item.Kind == TechnicalBattleWeaponWorkKind.Reload), Is.True);
                CheckWork(snapshot, 1);
                CheckWork(snapshot, 2, OrderPhaseAssessmentFailureReason.WeaponReloadRejected);
                var result = snapshot.OwnWeaponWork.Single(item => item.ActionPhase == 2).Result;
                Assert.That(result.PreparationFailureReason, Is.Null);
                Assert.That(result.ReloadFailureReason, Is.EqualTo(WeaponMountReloadFailureReason.MountNotReloading));
                Assert.That(snapshot.OwnFireOutcomes, Is.Empty);
                Assert.That(Loaded(snapshot).RemainingRounds, Is.EqualTo(6));
                Assert.That(Loaded(snapshot).RecordedShotCount, Is.EqualTo(1));
            }
            Assert.That(draft.OwnWeaponWork.Single().Result, Is.Null);
        }

        [Test]
        public void BothLoadedGunsCanFireTogetherAtTheirOwnRecalledPoints()
        {
            var scenario = TechnicalBattleScenario.CreateIndependentWeaponScenario(
                intelMode: TechnicalBattleIntelMode.Unobserved);
            var state = scenario.Capture();
            var selection = new TechnicalBattleAimSelection();
            var guns = Own(state).WeaponRoster.Weapons.Where(item => item.HasMagazine).ToArray();
            Assert.That(guns.Length, Is.EqualTo(2));
            BattlePosition TargetFor(OwnedWeaponPresentationState gun) =>
                new BattlePosition(42.125m + gun.PreparationPhases, 4.375m);

            for (int turn = 1; turn <= 2; turn++)
            {
                foreach (var gun in guns.Where(item => item.PreparationPhases >= turn))
                {
                    selection.Reconcile(Own(state), gun, state.Intel, null);
                    Assert.That(selection.TrySetPoint(TargetFor(gun)), Is.True);
                    for (int phase = 1; phase <= 2; phase++)
                    {
                        Assert.That(scenario.TryQueuePreparation(state, selection.Draft, phase, Crew(state, gun)),
                            Is.EqualTo(TechnicalBattlePlanningFailure.None));
                        state = scenario.Capture();
                    }
                }
                state = Advance(scenario, Confirm(scenario, state));
                state = NextTurn(scenario, Advance(scenario, state));
            }

            selection.Clear();
            foreach (var gun in guns)
            {
                // Reconcile an old row against the fresh roster, including two identical mount keys.
                selection.Reconcile(Own(state), gun, state.Intel, null);
                Assert.That(selection.Draft, Is.Null);
                Assert.That(selection.TryRecallWorldAim(), Is.True);
                Assert.That(selection.Draft.Target.Point, Is.EqualTo(TargetFor(gun)));
                Assert.That(scenario.TryQueueFire(state, selection.Draft, 1, Crew(state, gun)),
                    Is.EqualTo(TechnicalBattlePlanningFailure.None));
                state = scenario.Capture();
            }
            var active = Confirm(scenario, state);
            var fired = Advance(scenario, active);
            Assert.That(fired.OwnFireOutcomes.Select(item => item.OrderId),
                Is.EquivalentTo(active.OwnFirePlan.Select(item => item.OrderId)));
            Assert.That(fired.OwnFireOutcomes.Count, Is.EqualTo(2));
            Assert.That(fired.OwnFireOutcomes.All(item => item.Outcome == TechnicalBattleFireOutcome.Fired), Is.True);
            var end = Advance(scenario, fired);
            foreach (var gun in Own(end).WeaponRoster.Weapons.Where(item => item.HasMagazine))
            {
                Assert.That(gun.RecordedShotCount, Is.EqualTo(1));
                Assert.That(gun.RemainingRounds, Is.EqualTo(6));
            }
            Assert.That(end.Intel.Contacts, Is.Empty);
        }

        [Test]
        public void TwoLoadedMountsUseIndependentWorkAndPassiveCooldownOnTheSameClock()
        {
            var scenario = TechnicalBattleScenario.CreateIndependentWeaponScenario();
            var state = scenario.Capture();
            OwnedWeaponPresentationState Gun(int preparationPhases) => Own(state).WeaponRoster.Weapons
                .Single(item => item.HasMagazine && item.PreparationPhases == preparationPhases);
            Assert.That(Gun(1).ModuleId, Is.Not.EqualTo(Gun(2).ModuleId));
            Assert.That(Gun(1).MountKey, Is.EqualTo(Gun(2).MountKey));
            Assert.That(Crew(state, Gun(1)), Is.Not.EqualTo(Crew(state, Gun(2))));
            for (int phase = 1; phase <= 2; phase++)
            {
                state = Prepare(scenario, state, Gun(1), phase);
                state = Prepare(scenario, state, Gun(2), phase);
            }
            state = Advance(scenario, Confirm(scenario, state));
            Assert.That(Gun(1).Stage, Is.EqualTo(WeaponMountStage.Aiming));
            Assert.That(Gun(2).Stage, Is.EqualTo(WeaponMountStage.Preparing));
            Assert.That(Gun(2).PreparationProgress, Is.EqualTo(1));
            state = Advance(scenario, state);
            Assert.That(state.OwnWeaponWork.Count, Is.EqualTo(4));
            Assert.That(state.OwnWeaponWork.All(item => item.Result != null &&
                item.Result.OrderId == item.OrderId && item.Result.WasCommitted), Is.True);
            Assert.That(Gun(1).Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));
            Assert.That(Gun(2).Stage, Is.EqualTo(WeaponMountStage.Aiming));

            state = NextTurn(scenario, state);
            state = Fire(scenario, state, Gun(1), 1);
            state = Prepare(scenario, state, Gun(2), 1);
            state = Prepare(scenario, state, Gun(2), 2);
            state = Confirm(scenario, state);
            Assert.That(Gun(1).RemainingRounds, Is.EqualTo(8));
            state = Advance(scenario, state);
            Assert.That(state.OwnFireOutcomes.Single().ModuleId, Is.EqualTo(Gun(1).ModuleId));
            Assert.That(Gun(1).RemainingRounds, Is.EqualTo(6));
            Assert.That(Gun(2).AimingProgress, Is.EqualTo(1));
            Assert.That(Gun(2).RemainingRounds, Is.EqualTo(8));
            state = NextTurn(scenario, Advance(scenario, state));
            Assert.That(Gun(1).RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(Gun(2).Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));

            state = Reload(scenario, state, Gun(1), 1);
            state = Fire(scenario, state, Gun(2), 1);
            state = Advance(scenario, Confirm(scenario, state));
            CheckWork(state, 1);
            Assert.That(state.OwnFireOutcomes.Single().ModuleId, Is.EqualTo(Gun(2).ModuleId));
            Assert.That(Gun(1).RemainingReloadPhases, Is.EqualTo(1));
            Assert.That(Gun(2).RemainingRounds, Is.EqualTo(6));
            Assert.That(Gun(2).RemainingCooldownPhases, Is.EqualTo(2));
            state = NextTurn(scenario, Advance(scenario, state));
            Assert.That(Gun(1).RemainingReloadPhases, Is.EqualTo(1));
            Assert.That(Gun(2).RemainingCooldownPhases, Is.EqualTo(1));

            // Cooling finishes passively in phase 1. Reload still needs its own phase 2 order.
            state = Reload(scenario, state, Gun(1), 1);
            state = Reload(scenario, state, Gun(2), 2);
            state = Advance(scenario, Confirm(scenario, state));
            Assert.That(Gun(1).Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(Gun(2).RemainingCooldownPhases, Is.Zero);
            Assert.That(Gun(2).RemainingReloadPhases, Is.EqualTo(1));
            Assert.That(Gun(2).Stage, Is.EqualTo(WeaponMountStage.Recovering));
            state = Advance(scenario, state);
            Assert.That(state.Owned.Phase.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(state.OwnFireOutcomes, Is.Empty);
            foreach (var gun in new[] { Gun(1), Gun(2) })
            {
                Assert.That(gun.Stage, Is.EqualTo(WeaponMountStage.Idle));
                Assert.That(gun.RecordedShotCount, Is.EqualTo(1));
                Assert.That(gun.RemainingRounds, Is.EqualTo(6));
            }
        }
    }
}
