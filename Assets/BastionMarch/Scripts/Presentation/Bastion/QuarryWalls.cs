using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static class QuarryWalls
    {
        internal static void Build(Transform site, Material flat)
        {
            var b = new ShowcaseBatch();
            // The service road extends 2.05 above the datum. The spoil bank
            // covers its far edge but remains behind all moving vehicles.
            b.Rect(0, -1.08f, 28, 3.18f, 4.12f, 0x85705a);
            b.Rect(0, -100, 28, 99.02f, -6.38f, 0x141919);
            var rng = new System.Random(24078);
            for (int j = 0; j < 42; j++)
            {
                float x = j * 2f / 3;
                float high = 2.26f + rng.Next(8) * .067f;
                b.Disc(x + .306f, 2.04f, .732f, high - 1.99f, 4, j % 4 == 0 ? 0x9b8162 : 0x947959, 6);
                b.Triangle(x, 2.11f, x + .32f, high, x + .65f, 2.19f, 3.94f, 0xad926c);
                b.Rect(x, 1.46f, .61f, .471f, 3.92f, j % 3 == 0 ? 0x76644e : 0x8c7458);
            }

            // Old ore chutes on the far lip occupy the positions of two
            // road markers which would otherwise appear suspended mid-air.
            for (int k = 0; k < 2; k++)
            {
                float x = 6 + k * 16;
                b.Rect(x - .899f, .794f, 1.799f, 3.03f, 3.721f, 0x776a53);
                b.Rect(x - .858f, 2.711f, 1.713f, .758f, 3.69f, 0x4f4d41);
                for (int i = 0; i < 4; i++)
                    b.Rect(x - .711f + i * .383f, 2.824f, .259f, .494f, 3.68f,
                        i == k + 1 ? 0xb48c56 : 0x69634f);
                b.Rect(x - 1.124f, 3.692f, 2.248f, .217f, 3.64f, 0x535447);
                b.Rect(x - .655f, 3.87f, .742f, .23f, 3.68f, 0x66614f);
                b.Rect(x - .492f, 4.04f, .134f, .586f, 3.68f, 0x625e4f);
                b.Line(x - 1.32f, 1.74f, x - .79f, 3.62f, .133f, 3.61f, 0x5c5748);
                b.Line(x + 1.32f, 1.74f, x + .79f, 3.62f, .133f, 3.61f, 0x5c5748);
                for (int i = -1; i <= 1; i += 2)
                {
                    float u = x + i * .66f;
                    b.Line(u, 1.837f, u, 2.384f, .173f, 3.59f, 0x574e40);
                    b.Line(u, 1.83f, u + i * 1.46f, 1.06f, .142f, 3.57f, 0x48483d);
                }
            }

            // A sagging utility cable belongs to the distant quarry face.
            for (int i = 0; i < 24; i++)
            {
                float u = i * 2f / 3;
                float Dip(float x) => 3.72f - x * (16 - x) * .021f;
                b.Line(6 + u, Dip(u), 6 + u + .671f, Dip(u + .671f), .047f, 3.5f, 0x5b5949);
                if (i % 5 == 2) b.Rect(5.972f + u, Dip(u) - .245f, .078f, .278f, 3.49f, 0x48483d);
            }
            b.Rect(0, -1.03f, 28, 2.72f, 3.48f, 0x534e42);
            b.Rect(0, 1.43f, 28, .31f, 3.46f, 0x766751);
            b.Rect(0, 1.632f, 28, .09f, 3.44f, 0xad875b);
            b.Rect(0, .94f, 28, .314f, 3.43f, 0x3e4038);
            b.Rect(0, -1.014f, 28, 1.785f, 3.39f, 0x3f4039);
            for (int i = 0; i < 14; i++)
            {
                float x = i * 2;
                b.Rect(x, -.984f, .187f, 2.534f, 3.32f, 0x63594a);
                b.Line(x + .187f, 1.318f, x + 1.99f, -.811f, .132f, 3.29f, 0x4e4b40);
                b.Rect(x + .05f, 1.68f, .067f, .661f, 3.27f, 0x5c5849);
                if (i % 5 != 3) b.Rect(x, 2.31f, 2.05f, .069f, 3.26f, 0x675c49);
                if (i % 4 == 0) continue;
                b.Rect(x + .366f, .98f, 1.427f, .191f, 3.28f, 0x2d332f);
                if (i % 3 == 1) b.Rect(x + .437f, 1.041f, .832f, .087f, 3.26f, 0xcd8c42);
            }
            b.Rect(0, -.93f, 28, .38f, 3.24f, 0x343632);
            b.Rect(0, -.569f, 28, .083f, 3.22f, 0x70604e);

            // The near shoulder includes gravel and a service duct in front
            // of the ordinary road mesh. Mask those only below wheel level.
            for (int i = 0; i < 7; i++)
            {
                float x = i * 4;
                b.Rect(x, -4.92f, 4, 3.96f, -6.401f, 0x333632);
                b.Rect(x, -8.73f, .372f, 7.77f, -6.412f, 0x373831);
                b.Line(x, -1.123f, x + 4, -4.84f, .224f, -6.42f, 0x404039);
                b.Line(x, -4.84f, x + 4, -1.123f, .161f, -6.43f, 0x2a2f2c);
                b.Rect(x + .552f, -3.4f, 3.12f, 1.544f, -6.45f, 0x272b29);
                for (int j = 0; j < 5; j++)
                    b.Rect(x + .64f, -2.167f - j * .252f, 2.948f, .124f, -6.46f, 0x393933);
                b.Rect(x + .757f, -4.31f, 2.69f, .352f, -6.47f, 0x292d28);
                b.Rect(x + .892f, -4.17f, i % 3 == 1 ? 1.484f : .52f, .127f, -6.48f,
                    i % 2 == 0 ? 0x905531 : 0xba6b36);
            }
            b.Rect(0, -5.899f, 28, .762f, -6.51f, 0x191f20);
            b.Rect(0, -5.39f, 28, .165f, -6.52f, 0x49453a);
            b.Rect(0, -5.22f, 28, .054f, -6.54f, 0x7d6347);
            for (int i = 0; i < 7; i++)
            {
                float x = 4 * i;
                b.Rect(x, -26.4f, .379f, 20.513f, -6.53f, 0x252825);
                b.Line(x, -5.881f, x + 3.981f, -11.22f, .139f, -6.541f, 0x212423);
                b.Line(x, -11.22f, x + 3.981f, -5.881f, .086f, -6.552f, 0x272927);
                if (i % 3 == 2)
                    b.Rect(x + .081f, -7.942f, .18f, .226f, -6.566f, 0x9a4f2e);
            }
            for (int i = 0; i < 2; i++)
            {
                float edge = 28 * i, sign = i == 0 ? 1 : -1;
                // Fractured bench ends, with non-mirrored bedding seams.
                for (int j = 0; j < 30; j++)
                {
                    float y = -.973f - j * .581f;
                    float w = .381f + j * .125f + rng.Next(13) * .098f;
                    int shade = j > 14 ? 0x232423 : j % 3 == i ? 0x504537 : 0x443d33;
                    b.Disc(edge, y - .681f, w, .672f, -6.593f, shade, 7);
                    b.Triangle(edge - sign * 2.51f, y - .692f, edge, y,
                        edge + sign * (w - .041f), y - .577f, -6.605f, j > 12 ? 0x34332d : 0x63523f);
                }
                for (int k = 0; k < 3; k++)
                {
                    float x = edge + sign * (3.912f + .462f * k);
                    b.Line(edge + sign * .419f, -3.595f, x, -7.821f - k, .096f, -6.628f, 0x181e1c);
                    b.Line(x, -7.821f - k, x, -21, .091f, -6.632f, 0x1b201f);
                }
            }
            b.Finish(site, "Old quarry shaft", flat);
        }
    }
}
