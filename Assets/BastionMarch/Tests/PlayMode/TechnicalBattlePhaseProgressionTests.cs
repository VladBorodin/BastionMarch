using System;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Turns;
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
    }
}
