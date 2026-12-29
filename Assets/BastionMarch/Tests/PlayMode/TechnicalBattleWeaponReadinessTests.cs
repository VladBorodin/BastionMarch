using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using NUnit.Framework;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class TechnicalBattleWeaponReadinessTests
    {
        private sealed class Fixture
        {
            public readonly Guid Side = Guid.NewGuid();
            public readonly Bastion Bastion = new Bastion("Readiness", 2, 1);
            public readonly ModuleInstance Module;
            public readonly WeaponMountState Mount;
            public readonly BattleTurnCoordinator Battle;

            public Fixture(WeaponEnergySupplyMode mode = WeaponEnergySupplyMode.None, int gunners = 0)
            {
                bool projectile = mode == WeaponEnergySupplyMode.None;
                var definition = new WeaponMountFeatureDefinition("main", "test.readiness",
                    projectile ? WeaponDeliveryMode.DirectProjectile : WeaponDeliveryMode.InstantBeam,
                    gunners, projectile ? 1 : 0, projectile ? 1 : 0, projectile ? 2 : 0, projectile ? 1 : 0,
                    projectile ? 0 : 2,
                    magazine: projectile ? new WeaponMagazineDefinition("test.round", "test.feed", 4, 2) : null,
                    energySupplyMode: mode,
                    energyAccumulatorKey: mode == WeaponEnergySupplyMode.LocalAccumulator ||
                        mode == WeaponEnergySupplyMode.SharedAccumulator ? "pulse" : null);
                var features = new List<IModuleFeatureDefinition> { definition };
                if (mode == WeaponEnergySupplyMode.LocalAccumulator)
                    features.Add(new EnergyAccumulatorFeatureDefinition("pulse", 10, 10, 4));
                var module = new ModuleDefinition("test.readiness", "test.readiness.name", ModuleCategory.Combat,
                    ModuleType.WeaponPlatform, new GridSize(1, 1), 0, 0, 100, 60, 25, 0, 0, 0,
                    new CrewRequirement(1, 3, 6), features);
                var placement = Bastion.TryInstallModule(module, new GridPosition(0, 0));
                Assert.That(placement.IsSuccess, Is.True);
                Module = placement.Module;
                Assert.That(Module.TryGetWeaponMount("main", out var mount), Is.True);
                Mount = mount;
                if (projectile)
                {
                    var shell = new AmmunitionDefinition("test.shell", "test.round", 1m, 1, 0);
                    Assert.That(Mount.Magazine.TryInstallFullPackage(
                        new AmmoPackageDefinition("test.package", shell, 4, 4, 4, 0, "test.feed")), Is.True);
                }
                var own = BattleParticipant.FromBastion(Bastion, Side, default);
                Battle = new BattleTurnCoordinator(new BattleSpace(new[] { own }),
                    InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            }

            public OwnedBattlePresentationState Capture() =>
                OwnedBattlePresentationState.Capture(Battle, Side, Array.Empty<Guid>());
        }

        private static BattleIntelPresentationState Intel(Guid side, int turn = 1,
            params BattleIntelContact[] contacts) =>
            BattleIntelPresentationState.Capture(side, new BattleIntelSnapshot(side, turn, 1, contacts));

        private static TechnicalBattleAimSelection Selection(OwnedBattlePresentationState owned,
            BattleIntelPresentationState intel, TechnicalBattleIntelOutline? focus = null)
        {
            var selection = new TechnicalBattleAimSelection();
            var own = owned.Bastions.Single();
            selection.Reconcile(own, own.WeaponRoster.Weapons.First(), intel, focus);
            return selection;
        }

        private static TechnicalBattleWeaponReadinessState Assess(OwnedBattlePresentationState owned,
            BattleIntelPresentationState intel, TechnicalBattleAimDraft draft,
            OwnedWeaponPresentationState selected = null)
        {
            var own = owned.Bastions.Single();
            return TechnicalBattleWeaponReadinessState.Assess(owned, own.ParticipantId, intel,
                selected ?? own.WeaponRoster.Weapons.First(), draft);
        }

        [Test]
        public void StageAndExactAimBindingAreIndependentOfAmmunitionAndRemainSnapshotFacts()
        {
            var f = new Fixture();
            var intel = Intel(f.Side);
            var initial = f.Capture();
            var oldWeapon = initial.Bastions.Single().WeaponRoster.Weapons.Single();
            var clock = f.Battle.CurrentTime;
            var selection = Selection(initial, intel);
            var unselected = Assess(initial, intel, null);
            Assert.That(unselected.Aim, Is.EqualTo(TechnicalBattleAimCheck.Missing));
            Assert.That(unselected.Weapon.AmmunitionFailure, Is.EqualTo(WeaponResourceReadinessFailureReason.None));
            Assert.That(unselected.Weapon.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(unselected.HasKnownBlockers, Is.True);
            Assert.That(selection.TrySetPoint(new BattlePosition(42m, 3m)), Is.True);
            var first = selection.Draft;
            Assert.That(Assess(initial, intel, first).Aim, Is.EqualTo(TechnicalBattleAimCheck.NeedsPreparation));

            // Only explicit fixture mutations progress the domain mount.
            Assert.That(f.Mount.TryApplyPreparationPhase(1m, first.Target), Is.True);
            Assert.That(Assess(f.Capture(), intel, first).Weapon.Stage, Is.EqualTo(WeaponMountStage.Aiming));
            Assert.That(f.Mount.TryApplyPreparationPhase(1m, first.Target), Is.True);
            var prepared = f.Capture();
            // Passing an older selected row must read the new snapshot instead.
            var readyForFurtherChecks = Assess(prepared, intel, first, oldWeapon);
            Assert.That(readyForFurtherChecks.Weapon.Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));
            Assert.That(readyForFurtherChecks.Aim, Is.EqualTo(TechnicalBattleAimCheck.Compatible));
            Assert.That(readyForFurtherChecks.Energy, Is.EqualTo(TechnicalBattleEnergyCheck.LocalCheckPassed));
            Assert.That(readyForFurtherChecks.Crew, Is.EqualTo(TechnicalBattleCrewCheck.NotRequired));
            Assert.That(readyForFurtherChecks.HasKnownBlockers, Is.False);
            Assert.That(readyForFurtherChecks.RequiresExecutionValidation, Is.True);
            Assert.That(readyForFurtherChecks.IsActionPhase, Is.False);

            Assert.That(selection.TrySetMode(BattleAimKind.WorldArea), Is.True);
            Assert.That(selection.TrySetArea(new BattleBounds(new BattlePosition(40m, 1m),
                new BattlePosition(44m, 5m))), Is.True);
            Assert.That(Assess(prepared, intel, selection.Draft).Aim, Is.EqualTo(TechnicalBattleAimCheck.NeedsPreparation));
            Assert.That(Assess(prepared, intel, selection.Draft).HasKnownBlockers, Is.True);
            Assert.That(Assess(initial, intel, first).Weapon.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(Assess(initial, intel, first).Aim, Is.EqualTo(TechnicalBattleAimCheck.NeedsPreparation));
            Assert.That(f.Mount.Magazine.RemainingRounds, Is.EqualTo(4));
            Assert.That(f.Mount.RecordedShotCount, Is.Zero);
            Assert.That(f.Battle.CurrentTime, Is.SameAs(clock));

            // Model a separate completed shot to inspect both recovery clocks.
            Assert.That(f.Mount.TryRecordShot(), Is.True);
            var recovering = Assess(f.Capture(), intel, first);
            Assert.That(recovering.Weapon.Stage, Is.EqualTo(WeaponMountStage.Recovering));
            Assert.That(recovering.Weapon.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(recovering.Weapon.RemainingCooldownPhases, Is.EqualTo(1));
            Assert.That(recovering.HasKnownBlockers, Is.True);
            Assert.That(readyForFurtherChecks.Weapon.Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));
            Assert.That(readyForFurtherChecks.Weapon.RecordedShotCount, Is.Zero);
        }

        [TestCase(WeaponEnergySupplyMode.DirectGrid, TechnicalBattleEnergyCheck.AwaitingGridBudget)]
        [TestCase(WeaponEnergySupplyMode.LocalAccumulator, TechnicalBattleEnergyCheck.BlockedAtSnapshot)]
        [TestCase(WeaponEnergySupplyMode.SharedAccumulator, TechnicalBattleEnergyCheck.AwaitingCapacitorLink)]
        public void EnergyCheckDistinguishesKnownShortageFromUnallocatedSources(
            WeaponEnergySupplyMode mode, TechnicalBattleEnergyCheck expected)
        {
            var f = new Fixture(mode);
            f.Module.SetPowerMode(ModulePowerMode.Active);
            Assert.That(f.Mount.TryBeginPreparation(), Is.True);
            var intel = Intel(f.Side);
            var snapshot = f.Capture();
            var selection = Selection(snapshot, intel);
            Assert.That(selection.TrySetPoint(new BattlePosition(45m, 3m)), Is.True);
            var before = Assess(snapshot, intel, selection.Draft);
            Assert.That(before.Energy, Is.EqualTo(expected));
            Assert.That(before.HasKnownBlockers, Is.EqualTo(mode == WeaponEnergySupplyMode.LocalAccumulator));
            Assert.That(before.RequiresExecutionValidation, Is.True);

            f.Module.SetPowerMode(ModulePowerMode.Offline);
            if (mode == WeaponEnergySupplyMode.LocalAccumulator)
            {
                Assert.That(f.Module.TryGetEnergyAccumulator("pulse", out var source), Is.True);
                Assert.That(source.TryChargeForPhase(1, 1, 2), Is.True);
                var charged = Assess(f.Capture(), intel, selection.Draft);
                Assert.That(charged.Energy, Is.EqualTo(TechnicalBattleEnergyCheck.LocalCheckPassed));
                Assert.That(charged.HasKnownBlockers, Is.False);
                Assert.That(source.StoredEnergyUnits, Is.EqualTo(2));
            }
            else if (mode == WeaponEnergySupplyMode.DirectGrid)
            {
                var offline = Assess(f.Capture(), intel, selection.Draft);
                Assert.That(offline.Energy, Is.EqualTo(TechnicalBattleEnergyCheck.BlockedAtSnapshot));
                Assert.That(offline.Weapon.LocalEnergyFailure,
                    Is.EqualTo(WeaponEnergyReadinessFailureReason.GridNotActive));
                Assert.That(offline.HasKnownBlockers, Is.True);
            }
            Assert.That(before.Energy, Is.EqualTo(expected));
            Assert.That(f.Mount.RecordedShotCount, Is.Zero);
        }

        [Test]
        public void CrewPresenceDoesNotAllocateACrewAndCriticalDamageRemainsABlocker()
        {
            var f = new Fixture(gunners: 5);
            var intel = Intel(f.Side);
            var snapshot = f.Capture();
            var selection = Selection(snapshot, intel);
            Assert.That(selection.TrySetPoint(new BattlePosition(42m, 3m)), Is.True);
            Assert.That(f.Mount.TryApplyPreparationPhase(1m, selection.Draft.Target), Is.True);
            Assert.That(f.Mount.TryApplyPreparationPhase(1m, selection.Draft.Target), Is.True);
            var nobody = Assess(f.Capture(), intel, selection.Draft);
            Assert.That(nobody.Crew, Is.EqualTo(TechnicalBattleCrewCheck.NoCapableBrigadeInModule));
            Assert.That(nobody.HasKnownBlockers, Is.True);

            // Under-strength crew is not a permanent local rejection. An
            // actual assignment and profile/reservation checks are still due.
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3);
            Assert.That(f.Bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(f.Bastion.TryDeployBrigadeToModule(brigade.Id, f.Module.Id).IsSuccess, Is.True);
            var present = Assess(f.Capture(), intel, selection.Draft);
            Assert.That(present.Crew, Is.EqualTo(TechnicalBattleCrewCheck.AssignmentRequired));
            Assert.That(present.HasKnownBlockers, Is.False);
            Assert.That(present.RequiresExecutionValidation, Is.True);

            f.Module.ApplyDamage(f.Module.CurrentDurability - f.Module.Definition.CriticalDurabilityThreshold);
            var critical = Assess(f.Capture(), intel, selection.Draft);
            Assert.That(critical.Weapon.ModuleFailure,
                Is.EqualTo(WeaponResourceReadinessFailureReason.WeaponModuleCriticalDamage));
            Assert.That(critical.HasKnownBlockers, Is.True);
            Assert.That(present.Weapon.ModuleFailure, Is.EqualTo(WeaponResourceReadinessFailureReason.None));
            Assert.That(f.Mount.Magazine.RemainingRounds, Is.EqualTo(4));
            Assert.That(f.Mount.RecordedShotCount, Is.Zero);
        }

        [Test]
        public void FractionalCrewWorkSurvivesSnapshotsWithoutChangingTheCooldownClock()
        {
            var f = new Fixture();
            OwnedWeaponPresentationState Capture() => f.Capture().Bastions.Single().WeaponRoster.Weapons.Single();
            Assert.That(f.Mount.TryApplyPreparationPhase(0.35m), Is.True);
            var preparing = Capture();
            Assert.That(preparing.PreparationProgress, Is.Zero);
            Assert.That(preparing.PreparationWork, Is.EqualTo(0.35m));
            Assert.That(f.Mount.TryApplyPreparationPhase(0.75m), Is.True);
            Assert.That(Capture().AimingWork, Is.Zero, "Work cannot spill into the next stage.");
            Assert.That(f.Mount.TryApplyPreparationPhase(0.6m), Is.True);
            var aiming = Capture();
            Assert.That(aiming.AimingWork, Is.EqualTo(0.6m));
            Assert.That(f.Mount.TryApplyPreparationPhase(0.4m), Is.True);
            Assert.That(f.Mount.TryRecordShot(), Is.True);
            Assert.That(f.Mount.TryApplyReloadPhase(0.45m), Is.True);
            var recovering = Capture();
            Assert.That(recovering.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(recovering.RemainingReloadWork, Is.EqualTo(1.55m));
            Assert.That(recovering.RemainingCooldownPhases, Is.EqualTo(1));
            Assert.That(recovering.AimingWork, Is.Zero);
            Assert.That(aiming.AimingWork, Is.EqualTo(0.6m));
            Assert.That(preparing.PreparationWork, Is.EqualTo(0.35m));
        }

        [TestCase(BattleAimKind.WorldPoint)]
        [TestCase(BattleAimKind.WorldArea)]
        public void ExplicitRecallRestoresTheExactWorldIntentUntilTheMountFires(BattleAimKind kind)
        {
            var f = new Fixture();
            var intel = Intel(f.Side);
            var point = new BattlePosition(43.123456m, 4.002m);
            var target = kind == BattleAimKind.WorldPoint ? BattleAimTarget.AtWorldPoint(point) :
                BattleAimTarget.AtWorldArea(new BattleBounds(point, new BattlePosition(46.765432m, 5m)));
            Assert.That(f.Mount.TryApplyPreparationPhase(1m, target), Is.True);
            Assert.That(f.Mount.TryApplyPreparationPhase(1m, target), Is.True);
            var state = f.Capture();
            var selection = Selection(state, intel);
            Assert.That(selection.Draft, Is.Null);
            Assert.That(selection.TrySetPoint(new BattlePosition(43.1m, 4m)), Is.True);
            Assert.That(Assess(state, intel, selection.Draft).Aim, Is.EqualTo(TechnicalBattleAimCheck.NeedsPreparation));
            Assert.That(selection.TryRecallWorldAim(), Is.True);
            Assert.That(selection.Mode, Is.EqualTo(kind));
            Assert.That(selection.Draft.Target.HasSameIntent(target), Is.True);
            Assert.That(Assess(state, intel, selection.Draft).Aim, Is.EqualTo(TechnicalBattleAimCheck.Compatible));
            Assert.That(selection.CanRecallWorldAim, Is.False);
            Assert.That(f.Mount.RecordedShotCount, Is.Zero);
            Assert.That(f.Mount.Magazine.RemainingRounds, Is.EqualTo(4));
            Assert.That(f.Mount.TryRecordShot(), Is.True);
            var afterShot = Selection(f.Capture(), intel);
            Assert.That(afterShot.TryRecallWorldAim(), Is.False);
            Assert.That(afterShot.Draft, Is.Null);
        }

        [Test]
        public void RecallCannotRecreateAContactOrReplaceAnUnrelatedWorldDraft()
        {
            var f = new Fixture();
            var target = BattleAimTarget.AtParticipant(Guid.NewGuid(), new BattlePosition(2m, 1m));
            Assert.That(f.Mount.TryApplyPreparationPhase(1m, target), Is.True);
            var selection = Selection(f.Capture(), Intel(f.Side));
            Assert.That(selection.CanRecallWorldAim, Is.False);
            Assert.That(selection.TrySetPoint(new BattlePosition(44m, 3m)), Is.True);
            var draft = selection.Draft;
            Assert.That(selection.TryRecallWorldAim(), Is.False);
            Assert.That(selection.Draft, Is.SameAs(draft));
            Assert.That(selection.Draft.Target.ParticipantId, Is.Null);
            Assert.That(selection.Mode, Is.EqualTo(BattleAimKind.WorldPoint));
        }

        [Test]
        public void LocalIntentMustRemainDisclosedAndBelongToTheSelectedOwnMount()
        {
            var state = TechnicalBattleScenario.CreateWeaponSelectionScenario().Capture();
            var own = state.Owned.Bastions.Single();
            var target = Guid.NewGuid();
            var contact = new BattleIntelContact(target, new BattlePosition(40m, 0m), 1, 1,
                new BattleGeometry(12m, 6m, BattleFacing.Left));
            var current = Intel(own.SideId, 1, contact);
            var stale = Intel(own.SideId, 2, contact);
            var outline = TechnicalBattleSceneGeometry.GetIntelOutlines(current).Single();
            var selection = Selection(state.Owned, current, outline);
            Assert.That(selection.TrySetMode(BattleAimKind.ParticipantLocalPoint), Is.True);
            Assert.That(selection.TrySetPoint(new BattlePosition(40m, 3m)), Is.True);
            var draft = selection.Draft;
            Assert.That(Assess(state.Owned, current, draft).Aim, Is.EqualTo(TechnicalBattleAimCheck.NeedsPreparation));
            Assert.That(Assess(state.Owned, stale, draft).Aim, Is.EqualTo(TechnicalBattleAimCheck.UnavailableIntel));
            Assert.That(Assess(state.Owned, Intel(own.SideId, 3), draft).Aim,
                Is.EqualTo(TechnicalBattleAimCheck.UnavailableIntel));
            var otherMount = own.WeaponRoster.Weapons.Skip(1).First();
            Assert.That(Assess(state.Owned, current, draft, otherMount).Aim, Is.EqualTo(TechnicalBattleAimCheck.WrongMount));
            Assert.That(Assess(state.Owned, Intel(Guid.NewGuid()), draft), Is.Null);
            Assert.That(TechnicalBattleWeaponReadinessState.Assess(state.Owned, target, current, otherMount, draft), Is.Null);
        }
    }
}
