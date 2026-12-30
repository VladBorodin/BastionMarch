using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class ShowcaseHabitationTests
    {
        [Test]
        public void WatchesSplitPeopleIncludingOddRosterAndAlarmClearsAllRestWithoutMovingCrews()
        {
            var s = ShowcaseScenario.Create();
            var plan = s.Habitation;
            var crews = s.Hull.Modules.SelectMany(m => m.OccupyingBrigadeIds.Select(id => (m.Id, id))).ToArray();
            Assert.That((s.WatchIndex, s.Resting, s.LivingConditions.Personnel), Is.EqualTo((0, 9, 18)));
            Assert.That(s.Hull.TryAddBrigade(new Brigade(7, BrigadeType.Logistics, 3, 3)), Is.True);
            Assert.That((s.Resting, s.LivingConditions.Personnel), Is.EqualTo((10, 21)));
            s.ChangeWatch();
            Assert.That((s.WatchIndex, s.Resting), Is.EqualTo((1, 11)));
            s.SetAlarm(true);
            s.ChangeWatch();
            s.Refresh();
            Assert.That((s.WatchIndex, s.Resting, s.LivingConditions.Personnel), Is.EqualTo((1, 0, 21)));
            s.SetAlarm(false);
            Assert.That(s.Resting, Is.EqualTo(11));
            Assert.That(s.Habitation, Is.SameAs(plan));
            Assert.That(s.Hull.Modules.SelectMany(m => m.OccupyingBrigadeIds.Select(id => (m.Id, id))),
                Is.EquivalentTo(crews));
            Assert.That(s.Journal, Is.Empty);
        }

        [Test]
        public void OneHitRaisesAlarmAndLogsTheRoomOriginOnlyOnceUntilRepair()
        {
            var s = ShowcaseScenario.Create();
            var origin = s.Quarters.Position;
            var end = new GridPosition(origin.X + 1, origin.Deck);
            var occupants = s.Quarters.OccupyingBrigadeIds.ToArray();
            var durability = s.Quarters.CurrentDurability;
            Assert.That(s.TryLivingHit(s.Shaft.Position), Is.False);
            Assert.That(s.Alarm, Is.False);
            Assert.That(s.TryLivingHit(end), Is.True);
            Assert.That(s.Alarm, Is.True);
            Assert.That(s.Resting, Is.Zero);
            Assert.That(s.Habitation.RoomAt(origin).Damaged, Is.True);
            Assert.That(s.LivingConditions.Beds, Is.EqualTo(56));
            Assert.That(s.TryLivingHit(origin), Is.False);
            Assert.That(s.TryLivingRepair(end, 0), Is.False);
            s.Refresh();
            var hit = s.Journal.Single();
            Assert.That((hit.Position, hit.Kind, hit.Damaged), Is.EqualTo((origin, HabitationKind.Bunks, true)));
            Assert.That(s.TryLivingRepair(end, 1), Is.True);
            Assert.That(s.TryLivingRepair(origin, 1), Is.False);
            Assert.That(s.Journal.Count, Is.EqualTo(2));
            var repair = s.Journal.Last();
            Assert.That((repair.Position, repair.Kind, repair.Damaged), Is.EqualTo((origin, hit.Kind, false)));
            Assert.That(s.Journal.First().Damaged, Is.True);
            Assert.That(s.LivingConditions.Beds, Is.EqualTo(88));
            Assert.That(s.Quarters.OccupyingBrigadeIds, Is.EquivalentTo(occupants));
            Assert.That(s.Quarters.CurrentDurability, Is.EqualTo(durability));
            Assert.That(s.Hull.CalculateCrewRosterSummary().TotalPersonnel, Is.EqualTo(18));
        }

        [Test]
        public void RefitPreservesTheLoadedGunBlockedLadderUnrelatedDamageAndBrigadesBothWays()
        {
            var s = ShowcaseScenario.Create();
            var beamCrew = s.UpperQuarters.OccupyingBrigadeIds.Single();
            var brigadeIds = s.Hull.Brigades.Select(b => b.Id).ToArray();
            var hull = s.Hull;
            var engine = s.Generator;
            var galley = s.Habitation.Rooms.Single(r => r.Kind == HabitationKind.Galley).Position;
            s.SetLadderBlocked(true);
            Assert.That(s.TryFeed(), Is.True);
            Assert.That(s.TryLivingHit(galley), Is.True);
            s.SetAlarm(false);
            s.ChangeWatch();

            foreach (bool upper in new[] { false, true })
            {
                Assert.That(s.TryRefitQuarters(), Is.True);
                Assert.That(s.Hull, Is.SameAs(hull));
                Assert.That(s.Generator, Is.SameAs(engine));
                Assert.That(s.UpperQuarters != null, Is.EqualTo(upper));
                Assert.That((s.UpperQuarters ?? s.Quarters).OccupyingBrigadeIds, Does.Contain(beamCrew));
                Assert.That(s.Hull.Brigades.Select(b => b.Id), Is.EquivalentTo(brigadeIds));
                Assert.That(s.Hull.CalculateCrewRosterSummary().TotalPersonnel, Is.EqualTo(18));
                Assert.That((s.LivingConditions.Beds, s.LivingConditions.AirCapacity), Is.EqualTo((upper ? 88 : 72, 24)));
                Assert.That(s.LivingConditions.HasGalley, Is.False);
                Assert.That(s.Habitation.RoomAt(galley).Damaged, Is.True);
                Assert.That((s.WatchIndex, s.Resting, s.Journal.Count), Is.EqualTo((1, 9, 1)));
                Assert.That((s.LadderBlocked, s.StoreDoorOpen, s.HasCrewRoute), Is.EqualTo((true, false, false)));
                Assert.That((s.FeedCompleted, s.LoadedRounds, s.StoredPackages), Is.EqualTo((true, 8, 1)));
                Assert.That(s.TryFeed(), Is.False);
            }
            s.SetLadderBlocked(false);
            Assert.That(s.TravelPhases, Is.EqualTo(5));
        }

        [Test]
        public void AlarmAndDamagedFittingsBlockRefittingInBothDirections()
        {
            var s = ShowcaseScenario.Create();
            var end = new GridPosition(4, 2);
            foreach (bool upper in new[] { true, false })
            {
                var plan = s.Habitation;
                Assert.That(s.UpperQuarters != null, Is.EqualTo(upper));
                s.SetAlarm(true);
                Assert.That(s.TryRefitQuarters(), Is.False);
                Assert.That(s.TryLivingHit(end), Is.True);
                s.SetAlarm(false);
                Assert.That(s.CanRefitQuarters, Is.False);
                Assert.That(s.TryRefitQuarters(), Is.False);
                Assert.That(s.Habitation, Is.SameAs(plan));
                Assert.That(s.Habitation.RoomAt(end).Damaged, Is.True);
                Assert.That(s.TryLivingRepair(end, 1), Is.True);
                Assert.That(s.TryRefitQuarters(), Is.True);
            }
        }

        [Test]
        public void OpeningAnIndependentCopyRestoresBothLayoutsWatchAlarmAndDamageWithoutReplayingHits()
        {
            var s = ShowcaseScenario.Create();
            s.ChangeWatch();
            foreach (bool upper in new[] { true, false })
            {
                if (!upper)
                    Assert.That(s.TryRefitQuarters(), Is.True);
                var room = s.Habitation.Rooms.Single(r => r.Kind == HabitationKind.Washroom);
                Assert.That(s.TryLivingHit(room.Position), Is.True);
                var saved = s.CaptureLiving();
                Assert.That(s.TryLivingRepair(room.Position, 1), Is.True);
                s.SetAlarm(false);
                Assert.That(ShowcaseScenario.TryOpenLiving(saved, out var copy), Is.True);
                Assert.That(copy.Hull.Id, Is.Not.EqualTo(s.Hull.Id));
                Assert.That(copy.UpperQuarters != null, Is.EqualTo(upper));
                Assert.That(copy.Habitation.Capture().Rooms, Is.EqualTo(saved.Plan.Rooms));
                Assert.That((copy.Alarm, copy.WatchIndex, copy.Resting), Is.EqualTo((true, 1, 0)));
                Assert.That(copy.LivingConditions.HasWashroom, Is.False);
                Assert.That(copy.LivingConditions.ComfortCapacity, Is.Zero);
                Assert.That(copy.TryLivingHit(room.Position), Is.False);
                Assert.That(copy.Journal, Is.Empty);
                copy.SetAlarm(false);
                Assert.That(copy.Resting, Is.EqualTo(9));
                Assert.That(s.LivingConditions.HasWashroom, Is.True);
            }
        }

        [Test]
        public void IncompleteIncompatibleOrForgedPlansCannotReplaceTheDrill()
        {
            var s = ShowcaseScenario.Create();
            var original = s.Habitation;
            void Reject(ShowcaseLivingRecord record)
            {
                Assert.That(ShowcaseScenario.TryOpenLiving(record, out var copy), Is.False);
                Assert.That(copy, Is.Null);
            }

            Reject(null);
            Reject(new ShowcaseLivingRecord());
            var saved = s.CaptureLiving();
            saved.Plan.Version++;
            Reject(saved);
            saved = s.CaptureLiving();
            saved.Plan.Rooms = null;
            Reject(saved);
            saved = s.CaptureLiving();
            saved.Plan.Rooms = saved.Plan.Rooms.Skip(1).ToArray();
            Reject(saved);
            saved = s.CaptureLiving();
            saved.Plan.Rooms[1] = saved.Plan.Rooms[0];
            Reject(saved);
            saved = s.CaptureLiving();
            saved.Plan.Rooms[0].Kind = (HabitationKind)999;
            Reject(saved);
            saved = s.CaptureLiving();
            saved.Plan.Rooms[0].X = s.Shaft.Position.X;
            Reject(saved);
            saved = s.CaptureLiving();
            saved.UpperQuarters = false;
            Reject(saved);
            saved = s.CaptureLiving();
            int galley = Array.FindIndex(saved.Plan.Rooms, r => r.Kind == HabitationKind.Galley);
            int bunk = Array.FindIndex(saved.Plan.Rooms, r => !r.Dedicated && r.Kind == HabitationKind.Bunks);
            saved.Plan.Rooms[galley].Kind = HabitationKind.Bunks;
            saved.Plan.Rooms[bunk].Kind = HabitationKind.Galley;
            Reject(saved);
            Assert.That(s.Habitation, Is.SameAs(original));
            Assert.That(s.LivingConditions.Beds, Is.EqualTo(88));
        }

        [Test]
        public void BlackoutRemovesAirSupportWithoutDestroyingBunksOrUnstaffingBrigades()
        {
            var s = ShowcaseScenario.Create();
            s.SetGeneratorOnline(false);
            var off = s.LivingConditions;
            Assert.That((off.Beds, off.Personnel, off.AirCapacity, off.SupportedCapacity, off.RestBonus),
                Is.EqualTo((88, 18, 0, 0, 0)));
            Assert.That(s.Hull.CalculateCrewCapacity().VentilationPersonnelCapacity, Is.EqualTo(24));
            s.SetGeneratorOnline(true);
            var on = s.LivingConditions;
            Assert.That((on.AirCapacity, on.SupportedCapacity, on.RestBonus), Is.EqualTo((24, 24, 2)));
        }

        [Test]
        public void TrainingControlsCannotOperateDuringARealTurnSession()
        {
            var s = ShowcaseScenario.Create();
            _ = new BastionTurnSession(s.Hull, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.Throws<InvalidOperationException>(() => s.ChangeWatch());
            Assert.Throws<InvalidOperationException>(() => s.SetAlarm(true));
            Assert.Throws<InvalidOperationException>(() => s.TryLivingHit(s.Quarters.Position));
            Assert.Throws<InvalidOperationException>(() => s.TryLivingRepair(s.Quarters.Position, 1));
            Assert.Throws<InvalidOperationException>(() => s.TryRefitQuarters());
            Assert.That(s.Journal, Is.Empty);
            Assert.That(s.Alarm, Is.False);
        }
    }
}
