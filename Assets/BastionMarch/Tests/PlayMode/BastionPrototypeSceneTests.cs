using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Presentation.CameraControl;
using BastionMarch.Presentation.Localization;
using BastionMarch.Presentation.Prototype;
using BastionMarch.Presentation.Visuals;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Resolution;
using Object = UnityEngine.Object;
using ProtectionChannel = BastionMarch.Presentation.Bastions.BastionHullProtectionView.Channel;
using PartitionProtectionChannel = BastionMarch.Presentation.Bastions.BastionPartitionProtectionView.Channel;
using ShieldChannel = BastionMarch.Presentation.Bastions.BastionShieldView.Channel;

namespace BastionMarch.Presentation.PlayModeTests
{
    [TestFixture]
    public sealed class BastionPrototypeSceneTests
    {
        private const string PrototypeSceneName = "BastionPrototype";

        [UnityTest]
        public IEnumerator ProtectionDiagnosticsVisibilityDoesNotHideStructureOrChangeSnapshot()
        {
            var view = Object.FindAnyObjectByType<BastionView>();
            Assert.That(view, Is.Not.Null);
            var state = view.State;
            var hull = view.GetComponentInChildren<BastionHullProtectionView>();
            var partitions = view.GetComponentInChildren<BastionPartitionProtectionView>();
            var outline = view.GetComponentInChildren<BastionHullOutlineView>();
            var doors = view.GetComponentInChildren<BastionCompartmentDoorView>();
            var shields = view.GetComponentInChildren<BastionShieldView>();
            Assert.That(hull, Is.Not.Null);
            Assert.That(partitions, Is.Not.Null);
            Assert.That(outline, Is.Not.Null);
            Assert.That(doors, Is.Not.Null);
            Assert.That(shields, Is.Not.Null);
            Assert.That(view.ShowHullProtectionDiagnostics, Is.True);
            Assert.That(view.ShowPartitionProtectionDiagnostics, Is.True);
            int hullFullCount = hull.RenderedSegmentCount;
            int partitionFullCount = partitions.RenderedSegmentCount;
            bool HasChannel(MonoBehaviour overlay, string channel) => overlay.GetComponentsInChildren<LineRenderer>()
                .Any(line => line.enabled && line.name.Contains("_" + channel + "_"));
            Assert.That(HasChannel(hull, "BaseArmor"), Is.True);
            Assert.That(HasChannel(hull, "OpeningCover"), Is.True);
            Assert.That(HasChannel(partitions, "BaseArmor"), Is.True);
            Assert.That(HasChannel(partitions, "PassageCover"), Is.True);
            try
            {
                view.SetProtectionDiagnosticsVisibility(false, false);
                Assert.That(hull.RenderedSegmentCount, Is.LessThan(hullFullCount));
                Assert.That(partitions.RenderedSegmentCount, Is.LessThan(partitionFullCount));
                Assert.That(HasChannel(hull, "BaseArmor") || HasChannel(partitions, "BaseArmor"), Is.False);
                Assert.That(HasChannel(hull, "OpeningCover") && HasChannel(partitions, "PassageCover"), Is.True);
                view.Render(state);
                Assert.That(view.State, Is.SameAs(state));
                Assert.That(HasChannel(hull, "BaseArmor") || HasChannel(partitions, "BaseArmor"), Is.False);
                Assert.That(outline.gameObject.activeInHierarchy && doors.gameObject.activeInHierarchy &&
                    shields.gameObject.activeInHierarchy, Is.True);
                view.SetProtectionDiagnosticsVisibility(true, false);
                Assert.That(hull.RenderedSegmentCount, Is.EqualTo(hullFullCount));
                Assert.That(HasChannel(hull, "BaseArmor"), Is.True);
                Assert.That(HasChannel(partitions, "BaseArmor"), Is.False);
                view.SetProtectionDiagnosticsVisibility(false, true);
                Assert.That(HasChannel(hull, "BaseArmor"), Is.False);
                Assert.That(HasChannel(partitions, "BaseArmor"), Is.True);
                Assert.That(partitions.RenderedSegmentCount, Is.EqualTo(partitionFullCount));
                Assert.That(view.State, Is.SameAs(state));
                Assert.That(view.ModuleViews.Count, Is.EqualTo(state.ModuleCount));
            }
            finally
            {
                view.SetProtectionDiagnosticsVisibility(true, true);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator TechnicalStandKeepsAllStructuralLayersAndHitTargetsAlignedAcrossPoses()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var selection = Object.FindAnyObjectByType<ModuleSelectionController>();
            var layout = view.GetComponent<BastionGridLayout>();
            var root = view.transform;

            // Exercise the populated regression scene, not isolated glyphs.
            var layers = new MonoBehaviour[]
            {
                view.GetComponentInChildren<BastionGridView>(),
                view.GetComponentInChildren<BastionHullOutlineView>(),
                view.GetComponentInChildren<BastionPartitionOutlineView>(),
                view.GetComponentInChildren<BastionCompartmentDoorView>(),
                view.GetComponentInChildren<BastionHullProtectionView>(),
                view.GetComponentInChildren<BastionPartitionProtectionView>(),
                view.GetComponentInChildren<BastionExteriorAttachmentOutlineView>(),
                view.GetComponentInChildren<BastionExteriorSocketMarkerView>(),
                view.GetComponentInChildren<BastionShieldView>()
            };
            foreach (var layer in layers)
            {
                Assert.That(layer, Is.Not.Null);
                Assert.That(layer.GetComponentsInChildren<LineRenderer>(), Is.Not.Empty, layer.name);
                Assert.That(layer.GetComponentsInChildren<Collider2D>(true), Is.Empty, layer.name);
                Assert.That(layer.GetComponentsInChildren<Collider>(true), Is.Empty, layer.name);
            }

            LineRenderer[] CurrentLines() => layers.SelectMany(layer =>
                layer.GetComponentsInChildren<LineRenderer>()).ToArray();

            var lines = CurrentLines().ToDictionary(line => line, line => ShieldPath(line, layout));
            var orders = lines.Keys.ToDictionary(line => line, line => line.sortingOrder);
            var materials = lines.Keys.ToDictionary(line => line, line => line.sharedMaterial);
            var modules = view.ModuleViews.ToArray();
            var passages = view.PassageViews.ToArray();
            var brigades = view.BrigadeViews.ToArray();
            Assert.That(modules.Any(item => item.State.Size.Width > 1 && item.State.Size.Height > 1), Is.True);
            Assert.That(passages, Is.Not.Empty);
            Assert.That(brigades, Is.Not.Empty);

            // Include the visible sprites and the presentation roots in the
            // same projection comparison as the structural line vertices.
            var spriteRoots = modules.Select(item => item.transform)
                .Concat(passages.Select(item => item.transform))
                .Concat(brigades.Select(item => item.transform))
                .ToArray();
            var spriteCenters = spriteRoots.ToDictionary(item => item,
                item => layout.transform.InverseTransformPoint(item.position));
            var moduleTop = modules.SelectMany(item => item.GetComponentsInChildren<SpriteRenderer>())
                .Where(item => item.enabled).Max(item => item.sortingOrder);
            var partitionLines = layers[2].GetComponentsInChildren<LineRenderer>();
            Assert.That(layers[0].GetComponentsInChildren<LineRenderer>().Max(item => item.sortingOrder),
                Is.LessThan(moduleTop));
            Assert.That(partitionLines.Min(item => item.sortingOrder), Is.GreaterThan(moduleTop));
            Assert.That(layers[1].GetComponentsInChildren<LineRenderer>().Min(item => item.sortingOrder),
                Is.GreaterThan(partitionLines.Max(item => item.sortingOrder)));
            Assert.That(layers[4].GetComponentsInChildren<LineRenderer>().Min(item => item.sortingOrder),
                Is.GreaterThan(partitionLines.Max(item => item.sortingOrder)));
            Assert.That(passages.Min(item => item.GetComponent<SpriteRenderer>().sortingOrder),
                Is.GreaterThan(layers[1].GetComponentsInChildren<LineRenderer>().Max(item => item.sortingOrder)));

            var originalPosition = root.localPosition;
            var originalRotation = root.localRotation;
            var originalScale = root.localScale;
            try
            {
                var poses = new[]
                {
                    (Scale: new Vector3(0.7f, 0.7f, 1f), Angle: 0f),
                    (Scale: new Vector3(-1.25f, 1.25f, 1f), Angle: 0f),
                    (Scale: new Vector3(-1.1f, 1.6f, 1f), Angle: 17f)
                };
                foreach (var pose in poses)
                {
                    root.localPosition = originalPosition + new Vector3(1.7f, -0.8f, 0f);
                    root.localRotation = originalRotation * Quaternion.Euler(0f, 0f, pose.Angle);
                    root.localScale = Vector3.Scale(originalScale, pose.Scale);
                    presenter.RefreshPresentation();
                    Physics2D.SyncTransforms();

                    CollectionAssert.AreEquivalent(modules, view.ModuleViews);
                    CollectionAssert.AreEquivalent(passages, view.PassageViews);
                    CollectionAssert.AreEquivalent(brigades, view.BrigadeViews);
                    CollectionAssert.AreEquivalent(lines.Keys, CurrentLines());

                    foreach (var pair in lines)
                    {
                        var line = pair.Key;
                        Assert.That(line.enabled, Is.True, line.name);
                        Assert.That(line.positionCount, Is.EqualTo(pair.Value.Length), line.name);
                        Assert.That(line.sortingOrder, Is.EqualTo(orders[line]), line.name);
                        Assert.That(line.sharedMaterial, Is.SameAs(materials[line]), line.name);
                        for (int i = 0; i < pair.Value.Length; i++)
                            AssertExteriorPoint(line, i, layout, pair.Value[i]);
                    }

                    foreach (var pair in spriteCenters)
                        Assert.That(Vector3.Distance(pair.Key.position, layout.transform.TransformPoint(pair.Value)),
                            Is.LessThan(0.001f), pair.Key.name);

                    // Resolve a real transformed 2D hit, then dispatch the
                    // same pointer handler used by the EventSystem.
                    foreach (var module in modules)
                    {
                        var state = module.State;
                        var center = layout.GetModuleCenterWorld(state.Position, state.Size);
                        var hits = Physics2D.OverlapPointAll((Vector2)center)
                            .Where(hit => hit.transform.IsChildOf(root)).ToArray();
                        Assert.That(hits.Length, Is.EqualTo(1), module.name);
                        Assert.That(hits[0], Is.SameAs(module.GetComponent<BoxCollider2D>()));
                        Assert.That(EventSystem.current, Is.Not.Null);
                        ExecuteEvents.Execute(hits[0].gameObject, new PointerEventData(EventSystem.current)
                            { button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerClickHandler);
                        Assert.That(selection.SelectedView, Is.SameAs(module));
                        Assert.That(selection.SelectedState.ModuleId, Is.EqualTo(module.ModuleId));
                    }
                }
            }
            finally
            {
                selection.ClearSelection();
                root.localPosition = originalPosition;
                root.localRotation = originalRotation;
                root.localScale = originalScale;
                presenter.RefreshPresentation();
                Physics2D.SyncTransforms();
            }

            // Deferred destruction must not leave duplicate geometry after a
            // refresh. All populated layers stay live at the original pose.
            yield return null;
            CollectionAssert.AreEquivalent(lines.Keys, CurrentLines());
        }

        [UnityTest]
        public IEnumerator PrototypeShieldBubbleEnclosesEquipmentAndKeepsOneGaugePerModule()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var layout = view.GetComponent<BastionGridLayout>();
            var overlay = view.GetComponentInChildren<BastionShieldView>();
            Assert.That(overlay, Is.Not.Null);
            Assert.That(overlay.gameObject.name, Is.EqualTo("GeneratedShields"));
            Assert.That(overlay.RenderedShieldCount, Is.EqualTo(2));
            Assert.That(overlay.GetComponentsInChildren<Collider>(), Is.Empty);
            Assert.That(overlay.GetComponentsInChildren<Collider2D>(), Is.Empty);

            var state = presenter.CurrentState;
            Assert.That(state.ModuleCount, Is.EqualTo(10));
            var global = state.Shields.Single(item => item.Mode == ShieldCoverageMode.Global);
            var local = state.Shields.Single(item => item.Mode == ShieldCoverageMode.Local);
            Assert.That(global.Boundaries.Count, Is.EqualTo(4));
            Assert.That(local.Boundaries.Count, Is.EqualTo(1));
            Assert.That(local.Direction, Is.EqualTo(GridDirection.Up));
            foreach (var shield in state.Shields)
            {
                Assert.That(shield.Stage, Is.EqualTo(ShieldSetupStage.SettingUp));
                Assert.That(shield.SetupPhasesRemaining, Is.EqualTo(2));
                Assert.That(shield.CurrentCharge, Is.Zero);
                Assert.That(shield.IsFieldActive, Is.False);
                GetShieldLine(overlay, shield.ModuleId, ShieldChannel.ChargeTrack, -1, 0);
                GetShieldLine(overlay, shield.ModuleId, ShieldChannel.ActivationThreshold, -1, 0);
                GetShieldLine(overlay, shield.ModuleId, ShieldChannel.SetupRemaining, -1, 0);
                Assert.That(overlay.TryGetLine(shield.ModuleId, ShieldChannel.ChargeTrack, 0, 0, out _), Is.False);
                Assert.That(overlay.TryGetLine(shield.ModuleId, ShieldChannel.ChargeFill, -1, 0, out _), Is.False);
                for (int i = 0; i < shield.Boundaries.Count; i++)
                {
                    var first = GetShieldLine(overlay, shield.ModuleId, ShieldChannel.FieldBoundary, i, 0);
                    var next = GetShieldLine(overlay, shield.ModuleId, ShieldChannel.FieldBoundary, i, 1);
                    var tip = first.transform.TransformPoint(first.GetPosition(first.positionCount - 1));
                    Assert.That(Vector3.Distance(tip, next.transform.TransformPoint(next.GetPosition(0))),
                        Is.GreaterThan(0.001f));
                }
            }

            var globalLine = GetShieldLine(overlay, global.ModuleId, ShieldChannel.FieldBoundary, 2, 0);
            var localLine = GetShieldLine(overlay, local.ModuleId, ShieldChannel.FieldBoundary, 0, 0);
            Assert.That(localLine.widthMultiplier, Is.GreaterThan(globalLine.widthMultiplier));
            Assert.That(localLine.sortingOrder, Is.GreaterThan(globalLine.sortingOrder));
            GetShieldLine(overlay, local.ModuleId, ShieldChannel.LocalEndpoint, 0, 0);
            GetShieldLine(overlay, local.ModuleId, ShieldChannel.LocalEndpoint, 0, 1);
            Assert.That(overlay.TryGetLine(global.ModuleId, ShieldChannel.LocalEndpoint, 0, 0, out _), Is.False);
            var last = GetShieldLine(overlay, local.ModuleId, ShieldChannel.FieldBoundary, 0, 5);
            var localEdge = local.Boundaries.Single();
            var bubble = GetShieldLine(overlay, global.ModuleId, ShieldChannel.FieldRim, -1, 0);
            var arc = GetShieldLine(overlay, local.ModuleId, ShieldChannel.FieldRim, -1, 0);
            Assert.That(bubble.loop, Is.True);
            Assert.That(arc.loop, Is.False);
            Assert.That(bubble.startColor.a, Is.LessThan(globalLine.startColor.a));
            var ring = ShieldPath(bubble, layout);
            Assert.That(ring.Length, Is.GreaterThan(32));
            AssertShieldEnclosesSnapshot(ring, layout, state);
            var points = ShieldPath(arc, layout);
            foreach (var point in points)
                AssertInsideBubble(ring, point);
            var start = layout.GetBoundaryPointLocal(localEdge.StartX, localEdge.StartDeck);
            var end = layout.GetBoundaryPointLocal(localEdge.EndX, localEdge.EndDeck);
            Assert.That(points[0].x, Is.EqualTo(start.x).Within(0.001f));
            Assert.That(points[points.Length - 1].x, Is.EqualTo(end.x).Within(0.001f));
            Assert.That(points[points.Length / 2].y, Is.GreaterThan(points[0].y));
            Assert.That(points.Min(point => point.y), Is.GreaterThan(start.y));
            foreach (var box in state.ExteriorAttachments.SelectMany(item => item.ContactBounds
                         .Concat(item.FireObstructionBounds).Concat(item.MountingZones)))
            {
                layout.GetAttachmentBoundsLocal(box, out var min, out var max);
                if (max.x >= start.x && min.x <= end.x)
                    Assert.That(points.Min(point => point.y), Is.GreaterThan(max.y));
            }
            AssertExteriorPoint(localLine, 0, layout, points[0]);
            AssertExteriorPoint(last, last.positionCount - 1, layout, points[points.Length - 1]);
            int count = overlay.RenderedSegmentCount;
            var material = globalLine.sharedMaterial;
            presenter.RefreshPresentation();
            Assert.That(overlay.RenderedSegmentCount, Is.EqualTo(count));
            Assert.That(GetShieldLine(overlay, global.ModuleId, ShieldChannel.FieldBoundary, 2, 0), Is.SameAs(globalLine));
            Assert.That(globalLine.sharedMaterial, Is.SameAs(material));
            Assert.That(GetShieldLine(overlay, global.ModuleId, ShieldChannel.FieldRim, -1, 0), Is.SameAs(bubble));
            CollectionAssert.AreEqual(ring, ShieldPath(bubble, layout));

            view.Clear();
            Assert.That(overlay.RenderedShieldCount, Is.Zero);
            Assert.That(overlay.RenderedSegmentCount, Is.Zero);
            Assert.That(globalLine.enabled, Is.False);
            yield return null;
            Assert.That(overlay.GetComponentsInChildren<LineRenderer>(), Is.Empty);
        }

        [UnityTest]
        public IEnumerator ShieldBubbleRefitsProtrusionsAndShrinksWhenRemoved()
        {
            var state = Object.FindAnyObjectByType<BastionPresenter>().CurrentState;
            var view = Object.FindAnyObjectByType<BastionView>();
            var layout = view.GetComponent<BastionGridLayout>();
            var overlay = view.GetComponentInChildren<BastionShieldView>();
            var global = state.Shields.Single(item => item.Mode == ShieldCoverageMode.Global);
            var bubble = GetShieldLine(overlay, global.ModuleId, ShieldChannel.FieldRim, -1, 0);
            var original = ShieldPath(bubble, layout);
            var edges = global.Boundaries.ToArray();
            var empty = Array.Empty<BastionAttachmentLocalBounds>();

            // Exercise each projection separately. A contact rectangle must
            // not be required for a reservation or an obstruction to count.
            void Check(BastionAttachmentLocalBounds[] contacts, BastionAttachmentLocalBounds[] obstructions,
                BastionAttachmentLocalBounds[] zones)
            {
                var extra = new ExteriorAttachmentPresentationState(Guid.NewGuid(), new[] { state.HullFaces.First() },
                    contacts, obstructions, zones);
                var expanded = new BastionPresentationState(state.BastionId, state.Name, state.Width, state.DeckCount,
                    state.Modules, state.Passages, state.Brigades, state.HullFaces, state.PartitionBoundaries,
                    state.ExteriorAttachments.Concat(new[] { extra }), shields: state.Shields.Reverse());
                overlay.Render(expanded, layout);
                Assert.That(GetShieldLine(overlay, global.ModuleId, ShieldChannel.FieldRim, -1, 0), Is.SameAs(bubble));
                var updated = ShieldPath(bubble, layout);
                Assert.That(updated.SequenceEqual(original), Is.False);
                AssertShieldEnclosesSnapshot(updated, layout, expanded);
                CollectionAssert.AreEqual(edges, global.Boundaries);
                overlay.Render(state, layout);
                CollectionAssert.AreEqual(original, ShieldPath(bubble, layout));
            }

            Check(new[] { new BastionAttachmentLocalBounds(-4m, 1m, 0m, 2m) }, empty, empty);
            Check(empty, new[] { new BastionAttachmentLocalBounds(8m, 2m, 12m, 3m) }, empty);
            Check(empty, empty, new[] { new BastionAttachmentLocalBounds(1m, -5m, 2m, 0m) });
            Check(new[] { new BastionAttachmentLocalBounds(6.5m, 3m, 7m, 8m) }, empty, empty);
            yield return null;
            Assert.That(overlay.GetComponentsInChildren<LineRenderer>().Length, Is.EqualTo(overlay.RenderedSegmentCount));
        }

        [UnityTest]
        public IEnumerator ShieldOverlayTracksPaidSetupAndChargeAndClearsUnconfirmedGeometry()
        {
            var root = new GameObject("ShieldOverlayFixture");
            try
            {
                root.transform.position = new Vector3(7f, -3f, 0f);
                root.transform.localScale = new Vector3(-1.25f, 1.5f, 1f);
                root.transform.rotation = Quaternion.Euler(0f, 0f, 17f);
                var layout = root.AddComponent<BastionGridLayout>();
                var child = new GameObject("OffsetShieldOverlay");
                child.transform.SetParent(root.transform, false);
                child.transform.localPosition = new Vector3(0.7f, -0.5f, 0f);
                var overlay = child.AddComponent<BastionShieldView>();

                var bastion = new Bastion("shield-progress-view", 4, 4);
                var sample = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
                var definition = new ModuleDefinition("shield.view.test", "shield.view.test.name",
                    sample.Category, sample.Type, new GridSize(1, 1), 1, 1, 10, 5, 2, 0, 1, 0,
                    new CrewRequirement(0, 0, 0), new IModuleFeatureDefinition[]
                    {
                        new ShieldModuleFeatureDefinition(new ShieldFieldDefinition(100L, 40L, 1L, 3L, 1L),
                            true, new GridPosition(0, 0), 2, 10L)
                    });
                var installed = bastion.TryInstallModule(definition, new GridPosition(1, 2));
                Assert.That(installed.IsSuccess, Is.True);
                var module = installed.Module;
                var generatorDefinition = new ModuleDefinition("shield.view.generator", "shield.view.generator.name",
                    sample.Category, sample.Type, new GridSize(1, 1), 1, 1, 10, 5, 2, 0, 0, 0,
                    new CrewRequirement(0, 0, 0), new IModuleFeatureDefinition[]
                    { new PowerGenerationFeatureDefinition(101, 0) });
                var generator = bastion.TryInstallModule(generatorDefinition, new GridPosition(0, 0));
                Assert.That(generator.IsSuccess, Is.True);
                generator.Module.SetPowerMode(ModulePowerMode.Active);
                module.SetPowerMode(ModulePowerMode.Active);
                BastionPresentationState Refresh()
                {
                    var snapshot = BastionPresentationStateFactory.Capture(bastion);
                    overlay.Render(snapshot, layout);
                    return snapshot;
                }

                Refresh();
                Assert.That(overlay.RenderedShieldCount, Is.EqualTo(1));
                Assert.That(overlay.RenderedSegmentCount, Is.EqualTo(2));
                var track = GetShieldLine(overlay, module.Id, ShieldChannel.ChargeTrack, -1, 0);
                Assert.That(overlay.TryGetLine(module.Id, ShieldChannel.FieldBoundary, 0, 0, out _), Is.False);
                var material = track.sharedMaterial;

                var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 4);
                Assert.That(session.TryRequestShieldConfiguration(module.Id, ShieldCoverageMode.Local, GridDirection.Up), Is.True);
                Refresh();
                var setup = GetShieldLine(overlay, module.Id, ShieldChannel.SetupRemaining, -1, 0);
                float setupLength = Vector3.Distance(setup.GetPosition(0), setup.GetPosition(1));
                var first = GetShieldLine(overlay, module.Id, ShieldChannel.FieldBoundary, 0, 0);
                var last = GetShieldLine(overlay, module.Id, ShieldChannel.FieldBoundary, 0, 5);
                var endpoint = GetShieldLine(overlay, module.Id, ShieldChannel.LocalEndpoint, 0, 1);
                AssertExteriorPoint(first, 0, layout, new Vector3(0f, 9f, 0f));
                AssertExteriorPoint(last, last.positionCount - 1, layout, new Vector3(9f, 9f, 0f));
                var rim = GetShieldLine(overlay, module.Id, ShieldChannel.FieldRim, -1, 0);
                Assert.That(rim.loop, Is.False);
                Assert.That(ShieldPath(rim, layout)[rim.positionCount / 2].y, Is.GreaterThan(9f));
                var setupColor = first.startColor;
                Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
                session.ResolveCurrentPhase();
                Refresh();
                Assert.That(GetShieldLine(overlay, module.Id, ShieldChannel.SetupRemaining, -1, 0), Is.SameAs(setup));
                Assert.That(Vector3.Distance(setup.GetPosition(0), setup.GetPosition(1)),
                    Is.EqualTo(setupLength * 0.5f).Within(0.001f));

                session.ResolveCurrentPhase();
                Refresh();
                Assert.That(overlay.TryGetLine(module.Id, ShieldChannel.SetupRemaining, -1, 0, out _), Is.False);
                Assert.That(setup.enabled, Is.False);
                Assert.That(GetShieldLine(overlay, module.Id, ShieldChannel.FieldBoundary, 0, 0), Is.SameAs(first));
                Assert.That(first.startColor, Is.Not.EqualTo(setupColor));
                var chargingColor = first.startColor;
                session.ResolveCurrentPhase();
                var ready = Refresh().Shields.Single();
                Assert.That(ready.Stage, Is.EqualTo(ShieldSetupStage.Ready));
                Assert.That(ready.IsFieldActive, Is.Null);
                Assert.That(ready.CurrentCharge, Is.EqualTo(40L));
                Assert.That(first.startColor, Is.Not.EqualTo(chargingColor));
                Assert.That(overlay.TryGetLine(module.Id, ShieldChannel.FieldBoundary, 0, 1, out _), Is.True);
                var fill = GetShieldLine(overlay, module.Id, ShieldChannel.ChargeFill, -1, 0);
                Assert.That(Vector3.Distance(fill.GetPosition(0), fill.GetPosition(1)),
                    Is.EqualTo(Vector3.Distance(track.GetPosition(0), track.GetPosition(1)) * 0.4f).Within(0.001f));

                session.ResolveCurrentPhase();
                Refresh();
                Assert.That(GetShieldLine(overlay, module.Id, ShieldChannel.ChargeFill, -1, 0), Is.SameAs(fill));
                Assert.That(Vector3.Distance(fill.GetPosition(0), fill.GetPosition(1)),
                    Is.EqualTo(Vector3.Distance(track.GetPosition(0), track.GetPosition(1)) * 0.8f).Within(0.001f));

                Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
                Assert.That(session.TryRequestShieldConfiguration(module.Id, ShieldCoverageMode.Global, null), Is.True);
                var global = Refresh();
                Assert.That(global.Shields.Single().CurrentCharge, Is.EqualTo(55L));
                Assert.That(GetShieldLine(overlay, module.Id, ShieldChannel.FieldRim, -1, 0), Is.SameAs(rim));
                Assert.That(rim.loop, Is.True);
                AssertShieldEnclosesSnapshot(ShieldPath(rim, layout), layout, global);
                Assert.That(overlay.TryGetLine(module.Id, ShieldChannel.LocalEndpoint, 0, 1, out _), Is.False);
                Assert.That(endpoint.enabled, Is.False);
                for (int i = 0; i < 4; i++)
                    GetShieldLine(overlay, module.Id, ShieldChannel.FieldBoundary, i, 0);
                Assert.That(GetShieldLine(overlay, module.Id, ShieldChannel.ChargeTrack, -1, 0), Is.SameAs(track));
                Assert.That(track.sharedMaterial, Is.SameAs(material));

                var missing = new BastionPresentationState(global.BastionId, global.Name, global.Width, global.DeckCount,
                    global.Modules, global.Passages, global.Brigades);
                overlay.Render(missing, layout);
                Assert.That(overlay.RenderedShieldCount, Is.Zero);
                Assert.That(overlay.RenderedSegmentCount, Is.Zero);
                Assert.That(track.enabled, Is.False);
                yield return null;
                Assert.That(overlay.GetComponentsInChildren<LineRenderer>(), Is.Empty);
                overlay.Render(global, layout);
                Assert.That(GetShieldLine(overlay, module.Id, ShieldChannel.ChargeTrack, -1, 0).sharedMaterial,
                    Is.SameAs(material));
                overlay.Clear();
                Assert.That(overlay.RenderedSegmentCount, Is.Zero);
                yield return null;
                Assert.That(overlay.GetComponentsInChildren<LineRenderer>(), Is.Empty);
            }
            finally
            {
                Object.Destroy(root);
            }
        }

        private static Vector3[] ShieldPath(LineRenderer line, BastionGridLayout layout)
        {
            Assert.That(line.useWorldSpace, Is.False);
            return Enumerable.Range(0, line.positionCount).Select(index =>
                layout.transform.InverseTransformPoint(line.transform.TransformPoint(line.GetPosition(index)))).ToArray();
        }

        private static void AssertShieldEnclosesSnapshot(Vector3[] ring, BastionGridLayout layout,
            BastionPresentationState state)
        {
            foreach (var edge in state.Shields.Single(item => item.Mode == ShieldCoverageMode.Global).Boundaries)
            {
                AssertInsideBubble(ring, layout.GetBoundaryPointLocal(edge.StartX, edge.StartDeck));
                AssertInsideBubble(ring, layout.GetBoundaryPointLocal(edge.EndX, edge.EndDeck));
            }
            foreach (var box in state.ExteriorAttachments.SelectMany(item => item.ContactBounds
                         .Concat(item.FireObstructionBounds).Concat(item.MountingZones)))
            {
                layout.GetAttachmentBoundsLocal(box, out var min, out var max);
                AssertInsideBubble(ring, min);
                AssertInsideBubble(ring, max);
                AssertInsideBubble(ring, new Vector3(min.x, max.y, min.z));
                AssertInsideBubble(ring, new Vector3(max.x, min.y, min.z));
            }
        }

        private static void AssertInsideBubble(Vector3[] ring, Vector3 point)
        {
            // A convex counterclockwise loop must keep the point strictly to
            // the left of every chord, including the seam back to vertex zero.
            float clearance = float.PositiveInfinity;
            for (int i = 0; i < ring.Length; i++)
            {
                var edge = ring[(i + 1) % ring.Length] - ring[i];
                clearance = Mathf.Min(clearance, Vector3.Cross(edge.normalized, point - ring[i]).z);
            }
            Assert.That(clearance, Is.GreaterThan(0.001f), $"Shield crosses {point}");
        }

        private static LineRenderer GetShieldLine(BastionShieldView overlay, Guid moduleId, ShieldChannel channel,
            int boundary, int piece)
        {
            Assert.That(overlay.TryGetLine(moduleId, channel, boundary, piece, out var line), Is.True,
                $"Missing shield {moduleId} {channel} boundary {boundary} piece {piece}");
            return line;
        }


        [UnityTest]
        public IEnumerator PrototypePartitionProtectionRendersLayersAndIsolationWithoutFillingOpenings()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var layout = view.GetComponent<BastionGridLayout>();
            var protection = view.GetComponentInChildren<BastionPartitionProtectionView>();
            var outline = view.GetComponentInChildren<BastionPartitionOutlineView>();
            Assert.That(protection, Is.Not.Null);
            Assert.That(protection.RenderedSegmentCount, Is.GreaterThan(0));
            Assert.That(protection.GetComponentsInChildren<Collider>(), Is.Empty);
            Assert.That(protection.GetComponentsInChildren<Collider2D>(), Is.Empty);

            var before = presenter.CurrentState;
            GridBoundarySegment UpperWall(int x) => new GridBoundarySegment(
                new GridPosition(x, before.DeckCount - 1), new GridPosition(x + 1, before.DeckCount - 1));

            var intact = GetPartitionProtectionLine(protection, UpperWall(0), PartitionProtectionChannel.BaseArmor, 0m, 1m, 0);
            var damaged = GetPartitionProtectionLine(protection, UpperWall(1), PartitionProtectionChannel.BaseArmor, 0m, 1m, 0);
            Assert.That(intact.startColor, Is.Not.EqualTo(damaged.startColor));
            GetPartitionProtectionLine(protection, UpperWall(1), PartitionProtectionChannel.BaseArmor, 0m, 1m, 1);
            GetPartitionProtectionLine(protection, UpperWall(5), PartitionProtectionChannel.BaseArmor, 0m, 1m, 1);
            var reinforcement = GetPartitionProtectionLine(protection, UpperWall(5), PartitionProtectionChannel.Reinforcement,
                0m, 1m, 0);
            Assert.That(protection.TryGetSegmentRenderer(UpperWall(5), PartitionProtectionChannel.Breach,
                0m, 1m, 0, out _), Is.False);
            GetPartitionProtectionLine(protection, UpperWall(6), PartitionProtectionChannel.Breach, 0m, 1m, 0);
            var isolated = GetPartitionProtectionLine(protection, UpperWall(0), PartitionProtectionChannel.Isolation, 0m, 1m, 0);
            var uncertain = GetPartitionProtectionLine(protection, UpperWall(1), PartitionProtectionChannel.Isolation, 0m, 1m, 0);
            var lost = GetPartitionProtectionLine(protection, UpperWall(6), PartitionProtectionChannel.Isolation, 0m, 1m, 0);
            Assert.That(isolated.startColor, Is.Not.EqualTo(uncertain.startColor));
            Assert.That(lost.startColor, Is.Not.EqualTo(uncertain.startColor));
            Assert.That(lost.startColor, Is.Not.EqualTo(isolated.startColor));
            Assert.That(protection.TryGetSegmentRenderer(UpperWall(2), PartitionProtectionChannel.Isolation,
                0m, 1m, 0, out _), Is.False);

            var scale = Mathf.Min(layout.CellWidth, layout.DeckHeight);
            layout.GetBoundaryIntervalLocal(UpperWall(5), 0m, 1m, out var a, out var b);
            AssertExteriorPoint(reinforcement, 0, layout, a - Vector3.right * scale * 0.12f);
            AssertExteriorPoint(reinforcement, 1, layout, b - Vector3.right * scale * 0.12f);
            Assert.That(outline.TryGetSegmentRenderer(UpperWall(0),
                CompartmentDoorPresentationState.ApertureEnd, 1m, out var reference), Is.True);
            Assert.That(reference.widthMultiplier, Is.LessThan(intact.widthMultiplier));

