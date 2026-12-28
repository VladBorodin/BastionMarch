using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Presentation.PlayModeTests
{
    [TestFixture]
    public sealed class OwnedBattlePresentationStateTests
    {
        private static readonly Guid FirstId = new Guid("00000000-0000-0000-0000-000000000001");
        private static readonly Guid SecondId = new Guid("00000000-0000-0000-0000-000000000002");

        [Test]
        public void CaptureFiltersForeignAndUndesignatedParticipantsBeforeProjecting()
        {
            Guid owner = Guid.NewGuid();
            Guid otherSide = Guid.NewGuid();
            var own = new Bastion(FirstId, "Own bastion", 2, 2);
            var unconfigured = new Bastion(SecondId, "Own without battle geometry", 2, 1);
            var foreignBastion = new Bastion(Guid.NewGuid(), "Foreign bastion", 3, 2);
            var ownModule = InstallTestModule(own);
            var foreignModule = InstallTestModule(foreignBastion);
            var ownParticipant = BattleParticipant.FromBastion(own, owner, new BattlePosition(20m, 4m),
                new BattleGeometry(30m, 12m, BattleFacing.Left));
            var unknownGeometry = BattleParticipant.FromBastion(unconfigured, owner, new BattlePosition(60m, 0m));
            var foreign = BattleParticipant.FromBastion(foreignBastion, otherSide, new BattlePosition(100m, 0m),
                new BattleGeometry(24m, 10m, BattleFacing.Right));
            var small = External(Guid.NewGuid(), owner, 200m);
            var undesignated = External(Guid.NewGuid(), owner, 250m);
            var foreignSmall = External(Guid.NewGuid(), otherSide, 350m);
            var noEnvelope = new BattleParticipant(Guid.NewGuid(), owner, "Unspecified", new BattlePosition(400m, 0m));

            var battle = Create(2, foreign, unknownGeometry, noEnvelope, ownParticipant, small, undesignated, foreignSmall);
            var time = battle.CurrentTime;
            var space = battle.Space;
            int durability = ownModule.CurrentDurability;
            var designation = new List<Guid> { foreign.Id, foreignSmall.Id, Guid.NewGuid(), small.Id, own.Id, noEnvelope.Id, small.Id };
            var snapshot = OwnedBattlePresentationState.Capture(battle, owner, designation);

            Assert.That(snapshot.ViewingSideId, Is.EqualTo(owner));
            Assert.That(snapshot.Bastions.Select(item => item.ParticipantId), Is.EqualTo(new[] { FirstId, SecondId }));
            Assert.That(snapshot.TryGetBastion(FirstId, out var captured), Is.True);
            Assert.That(captured.SideId, Is.EqualTo(owner));
            Assert.That(captured.Position, Is.EqualTo(ownParticipant.Position));
            Assert.That(captured.HasGeometry, Is.True);
            Assert.That(captured.Width, Is.EqualTo(30m));
            Assert.That(captured.Height, Is.EqualTo(12m));
            Assert.That(captured.Facing, Is.EqualTo(BattleFacing.Left));
            Assert.That(captured.Bastion.BastionId, Is.EqualTo(own.Id));
            Assert.That(captured.Bastion.ModuleCount, Is.EqualTo(1));
            Assert.That(captured.Bastion.Modules.Single().ModuleId, Is.EqualTo(ownModule.Id));
            Assert.That(captured.Bastion.Modules.Single().CurrentDurability, Is.EqualTo(durability));

            Assert.That(snapshot.TryGetBastion(SecondId, out var missing), Is.True);
            Assert.That(missing.HasGeometry, Is.False);
            Assert.That(missing.Width, Is.Null);
            Assert.That(missing.Height, Is.Null);
            Assert.That(missing.Facing, Is.Null);
            Assert.That(missing.Bastion.Width, Is.EqualTo(2));
            Assert.That(snapshot.TryGetBastion(foreign.Id, out var hidden), Is.False);
            Assert.That(hidden, Is.Null);

            Assert.That(snapshot.ExternalRoster.ViewingSideId, Is.EqualTo(owner));
            Assert.That(snapshot.ExternalRoster.Participants.Select(item => item.ParticipantId),
                Is.EqualTo(new[] { small.Id }));
            designation.Clear();
            Assert.That(snapshot.ExternalRoster.Participants.Count, Is.EqualTo(1));
            Assert.Throws<NotSupportedException>(() => ((IList<OwnedBattleBastionState>)snapshot.Bastions).Clear());

            // Capturing does not advance the clock or change live entities.
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            Assert.That(battle.Space, Is.SameAs(space));
            Assert.That(ownModule.CurrentDurability, Is.EqualTo(durability));

            // Own objects may change after capture; the old snapshot stays
            // untouched. Changing a foreign module cannot leak its data.
            ownModule.ApplyDamage(1);
            foreignModule.ApplyDamage(1);
            var refreshed = OwnedBattlePresentationState.Capture(battle, owner, new[] { small.Id, foreignSmall.Id, foreign.Id });
            Assert.That(refreshed.TryGetBastion(FirstId, out var updated), Is.True);
            Assert.That(updated.Bastion.Modules.Single().CurrentDurability, Is.EqualTo(ownModule.CurrentDurability));
            Assert.That(ownModule.CurrentDurability, Is.LessThan(durability));
            Assert.That(captured.Bastion.Modules.Single().CurrentDurability, Is.EqualTo(durability));
            Assert.That(refreshed.TryGetBastion(foreign.Id, out _), Is.False);
            Assert.That(refreshed.ExternalRoster.Participants.Count, Is.EqualTo(1));
            Assert.That(refreshed.ExternalRoster.Participants[0].ParticipantId, Is.EqualTo(small.Id));
        }

        [Test]
        public void CaptureUsesCurrentSpaceAndSharedClockAcrossPhaseAndTurnTransitions()
        {
            Guid owner = Guid.NewGuid();
            var bastion = new Bastion(FirstId, "Own", 2, 1);
            var own = BattleParticipant.FromBastion(bastion, owner, new BattlePosition(0m, 0m),
                new BattleGeometry(20m, 10m, BattleFacing.Right));
            var external = External(Guid.NewGuid(), owner, 500m);
            var battle = Create(2, own, external);
            var ids = new[] { external.Id };

            var planning = OwnedBattlePresentationState.Capture(battle, owner, ids);
            AssertPhase(planning, 1, TurnStage.Planning, null);
            Assert.That(battle.TryConfirmPlanning(battle.CurrentTime, out var failed), Is.True);
            Assert.That(failed, Is.Null);

            var firstPhase = OwnedBattlePresentationState.Capture(battle, owner, ids);
            AssertPhase(firstPhase, 1, TurnStage.ActionResolution, 1);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, new[]
            {
                new BattleMoveRequest(external.Id, 15m)
            }).IsSuccess, Is.True);

            var secondPhaseTime = battle.CurrentTime;
            var secondPhase = OwnedBattlePresentationState.Capture(battle, owner, ids);
            AssertPhase(secondPhase, 1, TurnStage.ActionResolution, 2);
            Assert.That(secondPhase.ExternalRoster.Participants.Single().Position.X, Is.EqualTo(485m));
            Assert.That(firstPhase.ExternalRoster.Participants.Single().Position.X, Is.EqualTo(500m));
            Assert.That(secondPhase.Bastions.Single().Position, Is.EqualTo(own.Position));
            Assert.That(battle.CurrentTime, Is.SameAs(secondPhaseTime));

            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            var end = OwnedBattlePresentationState.Capture(battle, owner, ids);
            AssertPhase(end, 1, TurnStage.TurnEnd, null);
            battle.BeginNextTurn(battle.CurrentTime);
            var next = OwnedBattlePresentationState.Capture(battle, owner, ids);
            AssertPhase(next, 2, TurnStage.Planning, null);

            // Display values are snapshots, not the mutable clock or the
            // coordinator's authority token used when confirming a plan.
            AssertPhase(planning, 1, TurnStage.Planning, null);
            AssertPhase(firstPhase, 1, TurnStage.ActionResolution, 1);
            AssertPhase(secondPhase, 1, TurnStage.ActionResolution, 2);
            Assert.That(next.ExternalRoster.Participants.Single().Position.X, Is.EqualTo(485m));
        }

        [Test]
        public void CaptureAllowsEmptyOwnRosterButRejectsMissingContext()
        {
            Guid actualSide = Guid.NewGuid();
            Guid observer = Guid.NewGuid();
            var external = External(Guid.NewGuid(), actualSide, 25m);
            var battle = Create(2, external);
            var snapshot = OwnedBattlePresentationState.Capture(battle, observer, new[] { external.Id });
            Assert.That(snapshot.ViewingSideId, Is.EqualTo(observer));
            Assert.That(snapshot.Bastions, Is.Empty);
            Assert.That(snapshot.ExternalRoster.Participants, Is.Empty);
            AssertPhase(snapshot, 1, TurnStage.Planning, null);

            Assert.Throws<ArgumentNullException>(() =>
                OwnedBattlePresentationState.Capture(null, observer, Array.Empty<Guid>()));
            Assert.Throws<ArgumentException>(() =>
                OwnedBattlePresentationState.Capture(battle, Guid.Empty, Array.Empty<Guid>()));
            Assert.Throws<ArgumentNullException>(() =>
                OwnedBattlePresentationState.Capture(battle, observer, null));
        }

        [Test]
        public void WeaponRosterKeepsExactOwnMountIdentityAndLoadedAmmunitionAcrossCaptures()
        {
            var owner = Guid.NewGuid();
            var own = new Bastion("Own", 2, 1);
            var foreign = new Bastion("Foreign", 2, 1);
            var magazine = new WeaponMagazineDefinition("test.round", "test.feed", 4, 2);
            var mountDefinition = new WeaponMountFeatureDefinition("main", "test.weapon",
                WeaponDeliveryMode.DirectProjectile, 0, 1, 1, 1, 0, 0, magazine: magazine);
            var definition = new ModuleDefinition("test.weapon", "test.weapon.name", ModuleCategory.Combat,
                ModuleType.WeaponPlatform, new GridSize(1, 1), 0, 0, 100, 60, 25, 0, 0, 0,
                new CrewRequirement(0, 0, 0), new IModuleFeatureDefinition[] { mountDefinition });
            ModuleInstance Install(Bastion structure, int x)
            {
                var placement = structure.TryInstallModule(definition, new GridPosition(x, 0));
                Assert.That(placement.IsSuccess, Is.True);
                return placement.Module;
            }
            var firstModule = Install(own, 0);
            var secondModule = Install(own, 1);
            var enemyModule = Install(foreign, 0);
            Assert.That(firstModule.TryGetWeaponMount("main", out var live), Is.True);
            var shell = new AmmunitionDefinition("test.a", "test.round", 1m, 1, 0);
            var package = new AmmoPackageDefinition("test.box", shell, 4, 4, 4, 0, "test.feed");
            Assert.That(live.Magazine.TryInstallFullPackage(package), Is.True);
            var battle = Create(2,
                BattleParticipant.FromBastion(own, owner, new BattlePosition(0m, 0m)),
                BattleParticipant.FromBastion(foreign, Guid.NewGuid(), new BattlePosition(100m, 0m)));
            var clock = battle.CurrentTime;
            OwnedWeaponRosterPresentationState Capture() =>
                OwnedBattlePresentationState.Capture(battle, owner, new[] { foreign.Id }).Bastions.Single().WeaponRoster;

            var before = Capture();
            Assert.That(before.Weapons.Select(item => item.ModuleId), Is.EqualTo(new[] { firstModule.Id, secondModule.Id }));
            Assert.That(before.TryGetWeapon(enemyModule.Id, "main", out _), Is.False);
            Assert.That(before.TryGetWeapon(firstModule.Id, "MAIN", out _), Is.False);
            Assert.Throws<NotSupportedException>(() => ((IList<OwnedWeaponPresentationState>)before.Weapons).Clear());
            var selection = new TechnicalBattleWeaponSelection();
            selection.Reconcile(before);
            Assert.That(selection.TrySelect(firstModule.Id, "main"), Is.True);
            Assert.That(selection.SelectedAmmunitionId, Is.EqualTo("test.a"));
            Assert.That(selection.TrySelect(enemyModule.Id, "main"), Is.False);
            Assert.That(selection.Selected.ModuleId, Is.EqualTo(firstModule.Id));
            Assert.That(selection.TrySelect(secondModule.Id, "main"), Is.True);
            Assert.That(selection.Selected.HasMagazine, Is.True);
            Assert.That(selection.SelectedAmmunitionId, Is.Null);
            Assert.That(selection.TrySelect(firstModule.Id, "main"), Is.True);

            // Explicit domain fixture mutation, not a side effect of capture or selection.
            Assert.That(live.Magazine.TryConsumeRounds(3), Is.True);
            Assert.That(live.TryBeginPreparation(), Is.True);
            var depleted = Capture();
            selection.Reconcile(depleted);
            Assert.That(selection.Selected.ModuleId, Is.EqualTo(firstModule.Id));
            Assert.That(selection.Selected.LoadedAmmunitionId, Is.EqualTo("test.a"));
            Assert.That(selection.Selected.RemainingRounds, Is.EqualTo(1));
            Assert.That(selection.Selected.Stage, Is.EqualTo(WeaponMountStage.Preparing));
            Assert.That(selection.SelectedAmmunitionId, Is.Null);
            Assert.That(before.Weapons[0].AmmunitionFailure, Is.EqualTo(WeaponResourceReadinessFailureReason.None));
            Assert.That(before.Weapons[1].AmmunitionFailure, Is.EqualTo(WeaponResourceReadinessFailureReason.MagazineNotLoaded));
            Assert.That(selection.Selected.AmmunitionFailure, Is.EqualTo(WeaponResourceReadinessFailureReason.InsufficientRounds));
            Assert.That(before.Weapons[0].RemainingRounds, Is.EqualTo(4));
            Assert.That(before.Weapons[0].Stage, Is.EqualTo(WeaponMountStage.Idle));

            // Compatibility of the feed alone is not delivery-mode compatibility.
            Assert.That(live.Magazine.TryConsumeRounds(1), Is.True);
            var incompatible = new AmmunitionDefinition("test.b", "test.round", 1m, 1, 0,
                new WeaponDeliveryProfile(WeaponDeliveryMode.BallisticProjectile, 100m, 10m));
            Assert.That(live.Magazine.TryInstallFullPackage(
                new AmmoPackageDefinition("test.box-b", incompatible, 4, 4, 4, 0, "test.feed")), Is.True);
            selection.Reconcile(Capture());
            Assert.That(selection.Selected.LoadedAmmunitionId, Is.EqualTo("test.b"));
            Assert.That(selection.Selected.HasAmmunitionForDefaultAction, Is.False);
            Assert.That(selection.Selected.AmmunitionFailure, Is.EqualTo(WeaponResourceReadinessFailureReason.AmmunitionDeliveryModeMismatch));
            Assert.That(selection.SelectedAmmunitionId, Is.Null);
            Assert.That(live.Magazine.RemainingRounds, Is.EqualTo(4));
            Assert.That(live.RecordedShotCount, Is.Zero);
            Assert.That(battle.CurrentTime, Is.SameAs(clock));

            Assert.That(own.TryRemoveModule(firstModule.Id, out _), Is.True);
            selection.Reconcile(Capture());
            Assert.That(selection.Selected, Is.Null);
            Assert.That(selection.TrySelect(firstModule.Id, "main"), Is.False);
            Assert.That(selection.TrySelect(secondModule.Id, "main"), Is.True);
            selection.Reconcile(null);
            Assert.That(selection.Selected, Is.Null);
            Assert.That(selection.TrySelect(secondModule.Id, "main"), Is.False);
        }

        private static void AssertPhase(OwnedBattlePresentationState state, int turn,
            TurnStage stage, int? currentPhase)
        {
            Assert.That(state.Phase.TurnNumber, Is.EqualTo(turn));
            Assert.That(state.Phase.Stage, Is.EqualTo(stage));
            Assert.That(state.Phase.ActionPhaseCount, Is.EqualTo(2));
            Assert.That(state.Phase.CurrentActionPhase, Is.EqualTo(currentPhase));
        }

        private static ModuleInstance InstallTestModule(Bastion bastion)
        {
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var result = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(result.IsSuccess, Is.True);
            return result.Module;
        }

        private static BattleParticipant External(Guid id, Guid side, decimal x) =>
            new BattleParticipant(id, side, "External", new BattlePosition(x, 0m),
                new BattleGeometry(5m, 2m, BattleFacing.Left))
                .WithMovementLimits(new BattleMovementLimits(50m, 20m, 0m));

        private static BattleTurnCoordinator Create(int phaseCount, params BattleParticipant[] participants) =>
            new BattleTurnCoordinator(new BattleSpace(participants), InitialBrigadeWorkProfiles.CreateCatalog(), phaseCount);
    }
}
