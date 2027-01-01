using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class MarchTrack
        {
            private const float RockerRise = .36f;
            private const float HangerY = -.51f;
            private const int Cast = 0x726958;
            private const int Rubber = 0x262625;

            // Left pin at x=0, right pin at pitch. +Y always points outwards.
            // End faces stay perpendicular to the camera as the link turns.
            private static Press Shoe(float pitch, out int pinStart)
            {
                var m = new Press();
                m.Plate(1.59f, Ink, .72f, 0,
                    P(0, -.089f), P(pitch, -.089f), P(pitch, .055f), P(0, .055f));
                m.Plate(1.62f, Steel, 0, 0, P(.024f, -.072f), P(pitch - .024f, -.072f),
                    P(pitch - .009f, .059f), P(.009f, .059f));
                m.Box(.008f, .047f, pitch - .008f, .082f, 1.65f, Cast);
                m.Box(.028f, .073f, pitch - .028f, .088f, 1.66f, Rim);
                // Replaceable raised grouser and its hardened working edge.
                m.Plate(1.67f, 0x514f48, 0, 0, P(.085f, .081f), P(pitch - .04f, .081f),
                    P(pitch - .07f, ShoeHeight), P(.102f, ShoeHeight));
                m.Box(.112f, .115f, pitch - .067f, ShoeHeight, 1.68f, Bare);
                m.Box(.09f, -.047f, pitch - .073f, .014f, 1.66f, Coal);
                m.Box(.104f, -.014f, pitch - .084f, .014f, 1.68f, Bare);
                pinStart = m.VertexCount;
                m.Turned(Vector2.zero, 8, (0, 1.696f, Ink), (.024f, 1.704f, Coal),
                    (.041f, 1.739f, 0xa19680), (.061f, 1.726f, Cast), (.079f, 1.687f, Ink));
                return m;
            }

            private static Press Roller(int variant)
            {
                var m = new Press();
                int paint = variant == 1 ? 0x77725d : variant == 2 ? 0x696d5a : 0x686459;
                // Deep pressed-steel dish under a separate solid rubber tyre.
                // Keep the witness mark on the rotating dish, clear of the cap.
                var axis = Vector2.zero;
                m.Turned(axis, 40, (.492f, .941f, Ink), (.549f, .961f, 0x49463c),
                    (.572f, .964f, Rubber), (.589f, .948f, 0x48433b),
                    (TyreRadius, .914f, Rubber), (TyreRadius, .581f, Ink));
                m.Turned(axis, 36, (0, 1.073f, Ink), (.237f, 1.092f, Shade), (.304f, .995f, Steel),
                    (.418f, .974f, paint), (.461f, 1.004f, paint), (.479f, 1.061f, paint),
                    (.508f, 1.065f, Bare), (.529f, 1.043f, Steel), (.54f, .946f, Shade));
                for (int i = 0; i < 8; i++)
                {
                    var r = Polar(i * Mathf.PI / 4);
                    var p = r * .38f;
                    m.Turned(p, 8, (0, 1.003f, Ink), (.046f, 1.005f, Ink),
                        (.061f, 1.027f, Shade), (.078f, 1.02f, paint));
                    var s = Polar((i + .5f) * Mathf.PI / 4);
                    var v = Left(s);
                    m.Plate(1.11f, paint, .141f, .016f, s * .192f + v * .052f, s * .442f + v * .032f,
                        s * .451f - v * .032f, s * .194f - v * .052f);
                    m.Stud(s.x * .284f, s.y * .284f, 1.117f, .034f);
                }
                int stripe = variant == 2 ? Chalk : Ochre;
                var mark = Polar((variant * 3 + .5f) * Mathf.PI / 4);
                m.Bar(mark * .323f, mark * .438f, .059f, 1.116f, stripe);
                m.Bar(mark * .465f, mark * .533f, .077f, 1.076f, stripe);
                m.Bar(mark * .548f, mark * .58f, .068f, .981f, stripe);
                m.Turned(axis, 20, (0, 1.171f, Coal), (.167f, 1.188f, Ink),
                    (.213f, 1.201f, Steel), (.239f, 1.19f, Cast), (.269f, 1.087f, Shade));
                return m;
            }

            private static Press DriveWheel(bool toothed)
            {
                var m = new Press();
                var axis = Vector2.zero;
                if (toothed)
                {
                    for (int i = 0; i < Teeth; i++)
                    {
                        var r = Polar((i + .5f) * (2 * Mathf.PI / Teeth));
                        var n = Left(r);
                        m.Plate(.97f, 0xb8915c, .28f, .018f,
                            r * .531f - n * .107f, r * .676f - n * .052f,
                            r * .676f + n * .052f, r * .531f + n * .107f);
                        m.Bar(r * .633f - n * .051f, r * .633f + n * .051f, .027f, .979f, Rim);
                    }
                }
                else m.Disk(0, 0, TyreRadius, .96f, Rubber, 40, .024f, .33f);

                m.Turned(axis, 40, (0, .899f, Ink), (.401f, .904f, Coal), (.433f, .972f, Ink),
                    (.494f, 1.061f, toothed ? 0x8c512e : Steel), (.522f, 1.081f, toothed ? 0xbb7840 : Bare),
                    (.547f, 1.088f, Bare), (.563f, 1.071f, Rim), (.583f, 1.053f, Steel),
                    (.585f, .856f, Coal));
                int spokes = toothed ? Teeth : 6;
                for (int i = 0; i < spokes; i++)
                {
                    var v = Polar(i * 2 * Mathf.PI / spokes);
                    var edge = Left(v);
                    float root = toothed ? .054f : .087f;
                    float tip = toothed ? .042f : .126f;
                    m.Plate(1.125f, toothed ? Cast : Bare, .209f, .023f, v * .24f + edge * root,
                        v * .515f + edge * tip, v * .515f - edge * tip, v * .24f - edge * root);
                    if (toothed) m.Disk(.456f * v.x, .456f * v.y, .023f, 1.139f, Ink, 6);
                    else
                    {
                        m.Bar(v * .342f, v * .467f, .093f, 1.147f, Shade, .017f);
                        m.Stud(v.x * .417f, v.y * .417f, 1.16f, .043f);
                    }
                }
                m.Turned(axis, 24, (0, 1.306f, Cast), (.137f, 1.293f, toothed ? 0x9b5931 : Steel),
                    (.188f, 1.246f, toothed ? Rust : Bare), (.206f, 1.181f, Ink),
                    (.277f, 1.193f, Shade), (.311f, 1.239f, Bare), (.349f, 1.211f, Steel),
                    (.371f, 1.109f, Coal));
                for (int i = 0; i < 8; i++)
                {
                    var p = Polar(i * Mathf.PI / 4) * .248f;
                    m.Stud(p.x, p.y, 1.208f, .032f);
                }
                var mark = Polar(Mathf.PI / 8);
                m.Bar(mark * .124f, mark * .18f, .052f, 1.301f, Ochre);
                m.Bar(mark * .227f, mark * .281f, .044f, 1.218f, Ochre);
                m.LoadPin(axis, .123f, 1.335f, toothed ? Cast : Bare);
                return m;
            }

            private static Press Carrier()
            {
                var m = new Press();
                m.Disk(0, 0, ReturnRadius, 1.11f, Ink, 20, .018f, .21f);
                m.Disk(0, 0, .126f, 1.14f, Bare, 16);
                m.Disk(0, 0, .10f, 1.16f, Coal, 12);
                m.Bar(P(-.123f, 0), P(.123f, 0), .039f, 1.18f, Cast);
                m.Stud(0, 0, 1.20f, .048f);
                return m;
            }

            private static Press Rocker(float span)
            {
                var m = new Press();
                var joint = P(0, RockerRise);
                for (int side = -1; side <= 1; side += 2)
                {
                    var axle = P(span * .5f * side, 0);
                    var aim = Left((axle - joint).normalized);
                    m.Plate(1.297f, Coal, .157f, .039f, joint - aim * .181f, joint + aim * .181f,
                        axle + aim * .135f, axle - aim * .135f);
                    m.Plate(1.366f, Steel, .163f, .037f, joint - aim * .139f, joint + aim * .139f,
                        axle + aim * .109f, axle - aim * .109f);
                    var neck = Vector2.Lerp(joint, axle, .239f);
                    var baseLine = Vector2.Lerp(joint, axle, .786f);
                    m.Bar(neck, baseLine, .081f, 1.379f, Shade, .018f);
                    m.Bar(neck + aim * .044f, baseLine + aim * .044f, .021f, 1.392f, Cast);
                    m.LoadPin(axle, .193f, 1.419f, 0x938469);
                }
                m.Disk(0, joint.y, .225f, 1.402f, Steel, 16, .038f, .24f);
                m.LoadPin(joint, .178f, 1.446f, 0x9d6943);
                return m;
            }

            // Telescoping damper nested in the compression spring. Its mesh
            // runs from 0 to 1, scaled to the current joint-to-hanger span.
            private static Press Spring()
            {
                var m = new Press();
                m.Panel(-.122f, .04f, .122f, .93f, 1.17f, Ink, .046f);
                m.Box(-.082f, .06f, .082f, .94f, 1.19f, Bare);
                m.Box(-.048f, .06f, -.019f, .94f, 1.197f, Chalk);
                m.Coil(P(0, .186f), P(0, .855f), 1.187f, .153f, .047f, 5, 0xa76635);
                m.Panel(-.213f, .126f, .213f, .234f, 1.399f, Cast, .032f);
                m.Panel(-.214f, .81f, .214f, .926f, 1.399f, Cast, .032f);
                return m;
            }

            private static void Hanger(Press m, float x)
            {
                m.Panel(x - .29f, HangerY - .1f, x + .29f, -.15f, 1.45f, Steel, .096f);
                m.Panel(x - .17f, HangerY - .136f, x + .17f, -.26f, 1.48f, Shade, .08f);
                m.LoadPin(P(x, HangerY), .109f, 1.507f, Bare);
            }

            private static void Carriage(Press m, float left, float right)
            {
                m.Plate(.60f, Ink, 1.29f, .05f, P(left + .46f, -.02f), P(right - .46f, -.02f),
                    P(right - .46f, -1.26f), P(right - 1.8f, -1.53f),
                    P(left + 1.8f, -1.53f), P(left + .46f, -1.26f));
                m.Panel(left + 1.01f, -1.019f, right - 1.01f, .04f, .685f, 0x343a36);
                m.Tube(left + 1.251f, right - 1.191f, -.924f, .769f, .042f, Steel);
                m.Tube(left + 1.49f, right - 1.829f, -.801f, .718f, .027f, 0x835738);
                // Dark service pockets between the spring towers. A short
                // train leaves the space between plugs to the tension jack.
                float length = right - left - 4.196f;
                int pockets = Mathf.FloorToInt(length / 1.841f);
                for (int i = 0; i < pockets; i++)
                {
                    float x = left + 2.098f + (i + .5f) * length / pockets;
                    float half = length / pockets * .398f;
                    m.Panel(x - half, -.717f, x + half, -.404f, .718f, Ink, .114f);
                    m.Panel(x - half + .068f, -.684f, x + half - .068f, -.467f, .741f, Coal, .061f);
                    m.Bar(P(x - half, -.911f), P(x - half + .233f, -.504f), .106f, .845f, Shade, .022f);
                    m.Stud(x + half - .179f, -.592f, .826f);
                }
                m.Tube(right - 2.239f, right - 1.19f, -.914f, .821f, .107f, Bare);
                m.Tube(right - 2.277f, right - 1.844f, -.914f, .851f, .149f, Moss);
                m.Tube(right - 1.996f, right - 1.889f, -.914f, .854f, .164f, Coal);
                // Welded ribs and an inspection plug flank the final drive.
                for (int i = 0; i < 2; i++)
                {
                    float end = i == 0 ? left : right;
                    float sign = i == 0 ? 1 : -1;
                    var plug = P(end + sign * 1.77f, -.665f);
                    m.Bar(P(end + sign * 1.48f, -.92f), P(end + sign * 1.99f, -.424f), .127f, .815f, Steel, .021f);
                    m.LoadPin(plug, .114f, .881f, 0x827965);
                }
                // Short guards protect the mounting brackets, leaving the
                // moving return run visible beneath their bottom flange.
                int count = Mathf.RoundToInt((right - left) / 2.85f);
                float span = (right - left - 1.08f) / count;
                for (int i = 0; i < count; i++)
                {
                    float a = left + .54f + i * span, b = a + span - .044f;
                    m.Panel(a, -.174f, b, .067f, 1.8f, i % 2 == 0 ? Moss : Steel, .083f);
                    m.Box(a + .074f, -.14f, b - .08f, -.118f, 1.81f, Bare);
                    m.Studs(P(a + .21f, -.055f), P(b - .21f, -.055f), 3, 1.83f);
                    float hinge = a + .31f;
                    m.Panel(hinge, -.24f, hinge + .24f, .108f, 1.95f, Cast, .05f);
                    m.Stud(hinge + .12f, -.16f, 1.97f, .049f);
                }
            }
        }
    }
}