            var door = before.Passages.First(item => item.Type == ModulePassageType.Door);
            // The populated prototype no longer installs standalone internal
            // hatches. Their protection remains covered by isolated fixtures.
            foreach (var opening in before.Passages.Where(item => item.HasConfiguredOpening))
            {
                Assert.That(protection.TryGetSegmentRenderer(opening.Boundary, PartitionProtectionChannel.BaseArmor,
                    0m, 1m, 0, out _), Is.False);
                Assert.That(protection.TryGetSegmentRenderer(opening.Boundary, PartitionProtectionChannel.BaseArmor,
                    opening.StartOffset.Value, opening.EndOffset.Value, 0, out _), Is.False);
                if (opening.StartOffset.Value > 0m)
                    GetPartitionProtectionLine(protection, opening.Boundary, PartitionProtectionChannel.BaseArmor,
                        0m, opening.StartOffset.Value, 0);
                if (opening.EndOffset.Value < 1m)
                    GetPartitionProtectionLine(protection, opening.Boundary, PartitionProtectionChannel.BaseArmor,
                        opening.EndOffset.Value, 1m, 0);
            }

            var openCover = GetPartitionProtectionLine(protection, door.Boundary, PartitionProtectionChannel.PassageCover,
                door.StartOffset.Value, door.EndOffset.Value, 0, door.PassageId);
            layout.GetBoundaryIntervalLocal(door.Boundary, door.StartOffset.Value, door.EndOffset.Value, out a, out b);
            AssertExteriorPoint(openCover, 0, layout, (a + b) * 0.5f + Vector3.right * scale * 0.12f);
            AssertExteriorPoint(openCover, 1, layout, (a + b) * 0.5f + Vector3.right * scale * 0.21f);
            var openColor = openCover.startColor;

            int count = protection.RenderedSegmentCount;
            var material = intact.sharedMaterial;
            presenter.RefreshPresentation();
            Assert.That(protection.RenderedSegmentCount, Is.EqualTo(count));
            Assert.That(GetPartitionProtectionLine(protection, UpperWall(0), PartitionProtectionChannel.BaseArmor,
                0m, 1m, 0), Is.SameAs(intact));
            Assert.That(intact.sharedMaterial, Is.SameAs(material));

            Assert.That(presenter.SourceBastion.TryGetPassage(door.PassageId, out var modelPassage), Is.True);
            modelPassage.SetState(ModulePassageState.Closed);
            Assert.That(presenter.SourceBastion.TryApplyPassageCoverDamage(door.PassageId, 20L, out _), Is.True);
            presenter.RefreshPresentation();
            var closedCover = GetPartitionProtectionLine(protection, door.Boundary, PartitionProtectionChannel.PassageCover,
                door.StartOffset.Value, door.EndOffset.Value, 0, door.PassageId);
            Assert.That(closedCover, Is.SameAs(openCover));
            Assert.That(closedCover.startColor, Is.Not.EqualTo(openColor));
            AssertExteriorPoint(closedCover, 0, layout, a + Vector3.right * scale * 0.12f);
            AssertExteriorPoint(closedCover, 1, layout, b + Vector3.right * scale * 0.12f);
            GetPartitionProtectionLine(protection, door.Boundary, PartitionProtectionChannel.PassageCover,
                door.StartOffset.Value, door.EndOffset.Value, 1, door.PassageId);

            Assert.That(presenter.SourceBastion.TryApplyPassageCoverDamage(door.PassageId, 80L, out _), Is.True);
            presenter.RefreshPresentation();
            GetPartitionProtectionLine(protection, door.Boundary, PartitionProtectionChannel.PassageCover,
                door.StartOffset.Value, door.EndOffset.Value, 1, door.PassageId);
            Assert.That(protection.TryGetSegmentRenderer(door.Boundary, PartitionProtectionChannel.Breach,
                door.EndOffset.Value, 1m, 0, out _), Is.False);
            Assert.That(door.Cover.IsIntact, Is.True);
            Assert.That(door.State, Is.EqualTo(ModulePassageState.Open));
            CollectionAssert.AreEqual(before.PartitionBoundaries, presenter.CurrentState.PartitionBoundaries);
            yield return null;
            Assert.That(protection.GetComponentsInChildren<LineRenderer>().Length, Is.EqualTo(protection.RenderedSegmentCount));
            view.Clear();
            Assert.That(protection.RenderedSegmentCount, Is.Zero);
            Assert.That(intact.enabled, Is.False);
            yield return null;
            Assert.That(protection.GetComponentsInChildren<LineRenderer>(), Is.Empty);
        }

        [UnityTest]
        public IEnumerator PartitionProtectionHandlesHiddenBoundariesFullHatchAndMissingProjection()
        {
            var root = new GameObject("PartitionProtectionFixture");
            try
            {
                root.transform.position = new Vector3(7f, -3f, 0f);
                root.transform.localScale = new Vector3(-1.25f, 1.5f, 1f);
                root.transform.rotation = Quaternion.Euler(0f, 0f, 17f);
                var layout = root.AddComponent<BastionGridLayout>();
                var overlay = new GameObject("OffsetPartitionProtection");
                overlay.transform.SetParent(root.transform, false);
                overlay.transform.localPosition = new Vector3(0.7f, -0.5f, 0f);
                var protection = overlay.AddComponent<BastionPartitionProtectionView>();
                var outline = root.AddComponent<BastionPartitionOutlineView>();

                var bastion = new Bastion("partition-protection", 2, 2);
                var firstCell = new GridPosition(0, 0);
                var secondCell = new GridPosition(0, 1);
                var floor = new GridBoundarySegment(firstCell, secondCell);
                var armor = new ArmorLayerDefinition("partition", 100L, 0L, 0L, 0);
                Assert.That(bastion.TryInstallPartitionReinforcement(floor, armor), Is.True);
                var captured = BastionPresentationStateFactory.Capture(bastion);
                protection.Render(captured, layout);
                outline.Render(captured, layout);
                Assert.That(protection.RenderedSegmentCount, Is.EqualTo(1));
                Assert.That(protection.TryGetSegmentRenderer(floor, PartitionProtectionChannel.BaseArmor, 0m, 1m, 0,
                    out _), Is.False);
                var reinforcement = GetPartitionProtectionLine(protection, floor, PartitionProtectionChannel.Reinforcement,
                    0m, 1m, 0);
                AssertExteriorPoint(reinforcement, 0, layout, new Vector3(0f, 1.76f, 0f));
                AssertExteriorPoint(reinforcement, 1, layout, new Vector3(3f, 1.76f, 0f));
                var material = reinforcement.sharedMaterial;
                Assert.That(bastion.TryConfigurePartitionArmor(armor), Is.True);
                var catalog = InitialModuleDefinitions.CreateCatalog();
                var large = bastion.TryInstallModule(catalog.GetRequired(ModuleDefinitionIds.LargeMachineRoom), firstCell);
                Assert.That(large.IsSuccess, Is.True);
                protection.Render(BastionPresentationStateFactory.Capture(bastion), layout);
                Assert.That(protection.RenderedSegmentCount, Is.Zero);
                Assert.That(reinforcement.enabled, Is.False);
                yield return null;
                Assert.That(reinforcement == null, Is.True);
                Assert.That(bastion.TryRemoveModule(large.Module.Id, out _), Is.True);

                var definition = catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
                var first = bastion.TryInstallModule(definition, firstCell).Module;
                var second = bastion.TryInstallModule(definition, secondCell).Module;
                var installed = bastion.TryInstallPassage(first.Id, second.Id, floor,
                    ModulePassageType.Hatch, ModulePassageTraversalMode.Bidirectional);
                Assert.That(installed.IsSuccess, Is.True);
                Assert.That(bastion.TryConfigurePassageProtection(installed.Passage.Id, 0m, 1m, armor), Is.True);
                installed.Passage.SetState(ModulePassageState.Closed);
                Assert.That(bastion.TryConfigurePartitionIsolation(floor, BattleInteriorIsolationState.Isolated), Is.True);
                var full = BastionPresentationStateFactory.Capture(bastion);
                protection.Render(full, layout);
                outline.Render(full, layout);
                Assert.That(protection.TryGetSegmentRenderer(floor, PartitionProtectionChannel.BaseArmor, 0m, 1m, 0,
                    out _), Is.False);
                Assert.That(protection.TryGetSegmentRenderer(floor, PartitionProtectionChannel.Reinforcement, 0m, 1m, 0,
                    out _), Is.False);
                Assert.That(outline.TryGetBoundaryRenderer(floor, out _), Is.False);
                var cover = GetPartitionProtectionLine(protection, floor, PartitionProtectionChannel.PassageCover,
                    0m, 1m, 0, installed.Passage.Id);
                AssertExteriorPoint(cover, 0, layout, new Vector3(0f, 2.24f, 0f));
                AssertExteriorPoint(cover, 1, layout, new Vector3(3f, 2.24f, 0f));
                Assert.That(cover.sharedMaterial, Is.SameAs(material));
                GetPartitionProtectionLine(protection, floor, PartitionProtectionChannel.Isolation, 0m, 1m, 0);

                // Missing protection data must clear the overlay, but not the
                // structural reference or the geometry of the known opening.
                var topologyOnly = new BastionPresentationState(full.BastionId, full.Name, full.Width, full.DeckCount,
                    full.Modules, full.Passages, full.Brigades, full.HullFaces, full.PartitionBoundaries);
                protection.Render(topologyOnly, layout);
                outline.Render(topologyOnly, layout);
                Assert.That(protection.RenderedSegmentCount, Is.Zero);
                Assert.That(cover.enabled, Is.False);
                Assert.That(outline.TryGetBoundaryRenderer(floor, out _), Is.False);
                var other = new GridBoundarySegment(firstCell, new GridPosition(1, 0));
                Assert.That(outline.TryGetBoundaryRenderer(other, out var plainReference), Is.True);
                Assert.That(plainReference.widthMultiplier, Is.EqualTo(0.075f));
                yield return null;
                Assert.That(protection.GetComponentsInChildren<LineRenderer>(), Is.Empty);
                protection.Render(full, layout);
                Assert.That(GetPartitionProtectionLine(protection, floor, PartitionProtectionChannel.PassageCover,
                    0m, 1m, 0, installed.Passage.Id).sharedMaterial, Is.SameAs(material));
                protection.Clear();
                Assert.That(protection.RenderedSegmentCount, Is.Zero);
                yield return null;
                Assert.That(protection.GetComponentsInChildren<LineRenderer>(), Is.Empty);
            }
            finally
            {
                Object.Destroy(root);
            }
        }

        private static LineRenderer GetPartitionProtectionLine(BastionPartitionProtectionView view,
            GridBoundarySegment boundary, PartitionProtectionChannel channel, decimal start, decimal end, int piece,
            Guid passageId = default)
        {
            Assert.That(view.TryGetSegmentRenderer(boundary, channel, start, end, piece, out var line, passageId), Is.True,
                $"Missing {channel} {boundary} [{start}, {end}] piece {piece}");
            return line;
        }

        [UnityTest]
        public IEnumerator PrototypeOnlyKeepsShaftHatchesAndRealStructuralCompartments()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var protection = Object.FindAnyObjectByType<BastionView>()
                .GetComponentInChildren<BastionHullProtectionView>();
            var state = presenter.CurrentState;
            var bastion = presenter.SourceBastion;
            Assert.That(state.HasCompartmentSnapshot, Is.True);
            Assert.That(state.CompartmentCount, Is.EqualTo(bastion.HullMask.CellCount));
            Assert.That(state.CompartmentCount, Is.EqualTo(state.Width * state.DeckCount));
            Assert.That(state.Compartments.Any(item => item.IsEmpty), Is.True);
            foreach (var compartment in state.Compartments.Where(item => item.IsEmpty))
            {
                Assert.That(state.TryGetCompartment(compartment.Cell, out var captured), Is.True);
                Assert.That(captured.IsEmpty, Is.True);
                Assert.That(bastion.TryGetModuleAt(compartment.Cell, out _), Is.False);
            }

