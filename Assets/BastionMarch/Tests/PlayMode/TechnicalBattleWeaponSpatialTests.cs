using System;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class TechnicalBattleWeaponSpatialTests
    {
        private static TechnicalBattleAimSelection Select(OwnedBattleBastionState own,
            OwnedWeaponPresentationState weapon, BattleIntelPresentationState intel, TechnicalBattleIntelOutline? focus = null)
        {
            var selection = new TechnicalBattleAimSelection();
            selection.Reconcile(own, weapon, intel, focus);
            return selection;
        }

        [Test]
        public void LegacyModuleCenterUsesDeclaredGridAndLoadedRoundRange()
        {
            var snapshot = TechnicalBattleScenario.CreateWeaponSelectionScenario().Capture();
            var own = snapshot.Owned.Bastions.Single();
            var weapon = own.WeaponRoster.Weapons.Single(item => item.HasAmmunitionForDefaultAction);
            var selection = Select(own, weapon, snapshot.Intel);
            Assert.That(selection.TrySetPoint(new BattlePosition(43m, 4m)), Is.True);
            var first = TechnicalBattleWeaponSpatialAssessment.Assess(snapshot, own.ParticipantId, weapon, selection.Draft);
            Assert.That(first.Status, Is.EqualTo(TechnicalBattleSpatialStatus.Estimated));
            // Technical layout explicitly leaves space for running gear.
            var expectedLocal = new BattlePosition(1.5m + (weapon.Position.X + 0.5m) * 3m,
                2m + (weapon.Position.Deck + 0.5m) * 2m);
            var expectedLaunch = new BattlePosition(own.Position.X - own.Width.Value / 2m + expectedLocal.X,
                own.Position.Y + expectedLocal.Y);
            Assert.That(first.LegacyLocalLaunchPoint, Is.EqualTo(expectedLocal));
            Assert.That(first.LaunchPosition, Is.EqualTo(expectedLaunch));
            Assert.That(first.Nominal.MaximumRange, Is.EqualTo(110m));
            Assert.That(first.Nominal.IsWithinRange, Is.True);
            Assert.That(first.Nominal.IsWithinSector, Is.True);
            Assert.That(first.RequiresExecutionValidation, Is.True);

            Assert.That(selection.TrySetPoint(new BattlePosition(expectedLaunch.X + 110m, expectedLaunch.Y)), Is.True);
            var boundary = TechnicalBattleWeaponSpatialAssessment.Assess(snapshot, own.ParticipantId, weapon, selection.Draft);
            Assert.That(boundary.Nominal.Distance, Is.EqualTo(110d));
            Assert.That(boundary.Nominal.IsWithinRange, Is.True);
            Assert.That(selection.TrySetPoint(new BattlePosition(expectedLaunch.X + 111m, expectedLaunch.Y)), Is.True);
            var tooFar = TechnicalBattleWeaponSpatialAssessment.Assess(snapshot, own.ParticipantId, weapon, selection.Draft);
            Assert.That(tooFar.Nominal.IsWithinRange, Is.False);
            Assert.That(tooFar.Nominal.IsWithinSector, Is.True);

            Assert.That(selection.TrySetPoint(new BattlePosition(expectedLaunch.X - 5m, expectedLaunch.Y)), Is.True);
            var behind = TechnicalBattleWeaponSpatialAssessment.Assess(snapshot, own.ParticipantId, weapon, selection.Draft);
            Assert.That(behind.Nominal.IsWithinRange, Is.True);
            Assert.That(behind.Nominal.IsWithinSector, Is.False);

            Assert.That(selection.TrySetMode(BattleAimKind.WorldArea), Is.True);
            var closest = new BattlePosition(expectedLaunch.X + 100m, expectedLaunch.Y);
            Assert.That(selection.TrySetArea(new BattleBounds(
                new BattlePosition(closest.X, closest.Y - 1m), new BattlePosition(closest.X + 80m, closest.Y + 1m))), Is.True);
            var area = TechnicalBattleWeaponSpatialAssessment.Assess(snapshot, own.ParticipantId, weapon, selection.Draft);
            Assert.That(area.Nominal.AimPoint, Is.EqualTo(closest));
            Assert.That(area.Nominal.Distance, Is.EqualTo(100d));
            Assert.That(area.Nominal.IsWithinRange, Is.True);
            Assert.That(first.Nominal.AimPoint, Is.EqualTo(new BattlePosition(43m, 4m)));
            Assert.That(weapon.RemainingRounds, Is.EqualTo(8));
            Assert.That(weapon.RecordedShotCount, Is.Zero);
        }

        [Test]
        public void EmptyMagazineKeepsRangeUnknownAndNoIntelOrMappingCannotInventGeometry()
        {
            var snapshot = TechnicalBattleScenario.CreateWeaponSelectionScenario().Capture();
            var own = snapshot.Owned.Bastions.Single();
            var weapon = own.WeaponRoster.Weapons.Single(item => item.HasMagazine && !item.HasAmmunitionForDefaultAction);
            var selection = Select(own, weapon, snapshot.Intel);
            Assert.That(selection.TrySetPoint(new BattlePosition(43m, 4m)), Is.True);
            var estimate = TechnicalBattleWeaponSpatialAssessment.Assess(snapshot, own.ParticipantId, weapon, selection.Draft);
            Assert.That(estimate.Status, Is.EqualTo(TechnicalBattleSpatialStatus.Estimated));
            Assert.That(estimate.Nominal.MaximumRange, Is.Null);
            Assert.That(estimate.Nominal.IsWithinRange, Is.Null);
            Assert.That(estimate.Nominal.IsWithinSector, Is.True);
            var noMapping = TechnicalBattleWeaponSpatialAssessment.Assess(snapshot.Owned, own.ParticipantId,
                snapshot.Intel, null, weapon, selection.Draft);
            Assert.That(noMapping.Status, Is.EqualTo(TechnicalBattleSpatialStatus.SourceMappingUnavailable));
            Assert.That(noMapping.Nominal, Is.Null);
            Assert.That(noMapping.LaunchPosition, Is.Null);
            Assert.That(TechnicalBattleWeaponSpatialAssessment.Assess(snapshot, Guid.NewGuid(), weapon, selection.Draft), Is.Null);

            var contact = new BattleIntelContact(Guid.NewGuid(), new BattlePosition(40m, 0m), 1, 1,
                new BattleGeometry(12m, 6m, BattleFacing.Left));
            BattleIntelPresentationState Intel(int turn, params BattleIntelContact[] contacts) =>
                BattleIntelPresentationState.Capture(own.SideId, new BattleIntelSnapshot(own.SideId, turn, 1, contacts));
            var current = Intel(1, contact);
            var focused = TechnicalBattleSceneGeometry.GetIntelOutlines(current).Single();
            selection = Select(own, weapon, current, focused);
            Assert.That(selection.TrySetMode(BattleAimKind.ParticipantLocalPoint), Is.True);
            Assert.That(selection.TrySetPoint(new BattlePosition(40m, 3m)), Is.True);
            var draft = selection.Draft;
            var layout = snapshot.OwnGridLayouts.Single();
            var valid = TechnicalBattleWeaponSpatialAssessment.Assess(snapshot.Owned, own.ParticipantId,
                current, layout, weapon, draft);
            Assert.That(valid.Nominal.AimPoint, Is.EqualTo(new BattlePosition(40m, 3m)));

            foreach (var unavailable in new[] { Intel(2, contact), Intel(2) })
            {
                var report = TechnicalBattleWeaponSpatialAssessment.Assess(snapshot.Owned, own.ParticipantId,
                    unavailable, layout, weapon, draft);
                Assert.That(report.Status, Is.EqualTo(TechnicalBattleSpatialStatus.AimUnavailable));
                Assert.That(report.Nominal, Is.Null);
                Assert.That(report.LaunchPosition, Is.Null);
            }
            var otherMount = own.WeaponRoster.Weapons.First(item => item != weapon);
            Assert.That(TechnicalBattleWeaponSpatialAssessment.Assess(snapshot.Owned, own.ParticipantId,
                current, layout, otherMount, draft).Status, Is.EqualTo(TechnicalBattleSpatialStatus.AimUnavailable));
        }

        [TestCase(BattleFacing.Right, 115)]
        [TestCase(BattleFacing.Left, 85)]
        public void ConfiguredAnchorAndFacingAreUsedAndMissingConnectionNeverFallsBack(BattleFacing facing, int expectedX)
        {
            var side = Guid.NewGuid();
            var bastion = new Bastion("Anchor", 4, 1);
            var mount = new WeaponMountFeatureDefinition("gun", "test.gun", WeaponDeliveryMode.InstantBeam,
                0, 0, 0, 0, 0, 0, deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 50m),
                aimSector: new WeaponAimSector(0m, 45m));
            var socket = new ExteriorSocketFeatureDefinition("port", ExteriorSocketFunction.WeaponPort,
                new GridPosition(1, 0), GridDirection.Right, "gun", new ExteriorWeaponLaunchAnchor(1.5m, 0.5m));
            var module = new ModuleDefinition("test.anchor", "test.anchor.name", ModuleCategory.Combat,
                ModuleType.WeaponPlatform, new GridSize(2, 1), 0, 0, 100, 60, 25, 0, 0, 0,
                new CrewRequirement(0, 0, 0), new IModuleFeatureDefinition[] { mount, socket });
            var installed = bastion.TryInstallModule(module, new GridPosition(2, 0));
            Assert.That(installed.IsSuccess, Is.True);
            var participant = BattleParticipant.FromBastion(bastion, side, new BattlePosition(100m, 20m),
                new BattleGeometry(40m, 8m, facing));
            var coordinator = new BattleTurnCoordinator(new BattleSpace(new[] { participant }),
                InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            var intel = BattleIntelPresentationState.Capture(side,
                new BattleIntelSnapshot(side, 1, 1, Array.Empty<BattleIntelContact>()));
            var full = new TechnicalBattleGridLayout(new BastionBattleGridMapping(participant, 10m, 8m, default));
            var partial = new TechnicalBattleGridLayout(new BastionBattleGridMapping(participant, 9m, 8m, default));
            OwnedBattlePresentationState Capture() =>
                OwnedBattlePresentationState.Capture(coordinator, side, Array.Empty<Guid>());
            var before = Capture();
            var own = before.Bastions.Single();
            var weapon = own.WeaponRoster.Weapons.Single();
            var selection = Select(own, weapon, intel);
            var forward = new BattlePosition(expectedX + (facing == BattleFacing.Right ? 20m : -20m), 24m);
            Assert.That(selection.TrySetPoint(forward), Is.True);

            TechnicalBattleWeaponSpatialAssessment Assess(OwnedBattlePresentationState state, TechnicalBattleGridLayout layout) =>
                TechnicalBattleWeaponSpatialAssessment.Assess(state, own.ParticipantId, intel, layout, weapon, selection.Draft);
            var absent = Assess(before, full);
            Assert.That(absent.Status, Is.EqualTo(TechnicalBattleSpatialStatus.ConfiguredLaunchUnavailable));
            Assert.That(absent.LaunchPosition, Is.Null);
            Assert.That(absent.LegacyLocalLaunchPoint, Is.Null);

            var face = new BastionHullFace(new GridPosition(3, 0), GridDirection.Right);
            var port = new BastionExteriorOpening(Guid.NewGuid(), face, BastionExteriorOpeningType.WeaponPort,
                0.2m, 0.8m, new BastionExteriorSocketBinding(installed.Module.Id, "port", face));
            Assert.That(bastion.TryInstallExteriorOpening(port), Is.True);
            var after = Capture();
            var resolved = Assess(after, full);
            Assert.That(resolved.Status, Is.EqualTo(TechnicalBattleSpatialStatus.Estimated));
            Assert.That(resolved.LaunchPosition, Is.EqualTo(new BattlePosition(expectedX, 24m)));
            Assert.That(resolved.LegacyLocalLaunchPoint, Is.Null);
            Assert.That(resolved.Nominal.IsWithinRange, Is.True);
            Assert.That(resolved.Nominal.IsWithinSector, Is.True);
            Assert.That(resolved.Nominal.Distance, Is.EqualTo(20d));
            Assert.That(Assess(after, partial).Status, Is.EqualTo(TechnicalBattleSpatialStatus.SourceMappingUnavailable));
            Assert.That(Assess(before, full).Status, Is.EqualTo(TechnicalBattleSpatialStatus.ConfiguredLaunchUnavailable));
            Assert.That(resolved.RequiresExecutionValidation, Is.True);
        }
    }
}
