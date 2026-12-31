using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class OperationSkin
        {
            // Different maintenance access, spare parts and power runs.
            // These sit on the side plates, within the ballistic outline.
            private void Outfitting(Press m)
            {
                ServicePipe(m, 6.1f, 22.319f, 4.28f);
                ServicePipe(m, 24.903f, 35.19f, 8.527f);
                for (int side = 0; side < 2; side++)
                {
                    float x = side == 0 ? 25.917f : 50.206f;
                    m.Panel(x, .123f, x + 5.821f, 7.868f, 2.402f, _shadow, .221f);
                    m.Panel(x + .201f, .226f, x + 5.582f, 7.642f, 2.449f, Coal, .192f);
                    if (side == 0)
                    {
                        for (int i = 0; i < 2; i++)
                        {
                            float a = x + .319f + 2.564f * i;
                            m.Panel(a, .34f, a + 2.476f, 6.571f, 2.579f, Steel, .215f);
                            for (int k = 0; k < 7; k++)
                            {
                                float y = .589f + k * .843f;
                                m.Panel(a + .118f, y, a + 2.316f, y + .729f, 2.618f, _shadow, .162f);
                                m.Box(a + .307f, y + .507f, a + 2.174f, y + .561f, 2.654f, Bare);
                            }
                        }
                        for (int j = 0; j < 11; j++)
                            m.Bar(P(x + .495f + j * .45f, 6.853f), P(x + .732f + j * .45f, 7.39f),
                                .207f, 2.617f, Amber);
                    }
                    else
                    {
                        for (int j = 0; j < 8; j++)
                        {
                            float a = x + .633f + .644f * j;
                            m.Panel(a - .261f, .779f, a + .261f, 7.34f, 2.59f, 0x6a4832, .123f);
                            m.Box(a - .166f, 1.027f, a - .04f, 7.079f, 2.651f, 0xb2774b);
                        }
                        for (int k = 0; k < 4; k++)
                        {
                            float y = 1.017f + k * 1.911f;
                            m.Panel(x - .086f, y, x + 5.873f, y + .311f, 2.709f, Steel, .062f);
                            m.Studs(P(x + .171f, y + .147f), P(x + 5.697f, y + .147f), 7, 2.757f);
                        }
                    }
                }
            }

            private void Damper(Press m, float x, int sign, float y, float span)
            {
                var a = P(x, y + .892f);
                var b = P(x + sign * span, y + 3.11f);
                m.Bar(a, b, .932f, 2.533f, Shade, .115f);
                m.Bar(a, b, .388f, 2.567f, Bare);
                m.Bar(a, Vector2.Lerp(a, b, .516f), .736f, 2.598f, 0x6f5842, .066f);
                m.Bar(Vector2.Lerp(a, b, .161f), Vector2.Lerp(a, b, .487f), .302f, 2.619f, _stripe);
                for (int i = 0; i < 2; i++)
                {
                    var q = i == 0 ? a : b;
                    m.Disk(q.x, q.y, .628f, 2.671f, 0x594537, 18);
                    m.Disk(q.x, q.y, .471f, 2.732f, _stripe, 18);
                    m.Disk(q.x, q.y, .348f, 2.787f, Coal, 16);
                    m.Stud(q.x, q.y, 2.821f, .172f);
                }
                m.Studs(a, Vector2.Lerp(a, b, .438f), 5, 2.666f);
            }

            private static void Spare(Press m, float x, float y)
            {
                m.Disk(x, y, 1.487f, 2.452f, Shade, 26);
                m.Disk(x, y, 1.311f, 2.469f, Ink, 26, .091f);
                m.Disk(x, y, .812f, 2.51f, Steel, 22);
                m.Disk(x, y, .679f, 2.526f, Shade, 22);
                for (int i = 0; i < 19; i++)
                {
                    float t = i * 2 * Mathf.PI / 19;
                    Vector2 v = P(Mathf.Cos(t), Mathf.Sin(t)), p = P(x, y);
                    m.Bar(p + v * 1.188f, p + v * 1.379f, .178f, 2.573f, 0x41433c);
                    if (i % 2 == 0) m.Bar(p + v * .228f, p + v * .686f, .128f, 2.538f, Bare);
                }
                m.Stud(x, y, 2.612f, .264f);
            }

            private static void Louvres(Press m, float x, float y, int count, float width)
            {
                m.Panel(x - .098f, y - .089f, x + width + .102f, y + count * .254f, 2.523f, Ink);
                for (int j = 0; j < count; j++)
                    m.Bar(P(x, y + .254f * j), P(x + width, y + .254f * j), .163f, 2.57f, Steel, .036f);
            }

            private static void ServicePipe(Press m, float x, float end, float y)
            {
                for (int i = 0; i < 2; i++)
                {
                    float start = x + .36f * i;
                    float h = y + .379f * i;
                    float r = end - .35f * i;
                    m.Pipe(2.402f, Coal, .302f, P(start, y - .556f), P(start, h - .18f),
                        P(start + .19f, h), P(r, h), P(r + .296f, h + .212f));
                    m.Pipe(2.467f, i == 0 ? 0x98603f : Bare, .139f, P(start, y - .556f),
                        P(start, h - .18f), P(start + .19f, h), P(r, h), P(r + .296f, h + .212f));
                    for (float a = start + .21f; a < r - .22f; a += 1.559f)
                        m.Panel(a, h - .129f, a + .117f, h + .126f, 2.501f, Steel, .031f);
                }
            }
        }
    }
}
