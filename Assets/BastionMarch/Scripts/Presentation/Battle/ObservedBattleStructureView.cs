using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Neutral technical cutaway of the disclosed plan only. No BastionView,
    /// crew, colliders, weapons, armor state, passage or command components.
    /// Unknown cells are hatch marks without compartment outlines.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ObservedBattleStructureView : MonoBehaviour
    {
        private readonly List<LineRenderer> _lines = new();
        private Material _material;

        public IReadOnlyList<TechnicalBattleStructureRegion> Regions { get; private set; } =
            Array.Empty<TechnicalBattleStructureRegion>();

        public void Render(BattleIntelPresentationState intel, BattleSceneCoordinateProjection sceneProjection,
            Guid? onlyParticipantId = null)
        {
            if (intel == null) throw new ArgumentNullException(nameof(intel));
            if (sceneProjection == null) throw new ArgumentNullException(nameof(sceneProjection));

            var regions = new List<TechnicalBattleStructureRegion>();
            var positions = new List<(Vector3 Min, Vector3 Max)>();
            foreach (var structure in intel.Structures)
            {
                if (onlyParticipantId.HasValue && structure.ParticipantId != onlyParticipantId.Value)
                    continue;
                if (!ObservedBattleStructureProjection.TryCreate(intel, structure.ParticipantId, out var projection) ||
                    !TechnicalBattleStructureGeometry.TryGetRegions(projection, out var preview))
                    continue;

                // Prepare the whole plan before accepting it. No clamped
                // geometry or partly projected plan on a float precision failure.
                var prepared = new List<(Vector3 Min, Vector3 Max)>(preview.Count);
                foreach (var region in preview)
                {
                    if (!sceneProjection.TryBattleToScene(region.Bounds.Min, out var min) ||
                        !sceneProjection.TryBattleToScene(region.Bounds.Max, out var max) ||
                        !HasFinitePositiveSpan(min.x, max.x) || !HasFinitePositiveSpan(min.y, max.y))
                        break;
                    prepared.Add((min, max));
                }
                if (prepared.Count != preview.Count)
                    continue;
                regions.AddRange(preview);
                positions.AddRange(prepared);
            }

            if (regions.Count > 0)
                EnsureMaterial();
            Clear();
            for (int i = 0; i < regions.Count; i++)
                DrawRegion(regions[i], positions[i].Min, positions[i].Max, sceneProjection.UnityUnitsPerBattleUnit);
            Regions = regions.AsReadOnly();
        }

        private static bool HasFinitePositiveSpan(float min, float max)
        {
            float span = max - min;
            return span > 0f && !float.IsInfinity(span) && !float.IsNaN(span);
        }

        private void DrawRegion(TechnicalBattleStructureRegion region, Vector3 min, Vector3 max, float scale)
        {
            bool unknown = region.Knowledge == BattleIntelStructuralCellKnowledge.Unknown;
            bool module = region.Knowledge == BattleIntelStructuralCellKnowledge.ObservedModule;
            bool unidentified = module && region.DefinitionId == null;
            Color color = unknown ? new Color(0.42f, 0.46f, 0.54f, 0.70f) :
                module ? new Color(0.65f, 0.78f, 0.85f, 0.90f) :
                    new Color(0.48f, 0.55f, 0.62f, 0.75f);
            if (region.StructureFreshness != BattleStructureFreshness.CurrentAtSnapshot ||
                region.ContactFreshness != BattleContactFreshness.CurrentAtSnapshot)
                color.a *= 0.55f;

            float span = Mathf.Min(max.x - min.x, max.y - min.y);
            // Slight inset separates adjacent rectangles and identifies a
            // multi-cell footprint as a single observed block.
            float inset = Mathf.Min(0.06f * scale, span * 0.12f);
            var low = min + new Vector3(inset, inset, 0f);
            var high = max - new Vector3(inset, inset, 0f);
            if (!unknown)
            {
                float width = Mathf.Min((module ? 0.14f : 0.07f) * scale, span * 0.1f);
                DrawLine(module ? "Observed module" : "Known empty compartment", color, width, true,
                    low, new Vector3(high.x, low.y, low.z), high, new Vector3(low.x, high.y, low.z));
            }
            if (unknown || unidentified)
            {
                // A slash without a box means unknown occupancy; a slash
                // within a module's box means only its equipment type is unknown.
                Vector3 start = Vector3.Lerp(low, high, 0.18f);
                Vector3 end = Vector3.Lerp(low, high, 0.82f);
                DrawLine(unknown ? "Unknown cell" : "Unidentified equipment", color,
                    Mathf.Min(0.065f * scale, span * 0.1f), false, start, end);
            }
        }

        private void DrawLine(string label, Color color, float width, bool loop, params Vector3[] positions)
        {
            var child = new GameObject(label);
            child.transform.SetParent(transform, false);
            var line = child.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = positions.Length;
            line.loop = loop;
            line.SetPositions(positions);
            line.widthMultiplier = width;
            line.startColor = color;
            line.endColor = color;
            line.sortingOrder = 4;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sharedMaterial = _material;
            _lines.Add(line);
        }

        private void EnsureMaterial()
        {
            if (_material != null)
                return;
            Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");
            if (shader == null)
                throw new InvalidOperationException("Technical structure shader is unavailable.");
            _material = new Material(shader) { name = "Observed structure technical lines" };
        }

        public void Clear()
        {
            foreach (var line in _lines)
            {
                if (line == null)
                    continue;
                // Destruction is deferred in Play Mode; remove previously
                // disclosed information immediately on any refresh.
                line.enabled = false;
                Retire(line.gameObject);
            }
            _lines.Clear();
            Regions = Array.Empty<TechnicalBattleStructureRegion>();
        }

        private static void Retire(UnityEngine.Object item)
        {
            if (Application.isPlaying)
                Destroy(item);
            else
                DestroyImmediate(item);
        }

        private void OnDestroy()
        {
            Clear();
            if (_material != null)
                Retire(_material);
        }
    }
}
