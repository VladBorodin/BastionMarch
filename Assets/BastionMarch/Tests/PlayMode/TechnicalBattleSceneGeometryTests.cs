using System;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class TechnicalBattleSceneGeometryTests
    {
        [TestCase(TechnicalBattleScenarioKind.BastionDuel, -58.5f, 2f, 27f, 8f)]
        [TestCase(TechnicalBattleScenarioKind.DefendBase, -55.5f, 0f, 21f, 6f)]
        public void GridPoseUsesDeclaredOriginAndDimensionsAtSharedScale(TechnicalBattleScenarioKind kind,
            float minX, float minY, float width, float height)
        {
            var state = TechnicalBattleScenario.Create(kind).Capture();
            var own = state.Owned.Bastions.Single();
            var grid = state.OwnGridLayouts.Single();
            var projection = new BattleSceneCoordinateProjection(default, new Vector3(4f, 5f, 0f), 0.5f);
            var cellSize = new Vector2(6f, 4f);
            var origin = new Vector2(3f, 1f);

            TechnicalBattleSceneGeometry.GetOwnGridPose(own, grid, projection, cellSize, origin,
                out var position, out var scale);
            var bottom = position + Vector3.Scale(new Vector3(origin.x, origin.y, 0f), scale);
            var top = bottom + Vector3.Scale(new Vector3(own.Bastion.Width * cellSize.x,
                own.Bastion.DeckCount * cellSize.y, 0f), scale);

            Assert.That(bottom, Is.EqualTo(new Vector3(4f + minX * 0.5f, 5f + minY * 0.5f, 0f)));
            Assert.That(top, Is.EqualTo(bottom + new Vector3(width * 0.5f, height * 0.5f, 0f)));
            Assert.That(scale.x, Is.EqualTo(0.25f));
            Assert.That(scale.y, Is.EqualTo(0.25f));
        }

        [Test]
        public void OutlineForDisclosedBaseUsesObservedEnvelopeNotAGrid()
        {
            var state = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.AssaultBase).Capture();
            var outline = TechnicalBattleSceneGeometry.GetIntelOutlines(state.Intel).Single();
            Assert.That(outline.IsArea, Is.False);
            Assert.That(outline.ObservationId, Is.EqualTo(state.Intel.Contacts.Single().ParticipantId));
            Assert.That(outline.Bounds.Min, Is.EqualTo(new BattlePosition(33m, 0m)));
            Assert.That(outline.Bounds.Max, Is.EqualTo(new BattlePosition(57m, 8m)));
            Assert.That(state.Owned.TryGetBastion(outline.ObservationId, out _), Is.False);
        }

        [Test]
        public void AreaOutlineDoesNotInventEnemyEnvelopeAndUnknownHasNoOutline()
        {
            var area = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.BastionDuel,
                TechnicalBattleIntelMode.SuspectedArea).Capture();
            var outline = TechnicalBattleSceneGeometry.GetIntelOutlines(area.Intel).Single();
            Assert.That(outline.IsArea, Is.True);
            Assert.That(outline.ObservationId, Is.EqualTo(area.Intel.Areas.Single().AreaId));
            Assert.That(outline.Bounds.Min, Is.EqualTo(new BattlePosition(25m, 0m)));
            Assert.That(outline.Bounds.Max, Is.EqualTo(new BattlePosition(70m, 15m)));
            Assert.That(area.Intel.Contacts, Is.Empty);

            var unknown = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.BastionDuel,
                TechnicalBattleIntelMode.Unobserved).Capture();
            Assert.That(TechnicalBattleSceneGeometry.GetIntelOutlines(unknown.Intel), Is.Empty);
        }

        [Test]
        public void GeometrylessContactHasNoOutlineAndOldGeometryKeepsItsDisclosedBounds()
        {
            var side = Guid.NewGuid();
            var pointOnly = new BattleIntelContact(Guid.NewGuid(), new BattlePosition(8m, 4m), 1, 1);
            var old = new BattleIntelContact(Guid.NewGuid(), new BattlePosition(30m, 5m), 1, 1,
                new BattleGeometry(12m, 7m, BattleFacing.Left));
            var intel = BattleIntelPresentationState.Capture(side,
                new BattleIntelSnapshot(side, 1, 2, new[] { pointOnly, old }));

            var outline = TechnicalBattleSceneGeometry.GetIntelOutlines(intel).Single();
            Assert.That(outline.ObservationId, Is.EqualTo(old.ParticipantId));
            Assert.That(outline.Freshness, Is.EqualTo(BattleContactFreshness.LastKnown));
            Assert.That(outline.Bounds.Min, Is.EqualTo(new BattlePosition(24m, 5m)));
            Assert.That(outline.Bounds.Max, Is.EqualTo(new BattlePosition(36m, 12m)));
        }

        [Test]
        public void RejectsGridFromDifferentScenario()
        {
            var first = TechnicalBattleScenario.Create().Capture();
            var second = TechnicalBattleScenario.Create().Capture();
            var projection = new BattleSceneCoordinateProjection(default, Vector3.zero, 1f);
            Assert.Throws<ArgumentException>(() => TechnicalBattleSceneGeometry.GetOwnGridPose(
                first.Owned.Bastions.Single(), second.OwnGridLayouts.Single(), projection,
                new Vector2(3f, 2f), Vector2.zero, out _, out _));
        }
    }
}
