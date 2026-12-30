using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class ManeuverRangeTests
    {
        private static GunneryOrder Drive(MarchOrder course = MarchOrder.Forward) =>
            new(0, fire:false, course:course);
        private static GunneryOrder Hold => Drive(MarchOrder.Hold);
        private static GunneryOrder Search => new(0, fire:false, scout:ScoutOrder.Send,
            engineers:true, search:true);
        private static GunneryRange Range(bool practice = true) => new(practice, 24, mobile:true);

        private static void Run(GunneryRange r, int phases, GunneryOrder order)
        {
            while (phases > 0)
            {
                int n = Math.Min(12, phases);
                Assert.That(r.Issue(r.Time, n, order), Is.True);
                for (int i=0; i<n; i++) Assert.That(r.Advance(r.Time), Is.True);
                Assert.That(r.Resolving, Is.False);
                phases -= n;
            }
        }

        [Test]
        public void MobileOrdersAreOptInAndDoNotExpandTheOldStrip()
        {
            var old = new GunneryRange(true, 24);
            var mobile = Range();
            Assert.That(old.Extent, Is.EqualTo(1600));
            Assert.That(mobile.Extent, Is.EqualTo(3600));
            Assert.That(old.SetMovingTarget(null,true) || old.SetWeather(null,RangeWeather.Rain), Is.False);
            Assert.That(old.Own.MinimumX, Is.EqualTo(old.Own.MaximumX));
            foreach (var order in new[] { Drive(), Search, new GunneryOrder(3600) })
            {
                Assert.That(old.Issue(null, 1, order), Is.False);
                Assert.That(order.ValidFor(mobile.Own), Is.True);
            }
            Assert.That(old.Tick, Is.Zero);
            Assert.That(mobile.TryForecast(new GunneryOrder(3600), out _), Is.True);
            foreach (var order in new[] { Drive((MarchOrder)99), new GunneryOrder(3601),
                         new GunneryOrder(2690,search:true) })
                Assert.That(mobile.Issue(null, 1, order), Is.False);
            Assert.That(mobile.Time, Is.Null);
        }

        [Test]
        public void InterruptPaysOnlyTheSingleReactionStepAndPauseCannotSpendFuel()
        {
            var r = Range();
            int fuel = r.Own.Fuel;
            var preview = r.Own.PreviewMove(MarchOrder.Forward);
            Assert.That(preview.Fuel, Is.EqualTo(r.Own.Equipment.FuelPerTurn));
            Assert.That(r.Issue(null, 12, Drive()), Is.True);
            var token = r.Time;
            Assert.That(r.Interrupt(token), Is.True);
            Assert.That(r.Own.Fuel, Is.EqualTo(fuel));
            Assert.That(r.Advance(token), Is.True);
            Assert.That(r.Resolving, Is.False);
            Assert.That(r.Last.Interrupted, Is.True);
            Assert.That(r.Last.Movement, Is.EqualTo(preview));
            Assert.That(r.Advance(token) || r.Advance(r.Time) || r.Issue(token, 2, Drive()), Is.False);
            Assert.That(r.SetMovingTarget(token,true) || r.SetWeather(token, RangeWeather.EastWind), Is.False);
            Assert.That(r.Own.Center, Is.EqualTo(preview.To));
            Assert.That(r.Own.Speed, Is.EqualTo(preview.Speed));
            Assert.That(r.Own.Fuel, Is.EqualTo(fuel-preview.Fuel));
        }

        [Test]
        public void ReversingRequiresBrakingToRestBeforePayingForReverseThrust()
        {
            var r = Range();
            Run(r, 6, Drive());
            int fuel = r.Own.Fuel;
            decimal start = r.Own.Center;
            Assert.That(r.Own.Speed, Is.EqualTo(FirstMarchScenario.CruiseSpeed));
            Run(r, 4, Drive(MarchOrder.Reverse));
            Assert.That(r.Own.Center, Is.GreaterThan(start));
            Assert.That(r.Own.Speed, Is.Zero);
            Assert.That(r.Own.Fuel, Is.EqualTo(fuel));
            Run(r, 1, Drive(MarchOrder.Reverse));
            Assert.That(r.Last.Movement.Travel, Is.Negative);
            Assert.That(r.Own.Fuel, Is.EqualTo(fuel-r.Own.Equipment.FuelPerTurn));
            Run(r, 1, Hold);
            Assert.That(r.Own.Speed, Is.Zero);
            Assert.That(r.Last.Movement.Fuel, Is.Zero);
        }

        [Test]
        public void QuarryStopsBothHullsAndTheTargetTurnsBackUntilItsRealTankRunsDry()
        {
            var r = Range();
            Assert.That(r.SetMovingTarget(null,true), Is.True);
            Run(r, 190, Drive());
            Assert.That(r.Own.Center, Is.EqualTo(RangeIntel.GapWest-GunneryBattery.StandOff));
            Assert.That(r.IdentifiedX, Is.EqualTo(RangeIntel.GapEast+GunneryBattery.StandOff));
            Assert.That(r.Own.Speed, Is.Zero);
            Assert.That(r.Last.Movement.Restriction, Is.EqualTo(MarchRestriction.Terrain));
            int remaining = r.Own.Fuel;
            decimal eastBank = r.IdentifiedX.Value;
            Run(r, 20, Drive());
            decimal target = r.IdentifiedX.Value;
            Assert.That(target, Is.GreaterThan(eastBank));
            Run(r, 3, Drive());
            Assert.That(r.IdentifiedX, Is.EqualTo(target));
            Assert.That(r.Own.Fuel, Is.EqualTo(remaining));
            Run(r, 20, Drive(MarchOrder.Reverse));
            Assert.That(r.Own.Fuel, Is.Zero);
            Assert.That(r.Own.Speed, Is.Zero);
            Assert.That(r.Last.Movement.Restriction, Is.EqualTo(MarchRestriction.Fuel));
            Run(r, 3, new GunneryOrder(2850));
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.NoPower));
            Assert.That(r.Own.Shots, Is.Zero);
            Assert.That(r.Own.Rounds, Is.EqualTo(8));
        }

        [Test]
        public void RearBoundaryDoesNotSpendFuelAtRestAndAllowsDrivingAway()
        {
            var r = Range();
            Run(r, 84, Drive(MarchOrder.Reverse));
            Assert.That(r.Own.Center, Is.EqualTo(GunneryBattery.StandOff));
            Assert.That(r.Own.Speed, Is.Zero);
            Assert.That(r.Last.Movement.Restriction, Is.EqualTo(MarchRestriction.Boundary));
            int fuel = r.Own.Fuel;
            Run(r, 2, Drive(MarchOrder.Reverse));
            Assert.That(r.Own.Fuel, Is.EqualTo(fuel));
            Run(r, 1, Drive());
            Assert.That(r.Own.Center, Is.GreaterThan(r.Own.MinimumX));
        }

        [Test]
        public void FailedHelmStopsTractionUntilThePhaseFollowingThePatch()
        {
            var r = Range();
            int fuel = r.Own.Fuel;
            var helm = r.Own.Equipment.Helm;
            helm.ApplyDamage(84);
            Run(r, 1, Hold);
            Assert.That(r.Own.PreviewMove(MarchOrder.Forward).Restriction, Is.EqualTo(MarchRestriction.Stations));
            for (int i=0; i<16 && r.Own.Repair.State != DamageControlState.Patched; i++)
                Run(r, 1, Drive());
            Assert.That(r.Own.Repair.State, Is.EqualTo(DamageControlState.Patched));
            Assert.That(r.Own.Layout.Crew.IsPatched(helm), Is.True);
            Assert.That(r.Own.Center, Is.EqualTo(r.Own.Origin));
            Assert.That(r.Own.Fuel, Is.EqualTo(fuel));
            Run(r, 4, Drive());
            Assert.That(r.Own.Speed, Is.EqualTo(FirstMarchScenario.WithdrawalSpeed));
            Assert.That(r.Own.Fuel, Is.EqualTo(fuel-4*r.Own.Equipment.WithdrawalFuelPerTurn));
        }

        [Test]
        public void CalibrationCrewFiresTwiceAtAnAdvancingPlayerWithoutRestartingAim()
        {
            var r = Range();
            Assert.That(r.OrderPair(null), Is.True);
            Run(r, 12, Drive());
            Assert.That(r.ProofRemaining, Is.Zero);
            var launches = r.Journal.Where(p => p.Flights.Any(f => !f.Friendly && f.Age==0));
            Assert.That(launches.Select(p => p.Tick), Is.EqualTo(new[] {3,8}));
        }

        [Test]
        public void NearLimitMaySlideAcrossTheSelectedAreaWithoutRestartingAim()
        {
            var r = Range();
            var area = new GunneryOrder(570,180,course:MarchOrder.Forward);
            decimal lower = area.Lower(r.Own);
            Run(r, 12, area);
            Assert.That(area.Lower(r.Own), Is.GreaterThan(lower));
            var launches = r.Journal.Where(p => p.Work==GunneryWork.Fire);
            Assert.That(launches.Select(p => p.Tick), Is.EqualTo(new[] {3,8}));
            Assert.That(r.Own.Rounds, Is.EqualTo(6));
        }

        [Test]
        public void LeavingThePermittedArcDuringPreparationCannotConsumeAShell()
        {
            var r = Range();
            Run(r, 5, new GunneryOrder(r.Own.Center+70, course:MarchOrder.Forward));
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.OutOfArc));
            Assert.That(r.Own.Rounds, Is.EqualTo(8));
            Assert.That(r.Journal.SelectMany(p => p.Flights), Is.Empty);
        }

        [Test]
        public void RepeatedPredictionsDoNotChangeTheSeededSalvoOrMoveTheMuzzleAfterLaunch()
        {
            var a = Range();
            var b = Range();
            var order = new GunneryOrder(3240, 100, course:MarchOrder.Forward);
            foreach (var r in new[] {a,b})
            {
                Assert.That(r.SetWeather(null, RangeWeather.Rain), Is.True);
                Assert.That(r.SetMovingTarget(null,true), Is.True);
                Assert.That(r.Issue(null, 12, order), Is.True);
            }
            for (int i=0; i<12; i++)
            {
                Assert.That(a.TryForecast(order, out var forecast), Is.True);
                Assert.That(a.ForecastSpread(order), Is.GreaterThan(a.ForecastSpread(new GunneryOrder(3240))));
                Assert.That(a.LeadPoint(50), Is.Not.Null);
                Assert.That(a.Advance(a.Time) && b.Advance(b.Time), Is.True);
                Assert.That(a.Own.Fuel, Is.EqualTo(b.Own.Fuel));
                Assert.That(a.Last.Movement, Is.EqualTo(b.Last.Movement));
                Assert.That(a.Last.Flights.Select(f => f.Arc), Is.EqualTo(b.Last.Flights.Select(f => f.Arc)));
                if (a.Last.Work == GunneryWork.Fire)
                    Assert.That(a.Last.Flights.Single(f => f.Age==0).Arc.Muzzle, Is.EqualTo(forecast.Muzzle));
            }
            var first = a.Journal.First(p => p.Work==GunneryWork.Fire);
            Assert.That(a.Last.Flights.First().Arc, Is.EqualTo(first.Flights.Single().Arc));
            Assert.That(a.Last.Movement.From, Is.GreaterThan(first.Movement.To));
        }

        [TestCase(RangeWeather.EastWind)]
        [TestCase(RangeWeather.WestWind)]
        [TestCase(RangeWeather.Calm)]
        public void LeadAccountsForTheCurrentDriftPreparationAndFlightTime(RangeWeather weather)
        {
            var r = Range();
            Assert.That(r.SetMovingTarget(null,true), Is.True);
            Run(r, 7, Hold);
            decimal calm = r.LeadPoint(50).Value;
            Assert.That(r.SetWeather(r.Time,weather), Is.True);
            decimal lead = r.LeadPoint(50).Value;
            Assert.That(lead, Is.LessThan(r.IdentifiedX.Value));
            Assert.That(Math.Sign(calm-lead), Is.EqualTo(Math.Sign(GunneryWeather.Acceleration(weather))));
            var order = new GunneryOrder(lead);
            Assert.That(r.TryForecast(order, out var arc), Is.True);
            decimal t = (lead-arc.Muzzle.X)/arc.SpeedX;
            decimal intercept = r.IdentifiedX.Value + r.ObservedTravel.Value*(2+t);
            Assert.That(arc.At(t).X, Is.EqualTo(intercept).Within(.01m));
            Run(r, 3, order);
            Run(r, 16, Hold);
            Assert.That(r.Journal.SelectMany(p => p.Events).Single().Strike.Hit, Is.True);
        }

        [Test]
        public void SearchUsesOnlyPreviousOpticalFixesAndRecallRemovesTheLead()
        {
            var r = Range(false);
            Assert.That(r.SetEnemy(null,false), Is.True);
            Run(r, 1, Search);
            int count = 0;
            while (!r.Intel.Visual && count++ < 50)
            {
                Assert.That(r.Intel.Destination, Is.EqualTo(r.Extent-GunneryBattery.StandOff));
                Assert.That(r.IdentifiedX, Is.Null);
                Assert.That(r.EnemyAngle, Is.Null);
                Assert.That(r.ObservedTravel, Is.Null);
                Assert.That(r.LeadPoint(50), Is.Null);
                Run(r, 1, Hold);
            }
            Assert.That(r.Intel.Visual && r.Searching && r.Intel.BridgeKnown, Is.True);
            Assert.That(r.ObservedTravel, Is.Null);
            decimal seen = r.IdentifiedX.Value;
            Assert.That(r.Intel.Destination, Is.EqualTo(r.Extent-GunneryBattery.StandOff));
            Run(r, 1, Hold);
            Assert.That(r.Intel.Destination, Is.EqualTo(seen-64));
            Assert.That(r.ObservedTravel, Is.Zero);
            Run(r, 3, new GunneryOrder(0, fire:false, scout:ScoutOrder.Recall));
            Assert.That(r.Searching || r.Intel.Visual, Is.False);
            Assert.That(r.ObservedTravel, Is.Null);
            Assert.That(r.LeadPoint(50), Is.Null);
        }

        [Test]
        public void OfficerRespondsToTheShotThenRelocatesAndTheSearchPatrolFollows()
        {
            var r = Range(false);
            Assert.That(r.SetEnemy(null,false), Is.True);
            Run(r, 1, Search);
            Run(r, 47, Hold);
            decimal fix = r.IdentifiedX.Value;
            Assert.That(r.SetEnemy(r.Time,true), Is.True);
            Run(r, 12, new GunneryOrder(2333));
            var launch = r.Journal.First(p => p.Work==GunneryWork.Fire);
            var reply = r.Journal.First(p => p.Intel.Heard);
            Assert.That(reply.Tick, Is.EqualTo(launch.Tick+3));
            Assert.That(reply.Intel.IdentifiedX, Is.EqualTo(fix));
            Assert.That(reply.Flights.Any(f => !f.Friendly && f.Age==0), Is.True);
            Assert.That(r.IdentifiedX.Value, Is.LessThan(fix));
            Assert.That(r.ObservedTravel, Is.Negative);
            Assert.That(r.Intel.Destination.Value, Is.LessThan(fix-64));
            for (int i=1; i<r.Journal.Count; i++)
            {
                var previous = r.Journal[i-1].Intel;
                var current = r.Journal[i].Intel;
                if (previous.Tick >= reply.Tick && current.Destination != previous.Destination)
                    Assert.That(current.Destination, Is.EqualTo(previous.IdentifiedX-64));
            }
        }
    }
}
