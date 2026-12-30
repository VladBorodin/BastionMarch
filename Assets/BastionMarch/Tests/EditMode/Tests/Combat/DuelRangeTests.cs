using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class DuelRangeTests
    {
        private static void Play(DuelRange duel, int length, MarchOrder course, DuelAim target)
        {
            Assert.That(duel.Issue(duel.Time, length, course, target), Is.True);
            for (int i = 0; i < length; i++)
                Assert.That(duel.Advance(duel.Time), Is.True);
            Assert.That(duel.Time.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(duel.Time.ResolvedActionPhaseCount, Is.EqualTo(length));
        }

        [Test]
        public void InvalidCommandsAndReplayedTokensLeaveTheRangeUnchanged()
        {
            var duel = new DuelRange();
            Assert.That(duel.Issue(null, 0, MarchOrder.Hold, DuelAim.Hold), Is.False);
            Assert.That(duel.Issue(null, DuelRange.MaximumDuration + 1, MarchOrder.Hold, DuelAim.Hold), Is.False);
            Assert.That(duel.Issue(null, 1, (MarchOrder)99, DuelAim.Hold), Is.False);
            Assert.That(duel.Issue(null, 1, MarchOrder.Hold, (DuelAim)99), Is.False);
            Assert.That(duel.Advance(null), Is.False);
            Assert.That(duel.Interrupt(null), Is.False);
            Assert.That(duel.Time, Is.Null);
            Assert.That(duel.Last, Is.Null);
            Assert.That(duel.Issue(null, 1, MarchOrder.Forward, DuelAim.Gun), Is.True);
            var active = duel.Time;
            Assert.That(duel.Issue(active, 3, MarchOrder.Reverse, DuelAim.Hold), Is.False);
            Assert.That(duel.Interrupt(active), Is.False);
            Assert.That(duel.Advance(active), Is.True);
            var after = duel.West.Position;
            int fuel = duel.West.Fuel;
            Assert.That(duel.Advance(active), Is.False);
            Assert.That(duel.Interrupt(active), Is.False);
            Assert.That(duel.Issue(active, 3, MarchOrder.Reverse, DuelAim.Hold), Is.False);
            Assert.That(duel.Reports, Has.Count.EqualTo(1));
            Assert.That(duel.West.Position, Is.EqualTo(after));
            Assert.That(duel.West.Fuel, Is.EqualTo(fuel));
        }

        [Test]
        public void InterruptionExecutesBothSalvosAndStopsBeforeTheQueuedReloads()
        {
            var duel = new DuelRange();
            Assert.That(duel.Issue(null, 8, MarchOrder.Forward, DuelAim.Gun), Is.True);
            Assert.That(duel.Advance(duel.Time), Is.True);
            Assert.That(duel.Advance(duel.Time), Is.True);
            var pending = duel.Time;
            int fuel = duel.West.Fuel;
            Assert.That(duel.Interrupt(pending), Is.True);
            Assert.That(duel.Interrupt(pending), Is.False);
            Assert.That(duel.CanInterrupt, Is.False);
            Assert.That(duel.Interrupting, Is.True);
            Assert.That(duel.Time, Is.SameAs(pending));
            Assert.That(duel.West.Fuel, Is.EqualTo(fuel));
            Assert.That(duel.West.Salvos, Is.Zero);
            Assert.That(duel.Reports, Has.Count.EqualTo(2));
            Assert.That(duel.Advance(pending), Is.True);
            Assert.That(duel.Advance(pending), Is.False);
            Assert.That(duel.Interrupting, Is.False);
            Assert.That(duel.Time.ResolvedActionPhaseCount, Is.EqualTo(3));
            Assert.That(duel.West.Fuel, Is.EqualTo(fuel - duel.West.Equipment.FuelPerTurn));
            var reaction = duel.Last;
            Assert.That(reaction.Interrupted, Is.True);
            Assert.That(reaction.Planned, Is.EqualTo(8));
            Assert.That(reaction.WestTask, Is.EqualTo(DuelTask.Fire));
            Assert.That(reaction.EastTask, Is.EqualTo(DuelTask.Fire));
            Assert.That(reaction.Traces, Has.Count.EqualTo(2));
            Assert.That(reaction.Traces.All(t => t.Launched && t.Continues && !t.Contact), Is.True);
            Assert.That(duel.InFlight, Is.EqualTo(2));
            foreach (var side in new[] { duel.West, duel.East })
            {
                Assert.That(side.Rounds, Is.EqualTo(7));
                Assert.That(side.ReloadLeft, Is.EqualTo(2));
                Assert.That(Enumerable.Range(4, 5).All(i => side.Task(i) == DuelTask.Skipped), Is.True);
            }
            Play(duel, 1, MarchOrder.Hold, DuelAim.Hold);
            Assert.That(duel.West.ReloadLeft, Is.EqualTo(1));
            Assert.That(duel.Last.Traces.Select(t => t.Shot), Is.EquivalentTo(reaction.Traces.Select(t => t.Shot)));
            Assert.That(duel.Last.Traces.All(t => !t.Launched), Is.True);
            foreach (var trace in duel.Last.Traces)
                Assert.That(trace.Start, Is.EqualTo(reaction.Traces.Single(t => t.Shot == trace.Shot).End));
            Assert.That(duel.Reports[2], Is.SameAs(reaction));
        }

        [Test]
        public void SwitchingReadyGunToAnotherDeckRequiresFreshAimWithoutRepeatingPreparation()
        {
            var duel = new DuelRange();
            Play(duel, 2, MarchOrder.Hold, DuelAim.Gun);
            Assert.That(duel.West.Task(1), Is.EqualTo(DuelTask.Prepare));
            Assert.That(duel.West.Task(2), Is.EqualTo(DuelTask.Aim));
            Play(duel, 1, MarchOrder.Hold, DuelAim.Upper);
            Assert.That(duel.Last.WestTask, Is.EqualTo(DuelTask.Aim));
            Assert.That(duel.West.Salvos, Is.Zero);
            Assert.That(duel.West.Rounds, Is.EqualTo(8));
            Play(duel, 1, MarchOrder.Hold, DuelAim.Upper);
            Assert.That(duel.Last.WestTask, Is.EqualTo(DuelTask.Fire));
            Assert.That(duel.West.Salvos, Is.EqualTo(1));
            var shell = duel.Last.Traces.Single(t => t.FromWest);
            Assert.That(shell.End.Y, Is.GreaterThan(shell.Start.Y));
            Play(duel, 3, MarchOrder.Hold, DuelAim.Hold);
            Assert.That(duel.East.BowArmor, Is.LessThan(duel.East.InitialArmor));
            Assert.That(duel.East.GunCondition, Is.EqualTo(100));
            Assert.That(duel.West.Salvos, Is.EqualTo(1));
        }

        [Test]
        public void UpperAndGunHitsReduceDistinctFrontPlatesAndFourDirectHitsDisableTheGun()
        {
            var duel = new DuelRange();
            Assert.That(duel.West.InitialArmor, Is.EqualTo(400));
            Assert.That(duel.East.InitialArmor, Is.EqualTo(400));
            for (int i = 0; i < 4; i++)
                Play(duel, 12, MarchOrder.Hold, DuelAim.Upper);
            Assert.That(duel.West.GunDisabled, Is.True);
            Assert.That(duel.West.GunCondition, Is.EqualTo(20));
            Assert.That(duel.East.GunDisabled, Is.False);
            Assert.That(duel.East.GunCondition, Is.EqualTo(100));
            Assert.That(duel.East.BowArmor, Is.LessThan(duel.East.InitialArmor));
            Assert.That(duel.West.BowArmor, Is.EqualTo(300));
            Assert.That(duel.Last.WestArmor, Is.EqualTo(duel.West.BowArmor));
            Assert.That(duel.Last.EastArmor, Is.EqualTo(duel.East.BowArmor));
            Assert.That(duel.Reports.First().WestArmor, Is.EqualTo(400));
            Assert.That(duel.Reports.SelectMany(r => r.Traces).Count(t => !t.FromWest && t.Penetrated && t.Contact),
                Is.EqualTo(4));
            foreach (var side in new[] { duel.West, duel.East })
            {
                var face = new BastionHullFace(side.Equipment.Gun.Position, GridDirection.Right);
                Assert.That(side.Equipment.Hull.TryGetBaseArmor(face, out var armor), Is.True);
                Assert.That(armor.CurrentIntegrity, Is.EqualTo(side == duel.West ? 0 : 100));
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(3)]
        public void DestroyedGunCannotReportUnexecutedPreparationAimFireOrReloadAsCompleted(int completed)
        {
            var duel = new DuelRange();
            Assert.That(duel.Issue(null, 5, MarchOrder.Hold, DuelAim.Gun), Is.True);
            for (int i = 0; i < completed; i++) Assert.That(duel.Advance(duel.Time), Is.True);
            duel.West.Equipment.Gun.ApplyDamage(100);
            int shots = duel.West.Salvos;
            while (duel.Resolving)
            {
                Assert.That(duel.Advance(duel.Time), Is.True);
                Assert.That(duel.Last.WestTask, Is.EqualTo(DuelTask.Skipped));
                Assert.That(duel.West.Salvos, Is.EqualTo(shots));
            }
            Assert.That(duel.West.GunDisabled, Is.True);
            Assert.That(duel.East.Salvos, Is.EqualTo(1));
            Play(duel, 1, MarchOrder.Hold, DuelAim.Gun);
            Assert.That(duel.Last.WestTask, Is.EqualTo(DuelTask.Unavailable));
        }

        [Test]
        public void LossOfPropulsionAfterIssueStopsOnlyTheAffectedMachine()
        {
            var duel = new DuelRange();
            Assert.That(duel.Issue(null, 3, MarchOrder.Forward, DuelAim.Gun), Is.True);
            foreach (var drive in duel.West.Equipment.Drives) drive.ApplyDamage(drive.CurrentDurability);
            while (duel.Resolving) Assert.That(duel.Advance(duel.Time), Is.True);
            Assert.That(duel.West.CanDrive, Is.False);
            Assert.That(duel.West.Position, Is.EqualTo(duel.West.Initial.Position));
            Assert.That(duel.West.Fuel, Is.EqualTo(FirstMarchBattery.FuelCapacity));
            Assert.That(duel.East.Moved, Is.GreaterThan(0));
            Assert.That(duel.West.Salvos, Is.EqualTo(1));
            Assert.That(duel.East.Salvos, Is.EqualTo(1));
        }

        [TestCase(MarchChassis.Tracked)]
        [TestCase(MarchChassis.Wheeled)]
        [TestCase(MarchChassis.Walking)]
        [TestCase(MarchChassis.Gravity)]
        public void LastPaidStepSettlesChassisWithoutBreakingSessionOwnershipOrStationaryFire(MarchChassis type)
        {
            var duel = new DuelRange(type);
            var west = duel.West;
            int cost = west.Equipment.FuelPerTurn;
            Assert.That(west.Equipment.TryConsumeFuel(west.Fuel - (2 * cost + 1)), Is.True);
            Assert.That(west.Fuel, Is.EqualTo(2 * cost + 1));
            Assert.That(duel.Issue(null, 4, MarchOrder.Forward, DuelAim.Gun), Is.True);
            Assert.Throws<InvalidOperationException>(() => west.Equipment.TryConsumeFuel(1));
            Assert.That(duel.Advance(duel.Time), Is.True);
            Assert.That(west.Fuel, Is.EqualTo(cost + 1));
            Assert.That(west.Position.Y, Is.EqualTo(MarchSuspension.Height(type, true)));
            Assert.That(duel.Advance(duel.Time), Is.True);
            Assert.That(west.Fuel, Is.EqualTo(1));
            Assert.That(west.CanDrive, Is.False);
            Assert.That(west.Powered, Is.True);
            Assert.That(west.Position.Y, Is.EqualTo(MarchSuspension.Height(type, false)));
            var stopped = west.Position;
            while (duel.Resolving) Assert.That(duel.Advance(duel.Time), Is.True);
            Assert.That(west.Salvos, Is.EqualTo(1));
            Assert.That(west.Position, Is.EqualTo(stopped));
            Assert.That(west.Equipment.FuelUnits, Is.EqualTo(1));
            Assert.Throws<InvalidOperationException>(() => west.Equipment.TryConsumeFuel(1));
        }

        [Test]
        public void LongEncounterConsumesOnlyRealTravelAndExactlyThreeMagazines()
        {
            var duel = new DuelRange();
            var west = duel.West;
            var east = duel.East;
            int moved = 0;
            for (int turn = 0; turn < 24; turn++)
            {
                var course = turn % 2 == 0 ? MarchOrder.Forward : MarchOrder.Reverse;
                Assert.That(duel.Issue(duel.Time, 12, course, DuelAim.Hold), Is.True);
                while (duel.Resolving)
                {
                    decimal before = west.Position.X;
                    Assert.That(duel.Advance(duel.Time), Is.True);
                    if (west.Position.X != before) moved++;
                    Assert.That(west.Fuel, Is.EqualTo(FirstMarchBattery.FuelCapacity - moved * west.Equipment.FuelPerTurn));
                    Assert.That(west.Fuel, Is.EqualTo(west.Equipment.FuelUnits));
                    Assert.That(duel.Gap, Is.GreaterThanOrEqualTo(DuelRange.MinimumGap));
                    Assert.That(east.Salvos + east.Rounds + 8 * east.Stock, Is.EqualTo(24));
                }
            }
            Assert.That(moved, Is.EqualTo(200));
            Assert.That(west.Fuel, Is.Zero);
            Assert.That(west.Powered, Is.True);
            Assert.That(west.CanDrive, Is.False);
            Assert.That(west.GunDisabled, Is.True);
            Assert.That(west.Salvos, Is.Zero);
            Assert.That(east.Salvos, Is.EqualTo(24));
            Assert.That(east.Stock, Is.Zero);
            Assert.That(east.Rounds, Is.Zero);
            Assert.That(east.Feeding, Is.False);
            Assert.That(duel.Last.EastTask, Is.EqualTo(DuelTask.Unavailable));
            Assert.That(duel.Reports.Count(r => r.EastTask == DuelTask.Fire), Is.EqualTo(24));
            Assert.That(duel.InFlight, Is.Zero);
        }

        [Test]
        public void HullCrossingThePreviousEndpointDoesNotInventAHitOrAnExitPoint()
        {
            var duel = new DuelRange(initialGap: 76);
            Play(duel, 5, MarchOrder.Hold, DuelAim.Gun);
            var lost = duel.Last.Traces.Single(t => t.FromWest);
            var previous = duel.Reports[3].Traces.Single(t => t.Shot == lost.Shot);
            Assert.That(lost.Start.X, Is.GreaterThan(duel.East.Position.X - 24));
            Assert.That(lost.Resolved || lost.Continues || lost.Contact || lost.Penetrated, Is.False);
            Assert.That(lost.Start, Is.EqualTo(previous.End));
            Assert.That(lost.End, Is.EqualTo(lost.Start));
            Assert.That(duel.East.BowArmor, Is.EqualTo(duel.East.InitialArmor));
            Assert.That(duel.InFlight, Is.Zero);
            Assert.That(duel.Last.Traces.Single(t => !t.FromWest).Contact, Is.True);
        }

        [Test]
        public void RearStripLimitStopsTheHullAndSuspensionWithoutFuelLossOnTheSpot()
        {
            var duel = new DuelRange(initialGap: 76);
            Play(duel, 12, MarchOrder.Reverse, DuelAim.Hold);
            Play(duel, 5, MarchOrder.Reverse, DuelAim.Hold);
            Assert.That(duel.West.Position.X, Is.EqualTo(-82m));
            Assert.That(duel.West.Position.Y, Is.EqualTo(MarchSuspension.Height(duel.West.Chassis, false)));
            int fuel = duel.West.Fuel;
            Play(duel, 3, MarchOrder.Reverse, DuelAim.Hold);
            Assert.That(duel.West.Fuel, Is.EqualTo(fuel));
            Assert.That(duel.West.Moved, Is.EqualTo(-20m));
        }
    }
}
