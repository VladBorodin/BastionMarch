using System;
using System.Collections.Generic;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using UnityEngine;
using UnityEngine.Rendering;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Technical topology overlay. It draws supplied hull faces only,
    /// not physical walls, armor, apertures or collision geometry.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BastionHullOutlineView : MonoBehaviour
    {
        private const float LineWidth = 0.12f;
        private const int SortingOrder = 8;
        private static readonly Color LineColor = new(0.7f, 0.82f, 0.9f, 1f);

        private readonly Dictionary<BastionHullFace, LineRenderer> _lines = new();
        private Material _material;

        public int RenderedFaceCount => _lines.Count;

        public bool TryGetFaceRenderer(BastionHullFace face, out LineRenderer renderer) =>
            _lines.TryGetValue(face, out renderer) && renderer != null;

        public void Render(BastionPresentationState state, BastionGridLayout layout)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));
            if (layout == null)
                throw new ArgumentNullException(nameof(layout));

            if (state.HullFaces.Count == 0)
            {
                Clear();
                return;
            }

            EnsureMaterial();
            var incoming = new HashSet<BastionHullFace>(state.HullFaces);
            var removed = new List<BastionHullFace>();
            foreach (var pair in _lines)
            {
                if (incoming.Contains(pair.Key) && pair.Value != null)
                    continue;
                RetireLine(pair.Value);
                removed.Add(pair.Key);
            }
            foreach (var face in removed)
                _lines.Remove(face);

            foreach (var face in state.HullFaces)
            {
                if (!_lines.TryGetValue(face, out var line))
                {
                    line = CreateLine(face);
                    _lines.Add(face, line);
                }

                // Reproject on every refresh, including a changed grid layout.
                layout.GetBoundarySegmentLocal(BastionLocalBoundarySegment.FromFace(face),
                    out Vector3 start, out Vector3 end);
                line.SetPosition(0, line.transform.InverseTransformPoint(layout.transform.TransformPoint(start)));
                line.SetPosition(1, line.transform.InverseTransformPoint(layout.transform.TransformPoint(end)));
            }
        }

        public void Clear()
        {
            foreach (var line in _lines.Values)
                RetireLine(line);
            _lines.Clear();
        }

        private LineRenderer CreateLine(BastionHullFace face)
        {
            var lineObject = new GameObject($"HullFace_{face.Cell.X}_{face.Cell.Deck}_{face.Direction}");
            lineObject.transform.SetParent(transform, false);
            var line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 2;
            line.loop = false;
            line.widthMultiplier = LineWidth;
            line.startColor = LineColor;
            line.endColor = LineColor;
            line.numCapVertices = 2;
            line.sortingOrder = SortingOrder;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sharedMaterial = _material;
            return line;
        }

        private void EnsureMaterial()
        {
            if (_material != null)
                return;
            Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");
            if (shader == null)
                throw new InvalidOperationException("A compatible unlit hull outline shader was not found.");
            _material = new Material(shader) { name = "Runtime Bastion Hull Outline Material" };
        }

        private static void RetireLine(LineRenderer line)
        {
            if (line == null)
                return;
            // Hide immediately even though Unity defers Destroy until end of frame.
            line.enabled = false;
            Destroy(line.gameObject);
        }

        private void OnDestroy()
        {
            if (_material != null)
                Destroy(_material);
        }
    }
}
