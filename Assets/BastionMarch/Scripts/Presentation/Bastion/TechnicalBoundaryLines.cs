using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Runtime-only line storage for a structural overlay. Knows projection
    /// and object lifetime, not which domain boundaries exist or are passable.
    /// </summary>
    internal sealed class TechnicalBoundaryLines<TKey> where TKey : struct
    {
        private readonly Transform _root;
        private readonly float _lineWidth;
        private readonly int _sortingOrder;
        private readonly Color _lineColor;
        private readonly string _materialName;
        private readonly Func<TKey, string> _nameFor;
        public delegate void SegmentProjection(TKey key, BastionGridLayout layout,
            out Vector3 start, out Vector3 end);

        private readonly SegmentProjection _project;
        private readonly int _capVertices;
        private readonly Dictionary<TKey, LineRenderer> _lines = new();
        private Material _material;

        public TechnicalBoundaryLines(Transform root, float lineWidth, int sortingOrder,
            Color lineColor, string materialName, Func<TKey, string> nameFor,
            SegmentProjection project, int capVertices = 2)
        {
            _root = root;
            _lineWidth = lineWidth;
            _sortingOrder = sortingOrder;
            _lineColor = lineColor;
            _materialName = materialName;
            _nameFor = nameFor;
            _project = project;
            _capVertices = capVertices;
        }

        public int Count => _lines.Count;

        public bool TryGet(TKey key, out LineRenderer renderer) =>
            _lines.TryGetValue(key, out renderer) && renderer != null;

        public void Render(IReadOnlyList<TKey> keys, BastionGridLayout layout)
        {
            if (keys.Count == 0)
            {
                Clear();
                return;
            }

            EnsureMaterial();
            var incoming = new HashSet<TKey>(keys);
            var removed = new List<TKey>();
            foreach (var pair in _lines)
            {
                if (incoming.Contains(pair.Key) && pair.Value != null)
                    continue;
                RetireLine(pair.Value);
                removed.Add(pair.Key);
            }
            foreach (var key in removed)
                _lines.Remove(key);

            foreach (var key in keys)
            {
                if (!_lines.TryGetValue(key, out var line))
                {
                    line = CreateLine(key);
                    _lines.Add(key, line);
                }

                // Reproject on every refresh, including a changed grid layout.
                _project(key, layout, out Vector3 start, out Vector3 end);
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

        public void Dispose()
        {
            Clear();
            if (_material != null)
            {
                Object.Destroy(_material);
                _material = null;
            }
        }

        private LineRenderer CreateLine(TKey key)
        {
            var lineObject = new GameObject(_nameFor(key));
            lineObject.transform.SetParent(_root, false);
            var line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 2;
            line.loop = false;
            line.widthMultiplier = _lineWidth;
            line.startColor = _lineColor;
            line.endColor = _lineColor;
            line.numCapVertices = _capVertices;
            line.sortingOrder = _sortingOrder;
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
                throw new InvalidOperationException("A compatible unlit boundary shader was not found.");
            _material = new Material(shader) { name = _materialName };
        }

        private static void RetireLine(LineRenderer line)
        {
            if (line == null)
                return;
            // Hide immediately even though Unity defers Destroy until end of frame.
            line.enabled = false;
            Object.Destroy(line.gameObject);
        }
    }
}
