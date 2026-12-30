using System;
using System.Linq;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class GunneryRangeTests
    {
        private static GunneryOrder Hold => new GunneryOrder(0, fire:false);

        private static void Run(GunneryRange range, int length, GunneryOrder order)
        {
            while (length > 0)
            {
                int n = Math.Min(12, length);
                Assert.That(range.Issue(range.Time, n, order), Is.True);
                for (int i=0; i<n; i++) Assert.That(range.Advance(range.Time), Is.True);
                Assert.That(range.Resolving, Is.False);
                length -= n;
            }
        }

        [TestCase(38, 250)]
        [TestCase(50, 1380)]
        [TestCase(65, 1600)]
        public void ChargeSolvesTheAimLineFromTheTipAndDescendsToGround(int angle, int x)
        {
            var r = new GunneryRange(true, 24);
            Assert.That(r.TryForecast(new GunneryOrder(x, angle:angle), out var arc), Is.True);
            Assert.That(arc.Muzzle.X, Is.GreaterThan(r.Own.Center+7));
            Assert.That(arc.Muzzle.Y, Is.GreaterThan(GunneryArc.AimHeight));
            Assert.That(arc.At(-1), Is.EqualTo(arc.Muzzle));
            decimal t = (x-arc.Muzzle.X)/arc.SpeedX;
            Assert.That(arc.At(t).Y, Is.EqualTo(GunneryArc.AimHeight).Within(.00001m));
            Assert.That(arc.At(arc.SpeedY/GunneryArc.Gravity).Y, Is.EqualTo(arc.Peak).Within(.00001m));
            Assert.That(arc.SpeedY-GunneryArc.Gravity*t, Is.Negative);
            Assert.That(arc.Endpoint, Is.GreaterThan(x));
            Assert.That(arc.At(arc.Duration+1).Y, Is.Zero);
            Assert.That(r.Tick, Is.Zero);
            Assert.That(r.Own.Shots, Is.Zero);
        }

        [Test]
        public void InvalidCommandsNeverStartTheClockOrChangeAim()
        {
            var r = new GunneryRange(true, 24);
            foreach (var invalid in new[] { default, new GunneryOrder(249), new GunneryOrder(1100, 181),
                new GunneryOrder(1700), new GunneryOrder(800,-1), new GunneryOrder(950,0,49) })
            {
                Assert.That(r.TryForecast(invalid, out _), Is.False);
                Assert.That(r.Issue(null, 5, invalid), Is.False);
            }
            Assert.That(r.Issue(null, 0, Hold) || r.Issue(null, 13, Hold), Is.False);
            Assert.That(r.Time, Is.Null);
            Assert.That(r.Journal, Is.Empty);
            Assert.That(r.Own.Rounds, Is.EqualTo(8));
            Assert.That(r.Own.Angle, Is.EqualTo(50));
        }

        [Test]
        public void InterruptPaysOneReactionAndReplayedTokensCannotFireTwice()
        {
            var r = new GunneryRange(true, 24);
            var order = new GunneryOrder(1380);
            Assert.That(r.Issue(null, 12, order), Is.True);
            Assert.That(r.Advance(r.Time), Is.True);
            Assert.That(r.Advance(r.Time), Is.True);
            var token = r.Time;
            Assert.That(r.Interrupt(token), Is.True);
            Assert.That(r.Interrupt(token), Is.False);
            Assert.That(r.Advance(token), Is.True);
            Assert.That(r.Last.Interrupted, Is.True);
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.Fire));
            Assert.That(r.Advance(token) || r.Issue(token, 2, order) || r.Advance(r.Time), Is.False);
            Assert.That(r.Last.Tick, Is.EqualTo(3));
            Assert.That(r.Own.Shots, Is.EqualTo(1));
            var arc = r.Last.Flights.Single().Arc;
            Run(r, 8, Hold);
            Assert.That(r.Journal[3].Work, Is.EqualTo(GunneryWork.Reload));
            Assert.That(r.Journal[4].Work, Is.EqualTo(GunneryWork.Reload));
            var hit = r.Last.Events.Single();
            Assert.That(hit.Strike.Hit && hit.Friendly, Is.True);
            Assert.That(hit.Strike.Point, Is.EqualTo(arc.At(r.Last.Tick - 3 + hit.Time)));
            Assert.That(hit.Strike.Point.Y, Is.GreaterThanOrEqualTo(GunneryArc.Deck));
            Assert.That(r.Own.Rounds, Is.EqualTo(7));
        }

        [TestCase(0, 100)]
        [TestCase(90, 0)]
        [TestCase(90, 180)]
        public void ChangingOnlyTheZoneRequiresLayingAgain(int from, int to)
        {
            var r = new GunneryRange(true, 24);
            Run(r, 2, new GunneryOrder(1380, from));
            Run(r, 2, new GunneryOrder(1380, to));
            Assert.That(r.Journal[2].Work, Is.EqualTo(GunneryWork.Aim));
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.Fire));
        }

        [Test]
        public void ChoosingAnotherElevationRebuildsTheSolutionButLeavesFlyingShellsAlone()
        {
            var r = new GunneryRange(true, 24);
            Run(r, 7, new GunneryOrder(1380));
            var shot = r.Last.Flights.Single().Arc;
            Run(r, 3, new GunneryOrder(1380, angle:65));
            Assert.That(r.Journal[7].Work, Is.EqualTo(GunneryWork.Prepare));
            Assert.That(r.Last.Flights.First().Arc, Is.EqualTo(shot));
            Assert.That(r.Last.Flights.Last().Arc.Peak, Is.GreaterThan(shot.Peak));
            Assert.That(r.Last.Flights.Last().Arc.Duration, Is.GreaterThan(shot.Duration));
        }

        [Test]
        public void AimingAtAnAreaVariesTheLayWhilePointFireKeepsOnlyMechanicalDispersion()
        {
            decimal MaxError(int radius)
            {
                var r = new GunneryRange(true, 24);
                Run(r, 38, new GunneryOrder(950, radius));
                var shots = r.Journal.SelectMany(p => p.Flights).Where(f => f.Age==0).ToArray();
                Assert.That(shots.Length, Is.EqualTo(8));
                return shots.Max(f => Math.Abs(f.Arc.Endpoint - 950));
            }
            Assert.That(MaxError(0), Is.LessThan(15));
            Assert.That(MaxError(120), Is.InRange(20m, 135m));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LoadingUsesTwoPhasesAndOnlyCalibrationReplenishesReserve(bool practice)
        {
            var r = new GunneryRange(practice, 24);
            if (!practice) Assert.That(r.SetEnemy(null, false), Is.True);
            var order = new GunneryOrder(850);
            Run(r, 38, order);
            Assert.That(r.Own.Rounds, Is.Zero);
            Assert.That(r.Own.Shots, Is.EqualTo(8));
            Run(r, 3, order);
            Assert.That(r.Own.Work, Is.EqualTo(GunneryWork.Supply));
            Assert.That(r.Own.FeedProgress, Is.EqualTo(1));
            Assert.That(r.Own.Magazines, Is.EqualTo(2));
            Run(r, 1, order);
            Assert.That(r.Own.Rounds, Is.EqualTo(8));
            Assert.That(r.Own.Magazines, Is.EqualTo(practice ? 2 : 1));
            Run(r, 96, order);
            Assert.That(r.Journal.Count, Is.EqualTo(64));
            Assert.That(r.Journal.First().Tick, Is.EqualTo(75));
            if (practice) Assert.That(r.Own.Shots, Is.GreaterThan(24));
            else
            {
                Assert.That(r.Own.Work, Is.EqualTo(GunneryWork.Empty));
                Assert.That(r.Own.Shots, Is.EqualTo(24));
                Assert.That(r.Own.Magazines, Is.Zero);
            }
        }

        [Test]
        public void CalibratedPairInterruptsGunCrewAndTheirOrderResumesAfterActualRepair()
        {
            var r = new GunneryRange(true, 24);
            var gun = r.Own.Equipment.TurretPost;
            var order = new GunneryOrder(1380);
            Assert.That(r.OrderPair(null), Is.True);
            Assert.That(r.OrderPair(null), Is.False);
            Run(r, 16, order);
            var first = r.Journal[10].Events.Single(e => !e.Friendly).Strike;
            var second = r.Last.Events.Single(e => !e.Friendly).Strike;
            Assert.That(first.ModuleId, Is.EqualTo(gun.Id));
            Assert.That(first.PlateDamage, Is.EqualTo(42));
            Assert.That(first.Damage + second.Damage, Is.EqualTo(84));
            Assert.That(r.Own.Operable, Is.False);
            Assert.That(r.Own.Repair.LocalMorale, Is.LessThan(r.Journal[10].Repair.LocalMorale));
            Assert.That(r.Prioritize(r.Time, Guid.NewGuid()), Is.False);
            Assert.That(r.Prioritize(r.Time, gun.Id), Is.True);
            Assert.That(r.Issue(r.Time, 12, order), Is.True);
            Assert.That(r.Prioritize(r.Time, null), Is.False);
            while (r.Resolving) Assert.That(r.Advance(r.Time), Is.True);
            Assert.That(r.Journal.Skip(16).Take(10).All(p => p.Work==GunneryWork.NoCrew), Is.True);
            Assert.That(r.Journal[25].Repair.State, Is.EqualTo(DamageControlState.Patched));
            Assert.That(r.Own.Operable, Is.True);
            Assert.That(gun.CurrentDurability, Is.EqualTo(36));
            Assert.That(r.Own.Repair.Kits, Is.EqualTo(2));
            Assert.That(r.Own.PriorityId, Is.Null);
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.Fire));
            Assert.That(r.Own.Shots, Is.EqualTo(4));
        }

        [Test]
        public void CalibrationCrewCanLoadMoreThanThreeMagazinesWithoutLeavingAnUnfinishablePair()
        {
            var r = new GunneryRange(true, 24);
            for (int i=0; i<13; i++)
            {
                Assert.That(r.OrderPair(r.Time), Is.True);
                Run(r, 12, Hold);
                Assert.That(r.ProofRemaining, Is.Zero);
            }
        }

        [Test]
        public void GroundBurstsOnTheFarEdgeAreAsUnconfirmedAsHitsWithoutOptics()
        {
            var r = new GunneryRange(false, 24);
            Assert.That(r.SetEnemy(null, false), Is.True);
            Run(r, 10, new GunneryOrder(1102, fire:false, scout:ScoutOrder.Send));
            Run(r, 3, new GunneryOrder(1160));
            Run(r, 12, Hold);
            Assert.That(r.Intel.PatrolX, Is.EqualTo(1102));
            Assert.That(r.Intel.Visual, Is.False);
            Assert.That(r.Journal.SelectMany(p => p.Events), Is.Empty);
        }

        [Test]
        public void LosingRadioBreaksBothRelaysButLocalListeningAndThePatrolContinue()
        {
            var r = new RangeIntel(0, 1600, 300, 1200);
            for (int i=1;i<=9;i++)
                Assert.That(r.Advance(i, new RangeIntelInput(300,false,ScoutOrder.Send,1150),
                    new RangeIntelInput(1200,false,ScoutOrder.Send,350)), Is.True);
            Assert.That(r.West.Visual && r.East.Visual, Is.True);
            Assert.That(r.Advance(10, new RangeIntelInput(300,true,radioOffline:true),
                new RangeIntelInput(1200,true,radioOffline:true)), Is.True);
            Assert.That(r.West.Visual || r.East.Visual, Is.False);
            Assert.That(r.West.Heard && r.East.Heard, Is.True);
            Assert.That(r.West.PatrolX, Is.EqualTo(1150));
            Assert.That(r.Advance(11, new RangeIntelInput(300,false), new RangeIntelInput(1200,false)), Is.True);
            Assert.That(r.West.Visual && r.East.Visual, Is.True);
        }
    }
}
