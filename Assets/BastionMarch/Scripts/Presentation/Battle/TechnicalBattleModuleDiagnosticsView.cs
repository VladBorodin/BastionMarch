using System;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Power;
using UnityEngine;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>Mutually exclusive display modes for the player's own structure.</summary>
    public enum TechnicalBattleDiagnosticMode
    {
        Normal,
        ModuleCondition,
        Power,
        HullProtection,
        PartitionProtection,
        Control
    }

    /// <summary>
    /// Visual interpretation of supplied snapshot fields, never a new assessment,
    /// damage threshold, power allocation or enemy observation.
    /// </summary>
    public static class TechnicalBattleDiagnosticPalette
    {
        public static readonly Color Green = new(0.30f, 0.84f, 0.57f);
        public static readonly Color Amber = new(1f, 0.78f, 0.26f);
        public static readonly Color Orange = new(1f, 0.49f, 0.16f);
        public static readonly Color Red = new(1f, 0.29f, 0.29f);
        public static readonly Color Gray = new(0.58f, 0.62f, 0.66f);

        public static bool IsModuleMode(TechnicalBattleDiagnosticMode mode) =>
            mode == TechnicalBattleDiagnosticMode.ModuleCondition ||
            mode == TechnicalBattleDiagnosticMode.Power ||
            mode == TechnicalBattleDiagnosticMode.Control;

        public static bool HasData(TechnicalBattleDiagnosticMode mode, BastionPresentationState state)
        {
            if (state == null)
                return false;
            switch (mode)
            {
                case TechnicalBattleDiagnosticMode.Normal: return true;
                case TechnicalBattleDiagnosticMode.HullProtection: return state.HasHullProtectionSnapshot;
                case TechnicalBattleDiagnosticMode.PartitionProtection: return state.HasPartitionProtectionSnapshot;
                case TechnicalBattleDiagnosticMode.ModuleCondition:
                case TechnicalBattleDiagnosticMode.Power:
                case TechnicalBattleDiagnosticMode.Control: return state.ModuleCount > 0;
                default: return false;
            }
        }

        public static bool TryGetModuleColor(TechnicalBattleDiagnosticMode mode,
            ModulePresentationState module, out Color color)
        {
            color = default;
            if (module == null)
                return false;
            switch (mode)
            {
                case TechnicalBattleDiagnosticMode.ModuleCondition:
                    switch (module.TechnicalState)
                    {
                        case ModuleTechnicalState.Operational: color = Green; return true;
                        case ModuleTechnicalState.Damaged: color = Amber; return true;
                        case ModuleTechnicalState.Critical: color = Orange; return true;
                        case ModuleTechnicalState.Destroyed: color = Red; return true;
                        default: return false;
                    }
                case TechnicalBattleDiagnosticMode.Power:
                    switch (module.EffectivePowerMode)
                    {
                        case ModulePowerMode.Active: color = Green; return true;
                        case ModulePowerMode.Standby: color = Amber; return true;
                        case ModulePowerMode.Offline: color = Gray; return true;
                        default: return false;
                    }
                case TechnicalBattleDiagnosticMode.Control:
                    switch (module.ControlState)
                    {
                        case ModuleControlState.Friendly: color = Green; return true;
                        case ModuleControlState.Contested: color = Amber; return true;
                        case ModuleControlState.Occupied: color = Red; return true;
                        default: return false;
                    }
                default: return false;
            }
        }
    }

    /// <summary>
    /// Inset module outlines instead of recoloring the module sprites or crew.
    /// The caller supplies only the owned BastionPresentationState and own grid.
    /// No hit targets, orders or Simulation entities are created.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TechnicalBattleModuleDiagnosticsView : MonoBehaviour
    {
        private TechnicalBoundaryLines<Guid> _lines;
        private BastionPresentationState _state;
        public int RenderedCount => _lines?.Count ?? 0;

        public bool TryGetModuleOutline(Guid moduleId, out LineRenderer line)
        {
            line = null;
            return _lines != null && _lines.TryGet(moduleId, out line);
        }

        public void Render(TechnicalBattleDiagnosticMode mode, BastionPresentationState state,
            BastionGridLayout layout)
        {
            if (state == null || layout == null)
                throw new ArgumentNullException(state == null ? nameof(state) : nameof(layout));
            if (!TechnicalBattleDiagnosticPalette.IsModuleMode(mode))
            {
                Clear();
                return;
            }

            _state = state;
            _lines ??= new TechnicalBoundaryLines<Guid>(transform, 0.05f, 19, Color.white,
                "Technical module diagnostics", id => "Module diagnostic " + id,
                Project, capVertices: 0, closedRectangle: true);
            var ids = state.Modules.Where(module =>
                TechnicalBattleDiagnosticPalette.TryGetModuleColor(mode, module, out _))
                .Select(module => module.ModuleId).ToArray();
            _lines.Render(ids, layout);

            foreach (var id in ids)
                if (state.TryGetModule(id, out var module) && _lines.TryGet(id, out var line) &&
                    TechnicalBattleDiagnosticPalette.TryGetModuleColor(mode, module, out var color))
                {
                    line.gameObject.layer = transform.gameObject.layer;
                    line.startColor = line.endColor = color;
                }
        }

        private void Project(Guid moduleId, BastionGridLayout layout, out Vector3 start, out Vector3 end)
        {
            if (_state == null || !_state.TryGetModule(moduleId, out var module))
                throw new InvalidOperationException("Diagnostic outline has no supplied module.");
            Vector3 bottom = layout.GetCellBottomLeftLocal(module.Position);
            Vector2 size = layout.GetModuleSizeLocal(module.Size);
            float inset = Mathf.Min(layout.CellWidth, layout.DeckHeight) * 0.06f;
            start = bottom + new Vector3(inset, inset, 0f);
            end = bottom + new Vector3(size.x - inset, size.y - inset, 0f);
        }

        public void Clear()
        {
            _lines?.Clear();
            _state = null;
        }

        private void OnDestroy() => _lines?.Dispose();
    }
}
