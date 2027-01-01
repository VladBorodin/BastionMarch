using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        private sealed partial class Press
        {
            internal int VertexCount => _xyz.Count;

            // Turn a radial section around the axle. Depth increases towards
            // the viewer. An open centre is useful for tyres and bearing races.
            // Neighbouring rings share their vertices, so a rounded shoulder
            // catches light continuously as the rigid assembly turns.
            internal void Turned(Vector2 axis, int sides,
                params (float radius, float depth, int finish)[] profile)
            {
                int first = _xyz.Count;
                bool cap = profile[0].radius == 0;
                if (cap)
                {
                    Add(axis, profile[0].depth, Vector3.back, Tint(profile[0].finish, 1));
                    first++;
                }
                int start = cap ? 1 : 0;
                for (int i = start; i < profile.Length; i++)
                {
                    var p = profile[i];
                    var a = profile[Mathf.Max(0, i - 1)];
                    var b = profile[Mathf.Min(i + 1, profile.Length - 1)];
                    var normal = P(a.depth - b.depth, a.radius - b.radius).normalized;
                    var tint = Tint(p.finish, 1);
                    for (int j = 0; j < sides; j++)
                    {
                        var r = Polar(-j * (2 * Mathf.PI / sides));
                        Add(axis + r * p.radius, p.depth, new Vector3(r.x * normal.x, r.y * normal.x, normal.y), tint);
                        int left = first + j, right = first + (j + 1) % sides;
                        if (i > start)
                        {
                            Triangle(left - sides, left, right);
                            Triangle(left - sides, right, right - sides);
                        }
                        else if (cap) Triangle(first - 1, left, right);
                    }
                    first += sides;
                }
            }

            // Serviceable cap. The grease recess sits below the bright retaining
            // ring. No independent objects or materials for the nut and washer.
            internal void LoadPin(Vector2 axis, float radius, float d, int finish)
            {
                float lip = radius * .22f;
                Turned(axis, 16, (0, d, Coal), (radius * .57f, d, Ink),
                    (radius * .70f, d + lip, finish), (radius * .86f, d + lip, finish),
                    (radius, d - lip, Shade));
                Disk(axis.x, axis.y, radius * .53f, d + lip * 1.5f, Bare, 6, radius * .114f, lip * 2);
                Disk(axis.x, axis.y, radius * .215f, d + lip * 1.6f, Coal, 6);
            }

            // Continuous wire around either a damper or a field core.
            // Both ends disappear below the collars.
            internal void Coil(Vector2 a, Vector2 b, float d, float radius, float wire, int turns, int finish)
            {
                const int sides = 6;
                int steps = turns * 12;
                float rise = Vector2.Distance(a, b) / (turns * 2 * Mathf.PI);
                Vector3 along = (b - a).normalized;
                Vector3 across = -Left(along);
                for (int i = 0; i <= steps; i++)
                {
                    int first = _xyz.Count;
                    var r = Polar(i * Mathf.PI / 6);
                    var radial = across * r.x + Vector3.back * r.y;
                    var tangent = along * rise - across * (r.y * radius) + Vector3.back * (r.x * radius);
                    var other = Vector3.Cross(tangent, radial).normalized;
                    var centre = (Vector3)Vector2.Lerp(a, b, (float)i / steps) + Vector3.back * d + radial * radius;
                    var tint = Tint(finish, .73f + .27f * r.y);
                    for (int j = 0; j < sides; j++)
                    {
                        var ring = Polar(j * (2 * Mathf.PI / sides));
                        var n = radial * ring.x + other * ring.y;
                        var p = centre + n * wire;
                        Add(p, -p.z, n, tint);
                        if (i == 0) continue;
                        int left = first + j, right = first + (j + 1) % sides;
                        Triangle(left - sides, right - sides, right);
                        Triangle(left - sides, right, left);
                    }
                }
            }
        }
    }
}
