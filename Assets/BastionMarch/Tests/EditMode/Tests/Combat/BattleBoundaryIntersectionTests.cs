using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleBoundaryIntersectionTests
    {
        private static BattlePosition P(decimal x, decimal y) => new BattlePosition(x, y);

        // The one-cell hull occupies [0, 10] x [0, 10] in battle space.
        private static BattleBoundarySegment Face(GridDirection direction, BattleFacing facing = BattleFacing.Right)
        {
            var participant = BattleParticipant.FromBastion(new Bastion("Hull", 1, 1), Guid.NewGuid(),
                P(5m, 0m), new BattleGeometry(10m, 10m, facing));
            return new BattleBastionGeometryTransform(participant).ToBattleSegment(
                BastionLocalBoundarySegment.FromFace(new BastionHullFace(new GridPosition(0, 0), direction)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CrossingReportsFractionAndWorldPoint(bool reverse)
        {
            var a = P(-5m, 2m);
            var b = P(15m, 10m);
            Assert.That(BattleBoundaryIntersection.TryIntersect(reverse ? b : a, reverse ? a : b,
                Face(GridDirection.Left), out var contact), Is.True);
            Assert.That(contact.Kind, Is.EqualTo(BattleBoundaryContactKind.Crossing));
            Assert.That(contact.EntryFraction, Is.EqualTo(reverse ? 0.75m : 0.25m));
            Assert.That(contact.ExitFraction, Is.EqualTo(contact.EntryFraction));
            Assert.That(contact.EntryPoint, Is.EqualTo(P(0m, 4m)));
            Assert.That(contact.ExitPoint, Is.EqualTo(contact.EntryPoint));
        }

        [TestCase(BattleFacing.Right)]
        [TestCase(BattleFacing.Left)]
        public void HorizontalBoundaryHandlesEitherEndpointOrder(BattleFacing facing)
        {
            Assert.That(BattleBoundaryIntersection.TryIntersect(P(3m, -5m), P(3m, 5m),
                Face(GridDirection.Down, facing), out var contact), Is.True);
            Assert.That(contact.Kind, Is.EqualTo(BattleBoundaryContactKind.Crossing));
            Assert.That(contact.EntryPoint, Is.EqualTo(P(3m, 0m)));
            Assert.That(contact.EntryFraction, Is.EqualTo(0.5m));
        }

        [Test]
        public void FiniteTrajectoryAndFiniteBoundaryRejectLineExtensionHits()
        {
            var face = Face(GridDirection.Left);
            Assert.That(BattleBoundaryIntersection.TryIntersect(P(-5m, 5m), P(-1m, 5m), face, out _), Is.False);
            Assert.That(BattleBoundaryIntersection.TryIntersect(P(-5m, 11m), P(5m, 11m), face, out _), Is.False);
            Assert.That(BattleBoundaryIntersection.TryIntersect(P(1m, 0m), P(1m, 10m), face, out var miss), Is.False);
            Assert.That(miss.Kind, Is.EqualTo(BattleBoundaryContactKind.None));
        }

        [Test]
        public void TrajectoryEndpointsAndBoundaryCornersAreTouches()
        {
            var face = Face(GridDirection.Left);
            AssertTouch(P(0m, 5m), P(5m, 5m), face, 0m, P(0m, 5m));
            AssertTouch(P(-5m, 5m), P(0m, 5m), face, 1m, P(0m, 5m));
            AssertTouch(P(-5m, -5m), P(5m, 5m), face, 0.5m, P(0m, 0m));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CollinearOverlapClipsAndOrdersAlongTrajectory(bool reverse)
        {
            var a = P(0m, -5m);
            var b = P(0m, 15m);
            Assert.That(BattleBoundaryIntersection.TryIntersect(reverse ? b : a, reverse ? a : b,
                Face(GridDirection.Left), out var contact), Is.True);
            Assert.That(contact.Kind, Is.EqualTo(BattleBoundaryContactKind.CollinearOverlap));
            Assert.That(contact.EntryFraction, Is.EqualTo(0.25m));
            Assert.That(contact.ExitFraction, Is.EqualTo(0.75m));
            Assert.That(contact.EntryPoint, Is.EqualTo(reverse ? P(0m, 10m) : P(0m, 0m)));
            Assert.That(contact.ExitPoint, Is.EqualTo(reverse ? P(0m, 0m) : P(0m, 10m)));
        }

        [Test]
        public void CollinearEndpointTouchAndDisjointSegmentsAreDistinct()
        {
            var face = Face(GridDirection.Left);
            AssertTouch(P(0m, -5m), P(0m, 0m), face, 1m, P(0m, 0m));
            Assert.That(BattleBoundaryIntersection.TryIntersect(P(0m, -5m), P(0m, -1m), face, out _), Is.False);
        }

        [Test]
        public void StationaryTrajectoryTouchesOnlyWhenOnBoundary()
        {
            var face = Face(GridDirection.Left);
            AssertTouch(P(0m, 5m), P(0m, 5m), face, 0m, P(0m, 5m));
            Assert.That(BattleBoundaryIntersection.TryIntersect(P(0m, 11m), P(0m, 11m), face, out _), Is.False);
            Assert.That(BattleBoundaryIntersection.TryIntersect(P(1m, 5m), P(1m, 5m), face, out _), Is.False);
        }

        [Test]
        public void InvalidBoundaryAndArithmeticOverflowAreNotReportedAsMisses()
        {
            Assert.Throws<ArgumentException>(() => BattleBoundaryIntersection.TryIntersect(P(0m, 0m), P(1m, 1m), default, out _));
            var face = Face(GridDirection.Left);
            Assert.Throws<OverflowException>(() => BattleBoundaryIntersection.TryIntersect(
                P(decimal.MinValue, 5m), P(decimal.MaxValue, 5m), face, out _));
        }

        private static void AssertTouch(BattlePosition start, BattlePosition end,
            BattleBoundarySegment face, decimal fraction, BattlePosition point)
        {
            Assert.That(BattleBoundaryIntersection.TryIntersect(start, end, face, out var contact), Is.True);
            Assert.That(contact.Kind, Is.EqualTo(BattleBoundaryContactKind.Touch));
            Assert.That(contact.EntryFraction, Is.EqualTo(fraction));
            Assert.That(contact.ExitFraction, Is.EqualTo(fraction));
            Assert.That(contact.EntryPoint, Is.EqualTo(point));
            Assert.That(contact.ExitPoint, Is.EqualTo(point));
        }
    }
}
