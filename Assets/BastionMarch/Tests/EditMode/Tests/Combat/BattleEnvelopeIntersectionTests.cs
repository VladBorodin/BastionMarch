using System;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleEnvelopeIntersectionTests
    {
        private static readonly BattleBounds Bounds = new BattleBounds(
            new BattlePosition(10m, 10m), new BattlePosition(20m, 20m));

        [TestCase(0, 15, 40, 15, 0.25, 0.5)]
        [TestCase(40, 15, 0, 15, 0.5, 0.75)]
        [TestCase(15, 0, 15, 40, 0.25, 0.5)]
        [TestCase(15, 15, 25, 15, 0, 0.5)]
        [TestCase(0, 10, 10, 10, 1, 1)]
        [TestCase(12, 12, 18, 18, 0, 1)]
        [TestCase(0, 20, 40, 20, 0.25, 0.5)]
        [TestCase(0, 20, 20, 0, 0.5, 0.5)]
        public void IntersectionReturnsOrderedFiniteInterval(int x0, int y0, int x1, int y1,
            double expectedEntry, double expectedExit)
        {
            Assert.That(BattleEnvelopeIntersection.TryIntersect(new BattlePosition(x0, y0),
                new BattlePosition(x1, y1), Bounds, out double entry, out double exit), Is.True);
            Assert.That(entry, Is.EqualTo(expectedEntry).Within(1e-12));
            Assert.That(exit, Is.EqualTo(expectedExit).Within(1e-12));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EnvelopeFractionsUseSameOrderingKeysAsStructuralBoundaries(bool reverse)
        {
            var start = new BattlePosition(reverse ? 30m : 0m, 15m);
            var end = new BattlePosition(reverse ? 0m : 30m, 15m);
            Assert.That(BattleEnvelopeIntersection.TryIntersect(start, end, Bounds,
                out double entry, out double exit), Is.True);
            // The common keys must agree exactly, not only within a tolerance.
            // Non-terminating ratios can differ by one ULP on some runtimes.
            Assert.That(entry, Is.EqualTo((double)(10m / 30m)));
            Assert.That(exit, Is.EqualTo((double)(20m / 30m)));
        }

        [TestCase(0, 9, 40, 9)]
        [TestCase(0, 15, 9, 15)]
        [TestCase(0, 15, 15, 0)]
        public void DisjointSegmentReturnsNoContact(int x0, int y0, int x1, int y1)
        {
            Assert.That(BattleEnvelopeIntersection.TryIntersect(new BattlePosition(x0, y0),
                new BattlePosition(x1, y1), Bounds, out _, out _), Is.False);
        }

        [TestCase(15, true)]
        [TestCase(9, false)]
        public void DegenerateSegmentIsAPoint(int x, bool expected)
        {
            var point = new BattlePosition(x, 15m);
            Assert.That(BattleEnvelopeIntersection.TryIntersect(point, point, Bounds,
                out double entry, out double exit), Is.EqualTo(expected));
            Assert.That(entry, Is.Zero);
            Assert.That(exit, Is.Zero);
        }

        [Test]
        public void OppositeExtremeCoordinatesDoNotOverflow()
        {
            Assert.That(BattleEnvelopeIntersection.TryIntersect(
                new BattlePosition(decimal.MinValue, 15m), new BattlePosition(decimal.MaxValue, 15m),
                Bounds, out double entry, out double exit), Is.True);
            Assert.That(entry, Is.EqualTo(0.5d).Within(1e-12));
            Assert.That(exit, Is.EqualTo(0.5d).Within(1e-12));
        }

        [Test]
        public void DefaultBoundsAreRejected()
        {
            Assert.Throws<ArgumentException>(() => BattleEnvelopeIntersection.TryIntersect(
                default, new BattlePosition(1m, 1m), default, out _, out _));
        }
    }
}
