using System;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class TechnicalBattleFirePlanningTests
    {
        private static TechnicalBattleAimDraft Point(TechnicalBattleScenarioSnapshot snapshot,
            OwnedWeaponPresentationState weapon, BattlePosition point)
        {
            var selection = new TechnicalBattleAimSelection();
            selection.Reconcile(snapshot.Owned.Bastions.Single(), weapon, snapshot.Intel, null);
            Assert.That(selection.TrySetPoint(point), Is.True);
            return selection.Draft;
        }

        private static OwnedWeaponPresentationState Loaded(TechnicalBattleScenarioSnapshot snapshot) =>
            snapshot.Owned.Bastions.Single().WeaponRoster.Weapons.Single(item => item.HasAmmunitionForDefaultAction);

        [Test]
        public void ExplicitQueueConfirmFreezesOwnIntentionWithoutPerformingAShot()
        {
            var scenario = TechnicalBattleScenario.CreateWeaponSelectionScenario(demoBrigadeRoute: true);
            var initial = scenario.Capture();
            var own = initial.Owned.Bastions.Single();
            var weapon = Loaded(initial);
            var point = new BattlePosition(43m, 4m);
            var draft = Point(initial, weapon, point);
            var spatial = TechnicalBattleWeaponSpatialAssessment.Assess(initial, own.ParticipantId, weapon, draft);
            Assert.That(initial.OwnFirePlan, Is.Empty);
            Assert.That(initial.IsFirePlanConfirmed, Is.False);
            Assert.That(weapon.Stage, Is.EqualTo(WeaponMountStage.Idle));
            var localOrders = own.BrigadeTasks.Tasks.SelectMany(item => item.ScheduledActions).Select(item => item.OrderId).ToArray();
            Assert.That(localOrders, Is.Not.Empty);

            Assert.That(scenario.TryQueueFire(initial, draft, 2), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            // A successful edit invalidates even a retained immutable view.
            Assert.That(scenario.TryQueueFire(initial, draft, 2), Is.EqualTo(TechnicalBattlePlanningFailure.StaleSnapshot));
            Assert.That(scenario.TryConfirmPlanning(initial), Is.EqualTo(TechnicalBattlePlanningFailure.StaleSnapshot));
            var queued = scenario.Capture();
            var entry = queued.OwnFirePlan.Single();
            Assert.That(entry.OrderId, Is.Not.EqualTo(Guid.Empty));
            Assert.That(entry.SourceParticipantId, Is.EqualTo(own.ParticipantId));
            Assert.That(entry.ModuleId, Is.EqualTo(weapon.ModuleId));
            Assert.That(entry.MountKey, Is.EqualTo(weapon.MountKey));
            Assert.That(entry.TurnNumber, Is.EqualTo(1));
            Assert.That(entry.ActionPhase, Is.EqualTo(2));
            Assert.That(entry.Target.HasSameIntent(draft.Target), Is.True);
            Assert.That(entry.LocalLaunchPoint, Is.EqualTo(spatial.LegacyLocalLaunchPoint.Value));
            Assert.That(entry.BrigadeId, Is.Null);
            Assert.That(queued.Owned.Phase.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(Loaded(queued).RemainingRounds, Is.EqualTo(weapon.RemainingRounds));
            Assert.That(Loaded(queued).Stage, Is.EqualTo(weapon.Stage));
            Assert.That(initial.OwnFirePlan, Is.Empty);

            Assert.That(scenario.TryConfirmPlanning(queued), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            Assert.That(scenario.TryConfirmPlanning(queued), Is.EqualTo(TechnicalBattlePlanningFailure.StaleSnapshot));
            var confirmed = scenario.Capture();
            Assert.That(confirmed.IsFirePlanConfirmed, Is.True);
            Assert.That(confirmed.Owned.Phase.Stage, Is.EqualTo(TurnStage.ActionResolution));
            Assert.That(confirmed.Owned.Phase.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(confirmed.OwnFirePlan.Single().OrderId, Is.EqualTo(entry.OrderId));
            Assert.That(Loaded(confirmed).RemainingRounds, Is.EqualTo(weapon.RemainingRounds));
            Assert.That(Loaded(confirmed).RecordedShotCount, Is.Zero);
            Assert.That(Loaded(confirmed).Stage, Is.EqualTo(weapon.Stage));
            var confirmedLocal = confirmed.Owned.Bastions.Single().BrigadeTasks.Tasks
                .SelectMany(item => item.ScheduledActions).ToArray();
            Assert.That(confirmedLocal.Select(item => item.OrderId), Is.EquivalentTo(localOrders));
            Assert.That(confirmedLocal.All(item => item.IsConfirmed), Is.True);
            Assert.That(scenario.TryCancelFire(confirmed, entry.OrderId), Is.EqualTo(TechnicalBattlePlanningFailure.NotPlanning));
            Assert.That(scenario.TryQueueFire(confirmed, draft, 1), Is.EqualTo(TechnicalBattlePlanningFailure.NotPlanning));
            Assert.That(queued.IsFirePlanConfirmed, Is.False);
        }

        [Test]
        public void DuplicateMountInOnePhaseIsRejectedButOtherPhaseAndExplicitCancelWork()
        {
            var scenario = TechnicalBattleScenario.CreateWeaponSelectionScenario();
            var first = scenario.Capture();
            var weapon = Loaded(first);
            // Out of range and not prepared is still an intention for a
            // future phase, not execution permission or an automatic shot.
            var draft = Point(first, weapon, new BattlePosition(500m, 10m));
            Assert.That(scenario.TryQueueFire(first, draft, 1), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var queued = scenario.Capture();
            var firstOrder = queued.OwnFirePlan.Single().OrderId;
            Assert.That(scenario.TryQueueFire(queued, draft, 1), Is.EqualTo(TechnicalBattlePlanningFailure.DuplicateMount));
            Assert.That(scenario.TryQueueFire(queued, draft, 3), Is.EqualTo(TechnicalBattlePlanningFailure.InvalidPhase));
            Assert.That(scenario.TryQueueFire(queued, draft, 0), Is.EqualTo(TechnicalBattlePlanningFailure.InvalidPhase));
            Assert.That(scenario.TryCancelFire(queued, Guid.NewGuid()), Is.EqualTo(TechnicalBattlePlanningFailure.OrderNotFound));
            Assert.That(scenario.TryQueueFire(queued, draft, 2, Guid.NewGuid()),
                Is.EqualTo(TechnicalBattlePlanningFailure.CrewAssignmentMismatch));
            Assert.That(scenario.TryQueueFire(queued, draft, 2), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var two = scenario.Capture();
            Assert.That(two.OwnFirePlan.Select(item => item.ActionPhase), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(two.OwnFirePlan[0].OrderId, Is.EqualTo(firstOrder));
            Assert.That(two.OwnFirePlan[1].OrderId, Is.Not.EqualTo(firstOrder));
            Assert.That(scenario.TryCancelFire(two, firstOrder), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var remaining = scenario.Capture();
            Assert.That(remaining.OwnFirePlan.Single().ActionPhase, Is.EqualTo(2));
            Assert.That(queued.OwnFirePlan.Count, Is.EqualTo(1));
            Assert.That(two.OwnFirePlan.Count, Is.EqualTo(2));
            Assert.That(scenario.TryCancelFire(two, two.OwnFirePlan[1].OrderId),
                Is.EqualTo(TechnicalBattlePlanningFailure.StaleSnapshot));
            Assert.That(scenario.TryConfirmPlanning(remaining), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            Assert.That(scenario.Capture().OwnFirePlan.Single().ActionPhase, Is.EqualTo(2));
        }

        [Test]
        public void ForeignAndSupersededSnapshotsCannotCommandEvenWhenTheirClockMatches()
        {
            var first = TechnicalBattleScenario.CreateWeaponSelectionScenario();
            var other = TechnicalBattleScenario.CreateWeaponSelectionScenario();
            var old = first.Capture();
            var foreign = other.Capture();
            var current = first.Capture();
            var draft = Point(current, Loaded(current), new BattlePosition(42m, 3m));
            var foreignDraft = Point(foreign, Loaded(foreign), new BattlePosition(42m, 3m));
            Assert.That(first.TryQueueFire(old, draft, 1), Is.EqualTo(TechnicalBattlePlanningFailure.StaleSnapshot));
            Assert.That(first.TryQueueFire(foreign, foreignDraft, 1), Is.EqualTo(TechnicalBattlePlanningFailure.StaleSnapshot));
            Assert.That(first.TryConfirmPlanning(foreign), Is.EqualTo(TechnicalBattlePlanningFailure.StaleSnapshot));
            Assert.That(first.TryQueueFire(current, foreignDraft, 1), Is.EqualTo(TechnicalBattlePlanningFailure.SourceUnavailable));
            Assert.That(first.TryQueueFire(current, null, 1), Is.EqualTo(TechnicalBattlePlanningFailure.AimUnavailable));
            Assert.That(current.OwnFirePlan, Is.Empty);
            Assert.That(other.Capture().OwnFirePlan, Is.Empty);
            // Empty confirmation goes through the same authoritative API.
            Assert.That(first.TryConfirmPlanning(current), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var confirmed = first.Capture();
            Assert.That(confirmed.IsFirePlanConfirmed, Is.True);
            Assert.That(confirmed.OwnFirePlan, Is.Empty);
        }

        [Test]
        public void ContactIntentMustBeDisclosedByTheScenarioNotByTheCaller()
        {
            var scenario = TechnicalBattleScenario.CreateWeaponSelectionScenario();
            var initial = scenario.Capture();
            var own = initial.Owned.Bastions.Single();
            var weapon = Loaded(initial);
            var contact = initial.Intel.Contacts.Single();
            var outline = TechnicalBattleSceneGeometry.GetIntelOutlines(initial.Intel).Single();
            var selection = new TechnicalBattleAimSelection();
            selection.Reconcile(own, weapon, initial.Intel, outline);
            Assert.That(selection.TrySetMode(BattleAimKind.ParticipantLocalPoint), Is.True);
            Assert.That(selection.TrySetPoint(new BattlePosition(contact.ObservedPosition.X, contact.ObservedPosition.Y + 1m)), Is.True);
            var valid = selection.Draft;
            Assert.That(scenario.TryQueueFire(initial, valid, 1), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var queued = scenario.Capture();
            Assert.That(queued.OwnFirePlan.Single().Target.HasSameIntent(valid.Target), Is.True);
            Assert.That(queued.OwnFirePlan.Single().Target.ParticipantId, Is.EqualTo(contact.ParticipantId));

            // A draft constructed from caller-supplied "intel" must not
            // bypass the scenario's own disclosure snapshot.
            var bogus = new BattleIntelContact(Guid.NewGuid(), new BattlePosition(70m, 0m), 1, 1,
                new BattleGeometry(12m, 6m, BattleFacing.Left));
            var forgedIntel = BattleIntelPresentationState.Capture(own.SideId,
                new BattleIntelSnapshot(own.SideId, 1, 1, new[] { bogus }));
            selection.Reconcile(queued.Owned.Bastions.Single(), weapon, forgedIntel,
                TechnicalBattleSceneGeometry.GetIntelOutlines(forgedIntel).Single());
            Assert.That(selection.TrySetMode(BattleAimKind.ParticipantLocalPoint), Is.True);
            Assert.That(selection.TrySetPoint(new BattlePosition(70m, 3m)), Is.True);
            Assert.That(scenario.TryQueueFire(queued, selection.Draft, 2),
                Is.EqualTo(TechnicalBattlePlanningFailure.AimUnavailable));
            Assert.That(scenario.TryConfirmPlanning(queued), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var confirmed = scenario.Capture();
            Assert.That(confirmed.OwnFirePlan.Single().Target.HasSameIntent(valid.Target), Is.True);
            Assert.That(confirmed.Intel.Contacts.Select(item => item.ParticipantId), Is.EqualTo(new[] { contact.ParticipantId }));
        }

        [Test]
        public void EmptyMagazineAndAnotherMountRemainDistinctPlannedActions()
        {
            var scenario = TechnicalBattleScenario.CreateWeaponSelectionScenario(
                intelMode: TechnicalBattleIntelMode.Unobserved);
            var first = scenario.Capture();
            var own = first.Owned.Bastions.Single();
            var empty = own.WeaponRoster.Weapons.Single(item => item.HasMagazine && !item.HasAmmunitionForDefaultAction);
            var loaded = Loaded(first);
            var aim = Point(first, empty, new BattlePosition(40m, 3m));
            Assert.That(scenario.TryQueueFire(first, aim, 1), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var second = scenario.Capture();
            var selection = new TechnicalBattleAimSelection();
            selection.Reconcile(second.Owned.Bastions.Single(), loaded, second.Intel, null);
            Assert.That(selection.TrySetMode(BattleAimKind.WorldArea), Is.True);
            var area = new BattleBounds(new BattlePosition(35m, 1m), new BattlePosition(45m, 5m));
            Assert.That(selection.TrySetArea(area), Is.True);
            Assert.That(scenario.TryQueueFire(second, selection.Draft, 1), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var both = scenario.Capture();
            Assert.That(both.Intel.Contacts, Is.Empty);
            Assert.That(both.OwnFirePlan.Count, Is.EqualTo(2));
            Assert.That(both.OwnFirePlan.Single(item => item.ModuleId == loaded.ModuleId)
                .Target.Kind, Is.EqualTo(BattleAimKind.WorldArea));
            Assert.That(both.OwnFirePlan.Single(item => item.ModuleId == empty.ModuleId)
                .Target.HasSameIntent(aim.Target), Is.True);
            Assert.That(scenario.TryConfirmPlanning(both), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var final = scenario.Capture();
            Assert.That(final.OwnFirePlan.Count, Is.EqualTo(2));
            Assert.That(final.Intel.Contacts, Is.Empty);
            Assert.That(final.Owned.Bastions.Single().WeaponRoster.Weapons
                .All(item => item.RecordedShotCount == 0), Is.True);
        }
    }
}
