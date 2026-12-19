using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;
using UnityEngine;

namespace BastionMarch.Presentation.PlayModeTests
{
    [TestFixture]
    public sealed class PassageViewLayoutTests
    {
        private readonly List<GameObject>
            _createdObjects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (
                GameObject createdObject
                in _createdObjects)
            {
                if (createdObject != null)
                {
                    UnityEngine.Object.DestroyImmediate(
                        createdObject);
                }
            }

            _createdObjects.Clear();
        }

        [Test]
        public void SameDeckBoundaryCenterLiesOnSharedWall()
        {
            BastionGridLayout layout =
                CreateLayout();

            var boundary =
                new GridBoundarySegment(
                    new GridPosition(0, 0),
                    new GridPosition(1, 0));

            Vector3 center =
                layout.GetBoundaryCenterLocal(
                    boundary);

            Assert.That(
                center.x,
                Is.EqualTo(3f)
                    .Within(0.0001f));

            Assert.That(
                center.y,
                Is.EqualTo(1f)
                    .Within(0.0001f));

            Assert.That(
                center.z,
                Is.EqualTo(0f)
                    .Within(0.0001f));
        }

        [Test]
        public void StackedBoundaryCenterLiesOnSharedFloor()
        {
            BastionGridLayout layout =
                CreateLayout();

            var boundary =
                new GridBoundarySegment(
                    new GridPosition(2, 0),
                    new GridPosition(2, 1));

            Vector3 center =
                layout.GetBoundaryCenterLocal(
                    boundary);

            Assert.That(
                center.x,
                Is.EqualTo(7.5f)
                    .Within(0.0001f));

            Assert.That(
                center.y,
                Is.EqualTo(2f)
                    .Within(0.0001f));

            Assert.That(
                center.z,
                Is.EqualTo(0f)
                    .Within(0.0001f));
        }

        [Test]
        public void PassageViewUsesBoundaryOrientation()
        {
            BastionGridLayout layout =
                CreateLayout();

            PassageView passageView =
                CreatePassageView();

            Guid passageId =
                Guid.NewGuid();

            Guid sourceModuleId =
                Guid.NewGuid();

            Guid targetModuleId =
                Guid.NewGuid();

            var horizontalState =
                new PassagePresentationState(
                    passageId,
                    sourceModuleId,
                    targetModuleId,
                    new GridBoundarySegment(
                        new GridPosition(0, 0),
                        new GridPosition(1, 0)),
                    ModulePassageType.Door,
                    ModulePassageTraversalMode
                        .Bidirectional,
                    ModulePassageState.Open);

            passageView.Bind(
                horizontalState,
                layout);

            Assert.That(
                passageView.transform.localScale.y,
                Is.GreaterThan(
                    passageView.transform.localScale.x));

            var verticalState =
                new PassagePresentationState(
                    passageId,
                    sourceModuleId,
                    targetModuleId,
                    new GridBoundarySegment(
                        new GridPosition(0, 0),
                        new GridPosition(0, 1)),
                    ModulePassageType.Hatch,
                    ModulePassageTraversalMode
                        .Bidirectional,
                    ModulePassageState.Closed);

            passageView.ApplyState(
                verticalState);

            Assert.That(
                passageView.transform.localScale.x,
                Is.GreaterThan(
                    passageView.transform.localScale.y));

            Assert.That(
                passageView.State,
                Is.SameAs(
                    verticalState));
        }

        [Test]
        public void LegacyDoorMarkerStartsAtFloorWithoutInventingConfiguredInterval()
        {
            var layout = CreateLayout();
            var view = CreatePassageView();
            var boundary = new GridBoundarySegment(new GridPosition(0, 1), new GridPosition(1, 1));
            var state = Snapshot(boundary, ModulePassageType.Door);
            view.Bind(state, layout);

            Assert.That(state.HasConfiguredOpening, Is.False);
            Assert.That(view.transform.localPosition.x, Is.EqualTo(3f).Within(0.0001f));
            Assert.That(view.transform.localPosition.y - view.transform.localScale.y * 0.5f,
                Is.EqualTo(2f).Within(0.0001f));
            Assert.That(view.transform.localScale.y, Is.EqualTo(1.1f).Within(0.0001f));
        }

