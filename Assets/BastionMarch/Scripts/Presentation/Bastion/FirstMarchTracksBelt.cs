using System;
using BastionMarch.Simulation.Bastions;
using UnityEngine;
using UnityEngine.Rendering;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class MarchTrack
        {
            // Clockwise pin path starting at the foremost ground contact. The
            // sprocket, idler and loaded rollers share a .70 pin-line radius.
            private sealed class Circuit
            {
                private readonly Vector2[] _samples;
                private readonly float[] _lengths;
                private int _last;
                internal float CrownStart { get; private set; }
                private float _crownEnd;
                internal float Length => _lengths[_last];

                internal Circuit(int wheels)
                {
                    _samples = new Vector2[72 + wheels * 4];
                    _lengths = new float[_samples.Length];
                }

                private void Append(Vector2 next)
                {
                    float d = Vector2.Distance(_samples[_last], next);
                    if (d < .00001f) return;
                    _samples[_last + 1] = next;
                    _lengths[_last + 1] = _lengths[_last] + d;
                    _last++;
                }

                private void Arc(Vector2 centre, float from, float to, int segments)
                {
                    for (int i = 1; i <= segments; i++)
                        Append(centre + Polar(Mathf.Lerp(from, to, i / (float)segments)) * PitchRadius);
                }

                internal void Fit(Vector2[] axles, Vector2 drive, Vector2 idler, Func<float, float> ground)
                {
                    const float quarter = Mathf.PI * .5f;
                    Vector2 aft = axles[0], fore = axles[axles.Length - 1];
                    _last = 0;
                    _samples[0] = fore + Vector2.down * PitchRadius;
                    for (int i = axles.Length - 2; i >= 0; i--)
                    {
                        // A taut shoe bridges a hollow. At a local crest insert
                        // an extra contact rather than cutting through the road.
                        if (ground != null)
                        {
                            Vector2 mid = (axles[i] + axles[i + 1]) * .5f;
                            float crown = ground(mid.x) + ShoeHeight;
                            if (crown > mid.y - PitchRadius + .001f)
                                Append(P(mid.x, crown));
                        }
                        Append(axles[i] + Vector2.down * PitchRadius);
                    }

                    float rearAngle = -quarter - Mathf.Atan2(drive.y - aft.y, aft.x - drive.x);
                    Arc(aft, -quarter, rearAngle, 6);
                    Append(drive + Polar(rearAngle) * PitchRadius);
                    Arc(drive, rearAngle, -3 * quarter, 24);

                    // A small catenary between the individual return rollers.
                    CrownStart = Length;
                    float x = drive.x;
                    for (int i = 2; i <= axles.Length; i += 2)
                    {
                        float end = i == axles.Length ? idler.x : (axles[i - 1].x + axles[i].x) / 2;
                        // When this bogie rises into the parked hull the lower
                        // span shortens. Take up slack on the unloaded return
                        // run while leaving both carrier contacts in place.
                        const float neutral = -(float)FirstMarchRoad.Clearance + ShoeHeight + PitchRadius;
                        float lift = (axles[i - 2].y + axles[i - 1].y) * .5f - neutral;
                        float sag = .15f + Mathf.Min(.41f, Mathf.Max(0, .9f * lift));
                        for (int j = 1; j <= 4; j++)
                        {
                            float t = j * .25f;
                            Append(P(Mathf.Lerp(x, end, t), CrownY - sag * t * (1 - t)));
                        }
                        x = end;
                    }
                    _crownEnd = Length;

                    float frontAngle = -quarter + Mathf.Atan2(idler.y - fore.y, idler.x - fore.x);
                    Arc(idler, quarter, frontAngle, 24);
                    Append(fore + Polar(frontAngle) * PitchRadius);
                    Arc(fore, frontAngle, -quarter, 6);
                }

                internal Vector2 Pin(float s, float restLength)
                {
                    // Only the unloaded upper span takes up the small length
                    // change. On the road the pitch stays fixed in either gear.
                    if (s >= restLength) s -= restLength;
                    if (s > CrownStart)
                    {
                        float slack = restLength - Length;
                        float restEnd = _crownEnd + slack;
                        s = s >= restEnd ? s - slack :
                            Mathf.Lerp(CrownStart, _crownEnd, (s - CrownStart) / (restEnd - CrownStart));
                    }

                    int lo = 0, hi = _last;
                    while (hi > lo + 1)
                    {
                        int mid = (lo + hi) / 2;
                        if (_lengths[mid] > s) hi = mid;
                        else lo = mid;
                    }
                    return Vector2.Lerp(_samples[lo], _samples[hi],
                        (s - _lengths[lo]) / (_lengths[hi] - _lengths[lo]));
                }
            }

            // One mesh per moving chain. Replicate a single pressed shoe once.
            // Every pair of neighbours subsequently shares a pin position.
            private sealed class Belt
            {
                private readonly Mesh _mesh;
                private readonly Vector3[] _template, _points;
                private readonly int _pinStart;
                internal int Count { get; }

                internal Belt(Transform shape, int count, float left, float right, int pinStart)
                {
                    Count = count;
                    _pinStart = pinStart;
                    _mesh = shape.GetComponent<MeshFilter>().sharedMesh;
                    _template = _mesh.vertices;
                    var paint = _mesh.colors32;
                    var normals = _mesh.normals;
                    var triangles = _mesh.triangles;
                    _points = new Vector3[count * _template.Length];
                    var colors = new Color32[_points.Length];
                    var faces = new Vector3[_points.Length];
                    var rest = new Vector3[_points.Length];
                    var indices = new int[triangles.Length * count];
                    var bare = ShowcaseBatch.Paint(Bare);
                    var stripe = ShowcaseBatch.Paint(Ochre);
                    for (int i = 0; i < count; i++)
                    {
                        int offset = _template.Length * i;
                        for (int j = 0; j < _template.Length; j++)
                        {
                            // One ochre inspection stripe every few links.
                            var tint = paint[j];
                            if (i % 11 == 2 && tint.r == bare.r && tint.g == bare.g && tint.b == bare.b)
                                tint = stripe;
                            colors[offset + j] = tint;
                            faces[offset + j] = normals[j];
                            rest[offset + j] = new Vector3(_template[j].x + i, _template[j].y, 1);
                        }
                        for (int j = 0; j < triangles.Length; j++)
                            indices[i * triangles.Length + j] = offset + triangles[j];
                    }
                    _mesh.Clear();
                    _mesh.MarkDynamic();
                    _mesh.SetVertices(_points);
                    _mesh.SetNormals(faces);
                    _mesh.SetColors(colors);
                    _mesh.SetUVs(2, rest);
                    _mesh.SetTriangles(indices, 0, false);
                    _mesh.bounds = new Bounds(new Vector3((left + right) * .5f, -1.5f, -1.2f),
                        new Vector3(right - left + .2f, 4, 2));
                }

                internal void Pose(Circuit path, float phase, float pitch, float restLength)
                {
                    Vector2 start = path.Pin(phase, restLength);
                    Vector2 a = start;
                    int index = 0;
                    for (int i = 1; i <= Count; i++)
                    {
                        var b = i == Count ? start : path.Pin(phase + pitch * i, restLength);
                        Vector2 along = (b - a) / pitch;
                        Vector2 outwards = Left(along.normalized);
                        for (int j = 0; j < _pinStart; j++)
                        {
                            var v = _template[j];
                            _points[index++] = new Vector3(a.x + along.x * v.x + outwards.x * v.y,
                                a.y + along.y * v.x + outwards.y * v.y, v.z);
                        }
                        // The pin is a free circular bushing. Translate its
                        // cap without stretching the race or turning its normal
                        // field as the outer shoe bends around the sprocket.
                        for (int j = _pinStart; j < _template.Length; j++)
                        {
                            var v = _template[j];
                            _points[index++] = new Vector3(a.x + v.x, a.y + v.y, v.z);
                        }
                        a = b;
                    }
                    _mesh.SetVertices(_points, 0, _points.Length, MeshUpdateFlags.DontRecalculateBounds);
                }
            }
        }
    }
}
