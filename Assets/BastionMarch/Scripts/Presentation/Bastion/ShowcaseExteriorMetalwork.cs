using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        private const int Ink = 0x171C1D;
        private const int Coal = 0x282E2B;
        private const int Shade = 0x383E39;
        private const int Steel = 0x565D56;
        private const int Bare = 0x85887B;
        private const int Rim = 0xBBB9A2;
        private const int Olive = 0x686D54;
        private const int Moss = 0x545B48;
        private const int Chalk = 0xD6CEAC;
        private const int Ochre = 0xCF8738;
        private const int Rust = 0x824A2B;
        private const int Amber = 0xFFC977;
        private const int Glow = 0xFFF0BB;

        private static Vector2 P(float x, float y) => new Vector2(x, y);
        private static Vector2 Polar(float a) => new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        private static Vector2 Left(Vector2 v) => P(-v.y, v.x);

        // The hull is assembled once in side elevation. Depth grows towards the observer (-Z).
        // Large parts are closed solids with hard bevel normals. Stencils and fine trim use
        // small coplanar faces at explicit offsets. No colliders, GameObjects per bolt or RNG.
        private sealed partial class Press
        {
            private readonly List<Vector3> _xyz = new List<Vector3>();
            private readonly List<Vector3> _normals = new List<Vector3>();
            private readonly List<Color32> _tints = new List<Color32>();
            private readonly List<int> _indices = new List<int>();

            private readonly List<(int first, int end, Color32 lit)> _lamps = new();

            public void Mount(Transform parent, string role, Material material, Lights lights = null)
            {
                if (_xyz.Count == 0) return;
                var mesh = new Mesh
                {
                    name = "Showcase " + role,
                    indexFormat = _xyz.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16
                };
                mesh.SetVertices(_xyz);
                mesh.SetNormals(_normals);
                mesh.SetColors(_tints);
                mesh.SetTriangles(_indices, 0);
                mesh.RecalculateBounds();

                var node = new GameObject(role) { layer = parent.gameObject.layer };
                node.transform.SetParent(parent, false);
                node.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = node.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;

                if (lights == null || _lamps.Count == 0) return;
                var lamps = _lamps;
                var color = _tints;
                lights.Register(powered =>
                {
                    if (mesh == null) return;
                    foreach (var lamp in lamps)
                        for (int i = lamp.first; i < lamp.end; i++)
                            color[i] = powered ? lamp.lit : Tint(Coal, 1f);
                    mesh.SetColors(color);
                });
            }

            // Opaque steel only uses RGB. Reserve the low alpha flag for
            // faces sprayed at the yard. Lamps, glass and running gear keep
            // their authored colour even when mounted over a painted panel.
            private const int Spray = 1 << 24;
            internal static int Coated(int rgb) => rgb | Spray;

            private static Color32 Tint(int rgb, float scale)
            {
                byte Channel(int shift) => (byte)Mathf.Min(255, ((rgb >> shift) & 255) * scale);
                return new Color32(Channel(16), Channel(8), Channel(0), (byte)((rgb & Spray) == 0 ? 255 : 0));
            }

            private void Add(Vector2 p, float depth, Vector3 normal, Color32 tint)
            {
                _xyz.Add(new Vector3(p.x, p.y, -depth));
                _normals.Add(normal);
                _tints.Add(tint);
            }

            private void Triangle(int a, int b, int c)
            {
                _indices.Add(a);
                _indices.Add(b);
                _indices.Add(c);
            }

            // Clockwise convex loops. A small vertical variation keeps wide plates legible in shade.
            private void Face(Vector2[] rim, float d, int color, float contrast, bool back = false)
            {
                float low = rim[0].y, high = rim[0].y;
                foreach (var p in rim)
                {
                    low = Mathf.Min(low, p.y);
                    high = Mathf.Max(high, p.y);
                }
                int first = _xyz.Count;
                float scale = contrast / Mathf.Max(.001f, high - low);
                for (int i = 0; i < rim.Length; i++)
                {
                    var p = rim[i];
                    var tint = Tint(color, back ? .57f : 1 + (p.y - high) * scale);
                    Add(p, d, back ? Vector3.forward : Vector3.back, tint);
                    if (i < 2) continue;
                    if (back) Triangle(first, first + i, first + i - 1);
                    else Triangle(first, first + i - 1, first + i);
                }
            }

            private void Wall(Vector2[] front, Vector2[] rear, float d, float z, int color, bool bevel)
            {
                for (int i = 0, j = front.Length - 1; i < front.Length; j = i++)
                {
                    int start = _xyz.Count;
                    Vector2 edge = front[j] - front[i], bevelStep = rear[j] - front[j];
                    var normal = Vector3.Cross(new Vector3(edge.x, edge.y, 0),
                        new Vector3(bevelStep.x, bevelStep.y, d - z)).normalized;
                    var tint = Tint(color, bevel ? 1f + .32f * normal.y - .1f * normal.x : .63f);
                    Add(front[i], d, normal, tint);
                    Add(front[j], d, normal, tint);
                    Add(rear[j], z, normal, tint);
                    Add(rear[i], z, normal, tint);
                    Triangle(start, start + 1, start + 2);
                    Triangle(start, start + 2, start + 3);
                }
            }

            public void Plate(float d, int color, float thickness, float bevel, params Vector2[] loop)
            {
                // Inset each vertex by intersecting the two offset edge lines.
                float signedArea = 0;
                for (int i = 0, j = loop.Length - 1; i < loop.Length; j = i++)
                    signedArea += loop[j].x * loop[i].y - loop[i].x * loop[j].y;
                if (signedArea > 0) System.Array.Reverse(loop);
                if (thickness <= 0)
                {
                    Face(loop, d, color, 0);
                    return;
                }
                var front = loop;
                if (bevel > 0)
                {
                    front = new Vector2[loop.Length];
                    for (int i = 0; i < loop.Length; i++)
                    {
                        var a = (loop[i] - loop[(i + loop.Length - 1) % loop.Length]).normalized;
                        var b = (loop[(i + 1) % loop.Length] - loop[i]).normalized;
                        front[i] = loop[i] - Left(a + b) * (bevel / Mathf.Max(.08f, 1 + Vector2.Dot(a, b)));
                    }
                    Wall(front, loop, d, d - bevel, color, true);
                }
                Face(front, d, color, .22f);
                if (thickness > bevel) Wall(loop, loop, d - bevel, d - thickness, color, false);
                Face(loop, d - thickness, color, 0, true);
            }

            // Rectangles use opposing corners rather than size so nested seams share exact edges.
            public void Panel(float x, float y, float r, float t, float d, int color,
                float cut = .1f, float bevel = .04f, float thickness = .16f)
            {
                cut = Mathf.Min(cut, Mathf.Min(t - y, r - x) * .45f);
                // The short straight edge between two corners must survive the inset.
                float clearance = Mathf.Min(t - y, r - x) * .5f - cut;
                bevel = Mathf.Min(bevel, Mathf.Min(cut * .73f, clearance * 2f));
                Plate(d, color, thickness, bevel,
                    P(x, y + cut), P(x, t - cut), P(x + cut, t), P(r - cut, t),
                    P(r, t - cut), P(r, y + cut), P(r - cut, y), P(x + cut, y));
            }

            public void Box(float x, float y, float r, float t, float d, int color)
            {
                Face(new[] { P(x,y), P(x,t), P(r,t), P(r,y) }, d, color, 0);
            }

            public void Lamp(float x, float y, float r, float t, float d, int color)
            {
                int first = _tints.Count;
                Box(x, y, r, t, d, color);
                _lamps.Add((first, _tints.Count, Tint(color, 1f)));
            }

            public void Bar(Vector2 a, Vector2 b, float width, float d, int color, float bevel = 0)
            {
                var n = Left((b - a).normalized) * (.5f * width);
                Plate(d, color, 2 * bevel, bevel, a + n, b + n, b - n, a - n);
            }

            public void Disk(float x, float y, float radius, float d, int color,
                int sides = 12, float bevel = 0, float thickness = 0)
            {
                var loop = new Vector2[sides];
                for (int i = 0; i < sides; i++)
                    loop[i] = P(x, y) + Polar(-i * (Mathf.PI * 2 / sides)) * radius;
                Plate(d, color, thickness, bevel, loop);
            }

            public void Tube(float l, float r, float y, float d, float radius, int color)
            {
                const int segments = 16;
                int first = _xyz.Count;
                for (int i = 0; i < segments; i++)
                {
                    var v = Polar(i * 2 * Mathf.PI / segments);
                    var n = new Vector3(0, v.x, -v.y);
                    var tint = Tint(color, 1 + .26f * v.x);
                    Add(P(l, y + v.x * radius), d + v.y * radius, n, tint);
                    Add(P(r, y + v.x * radius), d + v.y * radius, n, tint);
                }
                int caps = _xyz.Count;
                for (int i = 0; i < segments; i++)
                {
                    int a = i * 2, b = (i + 1) % segments * 2;
                    Triangle(first + a, first + a + 1, first + b + 1);
                    Triangle(first + a, first + b + 1, first + b);
                    var v = Polar(i * 2 * Mathf.PI / segments);
                    var end = Tint(color, .76f);
                    Add(P(l, y + v.x * radius), d + v.y * radius, Vector3.left, end);
                    Add(P(r, y + v.x * radius), d + v.y * radius, Vector3.right, end);
                    if (i < 2) continue;
                    Triangle(caps, caps + a - 2, caps + a);
                    Triangle(caps + 1, caps + a + 1, caps + a - 1);
                }
            }

            public void Stud(float x, float y, float d, float radius = .045f)
            {
                Disk(x, y - radius * .28f, radius * 1.38f, d, Coal, 6);
                Disk(x, y + radius * .12f, radius * .91f, d + .005f, Bare, 6);
                Box(x - radius * .62f, y + radius * .38f, x + radius * .62f, y + radius * .88f, d + .01f, Rim);
            }

            public void Studs(Vector2 a, Vector2 b, int count, float d, float radius = .045f)
            {
                for (int j = 0; j < count; j++)
                {
                    var p = Vector2.Lerp(a, b, j / (count - 1f));
                    Stud(p.x, p.y, d, radius);
                }
            }

            public void Pipe(float d, int color, float radius, params Vector2[] path)
            {
                for (int i = 1; i < path.Length; i++)
                {
                    var a = path[i - 1];
                    var b = path[i];
                    var offset = P(.24f, -.75f) * radius;
                    Bar(a + offset, b + offset, 2.5f * radius, d - .012f, Ink);
                    Bar(a, b, 2 * radius, d, color, radius * .45f);
                    Bar(a - offset * .65f, b - offset * .65f, radius * .32f, d + .004f, Rim);
                }
                for (int i = 1; i < path.Length - 1; i++)
                    Disk(path[i].x, path[i].y, radius * 1.07f, d + .008f, color, 8);
            }
        }
    }
}