            Assert.That(state.ExteriorOpeningCount, Is.EqualTo(2));
            var shaft = state.Modules.Single(item => item.Type == ModuleType.CargoShaft);
            foreach (var hatch in state.ExteriorOpenings)
            {
                Assert.That(hatch.Type, Is.EqualTo(BastionExteriorOpeningType.Hatch));
                Assert.That(hatch.ProtectionStatus, Is.EqualTo(BastionExteriorOpeningProtectionStatus.Closed));
                Assert.That(state.TryGetCompartment(hatch.Face.Cell, out var compartment), Is.True);
                Assert.That(compartment.ModuleId, Is.EqualTo(shaft.ModuleId));
            }
            CollectionAssert.AreEquivalent(new[] { GridDirection.Up, GridDirection.Down },
                state.ExteriorOpenings.Select(item => item.Face.Direction));
            foreach (var face in state.HullFaces.Where(face =>
                face.Direction == GridDirection.Left || face.Direction == GridDirection.Right))
            {
                Assert.That(bastion.GetExteriorOpenings(face), Is.Empty);
                GetProtectionLine(protection, face, ProtectionChannel.BaseArmor, 0m, 1m, 0);
            }
            yield return null;
        }

        [Test]
        public void CompartmentSnapshotIncludesVacantHullButNotMaskHolesAndStaysImmutable()
        {
            var cells = new[] { new GridPosition(0, 0), new GridPosition(2, 0) };
            var mask = new BastionHullMask(3, 1, cells);
            var bastion = new Bastion("snapshot compartments", 3, 1, mask);
            var first = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(first.HasCompartmentSnapshot, Is.True);
            Assert.That(first.CompartmentCount, Is.EqualTo(2));
            Assert.That(first.TryGetCompartment(cells[0], out var vacant), Is.True);
            Assert.That(vacant.IsEmpty, Is.True);
            Assert.That(first.TryGetCompartment(new GridPosition(1, 0), out _), Is.False);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var placement = bastion.TryInstallModule(definition, cells[0]);
            Assert.That(placement.IsSuccess, Is.True);
            var next = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(next.CompartmentCount, Is.EqualTo(2));
            Assert.That(next.TryGetCompartment(cells[0], out var occupied), Is.True);
            Assert.That(occupied.ModuleId, Is.EqualTo(placement.Module.Id));
            Assert.That(vacant.IsEmpty, Is.True);
            Assert.That(first.TryGetCompartment(cells[0], out var previous), Is.True);
            Assert.That(previous.IsEmpty, Is.True);
            Assert.Throws<ArgumentException>(() => new BastionPresentationState(
                next.BastionId, next.Name, next.Width, next.DeckCount, next.Modules, next.Passages,
                next.Brigades, compartments: first.Compartments));
            var topologyWithoutCells = new BastionPresentationState(first.BastionId, first.Name,
                first.Width, first.DeckCount, first.Modules);
            Assert.That(topologyWithoutCells.HasCompartmentSnapshot, Is.False);
            Assert.That(topologyWithoutCells.TryGetCompartment(cells[0], out _), Is.False);
        }

        // Deliberately artificial apertures for the protection renderer only.
        // Never install these into the playable prototype.
        private static Bastion CreateExteriorCoverFixture()
        {
            var bastion = PrototypeBastionFactory.Create();
            var cover = new ArmorLayerDefinition("test-exterior-cover", 60L, 0L, 0L, 0);
            for (int i = 0; i < 5; i++)
            {
                var face = i == 0
                    ? new BastionHullFace(new GridPosition(0, bastion.DeckCount - 1), GridDirection.Left)
                    : new BastionHullFace(new GridPosition(bastion.Width - 1,
                        Math.Min(i, bastion.DeckCount - 1)), GridDirection.Right);
                var type = i == 0 ? BastionExteriorOpeningType.GarageGate : BastionExteriorOpeningType.Hatch;
                decimal start = i == 0 ? 0m : i == 4 ? 0.55m : 0.15m;
                decimal end = i == 3 ? 0.45m : 0.85m;
                var opening = new BastionExteriorOpening(Guid.NewGuid(), face, type, start, end);
                Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);
                if (i == 4)
                    continue;
                Assert.That(bastion.TryConfigureExteriorOpeningProtection(opening.Id,
                    i == 2 ? null : cover, i == 1 || i == 2), Is.True);
                if (i == 0 || i == 3)
                    Assert.That(bastion.TryApplyExteriorOpeningCoverDamage(opening.Id,
                        i == 0 ? 20L : 60L, out _), Is.True);
            }
            return bastion;
        }

        [UnityTest]
        public IEnumerator PrototypeHullProtectionRendersIndependentLayersAndCoverStatesAcrossRefresh()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            presenter.Initialize(CreateExteriorCoverFixture());
            var view = Object.FindAnyObjectByType<BastionView>();
            var layout = view.GetComponent<BastionGridLayout>();
            var protection = view.GetComponentInChildren<BastionHullProtectionView>();
            var outline = view.GetComponentInChildren<BastionHullOutlineView>();
            Assert.That(protection, Is.Not.Null);
            Assert.That(protection.RenderedSegmentCount, Is.GreaterThan(0));
            Assert.That(protection.GetComponentsInChildren<Collider>(), Is.Empty);
            Assert.That(protection.GetComponentsInChildren<Collider2D>(), Is.Empty);

            var before = presenter.CurrentState;
            Assert.That(before.ExteriorOpeningCount, Is.EqualTo(7));
            BastionHullFace Roof(int x) =>
                new BastionHullFace(new GridPosition(x, before.DeckCount - 1), GridDirection.Up);
            var intact = GetProtectionLine(protection, Roof(0), ProtectionChannel.BaseArmor, 0m, 1m, 0);
            var damaged = GetProtectionLine(protection, Roof(1), ProtectionChannel.BaseArmor, 0m, 1m, 0);
            Assert.That(intact.startColor, Is.Not.EqualTo(damaged.startColor));
            GetProtectionLine(protection, Roof(1), ProtectionChannel.BaseArmor, 0m, 1m, 1);
            GetProtectionLine(protection, Roof(3), ProtectionChannel.BaseArmor, 0m, 1m, 1);
            var plate = GetProtectionLine(protection, Roof(3), ProtectionChannel.AdditionalArmor, 0m, 1m, 0);
            Assert.That(protection.TryGetSegmentRenderer(Roof(3), ProtectionChannel.Breach, 0m, 1m, 0, out _), Is.False);
            GetProtectionLine(protection, Roof(6), ProtectionChannel.Breach, 0m, 1m, 0);
            GetProtectionLine(protection, Roof(7), ProtectionChannel.Breach, 0m, 1m, 0);
            var seal = GetProtectionLine(protection, Roof(7), ProtectionChannel.EmergencySeal, 0m, 1m, 0);
            GetProtectionLine(protection, Roof(8), ProtectionChannel.Breach, 0m, 1m, 0);
            var failed = GetProtectionLine(protection, Roof(8), ProtectionChannel.EmergencySeal, 0m, 1m, 0);
            Assert.That(seal.startColor, Is.Not.EqualTo(failed.startColor));
            Assert.That(Vector3.Distance(seal.GetPosition(0), seal.GetPosition(1)),
                Is.GreaterThan(Vector3.Distance(failed.GetPosition(0), failed.GetPosition(1))));

            var scale = Mathf.Min(layout.CellWidth, layout.DeckHeight);
            layout.GetBoundarySegmentLocal(BastionLocalBoundarySegment.FromFace(Roof(3)), out var a, out var b);
            AssertExteriorPoint(plate, 0, layout, a + Vector3.up * scale * 0.22f);
            AssertExteriorPoint(plate, 1, layout, b + Vector3.up * scale * 0.22f);
            Assert.That(outline.RenderedFaceCount, Is.EqualTo(before.HullFaces.Count));
            Assert.That(outline.TryGetFaceRenderer(Roof(0), out var reference), Is.True);
            Assert.That(reference.widthMultiplier, Is.LessThan(intact.widthMultiplier));

            var gate = before.ExteriorOpenings.Single(item => item.Type == BastionExteriorOpeningType.GarageGate);
            Assert.That(gate.StartOffset, Is.Zero);
            Assert.That(gate.ProtectionStatus, Is.EqualTo(BastionExteriorOpeningProtectionStatus.Closed));
            Assert.That(protection.TryGetSegmentRenderer(gate.Face, ProtectionChannel.BaseArmor, 0m, 1m, 0, out _), Is.False);
            GetProtectionLine(protection, gate.Face, ProtectionChannel.BaseArmor, gate.EndOffset, 1m, 0);
            var closedBar = GetProtectionLine(protection, gate.Face, ProtectionChannel.OpeningCover,
                gate.StartOffset, gate.EndOffset, 2, gate.OpeningId);
            var coverDamageTick = GetProtectionLine(protection, gate.Face, ProtectionChannel.OpeningCover,
                gate.StartOffset, gate.EndOffset, 3, gate.OpeningId);
            layout.GetBoundarySegmentLocal(BastionLocalBoundarySegment.FromFace(gate.Face), out a, out b);
            AssertExteriorPoint(closedBar, 0, layout, a + Vector3.left * scale * 0.09f);
            AssertExteriorPoint(closedBar, 1, layout, Vector3.Lerp(a, b, (float)gate.EndOffset) + Vector3.left * scale * 0.09f);

            var open = before.ExteriorOpenings.Single(item => item.ProtectionStatus == BastionExteriorOpeningProtectionStatus.Open);
            var openTick = GetProtectionLine(protection, open.Face, ProtectionChannel.OpeningCover,
                open.StartOffset, open.EndOffset, 2, open.OpeningId);
            layout.GetBoundarySegmentLocal(BastionLocalBoundarySegment.FromFace(open.Face), out a, out b);
            AssertExteriorPoint(openTick, 0, layout, (a + b) * 0.5f + Vector3.right * scale * 0.17f);
            AssertExteriorPoint(openTick, 1, layout, (a + b) * 0.5f + Vector3.right * scale * 0.26f);
            var uncovered = before.ExteriorOpenings.Single(item => item.ProtectionStatus == BastionExteriorOpeningProtectionStatus.Uncovered);
            GetProtectionLine(protection, uncovered.Face, ProtectionChannel.OpeningCover,
                uncovered.StartOffset, uncovered.EndOffset, 0, uncovered.OpeningId);
            Assert.That(protection.TryGetSegmentRenderer(uncovered.Face, ProtectionChannel.OpeningCover,
                uncovered.StartOffset, uncovered.EndOffset, 2, out _, uncovered.OpeningId), Is.False);
            var destroyed = before.ExteriorOpenings.Single(item => item.ProtectionStatus == BastionExteriorOpeningProtectionStatus.Destroyed);
            GetProtectionLine(protection, destroyed.Face, ProtectionChannel.OpeningCover,
                destroyed.StartOffset, destroyed.EndOffset, 3, destroyed.OpeningId);
            var unresolved = before.ExteriorOpenings.Single(item => !item.IsProtectionConfigured);
            var unresolvedMark = GetProtectionLine(protection, unresolved.Face, ProtectionChannel.OpeningCover,
                unresolved.StartOffset, unresolved.EndOffset, 2, unresolved.OpeningId);
            Assert.That(unresolvedMark.startColor, Is.Not.EqualTo(openTick.startColor));

            int count = protection.RenderedSegmentCount;
            var material = intact.sharedMaterial;
            presenter.RefreshPresentation();
            Assert.That(protection.RenderedSegmentCount, Is.EqualTo(count));
            Assert.That(GetProtectionLine(protection, Roof(0), ProtectionChannel.BaseArmor, 0m, 1m, 0), Is.SameAs(intact));
            Assert.That(intact.sharedMaterial, Is.SameAs(material));

            Assert.That(presenter.SourceBastion.TryApplyBaseArmorDamage(Roof(1), 60L, out _), Is.True);
            Assert.That(presenter.SourceBastion.TrySetExteriorOpeningCoverOpen(gate.OpeningId, true), Is.True);
            presenter.RefreshPresentation();
            Assert.That(GetProtectionLine(protection, Roof(1), ProtectionChannel.BaseArmor, 0m, 1m, 0), Is.SameAs(damaged));
            GetProtectionLine(protection, Roof(1), ProtectionChannel.Breach, 0m, 1m, 0);
            Assert.That(GetProtectionLine(protection, gate.Face, ProtectionChannel.OpeningCover,
                gate.StartOffset, gate.EndOffset, 2, gate.OpeningId), Is.SameAs(closedBar));
            Assert.That(protection.TryGetSegmentRenderer(gate.Face, ProtectionChannel.OpeningCover,
                gate.StartOffset, gate.EndOffset, 3, out _, gate.OpeningId), Is.False);
            Assert.That(coverDamageTick.enabled, Is.False);
            Assert.That(closedBar.startColor, Is.EqualTo(openTick.startColor));
            Assert.That(gate.ProtectionStatus, Is.EqualTo(BastionExteriorOpeningProtectionStatus.Closed));
            Assert.That(before.TryGetHullFaceProtection(Roof(1), out var previous), Is.True);
            Assert.That(previous.IsBreached, Is.False);
            CollectionAssert.AreEqual(before.HullFaces, presenter.CurrentState.HullFaces);
            CollectionAssert.AreEqual(before.PartitionBoundaries, presenter.CurrentState.PartitionBoundaries);
            yield return null;
            Assert.That(coverDamageTick == null, Is.True);
            Assert.That(protection.GetComponentsInChildren<LineRenderer>().Length, Is.EqualTo(protection.RenderedSegmentCount));
        }

        [UnityTest]
        public IEnumerator HullProtectionSplitsIntervalsProjectsMirroredHullAndClearsUnknownData()
        {
            var root = new GameObject("HullProtectionFixture");
            try
            {
                root.transform.position = new Vector3(7f, -3f, 0f);
                root.transform.localScale = new Vector3(-1.25f, 1.5f, 1f);
                root.transform.rotation = Quaternion.Euler(0f, 0f, 17f);
                var layout = root.AddComponent<BastionGridLayout>();
                var overlay = new GameObject("OffsetProtection");
                overlay.transform.SetParent(root.transform, false);
                overlay.transform.localPosition = new Vector3(0.7f, -0.5f, 0f);
                var protection = overlay.AddComponent<BastionHullProtectionView>();

                var bastion = new Bastion("intervals", 1, 1);
                var cell = new GridPosition(0, 0);
                var roof = new BastionHullFace(cell, GridDirection.Up);
                var left = new BastionHullFace(cell, GridDirection.Left);
                var right = new BastionHullFace(cell, GridDirection.Right);
                var first = new BastionExteriorOpening(Guid.NewGuid(), roof, BastionExteriorOpeningType.Hatch, 0m, 0.3m);
                var second = new BastionExteriorOpening(Guid.NewGuid(), roof, BastionExteriorOpeningType.Hatch, 0.5m, 1m);
                var full = new BastionExteriorOpening(Guid.NewGuid(), left, BastionExteriorOpeningType.GarageGate, 0m, 1m);
                Assert.That(bastion.TryInstallExteriorOpening(second), Is.True);
                Assert.That(bastion.TryInstallExteriorOpening(first), Is.True);
                Assert.That(bastion.TryInstallExteriorOpening(full), Is.True);
                var armor = new ArmorLayerDefinition("base", 100L, 0L, 0L, 0);
                Assert.That(bastion.TryConfigureBaseArmor(armor), Is.True);
                var captured = BastionPresentationStateFactory.Capture(bastion);
                protection.Render(captured, layout);
                var segment = GetProtectionLine(protection, roof, ProtectionChannel.BaseArmor, 0.3m, 0.5m, 0);
                Assert.That(protection.TryGetSegmentRenderer(roof, ProtectionChannel.BaseArmor, 0m, 1m, 0, out _), Is.False);
                Assert.That(protection.TryGetSegmentRenderer(left, ProtectionChannel.BaseArmor, 0m, 1m, 0, out _), Is.False);
                GetProtectionLine(protection, left, ProtectionChannel.OpeningCover, 0m, 1m, 0, full.Id);
                AssertExteriorPoint(segment, 0, layout, new Vector3(0.9f, 2.18f, 0f));
                AssertExteriorPoint(segment, 1, layout, new Vector3(1.5f, 2.18f, 0f));
                var side = GetProtectionLine(protection, right, ProtectionChannel.BaseArmor, 0m, 1m, 0);
                AssertExteriorPoint(side, 0, layout, new Vector3(3.18f, 0f, 0f));
                AssertExteriorPoint(side, 1, layout, new Vector3(3.18f, 2f, 0f));
                var material = side.sharedMaterial;

                Assert.That(bastion.TryRemoveExteriorOpening(second.Id, out _), Is.True);
                protection.Render(BastionPresentationStateFactory.Capture(bastion), layout);
                Assert.That(segment.enabled, Is.False);
                var extended = GetProtectionLine(protection, roof, ProtectionChannel.BaseArmor, 0.3m, 1m, 0);
                AssertExteriorPoint(extended, 1, layout, new Vector3(3f, 2.18f, 0f));
                Assert.That(GetProtectionLine(protection, right, ProtectionChannel.BaseArmor, 0m, 1m, 0), Is.SameAs(side));
                yield return null;
                Assert.That(segment == null, Is.True);

                var missing = new Bastion("missing-base", 1, 1);
                Assert.That(missing.TryInstallAdditionalArmorPlate(right, armor), Is.True);
                protection.Render(BastionPresentationStateFactory.Capture(missing), layout);
                Assert.That(protection.TryGetSegmentRenderer(right, ProtectionChannel.BaseArmor, 0m, 1m, 0, out _), Is.False);
                Assert.That(protection.TryGetSegmentRenderer(right, ProtectionChannel.Breach, 0m, 1m, 0, out _), Is.False);
                var additional = GetProtectionLine(protection, right, ProtectionChannel.AdditionalArmor, 0m, 1m, 0);
                Assert.That(protection.RenderedSegmentCount, Is.EqualTo(1));
                Assert.That(additional.sharedMaterial, Is.SameAs(material));

                var topologyOnly = new BastionPresentationState(captured.BastionId, captured.Name, 1, 1,
                    captured.Modules, captured.Passages, captured.Brigades, captured.HullFaces, captured.PartitionBoundaries);
                protection.Render(topologyOnly, layout);
                Assert.That(protection.RenderedSegmentCount, Is.Zero);
                Assert.That(additional.enabled, Is.False);
                yield return null;
                Assert.That(protection.GetComponentsInChildren<LineRenderer>(), Is.Empty);
                protection.Render(captured, layout);
                Assert.That(GetProtectionLine(protection, roof, ProtectionChannel.BaseArmor, 0.3m, 0.5m, 0).sharedMaterial,
                    Is.SameAs(material));
                protection.Clear();
                Assert.That(protection.RenderedSegmentCount, Is.Zero);
                yield return null;
                Assert.That(protection.GetComponentsInChildren<LineRenderer>(), Is.Empty);
            }
            finally
            {
                Object.Destroy(root);
            }
        }

        private static LineRenderer GetProtectionLine(BastionHullProtectionView view, BastionHullFace face,
            ProtectionChannel channel, decimal start, decimal end, int piece, Guid openingId = default)
        {
            Assert.That(view.TryGetSegmentRenderer(face, channel, start, end, piece, out var line, openingId), Is.True,
                $"Missing {channel} {face.Cell} {face.Direction} [{start}, {end}] piece {piece}");
            return line;
        }

        [UnityTest]
        public IEnumerator PrototypeExteriorSocketMarkersUseFaceDirectionAndRefreshReservation()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var layout = view.GetComponent<BastionGridLayout>();
            var markers = view.GetComponentInChildren<BastionExteriorSocketMarkerView>();
            Assert.That(markers, Is.Not.Null);
            var state = presenter.CurrentState;
            Assert.That(state.ExteriorSocketCount, Is.EqualTo(5));
            Assert.That(markers.RenderedSocketCount, Is.EqualTo(5));
            Assert.That(markers.RenderedReservedSocketCount, Is.EqualTo(3));
            Assert.That(markers.GetComponentsInChildren<LineRenderer>().Length, Is.EqualTo(18));
            Assert.That(markers.GetComponentsInChildren<Collider>(), Is.Empty);
            Assert.That(markers.GetComponentsInChildren<Collider2D>(), Is.Empty);

            var mount = state.ExteriorSockets.Single(socket => socket.SocketKey == "prototype.mount");
            var port = state.ExteriorSockets.Single(socket => socket.SocketKey == "prototype.port");
            var hatch = state.ExteriorSockets.Single(socket => socket.SocketKey == "prototype.hatch");
            Assert.That(state.TryGetExteriorSocket(mount.ModuleId, "prototype.internal", out _), Is.False);
            Assert.That(mount.Face, Is.EqualTo(port.Face));
            Assert.That(mount.IsReserved, Is.True);
            Assert.That(port.IsReserved, Is.False);
            Assert.That(hatch.IsReserved, Is.False);
            Assert.That(markers.TryGetStemRenderer(mount.ModuleId, mount.SocketKey, mount.Face, out var stem), Is.True);
            Assert.That(markers.TryGetStemRenderer(port.ModuleId, port.SocketKey, port.Face, out var portStem), Is.True);
            Assert.That(markers.TryGetStemRenderer(hatch.ModuleId, hatch.SocketKey, hatch.Face, out var hatchStem), Is.True);
            layout.GetBoundarySegmentLocal(BastionLocalBoundarySegment.FromFace(mount.Face), out var a, out var b);
            var centerA = Vector3.Lerp(a, b, 1f / 3f);
            var centerB = Vector3.Lerp(a, b, 2f / 3f);
            var length = Mathf.Min(layout.CellWidth, layout.DeckHeight) * 0.26f;
            AssertExteriorPoint(stem, 0, layout, centerA);
            AssertExteriorPoint(stem, 1, layout, centerA + Vector3.left * length);
            AssertExteriorPoint(portStem, 0, layout, centerB);
            AssertExteriorPoint(portStem, 1, layout, centerB + Vector3.left * length);
            layout.GetBoundarySegmentLocal(BastionLocalBoundarySegment.FromFace(hatch.Face), out a, out b);
            AssertExteriorPoint(hatchStem, 0, layout, (a + b) * 0.5f);
            AssertExteriorPoint(hatchStem, 1, layout, (a + b) * 0.5f + Vector3.left * length);
            Assert.That(markers.TryGetReservationRenderer(mount.ModuleId, mount.SocketKey, mount.Face, out var bar), Is.True);
            Assert.That(markers.TryGetReservationRenderer(port.ModuleId, port.SocketKey, port.Face, out _), Is.False);
            var material = stem.sharedMaterial;

            presenter.RefreshPresentation();
            Assert.That(markers.TryGetStemRenderer(mount.ModuleId, mount.SocketKey, mount.Face, out var same), Is.True);
            Assert.That(same, Is.SameAs(stem));
            Assert.That(same.sharedMaterial, Is.SameAs(material));

            var bound = state.ExteriorAttachments.Single(item => item.SocketKey == "prototype.mount");
            Assert.That(presenter.SourceBastion.TryRemoveExteriorAttachment(bound.AttachmentId, out _), Is.True);
            presenter.RefreshPresentation();
            Assert.That(markers.RenderedSocketCount, Is.EqualTo(5));
            Assert.That(markers.RenderedReservedSocketCount, Is.EqualTo(2));
            Assert.That(markers.TryGetReservationRenderer(mount.ModuleId, mount.SocketKey, mount.Face, out _), Is.False);
            Assert.That(bar.enabled, Is.False);
            Assert.That(markers.TryGetStemRenderer(mount.ModuleId, mount.SocketKey, mount.Face, out same), Is.True);
            Assert.That(same, Is.SameAs(stem));
            Assert.That(mount.IsReserved, Is.True);
            Assert.That(presenter.CurrentState.TryGetExteriorSocket(mount.ModuleId, mount.SocketKey, out var released), Is.True);
            Assert.That(released.IsReserved, Is.False);
            yield return null;
            Assert.That(bar == null, Is.True);
            Assert.That(markers.GetComponentsInChildren<LineRenderer>().Length, Is.EqualTo(17));

            view.Clear();
            Assert.That(markers.RenderedSocketCount, Is.Zero);
            Assert.That(stem.enabled, Is.False);
            yield return null;
            Assert.That(markers.GetComponentsInChildren<LineRenderer>(), Is.Empty);
            presenter.RefreshPresentation();
            Assert.That(markers.RenderedSocketCount, Is.EqualTo(5));
            Assert.That(markers.RenderedReservedSocketCount, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator PrototypeExteriorOutlineRendersIndependentGeometryAndRetiresRemovedAttachment()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var layout = view.GetComponent<BastionGridLayout>();
            var outline = view.GetComponentInChildren<BastionExteriorAttachmentOutlineView>();
            Assert.That(outline, Is.Not.Null);
            var before = presenter.CurrentState;
            Assert.That(before.ExteriorAttachmentCount, Is.EqualTo(6));
            Assert.That(outline.RenderedMountingFaceCount, Is.EqualTo(12));
            Assert.That(outline.RenderedContactRegionCount, Is.EqualTo(5));
            Assert.That(outline.RenderedObstructionRegionCount, Is.EqualTo(1));
            Assert.That(outline.RenderedMountingZoneCount, Is.EqualTo(4));
            Assert.That(outline.GetComponentsInChildren<LineRenderer>().Length, Is.EqualTo(40));
            Assert.That(outline.GetComponentsInChildren<Collider2D>(), Is.Empty);
            Assert.That(outline.GetComponentsInChildren<Collider>(), Is.Empty);

            foreach (var attachment in before.ExteriorAttachments)
            {
                foreach (var face in attachment.MountingFaces)
                {
                    Assert.That(outline.TryGetMountingFaceRenderer(attachment.AttachmentId, face, out var line), Is.True);
                    layout.GetBoundarySegmentLocal(BastionLocalBoundarySegment.FromFace(face), out var start, out var end);
                    Assert.That(line.positionCount, Is.EqualTo(2));
                    Assert.That(line.loop, Is.False);
                    AssertExteriorPoint(line, 0, layout, start);
                    AssertExteriorPoint(line, 1, layout, end);
                }

                AssertExteriorRegions(outline, layout, attachment, BastionExteriorAttachmentOutlineView.RegionKind.Contact,
                    attachment.ContactBounds);
                AssertExteriorRegions(outline, layout, attachment, BastionExteriorAttachmentOutlineView.RegionKind.FireObstruction,
                    attachment.FireObstructionBounds);
                AssertExteriorRegions(outline, layout, attachment, BastionExteriorAttachmentOutlineView.RegionKind.MountingZone,
                    attachment.MountingZones);
            }

            var mountOnly = before.ExteriorAttachments.Single(a => a.ContactBounds.Count == 0 && !a.HasSocketBinding);
            Assert.That(mountOnly.FireObstructionBounds, Is.Empty);
            Assert.That(mountOnly.MountingZones, Is.Empty);
            var antenna = before.ExteriorAttachments.Single(a => a.Kind == BastionExteriorAttachmentKind.General && a.ContactBounds.Count == 1);
            Assert.That(antenna.FireObstructionBounds, Is.Empty);
            var turret = before.ExteriorAttachments.Single(a => a.ContactBounds.Count == 2);
            var contactKind = BastionExteriorAttachmentOutlineView.RegionKind.Contact;
            var obstructionKind = BastionExteriorAttachmentOutlineView.RegionKind.FireObstruction;
            Assert.That(outline.TryGetRegionRenderer(antenna.AttachmentId, contactKind, 0,
                antenna.ContactBounds[0], out var retained), Is.True);
            Assert.That(outline.TryGetRegionRenderer(turret.AttachmentId, contactKind, 0,
                turret.ContactBounds[0], out var removed), Is.True);
            Assert.That(outline.TryGetRegionRenderer(turret.AttachmentId, obstructionKind, 0,
                turret.FireObstructionBounds[0], out var obstruction), Is.True);
            Assert.That(obstruction, Is.Not.SameAs(removed));
            Assert.That(obstruction.sortingOrder, Is.GreaterThan(removed.sortingOrder));
            Assert.That(obstruction.startColor, Is.Not.EqualTo(removed.startColor));
            var material = retained.sharedMaterial;

            presenter.RefreshPresentation();
            Assert.That(outline.TryGetRegionRenderer(antenna.AttachmentId, contactKind, 0,
                antenna.ContactBounds[0], out var same), Is.True);
            Assert.That(same, Is.SameAs(retained));
            Assert.That(same.sharedMaterial, Is.SameAs(material));

            Assert.That(presenter.SourceBastion.TryRemoveExteriorAttachment(turret.AttachmentId, out _), Is.True);
            presenter.RefreshPresentation();
            Assert.That(outline.RenderedMountingFaceCount, Is.EqualTo(11));
            Assert.That(outline.RenderedContactRegionCount, Is.EqualTo(3));
            Assert.That(outline.RenderedObstructionRegionCount, Is.Zero);
            Assert.That(outline.RenderedMountingZoneCount, Is.EqualTo(3));
            Assert.That(outline.TryGetRegionRenderer(turret.AttachmentId, contactKind, 0,
                turret.ContactBounds[0], out _), Is.False);
            Assert.That(removed.enabled, Is.False);
            Assert.That(obstruction.enabled, Is.False);
            Assert.That(retained.enabled, Is.True);
            var after = presenter.CurrentState;
            CollectionAssert.AreEqual(before.HullFaces, after.HullFaces);
            CollectionAssert.AreEqual(before.PartitionBoundaries, after.PartitionBoundaries);
            Assert.That(view.ModuleViews.Count, Is.EqualTo(before.Modules.Count));
            Assert.That(view.PassageViews.Count, Is.EqualTo(before.Passages.Count));
            Assert.That(before.ExteriorAttachmentCount, Is.EqualTo(6));
            yield return null;
            Assert.That(removed == null, Is.True);
            Assert.That(obstruction == null, Is.True);
            Assert.That(outline.GetComponentsInChildren<LineRenderer>().Length, Is.EqualTo(35));
        }

        [UnityTest]
        public IEnumerator ExteriorOutlineProjectsOutsideGridAndClearsWithoutChangingSnapshot()
        {
            var root = new GameObject("ExteriorOutlineFixture");
            try
            {
                root.transform.position = new Vector3(7f, -3f, 0f);
                root.transform.localScale = new Vector3(-1.25f, 1.5f, 1f);
                root.transform.rotation = Quaternion.Euler(0f, 0f, 17f);
                var layout = root.AddComponent<BastionGridLayout>();
                var overlay = new GameObject("OffsetOutline");
                overlay.transform.SetParent(root.transform, false);
                overlay.transform.localPosition = new Vector3(0.7f, -0.5f, 0f);
                var outline = overlay.AddComponent<BastionExteriorAttachmentOutlineView>();
                var bastion = new Bastion("exterior-outline", 1, 1);
                var face = new BastionHullFace(new GridPosition(0, 0), GridDirection.Left);
                var bounds = new BastionAttachmentLocalBounds(-0.5m, 0.2m, 0m, 0.8m);
                var attachment = new BastionExteriorAttachment(Guid.NewGuid(), new[] { face }, new[] { bounds },
                    Array.Empty<BastionAttachmentLocalBounds>(), Array.Empty<BastionAttachmentLocalBounds>());
                Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);

                var state = BastionPresentationStateFactory.Capture(bastion);
                outline.Render(state, layout);
                var kind = BastionExteriorAttachmentOutlineView.RegionKind.Contact;
                Assert.That(outline.TryGetRegionRenderer(attachment.Id, kind, 0, bounds, out var line), Is.True);
                AssertExteriorRectangle(line, layout, new Vector3(-1.5f, 0.4f, 0f), new Vector3(0f, 1.6f, 0f));
                Assert.That(outline.TryGetMountingFaceRenderer(attachment.Id, face, out var mount), Is.True);
                layout.GetBoundarySegmentLocal(BastionLocalBoundarySegment.FromFace(face), out var start, out var end);
                AssertExteriorPoint(mount, 0, layout, start);
                AssertExteriorPoint(mount, 1, layout, end);
                Assert.Throws<ArgumentException>(() => layout.GetAttachmentBoundsLocal(default, out _, out _));
                var material = line.sharedMaterial;

                // Change relative transforms; retained geometry must reproject.
                overlay.transform.localPosition += Vector3.right;
                outline.Render(state, layout);
                Assert.That(outline.TryGetRegionRenderer(attachment.Id, kind, 0, bounds, out var same), Is.True);
                Assert.That(same, Is.SameAs(line));
                AssertExteriorRectangle(same, layout, new Vector3(-1.5f, 0.4f, 0f), new Vector3(0f, 1.6f, 0f));

                outline.Clear();
                Assert.That(outline.RenderedMountingFaceCount, Is.Zero);
                Assert.That(outline.RenderedContactRegionCount, Is.Zero);
                Assert.That(line.enabled, Is.False);
                Assert.That(mount.enabled, Is.False);
                yield return null;
                Assert.That(outline.GetComponentsInChildren<LineRenderer>(), Is.Empty);
                Assert.That(state.ExteriorAttachmentCount, Is.EqualTo(1));

                outline.Render(state, layout);
                Assert.That(outline.TryGetRegionRenderer(attachment.Id, kind, 0, bounds, out var restored), Is.True);
                Assert.That(restored.sharedMaterial, Is.SameAs(material));
                Assert.That(restored.enabled, Is.True);

                Assert.That(bastion.TryRemoveExteriorAttachment(attachment.Id, out _), Is.True);
                outline.Render(BastionPresentationStateFactory.Capture(bastion), layout);
                Assert.That(outline.RenderedMountingFaceCount, Is.Zero);
                Assert.That(outline.RenderedContactRegionCount, Is.Zero);
                Assert.That(restored.enabled, Is.False);
                yield return null;
                Assert.That(outline.GetComponentsInChildren<LineRenderer>(), Is.Empty);
            }
            finally
            {
                Object.Destroy(root);
            }
        }

        private static void AssertExteriorRegions(BastionExteriorAttachmentOutlineView outline, BastionGridLayout layout,
            ExteriorAttachmentPresentationState attachment, BastionExteriorAttachmentOutlineView.RegionKind kind,
            System.Collections.Generic.IReadOnlyList<BastionAttachmentLocalBounds> bounds)
        {
            for (int i = 0; i < bounds.Count; i++)
            {
                Assert.That(outline.TryGetRegionRenderer(attachment.AttachmentId, kind, i, bounds[i], out var line), Is.True);
                layout.GetAttachmentBoundsLocal(bounds[i], out var min, out var max);
                AssertExteriorRectangle(line, layout, min, max);
            }
        }

        private static void AssertExteriorRectangle(LineRenderer line, BastionGridLayout layout, Vector3 min, Vector3 max)
        {
            Assert.That(line.positionCount, Is.EqualTo(4));
            Assert.That(line.loop, Is.True);
            AssertExteriorPoint(line, 0, layout, min);
            AssertExteriorPoint(line, 1, layout, new Vector3(max.x, min.y, min.z));
            AssertExteriorPoint(line, 2, layout, max);
            AssertExteriorPoint(line, 3, layout, new Vector3(min.x, max.y, max.z));
        }

        private static void AssertExteriorPoint(LineRenderer line, int index, BastionGridLayout layout, Vector3 expectedLocal)
        {
            Assert.That(line.useWorldSpace, Is.False);
            Assert.That(Vector3.Distance(line.transform.TransformPoint(line.GetPosition(index)),
                layout.transform.TransformPoint(expectedLocal)), Is.LessThan(0.001f));
        }

        [UnityTest]
        public IEnumerator PrototypeHasTwoExteriorTracksAndFourActualInteriorDecks()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var layout = view.GetComponent<BastionGridLayout>();
            var outline = view.GetComponentInChildren<BastionExteriorAttachmentOutlineView>();
            var state = presenter.CurrentState;
            var bastion = presenter.SourceBastion;
            Assert.That(state.DeckCount, Is.EqualTo(4));
            var shaft = state.Modules.Single(item => item.Type == ModuleType.CargoShaft);
            var tracks = state.ExteriorAttachments.Where(item => item.Kind == BastionExteriorAttachmentKind.TrackedRunningGear)
                .OrderBy(item => item.ContactBounds[0].MinX).ToArray();
            Assert.That(tracks, Has.Length.EqualTo(2));
            var drives = tracks.Select(track => state.Modules.Single(item => item.ModuleId == track.SocketModuleId.Value)).ToArray();
            Assert.That(drives[0].Position, Is.EqualTo(new GridPosition(shaft.Position.X - 1, 0)));
            Assert.That(drives[1].Position, Is.EqualTo(new GridPosition(shaft.Position.X + 1, 0)));
            Assert.That(drives.All(item => item.Type == ModuleType.MachineRoom &&
                item.Size.Width == 1 && item.Size.Height == 1), Is.True);

            // There are only the two actual drive rooms and the central shaft
            // on deck zero. All six remaining interior cells are available.
            for (int x = 0; x < state.Width; x++)
            {
                var cell = new GridPosition(x, 0);
                Assert.That(bastion.IsHullCell(cell), Is.True);
                bool occupied = bastion.TryGetModuleAt(cell, out var module);
                Assert.That(occupied, Is.EqualTo(x == shaft.Position.X ||
                    x == drives[0].Position.X || x == drives[1].Position.X));
                if (occupied)
                    Assert.That(module.Id, Is.EqualTo(x == shaft.Position.X ? shaft.ModuleId :
                        drives[x < shaft.Position.X ? 0 : 1].ModuleId));
                Assert.That(bastion.IsHullCell(new GridPosition(x, -1)), Is.False);
            }

            var underside = state.ExteriorOpenings.Where(item => item.Face.Direction == GridDirection.Down).ToArray();
            Assert.That(underside, Has.Length.EqualTo(1));
            Assert.That(underside[0].Face.Cell, Is.EqualTo(shaft.Position));
            Assert.That(outline.RenderedRunningGearLineCount, Is.EqualTo(18));
            var belts = new List<LineRenderer>();
            foreach (var track in tracks)
            {
                Assert.That(track.MountingFaces, Has.Count.EqualTo(4));
                Assert.That(track.MountingFaces.All(face => face.Direction == GridDirection.Down &&
                    face.Cell.Deck == 0 && face.Cell.X != shaft.Position.X), Is.True);
                var bounds = track.ContactBounds.Single();
                Assert.That(bounds.MaxDeck, Is.EqualTo(0m));
                Assert.That(bounds.MinDeck, Is.LessThan(0m));
                Assert.That(state.TryGetExteriorSocket(track.SocketModuleId.Value, track.SocketKey, out var socket), Is.True);
                Assert.That(socket.Function, Is.EqualTo(ExteriorSocketFunction.RunningGearMount));
                Assert.That(socket.IsReserved, Is.True);
                Assert.That(bastion.TryGetModule(track.SocketModuleId.Value, out var motor), Is.True);
                Assert.That(motor.Definition.GetFeatures<PropulsionFeatureDefinition>().Any(), Is.True);
                var ladder = state.Passages.Single(passage => passage.ConnectsModule(track.SocketModuleId.Value));
                Assert.That(ladder.Type, Is.EqualTo(ModulePassageType.Ladder));
                var otherModule = ladder.SourceModuleId == motor.Id ? ladder.TargetModuleId : ladder.SourceModuleId;
                Assert.That(bastion.FindModuleRoute(motor.Id, otherModule).IsSuccess, Is.True);

                for (int part = 0; part <= 8; part++)
                {
                    Assert.That(outline.TryGetRunningGearRenderer(track.AttachmentId, part, bounds, out var line), Is.True);
                    Assert.That(line.loop, Is.True);
                    var path = ShieldPath(line, layout);
                    Assert.That(path.All(point => point.y < layout.LocalOrigin.y), Is.True);
                    Assert.That(path.All(point => point.x >= layout.GetBoundaryPointLocal(bounds.MinX, 0m).x - 0.001f &&
                        point.x <= layout.GetBoundaryPointLocal(bounds.MaxX, 0m).x + 0.001f), Is.True);
                    if (part == 0)
                        belts.Add(line);
                }
            }

            var route = bastion.FindModuleRoute(drives[0].ModuleId, drives[1].ModuleId);
            Assert.That(route.IsSuccess, Is.True);
            Assert.That(route.Route.Steps.Single().PassageType, Is.EqualTo(ModulePassageType.CargoShaftCorridor));

            // Independently damage one motor; its exterior gear keeps its
            // identity and geometry and receives only the diagnostic tint.
            Color beforeColor = belts[0].startColor;
            Color otherColor = belts[1].startColor;
            Assert.That(bastion.TryGetModule(drives[0].ModuleId, out var damaged), Is.True);
            damaged.ApplyDamage(damaged.Definition.MaxDurability);
            presenter.RefreshPresentation();
            Assert.That(outline.TryGetRunningGearRenderer(tracks[0].AttachmentId, 0, tracks[0].ContactBounds[0], out var same), Is.True);
            Assert.That(same, Is.SameAs(belts[0]));
            Assert.That(same.startColor, Is.Not.EqualTo(beforeColor));
            Assert.That(belts[1].startColor, Is.EqualTo(otherColor));
            Assert.That(outline.RenderedRunningGearLineCount, Is.EqualTo(18));
            Assert.That(presenter.CurrentState.ExteriorAttachments.Count(item =>
                item.Kind == BastionExteriorAttachmentKind.TrackedRunningGear), Is.EqualTo(2));
            // Removing one physical attachment removes only its gear lines.
            Assert.That(bastion.TryRemoveExteriorAttachment(tracks[0].AttachmentId, out _), Is.True);
            presenter.RefreshPresentation();
            Assert.That(same.enabled, Is.False);
            Assert.That(outline.RenderedRunningGearLineCount, Is.EqualTo(9));
            Assert.That(belts[1].enabled, Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PrototypeCargoShaftIsOneContinuousModuleWithTwoRecessesAndOpaqueCabin()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var state = presenter.CurrentState;
            var shaft = state.Modules.Single(item => item.Type == ModuleType.CargoShaft);
            Assert.That(shaft.Position, Is.EqualTo(new GridPosition(state.Width / 2, 0)));
            Assert.That(state.Modules.Any(item => item.Position.X < shaft.Position.X), Is.True);
            Assert.That(state.Modules.Any(item => item.Position.X > shaft.Position.X), Is.True);
            Assert.That(shaft.Size.Width, Is.EqualTo(1));
            Assert.That(shaft.Size.Height, Is.EqualTo(state.DeckCount));
            Assert.That(shaft.OccupyingBrigadeCount, Is.Zero);
            Assert.That(state.Passages.Any(item => item.Type == ModulePassageType.Elevator ||
                item.SourceModuleId == shaft.ModuleId || item.TargetModuleId == shaft.ModuleId), Is.False);
            var rear = state.Modules.Single(item => item.DefinitionId == ModuleDefinitionIds.LargeMachineRoom);
            var forward = state.Modules.Single(item => item.DefinitionId == ModuleDefinitionIds.StandardRepairBay);
            var route = presenter.SourceBastion.FindModuleRoute(rear.ModuleId, forward.ModuleId);
            Assert.That(route.IsSuccess, Is.True);
            Assert.That(route.Route.Steps.Any(step => step.PassageType == ModulePassageType.CargoShaftCorridor), Is.True);
            Assert.That(state.CargoShaftCorridors.Count, Is.EqualTo(3));

            var outline = view.GetComponentInChildren<BastionPartitionOutlineView>();
            var protection = view.GetComponentInChildren<BastionPartitionProtectionView>();
            for (int deck = 0; deck < state.DeckCount - 1; deck++)
            {
                var boundary = new GridBoundarySegment(new GridPosition(shaft.Position.X, deck),
                    new GridPosition(shaft.Position.X, deck + 1));
                Assert.That(state.PartitionBoundaries.Contains(boundary), Is.False);
                Assert.That(state.PartitionProtection.Any(item => item.Boundary == boundary), Is.False);
                Assert.That(outline.TryGetBoundaryRenderer(boundary, out _), Is.False);
                Assert.That(protection.TryGetSegmentRenderer(boundary, PartitionProtectionChannel.BaseArmor,
                    0m, 1m, 0, out _), Is.False);
            }

            var bottom = new BastionHullFace(shaft.Position, GridDirection.Down);
            var roof = new BastionHullFace(new GridPosition(shaft.Position.X, state.DeckCount - 1), GridDirection.Up);
            Assert.That(state.ExteriorAttachments.Any(item => item.MountingFaces.Contains(roof)), Is.False);
            var turret = state.ExteriorAttachments.Single(item => item.ContactBounds.Count == 2);
            Assert.That(turret.MountingFaces.Contains(new BastionHullFace(
                new GridPosition(shaft.Position.X + 1, state.DeckCount - 1), GridDirection.Up)), Is.True);
            foreach (var face in new[] { bottom, roof })
            {
                var hatch = state.ExteriorOpenings.Single(item => item.Face.Equals(face));
                Assert.That(hatch.Type, Is.EqualTo(BastionExteriorOpeningType.Hatch));
                Assert.That(hatch.ProtectionStatus, Is.EqualTo(BastionExteriorOpeningProtectionStatus.Closed));
            }

            var module = view.ModuleViews.Single(item => item.ModuleId == shaft.ModuleId);
            var body = module.GetComponent<SpriteRenderer>();
            var parts = module.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(item => item != body).ToArray();
            Assert.That(module.GetComponentsInChildren<Collider2D>(true), Has.Length.EqualTo(1));
            Assert.That(parts.All(item => item.enabled), Is.True);
            var cabin = parts.Single(item => item.name == "CargoShaft_Cabin");
            Assert.That(cabin.color.a, Is.EqualTo(1f));
            Assert.That(cabin.bounds.size.y, Is.LessThan(body.bounds.size.y / shaft.Size.Height));
            Assert.That(cabin.bounds.min.y, Is.GreaterThanOrEqualTo(body.bounds.min.y - 0.001f));
            Assert.That(cabin.bounds.center.y, Is.LessThan(body.bounds.center.y));
            for (int side = 0; side < 2; side++)
            {
                string prefix = $"CargoShaft_Ladder{side}_";
                var background = parts.Where(item => item.name.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
                Assert.That(background, Has.Length.EqualTo(3 + 6 * shaft.Size.Height));
                var recess = background.Single(item => item.name == prefix + "Recess");
                Assert.That(recess.bounds.size.y, Is.EqualTo(body.bounds.size.y).Within(0.001f));
                Assert.That(recess.bounds.center.y, Is.EqualTo(body.bounds.center.y).Within(0.001f));
                foreach (var rail in background.Where(item => item.name.EndsWith("Rail", StringComparison.Ordinal)))
                    Assert.That(rail.bounds.size.y, Is.EqualTo(body.bounds.size.y).Within(0.001f));
                Assert.That(background.All(item => item.sortingLayerID == cabin.sortingLayerID &&
                    item.sortingOrder < cabin.sortingOrder), Is.True);
                Assert.That(recess.bounds.min.x, Is.GreaterThan(cabin.bounds.min.x));
                Assert.That(recess.bounds.max.x, Is.LessThan(cabin.bounds.max.x));
                Assert.That(recess.bounds.Intersects(cabin.bounds), Is.True);
            }

            // Refresh does not duplicate the cabin or erase covered rungs.
            presenter.RefreshPresentation();
            CollectionAssert.AreEquivalent(parts, module.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(item => item != body).ToArray());
            Assert.That(parts.All(item => item.enabled), Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CargoShaftCorridorFacadeTogglesWithoutChangingModuleOrWorld()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var snapshot = presenter.CurrentState;
            var shaft = snapshot.Modules.Single(item => item.Type == ModuleType.CargoShaft);
            var module = view.ModuleViews.Single(item => item.ModuleId == shaft.ModuleId);
            var layout = view.GetComponent<BastionGridLayout>();
            var body = module.GetComponent<SpriteRenderer>();
            var collider = module.GetComponent<BoxCollider2D>();
            var cutaway = module.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(item => item != body).ToArray();

            Assert.That(view.ShowCargoShaftCutaway, Is.True);
            Assert.That(cutaway.All(item => item.enabled), Is.True);
            var sections = CargoShaftDeckTopology.Capture(presenter.SourceBastion);
            Assert.That(sections.Count, Is.EqualTo(shaft.Size.Height));
            Assert.That(sections.Count(item => item.HasOrdinaryModuleEndpoints), Is.EqualTo(3));
            foreach (var section in sections.Where(item => item.HasOrdinaryModuleEndpoints))
                Assert.That(section.TryGetHorizontalBypass(section.LeftCell, section.RightCell, out _), Is.True);

            // The four-deck prototype has eight addressed stops and six
            // structural one-deck ladder sections, independent of the cabin.
            var ladders = CargoShaftDeckTopology.CaptureLadders(presenter.SourceBastion);
            Assert.That(ladders.Count, Is.EqualTo(2 * (shaft.Size.Height - 1)));
            Assert.That(sections.SelectMany(section => new[] { section.LeftLanding.Address,
                section.RightLanding.Address }).Distinct().Count(), Is.EqualTo(2 * shaft.Size.Height));
            foreach (var side in new[] { CargoShaftSide.Left, CargoShaftSide.Right })
            {
                var bottom = new CargoShaftLandingAddress(shaft.ModuleId, shaft.Position.Deck, side);
                var top = new CargoShaftLandingAddress(shaft.ModuleId,
                    shaft.Position.Deck + shaft.Size.Height - 1, side);
                Assert.That(CargoShaftDeckTopology.TryGetLadderPath(presenter.SourceBastion, bottom, top,
                    out var stops), Is.True);
                Assert.That(stops.Count, Is.EqualTo(shaft.Size.Height));
            }

            view.SetCargoShaftCutaway(false);
            Assert.That(view.ShowCargoShaftCutaway, Is.False);
            Assert.That(presenter.CurrentState, Is.SameAs(snapshot));
            Assert.That(module.State, Is.SameAs(shaft));
            Assert.That(cutaway.All(item => !item.enabled), Is.True);
            Assert.That(body.enabled, Is.True);
            Assert.That(module.GetComponentsInChildren<Collider2D>(true), Has.Length.EqualTo(1));
            Assert.That(collider.enabled, Is.True);

            var facade = module.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(item => item.name.StartsWith("CargoShaft_Facade_", StringComparison.Ordinal)).ToArray();
            Assert.That(facade, Is.Not.Empty);
            Assert.That(facade.All(item => item.enabled), Is.True);
            for (int i = 0; i < shaft.Size.Height; i++)
            {
                string prefix = $"CargoShaft_Facade_Deck{i}_";
                var floor = layout.GetCellBottomLeftLocal(new GridPosition(shaft.Position.X, shaft.Position.Deck + i)).y;
                foreach (string doorName in new[] { "LeftFireDoor", "LiftDoor", "RightFireDoor" })
                {
                    var door = facade.Single(item => item.name == prefix + doorName);
                    float y = layout.transform.InverseTransformPoint(door.bounds.center).y;
                    Assert.That(y, Is.GreaterThan(floor));
                    Assert.That(y, Is.LessThan(floor + layout.DeckHeight));
                }
            }

            // Mode and pooled renderers survive a fresh snapshot; topology,
            // crew locations, selection identity and exterior hatches are unchanged.
            presenter.RefreshPresentation();
            Assert.That(view.ShowCargoShaftCutaway, Is.False);
            Assert.That(view.ModuleViews.Single(item => item.ModuleId == shaft.ModuleId), Is.SameAs(module));
            Assert.That(facade.All(item => item.enabled), Is.True);
            CollectionAssert.AreEquivalent(snapshot.PartitionBoundaries, presenter.CurrentState.PartitionBoundaries);
            Assert.That(presenter.CurrentState.PassageCount, Is.EqualTo(snapshot.PassageCount));
            Assert.That(presenter.CurrentState.ExteriorOpeningCount, Is.EqualTo(snapshot.ExteriorOpeningCount));
            CollectionAssert.AreEqual(ladders.Select(segment => (segment.Lower.Address, segment.Upper.Address)),
                CargoShaftDeckTopology.CaptureLadders(presenter.SourceBastion)
                    .Select(segment => (segment.Lower.Address, segment.Upper.Address)));

            view.SetCargoShaftCutaway(true);
            Assert.That(cutaway.All(item => item.enabled), Is.True);
            Assert.That(facade.All(item => !item.enabled), Is.True);
            view.SetCargoShaftCutaway(false);
            CollectionAssert.AreEquivalent(facade, module.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(item => item.name.StartsWith("CargoShaft_Facade_", StringComparison.Ordinal)).ToArray());
            view.SetCargoShaftCutaway(true);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CargoShaftCorridorExecutesThroughPlanningAndWalksAcrossOneDeck()
        {
            var bootstrap = Object.FindAnyObjectByType<BastionPrototypeBootstrap>();
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var planning = Object.FindAnyObjectByType<PrototypeMovePlanningController>();
            var selection = Object.FindAnyObjectByType<ModuleSelectionController>();
            var routes = Object.FindAnyObjectByType<PrototypeRouteController>();
            var layout = view.GetComponent<BastionGridLayout>();
            var snapshot = presenter.CurrentState;
            var corridor = snapshot.CargoShaftCorridors.Single(item => item.CorridorSection.Deck == 1);
            var brigade = snapshot.Brigades.First(item =>
                item.CurrentModuleId == corridor.TargetModuleId && !item.IsWorking);
            Assert.That(view.TryGetBrigadeView(brigade.BrigadeId, out var mover), Is.True);
            Assert.That(view.TryGetModuleView(corridor.SourceModuleId, out var target), Is.True);
            Assert.That(view.TryGetPassageView(corridor.PassageId, out _), Is.False);

            Vector3 from = mover.FloorSlotLocal;
            Assert.That(planning.SelectBrigade(brigade.BrigadeId), Is.True);
            Assert.That(planning.SelectActionPhase(1), Is.True);
            selection.Select(target);
            Assert.That(routes.CurrentRoute.IsSuccess, Is.True);
            Assert.That(routes.CurrentRoute.StepCount, Is.EqualTo(1));
            Assert.That(routes.CurrentRoute.Steps.Single().PassageId, Is.EqualTo(corridor.PassageId));
            Assert.That(planning.TryPlanSelectedMove().IsSuccess, Is.True);
            Assert.That(planning.ConfirmCurrentPlan().IsSuccess, Is.True);
            Assert.That(planning.ResolveActivePhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(bootstrap.Bastion.TryGetBrigadeLocation(brigade.BrigadeId, out var location), Is.True);
            Assert.That(location.Id, Is.EqualTo(target.ModuleId));
            Assert.That(mover.IsAnimatingMovement, Is.True);
            Assert.That(mover.CurrentFeetLocal, Is.EqualTo(from));
            Assert.That(mover.MovementFootPath.Count, Is.GreaterThanOrEqualTo(4));
            foreach (var point in mover.MovementFootPath)
                Assert.That(point.y, Is.EqualTo(from.y).Within(0.001f));

            var shaft = corridor.CorridorSection;
            float middleX = layout.GetCellCenterLocal(shaft.ShaftCell).x;
            float fraction = Mathf.Abs(middleX - from.x) / Mathf.Abs(mover.FloorSlotLocal.x - from.x);
            mover.AdvanceVisualMovement(mover.MovementAnimationDuration * fraction);
            Assert.That(mover.CurrentFeetLocal.x, Is.EqualTo(middleX).Within(0.001f));
            var sprite = mover.GetComponent<SpriteRenderer>();
            Assert.That(sprite.color.a, Is.EqualTo(0.4f).Within(0.001f));
            view.SetCargoShaftCutaway(false);
            Assert.That(sprite.color.a, Is.EqualTo(1f).Within(0.001f));
            view.SetCargoShaftCutaway(true);
            Assert.That(sprite.color.a, Is.EqualTo(0.4f).Within(0.001f));
            mover.AdvanceVisualMovement(mover.MovementAnimationDuration);
            Assert.That(mover.IsAnimatingMovement, Is.False);
            Assert.That(mover.CurrentFeetLocal, Is.EqualTo(mover.FloorSlotLocal));
            Assert.That(sprite.color.a, Is.EqualTo(1f).Within(0.001f));
            Assert.That(presenter.CurrentState.Modules.Single(item =>
                item.ModuleId == shaft.ShaftModuleId).OccupyingBrigadeCount, Is.Zero);
            Assert.That(presenter.CurrentState.PassageCount, Is.EqualTo(snapshot.PassageCount));
            yield return null;
        }

        [UnityTest]
        public IEnumerator CargoShaftLadderExecutesOneAdjacentDeckPerPhaseWithoutCabin()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var layout = view.GetComponent<BastionGridLayout>();
            var bastion = new Bastion("ladder playback", 3, 3);
            var shaftDefinition = new ModuleDefinition("test.ladder-shaft", "test.ladder-shaft.name",
                ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(1, 3),
                1, 1, 100, 60, 25, 0, 0, 0, new CrewRequirement(0, 0, 0), null);
            var room = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var shaft = bastion.TryInstallModule(shaftDefinition, new GridPosition(1, 0)).Module;
            var lower = bastion.TryInstallModule(room, new GridPosition(0, 0)).Module;
            var middle = bastion.TryInstallModule(room, new GridPosition(0, 1)).Module;
            var upper = bastion.TryInstallModule(room, new GridPosition(0, 2)).Module;
            var brigade = new Brigade(number: 1, type: BrigadeType.Recruit,
                currentPersonnel: 3, maximumPersonnel: 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, lower.Id).IsSuccess, Is.True);
            shaft.SetPowerMode(ModulePowerMode.Offline);
            shaft.ApplyDamage(shaft.Definition.MaxDurability);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog());
            presenter.Initialize(bastion);
            Assert.That(view.TryGetBrigadeView(brigade.Id, out var mover), Is.True);
            var snapshot = presenter.CurrentState;
            Assert.That(snapshot.PassageCount, Is.Zero);
            Assert.That(snapshot.CargoShaftLadders.Count, Is.EqualTo(2));
            Assert.That(view.PassageViews, Is.Empty);
            var route = bastion.FindModuleRoute(lower.Id, upper.Id);
            Assert.That(route.IsSuccess, Is.True);
            Assert.That(route.Route.StepCount, Is.EqualTo(2));
            var preview = RoutePresentationStateFactory.CaptureSearchResult(lower.Id, upper.Id, route);
            Assert.That(preview.Steps.All(step => step.LadderSection.Side == CargoShaftSide.Left), Is.True);

            Assert.That(session.TryPlanRoute(brigade.Id, upper.Id, 1).IsSuccess, Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            foreach (var destination in new[] { middle, upper })
            {
                Vector3 start = mover.FloorSlotLocal;
                var phase = session.ResolveCurrentPhase();
                Assert.That(phase.CommittedOrderCount, Is.EqualTo(1));
                presenter.PresentResolvedPhase(phase, session.ConfirmedPlan);
                Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var location), Is.True);
                Assert.That(location.Id, Is.EqualTo(destination.Id));
                Assert.That(mover.IsAnimatingMovement, Is.True);
                Assert.That(mover.CurrentFeetLocal, Is.EqualTo(start));
                var path = mover.MovementFootPath;
                float ladderX = layout.GetCellCenterLocal(new GridPosition(1, 0)).x - layout.CellWidth * 0.32f;
                Assert.That(path.Count(point => Mathf.Abs(point.x - ladderX) < 0.001f), Is.EqualTo(2));
                int climbs = 0;
                for (int i = 1; i < path.Count; i++)
                {
                    if (Mathf.Abs(path[i].y - path[i - 1].y) <= 0.001f)
                        continue;
                    climbs++;
                    Assert.That(path[i].x, Is.EqualTo(ladderX).Within(0.001f));
                    Assert.That(path[i - 1].x, Is.EqualTo(ladderX).Within(0.001f));
                    Assert.That(path[i].y - path[i - 1].y, Is.EqualTo(layout.DeckHeight).Within(0.001f));
                }
                Assert.That(climbs, Is.EqualTo(1));
                mover.AdvanceVisualMovement(mover.MovementAnimationDuration);
                Assert.That(mover.IsAnimatingMovement, Is.False);
                Assert.That(mover.VisualDeck, Is.EqualTo(destination.Position.Deck));
                Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);
            }
            Assert.That(view.PassageViews, Is.Empty);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AddressedLadderPlaybackUsesBothRailsAndOneDeckPerCommittedStep()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var layout = view.GetComponent<BastionGridLayout>();
            view.SetCargoShaftCutaway(true);

            foreach (var side in new[] { CargoShaftSide.Left, CargoShaftSide.Right })
            {
                bool ascending = side == CargoShaftSide.Left;
                int startDeck = ascending ? 0 : 3;
                int targetDeck = ascending ? 3 : 0;
                int deckStep = ascending ? 1 : -1;
                int roomX = ascending ? 0 : 2;
                var bastion = new Bastion("addressed ladder playback", 3, 4);
                var shaftDefinition = new ModuleDefinition("test.addressed-ladder-playback", "module.cargo_shaft.name",
                    ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(1, 4),
                    1, 1, 100, 60, 25, 0, 0, 0, new CrewRequirement(0, 0, 0), null);
                var room = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
                var shaft = bastion.TryInstallModule(shaftDefinition, new GridPosition(1, 0)).Module;
                var source = bastion.TryInstallModule(room, new GridPosition(roomX, startDeck)).Module;
                var target = bastion.TryInstallModule(room, new GridPosition(roomX, targetDeck)).Module;
                var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
                Assert.That(bastion.TryAddBrigade(brigade), Is.True);
                Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, source.Id).IsSuccess, Is.True);
                var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);

                shaft.SetPowerMode(ModulePowerMode.Offline);
                shaft.ApplyDamage(shaft.Definition.MaxDurability);
                presenter.Initialize(bastion);
                Assert.That(view.TryGetBrigadeView(brigade.Id, out var mover), Is.True);
                Assert.That(view.TryGetModuleView(shaft.Id, out var shaftView), Is.True);
                var cabin = shaftView.GetComponentsInChildren<SpriteRenderer>(true)
                    .Single(item => item.name == "CargoShaft_Cabin");
                Vector3 cabinPosition = cabin.transform.localPosition;
                Vector3 scale = mover.transform.localScale;
                var renderer = mover.GetComponent<SpriteRenderer>();
                float railX = layout.GetCellCenterLocal(new GridPosition(1, 0)).x +
                    (ascending ? -1f : 1f) * 0.32f * layout.CellWidth;

                var planned = session.TryPlanMovementRoute(brigade.Id, target.Id, 1);
                Assert.That(planned.IsSuccess, Is.True);
                Assert.That(planned.LadderRoutePlan.TotalStepCount, Is.EqualTo(3));
                Assert.That(mover.IsAnimatingMovement, Is.False);
                Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

                for (int i = 0; i < 3; i++)
                {
                    if (i == 2)
                    {
                        Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
                        Assert.That(session.Draft.OrderCount, Is.EqualTo(1));
                        Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
                    }

                    // A previous animation may still be playing; the next
                    // phase starts from its committed slot, never a stale path.
                    Vector3 start = mover.FloorSlotLocal;
                    var phase = session.ResolveCurrentPhase();
                    Assert.That(phase.CommittedOrderCount, Is.EqualTo(1));
                    presenter.PresentResolvedPhase(phase, session.ConfirmedPlan);
                    Assert.That(mover.IsAnimatingMovement, Is.True);
                    Assert.That(Vector3.Distance(mover.CurrentFeetLocal, start), Is.LessThan(0.001f));
                    Assert.That(mover.transform.localScale, Is.EqualTo(scale));

                    int deck = startDeck + (i + 1) * deckStep;
                    Assert.That(mover.VisualDeck, Is.EqualTo(deck));
                    Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var actual), Is.True);
                    if (i < 2)
                    {
                        var landing = new CargoShaftLandingAddress(shaft.Id, deck, side);
                        Assert.That(actual.LadderLanding.Value, Is.EqualTo(landing));
                        Assert.That(mover.State.LadderLanding.Value, Is.EqualTo(landing));
                        Assert.That(mover.State.CurrentModuleId, Is.Null);
                    }
                    else
                    {
                        Assert.That(actual.ModuleId, Is.EqualTo(target.Id));
                        Assert.That(mover.State.CurrentModuleId, Is.EqualTo(target.Id));
                    }

                    var path = mover.MovementFootPath.ToArray();
                    Assert.That(Vector3.Distance(path[0], start), Is.LessThan(0.001f));
                    Assert.That(Vector3.Distance(path.Last(), mover.FloorSlotLocal), Is.LessThan(0.001f));
                    float total = 0f;
                    float midpointDistance = 0f;
                    int climbs = 0;
                    for (int j = 1; j < path.Length; j++)
                    {
                        float length = Vector3.Distance(path[j - 1], path[j]);
                        float dy = path[j].y - path[j - 1].y;
                        if (Mathf.Abs(dy) > 0.001f)
                        {
                            climbs++;
                            Assert.That(path[j].x, Is.EqualTo(railX).Within(0.001f));
                            Assert.That(path[j - 1].x, Is.EqualTo(railX).Within(0.001f));
                            Assert.That(dy, Is.EqualTo(deckStep * layout.DeckHeight).Within(0.001f));
                            midpointDistance = total + length * 0.5f;
                        }
                        total += length;
                    }
                    Assert.That(climbs, Is.EqualTo(1));

                    if (i == 0)
                        Assert.That(renderer.color.a, Is.EqualTo(1f).Within(0.001f),
                            "A brigade still in the departure room must not fade early.");
                    mover.AdvanceVisualMovement(mover.MovementAnimationDuration * midpointDistance / total);
                    Assert.That(mover.CurrentFeetLocal.x, Is.EqualTo(railX).Within(0.001f));
                    Assert.That(mover.CurrentFeetLocal.y,
                        Is.EqualTo(start.y + deckStep * layout.DeckHeight * 0.5f).Within(0.001f));
                    Assert.That(renderer.color.a, Is.EqualTo(0.4f).Within(0.001f));
                    Assert.That(cabin.transform.localPosition, Is.EqualTo(cabinPosition));

                    view.SetCargoShaftCutaway(false);
                    Assert.That(renderer.color.a, Is.EqualTo(1f).Within(0.001f));
                    view.SetCargoShaftCutaway(true);
                    Assert.That(renderer.color.a, Is.EqualTo(0.4f).Within(0.001f));

                    Vector3 midway = mover.CurrentFeetLocal;
                    presenter.RefreshPresentation();
                    Assert.That(mover.IsAnimatingMovement, Is.True);
                    Assert.That(Vector3.Distance(mover.CurrentFeetLocal, midway), Is.LessThan(0.001f));
                    CollectionAssert.AreEqual(path, mover.MovementFootPath);
                    // Re-presenting a completed phase with identical before/after
                    // addresses must not restart the playback.
                    presenter.PresentResolvedPhase(phase, session.ConfirmedPlan);
                    Assert.That(Vector3.Distance(mover.CurrentFeetLocal, midway), Is.LessThan(0.001f));

                    if (i > 0)
                    {
                        mover.AdvanceVisualMovement(mover.MovementAnimationDuration);
                        Assert.That(mover.IsAnimatingMovement, Is.False);
                        Assert.That(mover.transform.localPosition, Is.EqualTo(mover.SlotCenterLocal));
                        Assert.That(renderer.color.a, Is.EqualTo(i == 2 ? 1f : 0.4f).Within(0.001f));
                        presenter.PresentResolvedPhase(phase, session.ConfirmedPlan);
                        Assert.That(mover.IsAnimatingMovement, Is.False);
                    }
                }

                Assert.That(planned.LadderRoutePlan.IsCompleted, Is.True);
                Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);
                Assert.That(view.PassageViews, Is.Empty);
                Assert.That(cabin.transform.localPosition, Is.EqualTo(cabinPosition));
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator AddressedLadderSameDeckAccessAnimatesWithoutClimbing()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var bastion = new Bastion("same deck ladder access", 3, 2);
            var shaftDefinition = new ModuleDefinition("test.ladder-access", "module.cargo_shaft.name",
                ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(1, 2),
                1, 1, 100, 60, 25, 0, 0, 0, new CrewRequirement(0, 0, 0), null);
            var shaft = bastion.TryInstallModule(shaftDefinition, new GridPosition(1, 0)).Module;
            var room = bastion.TryInstallModule(InitialModuleDefinitions.CreateCatalog()
                .GetRequired(ModuleDefinitionIds.SmallMachineRoom), new GridPosition(2, 0)).Module;
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, room.Id).IsSuccess, Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            presenter.Initialize(bastion);
            Assert.That(view.TryGetBrigadeView(brigade.Id, out var mover), Is.True);

            var landing = BrigadeTraversalPosition.OnLadder(new CargoShaftLandingAddress(shaft.Id, 0, CargoShaftSide.Right));
            foreach (var destination in new[] { landing, BrigadeTraversalPosition.InModule(room.Id) })
            {
                Assert.That(session.TryPlanCargoShaftLadderRoute(brigade.Id, shaft.Id, CargoShaftSide.Right,
                    destination, 1, out var route, out _), Is.True);
                Assert.That(route.PhaseCount, Is.EqualTo(1));
                Assert.That(route.Steps[0].IsClimb, Is.False);
                Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
                Vector3 from = mover.FloorSlotLocal;
                var phase = session.ResolveCurrentPhase();
                Assert.That(phase.CommittedOrderCount, Is.EqualTo(1));
                presenter.PresentResolvedPhase(phase, session.ConfirmedPlan);
                Assert.That(mover.IsAnimatingMovement, Is.True);
                Assert.That(mover.MovementFootPath.All(point => Mathf.Abs(point.y - from.y) < 0.001f), Is.True);
                mover.AdvanceVisualMovement(mover.MovementAnimationDuration * 0.5f);
                Assert.That(mover.CurrentFeetLocal.y, Is.EqualTo(from.y).Within(0.001f));
                Assert.That(Mathf.Abs(mover.CurrentFeetLocal.x - from.x), Is.GreaterThan(0.001f));
                Assert.That(Mathf.Abs(mover.CurrentFeetLocal.x - mover.FloorSlotLocal.x), Is.GreaterThan(0.001f));
                mover.AdvanceVisualMovement(mover.MovementAnimationDuration);
                Assert.That(mover.IsAnimatingMovement, Is.False);
                Assert.That(mover.VisualDeck, Is.Zero);
                Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var actual), Is.True);
                Assert.That(actual, Is.EqualTo(destination));
                presenter.PresentResolvedPhase(session.ResolveCurrentPhase(), session.ConfirmedPlan);
                Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator RejectedAddressedLadderExitKeepsLastLandingWithoutNewAnimation()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var bastion = new Bastion("rejected ladder playback", 3, 3);
            var shaftDefinition = new ModuleDefinition("test.ladder-rejection", "module.cargo_shaft.name",
                ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(1, 3),
                1, 1, 100, 60, 25, 0, 0, 0, new CrewRequirement(0, 0, 0), null);
            var room = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var shaft = bastion.TryInstallModule(shaftDefinition, new GridPosition(1, 0)).Module;
            var lower = bastion.TryInstallModule(room, new GridPosition(0, 0)).Module;
            var upper = bastion.TryInstallModule(room, new GridPosition(0, 2)).Module;
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, lower.Id).IsSuccess, Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            presenter.Initialize(bastion);
            Assert.That(view.TryGetBrigadeView(brigade.Id, out var mover), Is.True);
            Assert.That(session.TryPlanCargoShaftLadderRoute(brigade.Id, shaft.Id, CargoShaftSide.Left,
                BrigadeTraversalPosition.InModule(upper.Id), 1, out _, out _), Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            var first = session.ResolveCurrentPhase();
            Assert.That(first.CommittedOrderCount, Is.EqualTo(1));
            presenter.PresentResolvedPhase(first, session.ConfirmedPlan);
            Assert.That(mover.IsAnimatingMovement, Is.True);
            mover.AdvanceVisualMovement(mover.MovementAnimationDuration);
            Vector3 landingFeet = mover.FloorSlotLocal;
            var landing = mover.State.LadderLanding;

            Assert.That(bastion.TryRemoveModule(upper.Id, out _), Is.True);
            var rejected = session.ResolveCurrentPhase();
            Assert.That(rejected.CommittedOrderCount, Is.Zero);
            Assert.That(rejected.RejectedOrderCount, Is.EqualTo(1));
            presenter.PresentResolvedPhase(rejected, session.ConfirmedPlan);
            Assert.That(mover.State.LadderLanding, Is.EqualTo(landing));
            Assert.That(mover.VisualDeck, Is.EqualTo(1));
            Assert.That(Vector3.Distance(mover.CurrentFeetLocal, landingFeet), Is.LessThan(0.001f));
            Assert.That(mover.IsAnimatingMovement, Is.False);
            Assert.That(mover.MovementFootPath, Is.Empty);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RightClickPlansAddressedLadderAcrossEmptyDeckAndCanReturnFromLanding()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var layout = view.GetComponent<BastionGridLayout>();
            var planning = Object.FindAnyObjectByType<PrototypeMovePlanningController>();
            var input = Object.FindAnyObjectByType<PrototypeBrigadeSelectionInput>();
            var selection = Object.FindAnyObjectByType<ModuleSelectionController>();
            var timeline = Object.FindAnyObjectByType<TurnPlanView>();
            var routes = Object.FindAnyObjectByType<PrototypeRouteController>();
            var camera = UnityEngine.Camera.main;

            var bastion = new Bastion("addressed ladder command", 3, 4);
            var shaftDefinition = new ModuleDefinition("test.ladder-command", "module.cargo_shaft.name",
                ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(1, 4),
                1, 1, 100, 60, 25, 0, 0, 0, new CrewRequirement(0, 0, 0), null);
            var room = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var shaft = bastion.TryInstallModule(shaftDefinition, new GridPosition(1, 0)).Module;
            var lower = bastion.TryInstallModule(room, new GridPosition(0, 0)).Module;
            var upper = bastion.TryInstallModule(room, new GridPosition(0, 3)).Module;
            var brigade = new Brigade(number: 1, type: BrigadeType.Recruit,
                currentPersonnel: 3, maximumPersonnel: 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, lower.Id).IsSuccess, Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);

            selection.ClearSelection();
            presenter.Initialize(bastion);
            planning.Initialize(session, selection, timeline, presenter);
            Object.FindAnyObjectByType<PrototypeCameraController>().FitBastionToScreen();
            Assert.That(view.TryGetBrigadeView(brigade.Id, out var mover), Is.True);
            Assert.That(view.TryGetModuleView(upper.Id, out var upperView), Is.True);
            Assert.That(view.TryGetModuleView(lower.Id, out var lowerView), Is.True);
            Vector2 Point(ModuleView module) => camera.WorldToScreenPoint(
                layout.GetModuleCenterWorld(module.State.Position, module.State.Size));

            Assert.That(input.TrySelectAtScreenPoint(camera,
                PrototypeBrigadeSelectionInput.GetScreenRect(camera, mover).Value.center), Is.True);
            Assert.That(planning.SelectActionPhase(2), Is.True);
            Assert.That(input.TryHandleRightClick(camera, Point(upperView), 1f), Is.True);
            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(planning.LadderRoutePreview.PhaseCount, Is.EqualTo(3));
            Assert.That(routes.CurrentRoute, Is.Null);
            Assert.That(input.TryHandleRightClick(camera, Point(upperView), 1.1f), Is.True);
            var plan = planning.GroupMoveResults.Single().Result.LadderRoutePlan;
            Assert.That(plan, Is.Not.Null);
            Assert.That(session.Draft.OrderCount, Is.EqualTo(1));
            var entry = timeline.State.Phases[1].Entries.Single();
            Assert.That(entry.Kind, Is.EqualTo(TurnPlanEntryKind.Move));
            Assert.That(entry.TargetDeck, Is.EqualTo(1));
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var stillLower), Is.True);
            Assert.That(stillLower.Id, Is.EqualTo(lower.Id));

            Assert.That(planning.ConfirmCurrentPlan().IsSuccess, Is.True);
            Assert.That(planning.ResolveActivePhase().CommittedOrderCount, Is.Zero);
            Assert.That(planning.ResolveActivePhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mover.State.LadderLanding.Value, Is.EqualTo(
                new CargoShaftLandingAddress(shaft.Id, 1, CargoShaftSide.Left)));
            Assert.That(mover.VisualDeck, Is.EqualTo(1));
            Assert.That(mover.IsAnimatingMovement, Is.True);
            mover.AdvanceVisualMovement(mover.MovementAnimationDuration);
            yield return PresentationTestWait.Localization();
            string landingLocation = BastionTexts.Ui(UiTextKeys.JournalLocation,
                BastionTexts.ModuleName("module.cargo_shaft.name"), 1, 1);
            string landingMove = BastionTexts.Ui(UiTextKeys.JournalMove, brigade.Number, landingLocation);
            Assert.That(timeline.Journal.Last().GetLocalizedEntries(),
                Does.Contain(BastionTexts.Ui(UiTextKeys.JournalCompleted, landingMove)));
            Assert.That(planning.StartNextTurn().IsSuccess, Is.True);
            Assert.That(session.Draft.OrderCount, Is.EqualTo(2));
            Assert.That(timeline.State.Phases[0].Entries.Single().TargetDeck, Is.EqualTo(2));
            Assert.That(timeline.State.Phases[1].Entries.Single().TargetDeck, Is.EqualTo(3));

            // Actual screen-space picking must still select a brigade outside
            // the room graph. Cancel and issue a new destination from that stop.
            Assert.That(input.TrySelectAtScreenPoint(camera,
                PrototypeBrigadeSelectionInput.GetScreenRect(camera, mover).Value.center), Is.True);
            Assert.That(planning.CancelSelectedLadderRoutes(), Is.EqualTo(1));
            Assert.That(plan.IsCancelled, Is.True);
            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(input.TryHandleRightClick(camera, Point(lowerView), 10f), Is.True);
            Assert.That(planning.LadderRoutePreview.PhaseCount, Is.EqualTo(1));
            Assert.That(input.TryHandleRightClick(camera, Point(lowerView), 10.1f), Is.True);
            var returnPlan = planning.GroupMoveResults.Single().Result.LadderRoutePlan;
            Assert.That(returnPlan, Is.Not.Null);
            Assert.That(returnPlan.CurrentPosition, Is.EqualTo(plan.CurrentPosition));
            Assert.That(planning.ConfirmCurrentPlan().IsSuccess, Is.True);
            Assert.That(planning.ResolveActivePhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mover.State.CurrentModuleId, Is.EqualTo(lower.Id));
            Assert.That(mover.State.LadderLanding, Is.Null);
            Assert.That(mover.IsAnimatingMovement, Is.True);
            mover.AdvanceVisualMovement(mover.MovementAnimationDuration);
            Assert.That(mover.transform.localPosition, Is.EqualTo(mover.SlotCenterLocal));
            Assert.That(returnPlan.IsCompleted, Is.True);
            Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RightClickPlansMixedDoorLadderAndCorridorAcrossTurns()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var layout = view.GetComponent<BastionGridLayout>();
            var planning = Object.FindAnyObjectByType<PrototypeMovePlanningController>();
            var input = Object.FindAnyObjectByType<PrototypeBrigadeSelectionInput>();
            var selection = Object.FindAnyObjectByType<ModuleSelectionController>();
            var timeline = Object.FindAnyObjectByType<TurnPlanView>();
            var routes = Object.FindAnyObjectByType<PrototypeRouteController>();
            var camera = UnityEngine.Camera.main;

            var bastion = new Bastion("mixed traversal command", 4, 3);
            var shaftDefinition = new ModuleDefinition("test.mixed-command", "module.cargo_shaft.name",
                ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(1, 3),
                1, 1, 100, 60, 25, 0, 0, 0, new CrewRequirement(0, 0, 0), null);
            var room = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var shaft = bastion.TryInstallModule(shaftDefinition, new GridPosition(2, 0)).Module;
            var source = bastion.TryInstallModule(room, new GridPosition(0, 0)).Module;
            var lower = bastion.TryInstallModule(room, new GridPosition(1, 0)).Module;
            var upper = bastion.TryInstallModule(room, new GridPosition(1, 2)).Module;
            var target = bastion.TryInstallModule(room, new GridPosition(3, 2)).Module;
            Assert.That(bastion.TryInstallPassage(source.Id, lower.Id,
                new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0)),
                ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional).IsSuccess, Is.True);
            var brigade = new Brigade(number: 1, type: BrigadeType.Recruit,
                currentPersonnel: 3, maximumPersonnel: 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, source.Id).IsSuccess, Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);

            selection.ClearSelection();
            presenter.Initialize(bastion);
            planning.Initialize(session, selection, timeline, presenter);
            Object.FindAnyObjectByType<PrototypeCameraController>().FitBastionToScreen();
            Assert.That(view.TryGetBrigadeView(brigade.Id, out var mover), Is.True);
            Assert.That(view.TryGetModuleView(target.Id, out var targetView), Is.True);
            Vector2 point = camera.WorldToScreenPoint(
                layout.GetModuleCenterWorld(targetView.State.Position, targetView.State.Size));
            Assert.That(input.TrySelectAtScreenPoint(camera,
                PrototypeBrigadeSelectionInput.GetScreenRect(camera, mover).Value.center), Is.True);
            Assert.That(input.TryHandleRightClick(camera, point, 1f), Is.True);
            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(planning.LadderRoutePreview, Is.Null);
            Assert.That(planning.TraversalRoutePreview, Is.Not.Null);
            Assert.That(planning.TraversalRoutePreview.PhaseCount, Is.EqualTo(4));
            Assert.That(routes.CurrentRoute, Is.Null);
            Assert.That(input.TryHandleRightClick(camera, point, 1.1f), Is.True);
            var plan = planning.GroupMoveResults.Single().Result.TraversalRoutePlan;
            Assert.That(plan, Is.Not.Null);
            Assert.That(session.Draft.OrderCount, Is.EqualTo(2));
            Assert.That(timeline.State.Phases[0].Entries.Single().Kind, Is.EqualTo(TurnPlanEntryKind.Move));
            Assert.That(timeline.State.Phases[1].Entries.Single().TargetDeck, Is.EqualTo(1));
            Assert.That(mover.State.CurrentModuleId, Is.EqualTo(source.Id));

            Assert.That(planning.ConfirmCurrentPlan().IsSuccess, Is.True);
            Assert.That(planning.ResolveActivePhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mover.State.CurrentModuleId, Is.EqualTo(lower.Id));
            Assert.That(planning.ResolveActivePhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mover.State.LadderLanding.Value, Is.EqualTo(
                new CargoShaftLandingAddress(shaft.Id, 1, CargoShaftSide.Left)));

            Assert.That(planning.StartNextTurn().IsSuccess, Is.True);
            Assert.That(session.Draft.OrderCount, Is.EqualTo(2));
            Assert.That(planning.ConfirmCurrentPlan().IsSuccess, Is.True);
            Assert.That(planning.ResolveActivePhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mover.State.CurrentModuleId, Is.EqualTo(upper.Id));
            Assert.That(planning.ResolveActivePhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mover.State.CurrentModuleId, Is.EqualTo(target.Id));
            Assert.That(plan.IsCompleted, Is.True);
            Assert.That(mover.State.LadderLanding, Is.Null);
            Assert.That(shaft.OccupyingBrigadeIds, Is.Empty);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PrototypePartitionOutlineRendersSnapshotWithoutInterferingWithHullOrPassages()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var outline = view.GetComponentInChildren<BastionPartitionOutlineView>();
            var hull = view.GetComponentInChildren<BastionHullOutlineView>();
            Assert.That(outline, Is.Not.Null);
            Assert.That(hull, Is.Not.Null);
            var boundaries = presenter.CurrentState.PartitionBoundaries;
            Assert.That(boundaries, Is.Not.Empty);
            CollectionAssert.AreEqual(BastionPartitionTopology.Capture(presenter.SourceBastion), boundaries);
            Assert.That(outline.RenderedBoundaryCount, Is.EqualTo(boundaries.Count));
            var configured = presenter.CurrentState.Passages.Where(p => p.HasConfiguredOpening).ToArray();
            Assert.That(configured, Is.Not.Empty);
            Assert.That(configured.All(p => p.Type == ModulePassageType.Door), Is.True);
            Assert.That(presenter.CurrentState.Passages.Any(p => p.Type == ModulePassageType.Hatch), Is.False);
            Assert.That(presenter.CurrentState.ExteriorOpenings.Any(p => p.Type == BastionExteriorOpeningType.Hatch), Is.True);
            Assert.That(configured.Length, Is.EqualTo(presenter.CurrentState.Passages.Count(
                p => p.Type == ModulePassageType.Door)));
            var layout = view.GetComponent<BastionGridLayout>();
            Assert.That(layout, Is.Not.Null);
            foreach (var opening in configured)
            {
                Assert.That(boundaries, Does.Contain(opening.Boundary));
                Assert.That(outline.TryGetBoundaryRenderer(opening.Boundary, out _), Is.False);
                Assert.That(outline.TryGetSegmentRenderer(opening.Boundary, opening.StartOffset.Value,
                    opening.EndOffset.Value, out _), Is.False);
                if (opening.StartOffset.Value > 0m)
                    AssertPartitionInterval(outline, layout, opening.Boundary, 0m, opening.StartOffset.Value);
                if (opening.EndOffset.Value < 1m)
                    AssertPartitionInterval(outline, layout, opening.Boundary, opening.EndOffset.Value, 1m);
            }
            int expectedSegmentCount = boundaries.Count;
            Assert.That(outline.RenderedSegmentCount, Is.EqualTo(expectedSegmentCount));
            Assert.That(outline.GetComponentsInChildren<Collider2D>(true), Is.Empty);
            Assert.That(outline.GetComponentsInChildren<Collider>(true), Is.Empty);
            var intactBoundary = boundaries.First(b => !configured.Any(p => p.Boundary == b) &&
                !presenter.CurrentState.CompartmentDoors.Any(door => door.Boundary == b));
            Assert.That(outline.TryGetBoundaryRenderer(intactBoundary, out var line), Is.True);
            Assert.That(line.sortingOrder, Is.EqualTo(6));
            Assert.That(line.positionCount, Is.EqualTo(2));
            var material = line.sharedMaterial;
            var passageCount = view.PassageViews.Count;
            var hullCount = hull.RenderedFaceCount;

            presenter.RefreshPresentation();
            Assert.That(outline.RenderedBoundaryCount, Is.EqualTo(boundaries.Count));
            Assert.That(outline.RenderedSegmentCount, Is.EqualTo(expectedSegmentCount));
            Assert.That(outline.TryGetBoundaryRenderer(intactBoundary, out var same), Is.True);
            Assert.That(same, Is.SameAs(line));
            Assert.That(same.sharedMaterial, Is.SameAs(material));
            Assert.That(outline.GetComponentsInChildren<LineRenderer>().Length, Is.EqualTo(expectedSegmentCount));
            Assert.That(view.PassageViews.Count, Is.EqualTo(passageCount));
            Assert.That(hull.RenderedFaceCount, Is.EqualTo(hullCount));
            yield return null;
        }

        [UnityTest]
        public IEnumerator PrototypeStandardDoorsHaveSeparateImmutableInternalMarkers()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var outline = view.GetComponentInChildren<BastionPartitionOutlineView>();
            var doors = view.GetComponentInChildren<BastionCompartmentDoorView>();
            var layout = view.GetComponent<BastionGridLayout>();
            var before = presenter.CurrentState;
            var expected = before.PartitionBoundaries.Where(boundary =>
                boundary.IsHorizontalPassage &&
                before.TryGetCompartment(boundary.CellA, out var left) && !left.RequiresDeckAwareTraversal &&
                before.TryGetCompartment(boundary.CellB, out var right) && !right.RequiresDeckAwareTraversal &&
                !before.Passages.Any(passage => passage.Boundary.Equals(boundary))).ToArray();
            Assert.That(expected.Length, Is.GreaterThan(2));
            CollectionAssert.AreEquivalent(expected, before.CompartmentDoors.Select(door => door.Boundary));
            foreach (int x in new[] { 2, 5 })
                Assert.That(before.CompartmentDoors.Any(door => door.Boundary.Equals(
                    new GridBoundarySegment(new GridPosition(x, 0), new GridPosition(x + 1, 0)))), Is.True);
            Assert.That(doors, Is.Not.Null);
            Assert.That(doors.RenderedDoorCount, Is.EqualTo(expected.Length));
            Assert.That(doors.GetComponentsInChildren<Collider2D>(), Is.Empty);
            Assert.That(doors.GetComponentsInChildren<Collider>(), Is.Empty);
            foreach (var door in before.CompartmentDoors)
            {
                Assert.That(door.IsOpen, Is.True);
                Assert.That(door.IsStandard, Is.True);
                Assert.That(door.SourceCell.Deck, Is.EqualTo(door.TargetCell.Deck));
                Assert.That(before.PartitionBoundaries, Does.Contain(door.Boundary));
                Assert.That(before.Passages.Any(passage => passage.Boundary.Equals(door.Boundary)), Is.False);
                Assert.That(view.TryGetPassageView(door.DoorId, out _), Is.False);
                Assert.That(outline.TryGetBoundaryRenderer(door.Boundary, out _), Is.False);
                AssertPartitionInterval(outline, layout, door.Boundary,
                    CompartmentDoorPresentationState.ApertureEnd, 1m);
                Assert.That(doors.TryGetDoorPart(door.DoorId, 2, out var leaf), Is.True);
                layout.GetBoundaryIntervalLocal(door.Boundary, 0m,
                    CompartmentDoorPresentationState.ApertureEnd, out var floor, out var top);
                Assert.That(leaf.GetPosition(1).y, Is.GreaterThan(floor.y));
                Assert.That(leaf.GetPosition(0).y, Is.EqualTo(top.y).Within(0.001f));
            }

            var first = before.CompartmentDoors[0];
            Assert.That(doors.TryGetDoorPart(first.DoorId, 2, out var original), Is.True);
            var openColor = original.startColor;
            Assert.That(presenter.SourceBastion.TryGetCompartmentDoor(first.DoorId, out var domainDoor), Is.True);
            domainDoor.SetState(ModulePassageState.Closed);
            presenter.RefreshPresentation();
            Assert.That(before.CompartmentDoors[0].IsOpen, Is.True);
            Assert.That(presenter.CurrentState.TryGetCompartmentDoor(first.DoorId, out var closed), Is.True);
            Assert.That(closed.IsOpen, Is.False);
            Assert.That(doors.TryGetDoorPart(first.DoorId, 2, out var retained), Is.True);
            Assert.That(retained, Is.SameAs(original));
            Assert.That(retained.startColor, Is.Not.EqualTo(openColor));
            layout.GetBoundaryIntervalLocal(first.Boundary, 0m,
                CompartmentDoorPresentationState.ApertureEnd, out var lower, out var upper);
            Assert.That(Vector3.Distance(retained.GetPosition(0), lower), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(retained.GetPosition(1), upper), Is.LessThan(0.001f));
            Assert.That(presenter.CurrentState.ExteriorOpeningCount, Is.EqualTo(before.ExteriorOpeningCount));
            Assert.That(presenter.CurrentState.PassageCount, Is.EqualTo(before.PassageCount));
            yield return null;
        }

        [UnityTest]
        public IEnumerator PartitionOutlineTracksMulticellPlacementAndRemoval()
        {
            var root = new GameObject("PartitionOutlineFixture");
            try
            {
                var layout = root.AddComponent<BastionGridLayout>();
                var child = new GameObject("Outline");
                child.transform.SetParent(root.transform, false);
                var outline = child.AddComponent<BastionPartitionOutlineView>();
                var bastion = new Bastion("multicell", 3, 2);
                var before = BastionPresentationStateFactory.Capture(bastion);
                outline.Render(before, layout);
                Assert.That(outline.RenderedBoundaryCount, Is.EqualTo(7));

                var retained = new GridBoundarySegment(new GridPosition(1, 0), new GridPosition(2, 0));
                var floor = new GridBoundarySegment(new GridPosition(2, 0), new GridPosition(2, 1));
                var removed = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0));
                Assert.That(outline.TryGetSegmentRenderer(retained, CompartmentDoorPresentationState.ApertureEnd, 1m, out var retainedLine), Is.True);
                Assert.That(outline.TryGetBoundaryRenderer(floor, out var floorLine), Is.True);
                Assert.That(outline.TryGetSegmentRenderer(removed, CompartmentDoorPresentationState.ApertureEnd, 1m, out var removedLine), Is.True);
                Assert.That(Vector3.Distance(retainedLine.GetPosition(0), new Vector3(6f, 1.1f, 0f)),
                    Is.LessThan(0.001f));
                Assert.That(Vector3.Distance(retainedLine.GetPosition(1), new Vector3(6f, 2f, 0f)),
                    Is.LessThan(0.001f));
                Assert.That(Vector3.Distance(floorLine.GetPosition(0), new Vector3(6f, 2f, 0f)),
                    Is.LessThan(0.001f));
                Assert.That(Vector3.Distance(floorLine.GetPosition(1), new Vector3(9f, 2f, 0f)),
                    Is.LessThan(0.001f));

                var installed = bastion.TryInstallModule(InitialModuleDefinitions.CreateCatalog()
                    .GetRequired(ModuleDefinitionIds.LargeMachineRoom), new GridPosition(0, 0));
                Assert.That(installed.IsSuccess, Is.True);
                outline.Render(BastionPresentationStateFactory.Capture(bastion), layout);
                Assert.That(outline.RenderedBoundaryCount, Is.EqualTo(3));
                Assert.That(outline.TryGetSegmentRenderer(retained, CompartmentDoorPresentationState.ApertureEnd, 1m, out var same), Is.True);
                Assert.That(same, Is.SameAs(retainedLine));
                Assert.That(outline.TryGetSegmentRenderer(removed, CompartmentDoorPresentationState.ApertureEnd, 1m, out _), Is.False);
                Assert.That(removedLine.enabled, Is.False);
                yield return null;
                Assert.That(removedLine == null, Is.True);
                Assert.That(outline.GetComponentsInChildren<LineRenderer>().Length, Is.EqualTo(3));

                Assert.That(bastion.TryRemoveModule(installed.Module.Id, out _), Is.True);
                outline.Render(BastionPresentationStateFactory.Capture(bastion), layout);
                Assert.That(outline.RenderedBoundaryCount, Is.EqualTo(7));
                Assert.That(outline.TryGetSegmentRenderer(removed, CompartmentDoorPresentationState.ApertureEnd, 1m, out var restoredLine), Is.True);
                Assert.That(restoredLine.enabled, Is.True);
                outline.Clear();
                Assert.That(outline.RenderedBoundaryCount, Is.Zero);
                Assert.That(restoredLine.enabled, Is.False);
                yield return null;
                Assert.That(outline.GetComponentsInChildren<LineRenderer>(), Is.Empty);
            }
            finally
            {
                Object.Destroy(root);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator VerticalOneColumnFootprintHasNoInternalPartitionOrArmor()
        {
            // The real cargo-shaft module is one 1xN footprint, not
            // a chain of legacy Elevator passages.
            var root = new GameObject("VerticalFootprintTopologyFixture");
            try
            {
                var layout = root.AddComponent<BastionGridLayout>();
                var outline = root.AddComponent<BastionPartitionOutlineView>();
                var protection = root.AddComponent<BastionPartitionProtectionView>();
                var armor = new ArmorLayerDefinition("vertical-footprint-partition", 100L, 0L, 0L, 0);

                foreach (int decks in new[] { 2, 3, 4 })
                {
                    var bastion = new Bastion("vertical-footprint", 3, decks);
                    var definition = new ModuleDefinition("test.vertical-footprint", "test.vertical-footprint.name",
                        ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(1, decks), 1, 1, 10, 5, 2, 0, 0, 0,
                        new CrewRequirement(0, 0, 0), Array.Empty<IModuleFeatureDefinition>());
                    Assert.That(bastion.TryInstallModule(definition, new GridPosition(1, 0)).IsSuccess, Is.True);
                    Assert.That(bastion.TryConfigurePartitionArmor(armor), Is.True);
                    var state = BastionPresentationStateFactory.Capture(bastion);
                    outline.Render(state, layout);
                    protection.Render(state, layout);

                    for (int deck = 0; deck < decks - 1; deck++)
                    {
                        var interior = new GridBoundarySegment(new GridPosition(1, deck), new GridPosition(1, deck + 1));
                        Assert.That(state.PartitionBoundaries.Contains(interior), Is.False);
                        Assert.That(state.PartitionProtection.Any(item => item.Boundary == interior), Is.False);
                        Assert.That(outline.TryGetBoundaryRenderer(interior, out _), Is.False);
                        Assert.That(protection.TryGetSegmentRenderer(interior, PartitionProtectionChannel.BaseArmor,
                            0m, 1m, 0, out _), Is.False);
                    }

                    // Walls beside the single vertical module and unrelated
                    // horizontal floors remain represented and protected.
                    for (int deck = 0; deck < decks; deck++)
                    {
                        var side = new GridBoundarySegment(new GridPosition(0, deck), new GridPosition(1, deck));
                        Assert.That(state.PartitionBoundaries, Does.Contain(side));
                        Assert.That(outline.TryGetBoundaryRenderer(side, out _), Is.True);
                        Assert.That(protection.TryGetSegmentRenderer(side, PartitionProtectionChannel.BaseArmor,
                            0m, 1m, 0, out _), Is.True);
                    }
                    var unrelatedFloor = new GridBoundarySegment(new GridPosition(2, 0), new GridPosition(2, 1));
                    Assert.That(outline.TryGetBoundaryRenderer(unrelatedFloor, out _), Is.True);
                    Assert.That(protection.TryGetSegmentRenderer(unrelatedFloor, PartitionProtectionChannel.BaseArmor,
                        0m, 1m, 0, out _), Is.True);
                    Assert.That(state.Passages, Is.Empty);
                    yield return null;
                }
            }
            finally
            {
                Object.Destroy(root);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator PartitionOutlineSubtractsConfiguredIntervalsRegardlessOfPassageState()
        {
            var root = new GameObject("PartitionOpeningFixture");
            try
            {
                var layout = root.AddComponent<BastionGridLayout>();
                var child = new GameObject("Outline");
                child.transform.SetParent(root.transform, false);
                var outline = child.AddComponent<BastionPartitionOutlineView>();
                var bastion = new Bastion("openings", 2, 2);
                var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);

                var lowerLeft = bastion.TryInstallModule(definition, new GridPosition(0, 0));
                var lowerRight = bastion.TryInstallModule(definition, new GridPosition(1, 0));
                var upperLeft = bastion.TryInstallModule(definition, new GridPosition(0, 1));
                var upperRight = bastion.TryInstallModule(definition, new GridPosition(1, 1));
                Assert.That(lowerLeft.IsSuccess && lowerRight.IsSuccess && upperLeft.IsSuccess && upperRight.IsSuccess, Is.True);

                var wall = new GridBoundarySegment(new GridPosition(1, 0), new GridPosition(0, 0));
                var floor = new GridBoundarySegment(new GridPosition(0, 1), new GridPosition(0, 0));
                var legacy = new GridBoundarySegment(new GridPosition(1, 0), new GridPosition(1, 1));
                var door = bastion.TryInstallPassage(lowerRight.Module.Id, lowerLeft.Module.Id,
                    wall, ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional);
                var hatch = bastion.TryInstallPassage(upperLeft.Module.Id, lowerLeft.Module.Id,
                    floor, ModulePassageType.Hatch, ModulePassageTraversalMode.Bidirectional);
                var ladder = bastion.TryInstallPassage(lowerRight.Module.Id, upperRight.Module.Id,
                    legacy, ModulePassageType.Ladder, ModulePassageTraversalMode.Bidirectional);
                Assert.That(door.IsSuccess && hatch.IsSuccess && ladder.IsSuccess, Is.True);

                var before = BastionPresentationStateFactory.Capture(bastion);
                outline.Render(before, layout);
                Assert.That(outline.RenderedBoundaryCount, Is.EqualTo(4));
                Assert.That(outline.RenderedSegmentCount, Is.EqualTo(4));
                Assert.That(outline.TryGetBoundaryRenderer(wall, out var oldWall), Is.True);
                Assert.That(outline.TryGetBoundaryRenderer(floor, out var oldFloor), Is.True);
                Assert.That(outline.TryGetBoundaryRenderer(legacy, out var legacyLine), Is.True);
                var material = legacyLine.sharedMaterial;

                var cover = new ArmorLayerDefinition("test-cover", 100, 0, 0, 0);
                Assert.That(bastion.TryConfigurePassageProtection(door.Passage.Id, 0m, 0.75m, cover), Is.True);
                Assert.That(bastion.TryConfigurePassageProtection(hatch.Passage.Id, 0.2m, 0.6m, cover), Is.True);
                Assert.That(bastion.TryConfigurePartitionArmor(cover), Is.True);
                var configured = BastionPresentationStateFactory.Capture(bastion);

                // Preserve the partial internal hatch armor regression even
                // though normal prototype construction no longer uses Hatch.
                var protection = root.AddComponent<BastionPartitionProtectionView>();
                protection.Render(configured, layout);
                Assert.That(protection.TryGetSegmentRenderer(floor, PartitionProtectionChannel.BaseArmor,
                    0m, 1m, 0, out _), Is.False);
                Assert.That(protection.TryGetSegmentRenderer(floor, PartitionProtectionChannel.BaseArmor,
                    0.2m, 0.6m, 0, out _), Is.False);
                GetPartitionProtectionLine(protection, floor, PartitionProtectionChannel.BaseArmor, 0m, 0.2m, 0);
                GetPartitionProtectionLine(protection, floor, PartitionProtectionChannel.BaseArmor, 0.6m, 1m, 0);
                CollectionAssert.AreEqual(before.PartitionBoundaries, configured.PartitionBoundaries);
                outline.Render(configured, layout);
                Assert.That(outline.RenderedBoundaryCount, Is.EqualTo(4));
                Assert.That(outline.RenderedSegmentCount, Is.EqualTo(5));

                Assert.That(outline.TryGetBoundaryRenderer(wall, out _), Is.False);
                Assert.That(outline.TryGetBoundaryRenderer(floor, out _), Is.False);
                Assert.That(outline.TryGetSegmentRenderer(wall, 0m, 0.75m, out _), Is.False);
                Assert.That(outline.TryGetSegmentRenderer(floor, 0.2m, 0.6m, out _), Is.False);
                Assert.That(oldWall.enabled || oldFloor.enabled, Is.False);

                var wallTop = AssertPartitionInterval(outline, layout, wall, 0.75m, 1m);
                var floorLeft = AssertPartitionInterval(outline, layout, floor, 0m, 0.2m);
                var floorRight = AssertPartitionInterval(outline, layout, floor, 0.6m, 1m);
                Assert.That(Vector3.Distance(wallTop.GetPosition(0), new Vector3(3f, 1.5f, 0f)), Is.LessThan(0.001f));
                Assert.That(Vector3.Distance(wallTop.GetPosition(1), new Vector3(3f, 2f, 0f)), Is.LessThan(0.001f));
                Assert.That(Vector3.Distance(floorLeft.GetPosition(1), new Vector3(0.6f, 2f, 0f)), Is.LessThan(0.001f));
                Assert.That(Vector3.Distance(floorRight.GetPosition(0), new Vector3(1.8f, 2f, 0f)), Is.LessThan(0.001f));
                Assert.That(outline.TryGetBoundaryRenderer(legacy, out var retainedLegacy), Is.True);
                Assert.That(retainedLegacy, Is.SameAs(legacyLine));
                Assert.That(wallTop.sharedMaterial, Is.SameAs(material));

                yield return null;
                Assert.That(oldWall == null && oldFloor == null, Is.True);
                Assert.That(outline.GetComponentsInChildren<LineRenderer>().Length, Is.EqualTo(5));

                door.Passage.SetState(ModulePassageState.Closed);
                hatch.Passage.SetState(ModulePassageState.Destroyed);
                var changed = BastionPresentationStateFactory.Capture(bastion);
                CollectionAssert.AreEqual(before.PartitionBoundaries, changed.PartitionBoundaries);
                outline.Render(changed, layout);
                Assert.That(outline.RenderedSegmentCount, Is.EqualTo(5));
                Assert.That(AssertPartitionInterval(outline, layout, wall, 0.75m, 1m), Is.SameAs(wallTop));
                Assert.That(AssertPartitionInterval(outline, layout, floor, 0m, 0.2m), Is.SameAs(floorLeft));
                Assert.That(AssertPartitionInterval(outline, layout, floor, 0.6m, 1m), Is.SameAs(floorRight));
                Assert.That(outline.GetComponentsInChildren<LineRenderer>().Length, Is.EqualTo(5));
            }
            finally
            {
                Object.Destroy(root);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator FullConfiguredOpeningRetiresEntireLineWithoutRemovingTopology()
        {
            var root = new GameObject("FullPartitionOpeningFixture");
            try
            {
                var layout = root.AddComponent<BastionGridLayout>();
                var outline = root.AddComponent<BastionPartitionOutlineView>();
                var bastion = new Bastion("full opening", 2, 1);
                var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
                var left = bastion.TryInstallModule(definition, new GridPosition(0, 0));
                var right = bastion.TryInstallModule(definition, new GridPosition(1, 0));
                Assert.That(left.IsSuccess && right.IsSuccess, Is.True);
                var boundary = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0));
                var door = bastion.TryInstallPassage(left.Module.Id, right.Module.Id,
                    boundary, ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional);
                Assert.That(door.IsSuccess, Is.True);

                var before = BastionPresentationStateFactory.Capture(bastion);
                outline.Render(before, layout);
                Assert.That(outline.TryGetBoundaryRenderer(boundary, out var whole), Is.True);
                var material = whole.sharedMaterial;

                Assert.That(bastion.TryConfigurePassageProtection(door.Passage.Id, 0m, 1m,
                    new ArmorLayerDefinition("test-cover", 100, 0, 0, 0)), Is.True);
                var configured = BastionPresentationStateFactory.Capture(bastion);
                CollectionAssert.AreEqual(before.PartitionBoundaries, configured.PartitionBoundaries);
                Assert.That(configured.PartitionBoundaries, Does.Contain(boundary));
                outline.Render(configured, layout);
                Assert.That(outline.RenderedBoundaryCount, Is.Zero);
                Assert.That(outline.RenderedSegmentCount, Is.Zero);
                Assert.That(outline.TryGetBoundaryRenderer(boundary, out _), Is.False);
                Assert.That(whole.enabled, Is.False);
                yield return null;
                Assert.That(whole == null, Is.True);
                Assert.That(outline.GetComponentsInChildren<LineRenderer>(), Is.Empty);

                // Replaying the previous immutable snapshot restores only its visual line.
                outline.Render(before, layout);
                Assert.That(outline.RenderedBoundaryCount, Is.EqualTo(1));
                Assert.That(outline.RenderedSegmentCount, Is.EqualTo(1));
                Assert.That(outline.TryGetBoundaryRenderer(boundary, out var restored), Is.True);
                Assert.That(restored.sharedMaterial, Is.SameAs(material));
                Assert.That(outline.GetComponentsInChildren<LineRenderer>().Length, Is.EqualTo(1));
            }
            finally
            {
                Object.Destroy(root);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator PartitionOutlineMergesOverlappingIntervalsAndNeverInventsTopology()
        {
            var root = new GameObject("OverlappingOpeningFixture");
            try
            {
                var layout = root.AddComponent<BastionGridLayout>();
                var outline = root.AddComponent<BastionPartitionOutlineView>();
                var bastion = new Bastion("interval fixture", 1, 2);
                var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
                var lower = bastion.TryInstallModule(definition, new GridPosition(0, 0));
                var upper = bastion.TryInstallModule(definition, new GridPosition(0, 1));
                Assert.That(lower.IsSuccess && upper.IsSuccess, Is.True);
                var before = BastionPresentationStateFactory.Capture(bastion);
                var boundary = before.PartitionBoundaries.Single();

                PassagePresentationState Opening(decimal start, decimal end) =>
                    new PassagePresentationState(Guid.NewGuid(), lower.Module.Id, upper.Module.Id, boundary,
                        ModulePassageType.Hatch, ModulePassageTraversalMode.Bidirectional, ModulePassageState.Open, start, end);

                // Synthetic overlapping/adjacent intervals exercise the projector
                // without relying on the current Simulation's one-passage-per-edge rule.
                var openings = new[] { Opening(0.7m, 0.8m), Opening(0.2m, 0.5m), Opening(0.4m, 0.7m) };
                BastionPresentationState Snapshot(GridBoundarySegment[] partitions) =>
                    new BastionPresentationState(before.BastionId, before.Name, before.Width, before.DeckCount,
                        before.Modules, openings, before.Brigades, before.HullFaces, partitions);

                outline.Render(Snapshot(new[] { boundary }), layout);
                Assert.That(outline.RenderedBoundaryCount, Is.EqualTo(1));
                Assert.That(outline.RenderedSegmentCount, Is.EqualTo(2));
                var left = AssertPartitionInterval(outline, layout, boundary, 0m, 0.2m);
                var right = AssertPartitionInterval(outline, layout, boundary, 0.8m, 1m);
                Assert.That(outline.TryGetSegmentRenderer(boundary, 0.5m, 0.7m, out _), Is.False);
                Assert.That(outline.TryGetBoundaryRenderer(boundary, out _), Is.False);

                outline.Render(Snapshot(Array.Empty<GridBoundarySegment>()), layout);
                Assert.That(outline.RenderedBoundaryCount, Is.Zero);
                Assert.That(outline.RenderedSegmentCount, Is.Zero);
                Assert.That(left.enabled || right.enabled, Is.False);
                yield return null;
                Assert.That(outline.GetComponentsInChildren<LineRenderer>(), Is.Empty);
            }
            finally
            {
                Object.Destroy(root);
            }
            yield return null;
        }

        private static LineRenderer AssertPartitionInterval(BastionPartitionOutlineView outline, BastionGridLayout layout,
            GridBoundarySegment boundary, decimal startOffset, decimal endOffset)
        {
            Assert.That(outline.TryGetSegmentRenderer(boundary, startOffset, endOffset, out var line), Is.True);
            Assert.That(line.enabled, Is.True);
            Assert.That(line.positionCount, Is.EqualTo(2));
            Assert.That(line.sortingOrder, Is.EqualTo(6));
            Assert.That(line.numCapVertices, Is.Zero);
            layout.GetBoundaryIntervalLocal(boundary, startOffset, endOffset, out Vector3 start, out Vector3 end);
            Assert.That(Vector3.Distance(line.transform.TransformPoint(line.GetPosition(0)),
                layout.transform.TransformPoint(start)), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(line.transform.TransformPoint(line.GetPosition(1)),
                layout.transform.TransformPoint(end)), Is.LessThan(0.001f));
            return line;
        }

        [UnityTest]
        public IEnumerator PrototypeHullOutlineUsesSnapshotAndReusesFaceRenderers()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var outline = view.GetComponentInChildren<BastionHullOutlineView>();
            Assert.That(outline, Is.Not.Null);
            var faces = presenter.CurrentState.HullFaces;
            Assert.That(faces, Is.Not.Empty);
            CollectionAssert.AreEqual(presenter.SourceBastion.HullMask.EnumerateExteriorFaces().ToArray(), faces);
            Assert.That(outline.RenderedFaceCount, Is.EqualTo(faces.Count));
            Assert.That(outline.GetComponentsInChildren<Collider2D>(true), Is.Empty);
            Assert.That(outline.GetComponentsInChildren<Collider>(true), Is.Empty);
            Assert.That(outline.TryGetFaceRenderer(faces[0], out var line), Is.True);
            Assert.That(line.positionCount, Is.EqualTo(2));
            Assert.That(line.sortingOrder, Is.EqualTo(8));
            var material = line.sharedMaterial;

            presenter.RefreshPresentation();
            Assert.That(outline.RenderedFaceCount, Is.EqualTo(faces.Count));
            Assert.That(outline.TryGetFaceRenderer(faces[0], out var refreshed), Is.True);
            Assert.That(refreshed, Is.SameAs(line));
            Assert.That(refreshed.sharedMaterial, Is.SameAs(material));
            Assert.That(outline.GetComponentsInChildren<LineRenderer>().Length, Is.EqualTo(faces.Count));
            yield return null;
        }

        [UnityTest]
        public IEnumerator HullOutlineReplacesChangedFacesEvenWhenDimensionsAndFaceCountMatch()
        {
            var root = new GameObject("HullOutlineFixture");
            try
            {
                var layout = root.AddComponent<BastionGridLayout>();
                root.transform.position = new Vector3(7f, -3f, 0f);
                root.transform.localScale = new Vector3(-1f, 1f, 1f);
                var child = new GameObject("Outline");
                child.transform.SetParent(root.transform, false);
                child.transform.localPosition = new Vector3(2f, 3f, 0f);
                var outline = child.AddComponent<BastionHullOutlineView>();
                var full = BastionPresentationStateFactory.Capture(new Bastion("full", 2, 2));
                var mask = new BastionHullMask(2, 2, new[]
                {
                    new GridPosition(0, 0), new GridPosition(1, 0), new GridPosition(0, 1)
                });
                var cut = BastionPresentationStateFactory.Capture(new Bastion("cut", 2, 2, mask));
                Assert.That(full.HullFaces.Count, Is.EqualTo(cut.HullFaces.Count));
                var retained = new BastionHullFace(new GridPosition(0, 0), GridDirection.Down);
                var removed = new BastionHullFace(new GridPosition(1, 1), GridDirection.Up);
                var added = new BastionHullFace(new GridPosition(1, 0), GridDirection.Up);

                outline.Render(full, layout);
                Assert.That(outline.TryGetFaceRenderer(retained, out var retainedLine), Is.True);
                Assert.That(outline.TryGetFaceRenderer(removed, out var removedLine), Is.True);
                Assert.That(outline.TryGetFaceRenderer(added, out _), Is.False);
                Assert.That(Vector3.Distance(retainedLine.transform.TransformPoint(retainedLine.GetPosition(0)),
                    root.transform.TransformPoint(Vector3.zero)), Is.LessThan(0.001f));
                Assert.That(Vector3.Distance(retainedLine.transform.TransformPoint(retainedLine.GetPosition(1)),
                    root.transform.TransformPoint(new Vector3(3f, 0f, 0f))), Is.LessThan(0.001f));

                outline.Render(cut, layout);
                Assert.That(outline.RenderedFaceCount, Is.EqualTo(cut.HullFaces.Count));
                Assert.That(outline.TryGetFaceRenderer(retained, out var same), Is.True);
                Assert.That(same, Is.SameAs(retainedLine));
                Assert.That(outline.TryGetFaceRenderer(removed, out _), Is.False);
                Assert.That(removedLine.enabled, Is.False);
                Assert.That(outline.TryGetFaceRenderer(added, out var addedLine), Is.True);
                Assert.That(Vector3.Distance(addedLine.transform.TransformPoint(addedLine.GetPosition(0)),
                    root.transform.TransformPoint(new Vector3(3f, 2f, 0f))), Is.LessThan(0.001f));
                Assert.That(Vector3.Distance(addedLine.transform.TransformPoint(addedLine.GetPosition(1)),
                    root.transform.TransformPoint(new Vector3(6f, 2f, 0f))), Is.LessThan(0.001f));
                yield return null;
                Assert.That(removedLine == null, Is.True);
                Assert.That(outline.GetComponentsInChildren<LineRenderer>().Length, Is.EqualTo(cut.HullFaces.Count));

                outline.Render(new BastionPresentationState(Guid.NewGuid(), "no hull", 2, 2,
                    Array.Empty<ModulePresentationState>()), layout);
                Assert.That(outline.RenderedFaceCount, Is.Zero);
                Assert.That(addedLine.enabled, Is.False);
                yield return null;
                Assert.That(outline.GetComponentsInChildren<LineRenderer>(), Is.Empty);

                outline.Render(cut, layout);
                Assert.That(outline.RenderedFaceCount, Is.EqualTo(cut.HullFaces.Count));
                outline.Clear();
                Assert.That(outline.RenderedFaceCount, Is.Zero);
            }
            finally
            {
                Object.Destroy(root);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator OnlyCataloguedModuleUsesLayeredPrefab()
        {
            var view = Object.FindAnyObjectByType<BastionView>();
            var sample = view.ModuleViews.Single(m => m.State.DefinitionId == "machine-room.small");
            var layers = sample.GetComponent<ModuleVisualLayers>();
            Assert.That(layers, Is.Not.Null);
            Assert.That(layers.HasValidBindings, Is.True);
            Assert.That(layers.Fallback.enabled, Is.False);
            Assert.That(layers.Body.enabled, Is.True);
            Assert.That(layers.Body.sprite.name, Is.EqualTo("TS_Module_1x1"));
            Assert.That(layers.Equipment.enabled, Is.False);
            Assert.That(layers.Foreground.enabled, Is.False);
            var collider = sample.GetComponent<BoxCollider2D>();
            Assert.That(collider.enabled, Is.True);
            Assert.That(collider.size, Is.EqualTo(Vector2.one));
            Assert.That(collider.offset, Is.EqualTo(Vector2.zero));
            Assert.That(sample.GetComponentsInChildren<Collider2D>(true).Length, Is.EqualTo(1));
            Assert.That(sample.transform.localScale.x, Is.EqualTo(2.84f).Within(0.001f));
            Assert.That(sample.transform.localScale.y, Is.EqualTo(1.84f).Within(0.001f));

            foreach (var other in view.ModuleViews.Where(m => m != sample))
            {
                Assert.That(other.GetComponent<ModuleVisualLayers>(), Is.Null);
                Assert.That(other.GetComponent<SpriteRenderer>().enabled, Is.True);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator LayeredModuleKeepsSelectionAndTechnicalFeedbackAcrossRefresh()
        {
            var view = Object.FindAnyObjectByType<BastionView>();
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var bootstrap = Object.FindAnyObjectByType<BastionPrototypeBootstrap>();
            var selection = Object.FindAnyObjectByType<ModuleSelectionController>();
            var sample = view.ModuleViews.Single(m => m.State.DefinitionId == "machine-room.small");
            var layers = sample.GetComponent<ModuleVisualLayers>();
            selection.ClearSelection();
            Color before = layers.Body.color;
            Assert.That(EventSystem.current, Is.Not.Null);
            sample.OnPointerClick(new PointerEventData(EventSystem.current)
                { button = PointerEventData.InputButton.Left });
            Assert.That(selection.SelectedView, Is.SameAs(sample));
            Assert.That(layers.Body.color, Is.Not.EqualTo(before));
            Assert.That(layers.Body.color, Is.EqualTo(layers.Fallback.color));
            Color selected = layers.Body.color;

            Assert.That(bootstrap.Bastion.TryGetModule(sample.ModuleId, out var model), Is.True);
            model.ApplyDamage(model.Definition.MaxDurability - model.Definition.DamagedDurabilityThreshold);
            presenter.RefreshPresentation();
            Assert.That(view.TryGetModuleView(sample.ModuleId, out var refreshed), Is.True);
            Assert.That(refreshed, Is.SameAs(sample));
            Assert.That(selection.SelectedView, Is.SameAs(sample));
            Assert.That(sample.State.TechnicalState, Is.EqualTo(ModuleTechnicalState.Damaged));
            Assert.That(layers.Body.color, Is.Not.EqualTo(selected));
            Assert.That(layers.Body.color, Is.EqualTo(layers.Fallback.color));
            Assert.That(layers.Body.enabled, Is.True);
            Assert.That(layers.Fallback.enabled, Is.False);
            selection.ClearSelection();
            Assert.That(sample.IsSelected, Is.False);
            Assert.That(layers.Body.color, Is.EqualTo(layers.Fallback.color));
            yield return null;
        }

        [UnityTest]
        public IEnumerator ExistingLayeredModuleFallsBackAndRecoversWithoutRecreation()
        {
            var view = Object.FindAnyObjectByType<BastionView>();
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var sample = view.ModuleViews.Single(m => m.State.DefinitionId == "machine-room.small");
            var layers = sample.GetComponent<ModuleVisualLayers>();
            var field = typeof(BastionView).GetField("_moduleVisualCatalog",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            var original = field.GetValue(view);
            Assert.That(original, Is.Not.Null);
            try
            {
                field.SetValue(view, null);
                presenter.RefreshPresentation();
                Assert.That(view.TryGetModuleView(sample.ModuleId, out var existing), Is.True);
                Assert.That(existing, Is.SameAs(sample));
                Assert.That(layers.Fallback.enabled, Is.True);
                Assert.That(layers.Body.enabled, Is.False);
                Assert.That(layers.Body.sprite, Is.Null);
            }
            finally
            {
                field.SetValue(view, original);
                presenter.RefreshPresentation();
            }
            Assert.That(view.TryGetModuleView(sample.ModuleId, out var restored), Is.True);
            Assert.That(restored, Is.SameAs(sample));
            Assert.That(layers.Fallback.enabled, Is.False);
            Assert.That(layers.Body.enabled, Is.True);
            Assert.That(layers.Body.sprite.name, Is.EqualTo("TS_Module_1x1"));
            yield return null;
        }

        [UnityTest]
        public IEnumerator PrototypeSceneCanPlanMoveFromSelectedModule()
        {
            BastionPrototypeBootstrap bootstrap = Object.FindAnyObjectByType<BastionPrototypeBootstrap>();

            PrototypeMovePlanningController planning = Object.FindAnyObjectByType<PrototypeMovePlanningController>();

            PrototypeRouteController routeController = Object.FindAnyObjectByType<PrototypeRouteController>();

            ModuleSelectionController selection = Object.FindAnyObjectByType<ModuleSelectionController>();

            BastionView bastionView = Object.FindAnyObjectByType<BastionView>();

            Assert.That(bootstrap, Is.Not.Null);
            Assert.That(planning, Is.Not.Null);
            Assert.That(routeController, Is.Not.Null);
            Assert.That(selection, Is.Not.Null);
            Assert.That(bastionView, Is.Not.Null);

            // The setup has already verified the initial route is ready.

            Assert.That(routeController.CurrentBrigadeId.HasValue, Is.True);
            Assert.That(routeController.CurrentRoute.IsSuccess, Is.True);
            Assert.That(routeController.CurrentRoute.StepCount,
                Is.GreaterThan(0));

            Guid brigadeId = routeController.CurrentBrigadeId.Value;

            // Берём первый шаг существующего доступного маршрута.
            // Это гарантированно непосредственный соседний отсек.
            Guid targetModuleId =
                routeController.CurrentRoute.Steps[0].ToModuleId;

            Assert.That(
                bastionView.TryGetModuleView(
                    targetModuleId, out ModuleView targetView),
                Is.True);

            Assert.That(planning.SelectBrigade(brigadeId), Is.True);
            Assert.That(planning.SelectActionPhase(1), Is.True);

            selection.Select(targetView);

            RoutePlanningResult result =
                planning.TryPlanSelectedMove();

            Assert.That(result.IsSuccess, Is.True);

            Assert.That(bootstrap.TurnSession.Draft.OrderCount,
                Is.EqualTo(1));

            Assert.That(bootstrap.TurnSession.Draft.ReservationCount,
                Is.EqualTo(1));

            Assert.That(
                bootstrap.TurnSession.Draft.Orders.Single(),
                Is.TypeOf<MoveBrigadeOrder>());

            Assert.That(
                bootstrap.TurnSession.Cycle.Stage,
                Is.EqualTo(TurnStage.Planning));

            // Планирование не перемещает бригаду.
            Assert.That(
                bootstrap.Bastion.TryGetBrigadeLocation(
                    brigadeId, out ModuleInstance actualModule),
                Is.True);

            Assert.That(actualModule.Id,
                Is.EqualTo(routeController.CurrentRoute.SourceModuleId));

            yield return null;
        }

        [UnityTest]
        public IEnumerator PlannedMoveUpdatesVisibleTimeline()
        {
            BastionPrototypeBootstrap bootstrap =
                Object.FindAnyObjectByType<BastionPrototypeBootstrap>();

            PrototypeMovePlanningController planning =
                Object.FindAnyObjectByType<PrototypeMovePlanningController>();

            PrototypeRouteController routes =
                Object.FindAnyObjectByType<PrototypeRouteController>();

            ModuleSelectionController selection =
                Object.FindAnyObjectByType<ModuleSelectionController>();

            BastionView bastionView =
                Object.FindAnyObjectByType<BastionView>();

            TurnPlanView planView =
                Object.FindAnyObjectByType<TurnPlanView>();

            Assert.That(bootstrap, Is.Not.Null);
            Assert.That(planning, Is.Not.Null);
            Assert.That(routes, Is.Not.Null);
            Assert.That(selection, Is.Not.Null);
            Assert.That(planView, Is.Not.Null);
            Assert.That(planView.State, Is.Not.Null);

            Assert.That(planView.State.Phases.Count,
                Is.EqualTo(bootstrap.TurnSession.Cycle.ActionPhaseCount));

            Assert.That(planView.State.Phases[0].Entries,
                Is.Empty);

            Assert.That(routes.CurrentBrigadeId.HasValue, Is.True);
            Assert.That(routes.CurrentRoute.IsSuccess, Is.True);

            Guid brigadeId = routes.CurrentBrigadeId.Value;

            Guid targetId =
                routes.CurrentRoute.Steps[0].ToModuleId;

            Assert.That(
                bastionView.TryGetModuleView(
                    targetId, out ModuleView targetView),
                Is.True);

            Assert.That(planning.SelectBrigade(brigadeId),
                Is.True);

            Assert.That(planning.SelectActionPhase(1),
                Is.True);

            selection.Select(targetView);

            TurnPlanPresentationState oldState = planView.State;

            RoutePlanningResult result =
                planning.TryPlanSelectedMove();

            Assert.That(result.IsSuccess, Is.True);

            Assert.That(planView.State,
                Is.Not.SameAs(oldState));

            Assert.That(oldState.Phases[0].Entries, Is.Empty);

            Assert.That(planView.State.Phases[0].Entries.Count,
                Is.EqualTo(1));

            Assert.That(
                planView.State.Phases[0].Entries[0].OrderId,
                Is.EqualTo(bootstrap.TurnSession.Draft.Orders.Single().OrderId));

            Assert.That(bootstrap.TurnSession.Cycle.Stage,
                Is.EqualTo(TurnStage.Planning));

            yield return null;
        }

        [UnitySetUp]
        public IEnumerator LoadPrototypeScene()
        {
            AsyncOperation loading =
                SceneManager.LoadSceneAsync(
                    PrototypeSceneName,
                    LoadSceneMode.Single);

            Assert.That(
                loading,
                Is.Not.Null);

            yield return PresentationTestWait.Operation("Load prototype scene",
                () => loading.isDone,
                () => SceneManager.GetActiveScene().name == PrototypeSceneName &&
                    SceneManager.GetActiveScene().isLoaded,
                () => $"progress={loading.progress}, scene={SceneManager.GetActiveScene().name}");

            yield return PresentationTestWait.Operation("Initialize prototype controllers",
                PrototypeIsReady, () => true,
                () => $"scene={SceneManager.GetActiveScene().name}; simulation, views or initial route not ready");
        }

        private static bool PrototypeIsReady()
        {
            var bootstrap = PresentationTestWait.FindUnique<BastionPrototypeBootstrap>();
            var presenter = PresentationTestWait.FindUnique<BastionPresenter>();
            var planning = PresentationTestWait.FindUnique<PrototypeMovePlanningController>();
            var routes = PresentationTestWait.FindUnique<PrototypeRouteController>();
            var selection = PresentationTestWait.FindUnique<ModuleSelectionController>();
            var bastion = PresentationTestWait.FindUnique<BastionView>();
            var grid = PresentationTestWait.FindUnique<BastionGridView>();
            var route = PresentationTestWait.FindUnique<RouteView>();
            var timeline = PresentationTestWait.FindUnique<TurnPlanView>();

            return bootstrap != null && bootstrap.Bastion != null && bootstrap.TurnSession != null &&
                presenter != null && presenter.CurrentState != null &&
                planning != null && selection != null && bastion != null && bastion.State != null &&
                grid != null && route != null && timeline != null && timeline.State != null &&
                routes != null && routes.CurrentBrigadeId.HasValue && routes.CurrentRoute != null &&
                routes.CurrentRoute.IsSuccess;
        }

        [UnityTest]
        public IEnumerator PrototypeSceneBindsSimulationThroughPresenter()
        {
            BastionPrototypeBootstrap bootstrap =
                Object.FindAnyObjectByType<
                    BastionPrototypeBootstrap>();

            BastionPresenter presenter =
                Object.FindAnyObjectByType<
                    BastionPresenter>();

            BastionView bastionView =
                Object.FindAnyObjectByType<
                    BastionView>();

            BastionGridView gridView =
                Object.FindAnyObjectByType<
                    BastionGridView>();

            Assert.That(bootstrap, Is.Not.Null);
            Assert.That(presenter, Is.Not.Null);
            Assert.That(bastionView, Is.Not.Null);
            Assert.That(gridView, Is.Not.Null);

            Assert.That(
                bootstrap.Bastion,
                Is.Not.Null);

            Assert.That(
                presenter.SourceBastion,
                Is.SameAs(bootstrap.Bastion));

            Assert.That(
                presenter.CurrentState,
                Is.Not.Null);

            Assert.That(
                bastionView.State,
                Is.SameAs(
                    presenter.CurrentState));

            Assert.That(
                bastionView.ModuleViews.Count,
                Is.EqualTo(
                    presenter.CurrentState.ModuleCount));

            Assert.That(
                gridView.RenderedWidth,
                Is.EqualTo(
                    presenter.CurrentState.Width));

            Assert.That(
                gridView.RenderedDeckCount,
                Is.EqualTo(
                    presenter.CurrentState.DeckCount));

            yield return null;
        }

        [UnityTest]
        public IEnumerator ModuleCanBeSelectedThroughController()
        {
            BastionView bastionView =
                Object.FindAnyObjectByType<
                    BastionView>();

            ModuleSelectionController
                selectionController =
                    Object.FindAnyObjectByType<
                        ModuleSelectionController>();

            Assert.That(
                bastionView,
                Is.Not.Null);

            Assert.That(
                selectionController,
                Is.Not.Null);

            ModuleView firstModuleView =
                bastionView.ModuleViews.First();

            selectionController.Select(
                firstModuleView);

            Assert.That(
                selectionController.SelectedView,
                Is.SameAs(firstModuleView));

            Assert.That(
                selectionController.SelectedState,
                Is.SameAs(firstModuleView.State));

            Assert.That(
                firstModuleView.IsSelected,
                Is.True);

            yield return null;
        }

        [UnityTest]
        public IEnumerator PresenterRefreshesExistingModuleViewWithNewSnapshot()
        {
            BastionPrototypeBootstrap bootstrap =
                Object.FindAnyObjectByType<
                    BastionPrototypeBootstrap>();

            BastionPresenter presenter =
                Object.FindAnyObjectByType<
                    BastionPresenter>();

            BastionView bastionView =
                Object.FindAnyObjectByType<
                    BastionView>();

            ModulePresentationState beforeState =
                bastionView.State.Modules.First();

            bool viewFoundBefore =
                bastionView.TryGetModuleView(
                    beforeState.ModuleId,
                    out ModuleView beforeView);

            bool modelFound =
                bootstrap.Bastion.TryGetModule(
                    beforeState.ModuleId,
                    out ModuleInstance modelModule);

            Assert.That(viewFoundBefore, Is.True);
            Assert.That(modelFound, Is.True);

            int capturedDurability =
                beforeState.CurrentDurability;

            modelModule.ApplyDamage(1);

            // Старый снимок не меняется сам.
            Assert.That(
                beforeState.CurrentDurability,
                Is.EqualTo(capturedDurability));

            presenter.RefreshPresentation();

            bool viewFoundAfter =
                bastionView.TryGetModuleView(
                    beforeState.ModuleId,
                    out ModuleView afterView);

            Assert.That(viewFoundAfter, Is.True);

            // Существующий GameObject не пересоздан.
            Assert.That(
                afterView,
                Is.SameAs(beforeView));

            // Но он получил новый снимок.
            Assert.That(
                afterView.State,
                Is.Not.SameAs(beforeState));

            Assert.That(
                afterView.State.CurrentDurability,
                Is.EqualTo(
                    capturedDurability - 1));

            Assert.That(
                presenter.CurrentState,
                Is.SameAs(bastionView.State));

            yield return null;
        }

        [UnityTest]
        public IEnumerator PrototypeSceneCreatesPassageViews()
        {
            BastionPresenter presenter =
                Object.FindAnyObjectByType<
                    BastionPresenter>();

            BastionView bastionView =
                Object.FindAnyObjectByType<
                    BastionView>();

            Assert.That(
                presenter,
                Is.Not.Null);

            Assert.That(
                bastionView,
                Is.Not.Null);

            Assert.That(
                presenter.CurrentState,
                Is.Not.Null);

            Assert.That(
                presenter.CurrentState.PassageCount,
                Is.GreaterThan(0));

            Assert.That(
                bastionView.PassageViews.Count,
                Is.EqualTo(
                    presenter.CurrentState.PassageCount));

            var layout = bastionView.GetComponent<BastionGridLayout>();
            Assert.That(layout, Is.Not.Null);
            foreach (var type in new[] { ModulePassageType.Ladder, ModulePassageType.Stairway })
                Assert.That(presenter.CurrentState.Passages.Any(p => p.Type == type), Is.True);
            Assert.That(presenter.CurrentState.Passages.Any(p => p.Type == ModulePassageType.Elevator), Is.False);

            foreach (
                PassageView passageView
                in bastionView.PassageViews)
            {
                Assert.That(
                    passageView,
                    Is.Not.Null);

                Assert.That(
                    passageView.IsBound,
                    Is.True);

                Assert.That(
                    passageView.State,
                    Is.Not.Null);

                bool stateFound =
                    presenter.CurrentState.TryGetPassage(
                        passageView.PassageId,
                        out PassagePresentationState
                            passageState);

                Assert.That(
                    stateFound,
                    Is.True);

                Assert.That(
                    passageView.State,
                    Is.SameAs(
                        passageState));

                // Check the instantiated prefab's actual rendered extent, not
                // merely its transform scale (the source sprite is not unit-sized).
                SpriteRenderer renderer = passageView.GetComponent<SpriteRenderer>();
                Assert.That(renderer, Is.Not.Null);
                Assert.That(renderer.sprite, Is.Not.Null);
                bool openAperture = passageState.State == ModulePassageState.Open &&
                    (passageState.Type == ModulePassageType.Door || passageState.Type == ModulePassageType.Hatch);
                int verticalParts = passageState.IsVertical ? passageState.Type switch
                {
                    ModulePassageType.Ladder => 8,
                    ModulePassageType.Stairway => 10,
                    ModulePassageType.Elevator => 20,
                    _ => 0
                } : 0;
                if (verticalParts > 0)
                    Assert.That(passageState.State, Is.EqualTo(ModulePassageState.Open));

                Assert.That(renderer.enabled, Is.EqualTo(!openAperture && verticalParts == 0));
                var visible = passageView.GetComponentsInChildren<SpriteRenderer>(true)
                    .Where(part => part.enabled && part.sprite != null).ToArray();
                Assert.That(visible, Has.Length.EqualTo(verticalParts > 0 ? verticalParts : openAperture ? 2 : 1));
                Bounds renderedBounds = visible[0].bounds;
                foreach (var part in visible.Skip(1))
                    renderedBounds.Encapsulate(part.bounds);

                bool sameDeck = passageState.IsHorizontal;
                float fraction = passageState.HasConfiguredOpening
                    ? (float)(passageState.EndOffset.Value - passageState.StartOffset.Value)
                    : 0.55f;
                Vector3 expectedLocalCenter = layout.GetBoundaryCenterLocal(passageState.Boundary);
                if (passageState.HasConfiguredOpening)
                {
                    layout.GetBoundaryIntervalLocal(passageState.Boundary, passageState.StartOffset.Value,
                        passageState.EndOffset.Value, out Vector3 start, out Vector3 end);
                    expectedLocalCenter = (start + end) * 0.5f;
                }
                else if (sameDeck && passageState.Type == ModulePassageType.Door)
                {
                    expectedLocalCenter.y = layout.GetCellBottomLeftLocal(passageState.Boundary.CellA).y
                        + layout.DeckHeight * fraction * 0.5f;
                }

                float localWidth = sameDeck ? 0.22f : layout.CellWidth * fraction;
                float localHeight = sameDeck ? layout.DeckHeight * fraction : 0.22f;
                if (verticalParts > 0)
                {
                    Assert.That(passageState.HasConfiguredOpening, Is.False);
                    expectedLocalCenter.y -= layout.DeckHeight * 0.5f;
                    localHeight = layout.DeckHeight;
                    localWidth = layout.CellWidth * (passageState.Type switch
                    {
                        ModulePassageType.Ladder => 0.20f,
                        ModulePassageType.Stairway => 0.65f,
                        ModulePassageType.Elevator => 1f,
                        _ => throw new InvalidOperationException("Unexpected vertical glyph type.")
                    });
                }

                Vector3 expectedWorldCenter = layout.transform.TransformPoint(expectedLocalCenter);
                Vector3 layoutScale = layout.transform.lossyScale;
                float expectedWidth = localWidth * Mathf.Abs(layoutScale.x);
                float expectedHeight = localHeight * Mathf.Abs(layoutScale.y);
                Assert.That(renderedBounds.center.x, Is.EqualTo(expectedWorldCenter.x).Within(0.001f));
                Assert.That(renderedBounds.center.y, Is.EqualTo(expectedWorldCenter.y).Within(0.001f));
                Assert.That(renderedBounds.size.x, Is.EqualTo(expectedWidth).Within(0.001f));
                Assert.That(renderedBounds.size.y, Is.EqualTo(expectedHeight).Within(0.001f));
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator PresenterRefreshesExistingPassageView()
        {
            BastionPrototypeBootstrap bootstrap =
                Object.FindAnyObjectByType<
                    BastionPrototypeBootstrap>();

            BastionPresenter presenter =
                Object.FindAnyObjectByType<
                    BastionPresenter>();

            BastionView bastionView =
                Object.FindAnyObjectByType<
                    BastionView>();

            Assert.That(bootstrap, Is.Not.Null);
            Assert.That(presenter, Is.Not.Null);
            Assert.That(bastionView, Is.Not.Null);

            PassagePresentationState beforeState =
                presenter.CurrentState.Passages.First(p => p.Type == ModulePassageType.Door &&
                    p.HasConfiguredOpening);

            bool viewFoundBefore =
                bastionView.TryGetPassageView(
                    beforeState.PassageId,
                    out PassageView beforeView);

            Assert.That(
                viewFoundBefore,
                Is.True);

            ModulePassage modelPassage =
                bootstrap.Bastion.Passages.First(
                    passage =>
                        passage.Id ==
                        beforeState.PassageId);

            var body = beforeView.GetComponent<SpriteRenderer>();
            Assert.That(beforeState.State, Is.EqualTo(ModulePassageState.Open));
            Assert.That(body.enabled, Is.False);
            var openParts = beforeView.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(part => part != body && part.enabled).ToArray();
            Assert.That(openParts, Has.Length.EqualTo(2));

            ModulePassageState newState = ModulePassageState.Closed;
            modelPassage.SetState(newState);

            // Старый снимок не меняется самостоятельно.
            Assert.That(
                beforeState.State,
                Is.Not.EqualTo(
                    newState));

            presenter.RefreshPresentation();

            bool viewFoundAfter =
                bastionView.TryGetPassageView(
                    beforeState.PassageId,
                    out PassageView afterView);

            Assert.That(
                viewFoundAfter,
                Is.True);

            // GameObject не пересоздан.
            Assert.That(
                afterView,
                Is.SameAs(
                    beforeView));

            // Но новый снимок получен.
            Assert.That(
                afterView.State,
                Is.Not.SameAs(
                    beforeState));

            Assert.That(
                afterView.State.State,
                Is.EqualTo(
                    newState));

            Assert.That(body.enabled, Is.True);
            Assert.That(openParts.All(part => !part.enabled), Is.True);

            modelPassage.SetState(ModulePassageState.Open);
            presenter.RefreshPresentation();
            Assert.That(bastionView.TryGetPassageView(beforeState.PassageId, out var reopened), Is.True);
            Assert.That(reopened, Is.SameAs(beforeView));
            Assert.That(reopened.State.State, Is.EqualTo(ModulePassageState.Open));
            Assert.That(body.enabled, Is.False);
            CollectionAssert.AreEqual(openParts, reopened.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(part => part != body && part.enabled).ToArray());
            Assert.That(reopened.GetComponentsInChildren<SpriteRenderer>(true), Has.Length.EqualTo(3));

            yield return null;
        }

        [UnityTest]
        public IEnumerator TechnicalBrigadeRepresentativesShareResourcesAndReleaseThemOnClear()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var brigades = view.BrigadeViews.ToArray();
            Assert.That(brigades.Length, Is.GreaterThan(1));

            var sprite = brigades[0].GetComponent<SpriteRenderer>().sprite;
            Assert.That(sprite, Is.Not.Null);
            Assert.That(sprite.name, Is.EqualTo("Runtime Brigade Representative"));
            Assert.That(sprite.rect.size, Is.EqualTo(new Vector2(40f, 64f)));
            Assert.That(sprite.pixelsPerUnit, Is.EqualTo(64f));
            var texture = sprite.texture;
            Assert.That(texture.filterMode, Is.EqualTo(FilterMode.Point));
            Assert.That(texture.GetPixel(0, 0).a, Is.Zero);
            Assert.That(texture.GetPixel(20, 53).a, Is.EqualTo(1f)); // helmet
            Assert.That(texture.GetPixel(20, 10).a, Is.Zero);       // gap between legs

            foreach (var brigade in brigades)
            {
                Assert.That(brigade.GetComponentsInChildren<SpriteRenderer>(true).Length, Is.EqualTo(1));
                var renderer = brigade.GetComponent<SpriteRenderer>();
                Assert.That(renderer.enabled, Is.True);
                Assert.That(renderer.sprite, Is.SameAs(sprite));
                Assert.That(renderer.sortingOrder, Is.EqualTo(30));
                Assert.That(brigade.GetComponentsInChildren<Collider2D>(true), Is.Empty);
                Assert.That(brigade.GetComponentsInChildren<Collider>(true), Is.Empty);
                Assert.That(brigade.transform.localScale.x, Is.EqualTo(brigade.transform.localScale.y));
            }

            // All module sizes and slot counts use one deck-relative height.
            var layout = view.GetComponent<BastionGridLayout>();
            foreach (var brigade in brigades)
            {
                float height = brigade.GetComponent<SpriteRenderer>().sprite.bounds.size.y *
                    brigade.transform.localScale.y;
                Assert.That(height, Is.EqualTo(layout.DeckHeight * 0.385f).Within(0.001f));
            }

            // Even an artificially crowded slot must not shrink a person.
            // Overlap is preferable to a physically changing sprite scale;
            // crowd presentation is a separate task, not a capacity check.
            var sample = brigades[0];
            Vector3 scaleBefore = sample.transform.localScale;
            Vector3 slotBefore = sample.SlotCenterLocal;
            sample.ApplyState(sample.State, sample.ModuleState, 0, 128);
            Assert.That(sample.transform.localScale, Is.EqualTo(scaleBefore));
            Assert.That(sample.SlotCenterLocal, Is.Not.EqualTo(slotBefore));

            var states = presenter.CurrentState.Brigades.ToArray();
            presenter.RefreshPresentation();
            CollectionAssert.AreEquivalent(brigades, view.BrigadeViews);
            foreach (var brigade in view.BrigadeViews)
            {
                Assert.That(brigade.GetComponent<SpriteRenderer>().sprite, Is.SameAs(sprite));
                var original = states.Single(item => item.BrigadeId == brigade.BrigadeId);
                Assert.That(brigade.State.CurrentPersonnel, Is.EqualTo(original.CurrentPersonnel));
                Assert.That(brigade.State.CurrentModuleId, Is.EqualTo(original.CurrentModuleId));
            }

            view.Clear();
            Assert.That(view.BrigadeViews, Is.Empty);
            // The component destruction and its shared runtime resource
            // destruction may occur on successive frames.
            yield return null;
            yield return null;
            Assert.That(sprite == null, Is.True);
            Assert.That(texture == null, Is.True);

            presenter.RefreshPresentation();
            Assert.That(view.BrigadeViews.Count, Is.EqualTo(brigades.Length));
            var rebuilt = view.BrigadeViews.First().GetComponent<SpriteRenderer>().sprite;
            Assert.That(rebuilt, Is.Not.Null);
            Assert.That(ReferenceEquals(sprite, rebuilt), Is.False);
            foreach (var brigade in view.BrigadeViews)
                Assert.That(brigade.GetComponent<SpriteRenderer>().sprite, Is.SameAs(rebuilt));
            yield return null;
        }

        [UnityTest]
        public IEnumerator PrototypeSceneCreatesDeployedBrigadeViews()
        {
            BastionPresenter presenter =
                Object.FindAnyObjectByType<
                    BastionPresenter>();

            BastionView bastionView =
                Object.FindAnyObjectByType<
                    BastionView>();

            Assert.That(
                presenter,
                Is.Not.Null);

            Assert.That(
                bastionView,
                Is.Not.Null);

            BrigadePresentationState[] deployedBrigades =
                presenter.CurrentState.Brigades
                    .Where(brigade =>
                        brigade.HasVisibleRepresentative)
                    .ToArray();

            Assert.That(
                deployedBrigades.Length,
                Is.GreaterThan(0));

            Assert.That(
                bastionView.BrigadeViews.Count,
                Is.EqualTo(
                    deployedBrigades.Length));

            foreach (
                BrigadePresentationState brigadeState
                in deployedBrigades)
            {
                bool viewFound =
                    bastionView.TryGetBrigadeView(
                        brigadeState.BrigadeId,
                        out BrigadeView brigadeView);

                Assert.That(
                    viewFound,
                    Is.True);

                Assert.That(
                    brigadeView,
                    Is.Not.Null);

                Assert.That(
                    brigadeView.IsBound,
                    Is.True);

                Assert.That(
                    brigadeView.State,
                    Is.SameAs(
                        brigadeState));
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator PresenterRefreshesExistingBrigadeView()
        {
            BastionPrototypeBootstrap bootstrap =
                Object.FindAnyObjectByType<
                    BastionPrototypeBootstrap>();

            BastionPresenter presenter =
                Object.FindAnyObjectByType<
                    BastionPresenter>();

            BastionView bastionView =
                Object.FindAnyObjectByType<
                    BastionView>();

            Assert.That(
                bootstrap,
                Is.Not.Null);

            Assert.That(
                presenter,
                Is.Not.Null);

            Assert.That(
                bastionView,
                Is.Not.Null);

            BrigadePresentationState beforeState =
                presenter.CurrentState.Brigades
                    .First(brigade =>
                        brigade.IsWorking);

            bool viewFoundBefore =
                bastionView.TryGetBrigadeView(
                    beforeState.BrigadeId,
                    out BrigadeView beforeView);

            Assert.That(
                viewFoundBefore,
                Is.True);

            var renderer = beforeView.GetComponent<SpriteRenderer>();
            var representative = renderer.sprite;
            var workingColor = renderer.color;

            BrigadeOperationalResult stopResult =
                bootstrap.Bastion
                    .TryStopBrigadeWork(
                        beforeState.BrigadeId);

            Assert.That(
                stopResult.IsSuccess,
                Is.True);

            // Старый снимок остаётся неизменным.
            Assert.That(
                beforeState.IsWorking,
                Is.True);

            presenter.RefreshPresentation();

            bool viewFoundAfter =
                bastionView.TryGetBrigadeView(
                    beforeState.BrigadeId,
                    out BrigadeView afterView);

            Assert.That(
                viewFoundAfter,
                Is.True);

            // Тот же Unity-объект.
            Assert.That(
                afterView,
                Is.SameAs(
                    beforeView));

            // Но снимок уже новый.
            Assert.That(
                afterView.State,
                Is.Not.SameAs(
                    beforeState));

            Assert.That(
                afterView.State.IsWorking,
                Is.False);
            Assert.That(afterView.GetComponent<SpriteRenderer>(), Is.SameAs(renderer));
            Assert.That(renderer.sprite, Is.SameAs(representative));
            Assert.That(renderer.color, Is.EqualTo(workingColor));
            Assert.That(afterView.VisualActivity, Is.EqualTo(BrigadeVisualActivity.Waiting));

            yield return null;
        }

        [UnityTest]
        public IEnumerator RosterKeepsRealInjuriesAndUnavailableBrigadesWithoutTintingOrInventingRepresentatives()
        {
            yield return PresentationTestWait.Localization();
            var bootstrap = Object.FindAnyObjectByType<BastionPrototypeBootstrap>();
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var planning = Object.FindAnyObjectByType<PrototypeMovePlanningController>();
            var brigade = bootstrap.Bastion.Brigades.Single(item => item.Number == 2);
            var initial = planning.CaptureBrigadeRoster().Single(item => item.State.BrigadeId == brigade.Id);
            Assert.That(initial.CanSelect, Is.True);
            Assert.That(initial.Activity, Is.EqualTo(BrigadeVisualActivity.Waiting));
            Assert.That(initial.State.CurrentPersonnel, Is.EqualTo(4));
            Assert.That(initial.State.MaximumUsefulPersonnel, Is.EqualTo(6));
            Assert.That(initial.State.VacantPersonnelSlots, Is.EqualTo(2), "Understrength is not a casualty history.");
            Assert.That(initial.State.HealthyPersonnel, Is.EqualTo(4));
            Assert.That(view.TryGetBrigadeView(brigade.Id, out var original), Is.True);
            var renderer = original.GetComponent<SpriteRenderer>();
            var tint = renderer.color;
            var sprite = renderer.sprite;
            var scale = original.transform.localScale;

            brigade.ApplyWounds(1, 1);
            Assert.That(brigade.ApplyCasualties(1), Is.EqualTo(1));
            presenter.RefreshPresentation();

            var injured = planning.CaptureBrigadeRoster().Single(item => item.State.BrigadeId == brigade.Id);
            Assert.That(injured.State.CurrentPersonnel, Is.EqualTo(3));
            Assert.That(injured.State.LightlyWoundedPersonnel, Is.EqualTo(1));
            Assert.That(injured.State.SeverelyWoundedPersonnel, Is.EqualTo(1));
            Assert.That(injured.State.HealthyPersonnel, Is.EqualTo(1));
            Assert.That(injured.State.WorkCapablePersonnel, Is.EqualTo(2));
            Assert.That(injured.State.VacantPersonnelSlots, Is.EqualTo(3));
            Assert.That(injured.CanSelect, Is.True);
            Assert.That(initial.State.CurrentPersonnel, Is.EqualTo(4));
            Assert.That(initial.State.LightlyWoundedPersonnel + initial.State.SeverelyWoundedPersonnel, Is.Zero);
            Assert.That(view.TryGetBrigadeView(brigade.Id, out var same), Is.True);
            Assert.That(same, Is.SameAs(original));
            Assert.That(renderer.color, Is.EqualTo(tint));
            Assert.That(renderer.sprite, Is.SameAs(sprite));
            Assert.That(original.transform.localScale, Is.EqualTo(scale));

            string language = PresentationTestWait.CaptureLanguage();
            try
            {
                Assert.That(BastionTexts.TrySetLanguage("ru"), Is.True);
                Assert.That(injured.PersonnelLabel, Is.EqualTo("Состав: 3/6"));
                Assert.That(injured.InjuryLabel, Is.EqualTo("Здоровы: 1; лёгкие: 1; тяжёлые: 1"));
                Assert.That(BastionTexts.TrySetLanguage("en"), Is.True);
                Assert.That(injured.PersonnelLabel, Is.EqualTo("Crew: 3/6"));
                Assert.That(injured.InjuryLabel, Is.EqualTo("Healthy: 1; light wounds: 1; severe: 1"));
            }
            finally
            {
                PresentationTestWait.RestoreLanguage(language);
            }

            // Registered but not deployed: show the record without a fabricated body.
            var offDeck = new Brigade(99, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bootstrap.Bastion.TryAddBrigade(offDeck), Is.True);
            presenter.RefreshPresentation();
            var outside = planning.CaptureBrigadeRoster().Single(item => item.State.BrigadeId == offDeck.Id);
            Assert.That(outside.Activity, Is.EqualTo(BrigadeVisualActivity.NotInInterior));
            Assert.That(outside.CanSelect, Is.False);
            Assert.That(view.TryGetBrigadeView(offDeck.Id, out _), Is.False);
            var input = Object.FindAnyObjectByType<PrototypeBrigadeSelectionInput>();
            Assert.That(input.TrySetRosterHover(offDeck.Id), Is.False);
            Assert.That(input.TrySetRosterHover(brigade.Id), Is.True);

            // No live personnel are drawn, but the registered brigade is still
            // displayed as unavailable and its previous immutable row is unchanged.
            Assert.That(brigade.ApplyCasualties(brigade.CurrentPersonnel), Is.EqualTo(3));
            presenter.RefreshPresentation();
            var unavailable = planning.CaptureBrigadeRoster().Single(item => item.State.BrigadeId == brigade.Id);
            Assert.That(unavailable.State.CurrentPersonnel, Is.Zero);
            Assert.That(unavailable.State.HealthyPersonnel, Is.Zero);
            Assert.That(unavailable.State.LightlyWoundedPersonnel + unavailable.State.SeverelyWoundedPersonnel, Is.Zero);
            Assert.That(unavailable.Activity, Is.EqualTo(BrigadeVisualActivity.Unavailable));
            Assert.That(unavailable.CanSelect, Is.False);
            Assert.That(planning.CanSelectBrigade(brigade.Id), Is.False);
            Assert.That(view.TryGetBrigadeView(brigade.Id, out _), Is.False);
            Assert.That(input.RosterHoveredBrigadeId, Is.Null);
            Assert.That(input.CaptureBrigadeHighlights(UnityEngine.Camera.main)
                .Any(item => item.BrigadeId == brigade.Id), Is.False);
            Assert.That(original.gameObject.activeSelf, Is.False);
            Assert.That(PrototypeBrigadeSelectionInput.GetScreenRect(UnityEngine.Camera.main, original), Is.Null);
            Assert.That(injured.State.CurrentPersonnel, Is.EqualTo(3));
            Assert.That(injured.State.SeverelyWoundedPersonnel, Is.EqualTo(1));
            yield return null;
        }

        [UnityTest]
        public IEnumerator PrototypeRouteControllerShowsReachableRoute()
        {
            PrototypeRouteController routeController =
                Object.FindAnyObjectByType<
                    PrototypeRouteController>();

            RouteView routeView =
                Object.FindAnyObjectByType<
                    RouteView>();

            BastionPresenter presenter =
                Object.FindAnyObjectByType<
                    BastionPresenter>();

            Assert.That(
                routeController,
                Is.Not.Null);

            Assert.That(
                routeView,
                Is.Not.Null);

            Assert.That(
                presenter,
                Is.Not.Null);

            // Даём Start() контроллера выполнить
            // построение технического маршрута.
            yield return null;

            Assert.That(
                routeController.CurrentBrigadeId.HasValue,
                Is.True);

            Assert.That(
                routeController.CurrentRoute,
                Is.Not.Null);

            Assert.That(
                routeController.CurrentRoute.IsSuccess,
                Is.True);

            Assert.That(
                routeController.CurrentRoute.StepCount,
                Is.GreaterThan(0));

            Assert.That(
                routeView.State,
                Is.SameAs(
                    routeController.CurrentRoute));

            Assert.That(
                routeView.IsSuccessfulRoute,
                Is.True);

            Assert.That(
                routeView.RenderedPointCount,
                Is.EqualTo(
                    routeController.CurrentRoute.StepCount * 2 + 1 +
                    routeController.CurrentRoute.Steps.Count(step => step.LadderSection != null)));

            bool brigadeFound =
                presenter.CurrentState.TryGetBrigade(
                    routeController
                        .CurrentBrigadeId.Value,
                    out BrigadePresentationState
                        brigadeState);

            Assert.That(
                brigadeFound,
                Is.True);

            Assert.That(
                brigadeState.CurrentModuleId,
                Is.EqualTo(
                    routeController.CurrentRoute
                        .SourceModuleId));
        }

        [UnityTest]
        public IEnumerator PrototypeSceneInitializesTurnSession()
        {
            BastionPrototypeBootstrap bootstrap = Object.FindAnyObjectByType<BastionPrototypeBootstrap>();

            Assert.That(bootstrap, Is.Not.Null);
            Assert.That(bootstrap.Bastion, Is.Not.Null);
            Assert.That(bootstrap.TurnSession, Is.Not.Null);

            BastionTurnSession session = bootstrap.TurnSession;

            Assert.That(session.Bastion, Is.SameAs(bootstrap.Bastion));

            Assert.That(session.Cycle.Stage, Is.EqualTo(TurnStage.Planning));

            Assert.That(session.Cycle.TurnNumber, Is.EqualTo(1));

            Assert.That(session.Draft.ParticipantCount, Is.EqualTo(bootstrap.Bastion.BrigadeCount));

            Assert.That(session.ConfirmedPlan, Is.Null);

            yield return null;
        }

        [UnityTest]
        public IEnumerator ExampleMoveUsesPlanningAndAnimatesAcrossRealFrames()
        {
            var bootstrap = Object.FindAnyObjectByType<BastionPrototypeBootstrap>();
            var planning = Object.FindAnyObjectByType<PrototypeMovePlanningController>();
            var selection = Object.FindAnyObjectByType<ModuleSelectionController>();
            var routes = Object.FindAnyObjectByType<PrototypeRouteController>();
            var view = Object.FindAnyObjectByType<BastionView>();

            Assert.That(planning.TrySelectExampleMove(), Is.True);
            Assert.That(bootstrap.TurnSession.Draft.OrderCount, Is.Zero);
            Assert.That(planning.SelectedActionPhase, Is.EqualTo(1));
            Assert.That(routes.CurrentRoute.StepCount, Is.EqualTo(1));
            Guid brigadeId = planning.SelectedBrigadeId.Value;
            Guid targetId = selection.SelectedState.ModuleId;
            Assert.That(view.TryGetBrigadeView(brigadeId, out var mover), Is.True);
            Vector3 origin = mover.SlotCenterLocal;
            Vector3 scale = mover.transform.localScale;
            var renderer = mover.GetComponent<SpriteRenderer>();
            var waitingColor = renderer.color;
            Assert.That(mover.VisualActivity, Is.EqualTo(BrigadeVisualActivity.Waiting));
            Assert.That(mover.IsAnimatingMovement, Is.False);
            Assert.That(planning.TryPlanSelectedMove().IsSuccess, Is.True);
            Assert.That(planning.TrySelectExampleMove(), Is.False);
            Assert.That(bootstrap.TurnSession.Draft.OrderCount, Is.EqualTo(1));
            Assert.That(planning.ConfirmCurrentPlan().IsSuccess, Is.True);
            Assert.That(mover.IsAnimatingMovement, Is.False);
            Assert.That(mover.VisualActivity, Is.EqualTo(BrigadeVisualActivity.Waiting));
            Assert.That(renderer.color, Is.EqualTo(waitingColor));

            Assert.That(planning.ResolveActivePhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mover.State.CurrentModuleId, Is.EqualTo(targetId));
            Assert.That(mover.IsAnimatingMovement, Is.True);
            Assert.That(mover.VisualActivity, Is.EqualTo(BrigadeVisualActivity.Moving));
            Assert.That(renderer.color, Is.EqualTo(waitingColor),
                "Actual movement is visible through position, not a status tint.");
            var movingRow = planning.CaptureBrigadeRoster().Single(item => item.State.BrigadeId == brigadeId);
            Assert.That(movingRow.Activity, Is.EqualTo(BrigadeVisualActivity.Moving));
            Assert.That(movingRow.CanSelect, Is.False, "The roster remains read-only during resolution.");
            var hintInput = Object.FindAnyObjectByType<PrototypeBrigadeSelectionInput>();
            Object.FindAnyObjectByType<PrototypeCameraController>().FitBastionToScreen();
            Assert.That(hintInput.TrySetRosterHover(brigadeId), Is.True);
            var inResolution = hintInput.CaptureBrigadeHighlights(UnityEngine.Camera.main).Single();
            Assert.That(inResolution.BrigadeId, Is.EqualTo(brigadeId));
            Assert.That(inResolution.IsHovered, Is.True);
            Assert.That(inResolution.IsSelected, Is.False);
            Assert.That(hintInput.TrySetRosterHover(null), Is.True);
            Assert.That(mover.transform.localPosition, Is.EqualTo(origin));
            Assert.That(mover.transform.localScale, Is.EqualTo(scale));
            Vector3 destination = mover.SlotCenterLocal;

            // Unlike the deterministic interpolation test, let Update advance
            // this movement over actual rendered frames without manually ticking it.
            bool observedIntermediate = false;
            float deadline = Time.realtimeSinceStartup + mover.MovementAnimationDuration + 8f;
            while (mover.IsAnimatingMovement && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                Vector3 position = mover.transform.localPosition;
                if (Vector3.Distance(position, origin) > 0.001f &&
                    Vector3.Distance(position, destination) > 0.001f)
                    observedIntermediate = true;
                Assert.That(mover.transform.localScale, Is.EqualTo(scale));
            }

            Assert.That(observedIntermediate, Is.True, "Movement must be visible over real frames.");
            Assert.That(mover.IsAnimatingMovement, Is.False);
            Assert.That(mover.VisualActivity, Is.EqualTo(BrigadeVisualActivity.Waiting));
            Assert.That(renderer.color, Is.EqualTo(waitingColor));
            Assert.That(planning.CaptureBrigadeRoster().Single(item => item.State.BrigadeId == brigadeId).Activity,
                Is.EqualTo(BrigadeVisualActivity.Waiting));
            Assert.That(mover.transform.localPosition, Is.EqualTo(destination));
            Assert.That(bootstrap.Bastion.TryGetBrigadeLocation(brigadeId, out var module), Is.True);
            Assert.That(module.Id, Is.EqualTo(targetId));
        }

        [UnityTest]
        public IEnumerator CommittedEmptyCompartmentRouteKeepsOneVisibleBrigadeAcrossDoorLadderAndCorridor()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var layout = view.GetComponent<BastionGridLayout>();
            var cells = new[]
            {
                new GridPosition(0, 0), new GridPosition(1, 0), new GridPosition(2, 0),
                new GridPosition(2, 1), new GridPosition(1, 2), new GridPosition(2, 2),
                new GridPosition(3, 2), new GridPosition(4, 2)
            };
            var bastion = new Bastion("empty compartment playback", 5, 3, new BastionHullMask(5, 3, cells));
            var room = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var sourceResult = bastion.TryInstallModule(room, cells[0]);
            var targetResult = bastion.TryInstallModule(room, cells[7]);
            Assert.That(sourceResult.IsSuccess && targetResult.IsSuccess, Is.True);
            var shaftDefinition = new ModuleDefinition("test.empty-playback", "test.empty-playback.name",
                ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(1, 3),
                1, 1, 100, 60, 25, 0, 0, 0, new CrewRequirement(0, 0, 0), null);
            var shaftResult = bastion.TryInstallModule(shaftDefinition, cells[2]);
            Assert.That(shaftResult.IsSuccess, Is.True);
            var shaft = shaftResult.Module;
            Assert.That(bastion.TryInstallCompartmentDoor(cells[0], cells[1],
                ModulePassageTraversalMode.Bidirectional, out var door), Is.True);
            Assert.That(bastion.TryInstallCompartmentDoor(cells[6], cells[7],
                ModulePassageTraversalMode.Bidirectional, out var finalDoor), Is.True);
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, sourceResult.Module.Id).IsSuccess, Is.True);

            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            presenter.Initialize(bastion);
            view.SetCargoShaftCutaway(true);
            Assert.That(view.TryGetBrigadeView(brigade.Id, out var mover), Is.True);
            var renderer = mover.GetComponent<SpriteRenderer>();
            var scale = mover.transform.localScale;
            Vector3 fromFeet = mover.FloorSlotLocal;
            var result = session.TryPlanTraversalRoute(brigade.Id,
                BrigadeTraversalPosition.InModule(targetResult.Module.Id), 1);
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.TraversalRoutePlan.TotalStepCount, Is.EqualTo(5));

            void ResolveStep()
            {
                var oldFeet = mover.FloorSlotLocal;
                var phase = session.ResolveCurrentPhase();
                Assert.That(phase.CommittedOrderCount, Is.EqualTo(1));
                presenter.PresentResolvedPhase(phase, session.ConfirmedPlan);
                Assert.That(view.TryGetBrigadeView(brigade.Id, out var same), Is.True);
                Assert.That(same, Is.SameAs(mover));
                Assert.That(view.BrigadeViews.Count, Is.EqualTo(1));
                Assert.That(mover.IsBound, Is.True);
                Assert.That(mover.IsAnimatingMovement, Is.True);
                Assert.That(Vector3.Distance(mover.MovementFootPath[0], oldFeet), Is.LessThan(0.001f));
                Assert.That(Vector3.Distance(mover.MovementFootPath.Last(), mover.FloorSlotLocal), Is.LessThan(0.001f));
                Assert.That(mover.transform.localScale, Is.EqualTo(scale));
            }

            void FinishStep()
            {
                mover.AdvanceVisualMovement(mover.MovementAnimationDuration);
                Assert.That(mover.IsAnimatingMovement, Is.False);
                Assert.That(Vector3.Distance(mover.CurrentFeetLocal, mover.FloorSlotLocal), Is.LessThan(0.001f));
            }

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            ResolveStep();
            Assert.That(mover.State.EmptyCompartment, Is.EqualTo(cells[1]));
            Assert.That(mover.ModuleState, Is.Null);
            var boundaryPoint = layout.GetBoundaryCenterLocal(door.Boundary);
            boundaryPoint.y = fromFeet.y;
            CollectionAssert.AreEqual(new[] { fromFeet, boundaryPoint, mover.FloorSlotLocal }, mover.MovementFootPath);
            mover.AdvanceVisualMovement(mover.MovementAnimationDuration * 0.25f);
            var inProgress = mover.CurrentFeetLocal;
            presenter.RefreshPresentation();
            Assert.That(mover.CurrentFeetLocal, Is.EqualTo(inProgress));
            Assert.That(mover.IsAnimatingMovement, Is.True);
            FinishStep();

            ResolveStep();
            Assert.That(mover.State.LadderLanding, Is.EqualTo(
                new CargoShaftLandingAddress(shaft.Id, 1, CargoShaftSide.Left)));
            Assert.That(mover.MovementFootPath.Any(point =>
                Mathf.Abs(point.x - layout.GetBoundaryCenterLocal(new GridBoundarySegment(cells[1], cells[2])).x)
                    < 0.001f && Mathf.Abs(point.y - fromFeet.y) < 0.001f), Is.True);
            FinishStep();
            Assert.That(renderer.color.a, Is.EqualTo(0.4f).Within(0.001f));

            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            ResolveStep();
            Assert.That(mover.State.EmptyCompartment, Is.EqualTo(cells[4]));
            FinishStep();
            Assert.That(renderer.color.a, Is.EqualTo(1f).Within(0.001f));

            ResolveStep();
            Assert.That(mover.State.EmptyCompartment, Is.EqualTo(cells[6]));
            Assert.That(mover.MovementFootPath.Count, Is.EqualTo(4));
            mover.AdvanceVisualMovement(mover.MovementAnimationDuration * 0.5f);
            Assert.That(renderer.color.a, Is.EqualTo(0.4f).Within(0.001f));
            FinishStep();
            Assert.That(renderer.color.a, Is.EqualTo(1f).Within(0.001f));

            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            ResolveStep();
            FinishStep();
            Assert.That(mover.State.CurrentModuleId, Is.EqualTo(targetResult.Module.Id));
            Assert.That(mover.ModuleState.ModuleId, Is.EqualTo(targetResult.Module.Id));
            Assert.That(mover.State.EmptyCompartment, Is.Null);

            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.Zero);
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.TryPlanTraversalRoute(brigade.Id,
                BrigadeTraversalPosition.InEmptyCompartment(cells[6]), 1).IsSuccess, Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            finalDoor.SetState(ModulePassageState.Closed);
            presenter.RefreshPresentation();
            var stoppedFeet = mover.FloorSlotLocal;
            var rejected = session.ResolveCurrentPhase();
            Assert.That(rejected.CommittedOrderCount, Is.Zero);
            presenter.PresentResolvedPhase(rejected, session.ConfirmedPlan);
            Assert.That(mover.IsAnimatingMovement, Is.False);
            Assert.That(Vector3.Distance(mover.CurrentFeetLocal, stoppedFeet), Is.LessThan(0.001f));
            Assert.That(mover.State.CurrentModuleId, Is.EqualTo(targetResult.Module.Id));
            yield return null;
        }

        [UnityTest]
        public IEnumerator CommittedLegacyElevatorStepMovesFullCellPlatformWithBrigade()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var layout = view.GetComponent<BastionGridLayout>();
            var bastion = new Bastion("lift-playback", 2, 2);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var lower = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            var upper = bastion.TryInstallModule(definition, new GridPosition(0, 1));
            Assert.That(lower.IsSuccess && upper.IsSuccess, Is.True);
            var installed = bastion.TryInstallPassage(lower.Module.Id, upper.Module.Id,
                new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(0, 1)),
                ModulePassageType.Elevator, ModulePassageTraversalMode.Bidirectional);
            Assert.That(installed.IsSuccess, Is.True);
            installed.Passage.SetState(ModulePassageState.Open);

            var brigade = new Brigade(number: 1, type: BrigadeType.Recruit,
                currentPersonnel: 3, maximumPersonnel: 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, lower.Module.Id).IsSuccess, Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog());
            presenter.Initialize(bastion);
            Assert.That(view.TryGetBrigadeView(brigade.Id, out var mover), Is.True);
            Assert.That(view.TryGetPassageView(installed.Passage.Id, out var elevator), Is.True);
            Assert.That(bastion.PassageCount, Is.EqualTo(1));
            Assert.That(view.PassageViews.Count, Is.EqualTo(1));
            var elevatorBody = elevator.GetComponent<SpriteRenderer>();
            var background = elevator.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(part => part.enabled && part.sortingOrder < elevatorBody.sortingOrder).ToArray();
            Assert.That(background, Has.Length.EqualTo(16));
            Assert.That(background.All(part => part.sortingOrder < mover.GetComponent<SpriteRenderer>().sortingOrder), Is.True);
            Assert.That(elevator.transform.Find("ElevatorPlaybackPlatform"), Is.Null);

            Assert.That(session.TryPlanRoute(brigade.Id, upper.Module.Id, 1).IsSuccess, Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(elevator.transform.Find("ElevatorPlaybackPlatform"), Is.Null);
            var phase = session.ResolveCurrentPhase();
            Assert.That(phase.CommittedOrderCount, Is.EqualTo(1));
            presenter.PresentResolvedPhase(phase, session.ConfirmedPlan);
            Assert.That(mover.IsAnimatingMovement, Is.True);
            var platform = elevator.transform.Find("ElevatorPlaybackPlatform").GetComponent<SpriteRenderer>();
            Assert.That(platform.enabled, Is.True);
            Assert.That(background.All(part => part.enabled && part.sortingOrder < platform.sortingOrder), Is.True);
            mover.AdvanceVisualMovement(mover.MovementAnimationDuration * 0.5f);
            Assert.That(platform.bounds.size.x,
                Is.EqualTo(layout.CellWidth * Mathf.Abs(layout.transform.lossyScale.x)).Within(0.001f));
            Vector3 feet = layout.transform.TransformPoint(mover.CurrentFeetLocal);
            Assert.That(platform.bounds.max.y, Is.EqualTo(feet.y).Within(0.001f));
            Assert.That(mover.CurrentFeetLocal.y, Is.EqualTo(layout.DeckHeight * 0.5f).Within(0.001f));
            mover.AdvanceVisualMovement(mover.MovementAnimationDuration);
            Assert.That(platform.enabled, Is.False);
            Assert.That(mover.VisualDeck, Is.EqualTo(1));
            Assert.That(mover.transform.localPosition, Is.EqualTo(mover.SlotCenterLocal));

            presenter.RefreshPresentation();
            Assert.That(platform.enabled, Is.False);
            Assert.That(background.All(part => part.enabled), Is.True);
            Assert.That(bastion.PassageCount, Is.EqualTo(1));
            Assert.That(mover.CurrentFeetLocal.y, Is.EqualTo(layout.DeckHeight).Within(0.001f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator BrigadeRosterHoverAndOptionalSelectionHintsDoNotChangeCommandsOrSprites()
        {
            var bootstrap = Object.FindAnyObjectByType<BastionPrototypeBootstrap>();
            var planning = Object.FindAnyObjectByType<PrototypeMovePlanningController>();
            var input = Object.FindAnyObjectByType<PrototypeBrigadeSelectionInput>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var routes = Object.FindAnyObjectByType<PrototypeRouteController>();
            var camera = UnityEngine.Camera.main;
            Object.FindAnyObjectByType<PrototypeCameraController>().FitBastionToScreen();
            var mover = view.BrigadeViews.Single(item => item.State.Number == 2);
            var other = view.BrigadeViews.Single(item => item.State.Number == 3);
            Rect moverBounds = PrototypeBrigadeSelectionInput.GetScreenRect(camera, mover).Value;
            Rect otherBounds = PrototypeBrigadeSelectionInput.GetScreenRect(camera, other).Value;
            var colors = view.BrigadeViews.ToDictionary(item => item.BrigadeId,
                item => item.GetComponent<SpriteRenderer>().color);

            Assert.That(input.BrigadeHighlightsEnabled, Is.True);
            Assert.That(input.TrySelectAtScreenPoint(camera, moverBounds.center), Is.True);
            Assert.That(input.TrySetRosterHover(null), Is.True);
            Assert.That(input.CaptureBrigadeHighlights(camera).Single().BrigadeId, Is.EqualTo(mover.BrigadeId));
            var targetBefore = planning.CommandTargetPosition;
            var routeBefore = routes.CurrentRoute;
            var draftBefore = bootstrap.TurnSession.Draft.OrderCount;

            // Hovering another row never changes selection or command previews.
            Assert.That(input.TrySetRosterHover(other.BrigadeId), Is.True);
            var hints = input.CaptureBrigadeHighlights(camera);
            Assert.That(hints.Count, Is.EqualTo(2));
            Assert.That(hints.Single(item => item.BrigadeId == mover.BrigadeId).IsSelected, Is.True);
            var hovered = hints.Single(item => item.BrigadeId == other.BrigadeId);
            Assert.That(hovered.IsHovered, Is.True);
            Assert.That(hovered.IsSelected, Is.False);
            Assert.That(hovered.ScreenBounds, Is.EqualTo(otherBounds));
            CollectionAssert.AreEqual(new[] { mover.BrigadeId }, planning.SelectedBrigadeIds);

            Assert.That(input.TrySetRosterHover(mover.BrigadeId), Is.True);
            var combined = input.CaptureBrigadeHighlights(camera).Single();
            Assert.That(combined.IsHovered && combined.IsSelected, Is.True);
            Assert.That(input.TrySetRosterHover(null), Is.True);
            Assert.That(input.CaptureBrigadeHighlights(camera).Single().IsHovered, Is.False);
            Assert.That(planning.CommandTargetPosition, Is.EqualTo(targetBefore));
            Assert.That(ReferenceEquals(routes.CurrentRoute, routeBefore), Is.True);
            Assert.That(bootstrap.TurnSession.Draft.OrderCount, Is.EqualTo(draftBefore));

            Assert.That(input.TrySetRosterHover(other.BrigadeId), Is.True);
            input.SetBrigadeHighlightsEnabled(false);
            Assert.That(input.CaptureBrigadeHighlights(camera), Is.Empty);
            Assert.That(input.RosterHoveredBrigadeId, Is.Null);
            Assert.That(input.TrySetRosterHover(other.BrigadeId), Is.False);
            CollectionAssert.AreEqual(new[] { mover.BrigadeId }, planning.SelectedBrigadeIds);
            Assert.That(planning.CommandTargetPosition, Is.EqualTo(targetBefore));
            Assert.That(ReferenceEquals(routes.CurrentRoute, routeBefore), Is.True);

            // Turning off presentation aids does not turn off LMB or multi-selection.
            Assert.That(input.TrySelectAtScreenPoint(camera, otherBounds.center), Is.True);
            CollectionAssert.AreEqual(new[] { other.BrigadeId }, planning.SelectedBrigadeIds);
            Assert.That(planning.SelectBrigades(new[] { mover.BrigadeId, other.BrigadeId }), Is.True);
            Assert.That(input.CaptureBrigadeHighlights(camera), Is.Empty);
            input.SetBrigadeHighlightsEnabled(true);
            Assert.That(input.RosterHoveredBrigadeId, Is.Null);
            var group = input.CaptureBrigadeHighlights(camera);
            CollectionAssert.AreEquivalent(new[] { mover.BrigadeId, other.BrigadeId },
                group.Select(item => item.BrigadeId));
            Assert.That(group.All(item => item.IsSelected && !item.IsHovered), Is.True);

            Assert.That(input.TrySetRosterHover(Guid.NewGuid()), Is.False);
            Assert.That(input.RosterHoveredBrigadeId, Is.Null);
            Assert.That(planning.SelectBrigades(Array.Empty<Guid>()), Is.True);
            Assert.That(input.CaptureBrigadeHighlights(camera), Is.Empty);
            Assert.That(bootstrap.TurnSession.Draft.OrderCount, Is.EqualTo(draftBefore));
            foreach (var brigade in view.BrigadeViews)
                Assert.That(brigade.GetComponent<SpriteRenderer>().color, Is.EqualTo(colors[brigade.BrigadeId]));
            yield return null;
        }

        [UnityTest]
        public IEnumerator BrigadeScreenSelectionAndGroupPlanningUseExistingPhaseCommands()
        {
            var bootstrap = Object.FindAnyObjectByType<BastionPrototypeBootstrap>();
            var planning = Object.FindAnyObjectByType<PrototypeMovePlanningController>();
            var input = Object.FindAnyObjectByType<PrototypeBrigadeSelectionInput>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var routes = Object.FindAnyObjectByType<PrototypeRouteController>();
            var selection = Object.FindAnyObjectByType<ModuleSelectionController>();
            var camera = UnityEngine.Camera.main;
            Object.FindAnyObjectByType<PrototypeCameraController>().FitBastionToScreen();
            var representatives = view.BrigadeViews.OrderBy(item => item.State.Number).ToArray();
            Assert.That(representatives.Length, Is.GreaterThanOrEqualTo(2));
            Assert.That(input, Is.Not.Null);

            var mover = representatives.Single(item => item.State.Number == 2);
            var moverRect = PrototypeBrigadeSelectionInput.GetScreenRect(camera, mover);
            Assert.That(moverRect.HasValue, Is.True);
            Assert.That(input.TrySelectAtScreenPoint(camera, moverRect.Value.center), Is.True);
            CollectionAssert.AreEqual(new[] { mover.BrigadeId }, planning.SelectedBrigadeIds);
            Assert.That(bootstrap.TurnSession.Draft.OrderCount, Is.Zero);

            var rects = representatives.Select(item =>
                PrototypeBrigadeSelectionInput.GetScreenRect(camera, item).Value).ToArray();
            var frame = Rect.MinMaxRect(rects.Min(rect => rect.xMin) - 1f, rects.Min(rect => rect.yMin) - 1f,
                rects.Max(rect => rect.xMax) + 1f, rects.Max(rect => rect.yMax) + 1f);
            Assert.That(input.SelectInScreenRect(camera, frame), Is.True);
            CollectionAssert.AreEqual(representatives.Select(item => item.BrigadeId).ToArray(),
                planning.SelectedBrigadeIds);
            Assert.That(routes.CurrentRoute, Is.Null, "Group selection must not show a single brigade's route.");
            Assert.That(bootstrap.TurnSession.Draft.OrderCount, Is.Zero);
            Assert.That(planning.SelectBrigades(new[] { Guid.NewGuid() }), Is.False);
            Assert.That(planning.SelectedBrigadeIds.Count, Is.EqualTo(representatives.Length));

            // The same manual route as existing prototype fixtures, with a second
            // independently evaluated brigade. The mover is submitted first.
            var other = representatives.First(item => item.BrigadeId != mover.BrigadeId);
            Assert.That(planning.SelectBrigades(new[] { mover.BrigadeId, other.BrigadeId, mover.BrigadeId }), Is.True);
            Assert.That(planning.SelectedBrigadeIds.Count, Is.EqualTo(2));
            Guid sourceId = mover.ModuleState.ModuleId;
            var neighbor = bootstrap.Bastion.Passages.First(p => p.State == ModulePassageState.Open &&
                p.ConnectsModule(sourceId)).GetOtherModuleId(sourceId);
            Assert.That(view.TryGetModuleView(neighbor, out var target), Is.True);
            selection.Select(target);
            Assert.That(planning.SelectActionPhase(1), Is.True);
            var before = bootstrap.TurnSession.Draft.OrderCount;
            var results = planning.TryPlanSelectedMoves();
            Assert.That(results.Count, Is.EqualTo(2));
            Assert.That(results[0].BrigadeId, Is.EqualTo(mover.BrigadeId));
            Assert.That(results[1].BrigadeId, Is.EqualTo(other.BrigadeId));
            Assert.That(results[0].Result.IsSuccess, Is.True);
            Assert.That(bootstrap.TurnSession.Draft.OrderCount, Is.GreaterThan(before));
            Assert.That(planning.GroupMoveResults.Count, Is.EqualTo(2));
            Assert.That(bootstrap.Bastion.TryGetBrigadeLocation(mover.BrigadeId, out var location), Is.True);
            Assert.That(location.Id, Is.EqualTo(sourceId), "Planning must not move any brigade immediately.");

            Assert.That(input.SelectInScreenRect(camera, new Rect(-1000f, -1000f, 1f, 1f)), Is.True);
            Assert.That(planning.SelectedBrigadeIds, Is.Empty);
            Assert.That(planning.SelectedBrigadeId, Is.Null);
            Assert.That(planning.GroupMoveResults, Is.Empty);
            yield return null;
        }

        [UnityTest]
        public IEnumerator EmptyCompartmentContextPreviewsAndCommitsOnlyRealHullCells()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var planning = Object.FindAnyObjectByType<PrototypeMovePlanningController>();
            var input = Object.FindAnyObjectByType<PrototypeBrigadeSelectionInput>();
            var timeline = Object.FindAnyObjectByType<TurnPlanView>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var routeView = Object.FindAnyObjectByType<RouteView>();
            var selection = Object.FindAnyObjectByType<ModuleSelectionController>();
            var layout = view.GetComponent<BastionGridLayout>();
            var camera = UnityEngine.Camera.main;
            var first = new GridPosition(1, 0);
            var target = new GridPosition(2, 0);
            var hole = new GridPosition(3, 0);
            var isolated = new GridPosition(4, 0);
            var origin = new GridPosition(0, 0);
            var bastion = new Bastion("empty cell input", 5, 1,
                new BastionHullMask(5, 1, new[] { origin, first, target, isolated }));
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var source = bastion.TryInstallModule(definition, origin).Module;
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, source.Id).IsSuccess, Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);

            selection.ClearSelection();
            presenter.Initialize(bastion);
            planning.Initialize(session, selection, timeline, presenter);
            Object.FindAnyObjectByType<PrototypeCameraController>().FitBastionToScreen();

            Vector2 Point(GridPosition cell) => camera.WorldToScreenPoint(layout.GetCellCenterWorld(cell));
            Assert.That(input.TryHandleRightClick(camera, Point(hole), 1f), Is.False);
            Assert.That(input.ContextTargetPosition, Is.Null);
            Assert.That(selection.CommandTargetPosition, Is.Null);
            Assert.That(input.TryHandleRightClick(camera, Point(target), 2f), Is.True);
            Assert.That(input.ContextTargetCompartment, Is.EqualTo(target));
            Assert.That(input.ContextTargetId, Is.Null);
            Assert.That(selection.CommandTargetState, Is.Null);
            Assert.That(input.TryPlanContextMove(), Is.False, "No selected brigade.");
            Assert.That(session.Draft.OrderCount, Is.Zero);

            Assert.That(view.TryGetBrigadeView(brigade.Id, out var mover), Is.True);
            Assert.That(input.TrySelectAtScreenPoint(camera,
                PrototypeBrigadeSelectionInput.GetScreenRect(camera, mover).Value.center), Is.True);

            Assert.That(input.TryHandleRightClick(camera, Point(isolated), 3f), Is.True);
            Assert.That(planning.TraversalRoutePreview, Is.Null);
            Assert.That(routeView.HasAddressedRoute, Is.False);
            Assert.That(input.TryHandleRightClick(camera, Point(isolated), 3.1f), Is.True);
            Assert.That(planning.GroupMoveResults.Single().Result.IsSuccess, Is.False);
            Assert.That(session.Draft.OrderCount, Is.Zero);

            Assert.That(input.TryHandleRightClick(camera, Point(first), 4f), Is.True);
            Assert.That(planning.TraversalRoutePreview.PhaseCount, Is.EqualTo(1));
            Assert.That(input.TryHandleRightClick(camera, Point(target), 4.1f), Is.True);
            Assert.That(input.ContextTargetCompartment, Is.EqualTo(target));
            Assert.That(session.Draft.OrderCount, Is.Zero, "A different cell is not a double click.");
            Assert.That(planning.TraversalRoutePreview.Target.EmptyCompartment, Is.EqualTo(target));
            Assert.That(planning.TraversalRoutePreview.PhaseCount, Is.EqualTo(2));
            Assert.That(routeView.HasAddressedRoute, Is.True);
            Assert.That(routeView.RenderedPointCount, Is.GreaterThanOrEqualTo(3));
            Assert.That(Vector3.Distance(routeView.GetRenderedPoint(routeView.RenderedPointCount - 1),
                routeView.transform.InverseTransformPoint(layout.GetCellCenterWorld(target))), Is.LessThan(0.001f));
            Assert.That(view.ModuleViews.Count, Is.EqualTo(1));

            // The context button, not the initial click, submits the route.
            Assert.That(input.TryPlanContextMove(), Is.True);
            Assert.That(input.TryPlanContextMove(), Is.False);
            Assert.That(input.ContextTargetPosition, Is.Null);
            Assert.That(session.Draft.OrderCount, Is.EqualTo(2));
            Assert.That(session.Draft.Orders.All(order => order is MoveBrigadeThroughCompartmentOrder), Is.True);
            for (int i = 0; i < 2; i++)
            {
                var entry = timeline.State.Phases[i].Entries.Single();
                Assert.That(entry.Kind, Is.EqualTo(TurnPlanEntryKind.Move));
                Assert.That(entry.TargetIsEmptyCompartment, Is.True);
                Assert.That(entry.TargetModuleNameKey, Is.Null);
                Assert.That(entry.TargetX, Is.EqualTo(i + 1));
                Assert.That(entry.TargetDeck, Is.Zero);
            }
            Assert.That(mover.State.CurrentModuleId, Is.EqualTo(source.Id));
            Assert.That(planning.ConfirmCurrentPlan().IsSuccess, Is.True);
            Assert.That(planning.ResolveActivePhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mover.State.EmptyCompartment, Is.EqualTo(first));
            Assert.That(routeView.HasAddressedRoute, Is.False);
            Assert.That(planning.ResolveActivePhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mover.State.EmptyCompartment, Is.EqualTo(target));
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out _), Is.False);

            yield return PresentationTestWait.Localization();
            string previous = PresentationTestWait.CaptureLanguage();
            try
            {
                foreach (string code in new[] { "ru", "en" })
                {
                    Assert.That(BastionTexts.TrySetLanguage(code), Is.True);
                    string name = code == "ru" ? "Пустой отсек" : "Empty compartment";
                    Assert.That(planning.CommandTargetLabel, Does.Contain(name));
                    Assert.That(timeline.Journal.Last().GetLocalizedEntries().Single(), Does.Contain(name));
                    Assert.That(timeline.Journal.Last().GetLocalizedEntries().Single(),
                        Does.Contain(BastionTexts.Ui(UiTextKeys.JournalLocation, name, target.X, target.Deck)));
                }
            }
            finally
            {
                PresentationTestWait.RestoreLanguage(previous);
            }

            Assert.That(planning.StartNextTurn().IsSuccess, Is.True);
            Assert.That(selection.CommandTargetPosition, Is.Null);
            mover.AdvanceVisualMovement(mover.MovementAnimationDuration);
            Assert.That(input.TrySelectAtScreenPoint(camera,
                PrototypeBrigadeSelectionInput.GetScreenRect(camera, mover).Value.center), Is.True);
            Assert.That(planning.SelectedBrigadeId, Is.EqualTo(brigade.Id));
        }

        [UnityTest]
        public IEnumerator EmptyCompartmentDoubleRightClickPlansGroupAndRejectsRetiredCellTarget()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var planning = Object.FindAnyObjectByType<PrototypeMovePlanningController>();
            var input = Object.FindAnyObjectByType<PrototypeBrigadeSelectionInput>();
            var timeline = Object.FindAnyObjectByType<TurnPlanView>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var selection = Object.FindAnyObjectByType<ModuleSelectionController>();
            var layout = view.GetComponent<BastionGridLayout>();
            var camera = UnityEngine.Camera.main;
            var bastion = new Bastion("group empty target", 3, 1);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var source = bastion.TryInstallModule(definition, new GridPosition(0, 0)).Module;
            var target = new GridPosition(1, 0);
            var replacedCell = new GridPosition(2, 0);
            var brigades = new[] { new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0),
                new Brigade(2, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0) };
            foreach (var brigade in brigades)
            {
                Assert.That(bastion.TryAddBrigade(brigade), Is.True);
                Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, source.Id).IsSuccess, Is.True);
            }
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);
            selection.ClearSelection();
            presenter.Initialize(bastion);
            planning.Initialize(session, selection, timeline, presenter);
            Object.FindAnyObjectByType<PrototypeCameraController>().FitBastionToScreen();
            Assert.That(planning.SelectBrigades(brigades.Select(brigade => brigade.Id)), Is.True);

            Vector2 Point(GridPosition cell) => camera.WorldToScreenPoint(layout.GetCellCenterWorld(cell));
            Assert.That(input.TryHandleRightClick(camera, Point(replacedCell), 1f), Is.True);
            Assert.That(input.ContextTargetCompartment, Is.EqualTo(replacedCell));
            var installed = bastion.TryInstallModule(definition, replacedCell);
            Assert.That(installed.IsSuccess, Is.True);
            presenter.RefreshPresentation();
            Assert.That(selection.CommandTargetPosition, Is.Null);
            Assert.That(input.TryPlanContextMove(), Is.False);
            Assert.That(session.Draft.OrderCount, Is.Zero);

            Assert.That(input.TryHandleRightClick(camera, Point(replacedCell), 1.1f), Is.True);
            Assert.That(input.ContextTargetId, Is.EqualTo(installed.Module.Id));
            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(input.TryHandleRightClick(camera, Point(target), 2f), Is.True);
            Assert.That(input.ContextTargetCompartment, Is.EqualTo(target));
            Assert.That(input.TryHandleRightClick(camera, Point(target), 2.1f), Is.True);
            Assert.That(input.ContextTargetPosition, Is.Null);
            Assert.That(planning.GroupMoveResults.Count, Is.EqualTo(2));
            Assert.That(planning.GroupMoveResults.All(entry => entry.Result.IsSuccess), Is.True);
            Assert.That(session.Draft.OrderCount, Is.EqualTo(2));
            Assert.That(input.TryHandleRightClick(camera, Point(target), 2.2f), Is.True);
            Assert.That(session.Draft.OrderCount, Is.EqualTo(2), "A third click is a new menu.");
            Assert.That(planning.ConfirmCurrentPlan().IsSuccess, Is.True);
            Assert.That(planning.ResolveActivePhase().CommittedOrderCount, Is.EqualTo(2));
            foreach (var brigade in brigades)
            {
                Assert.That(bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var actual), Is.True);
                Assert.That(actual.EmptyCompartment, Is.EqualTo(target));
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator RightClickPlansThroughStandardDoorsWithoutExplicitPassages()
        {
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var planning = Object.FindAnyObjectByType<PrototypeMovePlanningController>();
            var input = Object.FindAnyObjectByType<PrototypeBrigadeSelectionInput>();
            var timeline = Object.FindAnyObjectByType<TurnPlanView>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var selection = Object.FindAnyObjectByType<ModuleSelectionController>();
            var layout = view.GetComponent<BastionGridLayout>();
            var camera = UnityEngine.Camera.main;
            var bastion = new Bastion("standard door input", 3, 1);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var source = bastion.TryInstallModule(definition, new GridPosition(0, 0)).Module;
            var target = bastion.TryInstallModule(definition, new GridPosition(2, 0)).Module;
            var brigade = new Brigade(1, BrigadeType.Recruit, 3, 3, experience: 20, morale: 80, fatigue: 0);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, source.Id).IsSuccess, Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 2);

            selection.ClearSelection();
            presenter.Initialize(bastion);
            planning.Initialize(session, selection, timeline, presenter);
            Object.FindAnyObjectByType<PrototypeCameraController>().FitBastionToScreen();
            Assert.That(view.TryGetModuleView(target.Id, out var targetView), Is.True);
            Vector2 point = camera.WorldToScreenPoint(layout.GetModuleCenterWorld(
                targetView.State.Position, targetView.State.Size));
            Assert.That(planning.SelectBrigade(brigade.Id), Is.True);
            Assert.That(input.TryHandleRightClick(camera, point, 1f), Is.True);
            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(planning.TraversalRoutePreview, Is.Not.Null);
            Assert.That(planning.TraversalRoutePreview.PhaseCount, Is.EqualTo(2));
            Assert.That(input.TryHandleRightClick(camera, point, 1.1f), Is.True);
            Assert.That(planning.GroupMoveResults.Single().Result.IsSuccess, Is.True);
            Assert.That(session.Draft.OrderCount, Is.EqualTo(2));
            Assert.That(planning.ConfirmCurrentPlan().IsSuccess, Is.True);
            Assert.That(planning.ResolveActivePhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(view.TryGetBrigadeView(brigade.Id, out var mover), Is.True);
            Assert.That(mover.State.EmptyCompartment, Is.EqualTo(new GridPosition(1, 0)));
            Assert.That(planning.ResolveActivePhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(view.TryGetBrigadeView(brigade.Id, out var arrived), Is.True);
            Assert.That(arrived, Is.SameAs(mover));
            Assert.That(arrived.State.CurrentModuleId, Is.EqualTo(target.Id));
            yield return null;
        }

        [UnityTest]
        public IEnumerator RightClickMenuAndDoubleClickPlanGroupWithoutLeftClickTargets()
        {
            var bootstrap = Object.FindAnyObjectByType<BastionPrototypeBootstrap>();
            var planning = Object.FindAnyObjectByType<PrototypeMovePlanningController>();
            var input = Object.FindAnyObjectByType<PrototypeBrigadeSelectionInput>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var selection = Object.FindAnyObjectByType<ModuleSelectionController>();
            var layout = view.GetComponent<BastionGridLayout>();
            var camera = UnityEngine.Camera.main;
            Object.FindAnyObjectByType<PrototypeCameraController>().FitBastionToScreen();

            var mover = view.BrigadeViews.Single(item => item.State.Number == 2);
            var other = view.BrigadeViews.First(item => item.BrigadeId != mover.BrigadeId);
            Guid sourceId = mover.ModuleState.ModuleId;
            Assert.That(view.TryGetModuleView(sourceId, out var source), Is.True);
            var neighborId = bootstrap.Bastion.Passages.First(p => p.State == ModulePassageState.Open &&
                p.ConnectsModule(sourceId)).GetOtherModuleId(sourceId);
            Assert.That(view.TryGetModuleView(neighborId, out var target), Is.True);

            Vector2 Point(ModuleView module) => camera.WorldToScreenPoint(
                layout.GetModuleCenterWorld(module.State.Position, module.State.Size));
            Vector2 targetPoint = Point(target);
            Vector2 sourcePoint = Point(source);
            int initialOrders = bootstrap.TurnSession.Draft.OrderCount;
            selection.ClearSelection();
            Assert.That(planning.SelectBrigades(Array.Empty<Guid>()), Is.True);

            // Menu without selected brigades cannot submit an order.
            Assert.That(input.TryHandleRightClick(camera, targetPoint, 1f), Is.True);
            Assert.That(input.ContextTargetId, Is.EqualTo(target.ModuleId));
            Assert.That(input.TryPlanContextMove(), Is.False);
            Assert.That(bootstrap.TurnSession.Draft.OrderCount, Is.EqualTo(initialOrders));
            selection.ClearSelection();

            Assert.That(planning.SelectBrigades(new[] { mover.BrigadeId, other.BrigadeId }), Is.True);
            source.OnPointerClick(new PointerEventData(EventSystem.current)
                { button = PointerEventData.InputButton.Left });
            Assert.That(selection.SelectedView, Is.SameAs(source), "Left click may inspect a module.");
            Assert.That(selection.CommandTargetState, Is.Null, "Left click must not set a movement destination.");

            Assert.That(input.TryHandleRightClick(camera, targetPoint, 10f), Is.True);
            Assert.That(input.ContextTargetId, Is.EqualTo(target.ModuleId));
            Assert.That(selection.CommandTargetState.ModuleId, Is.EqualTo(target.ModuleId));
            Assert.That(bootstrap.TurnSession.Draft.OrderCount, Is.EqualTo(initialOrders));
            source.OnPointerClick(new PointerEventData(EventSystem.current)
                { button = PointerEventData.InputButton.Left });
            Assert.That(selection.SelectedView, Is.SameAs(source));
            Assert.That(selection.CommandTargetState.ModuleId, Is.EqualTo(target.ModuleId));

            // A different module and a late second click each open a menu,
            // rather than accidentally submitting a double click.
            Assert.That(input.TryHandleRightClick(camera, sourcePoint, 10.1f), Is.True);
            Assert.That(input.ContextTargetId, Is.EqualTo(sourceId));
            Assert.That(input.TryHandleRightClick(camera, targetPoint, 10.2f), Is.True);
            Assert.That(input.TryHandleRightClick(camera, targetPoint, 10.7f), Is.True);
            Assert.That(input.ContextTargetId, Is.EqualTo(target.ModuleId));
            Assert.That(bootstrap.TurnSession.Draft.OrderCount, Is.EqualTo(initialOrders));

            Assert.That(input.TryHandleRightClick(camera, targetPoint, 10.85f), Is.True);
            Assert.That(input.ContextTargetId, Is.Null);
            Assert.That(planning.GroupMoveResults.Count, Is.EqualTo(2));
            Assert.That(planning.GroupMoveResults[0].BrigadeId, Is.EqualTo(mover.BrigadeId));
            Assert.That(planning.GroupMoveResults[0].Result.IsSuccess, Is.True);
            Assert.That(planning.GroupMoveResults[1].BrigadeId, Is.EqualTo(other.BrigadeId));
            Assert.That(bootstrap.TurnSession.Draft.OrderCount, Is.GreaterThan(initialOrders));
            int plannedOrders = bootstrap.TurnSession.Draft.OrderCount;
            Assert.That(bootstrap.Bastion.TryGetBrigadeLocation(mover.BrigadeId, out var location), Is.True);
            Assert.That(location.Id, Is.EqualTo(sourceId), "Movement is resolved by the phase, not by input.");

            // A third click starts a fresh menu, not a second order.
            Assert.That(input.TryHandleRightClick(camera, targetPoint, 10.9f), Is.True);
            Assert.That(input.ContextTargetId, Is.EqualTo(target.ModuleId));
            Assert.That(bootstrap.TurnSession.Draft.OrderCount, Is.EqualTo(plannedOrders));
            input.CloseContextMenu();
            yield return null;
        }

        [UnityTest]
        public IEnumerator ContextMenuMoveUsesTheSameAuthoritativePlanningPath()
        {
            var bootstrap = Object.FindAnyObjectByType<BastionPrototypeBootstrap>();
            var planning = Object.FindAnyObjectByType<PrototypeMovePlanningController>();
            var input = Object.FindAnyObjectByType<PrototypeBrigadeSelectionInput>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var layout = view.GetComponent<BastionGridLayout>();
            var camera = UnityEngine.Camera.main;
            Object.FindAnyObjectByType<PrototypeCameraController>().FitBastionToScreen();

            var mover = view.BrigadeViews.Single(item => item.State.Number == 2);
            Guid sourceId = mover.ModuleState.ModuleId;
            var neighborId = bootstrap.Bastion.Passages.First(p => p.State == ModulePassageState.Open &&
                p.ConnectsModule(sourceId)).GetOtherModuleId(sourceId);
            Assert.That(view.TryGetModuleView(neighborId, out var target), Is.True);
            Vector2 targetPoint = camera.WorldToScreenPoint(layout.GetModuleCenterWorld(
                target.State.Position, target.State.Size));

            Assert.That(planning.SelectBrigade(mover.BrigadeId), Is.True);
            int initialOrders = bootstrap.TurnSession.Draft.OrderCount;
            Assert.That(input.TryHandleRightClick(camera, targetPoint, 1f), Is.True);
            Assert.That(bootstrap.TurnSession.Draft.OrderCount, Is.EqualTo(initialOrders));
            Assert.That(input.TryPlanContextMove(), Is.True);
            Assert.That(input.ContextTargetId, Is.Null);
            Assert.That(planning.GroupMoveResults.Single().Result.IsSuccess, Is.True);
            Assert.That(bootstrap.TurnSession.Draft.OrderCount, Is.GreaterThan(initialOrders));
            Assert.That(input.TryPlanContextMove(), Is.False, "A consumed menu cannot repeat an order.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator CameraFitCentersBastionLeftOfPlanningPanel()
        {
            var controller = Object.FindAnyObjectByType<PrototypeCameraController>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var layout = view.GetComponent<BastionGridLayout>();
            var camera = UnityEngine.Camera.main;
            var center = layout.transform.TransformPoint(new Vector3(
                layout.LocalOrigin.x + view.State.Width * layout.CellWidth * 0.5f,
                layout.LocalOrigin.y + view.State.DeckCount * layout.DeckHeight * 0.5f, 0f));

            controller.FitBastionToScreen();
            float expectedX = (1f - controller.ReservedRightFraction) * 0.5f;
            Assert.That(camera.WorldToViewportPoint(center).x, Is.EqualTo(expectedX).Within(0.001f));
            AssertCameraFitContainsHullAndTracks(camera, view, layout, controller.ReservedRightFraction);
            // Reproduce a narrow editor window regardless of the actual test
            // runner's resolution. Fit must grow beyond the manual zoom limit.
            try
            {
                camera.aspect = 0.5f;
                controller.FitBastionToScreen();
                Assert.That(camera.WorldToViewportPoint(center).x, Is.EqualTo(expectedX).Within(0.001f));
                AssertCameraFitContainsHullAndTracks(camera, view, layout, controller.ReservedRightFraction);
            }
            finally
            {
                camera.ResetAspect();
                controller.FitBastionToScreen();
            }
            yield return null;
            Assert.That(camera.WorldToViewportPoint(center).x, Is.EqualTo(expectedX).Within(0.001f));
            // Free inspection must not immediately clamp a manually panned camera.
            camera.transform.position += new Vector3(40f, 20f, 0f);
            Vector3 inspectedPosition = camera.transform.position;
            yield return null;
            Assert.That(camera.transform.position, Is.EqualTo(inspectedPosition));
            controller.FitBastionToScreen();
            Assert.That(camera.WorldToViewportPoint(center).x, Is.EqualTo(expectedX).Within(0.001f));
        }

        private static void AssertCameraFitContainsHullAndTracks(UnityEngine.Camera camera,
            BastionView view, BastionGridLayout layout, float reservedRightFraction)
        {
            void AssertRectangle(Vector3 min, Vector3 max)
            {
                foreach (var point in new[] { min, max, new Vector3(min.x, max.y, min.z),
                    new Vector3(max.x, min.y, min.z) })
                {
                    var viewport = camera.WorldToViewportPoint(layout.transform.TransformPoint(point));
                    Assert.That(viewport.x, Is.InRange(0f, 1f - reservedRightFraction));
                    Assert.That(viewport.y, Is.InRange(0f, 1f));
                }
            }

            var origin = new Vector3(layout.LocalOrigin.x, layout.LocalOrigin.y, 0f);
            AssertRectangle(origin, origin + new Vector3(view.State.Width * layout.CellWidth,
                view.State.DeckCount * layout.DeckHeight, 0f));
            foreach (var track in view.State.ExteriorAttachments.Where(item =>
                item.Kind == BastionExteriorAttachmentKind.TrackedRunningGear))
            {
                layout.GetAttachmentBoundsLocal(track.ContactBounds[0], out var min, out var max);
                AssertRectangle(min, max);
            }
        }

        [UnityTest]
        public IEnumerator ResolvedBrigadeMovementFollowsCommittedPassageAndKeepsAuthoritativeSlot()
        {
            var bootstrap = Object.FindAnyObjectByType<BastionPrototypeBootstrap>();
            var planning = Object.FindAnyObjectByType<PrototypeMovePlanningController>();
            var routes = Object.FindAnyObjectByType<PrototypeRouteController>();
            var selection = Object.FindAnyObjectByType<ModuleSelectionController>();
            var view = Object.FindAnyObjectByType<BastionView>();
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var layout = view.GetComponent<BastionGridLayout>();
            yield return null;

            Assert.That(planning.TrySelectExampleMove(), Is.True);
            Assert.That(routes.CurrentRoute.IsSuccess, Is.True);
            Assert.That(routes.CurrentRoute.StepCount, Is.EqualTo(1));
            Guid brigadeId = routes.CurrentBrigadeId.Value;
            Guid targetId = routes.CurrentRoute.Steps[0].ToModuleId;
            Assert.That(view.TryGetBrigadeView(brigadeId, out var mover), Is.True);
            Assert.That(view.TryGetModuleView(targetId, out var target), Is.True);
            Vector3 origin = mover.SlotCenterLocal;
            Vector3 originFeet = mover.FloorSlotLocal;
            Assert.That(mover.IsAnimatingMovement, Is.False);
            Assert.That(planning.SelectBrigade(brigadeId), Is.True);
            Assert.That(planning.SelectActionPhase(1), Is.True);
            selection.Select(target);
            Assert.That(planning.TryPlanSelectedMove().IsSuccess, Is.True);
            Assert.That(mover.transform.localPosition, Is.EqualTo(origin));
            Assert.That(planning.ConfirmCurrentPlan().IsSuccess, Is.True);
            Assert.That(mover.IsAnimatingMovement, Is.False);
            Assert.That(mover.transform.localPosition, Is.EqualTo(origin));

            var plan = bootstrap.TurnSession.ConfirmedPlan;
            var order = plan.Orders.OfType<MoveBrigadeOrder>().Single(o => o.BrigadeId == brigadeId);
            Assert.That(presenter.CurrentState.TryGetPassage(order.PassageId, out var passage), Is.True);
            Assert.That(passage.Type, Is.EqualTo(ModulePassageType.Door));
            Vector3 waypoint = layout.GetBoundaryCenterLocal(passage.Boundary);
            waypoint.y = originFeet.y;

            var result = planning.ResolveActivePhase();
            Assert.That(result.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(view.TryGetBrigadeView(brigadeId, out var moved), Is.True);
            Assert.That(moved, Is.SameAs(mover));
            Assert.That(bootstrap.Bastion.TryGetBrigadeLocation(brigadeId, out var module), Is.True);
            Assert.That(module.Id, Is.EqualTo(targetId));
            Assert.That(moved.State.CurrentModuleId, Is.EqualTo(targetId));
            Assert.That(moved.IsAnimatingMovement, Is.True);
            Assert.That(moved.transform.localPosition, Is.EqualTo(origin));

            Vector3 destination = moved.SlotCenterLocal;
            float firstLength = Vector3.Distance(originFeet, waypoint);
            float totalLength = firstLength + Vector3.Distance(waypoint, moved.FloorSlotLocal);
            Assert.That(firstLength, Is.GreaterThan(0f));
            Assert.That(totalLength, Is.GreaterThan(firstLength));
            CollectionAssert.AreEqual(new[] { originFeet, waypoint, moved.FloorSlotLocal },
                moved.MovementFootPath);
            moved.AdvanceVisualMovement(moved.MovementAnimationDuration * firstLength / totalLength);
            Assert.That(Vector3.Distance(moved.CurrentFeetLocal, waypoint), Is.LessThan(0.001f));
            Vector3 intermediate = moved.transform.localPosition;

            presenter.RefreshPresentation();
            presenter.PresentResolvedPhase(result, plan);
            Assert.That(moved.IsAnimatingMovement, Is.True);
            Assert.That(moved.transform.localPosition, Is.EqualTo(intermediate));
            moved.AdvanceVisualMovement(moved.MovementAnimationDuration);
            Assert.That(moved.IsAnimatingMovement, Is.False);
            Assert.That(moved.transform.localPosition, Is.EqualTo(destination));
            presenter.PresentResolvedPhase(result, plan);
            Assert.That(moved.IsAnimatingMovement, Is.False);
            Assert.That(moved.transform.localPosition, Is.EqualTo(destination));
        }

        [UnityTest]
        public IEnumerator PrototypeUiExecutesTurnAndStartsNextTurn()
        {
            BastionPrototypeBootstrap bootstrap =
                Object.FindAnyObjectByType<BastionPrototypeBootstrap>();

            PrototypeMovePlanningController planning =
                Object.FindAnyObjectByType<PrototypeMovePlanningController>();

            PrototypeRouteController routes =
                Object.FindAnyObjectByType<PrototypeRouteController>();

            ModuleSelectionController selection =
                Object.FindAnyObjectByType<ModuleSelectionController>();

            BastionPresenter presenter =
                Object.FindAnyObjectByType<BastionPresenter>();

            BastionView bastionView =
                Object.FindAnyObjectByType<BastionView>();

            TurnPlanView planView =
                Object.FindAnyObjectByType<TurnPlanView>();

            Assert.That(bootstrap, Is.Not.Null);
            Assert.That(planning, Is.Not.Null);
            Assert.That(routes, Is.Not.Null);
            Assert.That(selection, Is.Not.Null);
            Assert.That(presenter, Is.Not.Null);
            Assert.That(bastionView, Is.Not.Null);
            Assert.That(planView, Is.Not.Null);

            yield return null;

            Assert.That(routes.CurrentRoute.IsSuccess, Is.True);
            Assert.That(routes.CurrentRoute.StepCount, Is.GreaterThan(0));

            Guid brigadeId = routes.CurrentBrigadeId.Value;
            Guid sourceId = routes.CurrentRoute.SourceModuleId;
            Guid targetId =
                routes.CurrentRoute.Steps[0].ToModuleId;

            Assert.That(
                bastionView.TryGetModuleView(
                    targetId, out ModuleView targetView),
                Is.True);

            Assert.That(planning.SelectBrigade(brigadeId), Is.True);
            Assert.That(planning.SelectActionPhase(1), Is.True);

            selection.Select(targetView);

            RoutePlanningResult planned =
                planning.TryPlanSelectedMove();

            Assert.That(planned.IsSuccess, Is.True);

            // До подтверждения и исполнения бригада не движется.
            Assert.That(
                bootstrap.Bastion.TryGetBrigadeLocation(
                    brigadeId, out ModuleInstance beforeModule),
                Is.True);

            Assert.That(beforeModule.Id, Is.EqualTo(sourceId));

            TurnPlanningConfirmationResult confirmation =
                planning.ConfirmCurrentPlan();

            Assert.That(confirmation.IsSuccess, Is.True);

            Assert.That(bootstrap.TurnSession.Cycle.Stage,
                Is.EqualTo(TurnStage.ActionResolution));

            Assert.That(
                bootstrap.TurnSession.Cycle.CurrentActionPhase,
                Is.EqualTo(1));

            // Подтверждение само по себе не выполняет приказ.
            Assert.That(
                bootstrap.Bastion.TryGetBrigadeLocation(
                    brigadeId, out ModuleInstance confirmedModule),
                Is.True);

            Assert.That(confirmedModule.Id, Is.EqualTo(sourceId));

            BastionPresentationState previousPresentation =
                presenter.CurrentState;

            PhaseResolutionResult first =
                planning.ResolveActivePhase();

            Assert.That(first.ActionPhase, Is.EqualTo(1));
            Assert.That(first.CommittedOrderCount, Is.EqualTo(1));

            PhaseJournalPresentationState firstJournal = planView.Journal.Single();
            Assert.That(firstJournal.ActionPhase, Is.EqualTo(1));
            yield return PresentationTestWait.Localization();
            Assert.That(bootstrap.Bastion.TryGetBrigade(brigadeId, out Brigade movedBrigade), Is.True);
            string location = BastionTexts.Ui(UiTextKeys.JournalLocation,
                BastionTexts.ModuleName(targetView.State.NameLocalizationKey),
                targetView.State.Position.X, targetView.State.Position.Deck);
            string move = BastionTexts.Ui(UiTextKeys.JournalMove, movedBrigade.Number, location);
            Assert.That(firstJournal.GetLocalizedEntries(),
                Does.Contain(BastionTexts.Ui(UiTextKeys.JournalCompleted, move)));
            planning.RefreshPlanView();
            Assert.That(planning.StartNextTurn().IsSuccess, Is.False);
            Assert.That(planView.Journal.Single(), Is.SameAs(firstJournal));

            // Вот здесь перемещение действительно произошло.
            Assert.That(
                bootstrap.Bastion.TryGetBrigadeLocation(
                    brigadeId, out ModuleInstance movedModule),
                Is.True);

            Assert.That(movedModule.Id, Is.EqualTo(targetId));

            Assert.That(
                presenter.CurrentState,
                Is.Not.SameAs(previousPresentation));

            Assert.That(
                presenter.CurrentState.TryGetBrigade(
                    brigadeId, out BrigadePresentationState brigadeState),
                Is.True);

            Assert.That(
                brigadeState.CurrentModuleId,
                Is.EqualTo(targetId));

            // Старый технический маршрут больше не актуален.
            Assert.That(routes.CurrentRoute, Is.Null);

            Assert.That(
                bootstrap.TurnSession.Cycle.CurrentActionPhase,
                Is.EqualTo(2));

            PhaseResolutionResult second =
                planning.ResolveActivePhase();

            Assert.That(second.ActionPhase, Is.EqualTo(2));

            Assert.That(planView.Journal.Select(p => p.ActionPhase), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(planView.Journal.First(), Is.SameAs(firstJournal));
            Assert.That(bootstrap.TurnSession.Cycle.Stage,
                Is.EqualTo(TurnStage.TurnEnd));

            TurnTransitionResult next =
                planning.StartNextTurn();

            Assert.That(next.IsSuccess, Is.True);

            Assert.That(bootstrap.TurnSession.Cycle.TurnNumber,
                Is.EqualTo(2));

            Assert.That(bootstrap.TurnSession.Cycle.Stage,
                Is.EqualTo(TurnStage.Planning));

            Assert.That(bootstrap.TurnSession.Draft.OrderCount,
                Is.Zero);

            Assert.That(planView.State.TurnNumber,
                Is.EqualTo(2));
            Assert.That(planView.Journal, Is.Empty);

            Assert.That(planView.State.Phases[0].Entries,
                Is.Empty);

            Assert.That(planning.SelectedBrigadeId,
                Is.Null);

            // Новый ход не возвращает бригаду на прежнее место.
            Assert.That(
                bootstrap.Bastion.TryGetBrigadeLocation(
                    brigadeId, out ModuleInstance finalModule),
                Is.True);

            Assert.That(finalModule.Id, Is.EqualTo(targetId));

            yield return null;
        }
        
        [UnityTest]
        public IEnumerator PhaseJournalShowsBlockedMoveAndModuleWorkInBothLocales()
        {
            var bootstrap = Object.FindAnyObjectByType<BastionPrototypeBootstrap>();
            var planning = Object.FindAnyObjectByType<PrototypeMovePlanningController>();
            var selection = Object.FindAnyObjectByType<ModuleSelectionController>();
            var bastionView = Object.FindAnyObjectByType<BastionView>();
            var timeline = Object.FindAnyObjectByType<TurnPlanView>();
            var bastion = bootstrap.Bastion;
            // In the prototype brigade 2 is idle beside brigade 1, which works in the repair bay.
            Brigade mover = bastion.Brigades.Single(b => b.Number == 2);
            Brigade worker = bastion.Brigades.Single(b => b.Number == 1);
            Assert.That(bastion.TryGetBrigadeLocation(mover.Id, out var source), Is.True);
            Guid neighbor = bastion.Passages.First(p => p.State == ModulePassageState.Open &&
                p.ConnectsModule(source.Id)).GetOtherModuleId(source.Id);
            Assert.That(bastionView.TryGetModuleView(neighbor, out var target), Is.True);
            Assert.That(planning.SelectBrigade(mover.Id), Is.True);
            selection.Select(target);
            var route = planning.TryPlanSelectedMove();
            Assert.That(route.IsSuccess, Is.True);
            Assert.That(planning.ConfirmCurrentPlan().IsSuccess, Is.True);
            Assert.That(timeline.Journal, Is.Empty);
            Assert.That(bastion.TryGetPassage(route.RoutePlan.NextStep.PassageId, out var passage), Is.True);
            passage.SetState(ModulePassageState.Blocked);
            Assert.That(bastionView.TryGetBrigadeView(mover.Id, out var moverView), Is.True);
            Vector3 origin = moverView.SlotCenterLocal;

            var result = planning.ResolveActivePhase();
            Assert.That(result.RejectedOrderCount, Is.EqualTo(1));
            Assert.That(moverView.IsAnimatingMovement, Is.False);
            Assert.That(moverView.State.CurrentModuleId, Is.EqualTo(source.Id));
            Assert.That(moverView.transform.localPosition, Is.EqualTo(origin));
            var work = result.ModuleWorkTicks.Single(t => t.BrigadeId == worker.Id);
            var phase = timeline.Journal.Single();
            yield return PresentationTestWait.Localization();
            string original = PresentationTestWait.CaptureLanguage();
            try
            {
                foreach (string code in new[] { "ru", "en" })
                {
                    Assert.That(BastionTexts.TrySetLanguage(code), Is.True);
                    string[] lines = phase.GetLocalizedEntries().ToArray();
                    Assert.That(lines.Length, Is.EqualTo(result.OrderEntryCount + result.ModuleWorkTickCount));
                    Assert.That(lines[0], Does.Contain(code == "ru" ? "Отклонено" : "Rejected"));
                    Assert.That(lines[0], Does.Contain(code == "ru" ? "Проход заблокирован" : "Passage is blocked"));
                    Assert.That(lines[0], Does.Contain(BastionTexts.ModuleName(target.State.NameLocalizationKey)));
                    Assert.That(bastionView.TryGetModuleView(work.ModuleId, out var workplace), Is.True);
                    string location = BastionTexts.Ui(UiTextKeys.JournalLocation,
                        BastionTexts.ModuleName(workplace.State.NameLocalizationKey),
                        workplace.State.Position.X, workplace.State.Position.Deck);
                    Assert.That(lines, Does.Contain(BastionTexts.Ui(UiTextKeys.JournalWork,
                        worker.Number, location, work.WorkingPersonnel)));
                }
            }
            finally
            {
                PresentationTestWait.RestoreLanguage(original);
            }
        }

        [UnityTest]
        public IEnumerator PlannedRouteMovesBrigadeAcrossTwoTurns()
        {
            var bootstrap = Object.FindAnyObjectByType<BastionPrototypeBootstrap>();
            var planning = Object.FindAnyObjectByType<PrototypeMovePlanningController>();
            var routes = Object.FindAnyObjectByType<PrototypeRouteController>();
            var selection = Object.FindAnyObjectByType<ModuleSelectionController>();
            var bastionView = Object.FindAnyObjectByType<BastionView>();
            var routeView = Object.FindAnyObjectByType<RouteView>();
            var timeline = Object.FindAnyObjectByType<TurnPlanView>();

            Assert.That(routes.ShowLongestReachableBrigadeRoute(), Is.True);
            Assert.That(routes.CurrentRoute.StepCount, Is.GreaterThanOrEqualTo(2));
            Guid brigadeId = routes.CurrentBrigadeId.Value;
            Guid targetId = routes.CurrentRoute.Steps[1].ToModuleId;
            Assert.That(bastionView.TryGetModuleView(targetId, out ModuleView targetView),
                Is.True);

            Assert.That(planning.SelectBrigade(brigadeId), Is.True);
            int startPhase = bootstrap.TurnSession.Cycle.ActionPhaseCount;
            Assert.That(planning.SelectActionPhase(startPhase), Is.True);
            selection.Select(targetView);

            RoutePresentationState preview = routes.CurrentRoute;
            Assert.That(preview.StepCount, Is.EqualTo(2));

            RoutePlanningResult result = planning.TryPlanSelectedMove();
            Assert.That(result.IsSuccess, Is.True, result.FailureReason.ToString());
            Assert.That(routeView.State.ModuleIds, Is.EqualTo(preview.ModuleIds));
            Assert.That(routeView.RenderedPointCount, Is.EqualTo(1 + 2 * preview.StepCount + preview.Steps.Count(step => step.LadderSection != null)));
            Assert.That(timeline.State.Phases.Last().Entries.Single().BrigadeId,
                Is.EqualTo(brigadeId));

            Assert.That(planning.ConfirmCurrentPlan().IsSuccess, Is.True);
            for (int phase = 1; phase < startPhase; phase++)
            {
                Assert.That(planning.ResolveActivePhase().CommittedOrderCount, Is.Zero);
            }

            Assert.That(bastionView.TryGetBrigadeView(brigadeId, out var mover), Is.True);
            var layout = bastionView.GetComponent<BastionGridLayout>();
            var presenter = Object.FindAnyObjectByType<BastionPresenter>();
            var source = mover.ModuleState;
            Vector3 sourceFeet = mover.FloorSlotLocal;

            Assert.That(planning.ResolveActivePhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(bootstrap.Bastion.TryGetBrigadeLocation(brigadeId, out var midway),
                Is.True);
            Assert.That(midway.Id, Is.EqualTo(preview.Steps[0].ToModuleId));
            Assert.That(presenter.CurrentState.TryGetPassage(preview.Steps[0].PassageId, out var firstPassage), Is.True);
            bool firstCanAnimate = BrigadeFloorPath.TryBuild(layout, source, mover.ModuleState,
                firstPassage, sourceFeet, mover.FloorSlotLocal, out _);
            Assert.That(mover.IsAnimatingMovement, Is.EqualTo(firstCanAnimate));
            Vector3 midwaySlot = mover.SlotCenterLocal;
            Vector3 midwayFeet = mover.FloorSlotLocal;
            var midwayModule = mover.ModuleState;

            Assert.That(planning.StartNextTurn().IsSuccess, Is.True);
            Assert.That(timeline.State.Phases[0].Entries.Single().BrigadeId,
                Is.EqualTo(brigadeId));
            Assert.That(planning.ConfirmCurrentPlan().IsSuccess, Is.True);
            Assert.That(planning.ResolveActivePhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(bootstrap.Bastion.TryGetBrigadeLocation(brigadeId, out var destination),
                Is.True);
            Assert.That(destination.Id, Is.EqualTo(targetId));
            Assert.That(result.RoutePlan.IsCompleted, Is.True);
            // The second move has committed before any first animation elapsed.
            Assert.That(presenter.CurrentState.TryGetPassage(preview.Steps[1].PassageId, out var secondPassage), Is.True);
            bool secondCanAnimate = BrigadeFloorPath.TryBuild(layout, midwayModule, mover.ModuleState,
                secondPassage, midwayFeet, mover.FloorSlotLocal, out _);
            Assert.That(mover.IsAnimatingMovement, Is.EqualTo(secondCanAnimate));
            if (secondCanAnimate)
                Assert.That(mover.transform.localPosition, Is.EqualTo(midwaySlot));
            mover.AdvanceVisualMovement(mover.MovementAnimationDuration);
            Assert.That(mover.IsAnimatingMovement, Is.False);
            Assert.That(mover.transform.localPosition, Is.EqualTo(mover.SlotCenterLocal));

            yield return null;
        }

        [UnityTest]
        public IEnumerator PrototypeUiCanCompleteTurnWithoutOrders()
        {
            BastionPrototypeBootstrap bootstrap =
                Object.FindAnyObjectByType<BastionPrototypeBootstrap>();

            PrototypeMovePlanningController planning =
                Object.FindAnyObjectByType<PrototypeMovePlanningController>();

            Assert.That(bootstrap, Is.Not.Null);
            Assert.That(planning, Is.Not.Null);

            Assert.That(bootstrap.TurnSession.Draft.OrderCount,
                Is.Zero);

            Assert.That(
                planning.ConfirmCurrentPlan().IsSuccess,
                Is.True);

            int phaseCount =
                bootstrap.TurnSession.Cycle.ActionPhaseCount;

            for (int phase = 1; phase <= phaseCount; phase++)
            {
                PhaseResolutionResult result =
                    planning.ResolveActivePhase();

                Assert.That(result.ActionPhase,
                    Is.EqualTo(phase));
            }

            Assert.That(bootstrap.TurnSession.Cycle.Stage,
                Is.EqualTo(TurnStage.TurnEnd));

            Assert.That(planning.StartNextTurn().IsSuccess,
                Is.True);

            Assert.That(bootstrap.TurnSession.Cycle.TurnNumber,
                Is.EqualTo(2));

            Assert.That(bootstrap.TurnSession.Cycle.Stage,
                Is.EqualTo(TurnStage.Planning));

            yield return null;
        }

        [UnityTest]
        public IEnumerator PrototypeBrigadesHaveReachableModules()
        {
            BastionPrototypeBootstrap bootstrap =
                Object.FindAnyObjectByType<BastionPrototypeBootstrap>();

            Assert.That(bootstrap, Is.Not.Null);

            foreach (Brigade brigade in bootstrap.Bastion.Brigades)
            {
                Assert.That(
                    bootstrap.Bastion.TryGetBrigadeLocation(
                        brigade.Id,
                        out ModuleInstance source),
                    Is.True);

                bool hasReachableModule =
                    bootstrap.Bastion.Modules.Any(module =>
                        module.Id != source.Id &&
                        bootstrap.Bastion.FindModuleRoute(
                            source.Id,
                            module.Id).IsSuccess);

                Assert.That(
                    hasReachableModule,
                    Is.True,
                    $"Brigade #{brigade.Number} has no reachable modules.");
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator SelectingBrigadeAndTargetPreviewsMultiStepRoute()
        {
            BastionPrototypeBootstrap bootstrap = Object.FindAnyObjectByType<BastionPrototypeBootstrap>();
            PrototypeMovePlanningController planning = Object.FindAnyObjectByType<PrototypeMovePlanningController>();
            ModuleSelectionController selection = Object.FindAnyObjectByType<ModuleSelectionController>();
            PrototypeRouteController routes = Object.FindAnyObjectByType<PrototypeRouteController>();
            BastionView bastionView = Object.FindAnyObjectByType<BastionView>();
            RouteView routeView = Object.FindAnyObjectByType<RouteView>();

            Assert.That(bootstrap, Is.Not.Null);
            Assert.That(planning, Is.Not.Null);
            Assert.That(selection, Is.Not.Null);
            Assert.That(routes, Is.Not.Null);
            Assert.That(bastionView, Is.Not.Null);
            Assert.That(routeView, Is.Not.Null);

            Guid brigadeId = Guid.Empty;
            Guid targetId = Guid.Empty;
            int expectedSteps = 0;

            foreach (Brigade brigade in bootstrap.Bastion.Brigades)
            {
                if (!bootstrap.Bastion.TryGetBrigadeLocation(
                        brigade.Id, out ModuleInstance source))
                {
                    continue;
                }

                foreach (ModuleInstance target in bootstrap.Bastion.Modules)
                {
                    ModuleRouteSearchResult result =
                        bootstrap.Bastion.FindModuleRoute(
                            source.Id, target.Id);

                    if (!result.IsSuccess || result.Route.StepCount < 2)
                    {
                        continue;
                    }

                    brigadeId = brigade.Id;
                    targetId = target.Id;
                    expectedSteps = result.Route.StepCount;
                    break;
                }

                if (brigadeId != Guid.Empty)
                    break;
            }

            Assert.That(brigadeId, Is.Not.EqualTo(Guid.Empty),
                "Prototype must contain a multi-step route.");

            Assert.That(
                bastionView.TryGetModuleView(
                    targetId, out ModuleView targetView),
                Is.True);

            Assert.That(planning.SelectBrigade(brigadeId), Is.True);

            selection.Select(targetView);

            Assert.That(routes.CurrentBrigadeId,
                Is.EqualTo(brigadeId));

            Assert.That(routes.CurrentRoute, Is.Not.Null);
            Assert.That(routes.CurrentRoute.IsSuccess, Is.True);
            Assert.That(routes.CurrentRoute.StepCount,
                Is.EqualTo(expectedSteps));

            // Центр исходного отсека +
            // центр перехода и отсека на каждом шаге.
            Assert.That(routeView.RenderedPointCount,
                Is.EqualTo(1 + expectedSteps * 2 + routes.CurrentRoute.Steps.Count(step => step.LadderSection != null)));

            // Предпросмотр не создаёт приказов.
            Assert.That(bootstrap.TurnSession.Draft.OrderCount,
                Is.Zero);

            yield return null;
        }
    }
}
