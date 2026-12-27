using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class ObservedBattleStructureViewTests
    {
        private static BattleIntelStructurePlan PartialPlan() =>
            new BattleIntelStructurePlan(3, 2, 3m, 2m, new BattlePosition(1m, 1m),
                new[] { new BattleIntelModuleFootprint(default, new GridSize(2, 1), "known.module") },
                new[] { new GridPosition(2, 1) }, new[] { new GridPosition(0, 1) });

        private static BattleIntelPresentationState Capture(Guid side, IEnumerable<BattleIntelContact> contacts,
            params BattleIntelStructureObservation[] structures) =>
            BattleIntelPresentationState.Capture(side,
                new BattleIntelSnapshot(side, 1, 2, contacts, Array.Empty<BattleIntelAreaObservation>(),
                    Array.Empty<BattleIntelThreatObservation>(), Array.Empty<BattleIntelCombatEventObservation>(), structures));

        private static BattleIntelStructureObservation Report(Guid target, BattleIntelStructurePlan plan) =>
            BattleIntelStructureObservation.FromBattle(target, plan, BattleIntelStructureSource.TacticalScanner, 1, 2);

        [TestCase(BattleFacing.Right, 25, 31, 25, 34)]
        [TestCase(BattleFacing.Left, 29, 35, 26, 35)]
        public void StructureProjectionUsesDeclaredLocalOffsetAndObservedFacing(BattleFacing facing,
            int moduleMinX, int moduleMaxX, int gridMinX, int gridMaxX)
        {
            var id = Guid.NewGuid();
            var plan = PartialPlan();
            var contact = new BattleIntelContact(id, new BattlePosition(30m, 5m), 1, 2, new BattleGeometry(12m, 6m, facing));
            var intel = Capture(Guid.NewGuid(), new[] { contact }, Report(id, plan));

            Assert.That(ObservedBattleStructureProjection.TryCreate(intel, id, out var projection), Is.True);
            Assert.That(projection.GridBattleBounds.Min, Is.EqualTo(new BattlePosition(gridMinX, 6m)));
            Assert.That(projection.GridBattleBounds.Max, Is.EqualTo(new BattlePosition(gridMaxX, 10m)));
            Assert.That(projection.TryGetModuleBounds(plan.Modules.Single(), out var bounds), Is.True);
            Assert.That(bounds.Min, Is.EqualTo(new BattlePosition(moduleMinX, 6m)));
            Assert.That(bounds.Max, Is.EqualTo(new BattlePosition(moduleMaxX, 8m)));
            Assert.That(projection.TryGetModuleBounds(
                new BattleIntelModuleFootprint(default, new GridSize(2, 1), "known.module"), out _), Is.False);
            Assert.That(projection.TryGetCellBounds(new GridPosition(3, 0), out _), Is.False);

            Assert.That(TechnicalBattleStructureGeometry.TryGetRegions(projection, out var regions), Is.True);
            Assert.That(regions.Count, Is.EqualTo(4));
            var module = regions.Single(item => item.Knowledge == BattleIntelStructuralCellKnowledge.ObservedModule);
            Assert.That(module.Size.Width, Is.EqualTo(2));
            Assert.That(module.DefinitionId, Is.EqualTo("known.module"));
            Assert.That(regions.Count(item => item.Knowledge == BattleIntelStructuralCellKnowledge.Unknown), Is.EqualTo(2));
            Assert.That(regions.Count(item => item.Knowledge == BattleIntelStructuralCellKnowledge.EmptyCompartment), Is.EqualTo(1));
            Assert.That(regions.Any(item => item.Position == new GridPosition(0, 1)), Is.False);
        }

        [Test]
        public void NoSpatialCutawayWithoutMatchingCompatibleObservedEnvelope()
        {
            Guid side = Guid.NewGuid(), target = Guid.NewGuid(), different = Guid.NewGuid();
            var plan = PartialPlan();
            var report = Report(target, plan);
            var position = new BattlePosition(30m, 5m);
            var wide = new BattleGeometry(12m, 6m, BattleFacing.Left);

            var noContact = Capture(side, Array.Empty<BattleIntelContact>(), report);
            var wrongContact = Capture(side, new[] { new BattleIntelContact(different, position, 1, 2, wide) }, report);
            var missingGeometry = Capture(side, new[] { new BattleIntelContact(target, position, 1, 2) }, report);
            var tooSmall = Capture(side, new[] { new BattleIntelContact(target, position, 1, 2,
                new BattleGeometry(9m, 6m, BattleFacing.Left)) }, report);
            var tooShort = Capture(side, new[] { new BattleIntelContact(target, position, 1, 2,
                new BattleGeometry(12m, 4m, BattleFacing.Left)) }, report);
            var extreme = Capture(side, new[] { new BattleIntelContact(target,
                new BattlePosition(decimal.MaxValue, 0m), 1, 2, wide) }, report);
            var noPlan = Capture(side, new[] { new BattleIntelContact(target, position, 1, 2, wide) });

            foreach (var intel in new[] { noContact, wrongContact, missingGeometry, tooSmall, tooShort, extreme, noPlan })
                Assert.That(ObservedBattleStructureProjection.TryCreate(intel, target, out _), Is.False);
        }

        [Test]
        public void OversizedPlanKeepsItsKnowledgeButTechnicalPreviewDoesNotTruncateIt()
        {
            var id = Guid.NewGuid();
            int width = TechnicalBattleStructureGeometry.MaxPreviewCells + 1;
            var plan = new BattleIntelStructurePlan(width, 1, 1m, 1m, default,
                Array.Empty<BattleIntelModuleFootprint>(), Array.Empty<GridPosition>(), Array.Empty<GridPosition>());
            var contact = new BattleIntelContact(id, default, 1, 2, new BattleGeometry(width, 1m, BattleFacing.Right));
            var intel = Capture(Guid.NewGuid(), new[] { contact }, Report(id, plan));

            Assert.That(ObservedBattleStructureProjection.TryCreate(intel, id, out var projection), Is.True);
            Assert.That(TechnicalBattleStructureGeometry.TryGetRegions(projection, out var regions), Is.False);
            Assert.That(regions, Is.Empty);
            Assert.That(projection.Structure.Plan.Width, Is.EqualTo(width));
        }

        [UnityTest]
        public IEnumerator ViewRendersOnlyDisclosedRegionsAndImmediatelyRetiresPreviousKnowledge()
        {
            var root = new GameObject("Observed structure view test");
            try
            {
                var view = root.AddComponent<ObservedBattleStructureView>();
                Guid side = Guid.NewGuid(), target = Guid.NewGuid();
                var contact = new BattleIntelContact(target, new BattlePosition(30m, 5m), 1, 2,
                    new BattleGeometry(12m, 6m, BattleFacing.Left));
                var plan = PartialPlan();
                var scene = new BattleSceneCoordinateProjection(default, new Vector3(4f, 5f, 0f), 0.5f);
                view.Render(Capture(side, new[] { contact }, Report(target, plan)), scene);
                Assert.That(view.Regions.Count, Is.EqualTo(4));
                var original = root.GetComponentsInChildren<LineRenderer>();
                Assert.That(original.Length, Is.EqualTo(4));
                var module = original.Single(line => line.name == "Observed module");
                Assert.That(module.loop, Is.True);
                Assert.That(module.positionCount, Is.EqualTo(4));
                Assert.That(module.useWorldSpace, Is.True);
                Assert.That(module.GetPosition(0).x, Is.EqualTo(4f + 29f * 0.5f + 0.03f).Within(0.001f));
                Assert.That(module.GetPosition(2).x, Is.EqualTo(4f + 35f * 0.5f - 0.03f).Within(0.001f));
                Assert.That(original.Count(line => line.name == "Unknown cell" && !line.loop), Is.EqualTo(2));
                Assert.That(original.Count(line => line.name == "Known empty compartment" && line.loop), Is.EqualTo(1));
                Assert.That(root.GetComponentsInChildren<Collider2D>(), Is.Empty);
                Assert.That(root.GetComponentsInChildren<Collider>(), Is.Empty);
                Assert.That(root.GetComponentsInChildren<BastionView>(), Is.Empty);
                Assert.That(root.GetComponentsInChildren<BrigadeView>(), Is.Empty);
                Assert.That(root.GetComponentsInChildren<ModuleView>(), Is.Empty);

                float freshAlpha = module.startColor.a;
                var prebattle = BattleIntelStructureObservation.FromPrebattleReconnaissance(target, plan, 12L);
                view.Render(Capture(side, new[] { contact }, prebattle), scene);
                Assert.That(original.All(line => !line.enabled), Is.True);
                var older = root.GetComponentsInChildren<LineRenderer>().Where(line => line.enabled).ToArray();
                Assert.That(older.Length, Is.EqualTo(4));
                Assert.That(older.Single(line => line.name == "Observed module").startColor.a, Is.LessThan(freshAlpha));
                Assert.That(view.Regions.All(region => region.StructureFreshness == BattleStructureFreshness.Prebattle), Is.True);

                var unidentifiedPlan = new BattleIntelStructurePlan(3, 2, 3m, 2m, new BattlePosition(1m, 1m),
                    new[] { new BattleIntelModuleFootprint(default, new GridSize(2, 1)) },
                    plan.EmptyCompartments, plan.OutsideHullCells);
                view.Render(Capture(side, new[] { contact }, Report(target, unidentifiedPlan)), scene);
                var unidentified = root.GetComponentsInChildren<LineRenderer>().Where(line => line.enabled).ToArray();
                Assert.That(unidentified.Count(line => line.name == "Observed module" && line.loop), Is.EqualTo(1));
                Assert.That(unidentified.Count(line => line.name == "Unidentified equipment" && !line.loop), Is.EqualTo(1));
                Assert.That(unidentified.Count(line => line.name == "Unknown cell" && !line.loop), Is.EqualTo(2));
                Assert.That(view.Regions.Single(item => item.Knowledge == BattleIntelStructuralCellKnowledge.ObservedModule)
                    .DefinitionId, Is.Null);

                // A new only-contact snapshot must not retain old geometry.
                view.Render(Capture(side, new[] { contact }), scene);
                Assert.That(view.Regions, Is.Empty);
                Assert.That(root.GetComponentsInChildren<LineRenderer>().Any(line => line.enabled), Is.False);
                yield return null;
                Assert.That(root.GetComponentsInChildren<LineRenderer>(), Is.Empty);
            }
            finally
            {
                Object.Destroy(root);
            }
        }

        [UnityTest]
        public IEnumerator ScenarioModesDrivePartialFullAndUnobservedCutawayWithoutChangingEnemyAuthority()
        {
            var root = new GameObject("Technical enemy cutaway modes");
            try
            {
                var view = root.AddComponent<ObservedBattleStructureView>();
                var scene = new BattleSceneCoordinateProjection(default, Vector3.zero, 1f);
                var partial = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.AssaultBase,
                    TechnicalBattleIntelMode.KnownPartialStructure).Capture();
                view.Render(partial.Intel, scene);
                Assert.That(view.Regions.Count(item => item.Knowledge == BattleIntelStructuralCellKnowledge.ObservedModule),
                    Is.EqualTo(1));
                Assert.That(view.Regions.Any(item => item.Knowledge == BattleIntelStructuralCellKnowledge.Unknown), Is.True);

                var full = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.AssaultBase,
                    TechnicalBattleIntelMode.KnownFullStructure).Capture();
                view.Render(full.Intel, scene);
                var report = full.Intel.Structures.Single();
                Assert.That(view.Regions.Count(item => item.Knowledge == BattleIntelStructuralCellKnowledge.ObservedModule),
                    Is.EqualTo(report.Plan.Modules.Count));
                Assert.That(view.Regions.Count(item => item.Knowledge == BattleIntelStructuralCellKnowledge.EmptyCompartment),
                    Is.EqualTo(report.Plan.EmptyCompartments.Count));
                Assert.That(view.Regions.Any(item => item.Knowledge == BattleIntelStructuralCellKnowledge.Unknown), Is.False);
                Assert.That(full.Owned.TryGetBastion(report.ParticipantId, out _), Is.False);

                foreach (var mode in new[] { TechnicalBattleIntelMode.Unobserved, TechnicalBattleIntelMode.SuspectedArea,
                    TechnicalBattleIntelMode.KnownContact })
                {
                    var hidden = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.AssaultBase, mode).Capture();
                    view.Render(hidden.Intel, scene);
                    Assert.That(view.Regions, Is.Empty);
                    Assert.That(root.GetComponentsInChildren<LineRenderer>().Any(line => line.enabled), Is.False);
                }
                yield return null;
            }
            finally
            {
                Object.Destroy(root);
            }
        }
    }
}
