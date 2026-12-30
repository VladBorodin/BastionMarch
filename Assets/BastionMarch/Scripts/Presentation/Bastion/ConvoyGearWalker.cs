using System;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class ConvoyGear
        {
            // A distant dark leg and a near one share each cross-shaft. Opposite
            // knees fold outwards. The next shaft leads with the other foot.
            private sealed class Leg
            {
                private const float Stride = 3.55f;
                private const float Stance = .60f;
                private const float Upper = 1.93f;
                private const float Lower = 2.12f;
                private const float AnkleHeight = .347f;
                private readonly float _station, _phase, _side;
                private readonly Vector2 _hip;
                private readonly Transform _thigh, _shin, _knee, _sole;
                private readonly Ram _jack, _brace;
                private bool _aloft;

                internal Leg(ConvoyGear owner, Press frame, int index, float x, bool far)
                {
                    _station = x;
                    // Five-unit gait stations continue through the gap under
                    // the lift shaft, even if a neighbouring drive is removed.
                    int pair = Mathf.FloorToInt(x / 5f);
                    _side = far ? -1 : 1;
                    _phase = .046f + (pair % 3) * .016f + ((pair + (far ? 0 : 1)) % 2) * .5f;
                    _hip = P(x - .08f * _side, -.514f);
                    float d = far ? .39f : 1.41f;
                    int tint = far ? 0x3e4641 : pair % 3 == 2 ? 0x856645 : 0x777960;

                    _thigh = owner.Mount("Convoy thigh " + index, Thigh(d, tint));
                    _shin = owner.Mount("Convoy shank " + index, Shank(d, far));
                    _knee = owner.Mount("Convoy knee " + index, Bearing(d, far));
                    _sole = owner.Mount("Convoy foot " + index, Sole(d, far));
                    _jack = new Ram(owner, 1.03f, d - .101f, far ? Shade : 0x97633b);
                    _brace = new Ram(owner, .71f, d + .127f, far ? Shade : Steel);
                    _thigh.localPosition = _hip;
                    if (!far) HipMount(frame, x);
                }

                internal void Step(float distance, Vector3 axis, Func<float, float> ground, float speed, Dust dust)
                {
                    // In stance, t advances by exactly dx / stride: world X stays
                    // fixed. Reversing traverses the same footprints in reverse.
                    float t = Mathf.Repeat(distance / Stride + _phase, 1);
                    float q = Mathf.Clamp01((t - Stance) / (1 - Stance));
                    float transfer = q * q * q * (10 + q * (6 * q - 15));
                    float dx = Stride * (.5f * Stance - t + transfer);
                    float arc = 4 * q * (1 - q);
                    float lift = .721f * arc * arc * Mathf.Clamp01(Mathf.Abs(speed) * 1.55f);

                    // Undo hull pitch about its middle, including the horizontal
                    // offset of a lowered foot. Solve with the same ground query
                    // as the controller; a screen-space sine would slip on hills.
                    const float centre = Simulation.Bastions.FirstMarchRoad.HalfWidth;
                    float target = _station - centre + dx;
                    float x = _station + dx;
                    for (int i = 0; i < 3; i++)
                        x = centre + (target + axis.y * (ground(x) + lift)) / axis.x;
                    var contact = P(x, ground(x) + lift);
                    var tangent = P(1.31f, ground(x + .655f) - ground(x - .655f)).normalized;
                    _sole.localPosition = contact;
                    _sole.localRotation = Angle(tangent);
                    Solve(contact + Left(tangent) * AnkleHeight);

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
                    const float stop = .135f;
                    var limit = _hip + P(_side * Mathf.Sqrt(Upper * Upper - stop * stop), -stop);
                    float lower = Mathf.Min(Lower, Vector2.Distance(limit, ankle));
                    lower = Mathf.Max(lower, reach - Upper + .054f);

                    // Intersect the two circles around the hip and ankle. The
                    // branch is fixed by the mounting side, including at rest.
                    float along = (Upper * Upper + reach * reach - lower * lower) / (2 * reach);
                    float across = Mathf.Sqrt(Mathf.Max(0, Upper * Upper - along * along));
                    Vector2 knee = _hip + (leg * along + Left(leg) * (_side * across)) / reach;
                    _knee.localPosition = _shin.localPosition = knee;
                    _thigh.localRotation = Angle(knee - _hip);
                    _shin.localRotation = Angle(ankle - knee);
                    _shin.localScale = new Vector3(lower / Lower, 1, 1);
                    _jack.Between(P(_hip.x - _side * .89f, -.34f), Vector2.Lerp(_hip, knee, .68f));
                    _brace.Between(Vector2.Lerp(_hip, knee, .42f), Vector2.Lerp(knee, ankle, .63f));
                }

                private static void HipMount(Press m, float x)
                {
                    m.Plate(1.22f, Steel, .462f, .061f,
                        P(x - 1.221f, -.1f), P(x + 1.221f, -.1f), P(x + .817f, -.602f), P(x - .821f, -.602f));
                    m.Panel(x - .534f, -.722f, x + .512f, .021f, 1.36f, Moss, .182f);
                    m.Disk(x - .08f, -.514f, .378f, 1.81f, Steel, 22, .051f, .47f);
                    m.Disk(x - .08f, -.514f, .268f, 1.83f, Coal, 16);
                    m.Disk(x - .08f, -.514f, .153f, 1.85f, 0x8e613f, 10);
                    m.Stud(x - .08f, -.514f, 1.883f, .093f);
                    for (int i = 0; i < 2; i++)
                        m.Stud(x + (i == 0 ? -.972f : .802f), -.348f, 1.47f, .077f);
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
                    m.Studs(P(.494f, -.246f), P(1.246f, -.198f), 4, d + .054f, .042f);
                    m.Stud(Upper * .68f, .013f, d + .092f, .076f);
                    return m;
                }

                private static Press Shank(float d, bool far)
                {
                    var m = new Press();
                    m.Panel(.04f, -.186f, Lower, .186f, d + .021f, far ? Shade : Bare, .09f);
                    m.Box(.23f, -.139f, Lower - .096f, -.087f, d + .034f, far ? Steel : Rim);
                    m.Panel(.161f, -.258f, 1.349f, .259f, d + .064f, far ? Coal : MarchPine, .116f);
                    m.Panel(1.18f, -.279f, 1.394f, .285f, d + .1f, far ? Shade : Steel, .066f);
                    m.Stud(1.298f, .173f, d + .124f);
                    m.Stud(1.298f, -.163f, d + .124f);
                    if (!far) Chevrons(m, .387f, -.139f, 4, .265f, d + .111f);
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
                    m.Plate(d + .152f, far ? Shade : Steel, .62f, .043f, P(-.708f, .056f), P(-.667f, .193f),
                        P(-.363f, .367f), P(.333f, .367f), P(.723f, .19f), P(.784f, .056f));
                    m.Box(-.692f, .051f, .749f, .129f, d + .194f, Ink);
                    for (int i = 0; i < 7; i++)
                    {
                        float x = -.683f + i * .207f;
                        m.Panel(x, 0, x + .178f, .093f, d + .213f, far ? Coal : 0x706451, .023f, .011f);
                    }
                    m.Disk(0, AnkleHeight, .243f, d + .23f, far ? Steel : 0x8d7959, 14, .03f, .23f);
                    m.Disk(0, AnkleHeight, .173f, d + .255f, Coal, 14);
                    m.Stud(0, AnkleHeight, d + .277f, .087f);
                    m.Stud(-.424f, .191f, d + .192f, .043f);
                    m.Stud(.461f, .191f, d + .192f, .043f);
                    return m;
                }
            }
        }
    }
}
