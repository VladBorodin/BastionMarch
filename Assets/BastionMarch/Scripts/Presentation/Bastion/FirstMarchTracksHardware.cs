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
            private static Press Shoe(float pitch)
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
                m.Disk(0, -.019f, .074f, 1.70f, Ink, 8);
                m.Disk(0, -.019f, .055f, 1.71f, 0x9E9279, 8);
                m.Disk(0, -.019f, .027f, 1.72f, Coal, 6);
                return m;
            }

            private static Press Roller(int variant)
            {
                var m = new Press();
                int paint = variant == 1 ? 0x77725d : variant == 2 ? 0x696d5a : 0x686459;
                m.Disk(0, 0, TyreRadius, .96f, Rubber, 40, .029f, .32f);
                m.Disk(0, 0, .547f, 1.01f, Steel, 36, .019f, .09f);
                m.Disk(0, 0, .516f, 1.04f, Rim, 36);
                m.Disk(0, 0, .487f, 1.07f, paint, 36, .03f, .09f);
                m.Disk(0, 0, .354f, 1.1f, 0x3f433d, 28);
                for (int i = 0; i < 8; i++)
                {
                    var r = Polar(i * Mathf.PI / 4);
                    var p = r * .38f;
                    m.Disk(p.x, p.y, .066f, 1.13f, Ink, 10);
                    m.Disk(p.x, p.y, .039f, 1.15f, Rubber, 8);
                    var s = Polar((i + .5f) * Mathf.PI / 4);
                    m.Bar(s * .195f, s * .451f, .071f, 1.16f, paint, .018f);
                    m.Disk(s.x * .31f, s.y * .31f, .023f, 1.18f, Rim, 6);
                }
                // A witness mark makes slow rolling and reversals visible.
                m.Bar(P(.345f, 0), P(.54f, 0), .082f, 1.185f, variant == 2 ? Chalk : Ochre);
                m.Disk(0, 0, .254f, 1.20f, Cast, 16, .025f, .12f);
                m.Disk(0, 0, .217f, 1.22f, Shade, 16);
                return m;
            }

            private static Press DriveWheel(bool toothed)
            {
                var m = new Press();
                if (toothed)
                {
                    for (int i = 0; i < Teeth; i++)
                    {
                        var r = Polar((i + .5f) * (2 * Mathf.PI / Teeth));
                        var n = Left(r);
                        m.Plate(.97f, 0xb8915c, .28f, .018f,
                            r * .53f - n * .107f, r * .676f - n * .052f,
                            r * .676f + n * .052f, r * .53f + n * .107f);
                    }
                }
                else m.Disk(0, 0, TyreRadius, .96f, Rubber, 40, .024f, .33f);

                m.Disk(0, 0, .586f, 1.01f, Bare, 40, .032f, .22f);
                m.Disk(0, 0, .537f, 1.06f, toothed ? 0x9d673e : Steel, 36, .021f, .1f);
                m.Disk(0, 0, .497f, 1.09f, Coal, 36);
                int spokes = toothed ? Teeth : 8;
                for (int i = 0; i < spokes; i++)
                {
                    var v = Polar(i * 2 * Mathf.PI / spokes);
                    m.Bar(v * .214f, v * .52f, toothed ? .102f : .127f, 1.11f, toothed ? Cast : Bare, .024f);
                    m.Disk(.45f * v.x, .45f * v.y, .029f, 1.14f, Ink, 6);
                }
                m.Disk(0, 0, .315f, 1.17f, Steel, 16, .026f, .22f);
                m.Disk(0, 0, .275f, 1.18f, Coal, 16);
                m.Disk(0, 0, .205f, 1.21f, toothed ? Rust : Bare, 10, .032f, .11f);
                for (int i = 0; i < 8; i++)
                {
                    var p = Polar(i * Mathf.PI / 4) * .241f;
                    m.Disk(p.x, p.y, .026f, 1.21f, Rim, 6);
                }
                m.Disk(0, 0, .127f, 1.23f, Shade, 8);
                m.Bar(P(.078f, 0), P(.287f, 0), .06f, 1.28f, Ochre);
                m.Stud(0, 0, 1.29f, .069f);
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
                    m.Bar(joint, axle, .255f, 1.25f, Coal);
                    m.Bar(joint, axle, .181f, 1.36f, Steel, .04f);
                    m.Bar(joint, axle, .048f, 1.39f, Cast);
                    m.Disk(axle.x, 0, .191f, 1.417f, Steel, 12, .028f, .20f);
                    m.Disk(axle.x, 0, .135f, 1.44f, 0x857867, 10);
                    m.Disk(axle.x, 0, .103f, 1.455f, Coal, 8);
                    m.Stud(axle.x, 0, 1.47f, .059f);
                }
                m.Disk(0, joint.y, .196f, 1.43f, Cast, 16, .038f, .24f);
                m.Disk(0, joint.y, .143f, 1.45f, Ink, 12);
                m.Disk(0, joint.y, .099f, 1.47f, Rust, 8);
                m.Stud(0, joint.y, 1.49f, .051f);
                return m;
            }

            // Telescoping damper nested in the compression spring. Its mesh
            // runs from 0 to 1, scaled to the current joint-to-hanger span.
            private static Press Spring()
            {
                var m = new Press();
                m.Panel(-.122f, .04f, .122f, .93f, 1.24f, Ink, .046f);
                m.Box(-.082f, .06f, .082f, .94f, 1.26f, Bare);
                m.Box(-.048f, .06f, -.019f, .94f, 1.27f, Chalk);
                for (int j = 0; j < 5; j++)
                {
                    float y = .24f + .124f * j;
                    m.Bar(P(-.161f, y), P(.161f, y + .09f), .075f, 1.28f, 0x865637, .017f);
                    m.Bar(P(-.135f, y + .013f), P(.107f, y + .083f), .023f, 1.29f, 0xd19556);
                }
                m.Panel(-.18f, .125f, .18f, .221f, 1.31f, Cast, .032f);
                m.Panel(-.18f, .825f, .18f, .934f, 1.31f, Cast, .032f);
                return m;
            }

            private static void Hanger(Press m, float x)
            {
                m.Panel(x - .29f, HangerY - .1f, x + .29f, -.15f, 1.45f, Steel, .096f);
                m.Panel(x - .17f, HangerY - .136f, x + .17f, -.26f, 1.48f, Shade, .08f);
                m.Stud(x, HangerY, 1.50f, .071f);
            }

            private static void Carriage(Press m, float left, float right)
            {
                m.Plate(.60f, Ink, 1.29f, .05f, P(left + .46f, -.02f), P(right - .46f, -.02f),
                    P(right - .46f, -1.26f), P(right - 1.8f, -1.53f),
                    P(left + 1.8f, -1.53f), P(left + .46f, -1.26f));
                m.Panel(left + 1.01f, -1.01f, right - 1.01f, .04f, .74f, 0x373c37);
                m.Box(left + 1, -.918f, right - 1, -.857f, .75f, Steel);
                // Welded ribs and an inspection plug flank the final drive.
                for (int i = 0; i < 2; i++)
                {
                    float end = i == 0 ? left : right;
                    float sign = i == 0 ? 1 : -1;
                    var plug = P(end + sign * 1.77f, -.665f);
                    m.Bar(P(end + sign * 1.48f, -.92f), P(end + sign * 1.99f, -.424f), .127f, .815f, Steel, .021f);
                    m.Disk(plug.x, plug.y, .113f, .845f, Ink, 10);
                    m.Stud(plug.x, plug.y, .866f, .066f);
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
