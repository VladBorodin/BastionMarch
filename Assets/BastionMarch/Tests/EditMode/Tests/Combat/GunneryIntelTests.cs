using System;
using System.Linq;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class GunneryIntelTests
    {
        private static GunneryOrder Scout(decimal x, ScoutOrder command = ScoutOrder.Send) =>
            new GunneryOrder(x, fire: false, scout: command);

        private static void Run(GunneryRange range, int phases, GunneryOrder? order = null)
        {
            Assert.That(range.Issue(range.Time, phases, order ?? Scout(0, ScoutOrder.Keep)), Is.True);
            for (int i = 0; i < phases; i++)
                Assert.That(range.Advance(range.Time), Is.True);
            Assert.That(range.Resolving, Is.False);
        }

        private static void Hidden(GunneryRange range)
        {
            Assert.That(range.IdentifiedX, Is.Null);
            Assert.That(range.EnemyAngle, Is.Null);
            Assert.That(range.Intel.Snapshot.Contacts, Is.Empty);
            Assert.That(range.Intel.Snapshot.Structures, Is.Empty);
            Assert.That(range.Journal.SelectMany(r => r.Flights).Any(f => !f.Friendly), Is.False);
        }

        [Test]
        public void BothBatteriesStartBlindAndTheOfficerWillNotOpenFireInSilence()
        {
            var range = new GunneryRange(false, 24);
            Assert.That(range.EnemyEnabled, Is.True);
            Hidden(range);
            Assert.That(range.Intel.MinX ?? range.Intel.MaxX ?? range.Intel.EnemyPatrolX, Is.Null);
            Assert.That(range.OrderPair(null), Is.False);
            Run(range, 12);
            Run(range, 12);
            Hidden(range);
            Assert.That(range.Own.Shots, Is.Zero);
            Assert.That(range.Journal.All(r => !r.Intel.Heard && !r.Intel.MinX.HasValue &&
                !r.Intel.EnemyPatrolX.HasValue && r.Events.Count == 0 && r.Flights.Count == 0), Is.True);
        }

        [Test]
        public void FirstReplyUsesAReportedSectorAndTheOpposingPatrolGoesToItsMidpoint()
        {
            var range = new GunneryRange(false, 24);
            Run(range, 12, new GunneryOrder(850));
            var launch = range.Journal.First(r => r.Work == GunneryWork.Fire);
            var first = range.Journal.First(r => r.Intel.Heard);
            Assert.That(first.Tick, Is.EqualTo(launch.Tick + 3));
            Assert.That(first.Intel.MaxX - first.Intel.MinX, Is.EqualTo(240m));
            Assert.That(first.Intel.Snapshot.CombatEvents[0].Location.Point, Is.Null);
            Assert.That(range.Journal.Last(r => r.Intel.Heard).Intel.MaxX -
                        range.Journal.Last(r => r.Intel.Heard).Intel.MinX, Is.EqualTo(120m));
            Run(range, 5);
            Hidden(range);

            // Compute what a listener can infer from our own launch. No enemy truth access.
            var observed = new RangeIntel(0, GunneryRange.Length, range.Own.Center, 1500);
            Assert.That(observed.Advance(1, new RangeIntelInput(range.Own.Center, true),
                new RangeIntelInput(1500, false)), Is.True);
            decimal? midpoint = (observed.East.MinX + observed.East.MaxX) / 2;
            Assert.That(midpoint, Is.Not.EqualTo(range.Own.Center));
            Assert.That(range.Intel.EnemyPatrolX, Is.EqualTo(midpoint));
            Assert.That(range.Journal.Where(r => r.Intel.EnemyPatrolX.HasValue).All(r =>
                Math.Abs(r.Intel.EnemyPatrolX.Value - range.Own.Center) <= RangeIntel.Sight), Is.True);
        }

        [Test]
        public void DisablingTheOfficerStopsNewMissionsAndRecallsAFieldPatrol()
        {
            var range = new GunneryRange(false, 24);
            Assert.That(range.SetEnemy(null, false), Is.True);
            Run(range, 12, new GunneryOrder(850));
            Assert.That(range.Journal.All(r => !r.Intel.Heard && !r.Intel.EnemyPatrolX.HasValue), Is.True);
            var off = range.Time;
            Assert.That(range.SetEnemy(off, true), Is.True);
            Run(range, 12);
            Assert.That(range.Journal.Any(r => r.Intel.Heard), Is.True);
            Assert.That(range.Intel.EnemyPatrolX, Is.Not.Null);
            Assert.That(range.SetEnemy(off, false), Is.False);
            Assert.That(range.EnemyEnabled, Is.True);
            Assert.That(range.SetEnemy(range.Time, false), Is.True);
            Run(range, 12);
            Assert.That(range.Intel.EnemyPatrolX, Is.Null);
            Assert.That(range.Journal.Skip(24).Any(r => r.Intel.Heard), Is.False);
            Hidden(range);
        }

        [Test]
        public void AScoutCanDiscoverTheEmplacementBeforeEitherSideFiresAndLoseItOnRecall()
        {
            var range = new GunneryRange(false, 24);
            Assert.That(range.SetEnemy(null, false), Is.True);
            Run(range, 10, Scout(1600));
            Assert.That(range.Journal.Take(9).All(r => !r.Intel.Visual), Is.True);
            Assert.That(range.IdentifiedX, Is.Not.Null);
            Assert.That(range.EnemyAngle, Is.Not.Null);
            var fix = range.Last;
            Assert.That(fix.Intel.Snapshot.Contacts.Count, Is.EqualTo(1));
            Assert.That(fix.Intel.Snapshot.Structures, Is.Empty);
            Assert.That(Math.Abs(fix.Intel.PatrolX.Value - fix.Intel.IdentifiedX.Value),
                Is.LessThanOrEqualTo(RangeIntel.Sight));
            Run(range, 1, Scout(0, ScoutOrder.Recall));
            Hidden(range);
            Assert.That(range.Intel.Patrol, Is.EqualTo(ScoutStatus.Returning));
            Assert.That(range.Intel.Age, Is.EqualTo(1));
            Assert.That(range.Intel.Snapshot.Areas[0].Source, Is.EqualTo(BattleIntelAreaSource.Visual));
            Assert.That(range.Intel.MaxX - range.Intel.MinX, Is.GreaterThan(48m));
            Assert.That(fix.Intel.Visual, Is.True);
            Assert.That(range.Own.Shots, Is.Zero);
        }

        [Test]
        public void APatrolApproachingInSilenceCanPromptAnObservedDefensiveResponse()
        {
            var range = new GunneryRange(false, 24);
            Run(range, 12, Scout(1600));
            Assert.That(range.Intel.Visual, Is.True);
            Assert.That(range.Journal.Any(r => r.Intel.Heard), Is.False);
            Run(range, 3);
            var reply = range.Journal.First(r => r.Intel.Heard);
            Assert.That(reply.Tick, Is.GreaterThan(range.Journal.First(r => r.Intel.Visual).Tick));
            Assert.That(range.Own.Shots, Is.Zero);
            Assert.That(range.Journal.Any(r => r.Intel.EnemyPatrolX.HasValue), Is.False);
        }

        [Test]
        public void AHitNearTheSightLimitCannotShortenBlindTracesOrRevealHiddenDamage()
        {
            var watched = new GunneryRange(false, 24);
            var edge = new GunneryRange(false, 24);
            var blind = new GunneryRange(false, 24);
            foreach (var range in new[] { watched, edge, blind })
                Assert.That(range.SetEnemy(null, false), Is.True);

            // Three identical batteries. Only the first patrol sees the enemy centre.
            Run(watched, 10, Scout(1600));
            decimal center = watched.IdentifiedX.Value;
            Run(edge, 10, Scout(center - RangeIntel.Sight - 1));
            Run(blind, 10);
            Run(watched, 1, Scout(center - 60));
            Run(edge, 1);
            Run(blind, 1);
            foreach (var range in new[] { watched, edge, blind })
            {
                Run(range, 3, new GunneryOrder(center - 8));
                Run(range, 12);
            }

            var strike = watched.Journal.SelectMany(r => r.Events).Single().Strike;
            Assert.That(strike.Hit, Is.True);
            Assert.That(strike.ModuleId, Is.Null);
            Assert.That(strike.Damage, Is.Zero);
            Assert.That(strike.PlateDamage, Is.Zero);
            Assert.That(watched.Journal.All(r => r.Intel.Snapshot.Structures.Count == 0), Is.True);
            Assert.That(Math.Abs(strike.Point.X - edge.Intel.PatrolX.Value), Is.LessThanOrEqualTo(RangeIntel.Sight));
            var arc = watched.Journal.SelectMany(r => r.Flights).First().Arc;
            foreach (var range in new[] { edge, blind })
            {
                Hidden(range);
                Assert.That(range.Journal.SelectMany(r => r.Events), Is.Empty);
                Assert.That(range.Journal.All(r => !r.Intel.Visual), Is.True);
                var traces = range.Journal.SelectMany(r => r.Flights).ToArray();
                Assert.That(traces.Length, Is.EqualTo((int)Math.Ceiling(arc.Duration)));
                for (int i = 0; i < traces.Length; i++)
                {
                    Assert.That(traces[i].Arc, Is.EqualTo(arc));
                    Assert.That(traces[i].Age, Is.EqualTo(i));
                    Assert.That(traces[i].Until, Is.EqualTo(Math.Min(1, arc.Duration - i)));
                }
            }
        }

        [Test]
        public void ForecastAndReadingPreviousReportsDoNotChangeTheSeededSalvoOrObservations()
        {
            var plain = new GunneryRange(false, 24);
            var viewed = new GunneryRange(false, 24);
            var salvo = new GunneryOrder(850, 150);
            Run(plain, 12, salvo);
            Assert.That(viewed.Issue(null, 12, salvo), Is.True);
            for (int i = 0; i < 12; i++)
            {
                var token = viewed.Time;
                var before = viewed.Intel;
                var last = viewed.Last;
                int rounds = viewed.Own.Rounds;
                for (int j = 0; j < 5; j++)
                {
                    Assert.That(viewed.TryForecast(new GunneryOrder(760 + j, 100), out _), Is.True);
                    Assert.That(viewed.TryForecast(salvo, out var a), Is.True);
                    Assert.That(viewed.TryForecast(salvo, out var b), Is.True);
                    Assert.That(a, Is.EqualTo(b));
                    foreach (var report in viewed.Journal)
                    {
                        Assert.That(report.Intel.Tick, Is.EqualTo(report.Tick));
                        Assert.That(report.Intel.Snapshot.ActionPhase, Is.EqualTo(report.Phase));
                        Assert.That(report.Intel.Snapshot.TurnNumber, Is.EqualTo(report.Turn));
                    }
                }
                Assert.That(viewed.Time, Is.SameAs(token));
                Assert.That(viewed.Intel, Is.SameAs(before));
                Assert.That(viewed.Last, Is.SameAs(last));
                Assert.That(viewed.Own.Rounds, Is.EqualTo(rounds));
                Assert.That(viewed.Advance(token), Is.True);
                Assert.That(viewed.Advance(token), Is.False);
                var expected = plain.Journal[i];
                Assert.That(viewed.Last.Work, Is.EqualTo(expected.Work));
                Assert.That(viewed.Last.Rounds, Is.EqualTo(expected.Rounds));
                Assert.That(viewed.Last.Flights, Is.EqualTo(expected.Flights));
                Assert.That(viewed.Intel.MinX, Is.EqualTo(expected.Intel.MinX));
                Assert.That(viewed.Intel.MaxX, Is.EqualTo(expected.Intel.MaxX));
                Assert.That(viewed.Intel.Snapshot.CombatEvents.Select(e => e.EventId),
                    Is.EqualTo(expected.Intel.Snapshot.CombatEvents.Select(e => e.EventId)));
            }
            Assert.That(viewed.Own.Shots, Is.GreaterThan(1));
            Hidden(viewed);
        }

        [Test]
        public void InvalidScoutOrdersAreAtomicAndUnarmedOrdersAreFreeOfGunSectorRestrictions()
        {
            var range = new GunneryRange(false, 24);
            var initial = range.Intel;
            Assert.That(range.Issue(null, 1, Scout(-1)), Is.False);
            Assert.That(range.Issue(null, 1, Scout(1601)), Is.False);
            Assert.That(range.Issue(null, 1, Scout(850, (ScoutOrder)99)), Is.False);
            Assert.That(range.Issue(null, 1, Scout(850, ScoutOrder.Recall)), Is.False);
            Assert.That(range.Issue(null, 1, new GunneryOrder(0, scout: ScoutOrder.Send)), Is.False);
            Assert.That(range.TryForecast(Scout(0), out _), Is.False);
            Assert.That(range.Tick, Is.Zero);
            Assert.That(range.Intel, Is.SameAs(initial));
            Assert.That(range.Issue(null, 2, Scout(0)), Is.True);
            Assert.That(range.SetEnemy(range.Time, false), Is.False);
            Assert.That(range.Issue(range.Time, 1, Scout(850)), Is.False);
            Assert.That(range.Advance(range.Time), Is.True);
            Assert.That(range.Intel.PatrolX, Is.EqualTo(range.Own.Center - RangeIntel.PatrolSpeed));
            Assert.That(range.Advance(range.Time), Is.True);
            Assert.That(range.Intel.PatrolX, Is.EqualTo(0m));
            var practice = new GunneryRange(true, 24);
            Assert.That(practice.Issue(null, 1, Scout(850)), Is.False);
            Assert.That(practice.SetEnemy(null, true), Is.False);
        }

        [Test]
        public void FriendlyGroundBurstCostsTheWaitingPatrolAndNewOrdersRequireAReserve()
        {
            var range = new GunneryRange(false, 24);
            Assert.That(range.SetEnemy(null, false), Is.True);
            Run(range, 7, Scout(850));
            Assert.That(range.Intel.Patrol, Is.EqualTo(ScoutStatus.Watching));
            Run(range, 3, new GunneryOrder(850));
            Run(range, 6);
            Assert.That(range.Intel.Patrol, Is.EqualTo(ScoutStatus.Lost));
            Assert.That(range.Issue(range.Time, 1, Scout(850)), Is.False);
            Assert.That(range.Issue(range.Time, 1, Scout(0, ScoutOrder.Recall)), Is.False);
            Run(range, range.Intel.ReserveIn);
            Assert.That(range.Intel.Patrol, Is.EqualTo(ScoutStatus.Ready));
            Run(range, 1, Scout(850));
            Assert.That(range.Intel.Patrol, Is.EqualTo(ScoutStatus.Outbound));
        }
    }
}
