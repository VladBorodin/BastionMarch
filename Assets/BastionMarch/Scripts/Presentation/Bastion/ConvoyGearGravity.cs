using System;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class ConvoyGear
        {
            // The broad field shoes carry transverse windings and a continuous
            // pole face. All variations fit below a fixed mechanical yoke.
            private sealed class FieldUnit
            {
                private readonly float _x, _width, _offset;
                private readonly Transform _pod, _rail, _reserve, _stand, _pad;
                private readonly SpriteRenderer _glow;

                internal FieldUnit(ConvoyGear owner, Press frame, int index, float x, float span)
                {
                    _x = x;
                    _width = span - .177f;
                    _offset = x * .19f;
                    _pod = owner.Mount("Convoy emitter " + index, Pod(_width));
                    _pod.localPosition = P(x, 0);
                    frame.Panel(x - _width * .5f + .17f, -.346f, x + _width * .5f - .17f,
                        -.159f, 1.456f, Steel, .066f);
                    frame.Panel(x - .714f, -.517f, x + .714f, -.093f, 1.284f, Moss, .086f);
                    frame.Studs(P(x - .529f, -.292f), P(x + .529f, -.292f), 4, 1.31f);

                    var strip = new Press();
                    float w = _width * .5f - .381f;
                    strip.Box(-w, -.034f, w, .026f, 1.697f, 0x36726b);
                    for (int i = 0; i < 6; i++)
                    {
                        float a = -w + i * w / 3;
                        strip.Box(a + .034f, -.032f, a + w / 3 - .034f, .032f, 1.71f, 0x73d9cf);
                        strip.Box(a + .076f, -.014f, a + w / 3 - .076f, .022f, 1.73f, 0xe7fff7);
                    }
                    _rail = owner.Mount("Convoy poles " + index, strip, true);
                    _rail.localPosition = P(x, -1.087f);

                    // A second bus energises for the short reinforced crossing.
                    var extra = new Press();
                    extra.Box(-w, -.034f, w, .034f, 1.72f, 0xffc867);
                    for (int i = 0; i < 4; i++)
                    {
                        float a = (i - 1.5f) * .194f;
                        extra.Box(a, .164f, a + .093f, .326f, 1.83f, Amber);
                    }
                    _reserve = owner.Mount("Convoy boost " + index, extra, true);
                    _reserve.localPosition = P(x, -.931f);
                    _glow = Mist(owner._body, "Convoy field " + index, owner._field, owner._sprites);

                    // A retractable bearing and articulated landing pad support
                    // the idle assembly while the main bus is isolated.
                    var support = new Press();
                    support.Panel(-.179f, 0, .179f, 1, .993f, Coal, .045f);
                    support.Box(-.117f, 0, .117f, 1, 1.027f, Bare);
                    support.Box(-.069f, 0, -.024f, 1, 1.046f, Rim);
                    support.Panel(-.238f, .546f, .238f, 1, 1.08f, Steel, .067f);
                    support.Box(-.186f, .613f, .186f, .661f, 1.093f, Ink);
                    _stand = owner.Mount("Convoy landing strut " + index, support);
                    var pad = new Press();
                    pad.Panel(-.864f, 0, .864f, .189f, 1.204f, 0x564f45, .083f);
                    pad.Bar(P(-.698f, .106f), P(.698f, .106f), .036f, 1.23f, Coal);
                    pad.LoadPin(P(0, .19f), .171f, 1.249f, Steel);
                    _pad = owner.Mount("Convoy landing pad " + index, pad);
                }

                internal void Hover(float time, Func<float, float> ground, bool powered, float boost)
                {
                    float y = ground(_x);
                    // A long pole shoe can straddle a crest even with its
                    // centre clear. The cartridge slides inside the fixed yoke.
                    float end = _width * .5f - .26f;
                    float ridge = Mathf.Max(y, Mathf.Max(ground(_x - end), ground(_x + end)));
                    ridge = Mathf.Max(ridge, Mathf.Max(ground(_x - .5f * end), ground(_x + .5f * end)));
                    float rise = Mathf.Min(.177f, Mathf.Max(0, ridge + 1.312f));
                    _pod.localPosition = P(_x, rise);
                    _rail.localPosition = P(_x, rise - 1.087f);
                    _reserve.localPosition = P(_x, rise - .931f);
                    if (_pad.gameObject.activeSelf == powered || _rail.gameObject.activeSelf != powered)
                    {
                        _pad.gameObject.SetActive(!powered);
                        _stand.gameObject.SetActive(!powered);
                        _rail.gameObject.SetActive(powered);
                        _glow.enabled = powered;
                    }
                    bool second = powered && boost > 0;
                    if (_reserve.gameObject.activeSelf != second) _reserve.gameObject.SetActive(second);
                    if (!powered)
                    {
                        _pad.localPosition = P(_x, y);
                        _pad.localRotation = Angle(P(1.34f, ground(_x + .67f) - ground(_x - .67f)));
                        _stand.localPosition = P(_x, y + .169f);
                        _stand.localScale = new Vector3(1, Mathf.Max(.12f, rise - y - 1.145f), 1);
                        return;
                    }

                    float pulse = .5f + .5f * Mathf.Cos(time * (Mathf.PI * 2) + _offset);
                    float gap = Mathf.Max(.17f, rise - y - 1.105f);
                    var tr = _glow.transform;
                    tr.localPosition = new Vector3(_x, rise - 1.094f - gap * .49f, -1.784f);
                    tr.localScale = new Vector3(_width * (1.094f + .169f * boost),
                        gap * (1.744f + .086f * pulse + .171f * boost), 1);
                    _glow.color = new Color(.41f + .24f * boost, .846f + .131f * boost, .863f + .136f * boost,
                        .391f + .08f * pulse + .345f * boost);
                    if (second) _reserve.localScale = new Vector3(Mathf.Max(.08f, boost), 1, 1);
                }

                private static Press Pod(float width)
                {
                    float edge = width * .5f;
                    var m = new Press();
                    m.Plate(1.27f, Coal, .913f, .073f, P(-edge, -.281f), P(edge, -.281f),
                        P(edge, -.816f), P(edge - .304f, -1.159f), P(-edge + .304f, -1.159f), P(-edge, -.816f));
                    m.Panel(-edge + .263f, -1.163f, edge - .262f, -.891f, 1.39f, Shade, .093f);
                    m.Box(-edge + .34f, -1.138f, edge - .34f, -1.034f, 1.411f, Ink);
                    m.Tube(-edge + .287f, edge - .287f, -.969f, 1.481f, .052f, Steel);
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        // A larger winding closes the longer pole shoes.
                        // Short custom designs retain clearance for both caps.
                        float a = sign * .536f, b = sign * (edge - .409f);
                        float length = Mathf.Abs(a - b);
                        int turns = Mathf.Clamp(Mathf.FloorToInt(length / .159f), 2, 18);
                        float wire = Mathf.Min(.057f, .352f * length / turns);
                        m.Tube(Mathf.Min(a, b), Mathf.Max(a, b), -.621f, 1.313f, .169f, 0x4c3025);
                        m.Coil(P(a, -.621f), P(b, -.621f), 1.313f, .19f, wire, turns, 0xba7845);
                        for (int i = 3; i <= turns - 2; i += 4)
                        {
                            float x = Mathf.Lerp(a, b, (float)i / turns);
                            m.Tube(x - .061f, x + .061f, -.621f, 1.313f, .256f, Shade);
                            m.Tube(x - .027f, x + .027f, -.621f, 1.313f, .262f, Bare);
                        }
                        float cap = sign * (edge - .261f);
                        m.Panel(cap - .211f, -.876f, cap + .211f, -.244f, 1.639f, Moss, .095f, .061f, .547f);
                        m.Panel(cap - .143f, -.79f, cap + .143f, -.341f, 1.684f, Shade, .079f);
                        m.LoadPin(P(cap, -.684f), .106f, 1.706f, Bare);
                        m.LoadPin(P(cap, -.425f), .071f, 1.706f, Steel);
                        m.Pipe(1.582f, Steel, .027f, P(.478f * sign, -.782f), P(.567f * sign, -.879f),
                            P(cap - sign * .257f, -.879f), P(cap, -.741f));
                        float mount = cap - .178f * sign;
                        m.Panel(mount - .167f, -1.17f, mount + .167f, -.863f, 1.627f, Shade, .061f);
                        m.Stud(mount, -.977f, 1.641f, .061f);
                    }
                    // Raised regulator and four individual boost windows.
                    m.Panel(-.597f, -.883f, .597f, -.193f, 1.661f, MarchPine, .134f, .054f, .457f);
                    m.Panel(-.467f, -.818f, .467f, -.54f, 1.69f, Ink, .055f);
                    for (int i = 0; i < 4; i++)
                    {
                        float x = (i - 1.5f) * .194f;
                        m.Panel(x - .019f, -.788f, x + .115f, -.596f, 1.727f, Shade, .029f);
                        m.Box(x, -.767f, x + .093f, -.605f, 1.738f, Ink);
                    }
                    for (int i = 0; i < 3; i++)
                    {
                        float y = -.459f + .063f * i;
                        m.Box(-.221f, y, .23f, y + .048f, 1.696f, Ink);
                        m.Box(-.221f, y + .033f, .23f, y + .047f, 1.705f, Bare);
                    }
                    m.LoadPin(P(-.38f, -.376f), .102f, 1.707f, Steel);
                    m.LoadPin(P(.38f, -.376f), .102f, 1.707f, Steel);
                    return m;
                }
            }
        }
    }
}