        [Test]
        public void ConfiguredDoorUsesExactFloorBasedLengthAcrossStateRefresh()
        {
            var layout = CreateLayout();
            var view = CreatePassageView();
            var boundary = new GridBoundarySegment(new GridPosition(1, 1), new GridPosition(0, 1));
            var door = Snapshot(boundary, ModulePassageType.Door, 0m, 0.75m);
            view.Bind(door, layout);
            Assert.That(view.transform.localPosition.x, Is.EqualTo(3f).Within(0.0001f));
            Assert.That(view.transform.localPosition.y, Is.EqualTo(2.75f).Within(0.0001f));
            Assert.That(view.transform.localScale.y, Is.EqualTo(1.5f).Within(0.0001f));
            Assert.That(view.transform.localPosition.y - view.transform.localScale.y * 0.5f,
                Is.EqualTo(2f).Within(0.0001f));

            Vector3 position = view.transform.localPosition;
            Vector3 size = view.transform.localScale;
            Color openColor = view.GetComponent<SpriteRenderer>().color;
            view.ApplyState(new PassagePresentationState(door.PassageId, door.SourceModuleId, door.TargetModuleId,
                boundary, door.Type, door.TraversalMode, ModulePassageState.Closed, 0m, 0.75m));
            Assert.That(view.transform.localPosition, Is.EqualTo(position));
            Assert.That(view.transform.localScale, Is.EqualTo(size));
            Assert.That(view.GetComponent<SpriteRenderer>().color, Is.Not.EqualTo(openColor));
        }

        [Test]
        public void ConfiguredHatchUsesExactOffsetAlongFloorRatherThanCenteredMarker()
        {
            var layout = CreateLayout();
            var view = CreatePassageView();
            // The input order is reversed; interval still increases towards +X.
            var boundary = new GridBoundarySegment(new GridPosition(2, 2), new GridPosition(2, 1));
            var hatch = Snapshot(boundary, ModulePassageType.Hatch, 0.1m, 0.4m);
            view.Bind(hatch, layout);
            Assert.That(view.transform.localPosition.y, Is.EqualTo(4f).Within(0.0001f));
            Assert.That(view.transform.localPosition.x, Is.EqualTo(6.75f).Within(0.0001f));
            Assert.That(view.transform.localScale.x, Is.EqualTo(0.9f).Within(0.0001f));
            Assert.That(view.transform.localPosition.x - view.transform.localScale.x * 0.5f,
                Is.EqualTo(6.3f).Within(0.0001f));
            Assert.That(view.transform.localPosition.x + view.transform.localScale.x * 0.5f,
                Is.EqualTo(7.2f).Within(0.0001f));
        }

