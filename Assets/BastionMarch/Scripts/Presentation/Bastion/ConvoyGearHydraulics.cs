using System.Collections.Generic;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        private const int HoseSides = 8;
        private const int HoseSegments = 14;

        private static bool Crimp(int i) => i <= 2 || i >= HoseSegments - 2;
        private static float AlongHose(int i) => Mathf.SmoothStep(0, 1, (float)i / HoseSegments);

        private sealed partial class Press
        {
            // Fixed topology and material coordinates. The articulated carrier
            // supplies the final positions and normals immediately after mounting.
            internal void HydraulicCircuit(int count)
            {
                for (int line = 0; line < count; line++)
                for (int i = 0; i <= HoseSegments; i++)
                {
                    int first = _xyz.Count;
                    bool clamp = Crimp(i);
                    for (int j = 0; j < HoseSides; j++)
                    {
                        int tint = clamp ? 0x99774d : j == 1 ? 0x54554b : 0x242625;
                        Add(P(1.5f * AlongHose(i), .025f * j), -1, Vector3.back, Tint(tint, 1));
                        if (i == 0) continue;
                        int left = first + j, right = first + (j + 1) % HoseSides;
                        Triangle(left - HoseSides, left, right);
                        Triangle(left - HoseSides, right, right - HoseSides);
                    }
                }
            }
        }

        internal sealed partial class ConvoyGear
        {
            // One mesh for all flexible lines, regardless of the wheel count.
            // Every end terminates at the same local port used by the fitting.
            private readonly List<Hose> _hoses = new();
            private Mesh _lines;
            private Vector3[] _hosePoints, _hoseNormals;

            private sealed class Hose
            {
                private static readonly Vector2[] Section = MakeSection();
                private readonly float _depth, _length, _side;
                private Vector2 _a, _b;
                internal bool Dirty { get; private set; }

                internal Hose(ConvoyGear owner, float depth, float length, float side)
                {
                    owner._hoses.Add(this);
                    _depth = depth;
                    _length = length;
                    _side = side;
                }

                private static Vector2[] MakeSection()
                {
                    var r = new Vector2[HoseSides];
                    for (int i = 0; i < r.Length; i++) r[i] = Polar(2 * Mathf.PI * i / HoseSides);
                    return r;
                }

                internal void Between(Vector2 a, Vector2 b)
                {
                    Dirty = _a != a || _b != b;
                    if (!Dirty) return;
                    _a = a;
                    _b = b;
                }

                internal void Bend(Vector3[] points, Vector3[] normals, int line)
                {
                    int index = line * (HoseSegments + 1) * HoseSides;
                    var span = _b - _a;
                    // Approximate a constant-length quadratic arc. At full
                    // compression its sag approaches half the free length.
                    // Near straight it tends to sqrt(3)/4 of the slack chord.
                    float gap = span.magnitude;
                    float factor = .5f - .067f * Mathf.Clamp01(gap / _length);
                    float bow = factor * Mathf.Sqrt(Mathf.Max(.0225f, _length * _length - span.sqrMagnitude));
                    var slack = Left(span) * (_side * bow / Mathf.Max(gap, .001f));
                    for (int i = 0; i <= HoseSegments; i++)
                    {
                        float t = AlongHose(i);
                        var p = _a + span * t + slack * (4 * t * (1 - t));
                        var across = Left((span + slack * (4 - 8 * t)).normalized);
                        float radius = Crimp(i) ? .043f : .033f;
                        foreach (var r in Section)
                        {
                            var n = new Vector3(across.x * r.x, across.y * r.x, -r.y);
                            normals[index] = n;
                            points[index++] = new Vector3(p.x, p.y, -_depth) + n * radius;
                        }
                    }
                }
            }

            private void Flex()
            {
                if (_lines == null)
                {
                    var die = new Press();
                    die.HydraulicCircuit(_hoses.Count);
                    _lines = Mount("Convoy hydraulics", die).GetComponent<MeshFilter>().sharedMesh;
                    _lines.MarkDynamic();
                    _hosePoints = _lines.vertices;
                    _hoseNormals = _lines.normals;
                    _lines.SetUVs(2, _hosePoints);
                }
                bool moved = false;
                for (int i = 0; i < _hoses.Count; i++)
                {
                    var line = _hoses[i];
                    if (!line.Dirty) continue;
                    moved = true;
                    line.Bend(_hosePoints, _hoseNormals, i);
                }
                if (!moved) return;
                _lines.SetVertices(_hosePoints);
                _lines.SetNormals(_hoseNormals);
            }
        }
    }
}
