using System;
using System.Collections;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Power;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class TechnicalBattleDiagnosticsTests
    {
        private static BastionPresentationState OwnState() =>
            TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.AssaultBase).Capture().Owned.Bastions.Single().Bastion;

        [Test]
        public void PaletteUsesDeclaredTechnicalStateEffectivePowerAndControl()
        {
            var template = OwnState().Modules[0];
            ModulePresentationState Module(ModuleTechnicalState condition, ModulePowerMode actual,
                ModuleControlState control) =>
                new ModulePresentationState(template.ModuleId, template.DefinitionId, template.NameLocalizationKey,
                    template.Category, template.Type, template.Position, template.Size, 50, 100,
                    condition, control, ModulePowerMode.Active, actual, template.PowerPriority, 0, 0);

            void Check(TechnicalBattleDiagnosticMode mode, ModulePresentationState module, Color expected)
            {
                Assert.That(TechnicalBattleDiagnosticPalette.TryGetModuleColor(mode, module, out var actual), Is.True);
                Assert.That(actual, Is.EqualTo(expected));
            }
            Check(TechnicalBattleDiagnosticMode.ModuleCondition,
                Module(ModuleTechnicalState.Operational, ModulePowerMode.Active, ModuleControlState.Friendly),
                TechnicalBattleDiagnosticPalette.Green);
            Check(TechnicalBattleDiagnosticMode.ModuleCondition,
                Module(ModuleTechnicalState.Damaged, ModulePowerMode.Active, ModuleControlState.Friendly),
                TechnicalBattleDiagnosticPalette.Amber);
            Check(TechnicalBattleDiagnosticMode.ModuleCondition,
                Module(ModuleTechnicalState.Critical, ModulePowerMode.Active, ModuleControlState.Friendly),
                TechnicalBattleDiagnosticPalette.Orange);
            Check(TechnicalBattleDiagnosticMode.ModuleCondition,
                Module(ModuleTechnicalState.Destroyed, ModulePowerMode.Active, ModuleControlState.Friendly),
                TechnicalBattleDiagnosticPalette.Red);
            Check(TechnicalBattleDiagnosticMode.Power,
                Module(ModuleTechnicalState.Operational, ModulePowerMode.Active, ModuleControlState.Friendly),
                TechnicalBattleDiagnosticPalette.Green);
            Check(TechnicalBattleDiagnosticMode.Power,
                Module(ModuleTechnicalState.Operational, ModulePowerMode.Standby, ModuleControlState.Friendly),
                TechnicalBattleDiagnosticPalette.Amber);
            Check(TechnicalBattleDiagnosticMode.Power,
                Module(ModuleTechnicalState.Operational, ModulePowerMode.Offline, ModuleControlState.Friendly),
                TechnicalBattleDiagnosticPalette.Gray);
            Check(TechnicalBattleDiagnosticMode.Control,
                Module(ModuleTechnicalState.Operational, ModulePowerMode.Active, ModuleControlState.Contested),
                TechnicalBattleDiagnosticPalette.Amber);
            Check(TechnicalBattleDiagnosticMode.Control,
                Module(ModuleTechnicalState.Operational, ModulePowerMode.Active, ModuleControlState.Occupied),
                TechnicalBattleDiagnosticPalette.Red);
            Assert.That(TechnicalBattleDiagnosticPalette.TryGetModuleColor(
                TechnicalBattleDiagnosticMode.Normal, template, out _), Is.False);
            Assert.That(TechnicalBattleDiagnosticPalette.TryGetModuleColor(
                TechnicalBattleDiagnosticMode.HullProtection, template, out _), Is.False);
        }

        [Test]
        public void OmittedProtectionProjectionIsNotAnIntactOrUnarmoredHull()
        {
            var topologyOnly = new BastionPresentationState(Guid.NewGuid(), "Topology only", 1, 1,
                Array.Empty<ModulePresentationState>());
            Assert.That(TechnicalBattleDiagnosticPalette.HasData(TechnicalBattleDiagnosticMode.Normal, topologyOnly), Is.True);
            Assert.That(TechnicalBattleDiagnosticPalette.HasData(TechnicalBattleDiagnosticMode.ModuleCondition, topologyOnly), Is.False);
            Assert.That(TechnicalBattleDiagnosticPalette.HasData(TechnicalBattleDiagnosticMode.HullProtection, topologyOnly), Is.False);
            Assert.That(TechnicalBattleDiagnosticPalette.HasData(TechnicalBattleDiagnosticMode.PartitionProtection, topologyOnly), Is.False);
            var own = OwnState();
            Assert.That(TechnicalBattleDiagnosticPalette.HasData(TechnicalBattleDiagnosticMode.HullProtection, own),
                Is.EqualTo(own.HasHullProtectionSnapshot));
            Assert.That(TechnicalBattleDiagnosticPalette.HasData(TechnicalBattleDiagnosticMode.PartitionProtection, own),
                Is.EqualTo(own.HasPartitionProtectionSnapshot));
        }

        [UnityTest]
        public IEnumerator ModuleOutlinesReuseGeometrySwitchColorAndDisappearImmediatelyInNormalView()
        {
            var grid = new GameObject("Diagnostic grid");
            try
            {
                var layout = grid.AddComponent<BastionGridLayout>();
                int layer = LayerMask.NameToLayer(TechnicalBattleCameraRig.OwnLayerName);
                Assert.That(layer, Is.GreaterThanOrEqualTo(0));
                var child = new GameObject("Own diagnostics");
                child.layer = layer;
                child.transform.SetParent(grid.transform, false);
                var view = child.AddComponent<TechnicalBattleModuleDiagnosticsView>();
                var own = OwnState();
                var module = own.Modules.First(item => item.Size.Width > 1 || item.Size.Height > 1);
                view.Render(TechnicalBattleDiagnosticMode.Normal, own, layout);
                Assert.That(view.RenderedCount, Is.Zero);

                view.Render(TechnicalBattleDiagnosticMode.ModuleCondition, own, layout);
                Assert.That(view.RenderedCount, Is.EqualTo(own.ModuleCount));
                Assert.That(view.TryGetModuleOutline(module.ModuleId, out var line), Is.True);
                Assert.That(line.gameObject.layer, Is.EqualTo(layer));
                Assert.That(line.loop, Is.True);
                Assert.That(line.positionCount, Is.EqualTo(4));
                Assert.That(line.useWorldSpace, Is.False);
                var min = layout.GetCellBottomLeftLocal(module.Position);
                var size = layout.GetModuleSizeLocal(module.Size);
                Assert.That(line.GetPosition(0).x, Is.GreaterThan(min.x));
                Assert.That(line.GetPosition(0).y, Is.GreaterThan(min.y));
                Assert.That(line.GetPosition(2).x, Is.LessThan(min.x + size.x));
                Assert.That(line.GetPosition(2).y, Is.LessThan(min.y + size.y));
                Assert.That(TechnicalBattleDiagnosticPalette.TryGetModuleColor(
                    TechnicalBattleDiagnosticMode.ModuleCondition, module, out var color), Is.True);
                Assert.That(Vector4.Distance(line.startColor, color), Is.LessThan(0.01f));
                Assert.That(child.GetComponentsInChildren<Collider2D>(), Is.Empty);

                view.Render(TechnicalBattleDiagnosticMode.Power, own, layout);
                Assert.That(view.TryGetModuleOutline(module.ModuleId, out var poweredLine), Is.True);
                Assert.That(poweredLine, Is.SameAs(line));
                Assert.That(TechnicalBattleDiagnosticPalette.TryGetModuleColor(
                    TechnicalBattleDiagnosticMode.Power, module, out color), Is.True);
                Assert.That(Vector4.Distance(line.startColor, color), Is.LessThan(0.01f));

                view.Render(TechnicalBattleDiagnosticMode.Normal, own, layout);
                Assert.That(view.RenderedCount, Is.Zero);
                Assert.That(line.enabled, Is.False);
                yield return null;
                Assert.That(child.GetComponentsInChildren<LineRenderer>(), Is.Empty);
            }
            finally
            {
                Object.Destroy(grid);
            }
            yield return null;
        }
    }
}
