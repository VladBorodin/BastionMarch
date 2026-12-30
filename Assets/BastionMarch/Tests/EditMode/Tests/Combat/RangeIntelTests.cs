using System;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class RangeIntelTests
    {
        private static readonly Guid EastId = Guid.Parse("1645da91-58ef-4bb3-9c4a-efd068973626");
        private static RangeIntel Strip(decimal east = 1400) => new RangeIntel(0, 1600, 200, east, eastId: EastId);
        private static RangeIntelInput Stay(decimal x) => new RangeIntelInput(x, false);
        private static RangeIntelInput Send(decimal x, decimal goal) => new RangeIntelInput(x, false, ScoutOrder.Send, goal);
        private static RangeIntelInput Recall(decimal x) => new RangeIntelInput(x, false, ScoutOrder.Recall);

        private static void Unknown(RangeIntelView view)
        {
            Assert.That(view.Visual || view.Heard || view.CanAim(0) || view.CanAim(1400), Is.False);
            Assert.That(view.MinX ?? view.MaxX ?? view.IdentifiedX, Is.Null);
            Assert.That(view.Snapshot.Contacts, Is.Empty);
            Assert.That(view.Snapshot.Areas, Is.Empty);
            Assert.That(view.Snapshot.CombatEvents, Is.Empty);
        }

        [Test]
        public void NoDisclosuresAtDeploymentOrInSilenceEvenWhenAHiddenPositionChanges()
        {
            var s = Strip();
            Unknown(s.West);
            Unknown(s.East);
            Assert.That(s.West.Tick, Is.Zero);
            Assert.That(s.West.Snapshot.ObserverSideId, Is.Not.EqualTo(s.East.Snapshot.ObserverSideId));
            Assert.That(s.Advance(1, Stay(250), Stay(1160)), Is.True);
            Unknown(s.West);
            Unknown(s.East);
            Assert.That(s.West.Patrol, Is.EqualTo(ScoutStatus.Ready));
            Assert.That(s.East.EnemyPatrolX, Is.Null);
        }

        [Test]
        public void LoudLaunchDisclosesOnlyAWorldSectorAndOneReportPerTick()
        {
            var s = Strip(1330);
            var shot = new RangeIntelInput(1330, true);
            Assert.That(s.Advance(1, Stay(200), shot), Is.True);
            Unknown(s.East);
            var first = s.West;
            Assert.That(first.Heard, Is.True);
            Assert.That(first.IdentifiedX, Is.Null);
            Assert.That(first.MinX, Is.EqualTo(1120m));
            Assert.That(first.MaxX, Is.EqualTo(1360m));
            Assert.That(first.CanAim(1120) && first.CanAim(1360), Is.True);
            Assert.That(first.CanAim(1119) || first.CanAim(1361), Is.False);
            var area = first.Snapshot.Areas[0];
            Assert.That(area.Source, Is.EqualTo(BattleIntelAreaSource.Acoustic));
            Assert.That(area.AreaId, Is.Not.EqualTo(EastId));
            var sounded = first.Snapshot.CombatEvents[0];
            Assert.That(sounded.Location.Point, Is.Null);
            Assert.That(sounded.Location.Area, Is.EqualTo(area.Bounds));
            Assert.That(sounded.Kind, Is.EqualTo(BattleIntelCombatEventKind.LaunchObserved));
            Assert.That(sounded.Source, Is.EqualTo(BattleIntelCombatSource.Acoustic));
            var aim = BattleAimTarget.AtParticipant(EastId, new BattlePosition(24, 4));
            Assert.That(first.Snapshot.Estimate(aim).Status, Is.EqualTo(BattleIntelAimStatus.UnknownContact));
            Assert.That(first.Snapshot.Estimate(BattleAimTarget.AtWorldArea(area.Bounds)).Status,
                Is.EqualTo(BattleIntelAimStatus.WorldIntent));

            Assert.That(s.Advance(1, Stay(200), shot), Is.False);
            Assert.That(s.West, Is.SameAs(first));
            Assert.That(s.Advance(2, Stay(200), shot), Is.True);
            Assert.That(s.West.MinX, Is.EqualTo(1240m));
            Assert.That(s.West.MaxX, Is.EqualTo(1360m));
            Assert.That(s.West.Snapshot.Areas[0].AreaId, Is.EqualTo(area.AreaId));
            Assert.That(s.West.Snapshot.CombatEvents.Count, Is.EqualTo(1));
            Assert.That(s.West.Snapshot.CombatEvents[0].EventId, Is.Not.EqualTo(sounded.EventId));
            Assert.That(s.Advance(3, Stay(200), shot), Is.True);
            Assert.That(s.West.MaxX - s.West.MinX, Is.EqualTo(120m));
            Assert.That(first.MaxX - first.MinX, Is.EqualTo(240m));
        }

        [Test]
        public void MirroredEdgeReportsAreFullBinsAndSilentMovementCannotDragMemory()
        {
            var a = new RangeIntel(0, 1600, 110, 1490);
            var b = new RangeIntel(0, 1600, 190, 1410);
            Assert.That(a.Advance(1, new RangeIntelInput(110, true), new RangeIntelInput(1490, true)), Is.True);
            Assert.That(b.Advance(1, new RangeIntelInput(190, true), new RangeIntelInput(1410, true)), Is.True);
            Assert.That(a.East.MinX, Is.EqualTo(0m));
            Assert.That(a.East.MaxX, Is.EqualTo(240m));
            Assert.That(a.West.MinX, Is.EqualTo(1360m));
            Assert.That(a.West.MaxX, Is.EqualTo(1600m));
            Assert.That(a.West.Snapshot.CombatEvents[0].Location.Area,
                Is.EqualTo(b.West.Snapshot.CombatEvents[0].Location.Area));
            Assert.That(a.West.Snapshot.CombatEvents[0].EventId, Is.EqualTo(b.West.Snapshot.CombatEvents[0].EventId));
            Assert.That(a.West.Snapshot.CombatEvents[0].EventId, Is.Not.EqualTo(a.East.Snapshot.CombatEvents[0].EventId));
            for (int tick = 2; tick <= 7; tick++)
            {
                Assert.That(a.Advance(tick, Stay(110), Stay(1490)), Is.True);
                Assert.That(b.Advance(tick, Stay(370), Stay(1160)), Is.True);
                Assert.That(a.West.Snapshot.Areas[0].Bounds, Is.EqualTo(b.West.Snapshot.Areas[0].Bounds));
                Assert.That(a.East.Snapshot.Areas[0].Bounds, Is.EqualTo(b.East.Snapshot.Areas[0].Bounds));
                Assert.That(a.West.Heard, Is.False);
                Assert.That(a.West.Age, Is.EqualTo(tick - 1));
                Assert.That(a.West.MinX, Is.EqualTo(1360m - 10m * (tick - 1)));
                Assert.That(a.West.MaxX, Is.EqualTo(1600m));
                Assert.That(a.West.Snapshot.Areas[0].ObservedActionPhase, Is.EqualTo(1));
            }
            Assert.That(b.Advance(8, Stay(370), new RangeIntelInput(1160, true)), Is.True);
            Assert.That(b.West.MaxX - b.West.MinX, Is.EqualTo(240m));
            Assert.That(b.West.CanAim(1160), Is.True);
            Assert.That(b.West.Age, Is.Zero);
        }

        [Test]
        public void PatrolReachesSightAtTheBoundaryAndLosesLocalAimOnRecall()
        {
            var s = Strip(1280);
            var aim = BattleAimTarget.AtParticipant(EastId, new BattlePosition(24, 4));
            for (int tick = 1; tick <= 9; tick++)
            {
                Assert.That(s.Advance(tick, tick == 1 ? Send(200, 1280) : Stay(200), Stay(1280)), Is.True);
                Unknown(s.West);
                Assert.That(s.West.PatrolX, Is.EqualTo(200m + tick * 95m));
                Assert.That(s.East.EnemyPatrolX, Is.Null);
            }
            Assert.That(s.Advance(10, Stay(200), Stay(1280)), Is.True);
            var seen = s.West;
            Assert.That(seen.IdentifiedX, Is.EqualTo(1280m));
            Assert.That(seen.MinX, Is.EqualTo(1256m));
            Assert.That(seen.MaxX, Is.EqualTo(1304m));
            Assert.That(seen.Snapshot.Areas, Is.Empty);
            var estimate = seen.Snapshot.Estimate(aim);
            Assert.That(estimate.Status, Is.EqualTo(BattleIntelAimStatus.CurrentObservation));
            Assert.That(estimate.BattlePoint, Is.EqualTo(new BattlePosition(1280, 6.16m)));
            Assert.That(s.East.EnemyPatrolX, Is.EqualTo(1150m));
            Unknown(s.East);
            Assert.That(s.Advance(11, Recall(200), Stay(1280), turn: 2, phase: 1), Is.True);
            Assert.That(s.West.IdentifiedX, Is.Null);
            Assert.That(s.West.MinX, Is.EqualTo(1246m));
            Assert.That(s.West.MaxX, Is.EqualTo(1314m));
            Assert.That(s.West.Snapshot.Estimate(aim).Status, Is.EqualTo(BattleIntelAimStatus.UnknownContact));
            var memory = s.West.Snapshot.Areas[0];
            Assert.That(memory.Source, Is.EqualTo(BattleIntelAreaSource.Visual));
            Assert.That(memory.ObservedTurnNumber, Is.EqualTo(1));
            Assert.That(memory.ObservedActionPhase, Is.EqualTo(10));
            Assert.That(s.East.EnemyPatrolX, Is.Null);
            Assert.That(seen.Visual, Is.True);
        }

        [Test]
        public void RedirectingOnTheRoadAndOnReturnCannotTeleportOrCreateAnotherPatrol()
        {
            var s = Strip();
            Assert.That(s.Advance(1, Send(200, 700), Stay(1400)), Is.True);
            Assert.That(s.West.PatrolX, Is.EqualTo(295m));
            Assert.That(s.West.CanSend && s.West.CanRecall, Is.True);
            Assert.That(s.Advance(2, Stay(200), Stay(1400)), Is.True);
            Assert.That(s.West.PatrolX, Is.EqualTo(390m));
            Assert.That(s.Advance(3, Send(200, 350), Stay(1400)), Is.True);
            Assert.That(s.West.Patrol, Is.EqualTo(ScoutStatus.Watching));
            Assert.That(s.West.PatrolX, Is.EqualTo(350m));
            Assert.That(s.Advance(4, Recall(200), Stay(1400)), Is.True);
            Assert.That(s.West.Patrol, Is.EqualTo(ScoutStatus.Returning));
            Assert.That(s.West.CanRecall, Is.False);
            Assert.That(s.West.PatrolX, Is.EqualTo(255m));
            Assert.That(s.Advance(5, Send(200, 600), Stay(1400)), Is.True);
            Assert.That(s.West.PatrolX, Is.EqualTo(350m));
            Assert.That(s.West.Destination, Is.EqualTo(600m));
            Assert.That(s.Advance(6, Recall(200), Stay(1400)), Is.True);
            Assert.That(s.Advance(7, Stay(200), Stay(1400)), Is.True);
            Assert.That(s.West.Patrol, Is.EqualTo(ScoutStatus.Ready));
            Assert.That(s.West.PatrolX ?? s.West.Destination, Is.Null);
        }

        [Test]
        public void PassingPatrolsCanSeeOneAnotherWithoutLocatingTheOpposingBattery()
        {
            var s = Strip();
            Assert.That(s.Advance(1, Send(200, 800), Send(1400, 800)), Is.True);
            for (int tick = 2; tick <= 5; tick++)
                Assert.That(s.Advance(tick, Stay(200), Stay(1400)), Is.True);
            Assert.That(s.West.EnemyPatrolX ?? s.East.EnemyPatrolX, Is.Null);
            Assert.That(s.Advance(6, Stay(200), Stay(1400)), Is.True);
            Assert.That(s.West.EnemyPatrolX, Is.EqualTo(830m));
            Assert.That(s.East.EnemyPatrolX, Is.EqualTo(770m));
            Unknown(s.West);
            Unknown(s.East);
            Assert.That(s.Advance(7, Stay(200), Stay(1400)), Is.True);
            Assert.That(s.West.EnemyPatrolX, Is.EqualTo(800m));
            Assert.That(s.Advance(8, Recall(200), Recall(1400)), Is.True);
            Assert.That(s.West.EnemyPatrolX ?? s.East.EnemyPatrolX, Is.Null);
        }

        [Test]
        public void BlastsApplyAfterMovementBeforeObservationsAndReserveUsesAcceptedTicksOnly()
        {
            var s = Strip(1280);
            Assert.That(s.Advance(1, Send(200, 1280), Stay(1280), new[] { 276.99m }), Is.True);
            for (int tick = 2; tick <= 9; tick++)
                Assert.That(s.Advance(tick, Stay(200), Stay(1280)), Is.True);
            Assert.That(s.Advance(10, Stay(200), Stay(1280), new[] { 1168m }), Is.True);
            Unknown(s.West);
            Assert.That(s.East.EnemyPatrolX, Is.Null);
            Assert.That(s.West.Patrol, Is.EqualTo(ScoutStatus.Lost));
            Assert.That(s.West.PatrolX ?? s.West.Destination, Is.Null);
            Assert.That(s.West.ReserveIn, Is.EqualTo(4));
            for (int tick = 11; tick <= 14; tick++)
            {
                Assert.That(s.West.CanSend || s.West.CanRecall, Is.False);
                Assert.That(s.Advance(tick - 1, Send(200, 1280), Stay(1280)), Is.False);
                Assert.That(s.Advance(tick, Send(200, 1280), Stay(1280)), Is.True);
                Assert.That(s.West.PatrolX, Is.Null);
                Assert.That(s.West.ReserveIn, Is.EqualTo(14 - tick));
            }
            Assert.That(s.West.CanSend, Is.True);
            Assert.That(s.Advance(15, Send(200, 1280), Stay(1280)), Is.True);
            Assert.That(s.West.PatrolX, Is.EqualTo(295m));
        }

        [Test]
        public void ASharedBlastRemovesBothSquadsRegardlessOfWhoFired()
        {
            var s = Strip();
            Assert.That(s.Advance(1, Send(200, 800), Send(1400, 800)), Is.True);
            for (int tick = 2; tick <= 7; tick++)
                Assert.That(s.Advance(tick, Stay(200), Stay(1400)), Is.True);
            Assert.That(s.Advance(8, Stay(200), Stay(1400), new[] { 800m }), Is.True);
            Assert.That(s.West.Patrol, Is.EqualTo(ScoutStatus.Lost));
            Assert.That(s.East.Patrol, Is.EqualTo(ScoutStatus.Lost));
            Assert.That(s.West.EnemyPatrolX ?? s.East.EnemyPatrolX, Is.Null);
        }

        [Test]
        public void InvalidCommandsGapsAndRepeatedOrStalePhasesCannotPublishPartialResults()
        {
            var s = Strip();
            Assert.That(s.Advance(1, Send(200, 0), Send(1400, 1600)), Is.True);
            var west = s.West;
            var east = s.East;
            var a = new RangeIntelInput(200, true);
            var b = new RangeIntelInput(1400, true);
            Assert.That(s.Advance(3, a, b), Is.False);
            Assert.That(s.Advance(2, a, b, turn: 1, phase: 1), Is.False);
            Assert.That(s.Advance(2, a, b, turn: 3, phase: 1), Is.False);
            Assert.That(s.Advance(2, a, b, turn: 2, phase: 2), Is.False);
            Assert.That(s.Advance(2, a, Send(1400, -0.01m)), Is.False);
            Assert.That(s.Advance(2, Send(200, 1601), b), Is.False);
            Assert.That(s.Advance(2, a, new RangeIntelInput(1400, true, (ScoutOrder)99)), Is.False);
            Assert.That(s.Advance(2, a, Stay(decimal.MinValue)), Is.False);
            Assert.That(s.Advance(2, Stay(1370), b), Is.False);
            Assert.That(s.West, Is.SameAs(west));
            Assert.That(s.East, Is.SameAs(east));
            Assert.That(s.Advance(2, a, b, turn: 2, phase: 1), Is.True);
            Assert.That(s.West.Snapshot.TurnNumber, Is.EqualTo(2));
            Assert.That(s.East.Snapshot.ActionPhase, Is.EqualTo(1));
            Assert.That(s.West.Snapshot.CombatEvents[0].ObservedTurnNumber, Is.EqualTo(2));
            Assert.That(s.Advance(3, a, b, turn: 2, phase: 2), Is.True);
            Assert.That(s.West.PatrolX, Is.EqualTo(0m));
            Assert.That(s.East.PatrolX, Is.EqualTo(1600m));
        }

        [Test]
        public void DirectSightPublishesOnlyTheOutlineEvenDuringALoudLaunch()
        {
            var s = Strip(330);
            Assert.That(s.Advance(1, Stay(200), new RangeIntelInput(330, true)), Is.True);
            Assert.That(s.West.Visual && s.West.Heard && s.East.Visual, Is.True);
            Assert.That(s.East.Heard, Is.False);
            Assert.That(s.West.Snapshot.Structures, Is.Empty);
            Assert.That(s.West.Snapshot.CombatEvents[0].Location.Point, Is.Null);
            Assert.That(s.West.Snapshot.Contacts[0].ObservedGeometry.Facing, Is.EqualTo(BattleFacing.Left));
            Assert.That(s.East.Snapshot.Contacts[0].ObservedGeometry.Facing, Is.EqualTo(BattleFacing.Right));
            Assert.That(s.Advance(2, Stay(200), Stay(330.01m)), Is.True);
            Assert.That(s.West.Visual || s.East.Visual, Is.False);
        }
    }
}
