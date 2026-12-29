using System;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;
using UnityEngine;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class TechnicalBattleAimSelectionTests
    {
        private static BattleIntelPresentationState Intel(Guid side, int turn,
            BattleIntelContact[] contacts, params BattleIntelAreaObservation[] areas) =>
            BattleIntelPresentationState.Capture(side, new BattleIntelSnapshot(side, turn, 1, contacts, areas));

        private static BattleIntelContact Contact(Guid id, decimal x, int turn, BattleFacing facing = BattleFacing.Left,
            decimal width = 12m) => new BattleIntelContact(id, new BattlePosition(x, 0m), turn, 1,
                new BattleGeometry(width, 6m, facing));

        private static TechnicalBattleIntelOutline? Focus(BattleIntelPresentationState intel, Guid id, bool area = false)
        {
            var selection = new TechnicalBattleObservationSelection();
            selection.Reconcile(intel, new BattleSceneCoordinateProjection(default, Vector3.zero, 1f));
            Assert.That(selection.TrySelect(id, area), Is.True);
            return selection.Selected;
        }

        private static OwnedBattleBastionState Own() =>
            TechnicalBattleScenario.CreateWeaponSelectionScenario().Capture().Owned.Bastions.Single();

        [Test]
        public void WorldIntentIsFreePointEvenWithoutContactAndDoesNotFollowNewObservations()
        {
            var own = Own();
            var weapon = own.WeaponRoster.Weapons.Single(item => item.HasAmmunitionForDefaultAction);
            var selection = new TechnicalBattleAimSelection();
            var noIntel = Intel(own.SideId, 1, Array.Empty<BattleIntelContact>());
            selection.Reconcile(own, weapon, noIntel, null);
            Assert.That(selection.CanAimAtPoint, Is.True);
            Assert.That(selection.CanAimAtContact, Is.False);
            Assert.That(selection.TrySetMode(BattleAimKind.ParticipantLocalPoint), Is.False);
            Assert.That(selection.TrySetMode(BattleAimKind.WorldArea), Is.True);
            Assert.That(selection.TrySetMode(BattleAimKind.WorldPoint), Is.True);
            var point = new BattlePosition(43.125m, -1.75m);
            Assert.That(selection.TrySetPoint(point), Is.True);
            Assert.That(selection.Draft.SourceParticipantId, Is.EqualTo(own.ParticipantId));
            Assert.That(selection.Draft.WeaponModuleId, Is.EqualTo(weapon.ModuleId));
            Assert.That(selection.Draft.MountKey, Is.EqualTo(weapon.MountKey));
            Assert.That(selection.Draft.Target.Kind, Is.EqualTo(BattleAimKind.WorldPoint));
            Assert.That(selection.Draft.Target.ParticipantId, Is.Null);
            Assert.That(selection.Draft.Estimate.Observation, Is.Null);
            Assert.That(selection.Draft.Estimate.Status, Is.EqualTo(BattleIntelAimStatus.WorldIntent));

            Guid id = Guid.NewGuid();
            var nowKnown = Intel(own.SideId, 2, new[] { Contact(id, 43m, 2) });
            selection.Reconcile(own, weapon, nowKnown, Focus(nowKnown, id));
            Assert.That(selection.CanAimAtContact, Is.True);
            Assert.That(selection.Draft.Target.Point, Is.EqualTo(point));
            Assert.That(selection.Draft.Estimate.BattlePoint, Is.EqualTo(point));
            Assert.That(selection.Draft.Estimate.Observation, Is.Null);
            var moved = Intel(own.SideId, 3, new[] { Contact(id, 60m, 3) });
            selection.Reconcile(own, weapon, moved, Focus(moved, id));
            Assert.That(selection.Draft.Estimate.BattlePoint, Is.EqualTo(point));

            // Identical mount keys on another module are different weapons.
            var other = own.WeaponRoster.Weapons.Single(item => item.MountKey == weapon.MountKey &&
                item.ModuleId != weapon.ModuleId);
            selection.Reconcile(own, other, moved, Focus(moved, id));
            Assert.That(selection.Draft, Is.Null);
            Assert.That(selection.Mode, Is.EqualTo(BattleAimKind.WorldPoint));
        }

        [Test]
        public void ContactAndAreaDiscloseOnlyNonNegativePlanes()
        {
            var id = Guid.NewGuid();
            var bounds = new BattleBounds(default, new BattlePosition(3m, 4m));
            Assert.That(new BattleIntelContact(id, default, 1, 1).Plane, Is.Zero);
            Assert.That(new BattleIntelAreaObservation(id, bounds, 1, 1).Plane, Is.Zero);
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleIntelContact(id, default, 1, 1, plane: -1));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new BattleIntelAreaObservation(id, bounds, 1, 1, plane: -1));
        }

        [TestCase(BattleAimKind.WorldPoint)]
        [TestCase(BattleAimKind.WorldArea)]
        public void ExplicitGestureCapturesFocusPlaneAndRefreshDoesNotRetarget(BattleAimKind mode)
        {
            var own = Own();
            var weapon = own.WeaponRoster.Weapons.First();
            var id = Guid.NewGuid(); // The area and contact deliberately share a raw id.
            var bounds = new BattleBounds(new BattlePosition(40m, 0m), new BattlePosition(50m, 6m));
            var area = new BattleIntelAreaObservation(id, bounds, 1, 1, plane: 7);
            var contact = new BattleIntelContact(id, new BattlePosition(45m, 0m), 1, 1,
                new BattleGeometry(10m, 6m, BattleFacing.Left), plane: 3);
            var intel = Intel(own.SideId, 1, new[] { contact }, area);
            var selection = new TechnicalBattleAimSelection();
            bool SetAim() => mode == BattleAimKind.WorldPoint
                ? selection.TrySetPoint(bounds.Min) : selection.TrySetArea(bounds);

            selection.Reconcile(own, weapon, intel, Focus(intel, id));
            Assert.That(selection.TrySetMode(mode), Is.True);
            Assert.That(SetAim(), Is.True);
            var original = selection.Draft.Target;
            Assert.That(original.WorldPlane, Is.EqualTo(3));

            selection.Reconcile(own, weapon, intel, Focus(intel, id, true));
            Assert.That(selection.Draft.Target, Is.SameAs(original));
            Assert.That(SetAim(), Is.True);
            Assert.That(selection.Draft.Target.WorldPlane, Is.EqualTo(7));
            Assert.That(selection.Draft.Target.HasSameIntent(original), Is.False);
            selection.Reconcile(own, weapon, intel, null);
            Assert.That(selection.Draft.Target.WorldPlane, Is.EqualTo(7));
            Assert.That(SetAim(), Is.True);
            Assert.That(selection.Draft.Target.WorldPlane, Is.Zero);
        }

        [Test]
        public void LocalIntentUsesDisclosedFacingAndNeverResolvesAgainstTrueWorld()
        {
            var own = Own();
            var weapon = own.WeaponRoster.Weapons.First();
            Guid id = Guid.NewGuid();
            var intel = Intel(own.SideId, 1, new[] { Contact(id, 40m, 1) });
            var selection = new TechnicalBattleAimSelection();
            selection.Reconcile(own, weapon, intel, Focus(intel, id));
            Assert.That(selection.TrySetMode(BattleAimKind.ParticipantLocalPoint), Is.True);
            Assert.That(selection.TrySetPoint(new BattlePosition(44m, 3m)), Is.True);
            var original = selection.Draft;
            Assert.That(original.Target.ParticipantId, Is.EqualTo(id));
            Assert.That(original.Target.Point, Is.EqualTo(new BattlePosition(2m, 3m)));
            Assert.That(original.Estimate.Status, Is.EqualTo(BattleIntelAimStatus.CurrentObservation));
            Assert.That(selection.TrySetPoint(new BattlePosition(47m, 3m)), Is.False);
            Assert.That(selection.Draft, Is.SameAs(original));

            var moved = Intel(own.SideId, 2, new[] { Contact(id, 50m, 2, BattleFacing.Right) });
            selection.Reconcile(own, weapon, moved, Focus(moved, id));
            Assert.That(selection.Draft.Target.HasSameIntent(original.Target), Is.True);
            Assert.That(selection.Draft.Estimate.BattlePoint, Is.EqualTo(new BattlePosition(46m, 3m)));
            Assert.That(original.Estimate.BattlePoint, Is.EqualTo(new BattlePosition(44m, 3m)));

            var otherId = Guid.NewGuid();
            var two = Intel(own.SideId, 2, new[] { Contact(id, 50m, 2, BattleFacing.Right),
                Contact(otherId, 75m, 2) });
            selection.Reconcile(own, weapon, two, Focus(two, otherId));
            Assert.That(selection.Draft, Is.Null);
            Assert.That(selection.Mode, Is.EqualTo(BattleAimKind.ParticipantLocalPoint));
            selection.Reconcile(own, weapon, two, Focus(two, id));
            Assert.That(selection.TrySetPoint(new BattlePosition(46m, 3m)), Is.True);

            // A new local point must not silently track an outdated or
            // unavailable contact. World targeting remains explicit.
            var stale = Intel(own.SideId, 3, new[] { Contact(id, 50m, 2, BattleFacing.Right) });
            selection.Reconcile(own, weapon, stale, Focus(stale, id));
            Assert.That(selection.Draft, Is.Null);
            Assert.That(selection.Mode, Is.EqualTo(BattleAimKind.WorldPoint));
            Assert.That(selection.CanAimAtContact, Is.False);
            Assert.That(selection.TrySetMode(BattleAimKind.ParticipantLocalPoint), Is.False);
            Assert.That(selection.TrySetPoint(new BattlePosition(46m, 3m)), Is.True);
            Assert.That(selection.Draft.Target.ParticipantId, Is.Null);
        }

        [Test]
        public void AreaDoesNotBecomeContactEvenWhenRawIdentifiersCoincideAndShrunkenContactClearsDraft()
        {
            var own = Own();
            var weapon = own.WeaponRoster.Weapons.First();
            var id = Guid.NewGuid();
            var area = new BattleIntelAreaObservation(id,
                new BattleBounds(new BattlePosition(20m, 0m), new BattlePosition(60m, 10m)), 1, 1);
            var intel = Intel(own.SideId, 1, new[] { Contact(id, 40m, 1) }, area);
            var selection = new TechnicalBattleAimSelection();
            selection.Reconcile(own, weapon, intel, Focus(intel, id, true));
            Assert.That(selection.CanAimAtContact, Is.False);
            Assert.That(selection.TrySetMode(BattleAimKind.ParticipantLocalPoint), Is.False);
            Assert.That(selection.TrySetPoint(new BattlePosition(36m, 3m)), Is.True);
            Assert.That(selection.Draft.Target.Kind, Is.EqualTo(BattleAimKind.WorldPoint));

            selection.Reconcile(own, weapon, intel, Focus(intel, id));
            Assert.That(selection.TrySetMode(BattleAimKind.ParticipantLocalPoint), Is.True);
            Assert.That(selection.Draft, Is.Null);
            Assert.That(selection.TrySetPoint(new BattlePosition(36m, 3m)), Is.True);
            Assert.That(selection.Draft.Target.Point, Is.EqualTo(new BattlePosition(10m, 3m)));
            var smaller = Intel(own.SideId, 2, new[] { Contact(id, 40m, 2, width: 5m) });
            selection.Reconcile(own, weapon, smaller, Focus(smaller, id));
            Assert.That(selection.Draft, Is.Null);
            var foreignIntel = Intel(Guid.NewGuid(), 2, new[] { Contact(id, 40m, 2) });
            selection.Reconcile(own, weapon, foreignIntel, Focus(foreignIntel, id));
            Assert.That(selection.CanAimAtPoint, Is.False);
            Assert.That(selection.TrySetPoint(default), Is.False);
        }

        [Test]
        public void WorldAreaIntentStaysFixedAcrossDisclosureAndMountSwitchClearsIt()
        {
            var own = Own();
            var weapon = own.WeaponRoster.Weapons.First();
            var selection = new TechnicalBattleAimSelection();
            var noIntel = Intel(own.SideId, 1, Array.Empty<BattleIntelContact>());
            selection.Reconcile(own, weapon, noIntel, null);
            Assert.That(selection.CanAimAtArea, Is.True);
            Assert.That(selection.TrySetMode(BattleAimKind.WorldArea), Is.True);
            Assert.That(selection.TrySetPoint(default), Is.False);
            Assert.That(selection.TrySetArea(default), Is.False);
            var bounds = new BattleBounds(new BattlePosition(13.125m, -5m), new BattlePosition(19m, 4m));
            Assert.That(selection.TrySetArea(bounds), Is.True);
            var original = selection.Draft;
            Assert.That(original.Target.Kind, Is.EqualTo(BattleAimKind.WorldArea));
            Assert.That(original.Target.ParticipantId, Is.Null);
            Assert.That(original.Target.Point, Is.Null);
            Assert.That(original.Estimate.Observation, Is.Null);
            Assert.That(original.Estimate.Status, Is.EqualTo(BattleIntelAimStatus.WorldIntent));
            Assert.That(original.Estimate.BattleArea.Value.Min, Is.EqualTo(bounds.Min));
            Assert.That(original.Estimate.BattleArea.Value.Max, Is.EqualTo(bounds.Max));
            Assert.That(selection.TrySetArea(default), Is.False);
            Assert.That(selection.Draft, Is.SameAs(original));

            Guid id = Guid.NewGuid();
            var known = Intel(own.SideId, 2, new[] { Contact(id, 15m, 2) });
            selection.Reconcile(own, weapon, known, Focus(known, id));
            Assert.That(selection.Draft.Target.HasSameIntent(original.Target), Is.True);
            Assert.That(selection.Draft.Estimate.Observation, Is.Null);
            var lost = Intel(own.SideId, 3, Array.Empty<BattleIntelContact>());
            selection.Reconcile(own, weapon, lost, null);
            Assert.That(selection.Draft.Target.HasSameIntent(original.Target), Is.True);
            Assert.That(selection.TrySetMode(BattleAimKind.WorldPoint), Is.True);
            Assert.That(selection.Draft, Is.Null);
            Assert.That(selection.TrySetArea(bounds), Is.False);

            Assert.That(selection.TrySetMode(BattleAimKind.WorldArea), Is.True);
            Assert.That(selection.TrySetArea(bounds), Is.True);
            selection.Reconcile(own, own.WeaponRoster.Weapons.Skip(1).First(), lost, null);
            Assert.That(selection.Draft, Is.Null);
            Assert.That(selection.Mode, Is.EqualTo(BattleAimKind.WorldPoint));
        }

        [TestCase(WeaponAimModes.Area)]
        [TestCase(WeaponAimModes.Point)]
        public void SingleModeMountRejectsUnsupportedIntention(WeaponAimModes modes)
        {
            Guid side = Guid.NewGuid();
            var bastion = new Bastion("Area only", 2, 1);
            var mount = new WeaponMountFeatureDefinition("area", "test.area", WeaponDeliveryMode.BallisticProjectile,
                0, 0, 0, 0, 0, 0, aimModes: modes);
            var definition = new ModuleDefinition("test.area", "test.area.name", ModuleCategory.Combat,
                ModuleType.WeaponPlatform, new GridSize(1, 1), 0, 0, 100, 60, 25, 0, 0, 0,
                new CrewRequirement(0, 0, 0), new IModuleFeatureDefinition[] { mount });
            Assert.That(bastion.TryInstallModule(definition, new GridPosition(0, 0)).IsSuccess, Is.True);
            var participant = BattleParticipant.FromBastion(bastion, side, default);
            var battle = new BattleTurnCoordinator(new BattleSpace(new[] { participant }),
                InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            var own = OwnedBattlePresentationState.Capture(battle, side, Array.Empty<Guid>()).Bastions.Single();
            var selection = new TechnicalBattleAimSelection();
            var intel = Intel(side, 1, Array.Empty<BattleIntelContact>());
            selection.Reconcile(own, own.WeaponRoster.Weapons.Single(), intel, null);
            bool areaOnly = modes == WeaponAimModes.Area;
            var bounds = new BattleBounds(new BattlePosition(50m, 4m), new BattlePosition(54m, 6m));
            Assert.That(selection.CanAimAtArea, Is.EqualTo(areaOnly));
            Assert.That(selection.CanAimAtPoint, Is.EqualTo(!areaOnly));
            Assert.That(selection.Mode, Is.EqualTo(areaOnly ? BattleAimKind.WorldArea : BattleAimKind.WorldPoint));
            Assert.That(selection.TrySetMode(BattleAimKind.WorldPoint), Is.EqualTo(!areaOnly));
            Assert.That(selection.TrySetMode(BattleAimKind.WorldArea), Is.EqualTo(areaOnly));
            Assert.That(selection.TrySetArea(bounds), Is.EqualTo(areaOnly));
            Assert.That(selection.TrySetPoint(new BattlePosition(50m, 4m)), Is.EqualTo(!areaOnly));
            Assert.That(selection.Draft.Target.Kind, Is.EqualTo(selection.Mode));
            selection.Reconcile(own, own.WeaponRoster.Weapons.Single(), intel, null);
            Assert.That(selection.Draft, Is.Not.Null);
            selection.Reconcile(own, null, intel, null);
            Assert.That(selection.Draft, Is.Null);
        }
    }
}
