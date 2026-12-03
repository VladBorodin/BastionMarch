using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleAimTargetTests
    {
        private static readonly Guid SideId = new Guid("10000000-0000-0000-0000-000000000001");

        [TestCase(BattleFacing.Right, 96)]
        [TestCase(BattleFacing.Left, 104)]
        public void LocalPointUsesFacingAndContinuousCoordinates(BattleFacing facing, int expectedX)
        {
            var participant = CreateParticipant(facing);
            var point = new BattlePosition(1m, 2.375m);
            var target = BattleAimTarget.AtParticipant(participant.Id, point);
            var result = target.Resolve(new BattleSpace(new[] { participant }));

            Assert.That(target.Kind, Is.EqualTo(BattleAimKind.ParticipantLocalPoint));
            Assert.That(target.ParticipantId, Is.EqualTo(participant.Id));
            Assert.That(target.Point, Is.EqualTo(point));
            Assert.That(target.Area, Is.Null);
            AssertPoint(result, new BattlePosition(expectedX, 22.375m));
        }

        [TestCase(BattleFacing.Right, 7)]
        [TestCase(BattleFacing.Left, -7)]
        public void LocalPointFollowsMovementWithoutChangingTheOriginalIntention(BattleFacing facing, int deltaX)
        {
            var participant = CreateParticipant(facing);
            var initial = new BattleSpace(new[] { participant });
            var session = new BattleSession(initial);
            var target = BattleAimTarget.AtParticipant(participant.Id, new BattlePosition(2.25m, 1.5m));
            var before = target.Resolve(initial);
            Assert.That(session.TryConfirmPlanning(session.CurrentTime).IsSuccess, Is.True);
            Assert.That(session.TryResolveMovementPhase(session.CurrentTime, new[]
            {
                new BattleMoveRequest(participant.Id, 7m, 3m)
            }).IsSuccess, Is.True);

            BattlePosition original = before.BattlePoint.Value;
            AssertPoint(target.Resolve(session.Space), new BattlePosition(original.X + deltaX, original.Y + 3m));
            AssertPoint(target.Resolve(initial), original);
            AssertPoint(before, original);
            Assert.That(target.Point, Is.EqualTo(new BattlePosition(2.25m, 1.5m)));
        }

        [Test]
        public void WorldPointDoesNotFollowMovingParticipant()
        {
            var participant = CreateParticipant(BattleFacing.Right);
            var session = new BattleSession(new BattleSpace(new[] { participant }));
            var point = new BattlePosition(-15.125m, -2.5m);
            var target = BattleAimTarget.AtWorldPoint(point);
            Assert.That(session.TryConfirmPlanning(session.CurrentTime).IsSuccess, Is.True);
            Assert.That(session.TryResolveMovementPhase(session.CurrentTime, new[] { new BattleMoveRequest(participant.Id, 5m) }).IsSuccess, Is.True);

            Assert.That(target.Kind, Is.EqualTo(BattleAimKind.WorldPoint));
            Assert.That(target.ParticipantId, Is.Null);
            AssertPoint(target.Resolve(session.Space), point);
        }

        [Test]
        public void WorldAreaIsPreservedWithoutSelectingAnImplicitCenter()
        {
            var participant = CreateParticipant(BattleFacing.Right);
            var area = new BattleBounds(new BattlePosition(-10m, -5m), new BattlePosition(2.25m, 3m));
            var target = BattleAimTarget.AtWorldArea(area);
            var result = target.Resolve(new BattleSpace(new[] { participant }));

            Assert.That(target.Kind, Is.EqualTo(BattleAimKind.WorldArea));
            Assert.That(target.ParticipantId, Is.Null);
            Assert.That(target.Point, Is.Null);
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.BattlePoint, Is.Null);
            Assert.That(result.BattleArea.Value.Min, Is.EqualTo(area.Min));
            Assert.That(result.BattleArea.Value.Max, Is.EqualTo(area.Max));
        }

        [Test]
        public void EmptySpaceWithinHullIsAValidIntentionWithoutModuleLookup()
        {
            var bastion = new Bastion("Empty grid", 2, 1);
            var participant = BattleParticipant.FromBastion(bastion, SideId, new BattlePosition(100m, 20m),
                new BattleGeometry(10m, 4m, BattleFacing.Right));
            var target = BattleAimTarget.AtParticipant(participant.Id, new BattlePosition(8.125m, 3.75m));
            Assert.That(bastion.ModuleCount, Is.Zero);
            AssertPoint(target.Resolve(new BattleSpace(new[] { participant })), new BattlePosition(103.125m, 23.75m));
        }

        [TestCase(0, 0)]
        [TestCase(10, 4)]
        public void EnvelopeBoundaryIsAValidLocalPoint(int x, int y)
        {
            var participant = CreateParticipant(BattleFacing.Right);
            var target = BattleAimTarget.AtParticipant(participant.Id, new BattlePosition(x, y));
            AssertPoint(target.Resolve(new BattleSpace(new[] { participant })), new BattlePosition(95m + x, 20m + y));
        }

        [TestCase(-1, 0)]
        [TestCase(11, 0)]
        [TestCase(0, -1)]
        [TestCase(0, 5)]
        public void PointOutsideEnvelopeIsRejectedWithoutClamping(int x, int y)
        {
            var participant = CreateParticipant(BattleFacing.Right);
            var target = BattleAimTarget.AtParticipant(participant.Id, new BattlePosition(x, y));
            AssertRejected(target.Resolve(new BattleSpace(new[] { participant })), BattleAimFailureReason.PointOutsideEnvelope);
        }

        [Test]
        public void RemovedOrUnknownParticipantDoesNotFallBackToWorldPoint()
        {
            var participant = CreateParticipant(BattleFacing.Right);
            var other = CreateParticipant(BattleFacing.Left);
            var target = BattleAimTarget.AtParticipant(participant.Id, default);
            Assert.That(target.Resolve(new BattleSpace(new[] { participant, other })).IsSuccess, Is.True);
            AssertRejected(target.Resolve(new BattleSpace(new[] { other })), BattleAimFailureReason.ParticipantNotFound);
        }

        [Test]
        public void ParticipantWithoutGeometryCannotResolveLocalPoint()
        {
            var participant = new BattleParticipant(Guid.NewGuid(), SideId, "Unknown geometry", default);
            var target = BattleAimTarget.AtParticipant(participant.Id, default);
            AssertRejected(target.Resolve(new BattleSpace(new[] { participant })), BattleAimFailureReason.GeometryNotConfigured);
        }

        [Test]
        public void UnrepresentableWorldCoordinatesRejectTheIntention()
        {
            var participant = new BattleParticipant(Guid.NewGuid(), SideId, "Extreme", new BattlePosition(decimal.MaxValue, 0m),
                new BattleGeometry(10m, 4m, BattleFacing.Right));
            var target = BattleAimTarget.AtParticipant(participant.Id, new BattlePosition(10m, 0m));
            AssertRejected(target.Resolve(new BattleSpace(new[] { participant })), BattleAimFailureReason.CoordinateOverflow);
        }

        [Test]
        public void InvalidArgumentsAreRejected()
        {
            Assert.Throws<ArgumentException>(() => BattleAimTarget.AtParticipant(Guid.Empty, default));
            Assert.Throws<ArgumentException>(() => BattleAimTarget.AtWorldArea(default));
            Assert.Throws<ArgumentNullException>(() => BattleAimTarget.AtWorldPoint(default).Resolve(null));
        }

        private static BattleParticipant CreateParticipant(BattleFacing facing)
        {
            return new BattleParticipant(Guid.NewGuid(), SideId, "Target", new BattlePosition(100m, 20m),
                new BattleGeometry(10m, 4m, facing)).WithMovementLimits(new BattleMovementLimits(20m, 10m, 5m));
        }

        private static void AssertPoint(BattleAimResolution result, BattlePosition expected)
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FailureReason, Is.EqualTo(BattleAimFailureReason.None));
            Assert.That(result.BattlePoint, Is.EqualTo(expected));
            Assert.That(result.BattleArea, Is.Null);
        }

        private static void AssertRejected(BattleAimResolution result, BattleAimFailureReason reason)
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(reason));
            Assert.That(result.BattlePoint, Is.Null);
            Assert.That(result.BattleArea, Is.Null);
        }
    }
}
