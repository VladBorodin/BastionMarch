using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class EngineerMissionTests
    {
        private static RangeIntel Field() => new RangeIntel(0, 3600, 1710, 1890, crossing: true);

        private static RangeIntelInput Send(EngineerMission mission, decimal goal = 2100) =>
            new RangeIntelInput(1710, false, ScoutOrder.Send, goal, mission: mission);

        private static void Tick(RangeIntel range, RangeIntelInput? west = null, RangeIntelInput? east = null,
            decimal[] blasts = null)
        {
            Assert.That(range.Advance(range.West.Tick + 1, west ?? new RangeIntelInput(1710, false),
                east ?? new RangeIntelInput(1890, false), blasts), Is.True);
        }

        [Test]
        public void LegacyScoutAndBridgeLayerRetainTheirSpeedsAndThreePhaseContract()
        {
            var r = new RangeIntel(0, 3600, 1500, 2100, crossing: true);
            Assert.That(r.Advance(1, new RangeIntelInput(1500, false, ScoutOrder.Send, 2100, engineers: true),
                new RangeIntelInput(2100, false, ScoutOrder.Send, 1500)), Is.True);
            Assert.That(r.West.PatrolX, Is.EqualTo(1595m));
            Assert.That(r.East.PatrolX, Is.EqualTo(2005m));
            Assert.That(r.West.Mission, Is.EqualTo(EngineerMission.BridgeLayer));
            Assert.That(r.East.Mission, Is.EqualTo(EngineerMission.Scout));
            Assert.That(r.West.BuildPhases, Is.EqualTo(3));
            Assert.That(r.East.BuildPhases, Is.Zero);
            Assert.That(r.West.Engineers && !r.East.Engineers, Is.True);
        }

        [Test]
        public void FootCrewRequiresSixStationaryWorkPhasesThenWalksAcrossTheDeck()
        {
            var r = Field();
            Tick(r, Send(EngineerMission.Foot));
            Assert.That(r.West.PatrolX, Is.EqualTo(1713m));
            Assert.That(r.West.BuildPhases, Is.EqualTo(6));
            for (int i = 2; i <= 24; i++)
            {
                Tick(r);
                Assert.That(r.West.PatrolX, Is.EqualTo(1710m + 3m * i));
                Assert.That(r.West.BuildWork, Is.Zero);
            }
            Assert.That(r.West.PatrolX, Is.EqualTo(1782m));
            Tick(r);
            Assert.That(r.West.BuildWork, Is.Zero);
            Assert.That(r.West.WaitingAtGap, Is.True);
            for (int i = 1; i <= 6; i++)
            {
                Tick(r);
                Assert.That(r.West.PatrolX, Is.EqualTo(1783m));
                Assert.That(r.West.BuildWork, Is.EqualTo(i));
                Assert.That(r.West.BridgeWork, Is.EqualTo(i / 2));
                Assert.That(r.West.BridgeKnown, Is.EqualTo(i == 6));
                Assert.That(r.West.Dismounted, Is.False);
            }
            for (int i = 1; i <= 8; i++) Tick(r);
            Assert.That(r.West.PatrolX, Is.EqualTo(1807m));
            for (int i = 1; i <= 8; i++) Tick(r);
            Assert.That(r.West.PatrolX, Is.EqualTo(1831m));
            Tick(r, new RangeIntelInput(1705, false, ScoutOrder.Recall));
            Assert.That(r.West.PatrolX, Is.EqualTo(1828m));
            for (int i = 1; i <= 6; i++) Tick(r, new RangeIntelInput(1705 - 2 * i, false));
            Assert.That(r.West.Destination, Is.EqualTo(1693m));
            for (int i = 0; i < 38; i++) Tick(r, new RangeIntelInput(1693, false));
            Assert.That(r.West.PatrolX, Is.EqualTo(1696m));
            Tick(r, new RangeIntelInput(1693, false));
            Assert.That(r.West.Patrol, Is.EqualTo(ScoutStatus.Ready));
            Assert.That(r.West.Engineers, Is.False);
            Assert.That(r.West.BridgeKnown, Is.True);
        }

        [Test]
        public void CarrierDismountsBuildsAndBoardsInSeparatePhases()
        {
            var r = Field();
            Tick(r, Send(EngineerMission.Carrier));
            Assert.That(r.West.PatrolX, Is.EqualTo(1783m));
            Assert.That(r.West.Dismounted, Is.False);
            Tick(r);
            Assert.That(r.West.Dismounted, Is.True);
            Assert.That(r.West.BuildWork, Is.Zero);
            for (int i = 1; i <= 6; i++)
            {
                Tick(r);
                Assert.That(r.West.Dismounted, Is.True);
                Assert.That(r.West.BuildWork, Is.EqualTo(i));
                Assert.That(r.West.PatrolX, Is.EqualTo(1783m));
                Assert.That(r.West.BridgeKnown, Is.EqualTo(i == 6));
            }
            Assert.That(r.West.WaitingAtGap, Is.False);
            Tick(r);
            Assert.That(r.West.Dismounted, Is.False);
            Assert.That(r.West.PatrolX, Is.EqualTo(1783m));
            Tick(r);
            Assert.That(r.West.PatrolX, Is.EqualTo(1858m));
            Tick(r, new RangeIntelInput(1710, false, ScoutOrder.Recall));
            Assert.That(r.West.PatrolX, Is.EqualTo(1783m));
            Assert.That(r.West.Dismounted, Is.False);
            Tick(r);
            Assert.That(r.West.Patrol, Is.EqualTo(ScoutStatus.Ready));
            Tick(r, Send(EngineerMission.Carrier));
            Assert.That(r.West.PatrolX, Is.EqualTo(1785m));
            Assert.That(r.West.Dismounted, Is.False);
        }

        [Test]
        public void CarrierRecallRetractsTheSpanAndBoardsBeforeFollowingTheMovingBattery()
        {
            var r = Field();
            Tick(r, Send(EngineerMission.Carrier));
            for (int i = 0; i < 5; i++) Tick(r);
            Assert.That(r.West.BuildWork, Is.EqualTo(4));
            Tick(r, new RangeIntelInput(1700, false, ScoutOrder.Recall));
            Assert.That(r.West.BridgeWork, Is.Zero);
            Assert.That(r.West.PatrolX, Is.EqualTo(1783m));
            Assert.That(r.West.Dismounted, Is.False);
            Assert.That(r.West.Patrol, Is.EqualTo(ScoutStatus.Returning));
            Tick(r, new RangeIntelInput(1696, false));
            Assert.That(r.West.PatrolX, Is.EqualTo(1708m));
            Assert.That(r.West.Destination, Is.EqualTo(1696m));
            Tick(r, new RangeIntelInput(1690, false));
            Assert.That(r.West.Patrol, Is.EqualTo(ScoutStatus.Ready));
            Assert.That(r.West.BridgeKnown, Is.False);
        }

        [Test]
        public void RetaskingCannotSwapPersonnelOrEquipmentInTransitOrDuringConstruction()
        {
            var r = Field();
            Tick(r, Send(EngineerMission.Foot));
            Tick(r, Send(EngineerMission.Carrier));
            Assert.That(r.West.Mission, Is.EqualTo(EngineerMission.Foot));
            Assert.That(r.West.PatrolX, Is.EqualTo(1716m));
            for (int i = 0; i < 26; i++) Tick(r, Send(EngineerMission.BridgeLayer));
            Assert.That(r.West.BuildWork, Is.EqualTo(3));
            Assert.That(r.West.BridgeKnown, Is.False);
            Tick(r, Send(EngineerMission.Carrier, 1650));
            Assert.That(r.West.BuildWork, Is.Zero);
            Assert.That(r.West.PatrolX, Is.EqualTo(1780m));
            Assert.That(r.West.Mission, Is.EqualTo(EngineerMission.Foot));
        }

        [Test]
        public void ASharedMachineBridgeDoesNotTeleportTheOtherCrewOrStackWork()
        {
            var r = Field();
            Tick(r, Send(EngineerMission.Carrier),
                new RangeIntelInput(1890, false, ScoutOrder.Send, 1500, mission: EngineerMission.BridgeLayer));
            for (int i = 0; i < 3; i++) Tick(r);
            Assert.That(r.East.BuildWork, Is.EqualTo(3));
            Assert.That(r.West.BuildWork, Is.EqualTo(2));
            Assert.That(r.West.BridgeKnown, Is.True);
            Tick(r);
            Assert.That(r.East.PatrolX, Is.EqualTo(1722m));
            Assert.That(r.West.Dismounted, Is.False);
            Assert.That(r.West.PatrolX, Is.EqualTo(1783m));
            Tick(r);
            Assert.That(r.West.PatrolX, Is.EqualTo(1858m));
        }

        [Test]
        public void CrewAndCarrierDetailsExpireWithVisualContactAndAreNotInAcousticReports()
        {
            var r = Field();
            Tick(r, new RangeIntelInput(1710, false, sight: 20),
                new RangeIntelInput(1890, true, ScoutOrder.Send, 1500, mission: EngineerMission.Carrier));
            Assert.That(r.West.Heard, Is.True);
            Assert.That(r.West.EnemyMission, Is.Null);
            Tick(r);
            var seen = r.West;
            Assert.That(seen.EnemyPatrolX, Is.EqualTo(1817m));
            Assert.That(seen.EnemyMission, Is.EqualTo(EngineerMission.Carrier));
            Assert.That(seen.EnemyDismounted, Is.True);
            Tick(r, new RangeIntelInput(1710, false, sight: 10));
            Assert.That(r.West.EnemyPatrolX, Is.Null);
            Assert.That(r.West.EnemyMission, Is.Null);
            Assert.That(r.West.EnemyDismounted, Is.False);
            Assert.That(r.West.BridgeWork, Is.Zero);
            Assert.That(seen.EnemyDismounted, Is.True);
        }

        [Test]
        public void ConfirmedDirectFireRemovesOnlyTheTargetEvenAtACoincidentCoordinate()
        {
            var r = Field();
            Tick(r, Send(EngineerMission.BridgeLayer, 1800),
                new RangeIntelInput(1890, false, ScoutOrder.Send, 1800, mission: EngineerMission.Foot));
            for (int i = 0; i < 29; i++) Tick(r);
            Assert.That(r.West.PatrolX, Is.EqualTo(1800m));
            Assert.That(r.East.PatrolX, Is.EqualTo(1800m));
            var hit = new RangeIntelInput(1890, false, ScoutOrder.Recall, patrolHit: true);
            Assert.That(r.Advance(r.West.Tick, new RangeIntelInput(1710, false), hit), Is.False);
            Assert.That(r.East.Patrol, Is.EqualTo(ScoutStatus.Watching));
            Tick(r, east: hit);
            Assert.That(r.East.Patrol, Is.EqualTo(ScoutStatus.Lost));
            Assert.That(r.West.PatrolX, Is.EqualTo(1800m));
            Assert.That(r.West.EnemyMission, Is.Null);
            Assert.That(r.East.ReserveIn, Is.EqualTo(4));
            for (int i = 0; i < 4; i++) Tick(r, east: hit);
            Assert.That(r.East.Patrol, Is.EqualTo(ScoutStatus.Ready));
            Tick(r, east: new RangeIntelInput(1890, false, ScoutOrder.Send, 1500, patrolHit: true));
            Assert.That(r.East.PatrolX, Is.EqualTo(1795m));
        }

        [Test]
        public void DirectFirePreventsTheLastWorkStepAndAnAreaBurstCanStillKillBothTeams()
        {
            var r = Field();
            Tick(r, Send(EngineerMission.Carrier));
            for (int i = 0; i < 6; i++) Tick(r);
            Assert.That(r.West.BuildWork, Is.EqualTo(5));
            Tick(r, new RangeIntelInput(1710, false, patrolHit: true));
            Assert.That(r.West.Patrol, Is.EqualTo(ScoutStatus.Lost));
            Assert.That(r.West.BridgeKnown || r.West.Dismounted, Is.False);

            var shared = Field();
            Tick(shared, Send(EngineerMission.Carrier),
                new RangeIntelInput(1890, false, ScoutOrder.Send, 1500, mission: EngineerMission.Carrier));
            Tick(shared, blasts: new[] { 1800m });
            Assert.That(shared.West.Patrol, Is.EqualTo(ScoutStatus.Lost));
            Assert.That(shared.East.Patrol, Is.EqualTo(ScoutStatus.Lost));
        }

        [Test]
        public void InvalidOutfitsCannotConsumeTimeOrEnableManualTeamsOnTheOldRange()
        {
            var legacy = new RangeIntel(0, 1600, 200, 1400);
            Assert.That(legacy.Advance(1, new RangeIntelInput(200, false, ScoutOrder.Send, 600,
                mission: EngineerMission.Foot), new RangeIntelInput(1400, false)), Is.False);
            Assert.That(legacy.West.Tick, Is.Zero);
            var r = Field();
            Assert.That(r.Advance(1, Send((EngineerMission)99), new RangeIntelInput(1890, false)), Is.False);
            Assert.That(r.West.Tick, Is.Zero);
        }
    }
}
