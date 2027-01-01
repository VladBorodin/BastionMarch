using System;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class ConvoyGear
        {
            // Each carrier has two opposed struts. Give each foot its own
            // longitudinal lane so neither shank crosses the other in profile.
            private sealed class Leg
            {
                private const float Stride = 8f / 3;
                private const float Stance = .60f;
                private const float HipOffset = .245f;
                private const float Spread = 1.29f;
                private const float Upper = 1.53f;
                private const float Lower = 1.96f;
                private const float AnkleHeight = .347f;
                private readonly float _station, _phase, _side;
                private readonly Vector2 _hip;
                private readonly Transform _thigh, _shin, _sleeve, _knee, _sole;
                private readonly Ram _jack, _brace;
                private bool _aloft;
                internal float SoleX => _sole.localPosition.x;
                internal float Weight { get; private set; }

                internal Leg(ConvoyGear owner, Press frame, int index, float x, bool far)
                {
                    // Five-unit gait stations continue through the gap under
                    // the lift shaft, even if a neighbouring drive is removed.
                    int pair = Mathf.FloorToInt(x / 5f);
                    _side = far ? -1 : 1;
                    _station = x + Spread * _side;
                    _phase = .036f + (pair % 3) * .014f + ((pair + (far ? 0 : 1)) % 2) * .5f;
                    _hip = P(x + HipOffset * _side, -.514f);
                    float d = far ? .39f : 1.41f;
                    int tint = far ? 0x3e4641 : pair % 3 == 2 ? 0x856645 : 0x777960;

                    _thigh = owner.Mount("Convoy thigh " + index, Thigh(d, tint));
                    _shin = owner.Mount("Convoy shank " + index, Shank(d, far));
                    _sleeve = owner.Mount("Convoy sleeve " + index, Sleeve(d, far));
                    _knee = owner.Mount("Convoy knee " + index, Bearing(d, far));
                    _sole = owner.Mount("Convoy foot " + index, Sole(d, far));
                    _jack = new Ram(owner, .682f, d - .101f, far ? Shade : 0x97633b);
                    _brace = new Ram(owner, .81f, d + .127f, far ? Shade : Steel);
                    _thigh.localPosition = _hip;
                    if (!far) HipMount(frame, x);
                }

                internal void Step(float distance, Vector3 axis, Func<float, float> ground, float speed, Dust dust,
                    float centre)
                {
                    // In stance, t advances by exactly dx / stride: world X stays
                    // fixed. Reversing traverses the same footprints in reverse.
                    float t = Mathf.Repeat(distance / Stride + _phase, 1);
                    float q = Mathf.Clamp01((t - Stance) / (1 - Stance));
                    float transfer = q * q * q * (10 + q * (6 * q - 15));
                    float dx = Stride * (.5f * Stance - t + transfer);
                    float arc = 4 * q * (1 - q);
                    float lift = .59f * arc * arc * Mathf.Clamp01(Mathf.Abs(speed) * 1.55f);
                    Weight = Mathf.Lerp(1, .14f, lift / .59f);

                    // Undo hull pitch about its middle, including the horizontal
                    // offset of a lowered foot. Solve with the same ground query
                    // as the controller; a screen-space sine would slip on hills.
                    float target = _station - centre + dx;
                    float x = _station + dx;
                    for (int i = 0; i < 3; i++)
                        x = centre + (target + axis.y * (ground(x) + lift)) / axis.x;
                    // Bridge a hollow on the ends of the wear blocks. On
                    // convex ground the middle of the pad takes the load.
                    float a = ground(x - .55f), b = ground(x + .55f);
                    var chord = P(1, (b - a) / 1.10f);
                    float y = Mathf.Max(ground(x), .5f * (a + b)) + lift;
                    float correction = (target - axis.x * (x - centre) + axis.y * y) /
                        (axis.x - axis.y * chord.y);
                    var contact = P(x, y) + chord * correction;
                    var tangent = chord.normalized;
                    // The trailing edge rises first. Land on the other edge.
                    // Pitch vanishes at both ends of transfer, also in reverse.
                    float rock = lift * 1.68f * (q - .5f);
                    var sole = tangent * Mathf.Cos(rock) + Left(tangent) * Mathf.Sin(rock);
                    _sole.localPosition = contact;
                    _sole.localRotation = Angle(sole);
                    Solve(contact + Left(sole) * AnkleHeight);

                    bool raised = lift > .017f;
                    if (_aloft && !raised) dust?.Touch(contact, speed);
                    _aloft = raised;
                }

                private void Solve(Vector2 ankle)
                {
                    var leg = ankle - _hip;
                    float reach = leg.magnitude;
                    // The lower strut telescopes near the travel limits. A stop
                    // under the subframe prevents the knee from rising into it.
                    const float stop = .345f;
                    var limit = _hip + P(_side * Mathf.Sqrt(Upper * Upper - stop * stop), -stop);
                    float lower = Mathf.Min(Lower, Vector2.Distance(limit, ankle));
                    lower = Mathf.Max(lower, reach - Upper + .054f);

                    // Intersect the two circles around the hip and ankle. The
                    // branch is fixed by the mounting side, including at rest.
                    float along = (Upper * Upper + reach * reach - lower * lower) / (2 * reach);
                    float across = Mathf.Sqrt(Mathf.Max(0, Upper * Upper - along * along));
                    Vector2 knee = _hip + (leg * along + Left(leg) * (_side * across)) / reach;
                    _knee.localPosition = _sleeve.localPosition = _shin.localPosition = knee;
                    _thigh.localRotation = Angle(knee - _hip);
                    _sleeve.localRotation = _shin.localRotation = Angle(ankle - knee);
                    _shin.localScale = new Vector3(lower / Lower, 1, 1);
                    _sleeve.localScale = new Vector3(Mathf.Min(1, lower / 1.29f), 1, 1);
                    _jack.Between(P(_hip.x + _side * .833f, -.27f), Vector2.Lerp(_hip, knee, .84f));
                    _brace.Between(Vector2.Lerp(_hip, knee, .42f), Vector2.Lerp(knee, ankle, .63f));
                }

                private static void HipMount(Press m, float x)
                {
                    m.Plate(1.22f, Steel, .462f, .061f,
                        P(x - 1.221f, -.1f), P(x + 1.221f, -.1f), P(x + .817f, -.602f), P(x - .821f, -.602f));
                    m.Panel(x - .596f, -.751f, x + .596f, .021f, 1.36f, Moss, .167f);
                    m.Panel(x - .559f, -.774f, x + .559f, -.277f, 1.77f, Steel, .163f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float pivot = x + HipOffset * side;
                        m.Disk(pivot, -.514f, .228f, 1.81f, Bare, 20, .026f, .18f);
                        m.Disk(pivot, -.514f, .181f, 1.83f, Coal, 16);
                        m.Disk(pivot, -.514f, .122f, 1.85f, side > 0 ? 0x8e613f : Steel, 10);
                        m.Stud(pivot, -.514f, 1.883f, .077f);
                    }
                }

                private static Press Thigh(float d, int tint)
                {
                    var m = new Press();
                    m.Plate(d, tint, .357f, .061f, P(0, -.254f), P(.338f, -.347f),
                        P(Upper - .191f, -.241f), P(Upper, -.129f), P(Upper, .151f),
                        P(Upper - .197f, .24f), P(.322f, .362f), P(0, .256f));
                    m.Panel(.23f, -.17f, Upper - .092f, .183f, d + .046f, Shade, .087f);
                    m.Box(.377f, -.047f, Upper - .227f, .058f, d + .066f, Ink);
                    m.Box(.402f, .027f, Upper - .302f, .058f, d + .082f, Bare);
                    m.Studs(P(.398f, -.246f), P(1.074f, -.198f), 4, d + .054f, .042f);
                    m.Stud(Upper * .84f, .013f, d + .092f, .076f);
                    return m;
                }

                private static Press Shank(float d, bool far)
                {
                    var m = new Press();
                    m.Panel(.04f, -.186f, Lower, .186f, d + .021f, far ? Shade : Bare, .09f);
                    m.Box(.23f, -.139f, Lower - .096f, -.087f, d + .034f, far ? Steel : Rim);
                    m.Box(.23f, .068f, Lower - .1f, .121f, d + .041f, Coal);
                    return m;
                }

                private static Press Sleeve(float d, bool far)
                {
                    var m = new Press();
                    m.Panel(.148f, -.258f, 1.09f, .259f, d + .064f, far ? Coal : MarchPine, .109f);
                    m.Panel(.92f, -.278f, 1.111f, .278f, d + .1f, far ? Shade : Steel, .053f);
                    m.Stud(1.012f, .169f, d + .124f);
                    m.Stud(1.012f, -.169f, d + .124f);
                    if (far)
                    {
                        m.Bar(P(.414f, .127f), P(.536f, -.127f), .061f, d + .101f, Bare);
                        m.Bar(P(.593f, .127f), P(.715f, -.127f), .061f, d + .101f, Bare);
                    }
                    else Chevrons(m, .349f, -.137f, 3, .258f, d + .111f);
                    return m;
                }

                private static Press Bearing(float d, bool far)
                {
                    var m = new Press();
                    m.Disk(0, 0, .336f, d + .164f, far ? Shade : Bare, 20, .04f, .247f);
                    m.Disk(0, 0, .278f, d + .18f, Coal, 20);
                    m.Disk(0, 0, .209f, d + .199f, far ? Steel : Rust, 12, .028f, .126f);
                    m.Stud(0, 0, d + .229f, .091f);
                    for (int i = 0; i < 8; i++)
                    {
                        var p = Polar(i * Mathf.PI / 4) * .245f;
                        m.Disk(p.x, p.y, .026f, d + .205f, Bare, 6);
                    }
                    return m;
                }

                private static Press Sole(float d, bool far)
                {
                    var m = new Press();
                    // Opposed ground shoes have a short square heel, a long
                    // rolled toe and separate, replaceable wear blocks.
                    float side = far ? -1 : 1;
                    Vector2 Pad(float x, float y) => P(side * x, y);
                    m.Plate(d + .152f, far ? Shade : Steel, .62f, .037f,
                        Pad(-.48f, .058f), Pad(-.48f, .21f), Pad(-.308f, .368f), Pad(.216f, .368f),
                        Pad(.683f, .18f), Pad(.566f, .058f));
                    m.Bar(Pad(-.482f, .086f), Pad(.57f, .086f), .077f, d + .181f, Ink);
                    m.Plate(d + .197f, far ? Bare : Ochre, .066f, .017f,
                        Pad(.235f, .171f), Pad(.256f, .325f), Pad(.697f, .20f), Pad(.579f, .111f));
                    m.Bar(Pad(.344f, .235f), Pad(.554f, .184f), .039f, d + .21f, Coal);
                    m.Bar(Pad(-.417f, .164f), Pad(-.417f, .252f), .122f, d + .196f, Ink, .015f);
                    for (int i = 0; i < 5; i++)
                    {
                        float x = (-.368f + i * .211f) * side;
                        m.Panel(x - .089f, 0, x + .089f, .098f, d + .213f,
                            far ? Coal : 0x706451, .023f, .011f);
                    }
                    m.Disk(0, AnkleHeight, .243f, d + .23f, far ? Steel : 0x8d7959, 14, .03f, .23f);
                    m.Disk(0, AnkleHeight, .173f, d + .255f, Coal, 14);
                    m.Stud(0, AnkleHeight, d + .277f, .087f);
                    m.Stud(-.417f * side, .205f, d + .226f, .041f);
                    return m;
                }
            }
        }
    }
}
