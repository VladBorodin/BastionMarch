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
                private readonly Transform _tyre, _knuckle, _band;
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
                    _band = owner.Mount("Convoy tread " + index, RunningBand());
                    _anchor = P(x - .866f, -.324f);
                    _damper = P(x + .542f, -.354f);
                    _arm = new Ram(owner, .952f, 1.61f, Moss);
                    _strut = new Ram(owner, .717f, 1.55f, 0x9b683a);

                    // Carrier rail, independent spring towers and mud flaps.
                    frame.Panel(x - 1.31f, -.69f, x + 1.31f, -.14f, .866f, Coal, .129f);
                    frame.Panel(x - .981f, -.205f, x + .784f, -.031f, 1.39f, Steel, .054f);
                    frame.Plate(1.41f, Steel, .196f, .047f, P(x - 1.092f, -.031f),
                        P(x - .463f, -.031f), P(x - .701f, -.467f), P(x - 1.092f, -.467f));
                    frame.Plate(1.41f, Steel, .196f, .047f, P(x + .24f, -.031f),
                        P(x + .861f, -.031f), P(x + .861f, -.46f), P(x + .478f, -.46f));
                    frame.Box(x - .625f, -.171f, x + .38f, -.061f, 1.442f, Ink);
                    for (int j = 0; j < 4; j++)
                        frame.Box(x - .552f + .222f * j, -.142f, x - .393f + .222f * j, -.088f, 1.45f, BrassTrim);
                    frame.Plate(1.02f, 0x37362f, .085f, .034f, P(x - 1.39f, -.369f),
                        P(x - 1.04f, -.369f), P(x - 1.241f, -1.381f), P(x - 1.437f, -1.472f));
                    frame.Stud(x - 1.245f, -.486f, 1.08f, .061f);
                }

                // At the narrowest groove the angular pitch is .28 rad.
                // Above half a pitch per frame, identical cuts would appear
                // to crawl backwards. Cover them with the averaged rubber.
                internal static float Exposure(float advance) =>
                    Mathf.SmoothStep(0, 1, Mathf.Clamp01((Mathf.Abs(advance) / Radius - .055f) / .079f));

                internal void Roll(float distance, Vector3 axis, Func<float, float> ground, float blur)
                {
                    // The intersection is measured on the suspension axis. On
                    // a slope the tyre's radius is normal to the road instead.
                    float slope = (ground(_x + .16f) - ground(_x - .16f)) / .32f;
                    float lift = Radius * Mathf.Sqrt(1 + slope * slope);
                    var hub = P(_x, ground(_x) + lift);
                    // Positive travel turns the rim clockwise, so the bottom
                    // tread moves aft relative to the chassis. Never slow the
                    // rotation to compensate for the wagon-wheel illusion.
                    float roll = distance / Radius + Mathf.Atan2(axis.y, axis.x);
                    _band.localPosition = _tyre.localPosition = _knuckle.localPosition = hub;
                    _band.localRotation = _tyre.localRotation =
                        Quaternion.AngleAxis(_phase - roll * Mathf.Rad2Deg, Vector3.forward);
                    float scale = Mathf.Lerp(.786f, 1, blur);
                    _band.localScale = new Vector3(scale, scale, 1);
                    _arm.Between(_anchor, hub);
                    _strut.Between(_damper, hub + P(.11f, .112f));
                }

                private const int BrassTrim = 0xc79652;

                private static Press RunningBand()
                {
                    // Only the narrow rubber cuts are behind this band.
                    // Large shoulders and inspection marks stay in front.
                    var m = new Press();
                    m.Disk(0, 0, Radius + .004f, 1.072f, 0x383630, 64);
                    m.Disk(0, 0, 1.021f, 1.074f, 0x423e36, 64);
                    m.Disk(0, 0, .977f, 1.076f, 0x302e29, 64);
                    return m;
                }

                private static Press Tyre(int index)
                {
                    var m = new Press();
                    m.Disk(0, 0, .97f, 1.024f, 0x272623, 56, .09f, .76f);
                    // Offset the siping in each group of four. Keep all outer
                    // corners at the rolling radius, even with broad lugs.
                    const float sector = Mathf.PI * 2 / 5;
                    for (int j = 0; j < 20; j++)
                    {
                        var r = Polar((j + (j % 2 == 0 ? 0 : .10f)) * sector / 4);
                        var n = Left(r);
                        float radius = j % 2 == 0 ? .835f : .862f;
                        m.Plate(1.046f, j % 2 == 0 ? 0x484742 : 0x393833, .65f, .022f,
                            r * radius - n * .093f, r * 1.056f - n * .124f,
                            r * Radius, r * 1.056f + n * .125f, r * radius + n * .06f);
                        m.Bar(r * 1.018f - n * .081f, r * 1.018f + n * .086f, .032f, 1.052f, 0x72685a);
                        m.Bar(r * .903f - n * .078f, r * 1.028f + n * .024f, .034f, 1.068f, Ink);
                    }
                    m.Disk(0, 0, .877f, 1.09f, 0x242421, 56);
                    m.Disk(0, 0, .813f, 1.092f, 0x504d43, 52);
                    m.Disk(0, 0, .785f, 1.096f, Ink, 52);
                    m.Disk(0, 0, .713f, 1.119f, Rim, 48, .029f, .17f);
                    m.Disk(0, 0, .648f, 1.14f, index % 4 == 2 ? 0x98633e : 0x767660, 44);
                    m.Disk(0, 0, .586f, 1.17f, Ink, 40);
                    for (int j = 0; j < 5; j++)
                    {
                        var v = Polar(j * sector);
                        var n = Left(v);
                        // Five shoulder reinforcements follow the five cast
                        // spokes. At full speed these pass at under 9 Hz.
                        m.Plate(1.104f, 0x60594d, .035f, .014f, v * .838f - n * .116f,
                            v * .978f - n * .105f, v * .978f + n * .064f, v * .838f + n * .151f);
                        m.Plate(1.21f, Bare, .068f, .023f, v * .215f - n * .10f,
                            v * .60f - n * .167f, v * .60f + n * .119f, v * .215f + n * .107f);
                        m.Bar(v * .335f - n * .013f, v * .563f - n * .026f, .071f, 1.218f, Shade);
                        var bolt = v * .644f;
                        m.Disk(bolt.x, bolt.y, .053f, 1.224f, Coal, 8);
                        m.Disk(bolt.x, bolt.y, .035f, 1.231f, Rim, 6);
                    }
                    m.Disk(0, 0, .374f, 1.28f, Bare, 24, .034f, .132f);
                    m.Disk(0, 0, .319f, 1.295f, Coal, 16);
                    // A single painted index crosses the bead and rim. Its
                    // short companion is on one side only, giving it a hand.
                    int paint = index % 3 == 1 ? Chalk : 0xe9a34a;
                    m.Bar(P(.347f, 0), P(.711f, 0), .174f, 1.32f, paint);
                    m.Bar(P(.756f, 0), P(.966f, 0), .158f, 1.33f, paint);
                    m.Bar(P(.768f, -.176f), P(.899f, -.196f), .062f, 1.33f, Chalk);
                    return m;
                }

                private static Press Hub()
                {
                    var m = new Press();
                    m.Disk(0, 0, .287f, 1.75f, Steel, 16, .046f, .413f);
                    m.Disk(0, 0, .207f, 1.769f, Coal, 12);
                    m.Disk(0, 0, .142f, 1.79f, 0xb18149, 6, .022f, .03f);
                    m.Disk(0, 0, .087f, 1.805f, Coal, 8);
                    m.Stud(0, 0, 1.816f, .061f);
                    for (int i = 0; i < 6; i++)
                    {
                        var point = Polar(i * Mathf.PI / 3) * .183f;
                        m.Disk(point.x, point.y, .029f, 1.807f, Rim, 6);
                    }
                    return m;
                }
            }
        }
    }
}
