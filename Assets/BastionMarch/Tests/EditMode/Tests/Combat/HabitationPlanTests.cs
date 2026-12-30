using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class HabitationPlanTests
    {
        private static ModuleInstance Install(Bastion hull, string id, int x, int deck)
        {
            var definition = GameModuleDefinitions.CreateCatalog().GetRequired(id);
            var result = hull.TryInstallModule(definition, new GridPosition(x, deck));
            Assert.That(result.IsSuccess, Is.True, id);
            return result.Module;
        }

        [Test]
        public void InsulationOnlyResolvesThermalWarningsAndNeverGrantsServiceSpace()
        {
            var s = ShowcaseScenario.Create();
            var plain = HabitationPlan.Create(s.Hull);
            Assert.That(plain.Rooms.Count, Is.EqualTo(3));
            Assert.That(plain.RoomAt(s.Quarters.Position), Is.Null);
            Assert.That(plain.RoomAt(s.UpperQuarters.Position).Beds, Is.EqualTo(32));
            Assert.That(plain.Assess(9, 9, 24).IsComfortable, Is.True);
            Assert.That(plain.Assess(9, 9, 24).RestBonus, Is.Zero);

            var plan = HabitationPlan.Create(s.Hull, insulated: true);
            Assert.That(plan.Rooms.Count, Is.EqualTo(9));
            Assert.That(plan.RoomAt(s.Quarters.Position).Insulated, Is.True);
            Assert.That(plan.RoomAt(s.UpperQuarters.Position).Insulated, Is.False);
            Assert.That(plan.RoomAt(new GridPosition(4, 1)), Is.SameAs(plan.RoomAt(s.Quarters.Position)));
            Assert.That(plan.RoomAt(new GridPosition(8, 0)), Is.Null, "Shared face with ordnance");
            Assert.That(plan.RoomAt(new GridPosition(0, 1)), Is.Null, "Outside mask");
            foreach (var module in s.Hull.Modules.Where(m => m != s.Quarters && m != s.UpperQuarters))
                Assert.That(plan.RoomAt(module.Position), Is.Null, module.Definition.Id);
            Assert.That(plan.Rooms.Select(room => room.Kind).Distinct(),
                Is.EquivalentTo(Enum.GetValues(typeof(HabitationKind))));
            Assert.That(plan.Rooms.Count(r => r.Dedicated), Is.EqualTo(2));
            Assert.That(plan.Rooms.Count(r => r.Beds == 8), Is.EqualTo(3));
            var report = plan.Assess(9, 9, 24);
            Assert.That((report.Beds, report.SleepCapacity, report.ComfortCapacity), Is.EqualTo((88, 176, 88)));
            Assert.That((report.Personnel, report.AirCapacity, report.SupportedCapacity), Is.EqualTo((18, 24, 24)));
            Assert.That((report.ComfortMargin, report.AirMargin, report.RestBonus), Is.EqualTo((70, 6, 2)));
        }

        [Test]
        public void FarEndOfWideQuartersMustBeSafeEvenWhenOriginIsClear()
        {
            var hull = new Bastion("Hazard", 4, 1);
            Install(hull, ModuleDefinitionIds.StandardCrewQuarters, 0, 0);
            var store = Install(hull, ModuleDefinitionIds.StandardAmmoStorage, 2, 0);
            Assert.That(BastionHabitationPreview.Assess(hull, default).Restrictions,
                Is.EqualTo(HabitationRestriction.None));
            Assert.That(HabitationPlan.Create(hull, true).Rooms, Is.Empty);
            Assert.That(hull.TryRemoveModule(store.Id, out _), Is.True);
            var plan = HabitationPlan.Create(hull);
            Assert.That(plan.RoomAt(default).Beds, Is.EqualTo(32));
            Assert.That(plan.RoomAt(new GridPosition(1, 0)), Is.SameAs(plan.RoomAt(default)));
        }

        [Test]
        public void VerticalPassageKeepsBothLandingsClearEvenWhenBlocked()
        {
            var hull = new Bastion("Ladder", 2, 2);
            var lower = Install(hull, ModuleDefinitionIds.StandardCrewQuarters, 0, 0);
            var upper = Install(hull, ModuleDefinitionIds.StandardCrewQuarters, 0, 1);
            var saved = HabitationPlan.Create(hull).Capture();
            Assert.That(saved.Rooms.Length, Is.EqualTo(2));
            var result = hull.TryInstallPassage(lower.Id, upper.Id,
                new GridBoundarySegment(lower.Position, upper.Position), ModulePassageType.Ladder,
                ModulePassageTraversalMode.Bidirectional);
            Assert.That(result.IsSuccess, Is.True);
            result.Passage.SetState(ModulePassageState.Blocked);
            Assert.That(HabitationPlan.Create(hull, true, saved).Rooms, Is.Empty);
            Assert.That(result.Passage.State, Is.EqualTo(ModulePassageState.Blocked));
        }

        [Test]
        public void OptionalQuartersReplaceOrdinaryBunksOnceAndPreserveUnchangedRoomsOnRefit()
        {
            var s = ShowcaseScenario.Create();
            var plan = HabitationPlan.Create(s.Hull, true);
            var galley = plan.Rooms.Single(r => r.Kind == HabitationKind.Galley);
            var upper = s.UpperQuarters.Position;
            Assert.That(plan.TryDamage(galley.Position), Is.True);
            Assert.That(plan.TryDamage(upper), Is.True);
            Assert.That(s.Hull.TryRemoveModule(s.UpperQuarters.Id, out _), Is.True);
            var refit = HabitationPlan.Create(s.Hull, true, plan.Capture());
            Assert.That(refit.RoomAt(galley.Position).Kind, Is.EqualTo(HabitationKind.Galley));
            Assert.That(refit.RoomAt(galley.Position).Damaged, Is.True);
            Assert.That(refit.RoomAt(upper).Beds, Is.EqualTo(8), "New fitting has its own condition");
            Assert.That(refit.RoomAt(new GridPosition(4, 2)).Beds, Is.EqualTo(8));
            Assert.That(refit.TryRepair(galley.Position), Is.True);
            var report = refit.Assess(9, 9, 24);
            Assert.That((report.Beds, report.SleepCapacity, report.SupportedCapacity), Is.EqualTo((72, 144, 24)));
            Assert.That(report.ComfortMargin, Is.EqualTo(54));
            Assert.That(plan.RoomAt(galley.Position).Damaged, Is.True, "Previous plan remains independent");
        }

        [Test]
        public void EqualWatchesShareBedsButLargerWatchNeedsOneMoreAndAirServesEveryone()
        {
            var hull = new Bastion("Watch", 4, 1);
            Install(hull, ModuleDefinitionIds.StandardCrewQuarters, 0, 0);
            var plan = HabitationPlan.Create(hull);
            var shared = plan.Assess(32, 32, 64);
            Assert.That((shared.Beds, shared.SleepCapacity, shared.BedShortage), Is.EqualTo((32, 64, 0)));
            Assert.That(shared.ComfortMargin, Is.EqualTo(-32), "No personal berths for the other watch");
            Assert.That(shared.IsComfortable, Is.False);
            Assert.That(plan.Assess(31, 33, 64).BedShortage, Is.EqualTo(1));
            Assert.That(plan.Assess(33, 31, 64).BedShortage, Is.EqualTo(1));
            var air = plan.Assess(12, 13, 24);
            Assert.That((air.BedShortage, air.ComfortMargin, air.AirMargin), Is.EqualTo((0, 7, -1)));
            Assert.That(air.IsComfortable, Is.False);
            Assert.That(plan.Assess(12, 12, 24).IsComfortable, Is.True);
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.Assess(-1, 0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.Assess(0, -1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.Assess(0, 0, -1));
        }

        [Test]
        public void OrdinaryDepthProvidesBasicsBeforeUpgradesWithoutChangingCrewCapacity()
        {
            var hull = new Bastion("Basic", 3, 1);
            var plan = HabitationPlan.Create(hull);
            var report = plan.Assess(4, 4, 8);
            Assert.That(report.HasGalley && report.HasWashroom, Is.True);
            Assert.That(report.HasLounge || report.HasUtility, Is.False);
            Assert.That(report.IsComfortable, Is.True);
            Assert.That(report.Beds, Is.EqualTo(8));
            Assert.That(hull.CalculateCrewCapacity().NominalSupportedPersonnel, Is.Zero);
            Assert.That(hull.ModuleCount, Is.Zero);

            var tiny = HabitationPlan.Create(new Bastion("Tiny", 2, 1)).Assess(1, 1, 8);
            Assert.That(tiny.HasWashroom, Is.False);
            Assert.That((tiny.Beds, tiny.BedShortage, tiny.ComfortCapacity), Is.EqualTo((8, 0, 0)));
            Assert.That(tiny.IsComfortable, Is.False);
        }

        [Test]
        public void DamageAndRepairAreLocalIdempotentAndDoNotAffectCombatOrPreviousReports()
        {
            var s = ShowcaseScenario.Create();
            var before = s.Quarters.OccupyingBrigadeIds.Single();
            var durability = s.Quarters.CurrentDurability;
            var plan = HabitationPlan.Create(s.Hull, true);
            var room = plan.RoomAt(s.Quarters.Position);
            var report = plan.Assess(9, 9, 24);
            Assert.That(plan.TryDamage(new GridPosition(4, 1)), Is.True);
            Assert.That(plan.TryDamage(room.Position), Is.False);
            Assert.That(plan.TryDamage(s.Shaft.Position), Is.False);
            Assert.That((room.InstalledBeds, room.Beds, room.RepairCost), Is.EqualTo((32, 0, 1)));
            Assert.That(room.RepairCost, Is.LessThan(s.Line.Definition.RepairWorkPhases));
            Assert.That(plan.TryRepair(room.Position, 0), Is.False);
            Assert.That(plan.Assess(9, 9, 24).Beds, Is.EqualTo(56));
            Assert.That(report.Beds, Is.EqualTo(88));
            Assert.That(plan.TryRepair(room.Position, 1), Is.True);
            Assert.That(plan.TryRepair(room.Position), Is.False);
            Assert.That((room.Beds, room.RepairCost), Is.EqualTo((32, 0)));
            Assert.That(plan.RoomAt(room.Position), Is.SameAs(room));
            s.Refresh();
            Assert.That(s.Quarters.CurrentDurability, Is.EqualTo(durability));
            Assert.That(s.Quarters.OccupyingBrigadeIds.Single(), Is.EqualTo(before));
            Assert.That(s.Hull.CalculateCrewRosterSummary().TotalPersonnel, Is.EqualTo(18));
            Assert.That(s.Hull.CalculateCrewCapacity().NominalSupportedPersonnel, Is.EqualTo(24));
            Assert.That(s.TravelPhases, Is.EqualTo(5));
        }

        [Test]
        public void DamageToAmenitiesRemovesOnlyBenefitsWhileLostBasicsPreventComfort()
        {
            var plan = HabitationPlan.Create(ShowcaseScenario.Create().Hull, true);
            foreach (var kind in new[] { HabitationKind.Lounge, HabitationKind.Utility, HabitationKind.Galley, HabitationKind.Washroom })
            {
                var cell = plan.Rooms.Single(room => room.Kind == kind).Position;
                Assert.That(plan.TryDamage(cell), Is.True);
                var report = plan.Assess(9, 9, 24);
                bool upgrade = kind == HabitationKind.Lounge || kind == HabitationKind.Utility;
                Assert.That(report.IsComfortable, Is.EqualTo(upgrade));
                Assert.That(report.RestBonus, Is.EqualTo(upgrade ? 1 : 0));
                Assert.That(report.BedShortage, Is.Zero);
                Assert.That(plan.TryRepair(cell), Is.True);
                Assert.That(plan.Assess(9, 9, 24).RestBonus, Is.EqualTo(2));
            }
        }

        [Test]
        public void ReopeningRestoresAddressedAssignmentsAcrossNewRuntimeIdsAndDetachedSnapshots()
        {
            var original = HabitationPlan.Create(ShowcaseScenario.Create().Hull, true);
            var saved = original.Capture();
            var hull = ShowcaseScenario.Create().Hull;
            Assert.That(HabitationPlan.Create(hull, true).Capture().Rooms, Is.EqualTo(saved.Rooms));

            // A valid older allocation kept these services in opposite positions.
            int galley = Array.FindIndex(saved.Rooms, r => r.Kind == HabitationKind.Galley);
            int wash = Array.FindIndex(saved.Rooms, r => r.Kind == HabitationKind.Washroom);
            saved.Rooms[galley].Kind = HabitationKind.Washroom;
            saved.Rooms[wash].Kind = HabitationKind.Galley;
            saved.Rooms[wash].Damaged = true;
            var reopened = HabitationPlan.Create(hull, true, saved);
            Assert.That(reopened.Capture().Rooms, Is.EqualTo(saved.Rooms));
            Assert.That(reopened.Assess(9, 9, 24).HasGalley, Is.False);
            Assert.That(original.Assess(9, 9, 24).HasGalley, Is.True);
            saved.Rooms[wash].Damaged = false;
            Assert.That(reopened.Assess(9, 9, 24).HasGalley, Is.False);

            var unsafeRestore = HabitationPlan.Create(hull, false, reopened.Capture());
            Assert.That(unsafeRestore.RoomAt(new GridPosition(1, 0)), Is.Null);
            Assert.That(unsafeRestore.RoomAt(new GridPosition(3, 1)), Is.Null);
            Assert.That(unsafeRestore.Rooms.Count, Is.EqualTo(3));
        }
    }
}
