using System;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using NUnit.Framework;
using UnityEngine;
using UnityCamera = UnityEngine.Camera;

namespace BastionMarch.Presentation.PlayModeTests
{
    [TestFixture]
    public sealed class BattleCoordinateProjectionTests
    {
        [TestCase(BattleFacing.Right, 108)]
        [TestCase(BattleFacing.Left, 92)]
        public void ObservedLocalPointMatchesIntelEstimateAndInverts(BattleFacing facing, int expectedX)
        {
            Guid side = Guid.NewGuid();
            var observation = new BattleIntelContact(Guid.NewGuid(), new BattlePosition(100m, 20m), 1, 1,
                new BattleGeometry(20m, 10m, facing));
            var intel = BattleIntelPresentationState.Capture(side,
                new BattleIntelSnapshot(side, 1, 2, new[] { observation }));
            Assert.That(BattleParticipantCoordinateProjection.TryCreate(intel.Contacts.Single(), out var projection), Is.True);

            var local = new BattlePosition(18m, 3m);
            Assert.That(projection.TryLocalToBattle(local, out var battle), Is.True);
            Assert.That(battle, Is.EqualTo(new BattlePosition(expectedX, 23m)));
            Assert.That(projection.TryBattleToLocal(battle, out var restored), Is.True);
            Assert.That(restored, Is.EqualTo(local));
            Assert.That(projection.ObservationFreshness, Is.EqualTo(BattleContactFreshness.LastKnown));
            Assert.That(projection.ObservedTurnNumber, Is.EqualTo(1));
            Assert.That(projection.ObservedActionPhase, Is.EqualTo(1));
            var estimate = intel.EstimateAim(BattleAimTarget.AtParticipant(observation.ParticipantId, local));
            Assert.That(estimate.Status, Is.EqualTo(BattleIntelAimStatus.LastKnownObservation));
            Assert.That(estimate.BattlePoint, Is.EqualTo(battle));

            Assert.That(projection.TryBattleToLocal(new BattlePosition(100m, 20m), out var origin), Is.True);
            Assert.That(origin, Is.EqualTo(new BattlePosition(10m, 0m)));
        }

        [TestCase(BattleFacing.Right, 92, 96)]
        [TestCase(BattleFacing.Left, 104, 108)]
        public void RectangularBoundsAreOrderedAndRoundTripWhenMirrored(BattleFacing facing, int minX, int maxX)
        {
            var projection = ObservedProjection(new BattlePosition(100m, 20m), facing);
            var local = new BattleBounds(new BattlePosition(2m, 1m), new BattlePosition(6m, 4m));

            Assert.That(projection.TryLocalBoundsToBattle(local, out var world), Is.True);
            Assert.That(world.Min, Is.EqualTo(new BattlePosition(minX, 21m)));
            Assert.That(world.Max, Is.EqualTo(new BattlePosition(maxX, 24m)));
            Assert.That(projection.TryBattleBoundsToLocal(world, out var restored), Is.True);
            Assert.That(restored, Is.EqualTo(local));

            Assert.That(projection.TryGetBattleBounds(out var entire), Is.True);
            Assert.That(entire.Min, Is.EqualTo(new BattlePosition(90m, 20m)));
            Assert.That(entire.Max, Is.EqualTo(new BattlePosition(110m, 30m)));
        }

        [Test]
        public void EnvelopeEdgesAreSelectableButOutsideAndDefaultBoundsAreRejected()
        {
            var projection = ObservedProjection(new BattlePosition(100m, 20m), BattleFacing.Left);
            var edge = new BattlePosition(20m, 10m);
            Assert.That(projection.TryLocalToBattle(edge, out var worldEdge), Is.True);
            Assert.That(worldEdge, Is.EqualTo(new BattlePosition(90m, 30m)));
            Assert.That(projection.TryBattleToLocal(worldEdge, out var localEdge), Is.True);
            Assert.That(localEdge, Is.EqualTo(edge));

            Assert.That(projection.TryLocalToBattle(new BattlePosition(-0.1m, 2m), out _), Is.False);
            Assert.That(projection.TryLocalToBattle(new BattlePosition(1m, 10.1m), out _), Is.False);
            Assert.That(projection.TryBattleToLocal(new BattlePosition(110.1m, 22m), out _), Is.False);
            Assert.That(projection.TryLocalBoundsToBattle(default, out _), Is.False);
            Assert.That(projection.TryBattleBoundsToLocal(default, out _), Is.False);
            Assert.That(projection.TryLocalBoundsToBattle(new BattleBounds(default, new BattlePosition(21m, 2m)), out _), Is.False);
        }

