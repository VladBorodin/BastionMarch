using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class FirstMarchMotionTests
    {
        private static void Advance(FirstMarchScenario s, MarchOrder order) =>
            Assert.That(s.TryAdvance(s.Phase + 1, order), Is.True);

        [Test]
        public void PreviewAndRejectedTokensCannotSpendFuelOrAdvanceAPostOrRepair()
        {
            var s = new FirstMarchScenario();
            var b = s.Battery;
            var original = s.Space;
            var driver = s.Crew.Assignments.Single(a => a.Current == b.Helm);
            Assert.That(s.Crew.TryAssign(driver.Brigade.Id, b.Radio), Is.True);
            int fuel = b.FuelUnits;
            var preview = s.Preview(MarchOrder.Forward);
            Assert.That(preview.End, Is.GreaterThan(0));
            Assert.That(s.Preview(MarchOrder.Forward).End, Is.EqualTo(preview.End));
            Assert.That(s.TryAdvance(0, MarchOrder.Forward), Is.False);
            Assert.That(s.TryAdvance(2, MarchOrder.Forward), Is.False);
            Assert.That((s.Phase, s.Distance, s.Speed, b.FuelUnits), Is.EqualTo((0, 0m, 0m, fuel)));
            Assert.That(s.Space, Is.SameAs(original));
            Assert.That(driver.Current, Is.SameAs(b.Helm));
            Advance(s, MarchOrder.Forward);
            Assert.That((s.Distance, s.Speed, b.FuelUnits), Is.EqualTo((preview.End, preview.FinalSpeed, fuel - preview.Fuel)));
            Assert.That(driver.Current, Is.SameAs(b.Headquarters));
            var committed = s.Space;
            Assert.That(s.Crew.TryDamage(b.Generator), Is.True);
            int remaining = s.Crew.RepairKits;
            Assert.That(s.Preview(MarchOrder.Forward).Restriction, Is.EqualTo(MarchRestriction.Stations));
            Assert.That(s.TryAdvance(1, MarchOrder.Reverse), Is.False);
            Assert.That(s.Space, Is.SameAs(committed));
            Assert.That(s.Crew.RepairKits, Is.EqualTo(remaining));
            Assert.That(s.Crew.IsFailed(b.Generator), Is.True);
            Assert.That(driver.Current, Is.SameAs(b.Headquarters));
            Assert.That((s.Phase, s.Distance, b.FuelUnits), Is.EqualTo((1, preview.End, fuel - preview.Fuel)));
        }

        [Test]
        public void FlatRoadCruiseConsumesFuelAndReversingRequiresAStop()
        {
            var s = new FirstMarchScenario(new FirstMarchRoad(_ => 0));
            for (int i = 0; i < 8; i++) Advance(s, MarchOrder.Forward);
            decimal cruise = s.Speed;
            Assert.That(cruise, Is.GreaterThan(0));
            Advance(s, MarchOrder.Forward);
            Assert.That(s.Speed, Is.EqualTo(cruise));
            Assert.That(s.Last.End - s.Last.Start, Is.EqualTo(cruise));
            Assert.That(s.Last.Fuel, Is.EqualTo(s.Battery.FuelPerTurn));
            int fuel = s.Battery.FuelUnits;
            for (int i = 0; i < 8 && s.Speed > 0; i++)
            {
                decimal initial = s.Speed;
                Advance(s, MarchOrder.Reverse);
                Assert.That(s.Speed, Is.InRange(0m, initial));
                Assert.That(s.Last.End, Is.GreaterThan(s.Last.Start));
                Assert.That(s.Battery.FuelUnits, Is.EqualTo(fuel));
            }
            Assert.That(s.Speed, Is.Zero);
            Advance(s, MarchOrder.Reverse);
            Assert.That(s.Speed, Is.LessThan(0));
            Assert.That(s.Last.End, Is.LessThan(s.Last.Start));
            Assert.That(s.Space.TryGetParticipant(s.Battery.Hull.Id, out var participant), Is.True);
            Assert.That(participant.Geometry.Facing, Is.EqualTo(BattleFacing.Right));
            Advance(s, MarchOrder.Hold);
            Assert.That(s.Speed, Is.Zero);
        }

        [Test]
        public void SurveyIsPassableInBothDirectionsAndEveryStepIntegratesItsActualSpeed()
        {
            var s = new FirstMarchScenario();
            var road = s.Road;
            Assert.That(road.Passable(0, FirstMarchRoad.End), Is.True);
            Assert.That(road.Passable(FirstMarchRoad.End, 0), Is.True);
            Assert.That(road.Passable(-.01m, 1), Is.False);
            Assert.That(road.Passable(0, FirstMarchRoad.End + .01m), Is.False);
            bool uphill = false, downhill = false, bump = false;
            void Traverse(MarchOrder order, decimal destination)
            {
                for (int step = 0; step < 140 && s.Distance != destination; step++)
                {
                    decimal previous = s.Distance, speed = s.Speed;
                    Advance(s, order);
                    Assert.That(s.Last.Restriction, Is.EqualTo(MarchRestriction.None));
                    decimal integrated = (speed + s.Speed) / 2;
                    Assert.That(Math.Abs(s.Distance - previous - integrated), Is.LessThan(.00001m), $"phase {s.Phase}");
                    Assert.That(s.Distance, Is.InRange(0m, (decimal)FirstMarchRoad.End));
                    var pose = road.At(s.Distance);
                    uphill |= pose.Grade > .03m;
                    downhill |= pose.Grade < -.03m;
                    bump |= s.Distance < 80 && pose.SuspensionTravel > .1m;
                    Assert.That(Math.Abs(pose.Grade), Is.LessThanOrEqualTo(FirstMarchRoad.GradeLimit));
                    Assert.That(pose.SuspensionTravel, Is.LessThanOrEqualTo(FirstMarchRoad.TravelLimit));
                    Assert.That(s.Space.TryGetParticipant(s.Battery.Hull.Id, out var vehicle), Is.True);
                    // BattleSpace sums deltas at a different origin, which
                    // can round the last decimal place differently.
                    Assert.That(vehicle.Position.X, Is.EqualTo(s.Distance + FirstMarchRoad.HalfWidth).Within(.000000000001m));
                    Assert.That(vehicle.Position.Y, Is.EqualTo(pose.DeckY).Within(.000000000001m));
                }
                Assert.That(s.Distance, Is.EqualTo(destination));
                Assert.That(s.Speed, Is.Zero);
                var edge = s.Preview(order);
                Assert.That(edge.Restriction, Is.EqualTo(MarchRestriction.Boundary));
                Assert.That(edge.Fuel, Is.Zero);
            }
            Traverse(MarchOrder.Forward, FirstMarchRoad.End);
            Traverse(MarchOrder.Reverse, 0);
            Assert.That(uphill && downhill && bump, Is.True);
        }

        [Test]
        public void AShortUnsafeSectionCannotBeSkippedEvenWithTwoSafeEndpoints()
        {
            var road = new FirstMarchRoad(x => x >= 46 && x <= 47 ? 4m : 0m);
            Assert.That(road.Passable(0, 0) && road.Passable(55, 55), Is.True);
            Assert.That(road.Passable(0, 55) || road.Passable(55, 0), Is.False);
            var s = new FirstMarchScenario(road);
            int fuel = s.Battery.FuelUnits;
            var original = s.Space;
            Assert.That(s.Preview(MarchOrder.Forward).Restriction, Is.EqualTo(MarchRestriction.Terrain));
            Advance(s, MarchOrder.Forward);
            Assert.That(s.Last.Restriction, Is.EqualTo(MarchRestriction.Terrain));
            Assert.That((s.Distance, s.Speed, s.Battery.FuelUnits), Is.EqualTo((0m, 0m, fuel)));
            Assert.That(s.Space, Is.SameAs(original));
        }

        [Test]
        public void ExhaustedFuelAllowsBrakingButNoFurtherThrust()
        {
            var s = new FirstMarchScenario();
            var b = s.Battery;
            Assert.That(b.TryConsumeFuel(b.FuelUnits - b.FuelPerTurn), Is.True);
            Advance(s, MarchOrder.Forward);
            Assert.That(b.FuelUnits, Is.Zero);
            Assert.That(s.Speed, Is.GreaterThan(0));
            Advance(s, MarchOrder.Forward);
            Assert.That(s.Last.Restriction, Is.EqualTo(MarchRestriction.Fuel));
            Assert.That(s.Last.End, Is.GreaterThan(s.Last.Start));
            Assert.That((s.Speed, b.FuelUnits), Is.EqualTo((0m, 0)));
            decimal stopped = s.Distance;
            Advance(s, MarchOrder.Forward);
            Advance(s, MarchOrder.Reverse);
            Assert.That((s.Distance, s.Speed, b.FuelUnits), Is.EqualTo((stopped, 0m, 0)));
        }

        [Test]
        public void APatchedBatteryCanWithdrawFromTheFarEndOnTheOriginalTank()
        {
            var s = new FirstMarchScenario();
            for (int i = 0; i < 80 && s.Distance < FirstMarchRoad.End; i++)
                Advance(s, MarchOrder.Forward);
            Assert.That(s.Distance, Is.EqualTo(FirstMarchRoad.End));
            Assert.That(s.Crew.TryDamage(s.Battery.Helm), Is.True);
            Advance(s, MarchOrder.Hold);
            Advance(s, MarchOrder.Hold);
            Assert.That(s.Crew.CanRetreat && s.Crew.SlowOnly, Is.True);
            int balance = s.Battery.FuelUnits;
            for (int i = 0; i < 320 && s.Distance > 0; i++)
            {
                var previous = s.Distance;
                Advance(s, MarchOrder.Reverse);
                Assert.That(s.Distance, Is.LessThan(previous));
                Assert.That(s.Speed, Is.InRange(-FirstMarchScenario.WithdrawalSpeed, 0m));
                Assert.That(s.Last.Fuel, Is.EqualTo(0).Or.EqualTo(40));
                if (s.Speed < 0 && s.Speed <= s.Last.InitialSpeed)
                    Assert.That(s.Last.Fuel, Is.EqualTo(40));
                balance -= s.Last.Fuel;
                Assert.That(s.Battery.FuelUnits, Is.EqualTo(balance));
            }
            Assert.That((s.Distance, s.Speed), Is.EqualTo((0m, 0m)));
            Assert.That(balance, Is.Positive);
        }

        [Test]
        public void LastEmergencyRationRunsTheGeneratorAndTractionOnlyOnce()
        {
            var s = new FirstMarchScenario();
            for (int i = 0; i < 5; i++) Advance(s, MarchOrder.Forward);
            while (s.Speed > 0) Advance(s, MarchOrder.Hold);
            Assert.That(s.Crew.TryDamage(s.Battery.Generator), Is.True);
            Advance(s, MarchOrder.Hold);
            Advance(s, MarchOrder.Hold);
            Assert.That(s.Battery.TryConsumeFuel(s.Battery.FuelUnits - 40), Is.True);
            Assert.That(s.Crew.CanRetreat, Is.True);
            Assert.That(s.Preview(MarchOrder.Reverse).Fuel, Is.EqualTo(40));
            Advance(s, MarchOrder.Reverse);
            Assert.That(s.Battery.FuelUnits, Is.Zero);
            Assert.That(s.Crew.CanRetreat, Is.False);
            Assert.That(s.Preview(MarchOrder.Reverse).Restriction, Is.EqualTo(MarchRestriction.Fuel));
        }

        [Test]
        public void BrokenHelmNeedsAPatchThenAStaffingPhaseAndOnlyPermitsSlowWithdrawal()
        {
            var s = new FirstMarchScenario();
            var b = s.Battery;
            for (int i = 0; i < 6; i++) Advance(s, MarchOrder.Forward);
            for (int i = 0; i < 8 && s.Speed > 0; i++) Advance(s, MarchOrder.Hold);
            Assert.That(s.Speed, Is.Zero);
            Assert.That(s.Crew.TryDamage(b.Helm), Is.True);
            Assert.That(s.Crew.TryPatch(b.Helm), Is.True);
            Assert.That(s.Preview(MarchOrder.Reverse).Restriction, Is.EqualTo(MarchRestriction.Stations));
            Advance(s, MarchOrder.Hold);
            Assert.That(s.Crew.IsPatched(b.Helm), Is.True);
            Assert.That(s.Crew.CanRetreat, Is.False);
            Advance(s, MarchOrder.Hold);
            Assert.That(s.Crew.SlowOnly && s.Crew.CanRetreat, Is.True);
            decimal start = s.Distance;
            Advance(s, MarchOrder.Forward);
            Assert.That(s.Last.Restriction, Is.EqualTo(MarchRestriction.None));
            Assert.That(s.Distance, Is.GreaterThan(start));
            Assert.That(s.Speed, Is.EqualTo(FirstMarchScenario.WithdrawalSpeed));
            Assert.That(s.Last.Fuel, Is.EqualTo(40));
            Advance(s, MarchOrder.Reverse);
            Assert.That(s.Speed, Is.Zero);
            Assert.That(s.Last.Fuel, Is.Zero);
            for (int i = 0; i < 4; i++)
            {
                Advance(s, MarchOrder.Reverse);
                Assert.That(s.Speed, Is.LessThan(0));
                Assert.That(Math.Abs(s.Speed), Is.LessThanOrEqualTo(FirstMarchScenario.WithdrawalSpeed));
            }
            Assert.That(s.Distance, Is.LessThan(start));
        }

        [Test]
        public void RemovingATrackCannotChangeTheSupportOfAnotherHullOnTheSameRoad()
        {
            var survey = new FirstMarchRoad();
            var full = new FirstMarchScenario(survey);
            var stripped = new FirstMarchScenario(survey);
            var drive = stripped.Battery.Drives.Single(m => m.Position.X == 12);
            var original = survey.At(17);
            Assert.That(stripped.TryRefit(drive.Position), Is.True);
            Assert.That(stripped.Road.At(17).Grade, Is.Not.EqualTo(original.Grade));
            Assert.That(full.Road.At(17), Is.EqualTo(original));
            Assert.That(survey.At(17), Is.EqualTo(original));
            Assert.That(stripped.TryRefit(drive.Position), Is.True);
            Assert.That(stripped.Road.At(17), Is.EqualTo(original));
        }

        [Test]
        public void StationaryRefitReturnsTheSameCrewAndRestoresReadiness()
        {
            var s = new FirstMarchScenario();
            var b = s.Battery;
            var address = b.Helm.Position;
            var team = s.Crew.Assignments.Single(a => a.Current == b.Helm);
            var brigade = team.Brigade;
            Assert.That(s.TryRefit(address), Is.True);
            Assert.That(b.Helm, Is.Null);
            Assert.That(team.Current, Is.Null);
            Assert.That(b.Assess().CanMarch, Is.False);
            Assert.That(s.TryRefit(address), Is.True);
            Assert.That(team.Brigade, Is.SameAs(brigade));
            Assert.That(team.Current, Is.SameAs(b.Helm));
            Assert.That(b.Helm.WorkingBrigadeIds, Does.Contain(brigade.Id));
            Assert.That(b.Assess().CanMarch, Is.True);
            Advance(s, MarchOrder.Forward);
            Assert.That(s.TryRefit(address), Is.False);
            Assert.That(b.Helm, Is.Not.Null);
            Assert.That(s.Removed, Is.Null);
        }

        [Test]
        public void SeparationUsesBothHalfWidthsAndRejectsCrossingIncludingStationaryBases()
        {
            var large = new Bastion("Large", 16, 4);
            var small = new Bastion("Small", 6, 2);
            Guid side = Guid.NewGuid();
            BattleSpace At(decimal x, decimal y, int plane = 0, bool stationary = false)
            {
                var a = BattleParticipant.FromBastion(large, side, new BattlePosition(x, 0),
                    new BattleGeometry(48, 8, BattleFacing.Right));
                var geometry = new BattleGeometry(18, 4, BattleFacing.Left);
                var b = stationary
                    ? BattleParticipant.FromStationaryBase(small, side, new BattlePosition(y, 0), geometry)
                    : BattleParticipant.FromBastion(small, side, new BattlePosition(y, 0), geometry);
                return new BattleSpace(new[] { a, b.WithPlane(plane) });
            }
            bool Clear(BattleSpace before, BattleSpace after) => FirstMarchRoad.KeepsSeparation(before, after, 2);
            var original = At(0, 60);
            Assert.That(Clear(original, At(24.99m, 60)), Is.True);
            Assert.That(Clear(original, At(25, 60)), Is.False);
            Assert.That(Clear(At(25, 60), original), Is.False);
            Assert.That(Clear(original, At(60, 0)), Is.False);
            Assert.That(Clear(At(0, 60, 1), At(60, 0, 1)), Is.True);
            Assert.That(Clear(original, At(60, 0, 1)), Is.False);
            var depot = At(0, 60, stationary: true);
            Assert.That(Clear(depot, At(24, 60, stationary: true)), Is.True);
            Assert.That(Clear(depot, At(26, 60, stationary: true)), Is.False);
            Assert.That(Clear(depot, At(120, 60, stationary: true)), Is.False);
        }
    }
}
