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
                    strip.Box(-w, -.032f, w, .032f, 1.71f, 0x7be6d6);
                    for (int i = 0; i < 6; i++)
                    {
                        float a = -w + i * w / 3;
                        strip.Box(a + .08f, -.017f, a + w / 3 - .08f, .013f, 1.73f, 0xe7fff7);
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
                    support.Box(-.161f, 0, .161f, 1, .993f, Ink);
                    support.Box(-.117f, 0, .117f, 1, 1.027f, Bare);
                    support.Box(-.069f, 0, -.024f, 1, 1.046f, Rim);
                    _stand = owner.Mount("Convoy landing strut " + index, support);
                    var pad = new Press();
                    pad.Panel(-.864f, 0, .864f, .189f, 1.204f, 0x564f45, .083f);
                    pad.Disk(0, .191f, .146f, 1.244f, Steel, 12, .02f, .118f);
                    pad.Stud(0, .191f, 1.26f, .086f);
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
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        float a = sign * .537f, b = sign * (edge - .41f);
                        m.Tube(Mathf.Min(a, b), Mathf.Max(a, b), -.621f, 1.32f, .223f, 0x794b32);
                        const int count = 9;
                        for (int i = 0; i < count; i++)
                        {
                            float x = Mathf.Lerp(a, b, (i + .5f) / count);
                            m.Bar(P(x - .027f, -.846f), P(x + .027f, -.374f), .077f, 1.573f,
                                i % 3 == 2 ? 0xb4784f : 0xbd905b, .019f);
                        }
                        float cap = sign * (edge - .274f);
                        m.Panel(cap - .18f, -.866f, cap + .18f, -.259f, 1.67f, Olive, .078f);
                        m.Stud(cap, -.676f, 1.72f, .072f);
                        m.Stud(cap, -.386f, 1.72f, .048f);
                    }
                    m.Panel(-.576f, -.862f, .576f, -.184f, 1.657f, MarchPine, .134f, .036f);
                    m.Panel(-.444f, -.812f, .444f, -.538f, 1.69f, Ink, .055f);
                    m.Studs(P(-.363f, -.364f), P(.363f, -.364f), 3, 1.71f);
                    return m;
                }
            }
        }
    }
}
