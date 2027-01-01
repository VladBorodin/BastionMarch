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
                private readonly Hose _line;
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

                    _thigh = owner.Mount("Convoy thigh " + index, Thigh(d, tint, far));
                    _shin = owner.Mount("Convoy shank " + index, Shank(d, far));
                    _sleeve = owner.Mount("Convoy sleeve " + index, Sleeve(d, far, tint));
                    _knee = owner.Mount("Convoy knee " + index, Bearing(d, far));
                    _sole = owner.Mount("Convoy foot " + index, Sole(d, far));
                    _jack = new Ram(owner, .682f, d - .101f, far ? Shade : 0x97633b);
                    _brace = new Ram(owner, .684f, d + .213f, far ? Shade : 0x7d603e);
                    _line = new Hose(owner, d + .124f, 1.534f, -_side);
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
                    _thigh.localRotation = _knee.localRotation = Angle(knee - _hip);
                    _sleeve.localRotation = _shin.localRotation = Angle(ankle - knee);
                    _shin.localScale = new Vector3(lower / Lower, 1, 1);
                    float extension = Mathf.Min(1, lower / 1.29f);
                    _sleeve.localScale = new Vector3(extension, 1, 1);
                    _jack.Between(P(_hip.x + _side * .833f, -.27f), Vector2.Lerp(_hip, knee, .84f));
                    // Keep the eye on the sleeve even when the guide retracts.
                    var eye = BraceEye(_side);
                    var axis = (ankle - knee).normalized;
                    _brace.Between(Vector2.Lerp(_hip, knee, .42f),
                        knee + axis * (eye.x * extension) + Left(axis) * eye.y);
                    var upper = (knee - _hip) / Upper;
                    var inlet = UpperPort(_side);
                    var outlet = LowerPort(_side);
                    _line.Between(_hip + upper * inlet.x + Left(upper) * inlet.y,
                        knee + axis * (outlet.x * extension) + Left(axis) * outlet.y);
                }

                private static Vector2 BraceEye(float side) => P(1.035f, -.221f * side);
                private static Vector2 UpperPort(float side) => P(.561f, -.291f * side);
                private static Vector2 LowerPort(float side) => P(.693f, -.207f * side);

                private static void HipMount(Press m, float x)
                {
                    // A fixed two-eye saddle spans both shoulders. Its lateral
                    // lugs are the actual upper anchors of the lifting jacks.
                    m.Plate(1.11f, Coal, .96f, .076f,
                        P(x - 1.429f, -.06f), P(x + 1.429f, -.06f),
                        P(x + .892f, -.51f), P(x - .892f, -.51f));
                    m.Plate(1.75f, Moss, .31f, .056f,
                        P(x - 1.165f, -.038f), P(x + 1.165f, -.038f), P(x + .855f, -.391f),
                        P(x + .389f, -.723f), P(x - .389f, -.723f), P(x - .855f, -.391f));
                    m.Panel(x - .627f, -.834f, x + .627f, -.164f, 1.817f, Steel, .182f, .073f, .284f);
                    m.Panel(x - .543f, -.746f, x + .543f, -.274f, 1.848f, Ink, .17f);
                    m.Tube(x - .622f, x + .622f, -.164f, 1.836f, .047f, Bare);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float pivot = x + HipOffset * side;
                        float lift = x + (HipOffset + .833f) * side;
                        m.LoadPin(P(pivot, -.514f), .231f, 1.882f, side > 0 ? 0xb57948 : Steel);
                        m.Plate(1.809f, Shade, .29f, .024f, P(lift - side * .208f, -.067f),
                            P(lift + side * .134f, -.067f), P(lift + side * .094f, -.388f),
                            P(lift - side * .091f, -.388f));
                        m.LoadPin(P(lift, -.27f), .118f, 1.834f, Steel);
                        m.Stud(x + side * .668f, -.175f, 1.79f, .058f);
                    }
                }

                private static Press Thigh(float d, int tint, bool far)
                {
                    var m = new Press();
                    float side = far ? -1 : 1;
                    Vector2 At(float x, float y) => P(x, side * y);
                    // Boxed forging, cast ribs, paired pressure lines and bleed
                    // valve. The lines leave the waist on the side of the knee.
                    m.Plate(d, tint, .552f, .082f, At(-.083f, -.287f), At(.46f, -.493f),
                        At(Upper - .271f, -.362f), At(Upper + .035f, -.146f), At(Upper, .184f),
                        At(Upper - .149f, .315f), At(.432f, .427f), At(.04f, .309f));
                    m.Plate(d + .028f, Ink, .1f, .042f, At(.221f, -.171f), At(.48f, -.323f),
                        At(1.313f, -.258f), At(1.331f, .198f), At(.434f, .238f), At(.221f, .131f));
                    m.Plate(d + .079f, far ? Shade : 0x726d57, .091f, .043f, At(.16f, .154f),
                        At(.271f, .284f), At(1.222f, .223f), At(1.415f, .068f), At(.31f, .058f));
                    m.Studs(At(.422f, .168f), At(1.087f, .148f), 3, d + .086f, .037f);
                    for (int i = 0; i < 2; i++)
                    {
                        float y = -.157f + .1f * i;
                        m.Pipe(d + .062f, far ? Steel : i == 0 ? 0x97633b : Steel, .033f,
                            At(.264f, y + .064f), At(.429f, y), At(1.028f, y), At(1.246f, y + .09f));
                    }
                    m.Bar(At(.898f, -.201f), At(.899f, .049f), .087f, d + .087f, Steel, .017f);
                    m.Stud(.898f, -.094f * side, d + .099f, .036f);
                    m.Bar(At(.501f, -.391f), At(1.131f, -.296f), .029f, d + .013f, far ? Steel : Bare);
                    m.LoadPin(UpperPort(side), .084f, d + .163f, far ? Steel : 0x9a6f42);
                    m.Bar(At(.562f, .342f), At(.724f, .319f), .023f, d + .012f, far ? Steel : Bare);
                    return m;
                }

                private static Press Shank(float d, bool far)
                {
                    var m = new Press();
                    // Telescoping fork. Both exposed guides end at the forged
                    // ankle and run inside the cheek guard, including at rest.
                    m.Panel(.05f, -.197f, Lower, .197f, d - .133f, Ink, .076f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float y = .126f * side;
                        m.Tube(.173f, Lower, y, d - .075f, .094f, far ? Steel : 0x989686);
                        m.Box(.249f, y + .012f, Lower - .065f, y + .034f, d + .022f, far ? Bare : Rim);
                        m.Tube(Lower - .389f, Lower - .305f, y, d - .075f, .115f, Coal);
                        m.Tube(Lower - .304f, Lower - .18f, y, d - .075f, .121f, far ? Shade : Moss);
                    }
                    m.Plate(d + .079f, far ? Coal : Steel, .461f, .051f,
                        P(Lower, -.205f), P(Lower - .437f, -.293f), P(Lower - .437f, .298f),
                        P(Lower, .205f));
                    m.Bar(P(Lower - .347f, -.177f), P(Lower - .347f, .177f), .036f, d + .088f, Bare);
                    return m;
                }

                private static Press Sleeve(float d, bool far, int tint)
                {
                    var m = new Press();
                    float s = far ? -1 : 1;
                    Vector2 At(float x, float y) => P(x, s * y);
                    // The outer skirt hangs below the knee. Its lower edge
                    // casts a lip over the oil seals on the twin guide rods.
                    m.Panel(.113f, -.323f, 1.109f, .323f, d + .073f, far ? Ink : Coal, .092f, .054f, .527f);
                    m.Plate(d + .117f, far ? Shade : tint, .389f, .067f,
                        At(.167f, -.292f), At(.403f, -.383f), At(.919f, -.308f),
                        At(1.006f, -.167f), At(.957f, .304f), At(.717f, .419f),
                        At(.229f, .443f), At(.119f, .289f));
                    m.Panel(.962f, -.367f, 1.105f, .367f, d + .137f, far ? Shade : Steel, .053f);
                    m.Stud(1.037f, .239f * s, d + .155f);
                    m.LoadPin(BraceEye(s), .094f, d + .221f, far ? Steel : 0x987956);
                    m.LoadPin(LowerPort(s), .076f, d + .16f, far ? Steel : 0x9a6f42);
                    m.Bar(At(.408f, .348f), At(.723f, .321f), .059f, d + .137f, Coal);
                    m.Bar(At(.411f, .306f), At(.728f, .279f), .019f, d + .139f, Bare);
                    if (far)
                    {
                        m.Bar(P(.419f, .108f), P(.557f, -.194f), .061f, d + .127f, Bare);
                        m.Bar(P(.59f, .108f), P(.728f, -.194f), .061f, d + .127f, Bare);
                    }
                    else
                    {
                        Chevrons(m, .377f, -.107f, 3, .278f, d + .137f);
                        Wear(m, .411f, .879f, .149f, d + .152f, 3);
                    }
                    return m;
                }

                private static Press Bearing(float d, bool far)
                {
                    var m = new Press();
                    var axis = Vector2.zero;
                    // Bolted oil bath behind a replaceable shallow dome.
                    m.Disk(0, 0, .391f, d + .168f, Ink, 24, .038f, .434f);
                    m.Turned(axis, 32, (0, d + .216f, Coal), (.231f, d + .216f, Ink),
                        (.249f, d + .248f, far ? Shade : Steel), (.311f, d + .248f, far ? Coal : Shade),
                        (.33f, d + .302f, far ? Steel : Bare), (.346f, d + .302f, far ? Steel : Rim),
                        (.379f, d + .271f, far ? Coal : Steel), (.389f, d + .139f, Ink));
                    m.Turned(axis, 24, (0, d + .386f, far ? Shade : 0x845032),
                        (.154f, d + .362f, far ? Shade : 0xa2643c),
                        (.197f, d + .325f, far ? Steel : 0xa26b42), (.233f, d + .214f, Coal));
                    m.LoadPin(axis, .109f, d + .398f, far ? Shade : 0xb38a5e);
                    // Alignment tick on the moving cover. Leave the grease
                    // plug and the ring of fasteners unobstructed.
                    m.Bar(P(.116f, .05f), P(.179f, .077f), .028f, d + .382f, far ? Steel : Ochre);
                    for (int i = 0; i < 8; i++)
                    {
                        var p = Polar(i * Mathf.PI / 4) * .283f;
                        m.Stud(p.x, p.y, d + .257f, .034f);
                    }
                    return m;
                }

                private static Press Sole(float d, bool far)
                {
                    var m = new Press();
                    float side = far ? -1 : 1;
                    Vector2 Pad(float x, float y) => P(side * x, y);
                    // The wear blocks remain inside the contact chord. A raised
                    // toe deflects scree and a short heel clears the opposite shoe.
                    m.Plate(d + .157f, far ? Ink : Shade, .804f, .049f,
                        Pad(-.548f, .085f), Pad(-.517f, .291f), Pad(-.252f, .472f), Pad(.198f, .472f),
                        Pad(.661f, .295f), Pad(.696f, .164f), Pad(.511f, .086f));
                    m.Plate(d + .216f, far ? Shade : Moss, .216f, .045f,
                        Pad(.127f, .159f), Pad(.159f, .514f), Pad(.521f, .438f),
                        Pad(.743f, .279f), Pad(.696f, .161f));
                    m.Bar(Pad(.342f, .378f), Pad(.521f, .317f), .084f, d + .224f, Ink);
                    m.Plate(d + .237f, far ? Steel : 0xbb7840, .043f, .016f,
                        Pad(.418f, .146f), Pad(.477f, .226f), Pad(.738f, .249f), Pad(.696f, .146f));
                    m.Bar(Pad(-.457f, .178f), Pad(-.457f, .286f), .152f, d + .226f, Ink, .024f);
                    m.Bar(Pad(-.478f, .134f), Pad(.566f, .134f), .089f, d + .242f, Coal);
                    for (int i = 0; i < 4; i++)
                    {
                        float x = (-.36f + i * .26f) * side;
                        m.Panel(x - .122f, 0, x + .122f, .143f, d + .279f, far ? Coal : 0x746550,
                            .035f, .021f, .62f);
                        m.Box(x - .078f, .021f, x + .078f, .038f, d + .284f, far ? Shade : Bare);
                    }
                    m.Turned(P(0, AnkleHeight), 24, (0, d + .29f, Ink),
                        (.163f, d + .309f, far ? Coal : Shade), (.209f, d + .361f, far ? Steel : 0x9e865d),
                        (.239f, d + .367f, far ? Steel : 0x928162), (.268f, d + .21f, Coal));
                    m.LoadPin(P(0, AnkleHeight), .146f, d + .318f, far ? Shade : Steel);
                    for (int j = 0; j < 4; j++)
                    {
                        var r = Polar((j + .5f) * Mathf.PI * .5f) * .221f;
                        m.Disk(r.x, AnkleHeight + r.y, .026f, d + .374f, Ink, 6);
                    }
                    m.Stud(-.448f * side, .226f, d + .268f, .046f);
                    return m;
                }
            }
        }
    }
}
