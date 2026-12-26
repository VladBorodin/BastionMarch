using System;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.PlayModeTests
{
    [TestFixture]
    public sealed class ExternalParticipantViewTests
    {
        [Test]
        public void CaptureRequiresOwnNonGridParticipantWithKnownGeometry()
        {
            Guid owner = Guid.NewGuid();
            Guid otherSide = Guid.NewGuid();
            var position = new BattlePosition(8.5m, 1.25m);
            var geometry = new BattleGeometry(0.8m, 0.4m, BattleFacing.Left);
            var own = new BattleParticipant(Guid.NewGuid(), owner, "Own external", position, geometry);
            var enemy = new BattleParticipant(Guid.NewGuid(), otherSide, "Hidden external", position, geometry);
            var unknown = new BattleParticipant(Guid.NewGuid(), owner, "Unknown dimensions", position);
            var bastion = BattleParticipant.FromBastion(new Bastion("Large", 2, 2), owner, position, geometry);

            Assert.That(OwnedExternalParticipantState.TryCapture(own, owner, out var state), Is.True);
            Assert.That(state.ParticipantId, Is.EqualTo(own.Id));
            Assert.That(state.SideId, Is.EqualTo(owner));
            Assert.That(state.Position, Is.EqualTo(position));
            Assert.That(state.Width, Is.EqualTo(0.8m));
            Assert.That(state.Height, Is.EqualTo(0.4m));
            Assert.That(state.Facing, Is.EqualTo(BattleFacing.Left));

            Assert.That(OwnedExternalParticipantState.TryCapture(enemy, owner, out var hidden), Is.False);
            Assert.That(hidden, Is.Null);
            Assert.That(OwnedExternalParticipantState.TryCapture(unknown, owner, out var missing), Is.False);
            Assert.That(missing, Is.Null);
            Assert.That(OwnedExternalParticipantState.TryCapture(bastion, owner, out var grid), Is.False);
            Assert.That(grid, Is.Null);
            Assert.Throws<ArgumentException>(() => OwnedExternalParticipantState.TryCapture(own, Guid.Empty, out _));

            // Replacing a spatial participant does not rewrite a captured state.
            var moved = new BattleParticipant(own.Id, owner, own.Name, new BattlePosition(12m, 0m), geometry);
            Assert.That(OwnedExternalParticipantState.TryCapture(moved, owner, out var updated), Is.True);
            Assert.That(updated.ParticipantId, Is.EqualTo(state.ParticipantId));
            Assert.That(updated.Position, Is.Not.EqualTo(state.Position));
            Assert.That(state.Position, Is.EqualTo(position));
        }

        [Test]
        public void ViewUsesEnvelopeAndLowerEdgeAnchorWithoutGridOrColliders()
        {
            var root = new GameObject("Technical external participant");
            var texture = new Texture2D(8, 8);
            Sprite sprite = null;
            try
            {
                // Deliberately off-center pivot; geometry, not art pivot, is
                // authoritative for the position and size of the view.
                sprite = Sprite.Create(texture, new Rect(0, 0, 8, 8), new Vector2(0.2f, 0.7f), 8f,
                    0, SpriteMeshType.FullRect);
                var view = root.AddComponent<ExternalParticipantView>();
                Guid side = Guid.NewGuid();
                Guid id = Guid.NewGuid();
                var position = new BattlePosition(5m, -1m);
                var right = new BattleParticipant(id, side, "Technical", position,
                    new BattleGeometry(0.6m, 0.3m, BattleFacing.Right));
                Assert.That(OwnedExternalParticipantState.TryCapture(right, side, out var state), Is.True);
                view.Render(state, sprite, 2f);
                var body = root.GetComponentInChildren<SpriteRenderer>();
                Assert.That(body, Is.Not.Null);
                Assert.That(body.enabled, Is.True);
                Assert.That(body.transform.localScale.x, Is.GreaterThan(0f));
                Assert.That(root.transform.localPosition.x, Is.EqualTo(10f).Within(0.0001f));
                Assert.That(root.transform.localPosition.y, Is.EqualTo(-2f).Within(0.0001f));
                Assert.That(body.bounds.center.x, Is.EqualTo(10f).Within(0.0001f));
                Assert.That(body.bounds.min.y, Is.EqualTo(-2f).Within(0.0001f));
                Assert.That(body.bounds.size.x, Is.EqualTo(1.2f).Within(0.0001f));
                Assert.That(body.bounds.size.y, Is.EqualTo(0.6f).Within(0.0001f));

                var left = new BattleParticipant(id, side, "Technical", new BattlePosition(6m, 2m),
                    new BattleGeometry(0.6m, 0.3m, BattleFacing.Left));
                Assert.That(OwnedExternalParticipantState.TryCapture(left, side, out var moved), Is.True);
                view.Render(moved, sprite, 2f);
                Assert.That(view.State, Is.SameAs(moved));
                Assert.That(root.GetComponentsInChildren<SpriteRenderer>(true).Length, Is.EqualTo(1));
                Assert.That(body.transform.localScale.x, Is.LessThan(0f));
                Assert.That(body.bounds.center.x, Is.EqualTo(12f).Within(0.0001f));
                Assert.That(body.bounds.min.y, Is.EqualTo(4f).Within(0.0001f));
                Assert.That(root.GetComponentsInChildren<Collider2D>(true), Is.Empty);
                Assert.That(root.GetComponentsInChildren<Collider>(true), Is.Empty);

                Assert.Throws<ArgumentOutOfRangeException>(() => view.Render(state, sprite, float.NaN));
                Assert.That(view.State, Is.SameAs(moved));
                view.Clear();
                Assert.That(view.IsBound, Is.False);
                Assert.That(body.enabled, Is.False);
                Assert.That(body.sprite, Is.Null);
                view.Render(state, sprite, 2f);
                Assert.That(body.enabled, Is.True);
                Assert.That(view.State, Is.SameAs(state));
                Assert.That(root.GetComponentsInChildren<SpriteRenderer>(true).Length, Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(root);
                if (sprite != null)
                    Object.DestroyImmediate(sprite);
                Object.DestroyImmediate(texture);
            }
        }
    }
}
