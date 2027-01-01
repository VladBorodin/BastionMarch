using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.Rendering;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationModel
    {
        // A single strip mesh follows the actual ordered panel endpoints.
        // The small transverse sections slide inward only at a recorded
        // contact. This is a visual dent, never a new collision surface.
        private sealed class Laminate
        {
            private const int Rows = 6;
            private readonly Mesh _mesh;
            private readonly Vector3[] _points;
            private readonly Color32[] _colors;
            private readonly float[] _indent;
            private readonly int[] _first;
            private readonly OpPanel[] _panels;

            internal Laminate(Transform root, OperationHull hull, Material finish)
            {
                _panels = new OpPanel[hull.Panels.Count];
                _first = new int[_panels.Length + 1];
                int n = 0;
                for (int i = 0; i < _panels.Length; i++)
                {
                    var p = _panels[i] = hull.Panels[i];
                    _first[i] = n;
                    n += 1 + Mathf.CeilToInt((float)(p.End - p.Start).Length / .091f);
                }
                _first[_panels.Length] = n;
                _indent = new float[n];
                _points = new Vector3[n * Rows];
                _colors = new Color32[_points.Length];
                var triangles = new int[(n - _panels.Length) * (Rows - 1) * 6];
                int k = 0;
                foreach (var panel in _panels)
                {
                    Build(panel);
                    for (int i = _first[panel.Id]; i < _first[panel.Id + 1] - 1; i++)
                    for (int j = 0; j < Rows - 1; j++)
                    {
                        int a = i * Rows + j;
                        triangles[k++] = a; triangles[k++] = a + 1; triangles[k++] = a + Rows + 1;
                        triangles[k++] = a; triangles[k++] = a + Rows + 1; triangles[k++] = a + Rows;
                    }
                }
                _mesh = new Mesh { name = "Showcase laminated belt" };
                _mesh.MarkDynamic();
                Commit();
                _mesh.SetTriangles(triangles, 0);
                var edge = Node(root, "Operation laminate").gameObject;
                edge.AddComponent<MeshFilter>().sharedMesh = _mesh;
                var render = edge.AddComponent<MeshRenderer>();
                render.sharedMaterial = finish;
                render.shadowCastingMode = ShadowCastingMode.Off;
                render.receiveShadows = false;
            }

            internal void Dent(OpScar hit)
            {
                if ((uint)hit.PanelId >= _panels.Length || !hit.External || hit.Mark is
                    OpMark.Patch or OpMark.Scorch or OpMark.Scratch) return;
                var panel = _panels[hit.PanelId];
                int start = _first[hit.PanelId], last = _first[hit.PanelId + 1] - 1;
                float r = Mathf.Max(.158f, (float)hit.Size * 1.777f);
                float load = hit.Mark switch
                {
                    OpMark.Hole => .49f, OpMark.Blast => .341f,
                    OpMark.Melt => .247f, OpMark.Ricochet => .104f, _ => .189f
                };
                var a = Local(panel.Start);
                var b = Local(panel.End);
                var at = Local(hit.Point);
                for (int i = start; i <= last; i++)
                {
                    var edge = Vector2.Lerp(a, b, (float)(i - start) / (last - start));
                    float f = Mathf.Clamp01(1 - Vector2.Distance(edge, at) / r);
                    float d = load * (.47f + .62f * r) * f * f * (3 - 2 * f);
                    float wave = .861f + .139f * Mathf.Cos(i * 2.71f);
                    _indent[i] = Mathf.Min(.87f, _indent[i] + d * wave);
                }
                Build(panel);
            }

            private void Build(OpPanel p)
            {
                var a = Local(p.Start);
                var b = Local(p.End);
                var inward = -Local(p.Normal);
                float gauge = .094f + p.Thickness * .00216f;
                int metal = p.Material switch
                {
                    OpPlate.Hardened => 0x91856e, OpPlate.Composite => 0x8e9b91, _ => 0x696e67
                };
                float incidence = Mathf.Clamp01(.49f - inward.y * .38f - inward.x * .118f);
                // The key light catches the sloping bonnet, while the
                // underside receives only a muted reflection from the road.
                float key = .598f + incidence * .442f;
                int first = _first[p.Id], last = _first[p.Id + 1] - 1;
                for (int i = first; i <= last; i++)
                {
                    var point = Vector2.Lerp(a, b, (float)(i - first) / (last - first));
                    float sink = _indent[i];
                    float d = Mathf.Clamp01(sink * 3.142f);
                    float polish = key * (.968f + .032f * Mathf.Cos(i * .331f + p.Id));
                    // Butt joint between adjacent ballistic panels. The
                    // fastening strip and the dent still use the same ends.
                    if (i == first || i == last) polish *= .64f;
                    // The rear plate resists deformation more than the rim.
                    // Dark backing appears between the split, bright edges.
                    void Edge(int row, float gap, float depth, int normal, int cut)
                    {
                        var position = point + inward * (gap * gauge + sink * (.621f + .379f * gap));
                        int index = i * Rows + row;
                        _points[index] = new Vector3(position.x, position.y, -2.81f - .04f * depth);
                        var source = ShowcaseBatch.Paint(normal);
                        var burned = ShowcaseBatch.Paint(cut);
                        _colors[index] = new Color32((byte)Mathf.Lerp(source.r * polish, burned.r, d),
                            (byte)Mathf.Lerp(source.g * polish, burned.g, d),
                            (byte)Mathf.Lerp(source.b * polish, burned.b, d), 255);
                    }
                    Edge(0, 0, 0, 0x726f61, 0x483225);
                    Edge(1, .132f, 1, 0xf3dbab, 0xeaac63);
                    Edge(2, .247f, 1, metal, 0x895432);
                    Edge(3, .683f, 1, metal, 0x403028);
                    Edge(4, .803f, .52f, 0x413e35, 0x1f1b18);
                    Edge(5, 1, .12f, 0x191f1e, 0x0d1113);
                }
            }

            internal void Commit()
            {
                _mesh.SetVertices(_points);
                _mesh.SetColors(_colors);
                _mesh.RecalculateBounds();
            }
        }
    }
}
