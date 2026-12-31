using System;
using System.Collections.Generic;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationModel
    {
        // Project the visible steel into decal space once, when an observed
        // wound is created. Overlapping bevels, rivets and panels contribute
        // to the same coverage mask, never to several layers of opacity.
        private sealed class MetalPrint
        {
            private const int Cells = 48;
            internal bool Empty => _vertices.Length == 0;
            private readonly Vector2[] _vertices;
            private readonly ushort[] _triangles;

            private MetalPrint(float from, float to)
            {
                _vertices = new[] { new Vector2(from, 0), new Vector2(from, Cells),
                    new Vector2(to, Cells), new Vector2(to, 0) };
                _triangles = new ushort[] { 0, 1, 2, 0, 2, 3 };
            }

            // The belt has a straight lip and known end stations. Trim it
            // analytically so corner hits stay where the shot struck.
            internal static MetalPrint Panel(float a, float b)
            {
                float from = Mathf.Clamp01(.5f + Mathf.Min(a, b));
                float to = Mathf.Clamp01(.5f + Mathf.Max(a, b));
                if (from <= 0 && to >= 1) return null;
                return new MetalPrint(from * Cells, to * Cells);
            }

            private MetalPrint(bool[] coverage)
            {
                var vertices = new List<Vector2>();
                var triangles = new List<ushort>();
                // Merge solid runs into rectangles. Even a full plate costs
                // just four vertices. Cold metal and the hot lip share the cut.
                for (int y = 0; y < Cells; y++)
                for (int x = 0; x < Cells; x++)
                {
                    if (!coverage[y * Cells + x]) continue;
                    int end = x + 1;
                    while (end < Cells && coverage[y * Cells + end]) end++;
                    int top = y;
                    while (top < Cells)
                    {
                        int first = top * Cells + x;
                        if (Array.IndexOf(coverage, false, first, end - x) >= 0) break;
                        Array.Clear(coverage, first, end - x);
                        top++;
                    }
                    int n = vertices.Count;
                    vertices.Add(new Vector2(x, y));
                    vertices.Add(new Vector2(x, top));
                    vertices.Add(new Vector2(end, top));
                    vertices.Add(new Vector2(end, y));
                    triangles.Add((ushort)n); triangles.Add((ushort)(n + 1)); triangles.Add((ushort)(n + 2));
                    triangles.Add((ushort)n); triangles.Add((ushort)(n + 2)); triangles.Add((ushort)(n + 3));
                    x = end - 1;
                }
                _vertices = vertices.ToArray();
                _triangles = triangles.ToArray();
            }

            internal Sprite Crop(Sprite source)
            {
                if (_vertices.Length == 0) return null;
                var sprite = Sprite.Create(source.texture, source.rect, new Vector2(.5f, .5f),
                    source.pixelsPerUnit, 0, SpriteMeshType.FullRect);
                sprite.hideFlags = HideFlags.DontSave;
                var pixels = new Vector2[_vertices.Length];
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = Vector2.Scale(_vertices[i], source.rect.size / Cells);
                sprite.OverrideGeometry(pixels, _triangles);
                return sprite;
            }

            // Avoid subtracting kilometre-scale world coordinates. Mirroring
            // the entire silhouette has no effect on a hull-local stamp.
            internal static Matrix4x4 ToHull(Transform part, Transform root)
            {
                var matrix = Matrix4x4.identity;
                for (var t = part; t != root && t != null; t = t.parent)
                    matrix = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) * matrix;
                return matrix;
            }

            internal static MetalPrint Project(Transform root, Transform part, bool drive,
                Vector2 centre, float angle, float width, float height, out Transform attachment)
            {
                attachment = part;
                var mask = new bool[Cells * Cells];
                var layer = drive ? new bool[mask.Length] : mask;
                var vertices = new List<Vector3>();
                var indices = new List<int>();
                var inverse = Matrix4x4.TRS(centre, Angle(angle), new Vector3(width, height, 1)).inverse;
                float nearest = float.PositiveInfinity;
                foreach (var filter in part.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mesh = filter.sharedMesh;
                    if (!mesh || !mesh.isReadable || !filter.gameObject.activeInHierarchy ||
                        !filter.TryGetComponent(out MeshRenderer renderer) || !renderer.enabled) continue;
                    var matrix = inverse * ToHull(filter.transform, root);
                    var bounds = mesh.bounds;
                    var c = matrix.MultiplyPoint3x4(bounds.center);
                    var e = bounds.extents;
                    if (Mathf.Abs(c.x) > .5f + Mathf.Abs(matrix.m00) * e.x + Mathf.Abs(matrix.m01) * e.y ||
                        Mathf.Abs(c.y) > .5f + Mathf.Abs(matrix.m10) * e.x + Mathf.Abs(matrix.m11) * e.y) continue;
                    if (drive) Array.Clear(layer, 0, layer.Length);
                    mesh.GetVertices(vertices);
                    mesh.GetTriangles(indices, 0);
                    for (int i = 0; i < vertices.Count; i++)
                    {
                        var p = matrix.MultiplyPoint3x4(vertices[i]);
                        vertices[i] = new Vector3((p.x + .5f) * Cells, (p.y + .5f) * Cells, 0);
                    }
                    for (int i = 0; i < indices.Count; i += 3)
                        Fill(layer, vertices[indices[i]], vertices[indices[i + 1]], vertices[indices[i + 2]]);
                    if (!drive) continue;
                    // A wheel, leg or carrier can move independently. Select
                    // one struck piece rather than painting the gaps between.
                    for (int j = 0; j < layer.Length; j++)
                    {
                        if (!layer[j]) continue;
                        float x = (j % Cells + .5f - Cells / 2) * width;
                        float y = (j / Cells + .5f - Cells / 2) * height;
                        float d = x * x + y * y;
                        if (d >= nearest) continue;
                        nearest = d;
                        attachment = filter.transform;
                    }
                    if (attachment == filter.transform) Array.Copy(layer, mask, layer.Length);
                }
                return new MetalPrint(mask);
            }

            private static void Fill(bool[] mask, Vector2 a, Vector2 b, Vector2 c)
            {
                if (b.y < a.y) (a, b) = (b, a);
                if (c.y < b.y) (b, c) = (c, b);
                if (b.y < a.y) (a, b) = (b, a);
                int begin = Mathf.Max(0, Mathf.CeilToInt(a.y - .5f));
                int end = Mathf.Min(Cells, Mathf.CeilToInt(c.y - .5f));
                static float Edge(Vector2 p, Vector2 q, float y) =>
                    p.x + (q.x - p.x) * ((y - p.y) / (q.y - p.y));
                for (int y = begin; y < end; y++)
                {
                    float row = y + .5f;
                    float u = Edge(a, c, row);
                    float v = row < b.y ? Edge(a, b, row) : Edge(b, c, row);
                    int left = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(u, v) - .5f));
                    int right = Mathf.Min(Cells, Mathf.CeilToInt(Mathf.Max(u, v) - .5f));
                    for (int x = left; x < right; x++) mask[y * Cells + x] = true;
                }
            }
        }
    }
}
