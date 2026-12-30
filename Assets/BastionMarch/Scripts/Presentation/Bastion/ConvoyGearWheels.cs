using System;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class ConvoyGear
        {
            private sealed class Axle
            {
                private const float Radius = 1.064f;
                private readonly float _x, _phase;
                private readonly Transform _tyre, _knuckle;
                private readonly Vector2 _anchor, _damper;
                private readonly Ram _arm, _strut;

                internal Axle(ConvoyGear owner, Press frame, int index, float x)
                {
                    _x = x;
                    // A change elsewhere in the workshop must not spin the
                    // surviving wheels or repaint their rim markings.
                    int slot = Mathf.FloorToInt(x / Pitch);
                    _phase = slot * 137.5f;
                    _tyre = owner.Mount("Convoy axle " + index, Tyre(slot));
                    _knuckle = owner.Mount("Convoy hub " + index, Hub());
                    _anchor = P(x - .866f, -.324f);
                    _damper = P(x + .542f, -.354f);
                    _arm = new Ram(owner, .952f, 1.61f, Moss);
                    _strut = new Ram(owner, .717f, 1.55f, 0x9b683a);

                    // Carrier rail, independent spring towers and mud flaps.
                    frame.Panel(x - 1.31f, -.69f, x + 1.31f, -.14f, .866f, Coal, .129f);
                    frame.Panel(x - 1.092f, -.51f, x + .861f, -.031f, 1.41f, Steel, .087f);
                    frame.Box(x - 1, -.199f, x + .781f, -.131f, 1.42f, Bare);
                    frame.Box(x - .576f, -.426f, x + .277f, -.288f, 1.442f, Ink);
                    for (int j = 0; j < 4; j++)
                        frame.Box(x - .549f + .2f * j, -.387f, x - .415f + .2f * j, -.327f, 1.45f, BrassTrim);
                    frame.Plate(1.02f, 0x37362f, .085f, .034f, P(x - 1.39f, -.369f),
                        P(x - 1.04f, -.369f), P(x - 1.241f, -1.381f), P(x - 1.437f, -1.472f));
                    frame.Stud(x - 1.245f, -.486f, 1.08f, .061f);
                }

                internal void Roll(float distance, Vector3 axis, Func<float, float> ground)
                {
                    // The intersection is measured on the suspension axis. On
                    // a slope the tyre's radius is normal to the road instead.
                    float slope = (ground(_x + .16f) - ground(_x - .16f)) / .32f;
                    float lift = Radius * Mathf.Sqrt(1 + slope * slope);
                    var hub = P(_x, ground(_x) + lift);
                    float roll = distance / Radius + Mathf.Atan2(axis.y, axis.x);
                    _tyre.localPosition = _knuckle.localPosition = hub;
                    _tyre.localRotation = Quaternion.AngleAxis(_phase - roll * Mathf.Rad2Deg, Vector3.forward);
                    _arm.Between(_anchor, hub);
                    _strut.Between(_damper, hub + P(.11f, .112f));
                }

                private const int BrassTrim = 0xc79652;

                private static Press Tyre(int index)
                {
                    var m = new Press();
                    m.Disk(0, 0, .978f, 1.024f, 0x272623, 56, .09f, .76f);
                    // Siped tread blocks with alternating shoulders, exposed
                    // sidewall, moulding rings, bead and the rim locking lugs.
                    for (int j = 0; j < 32; j++)
                    {
                        var r = Polar(j * Mathf.PI / 16);
                        var n = Left(r);
                        float baseRadius = j % 2 == 0 ? .869f : .912f;
                        m.Plate(1.046f, j % 2 == 0 ? 0x393834 : 0x302f2b, .65f, .022f,
                            r * baseRadius - n * .062f, r * Radius - n * .077f,
                            r * Radius + n * .088f, r * baseRadius + n * .041f);
                        m.Bar(r * 1.019f - n * .058f, r * 1.019f + n * .071f, .023f, 1.052f,
                            j % 3 == 0 ? 0x65594a : 0x524b3e);
                        if (j % 2 == 0)
                            m.Bar(r * .878f - n * .037f, r * .98f + n * .012f, .024f, 1.068f, Ink);
                    }
                    m.Disk(0, 0, .851f, 1.06f, 0x3e3b34, 48);
                    m.Disk(0, 0, .825f, 1.07f, 0x242421, 48);
                    m.Disk(0, 0, .744f, 1.082f, Ink, 44);
                    m.Disk(0, 0, .701f, 1.119f, Bare, 44, .037f, .17f);
                    m.Disk(0, 0, .632f, 1.14f, index % 4 == 2 ? 0x8c5a36 : 0x666a58, 44);
                    m.Disk(0, 0, .568f, 1.17f, Shade, 40);
                    for (int j = 0; j < 10; j++)
                    {
                        var v = Polar(j * Mathf.PI / 5);
                        var n = Left(v);
                        m.Plate(1.2f, Steel, .068f, .017f, v * .242f - n * .073f,
                            v * .61f - n * .079f, v * .61f + n * .057f, v * .242f + n * .087f);
                        m.Disk(v.x * .644f, v.y * .644f, .039f, 1.224f, Ink, 6);
                        m.Disk(v.x * .644f, v.y * .644f, .024f, 1.231f, Rim, 6);
                        var hole = Polar((j + .5f) * Mathf.PI / 5) * .468f;
                        m.Disk(hole.x, hole.y, .078f, 1.22f, Ink, 10);
                        m.Disk(hole.x, hole.y, .041f, 1.23f, 0x292a26, 8);
                    }
                    m.Disk(0, 0, .374f, 1.28f, Bare, 24, .034f, .132f);
                    m.Disk(0, 0, .319f, 1.295f, Coal, 16);
                    m.Bar(P(.395f, 0), P(.731f, 0), .106f, 1.32f, index % 3 == 1 ? Chalk : Ochre);
                    m.Bar(P(.772f, 0), P(.837f, 0), .103f, 1.33f, Bare);
                    return m;
                }

                private static Press Hub()
                {
                    var m = new Press();
                    m.Disk(0, 0, .287f, 1.75f, Steel, 16, .046f, .413f);
                    m.Disk(0, 0, .207f, 1.769f, Coal, 12);
                    m.Disk(0, 0, .139f, 1.79f, 0x896e4d, 8);
                    m.Stud(0, 0, 1.816f, .078f);
                    for (int i = 0; i < 6; i++)
                    {
                        var point = Polar(i * Mathf.PI / 3) * .183f;
                        m.Disk(point.x, point.y, .02f, 1.807f, Rim, 6);
                    }
                    return m;
                }
            }
        }
    }
}