        [TestCase(ModulePassageType.Hatch)]
        [TestCase(ModulePassageType.Ladder)]
        [TestCase(ModulePassageType.Stairway)]
        [TestCase(ModulePassageType.Elevator)]
        public void UnconfiguredVerticalTransitionRetainsCenteredTechnicalMarker(ModulePassageType type)
        {
            var layout = CreateLayout();
            var view = CreatePassageView();
            var boundary = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(0, 1));
            view.Bind(Snapshot(boundary, type), layout);
            Assert.That(view.transform.localPosition, Is.EqualTo(new Vector3(1.5f, 2f, 0f)));
            Assert.That(view.State.HasConfiguredOpening, Is.False);
        }

        [TestCase(16, 16, 0.5f, 0.5f)]
        [TestCase(32, 16, 0.25f, 0.75f)]
        public void RenderedMarkerMatchesOpeningRegardlessOfSpriteSizeAndPivot(
            int width, int height, float pivotX, float pivotY)
        {
            var layout = CreateLayout();
            var view = CreatePassageView();
            var renderer = view.GetComponent<SpriteRenderer>();
            var texture = new Texture2D(width, height);
            Sprite sprite = null;
            try
            {
                sprite = Sprite.Create(texture, new Rect(0f, 0f, width, height),
                    new Vector2(pivotX, pivotY), 100f, 0, SpriteMeshType.FullRect);
                renderer.sprite = sprite;

                var door = Snapshot(new GridBoundarySegment(new GridPosition(0, 1), new GridPosition(1, 1)),
                    ModulePassageType.Door, 0m, 0.75m);
                view.Bind(door, layout);
                Assert.That(renderer.enabled, Is.False);
                AssertVisibleBounds(view, new Vector2(3f, 2.75f), new Vector2(0.22f, 1.5f));
                Assert.That(VisibleRenderers(view).Min(part => part.bounds.min.y), Is.EqualTo(2f).Within(0.0001f));

                renderer.flipX = true;
                renderer.flipY = true;
                view.Refresh();
                AssertVisibleBounds(view, new Vector2(3f, 2.75f), new Vector2(0.22f, 1.5f));
                renderer.flipX = false;
                renderer.flipY = false;

                var hatch = new PassagePresentationState(door.PassageId, door.SourceModuleId, door.TargetModuleId,
                    new GridBoundarySegment(new GridPosition(2, 1), new GridPosition(2, 2)),
                    ModulePassageType.Hatch, door.TraversalMode, ModulePassageState.Closed, 0.1m, 0.4m);
                view.ApplyState(hatch);
                AssertRenderedBounds(renderer, new Vector2(6.75f, 4f), new Vector2(0.9f, 0.22f));

                renderer.flipX = true;
                renderer.flipY = true;
                view.Refresh();
                AssertRenderedBounds(renderer, new Vector2(6.75f, 4f), new Vector2(0.9f, 0.22f));
            }
            finally
            {
                foreach (var part in view.GetComponentsInChildren<SpriteRenderer>(true))
                    part.sprite = null;
                if (sprite != null)
                    UnityEngine.Object.DestroyImmediate(sprite);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [TestCase(ModulePassageType.Door)]
        [TestCase(ModulePassageType.Hatch)]
        public void ApertureStatesChangeVisiblePartsWithoutMovingOrRecreatingView(ModulePassageType type)
        {
            var layout = CreateLayout();
            var view = CreatePassageView();
            var body = view.GetComponent<SpriteRenderer>();
            var texture = new Texture2D(16, 16);
            Sprite sprite = null;
            try
            {
                sprite = Sprite.Create(texture, new Rect(0f, 0f, 16f, 16f), new Vector2(0.5f, 0.5f),
                    100f, 0, SpriteMeshType.FullRect);
                body.sprite = sprite;
                bool door = type == ModulePassageType.Door;
                var boundary = door
                    ? new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0))
                    : new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(0, 1));
                var open = Snapshot(boundary, type, door ? 0m : 0.2m, door ? 0.75m : 0.6m);
                view.Bind(open, layout);
                Vector3 position = view.transform.localPosition;
                Vector3 scale = view.transform.localScale;
                var frame = VisibleRenderers(view);
                Assert.That(body.enabled, Is.False);
                Assert.That(frame, Has.Length.EqualTo(2));
                Vector2 center = door ? new Vector2(3f, 0.75f) : new Vector2(1.2f, 2f);
                Vector2 size = door ? new Vector2(0.22f, 1.5f) : new Vector2(1.2f, 0.22f);
                AssertVisibleBounds(view, center, size);
                foreach (var part in frame)
                {
                    Assert.That(part.bounds.Contains(new Vector3(center.x, center.y, 0f)), Is.False);
                    Assert.That(part.sprite, Is.SameAs(body.sprite));
                    Assert.That(part.sharedMaterial, Is.SameAs(body.sharedMaterial));
                    Assert.That(part.sortingOrder, Is.EqualTo(body.sortingOrder + 1));
                }

                PassagePresentationState WithState(ModulePassageState state) =>
                    new PassagePresentationState(open.PassageId, open.SourceModuleId, open.TargetModuleId,
                        open.Boundary, open.Type, open.TraversalMode, state, open.StartOffset, open.EndOffset);

                view.ApplyState(WithState(ModulePassageState.Closed));
                Assert.That(body.enabled, Is.True);
                CollectionAssert.AreEqual(new[] { body }, VisibleRenderers(view));
                AssertVisibleBounds(view, center, size);

                view.ApplyState(WithState(ModulePassageState.Locked));
                Assert.That(body.enabled, Is.True);
                Assert.That(VisibleRenderers(view), Has.Length.EqualTo(2));
                Assert.That(frame[0].enabled, Is.True);
                Assert.That(frame[1].enabled, Is.False);

                view.ApplyState(WithState(ModulePassageState.Blocked));
                Assert.That(body.enabled, Is.True);
                Assert.That(VisibleRenderers(view), Has.Length.EqualTo(3));

                view.ApplyState(WithState(ModulePassageState.Destroyed));
                Assert.That(body.enabled, Is.False);
                Assert.That(VisibleRenderers(view), Has.Length.EqualTo(3));
                AssertVisibleBounds(view, center, size);

                // Replay the old snapshot to verify the view reuses its parts;
                // this does not restore a destroyed passage in Simulation.
                view.ApplyState(open);
                view.Refresh();
                CollectionAssert.AreEqual(frame, VisibleRenderers(view));
                Assert.That(view.transform.localPosition, Is.EqualTo(position));
                Assert.That(view.transform.localScale, Is.EqualTo(scale));
                Assert.That(view.GetComponentsInChildren<SpriteRenderer>(true), Has.Length.EqualTo(4));
                Assert.That(view.GetComponentsInChildren<Collider2D>(true), Is.Empty);
                Assert.That(view.GetComponentsInChildren<Collider>(true), Is.Empty);
            }
            finally
            {
                foreach (var part in view.GetComponentsInChildren<SpriteRenderer>(true))
                    part.sprite = null;
                if (sprite != null)
                    UnityEngine.Object.DestroyImmediate(sprite);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [TestCase(ModulePassageType.Ladder, 0.20f, 8)]
        [TestCase(ModulePassageType.Stairway, 0.65f, 10)]
        [TestCase(ModulePassageType.Elevator, 1f, 20)]
        public void VerticalTransitionGlyphConnectsFloorsAndReusesParts(ModulePassageType type,
            float widthFraction, int partCount)
        {
            var layout = CreateLayout();
            layout.transform.position = new Vector3(12f, -5f, 0f);
            layout.transform.localScale = new Vector3(-1.5f, 1.25f, 1f);
            var view = CreatePassageView();
            view.transform.SetParent(layout.transform, false);
            var body = view.GetComponent<SpriteRenderer>();
            var texture = new Texture2D(32, 16);
            Sprite sprite = null;
            try
            {
                sprite = Sprite.Create(texture, new Rect(0f, 0f, 32f, 16f), new Vector2(0.25f, 0.75f),
                    100f, 0, SpriteMeshType.FullRect);
                body.sprite = sprite;
                body.flipX = true;
                body.flipY = true;

                // Reverse the input boundary order; the glyph still rises from
                // the floor of the lower cell to the shared upper floor.
                var boundary = new GridBoundarySegment(new GridPosition(2, 2), new GridPosition(2, 1));
                var open = Snapshot(boundary, type);
                view.Bind(open, layout);
                Assert.That(open.HasConfiguredOpening, Is.False);
                Assert.That(body.enabled, Is.False);
                var parts = VisibleRenderers(view);
                Assert.That(parts, Has.Length.EqualTo(partCount));
                var position = view.transform.localPosition;
                var scale = view.transform.localScale;

                Vector3 center = layout.transform.TransformPoint(new Vector3(7.5f, 3f, 0f));
                float expectedWidth = layout.CellWidth * widthFraction * 1.5f;
                float expectedHeight = layout.DeckHeight * 1.25f;
                AssertVisibleBounds(view, new Vector2(center.x, center.y), new Vector2(expectedWidth, expectedHeight));
                foreach (var part in parts)
                {
                    Assert.That(part.sprite, Is.SameAs(body.sprite));
                    Assert.That(part.sharedMaterial, Is.SameAs(body.sharedMaterial));
                }

                void AssertRecess(int start, float centerX, float grooveWidth)
                {
                    var groove = parts[start];
                    Assert.That(groove.sortingOrder, Is.EqualTo(body.sortingOrder - 2));
                    Assert.That(layout.transform.InverseTransformPoint(groove.bounds.center).x,
                        Is.EqualTo(centerX).Within(0.001f));
                    Assert.That(groove.bounds.size.x,
                        Is.EqualTo(grooveWidth * 1.5f).Within(0.001f));
                    Assert.That(groove.bounds.size.y, Is.EqualTo(expectedHeight).Within(0.001f));
                    for (int i = start + 1; i < start + 8; i++)
                    {
                        var railOrRung = parts[i];
                        Assert.That(railOrRung.sortingOrder, Is.EqualTo(body.sortingOrder - 1));
                        Assert.That(railOrRung.bounds.min.x, Is.GreaterThanOrEqualTo(groove.bounds.min.x - 0.001f));
                        Assert.That(railOrRung.bounds.max.x, Is.LessThanOrEqualTo(groove.bounds.max.x + 0.001f));
                        Assert.That(railOrRung.bounds.min.y, Is.GreaterThanOrEqualTo(groove.bounds.min.y - 0.001f));
                        Assert.That(railOrRung.bounds.max.y, Is.LessThanOrEqualTo(groove.bounds.max.y + 0.001f));
                    }
                    Assert.That(parts[start + 1].bounds.size.y, Is.EqualTo(expectedHeight).Within(0.001f));
                    Assert.That(parts[start + 2].bounds.size.y, Is.EqualTo(expectedHeight).Within(0.001f));
                    foreach (var rung in parts.Skip(start + 3).Take(5))
                        Assert.That(rung.bounds.size.x, Is.EqualTo(grooveWidth * 0.80f * 1.5f).Within(0.001f));
                }

                if (type == ModulePassageType.Stairway)
                {
                    Assert.That(parts.All(part => part.sortingOrder == body.sortingOrder + 1), Is.True);
                    // Treads advance in canonical +X and +Y even when the
                    // bastion transform is mirrored.
                    var treads = parts.Where((part, index) => index % 2 == 1)
                        .Select(part => layout.transform.InverseTransformPoint(part.bounds.center)).ToArray();
                    Assert.That(treads, Has.Length.EqualTo(5));
                    for (int i = 1; i < treads.Length; i++)
                    {
                        Assert.That(treads[i].x, Is.GreaterThan(treads[i - 1].x));
                        Assert.That(treads[i].y, Is.GreaterThan(treads[i - 1].y));
                    }
                }
                else if (type == ModulePassageType.Ladder)
                {
                    AssertRecess(0, 7.5f, layout.CellWidth * 0.20f);
                }
                else
                {
                    // Four foreground shaft limits plus two recessed
                    // background ladders. The middle remains unobstructed.
                    Assert.That(parts.Take(4).All(part => part.sortingOrder == body.sortingOrder + 1), Is.True);
                    Assert.That(parts[0].bounds.size.y, Is.EqualTo(expectedHeight).Within(0.001f));
                    Assert.That(parts[1].bounds.size.y, Is.EqualTo(expectedHeight).Within(0.001f));
                    Assert.That(parts[2].bounds.size.x, Is.EqualTo(expectedWidth).Within(0.001f));
                    Assert.That(parts[3].bounds.size.x, Is.EqualTo(expectedWidth).Within(0.001f));
                    AssertRecess(4, 7.5f - layout.CellWidth * 0.34f, layout.CellWidth * 0.18f);
                    AssertRecess(12, 7.5f + layout.CellWidth * 0.34f, layout.CellWidth * 0.18f);
                    Assert.That(parts.Skip(4).All(part => !part.bounds.Contains(center)), Is.True);
                    Assert.That(view.transform.Find("ElevatorPlaybackPlatform"), Is.Null);
                }

                var reversed = new PassagePresentationState(open.PassageId, open.TargetModuleId, open.SourceModuleId,
                    boundary, type, ModulePassageTraversalMode.SourceToTargetOnly, ModulePassageState.Open);
                var previousCenters = parts.Select(part => part.bounds.center).ToArray();
                var previousColors = parts.Select(part => part.color).ToArray();
                view.ApplyState(reversed);
                CollectionAssert.AreEqual(parts, VisibleRenderers(view));
                for (int i = 0; i < parts.Length; i++)
                    Assert.That(Vector3.Distance(parts[i].bounds.center, previousCenters[i]), Is.LessThan(0.001f));

                var blocked = new PassagePresentationState(open.PassageId, open.SourceModuleId, open.TargetModuleId,
                    boundary, type, open.TraversalMode, ModulePassageState.Blocked);
                view.ApplyState(blocked);
                Assert.That(body.enabled, Is.True);
                Assert.That(VisibleRenderers(view), Has.Length.EqualTo(partCount + 1));
                Assert.That(parts.All(part => part.enabled), Is.True);
                if (type == ModulePassageType.Elevator)
                {
                    Assert.That(parts.Take(4).All(part => part.color == body.color), Is.True);
                    // The design-only recesses do not claim independent
                    // availability or inherit the elevator blockage.
                    CollectionAssert.AreEqual(previousColors.Skip(4).ToArray(),
                        parts.Skip(4).Select(part => part.color).ToArray());
                }
                else if (type == ModulePassageType.Ladder)
                {
                    Color expected = body.color;
                    expected.a *= 0.80f;
                    Assert.That(parts[0].color, Is.EqualTo(previousColors[0]));
                    Assert.That(parts.Skip(1).All(part => part.color == expected), Is.True);
                }
                else
                    Assert.That(parts.All(part => part.color == body.color), Is.True);

                view.ApplyState(open);
                view.Refresh();
                Assert.That(body.enabled, Is.False);
                CollectionAssert.AreEqual(parts, VisibleRenderers(view));
                Assert.That(view.transform.localPosition, Is.EqualTo(position));
                Assert.That(view.transform.localScale, Is.EqualTo(scale));
                Assert.That(view.GetComponentsInChildren<SpriteRenderer>(true), Has.Length.EqualTo(partCount + 1));
                Assert.That(view.GetComponentsInChildren<Collider2D>(true), Is.Empty);
                Assert.That(view.GetComponentsInChildren<Collider>(true), Is.Empty);

                // Replaying a different type on the same view must also hide
                // any pooled glyph parts left over from the taller silhouette.
                var hatch = new PassagePresentationState(open.PassageId, open.SourceModuleId, open.TargetModuleId,
                    boundary, ModulePassageType.Hatch, open.TraversalMode, ModulePassageState.Open);
                view.ApplyState(hatch);
                Assert.That(VisibleRenderers(view), Has.Length.EqualTo(2));
                Assert.That(VisibleRenderers(view).All(part => part.sortingOrder == body.sortingOrder + 1), Is.True);
                Assert.That(parts.Skip(2).All(part => !part.enabled), Is.True);
                view.ApplyState(open);
                CollectionAssert.AreEqual(parts, VisibleRenderers(view));
            }
            finally
            {
                foreach (var part in view.GetComponentsInChildren<SpriteRenderer>(true))
                    part.sprite = null;
                if (sprite != null)
                    UnityEngine.Object.DestroyImmediate(sprite);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static SpriteRenderer[] VisibleRenderers(PassageView view) =>
            view.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(renderer => renderer.enabled && renderer.sprite != null).ToArray();

        private static void AssertVisibleBounds(PassageView view, Vector2 center, Vector2 size)
        {
            var renderers = VisibleRenderers(view);
            Assert.That(renderers, Is.Not.Empty);
            Bounds bounds = renderers[0].bounds;
            foreach (var renderer in renderers.Skip(1))
                bounds.Encapsulate(renderer.bounds);
            AssertBounds(bounds, center, size);
        }

        private static void AssertRenderedBounds(SpriteRenderer renderer, Vector2 center, Vector2 size) =>
            AssertBounds(renderer.bounds, center, size);

        private static void AssertBounds(Bounds bounds, Vector2 center, Vector2 size)
        {
            Assert.That(bounds.center.x, Is.EqualTo(center.x).Within(0.0001f));
            Assert.That(bounds.center.y, Is.EqualTo(center.y).Within(0.0001f));
            Assert.That(bounds.size.x, Is.EqualTo(size.x).Within(0.0001f));
            Assert.That(bounds.size.y, Is.EqualTo(size.y).Within(0.0001f));
        }

        [Test]
        public void BoundaryIntervalProjectionRejectsInvalidOffsets()
        {
            var layout = CreateLayout();
            var boundary = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0));
            Assert.Throws<ArgumentException>(() =>
                layout.GetBoundaryIntervalLocal(boundary, 0.5m, 0.5m, out _, out _));
            Assert.Throws<ArgumentException>(() =>
                layout.GetBoundaryIntervalLocal(boundary, -0.1m, 0.5m, out _, out _));
            Assert.Throws<ArgumentException>(() =>
                layout.GetBoundaryIntervalLocal(boundary, 0m, 1.1m, out _, out _));
        }

        private static PassagePresentationState Snapshot(GridBoundarySegment boundary, ModulePassageType type,
            decimal? start = null, decimal? end = null) =>
            new PassagePresentationState(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                boundary, type, ModulePassageTraversalMode.Bidirectional, ModulePassageState.Open, start, end);

        private BastionGridLayout CreateLayout()
        {
            var gameObject =
                new GameObject(
                    "TestBastionGridLayout");

            _createdObjects.Add(
                gameObject);

            return gameObject.AddComponent<
                BastionGridLayout>();
        }

        private PassageView CreatePassageView()
        {
            var gameObject =
                new GameObject(
                    "TestPassageView");

            _createdObjects.Add(
                gameObject);

            gameObject.AddComponent<
                SpriteRenderer>();

            return gameObject.AddComponent<
                PassageView>();
        }
    }
}