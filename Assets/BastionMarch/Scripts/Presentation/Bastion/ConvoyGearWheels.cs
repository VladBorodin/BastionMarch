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
                private readonly Hose _line;
                private static readonly Vector2 Inlet = P(.764f, -.278f);
                private static readonly Vector2 Caliper = P(.445f, -.149f);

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
                    _line = new Hose(owner, 1.443f, 1.786f, 1);

                    // Carrier rail, independent spring towers and mud flaps.
                    frame.Plate(.841f, Ink, .63f, .046f,
                        P(x - 1.348f, -.319f), P(x - 1.227f, -.13f), P(x + 1.184f, -.13f),
                        P(x + 1.333f, -.441f), P(x + 1.171f, -.963f), P(x - 1.178f, -.963f));
                    frame.Panel(x - 1.31f, -.591f, x + 1.31f, -.14f, .866f, Shade, .129f);
                    frame.Tube(x - 1.197f, x + 1.153f, -.477f, .943f, .057f, Steel);
                    frame.Pipe(1.024f, 0x987653, .027f, P(x - 1.18f, -.577f), P(x - .13f, -.577f),
                        P(x + .055f, -.367f), P(x + 1.168f, -.367f));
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
                    frame.Bar(P(x - 1.374f, -.57f), P(x - 1.399f, -1.337f), .035f, 1.032f, Steel);
                    frame.Bar(P(x - 1.409f, -1.343f), P(x - 1.282f, -1.29f), .043f, 1.043f, 0x936237);
                    frame.Panel(x - .231f, -.417f, x + .113f, -.157f, 1.464f, Steel, .077f);
                    frame.LoadPin(P(x - .052f, -.301f), .088f, 1.493f, Bare);
                    frame.LoadPin(P(x, 0) + Inlet, .088f, 1.511f, CastCoupler);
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
                    _line.Between(P(_x, 0) + Inlet, hub + Caliper);
                }

                private const int BrassTrim = 0xc79652;
                private const int CastCoupler = 0x96663f;

                private static Press RunningBand()
                {
                    // Only the narrow rubber cuts are behind this band.
                    // Large shoulders and inspection marks stay in front.
                    var m = new Press();
                    m.Turned(Vector2.zero, 64, (.706f, 1.074f, Ink), (.879f, 1.077f, 0x322f2c),
                        (.977f, 1.081f, 0x302e29), (1.021f, 1.082f, 0x443f38), (Radius, 1.071f, 0x383630));
                    return m;
                }

                private static Press Tyre(int index)
                {
                    var m = new Press();
                    var axis = Vector2.zero;
                    // Heavy rounded carcass, bead and tyre shoulder. Only the
                    // fine siping is behind the anti-strobe band.
                    m.Turned(axis, 56, (.652f, 1.074f, Ink), (.731f, 1.115f, 0x343432),
                        (.776f, 1.129f, 0x383735), (.826f, 1.116f, 0x252624), (.862f, 1.105f, 0x464239),
                        (.893f, 1.071f, 0x2b2a25), (.968f, 1.016f, 0x393631),
                        (1.012f, .941f, 0x242321), (1.014f, .481f, Ink), (.936f, .285f, Ink));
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

                    // Brake rotor and oily recess behind the five webs. The
                    // polished ring and its fasteners turn with the split rim.
                    int paint = index % 4 == 2 ? 0x9d6943 : 0x797861;
                    m.Turned(axis, 44, (0, .979f, Ink), (.387f, .977f, Ink), (.421f, .988f, 0x4f4b43),
                        (.481f, .988f, 0x57534c), (.506f, .977f, Ink), (.562f, .98f, Ink),
                        (.576f, 1.113f, Coal), (.604f, 1.159f, paint), (.656f, 1.16f, paint),
                        (.667f, 1.183f, Bare), (.684f, 1.189f, Rim), (.706f, 1.18f, Bare),
                        (.728f, 1.094f, Coal), (.728f, .39f, Ink));
                    for (int j = 0; j < 5; j++)
                    {
                        var v = Polar(j * sector);
                        var n = Left(v);
                        // Asymmetric shoulder blocks and raised casting marks.
                        m.Plate(1.144f, 0x4a4741, .083f, .021f, v * .792f - n * .114f,
                            v * .957f - n * .11f, v * .967f + n * .017f, v * .817f + n * .127f);
                        m.Bar(v * .829f - n * .027f, v * .919f - n * .078f, .033f, 1.148f, 0x33312c);
                        m.Bar(v * .756f + n * .157f, v * .688f + n * .336f, .027f, 1.138f, 0x504b40);
                        m.Plate(1.193f, paint, .18f, .033f, v * .197f - n * .079f,
                            v * .427f - n * .172f, v * .586f - n * .21f, v * .611f + n * .121f,
                            v * .504f + n * .153f, v * .228f + n * .108f);
                        m.Plate(1.217f, Steel, .048f, .013f, v * .281f - n * .031f,
                            v * .541f - n * .091f, v * .542f + n * .054f, v * .296f + n * .048f);
                        m.Bar(v * .411f, v * .515f - n * .031f, .052f, 1.222f, Coal);
                        for (int sign = -1; sign <= 1; sign += 2)
                        {
                            var bolt = v * .609f + n * (.124f * sign);
                            m.Stud(bolt.x, bolt.y, 1.211f, .042f);
                        }
                    }
                    m.Turned(axis, 32, (0, 1.266f, Ink), (.269f, 1.256f, Coal),
                        (.328f, 1.306f, Bare), (.354f, 1.298f, Steel), (.394f, 1.212f, Shade));
                    // Handed witness stripe interrupts the pattern at one spoke.
                    int mark = index % 3 == 1 ? Chalk : 0xe9a34a;
                    m.Bar(P(.378f, 0), P(.578f, 0), .137f, 1.247f, mark);
                    m.Bar(P(.604f, 0), P(.708f, 0), .126f, 1.201f, mark);
                    m.Bar(P(.755f, 0), P(.945f, 0), .129f, 1.158f, mark);
                    m.Bar(P(.761f, -.143f), P(.864f, -.164f), .047f, 1.147f, Chalk);
                    return m;
                }

                private static Press Hub()
                {
                    var m = new Press();
                    var axis = Vector2.zero;
                    // The fixed hub carries the hydraulic fitting and the brake
                    // caliper. Both follow suspension travel only.
                    m.Disk(0, 0, .289f, 1.754f, Coal, 20, .061f, .513f);
                    m.Bar(P(.136f, -.018f), P(.441f, -.147f), .147f, 1.407f, Shade, .028f);
                    m.Plate(1.463f, 0x874c32, .196f, .033f, P(.345f, -.152f),
                        P(.379f, -.042f), P(.569f, -.07f), P(.534f, -.253f), P(.421f, -.334f), P(.321f, -.269f));
                    m.Pipe(1.487f, Steel, .023f, P(.232f, -.093f), P(.391f, -.169f), P(.449f, -.133f));
                    m.Stud(.411f, -.241f, 1.491f, .04f);
                    m.LoadPin(Caliper, .065f, 1.514f, CastCoupler);
                    m.Turned(axis, 24, (0, 1.757f, Ink), (.136f, 1.768f, Coal),
                        (.213f, 1.778f, Shade), (.244f, 1.812f, Bare), (.276f, 1.787f, Steel),
                        (.305f, 1.71f, Coal), (.303f, 1.573f, Ink));
                    m.LoadPin(axis, .145f, 1.784f, 0xb18149);
                    for (int i = 0; i < 6; i++)
                    {
                        var point = Polar(i * Mathf.PI / 3) * .19f;
                        m.Stud(point.x, point.y, 1.795f, .032f);
                    }
                    return m;
                }
            }
        }
    }
}
