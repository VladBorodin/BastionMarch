using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class CrossingTests
    {
        private static RangeIntel Field(decimal west = 1500, decimal east = 2100) =>
            new RangeIntel(0, 3600, west, east, crossing: true);

        private static RangeIntelInput Send(decimal home, decimal destination, bool engineers = false) =>
            new RangeIntelInput(home, false, ScoutOrder.Send, destination, engineers: engineers);

        private static RangeIntelInput Hold(decimal home, decimal sight = RangeIntel.Sight, bool offline = false) =>
            new RangeIntelInput(home, false, radioOffline: offline, sight: sight);

        private static RangeIntelInput Recall(decimal home) => new RangeIntelInput(home, false, ScoutOrder.Recall);

        private static void Step(RangeIntel field, RangeIntelInput? west = null, RangeIntelInput? east = null,
            decimal[] blasts = null)
        {
            Assert.That(field.Advance(field.West.Tick + 1, west ?? Hold(1500), east ?? Hold(2100), blasts), Is.True);
        }

        private static void AtBanks(RangeIntel field)
        {
            Assert.That(field.West.PatrolX, Is.EqualTo(1783m));
            Assert.That(field.East.PatrolX, Is.EqualTo(1817m));
            Assert.That(field.West.Patrol, Is.EqualTo(ScoutStatus.Watching));
            Assert.That(field.East.Patrol, Is.EqualTo(ScoutStatus.Watching));
        }

        [Test]
        public void OrdinaryPatrolsStopAtBothBanksAndCannotGainEquipmentInTheField()
        {
            var field = Field();
            Step(field, Send(1500, 2500), Send(2100, 1100));
            Step(field);
            Assert.That(field.West.PatrolX, Is.EqualTo(1690m));
            Assert.That(field.East.PatrolX, Is.EqualTo(1910m));
            Step(field);
            AtBanks(field);
            Assert.That(field.West.EnemyPatrolX, Is.EqualTo(field.East.PatrolX));
            Assert.That(field.East.EnemyPatrolX, Is.EqualTo(field.West.PatrolX));
            for (int i = 0; i < 5; i++)
            {
                Step(field, Send(1500, 1800, true), Send(2100, 0, true));
                AtBanks(field);
                Assert.That(field.West.WaitingAtGap && field.East.WaitingAtGap, Is.True);
                Assert.That(field.West.Engineers || field.East.Engineers, Is.False);
                Assert.That(field.West.BridgeWork + field.East.BridgeWork, Is.Zero);
            }
            Step(field, Recall(1500), Send(2100, 1940));
            Assert.That(field.West.PatrolX, Is.EqualTo(1688m));
            Assert.That(field.East.PatrolX, Is.EqualTo(1912m));
            Assert.That(field.West.WaitingAtGap || field.East.WaitingAtGap, Is.False);
            Step(field);
            Step(field);
            Assert.That(field.West.Patrol, Is.EqualTo(ScoutStatus.Ready));
            Assert.That(field.East.PatrolX, Is.EqualTo(1940m));
        }

        [Test]
        public void EastEngineersOpenOneSharedDeckAfterThreeFullWorkPhases()
        {
            var field = Field();
            Step(field, Send(1500, 2200), Send(2100, 1400, true));
            Step(field);
            Step(field);
            var arrival = field.East;
            Assert.That(arrival.BridgeWork, Is.Zero);
            Assert.That(arrival.Engineers && arrival.WaitingAtGap, Is.True);
            for (int work = 1; work <= 3; work++)
            {
                Step(field);
                AtBanks(field);
                Assert.That(field.West.Engineers, Is.False);
                Assert.That(field.East.Engineers, Is.True);
                Assert.That(field.West.BridgeWork, Is.EqualTo(work));
                Assert.That(field.East.BridgeWork, Is.EqualTo(work));
                Assert.That(field.West.BridgeKnown, Is.EqualTo(work == 3));
                Assert.That(field.East.WaitingAtGap, Is.EqualTo(work < 3));
            }
            Assert.That(arrival.BridgeKnown, Is.False);
            Step(field);
            Assert.That(field.West.PatrolX, Is.EqualTo(1878m));
            Assert.That(field.East.PatrolX, Is.EqualTo(1722m));
            Step(field, Recall(1500), Recall(2100));
            Assert.That(field.West.PatrolX, Is.EqualTo(1783m));
            Assert.That(field.East.PatrolX, Is.EqualTo(1817m));
            Assert.That(field.West.WaitingAtGap || field.East.WaitingAtGap, Is.False);
            Step(field);
            Step(field);
            Step(field);
            Assert.That(field.West.Patrol, Is.EqualTo(ScoutStatus.Ready));
            Assert.That(field.East.Patrol, Is.EqualTo(ScoutStatus.Ready));
            Assert.That(field.East.Engineers, Is.False);
            Assert.That(field.West.BridgeKnown && field.East.BridgeKnown, Is.True);
        }

        [Test]
        public void SimultaneousWorkDoesNotStackOrAdvanceOnARepeatedToken()
        {
            var field = Field();
            Step(field, Send(1500, 3600, true), Send(2100, 0, true));
            Step(field);
            Step(field);
            Step(field);
            var west = field.West;
            var east = field.East;
            Assert.That(field.Advance(4, Recall(1500), Recall(2100)), Is.False);
            Assert.That(field.Advance(6, Hold(1500), Hold(2100)), Is.False);
            Assert.That(field.West, Is.SameAs(west));
            Assert.That(field.East, Is.SameAs(east));
            Step(field);
            Assert.That(field.East.BridgeWork, Is.EqualTo(2));
            Assert.That(field.West.BridgeKnown, Is.False);
            Step(field);
            AtBanks(field);
            Assert.That(field.West.BridgeKnown && field.East.BridgeKnown, Is.True);
            Step(field);
            Assert.That(field.West.PatrolX, Is.GreaterThan(field.East.PatrolX));
        }

        [Test]
        public void LeavingTheBankRetractsTheUnfinishedDeckWithoutLosingTheEngineers()
        {
            var field = Field();
            Step(field, Send(1500, 2200, true));
            for (int i = 0; i < 4; i++) Step(field);
            Assert.That(field.West.BridgeWork, Is.EqualTo(2));
            Step(field, Recall(1500));
            Assert.That(field.West.BridgeWork, Is.Zero);
            Assert.That(field.West.Engineers, Is.True);
            Step(field, Send(1500, 2400));
            Assert.That(field.West.PatrolX, Is.EqualTo(1783m));
            Assert.That(field.West.BridgeWork, Is.Zero);
            Step(field);
            Assert.That(field.West.BridgeWork, Is.EqualTo(1));
            Assert.That(field.East.BridgeWork, Is.Zero);
        }

        [Test]
        public void LosingTheBuildersOnTheLastWorkPhaseLeavesNoCrossing()
        {
            var field = Field();
            Step(field, Send(1500, 2200, true), Send(2100, 1400));
            for (int i = 0; i < 4; i++) Step(field);
            Assert.That(field.East.BridgeWork, Is.EqualTo(2));
            Step(field, blasts: new[] { 1783m });
            Assert.That(field.West.Patrol, Is.EqualTo(ScoutStatus.Lost));
            Assert.That(field.West.Engineers || field.East.BridgeKnown, Is.False);
            for (int i = 0; i < 4; i++) Step(field);
            Assert.That(field.West.Patrol, Is.EqualTo(ScoutStatus.Ready));
            Assert.That(field.East.PatrolX, Is.EqualTo(1817m));
            Assert.That(field.East.WaitingAtGap, Is.True);
            Assert.That(field.East.BridgeWork, Is.Zero);
        }

        [Test]
        public void ACompletedDeckOutlivesItsCrewAndIsDiscoveredOnlyWithinSight()
        {
            var field = Field();
            Step(field, Send(1500, 2200, true));
            for (int i = 0; i < 5; i++) Step(field);
            Assert.That(field.West.BridgeKnown, Is.True);
            Assert.That(field.East.BridgeWork, Is.Zero);
            Step(field, blasts: new[] { 1878m });
            Assert.That(field.West.Patrol, Is.EqualTo(ScoutStatus.Lost));
            Assert.That(field.West.BridgeKnown, Is.True);
            Assert.That(field.East.BridgeKnown, Is.False);
            Step(field, east: Send(2100, 1500));
            Assert.That(field.East.PatrolX, Is.EqualTo(2005m));
            Assert.That(field.East.BridgeKnown, Is.False);
            Step(field);
            Assert.That(field.East.PatrolX, Is.EqualTo(1910m));
            Assert.That(field.East.BridgeKnown, Is.True);
            Step(field);
            Assert.That(field.East.PatrolX, Is.EqualTo(1815m));
            Step(field);
            Assert.That(field.East.PatrolX, Is.EqualTo(1720m));
            Assert.That(field.East.Engineers, Is.False);
        }

        [Test]
        public void DarknessAndARadioOutagePreventEvenClosePatrolContacts()
        {
            var field = Field();
            Step(field, Send(1500, 1800, true), Send(2100, 1800));
            Step(field);
            Step(field, Hold(1500, 34), Hold(2100, 33.99m));
            Assert.That(field.West.EnemyPatrolX, Is.EqualTo(1817m));
            Assert.That(field.East.EnemyPatrolX, Is.Null);
            Assert.That(field.East.SightRadius, Is.EqualTo(33.99m));
            Step(field, Hold(1500, 0), Hold(2100, offline: true));
            Assert.That(field.West.EnemyPatrolX ?? field.East.EnemyPatrolX, Is.Null);
            Assert.That(field.West.BridgeWork, Is.EqualTo(1));
            Assert.That(field.East.BridgeWork, Is.Zero);
            for (int i = 0; i < 3; i++)
                Step(field, Hold(1500, 0), Hold(2100, offline: true));
            Assert.That(field.West.PatrolX, Is.EqualTo(1800m));
            Assert.That(field.East.PatrolX, Is.EqualTo(1800m));
            Assert.That(field.West.EnemyPatrolX ?? field.East.EnemyPatrolX, Is.Null);
            Assert.That(field.East.BridgeKnown, Is.False);
            Step(field);
            Assert.That(field.East.BridgeKnown, Is.True);
            Assert.That(field.East.EnemyPatrolX, Is.EqualTo(1800m));
        }

        [Test]
        public void ADisconnectedCrewReportsTheCrossingWhenRadioReturnsBeyondSight()
        {
            var field = Field();
            Step(field, Send(1500, 2200, true));
            for (int i = 0; i < 6; i++) Step(field, Hold(1500, offline: true));
            Assert.That(field.West.PatrolX, Is.EqualTo(1878m));
            Assert.That(field.West.BridgeKnown, Is.False);
            Step(field);
            Assert.That(field.West.PatrolX, Is.EqualTo(1973m));
            Assert.That(field.West.BridgeKnown, Is.True);
            Assert.That(field.East.BridgeKnown, Is.False);
        }

        [Test]
        public void ChangingSightOrLosingTheRadioDropsTheBatteryFixWithoutTrackingTheTruePosition()
        {
            var field = Field();
            Step(field, Send(1500, 1970, true));
            for (int i = 0; i < 7; i++) Step(field);
            Assert.That(field.West.PatrolX, Is.EqualTo(1970m));
            Assert.That(field.West.IdentifiedX, Is.EqualTo(2100m));
            Step(field, Hold(1500, 100), Hold(2090));
            Assert.That(field.West.IdentifiedX, Is.Null);
            Assert.That(field.West.MinX, Is.EqualTo(2064m));
            Assert.That(field.West.MaxX, Is.EqualTo(2136m));
            Step(field, Hold(1500, offline: true), Hold(2080));
            Assert.That(field.West.IdentifiedX, Is.Null);
            Assert.That(field.West.Age, Is.EqualTo(2));
            Step(field, Hold(1500, 110), Hold(2080));
            Assert.That(field.West.IdentifiedX, Is.EqualTo(2080m));
        }

        [Test]
        public void LaunchBinsAreMirroredAndNeverFollowEndOfPhaseMovement()
        {
            var field = Field(719, 2881);
            Step(field, new RangeIntelInput(721, true, launchX: 719, sight: 0),
                new RangeIntelInput(2879, true, launchX: 2881, sight: 0));
            Assert.That(field.West.MinX, Is.EqualTo(2880m));
            Assert.That(field.West.MaxX, Is.EqualTo(3240m));
            Assert.That(field.East.MinX, Is.EqualTo(360m));
            Assert.That(field.East.MaxX, Is.EqualTo(720m));
            Assert.That(field.East.IdentifiedX ?? field.West.IdentifiedX, Is.Null);
            Assert.That(field.West.Snapshot.CombatEvents[0].Location.Point, Is.Null);
            Step(field, Hold(721), Hold(2879));
            Assert.That(field.West.MinX, Is.EqualTo(2868m));
            Assert.That(field.West.MaxX, Is.EqualTo(3252m));
            Step(field, new RangeIntelInput(712, true, launchX: 721),
                new RangeIntelInput(2888, true, launchX: 2879));
            Assert.That(field.West.MinX, Is.EqualTo(2700m));
            Assert.That(field.West.MaxX, Is.EqualTo(2880m));
            Assert.That(field.East.MinX, Is.EqualTo(720m));
            Assert.That(field.East.MaxX, Is.EqualTo(900m));
            Assert.That(field.West.CanAim(2888) || field.East.CanAim(712), Is.False);
        }

        [Test]
        public void DeploymentUsesTheStartingPointAndRecallTracksTheMovingHomeBattery()
        {
            var field = Field(719, 2881);
            Step(field, new RangeIntelInput(727, false, ScoutOrder.Send, 1400, launchX: 719), Hold(2881));
            Assert.That(field.West.PatrolX, Is.EqualTo(814m));
            Step(field, Recall(690), Hold(2881));
            Assert.That(field.West.PatrolX, Is.EqualTo(719m));
            Assert.That(field.West.Destination, Is.EqualTo(690m));
            Step(field, Hold(678), Hold(2881));
            Assert.That(field.West.Patrol, Is.EqualTo(ScoutStatus.Ready));
            Assert.That(field.West.PatrolX, Is.Null);
        }

        [Test]
        public void HeavyVehiclesAndInvalidLaunchCoordinatesRemainBlockedAfterCompletion()
        {
            var field = Field();
            Step(field, Send(1500, 2200, true));
            for (int i = 0; i < 5; i++) Step(field);
            Assert.That(field.West.BridgeKnown, Is.True);
            var view = field.West;
            Assert.That(field.Advance(7, Hold(1762.01m), Hold(2100)), Is.False);
            Assert.That(field.Advance(7, Hold(1500), Hold(1837.99m)), Is.False);
            Assert.That(field.Advance(7, new RangeIntelInput(1500, true, launchX: 1786), Hold(2100)), Is.False);
            Assert.That(field.Advance(7, Hold(1500), new RangeIntelInput(2100, true, launchX: 3601)), Is.False);
            Assert.That(field.Advance(7, Hold(1500, -1), Hold(2100)), Is.False);
            Assert.That(field.West, Is.SameAs(view));
            Step(field, Hold(1762), Hold(1838));
            Assert.That(field.West.Tick, Is.EqualTo(7));
        }

        [Test]
        public void MobileOrdersCarryTheSameEngineerTeamIntoTheNextTurnInRain()
        {
            var range = new GunneryRange(false, 24, mobile: true);
            Assert.That(range.SetEnemy(null, false), Is.True);
            decimal start = range.Own.Center;
            var order = new GunneryOrder(3600, fire: false, scout: ScoutOrder.Send,
                course: MarchOrder.Forward, engineers: true);
            Assert.That(range.Issue(null, 12, order), Is.True);
            Assert.That(range.Advance(range.Time), Is.True);
            Assert.That(range.Own.Center, Is.GreaterThan(start));
            Assert.That(range.Intel.PatrolX, Is.EqualTo(start + RangeIntel.PatrolSpeed));
            for (int i = 1; i < 12; i++) Assert.That(range.Advance(range.Time), Is.True);
            var dry = range.Intel;
            Assert.That(range.SetWeather(range.Time, RangeWeather.Rain), Is.True);
            Assert.That(range.Intel, Is.SameAs(dry));
            Assert.That(range.Issue(range.Time, 12, new GunneryOrder(3600, fire: false)), Is.True);
            int phasesAtBank = 0;
            for (int i = 0; i < 12; i++)
            {
                Assert.That(range.Advance(range.Time), Is.True);
                Assert.That(range.Intel.Engineers, Is.True);
                Assert.That(range.Intel.SightRadius, Is.EqualTo(GunneryWeather.Sight(RangeWeather.Rain)));
                if (range.Intel.PatrolX == RangeIntel.StopWest)
                    Assert.That(range.Intel.BridgeWork, Is.EqualTo(phasesAtBank++));
            }
            Assert.That(phasesAtBank, Is.EqualTo(4));
            Assert.That(range.Intel.BridgeKnown, Is.True);
            Assert.That(range.Intel.PatrolX, Is.GreaterThan(RangeIntel.StopEast));
            Assert.That(dry.BridgeKnown, Is.False);
            Assert.That(dry.SightRadius, Is.EqualTo(RangeIntel.Sight));
        }

        [Test]
        public void TheOriginalRangeStillHasNoGapEvenOnALongerStrip()
        {
            var field = new RangeIntel(0, 3600, 1500, 2100);
            Step(field, Send(1500, 2400), Send(2100, 1200));
            Step(field);
            Step(field);
            Assert.That(field.West.PatrolX, Is.EqualTo(1785m));
            Assert.That(field.East.PatrolX, Is.EqualTo(1815m));
            Assert.That(field.West.WaitingAtGap || field.East.BridgeKnown, Is.False);
            Step(field);
            Assert.That(field.West.PatrolX, Is.EqualTo(1880m));
            Assert.That(field.East.PatrolX, Is.EqualTo(1720m));
        }
    }
}
