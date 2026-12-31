using System;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationIntelTests
    {
        private static RangeIntel Front(decimal west = 100, decimal east = 4900) =>
            new(0, OpField.Length, west, east, crossing: true);
        private static RangeIntelInput Stay(decimal x) => new(x, false);
        private static RangeIntelInput Send(decimal x, decimal destination, EngineerMission kit = EngineerMission.Scout) =>
            new(x, false, ScoutOrder.Send, destination, mission: kit);

        private static void Step(RangeIntel intel, RangeIntelInput west, RangeIntelInput east,
            params decimal[] blasts) =>
            Assert.That(intel.Advance(intel.West.Tick + 1, west, east, blasts), Is.True);

        [Test]
        public void QuietDeploymentNoLeaksAndScreenCannotBeConsumedTwice()
        {
            var f = Front();
            Assert.That(f.West.MinX, Is.Null);
            var active = new RangeIntelInput(100, false, smoke: true);
            Step(f, active, Stay(4900));
            Assert.That(f.West.SmokeLeft, Is.EqualTo(OpField.SmokePhases));
            Assert.That(f.East.SmokeX, Is.Null);
            Assert.That(f.East.Signal, Is.EqualTo(OpSignal.None));
            var known = f.West;
            Assert.That(f.Advance(1, active, new RangeIntelInput(4900, true)), Is.False);
            Assert.That(f.Advance(2, new RangeIntelInput(100, false, patrolDamage: -1), Stay(4900)), Is.False);
            Assert.That(f.Advance(2, new RangeIntelInput(100, false, signal: OpSignal.Optical), Stay(4900)), Is.False);
            Assert.That(f.West, Is.SameAs(known));
            Step(f, active, Stay(4900));
            Assert.That(f.West.SmokeLeft, Is.EqualTo(OpField.SmokePhases - 1));
        }

        [TestCase(OpSignal.Motion, 320, false, true)]
        [TestCase(OpSignal.Motion, 321, false, false)]
        [TestCase(OpSignal.Light, 800, false, true)]
        [TestCase(OpSignal.Light, 801, false, false)]
        [TestCase(OpSignal.Energy, 1200, true, true)]
        [TestCase(OpSignal.Energy, 1201, true, false)]
        [TestCase(OpSignal.Energy, 600, false, false)]
        [TestCase(OpSignal.Artillery, 4800, false, true)]
        [TestCase(OpSignal.Flyover, 4800, false, true)]
        public void MirroredSensingDisclosesOnlyTheObservedBand(OpSignal source, int metres, bool scanner, bool reported)
        {
            decimal west = 2500 - metres / 2m;
            decimal east = 2500 + metres / 2m;
            var f = Front(west, east);
            Step(f, new RangeIntelInput(west, false, signal: source, scanner: scanner),
                new RangeIntelInput(east, false, signal: source, scanner: scanner));
            Assert.That(f.West.Signal, Is.EqualTo(reported ? source : OpSignal.None));
            Assert.That(f.East.Signal, Is.EqualTo(f.West.Signal));
            Assert.That(f.West.Visual || f.East.Visual, Is.False);
            Assert.That(f.West.IdentifiedX, Is.Null);
            Assert.That(f.West.MinX.HasValue, Is.EqualTo(reported));
            Assert.That(f.East.MinX.HasValue, Is.EqualTo(reported));
            if (!reported) return;
            Assert.That(f.West.MinX + f.East.MaxX, Is.EqualTo(OpField.Length));
            Assert.That(f.West.MaxX + f.East.MinX, Is.EqualTo(OpField.Length));
            Assert.That(f.West.CanAim(east) && f.East.CanAim(west), Is.True);
        }

        [Test]
        public void RepeatedSalvosRefineButNeverExposeTheExactCentreOrAim()
        {
            var f = Front(100, 4300);
            decimal width = 1000;
            for (int i = 0; i < 10; i++)
            {
                Step(f, Stay(100), new RangeIntelInput(4300, true, signal: OpSignal.Artillery | OpSignal.Light));
                var view = f.West;
                Assert.That(view.Snapshot.CombatEvents.Count, Is.EqualTo(1));
                Assert.That(view.Snapshot.Areas.Count, Is.EqualTo(1));
                Assert.That(view.IdentifiedX, Is.Null);
                Assert.That(view.AreaAim(0), Is.EqualTo((double)view.MinX.Value));
                Assert.That(view.AreaAim(1), Is.EqualTo((double)view.MaxX.Value));
                Assert.That(view.AreaAim(.5), Is.Not.EqualTo(4300));
                decimal current = view.MaxX.Value - view.MinX.Value;
                Assert.That(current, Is.InRange(160m, width));
                width = current;
            }
            Assert.That(width, Is.EqualTo(160m));
            Assert.Throws<ArgumentOutOfRangeException>(() => f.West.AreaAim(double.NaN));
            for (int i = 0; i < 17; i++) Step(f, Stay(100), Stay(4300));
            Assert.That(f.West.MinX, Is.Not.Null);
            Assert.That(f.West.AreaAim(.5), Is.Null);
            for (int i = 0; i < 8; i++) Step(f, Stay(100), Stay(4300));
            Assert.That(f.West.MinX, Is.Null);
        }

        [Test]
        public void SmokeFreezesTheLastFixWhileAHiddenHullReversesThenAcousticsCanMoveTheEstimate()
        {
            var f = Front(2400, 2590);
            var control = Front(2400, 2590);
            foreach (var map in new[] { f, control })
            {
                Step(map, Stay(2400), new RangeIntelInput(2590, false, hullWidth: 72));
                Assert.That(map.West.IdentifiedX, Is.EqualTo(2590m));
                Assert.That(map.West.MaxX - map.West.MinX, Is.EqualTo(72m));
                Step(map, Stay(2400), new RangeIntelInput(2600, false, launchX: 2590, smoke: true));
                Assert.That(map.West.Visual, Is.False);
                Assert.That(map.West.IdentifiedX, Is.Null);
                Assert.That(map.East.SmokeX, Is.EqualTo(2590m));
            }
            for (int i = 1; i < OpField.SmokePhases; i++)
            {
                Step(f, Stay(2400), Stay(2600 + 10 * i));
                Step(control, Stay(2400), Stay(2600));
                Assert.That(f.West.MinX, Is.EqualTo(control.West.MinX));
                Assert.That(f.West.MaxX, Is.EqualTo(control.West.MaxX));
                Assert.That((f.West.MaxX + f.West.MinX) / 2, Is.EqualTo(2590m));
                Assert.That(f.West.Visual || control.West.Visual, Is.False);
                Assert.That(f.West.Age, Is.EqualTo(1 + i));
            }
            Step(f, Stay(2400), new RangeIntelInput(2710, true));
            Step(control, Stay(2400), Stay(2600));
            Assert.That(f.East.SmokeLeft, Is.Zero);
            Assert.That(control.West.Visual, Is.True);
            Assert.That(f.West.Signal, Is.EqualTo(OpSignal.Artillery));
            Assert.That(f.West.IdentifiedX, Is.Null);
            Assert.That(f.West.CanAim(2710), Is.True);
            Assert.That(f.West.Age, Is.Zero);
        }

        [Test]
        public void EnergyWhileScreenedRequiresScannerAndDoesNotRestoreOptics()
        {
            foreach (bool scanner in new[] { false, true })
            {
                var f = Front(2390, 2610);
                Step(f, new RangeIntelInput(2390, false, scanner: scanner),
                    new RangeIntelInput(2610, false, smoke: true, signal: OpSignal.Energy));
                Assert.That(f.West.MinX.HasValue, Is.EqualTo(scanner));
                Assert.That(f.West.Visual || f.East.Visual, Is.False);
                Assert.That(f.West.SmokeX, Is.Null);
            }
        }

        [Test]
        public void BridgeAtMidpointIsSharedAndTheOldGapDoesNotBlockThePatrol()
        {
            var f = Front(1650, 3500);
            Step(f, Send(1650, 4000, EngineerMission.BridgeLayer), Send(3500, 1500));
            for (int i = 0; i < 10; i++) Step(f, Stay(1650), Stay(3500));
            Assert.That(f.West.PatrolX, Is.EqualTo(2483m));
            Assert.That(f.East.PatrolX, Is.EqualTo(2517m));
            Assert.That(f.West.WaitingAtGap && f.East.WaitingAtGap, Is.True);
            Assert.That(f.West.EnemyPatrolX, Is.EqualTo(2517m));
            Assert.That(f.East.EnemyPatrolX, Is.EqualTo(2483m));
            Assert.That(f.West.Visual || f.East.Visual, Is.False);
            Step(f, Stay(1650), Stay(3500));
            Assert.That(f.West.BridgeKnown && f.East.BridgeKnown, Is.True);
            Step(f, Stay(1650), Stay(3500));
            Assert.That(f.West.PatrolX, Is.GreaterThan(2517m));
            Assert.That(f.East.PatrolX, Is.LessThan(2483m));
        }

        [Test]
        public void DamagedPatrolSlowsDownAndCanBeConfirmedDestroyedOnlyWhileObserved()
        {
            foreach (bool screened in new[] { false, true })
            {
                var f = Front(2445, 2805);
                Step(f, Stay(2445), Send(2805, 1800));
                Assert.That(f.West.EnemyPatrolX, Is.EqualTo(2710m));
                Assert.That(f.West.IdentifiedX, Is.Null);
                Step(f, Stay(2445), new RangeIntelInput(2805, false, patrolDamage: 50));
                Assert.That(f.East.PatrolDamage, Is.EqualTo(50));
                Assert.That(f.East.PatrolX, Is.EqualTo(2662.5m));
                Step(f, new RangeIntelInput(2445, false, smoke: screened),
                    new RangeIntelInput(2805, false, patrolDamage: 50));
                Assert.That(f.East.Patrol, Is.EqualTo(ScoutStatus.Lost));
                Assert.That(f.West.EnemyPatrolDestroyed, Is.EqualTo(!screened));
                Assert.That(f.West.EnemyPatrolX, Is.Null);
                Step(f, Stay(2445), Stay(2805));
                Assert.That(f.West.EnemyPatrolDestroyed, Is.False);
            }
        }

        [Test]
        public void BrokenRadioDropsRemoteEyesAndDamagedPatrolReturnsWithoutOrders()
        {
            var f = Front(1600, 2590);
            Step(f, Send(1600, 3900), Stay(2590));
            for (int i = 0; i < 9; i++) Step(f, Stay(1600), Stay(2590));
            Assert.That(f.West.Visual, Is.True);
            Step(f, new RangeIntelInput(1600, false, radioOffline: true), Stay(2590));
            Assert.That(f.West.Visual, Is.False);
            Assert.That(f.West.PatrolX, Is.Null);
            Step(f, new RangeIntelInput(1600, false, patrolDamage: 75), Stay(2590));
            Assert.That(f.West.Patrol, Is.EqualTo(ScoutStatus.Returning));
            Assert.That(f.West.PatrolLinked || f.West.CanSend || f.West.CanRecall, Is.False);
            for (int i = 0; i < 20; i++) Step(f, Stay(1600), Stay(2590));
            Assert.That(f.West.Patrol, Is.EqualTo(ScoutStatus.Ready));
            Assert.That(f.West.PatrolLinked, Is.True);
        }

        [Test]
        public void GuardRadiusAllowsAForwardObserverToWatchWithoutRevealingTheObserverOrTheRearBattery()
        {
            var f = Front(1500, 2775);
            Step(f, Send(1500, 2350), Stay(2775));
            for (int i = 0; i < 9; i++) Step(f, Stay(1500), Stay(2775));
            Assert.That(f.West.PatrolX, Is.EqualTo(2350m));
            Assert.That(f.West.IdentifiedX, Is.EqualTo(2775m));
            Assert.That(f.East.EnemyPatrolX, Is.Null);
            Assert.That(f.East.MinX, Is.Null);
            Step(f, Stay(1500), Stay(2776));
            Assert.That(f.West.Visual, Is.False);
            Step(f, new RangeIntelInput(1500, false, sight: 95), Stay(2775));
            Assert.That(f.West.Visual, Is.False);
            Step(f, Stay(1500), Stay(2775));
            Assert.That(f.West.Visual, Is.True);
        }

        [Test]
        public void AnAcousticReportNearAPatrolNeedsItsRelayAndDoesNotDiscloseTheExactLauncher()
        {
            foreach (bool offline in new[] { false, true })
            {
                var f = Front(1700, 3110);
                Step(f, Send(1700, 2390), Stay(3110));
                for (int i = 0; i < 7; i++) Step(f, Stay(1700), Stay(3110));
                Step(f, new RangeIntelInput(1700, false, radioOffline: offline),
                    new RangeIntelInput(3110, false, signal: OpSignal.Light));
                Assert.That(f.West.MinX.HasValue, Is.EqualTo(!offline));
                Assert.That(f.West.IdentifiedX, Is.Null);
                Assert.That(f.East.MinX, Is.Null);
            }
        }

        [Test]
        public void ParapetsShieldTheApproachFromCrossFireButNotANearBlastOnTheSameSide()
        {
            var f = Front(2220, 2810);
            Step(f, Send(2220, 2470), Stay(2810));
            Step(f, Stay(2220), Stay(2810));
            Step(f, Stay(2220), Stay(2810), 2484m);
            Assert.That(f.West.PatrolX, Is.EqualTo(2470m));
            Step(f, Stay(2220), Stay(2810), 2452m);
            Assert.That(f.West.Patrol, Is.EqualTo(ScoutStatus.Lost));
            Assert.That(f.East.EnemyPatrolDestroyed, Is.False);
        }

        [Test]
        public void APeripheralBlastAndAnInterceptCanDisableTheRelayWithoutKillingThePatrol()
        {
            var f = Front();
            Step(f, Send(100, 4500), Stay(4900), 225m, 225.1m);
            Assert.That(f.West.PatrolDamage, Is.EqualTo(25));
            Assert.That(f.West.PatrolX, Is.EqualTo(195m));
            Step(f, Stay(100), Stay(4900));
            Assert.That(f.West.PatrolX, Is.EqualTo(242.5m));
            Step(f, new RangeIntelInput(100, false, patrolDamage: 50), Stay(4900));
            Assert.That(f.West.Patrol, Is.EqualTo(ScoutStatus.Returning));
            Assert.That(f.West.PatrolDamage, Is.EqualTo(75));
            Assert.That(f.West.PatrolLinked, Is.False);
            Assert.That(f.West.PatrolX, Is.EqualTo(195m));
        }

        [Test]
        public void ANewShotThroughSmokeUpdatesOnlyTheAreaInTheSameTurn()
        {
            var f = Front(2400, 2590);
            Step(f, Stay(2400), Stay(2590));
            Assert.That(f.West.Visual, Is.True);
            Step(f, Stay(2400), new RangeIntelInput(2590, false, smoke: true));
            for (int i = 1; i < 6; i++) Step(f, Stay(2400), Stay(2590 + i * 36));
            Step(f, Stay(2400), new RangeIntelInput(2820, true, launchX: 2806));
            Assert.That(f.West.Signal, Is.EqualTo(OpSignal.Artillery));
            Assert.That(f.West.Age, Is.Zero);
            Assert.That(f.West.CanAim(2806), Is.True);
            Assert.That(f.West.IdentifiedX, Is.Null);
            Assert.That(f.East.SmokeX, Is.EqualTo(2590m));
        }
    }
}