        [Test]
        public void MissingObservedGeometryDoesNotProduceAProjection()
        {
            Guid side = Guid.NewGuid();
            var contact = new BattleIntelContact(Guid.NewGuid(), new BattlePosition(50m, 0m), 1, 1);
            var intel = BattleIntelPresentationState.Capture(side,
                new BattleIntelSnapshot(side, 1, 1, new[] { contact }));
            Assert.That(BattleParticipantCoordinateProjection.TryCreate(intel.Contacts.Single(), out var projection), Is.False);
            Assert.That(projection, Is.Null);
            Assert.That(BattleParticipantCoordinateProjection.TryCreate((ObservedBattleContactState)null, out _), Is.False);
        }

        [Test]
        public void OwnBastionUsesDeclaredEnvelopeRatherThanGridAndExternalUsesSameContract()
        {
            Guid owner = Guid.NewGuid();
            var bastion = new Bastion("Own", 2, 1);
            var unconfigured = new Bastion("Own without envelope", 2, 1);
            var own = BattleParticipant.FromBastion(bastion, owner, new BattlePosition(50m, 5m),
                new BattleGeometry(30m, 12m, BattleFacing.Left));
            var missing = BattleParticipant.FromBastion(unconfigured, owner, new BattlePosition(80m, 0m));
            var external = new BattleParticipant(Guid.NewGuid(), owner, "External", new BattlePosition(15m, 1m),
                new BattleGeometry(4m, 3m, BattleFacing.Right));
            var coordinator = new BattleTurnCoordinator(new BattleSpace(new[] { own, missing, external }),
                InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            var snapshot = OwnedBattlePresentationState.Capture(coordinator, owner, new[] { external.Id });

            Assert.That(snapshot.TryGetBastion(own.Id, out var captured), Is.True);
            Assert.That(BattleParticipantCoordinateProjection.TryCreate(captured, out var ownProjection), Is.True);
            Assert.That(ownProjection.Width, Is.EqualTo(30m));
            Assert.That(ownProjection.Height, Is.EqualTo(12m));
            Assert.That(ownProjection.ObservationFreshness, Is.Null);
            Assert.That(ownProjection.TryLocalToBattle(new BattlePosition(30m, 1m), out var nose), Is.True);
            Assert.That(nose, Is.EqualTo(new BattlePosition(35m, 6m)));

            Assert.That(snapshot.TryGetBastion(missing.Id, out var noEnvelope), Is.True);
            Assert.That(noEnvelope.Bastion.Width, Is.EqualTo(2));
            Assert.That(BattleParticipantCoordinateProjection.TryCreate(noEnvelope, out _), Is.False);

            var capturedExternal = snapshot.ExternalRoster.Participants.Single();
            Assert.That(BattleParticipantCoordinateProjection.TryCreate(capturedExternal, out var outerProjection), Is.True);
            Assert.That(outerProjection.ParticipantId, Is.EqualTo(external.Id));
            Assert.That(outerProjection.TryLocalToBattle(new BattlePosition(4m, 3m), out var outerPoint), Is.True);
            Assert.That(outerPoint, Is.EqualTo(new BattlePosition(17m, 4m)));
        }

        [Test]
        public void DecimalOverflowFailsWithoutClampingOrSubstitution()
        {
            var atLimit = ObservedProjection(new BattlePosition(decimal.MaxValue, 0m), BattleFacing.Right);

            Assert.That(atLimit.TryLocalToBattle(new BattlePosition(20m, 1m), out var failed), Is.False);
            Assert.That(failed, Is.EqualTo(default(BattlePosition)));
            Assert.That(atLimit.TryBattleToLocal(new BattlePosition(decimal.MinValue, 0m), out _), Is.False);
            Assert.That(atLimit.TryGetBattleBounds(out _), Is.False);
        }

        [Test]
        public void SceneProjectionUsesExplicitOriginAndPreservesSmallOffsetsNearLargeBattleOrigin()
        {
            var origin = new BattlePosition(100000000000000000000m, -100000000000000000000m);
            var scene = new BattleSceneCoordinateProjection(origin, new Vector3(12f, -8f, 4f), 2f);
            var point = new BattlePosition(origin.X + 3.25m, origin.Y - 1.5m);

            Assert.That(scene.TryBattleToScene(point, out var visual), Is.True);
            Assert.That(visual, Is.EqualTo(new Vector3(18.5f, -11f, 4f)));
            Assert.That(scene.TrySceneToBattle(new Vector2(visual.x, visual.y), out var restored), Is.True);
            Assert.That(restored, Is.EqualTo(point));
        }

        [Test]
        public void InvalidSceneScalesNonfiniteCoordinatesAndOverflowsAreRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleSceneCoordinateProjection(default, Vector3.zero, 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleSceneCoordinateProjection(default, Vector3.zero, -1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleSceneCoordinateProjection(default, Vector3.zero, float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleSceneCoordinateProjection(default, Vector3.zero, float.PositiveInfinity));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleSceneCoordinateProjection(default,
                new Vector3(0f, float.NaN, 0f), 1f));

            var huge = new BattleSceneCoordinateProjection(default, Vector3.zero, float.MaxValue);
            Assert.That(huge.TryBattleToScene(new BattlePosition(2m, 1m), out _), Is.False);
            var tiny = new BattleSceneCoordinateProjection(default, Vector3.zero, 1e-30f);
            Assert.That(tiny.TrySceneToBattle(new Vector2(1f, 0f), out _), Is.False);
            var ordinary = new BattleSceneCoordinateProjection(default, Vector3.zero, 1f);
            Assert.That(ordinary.TrySceneToBattle(new Vector2(float.PositiveInfinity, 0f), out _), Is.False);
            Assert.That(ordinary.TryScreenToBattle(null, Vector2.zero, out _), Is.False);
        }

        [Test]
        public void TwoIndependentCamerasPreserveTheSameLocalAimOnAMirroredContact()
        {
            var projection = ObservedProjection(new BattlePosition(100m, 20m), BattleFacing.Left);
            var local = new BattlePosition(18m, 3m);
            Assert.That(projection.TryLocalToBattle(local, out var battle), Is.True);
            var firstFrame = new BattleSceneCoordinateProjection(new BattlePosition(100m, 20m), Vector3.zero, 1f);
            var secondFrame = new BattleSceneCoordinateProjection(new BattlePosition(100m, 20m),
                new Vector3(200f, 40f, 5f), 2f);

            var first = CreateCamera(new Vector3(-5f, 2f, -20f), 10f);
            var second = CreateCamera(new Vector3(184f, 43f, -15f), 15f);
            try
            {
                Assert.That(firstFrame.TryBattleToScreen(first, battle, out var firstPixel), Is.True);
                Assert.That(secondFrame.TryBattleToScreen(second, battle, out var secondPixel), Is.True);
                Assert.That(Vector2.Distance(firstPixel, secondPixel), Is.GreaterThan(1f));
                AssertCameraRoundTrip(firstFrame, first, projection, firstPixel, battle, local);
                AssertCameraRoundTrip(secondFrame, second, projection, secondPixel, battle, local);

                // Moving/zooming a view changes pixels, not the domain point.
                first.transform.position += new Vector3(1f, 1f, 0f);
                first.orthographicSize = 12f;
                Assert.That(firstFrame.TryBattleToScreen(first, battle, out var changedPixel), Is.True);
                Assert.That(Vector2.Distance(firstPixel, changedPixel), Is.GreaterThan(1f));
                AssertCameraRoundTrip(firstFrame, first, projection, changedPixel, battle, local);
            }
            finally
            {
                DestroyCamera(first);
                DestroyCamera(second);
            }
        }

        [Test]
        public void CameraProjectionRejectsOutsideViewportBehindAndBeyondFarPlane()
        {
            var camera = CreateCamera(new Vector3(0f, 0f, -20f), 10f);
            try
            {
                var visible = new BattleSceneCoordinateProjection(default, Vector3.zero, 1f);
                Assert.That(visible.TryBattleToScreen(camera, default, out var center), Is.True);
                Assert.That(visible.TryScreenToBattle(camera, center, out var restored), Is.True);
                AssertNear(restored, default);

                var outside = new Vector2(camera.pixelRect.xMin - 1f, center.y);
                Assert.That(visible.TryScreenToBattle(camera, outside, out _), Is.False);
                Assert.That(visible.TryBattleToScreen(camera, new BattlePosition(10000m, 0m), out _), Is.False);

                var behind = new BattleSceneCoordinateProjection(default, new Vector3(0f, 0f, -30f), 1f);
                Assert.That(behind.TryBattleToScreen(camera, default, out _), Is.False);
                Assert.That(behind.TryScreenToBattle(camera, center, out _), Is.False);
                var beyond = new BattleSceneCoordinateProjection(default, new Vector3(0f, 0f, 200f), 1f);
                Assert.That(beyond.TryBattleToScreen(camera, default, out _), Is.False);
                Assert.That(beyond.TryScreenToBattle(camera, center, out _), Is.False);

                // A perspective camera still intersects the explicit plane.
                camera.orthographic = false;
                var point = new BattlePosition(2m, 1m);
                Assert.That(visible.TryBattleToScreen(camera, point, out var pixel), Is.True);
                Assert.That(visible.TryScreenToBattle(camera, pixel, out var picked), Is.True);
                AssertNear(picked, point);
            }
            finally
            {
                DestroyCamera(camera);
            }
        }

        private static BattleParticipantCoordinateProjection ObservedProjection(BattlePosition position, BattleFacing facing)
        {
            Guid side = Guid.NewGuid();
            var contact = new BattleIntelContact(Guid.NewGuid(), position, 1, 1, new BattleGeometry(20m, 10m, facing));
            var intel = BattleIntelPresentationState.Capture(side, new BattleIntelSnapshot(side, 1, 1, new[] { contact }));
            Assert.That(BattleParticipantCoordinateProjection.TryCreate(intel.Contacts.Single(), out var projection), Is.True);
            return projection;
        }

        private static UnityCamera CreateCamera(Vector3 position, float size)
        {
            var camera = new GameObject("Coordinate projection test camera").AddComponent<UnityCamera>();
            camera.enabled = false;
            camera.transform.position = position;
            camera.orthographic = true;
            camera.orthographicSize = size;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 100f;
            camera.targetTexture = new RenderTexture(640, 480, 0);
            camera.aspect = 640f / 480f;
            return camera;
        }

        private static void DestroyCamera(UnityCamera camera)
        {
            var target = camera.targetTexture;
            camera.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(camera.gameObject);
        }

        private static void AssertCameraRoundTrip(BattleSceneCoordinateProjection frame, UnityCamera camera,
            BattleParticipantCoordinateProjection participant, Vector2 pixel, BattlePosition battle, BattlePosition local)
        {
            Assert.That(frame.TryScreenToBattle(camera, pixel, out var restoredBattle), Is.True);
            AssertNear(restoredBattle, battle);
            Assert.That(participant.TryBattleToLocal(restoredBattle, out var restoredLocal), Is.True);
            AssertNear(restoredLocal, local);
        }

        private static void AssertNear(BattlePosition actual, BattlePosition expected)
        {
            Assert.That((double)actual.X, Is.EqualTo((double)expected.X).Within(0.001));
            Assert.That((double)actual.Y, Is.EqualTo((double)expected.Y).Within(0.001));
        }
    }
}
