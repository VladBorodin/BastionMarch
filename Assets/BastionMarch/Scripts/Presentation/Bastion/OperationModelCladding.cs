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
                switch (_frame)
                {
                    case OpFrame.Tracked:
                        for (int i = 0; i < 2; i++)
                        {
                            float x = 10.37f + i * 19.03f;
                            m.Panel(x, 4.322f, x + 7.589f, 5.703f, 2.337f, Shade, .141f);
                            for (int j = 0; j < 11; j++)
                            {
                                float u = x + .126f + .67f * j;
                                m.Panel(u, 4.42f, u + .596f, 5.597f, 2.399f, Coal, .097f);
                                m.Panel(u + .041f, 4.518f, u + .507f, 5.542f, 2.45f,
                                    j % 3 == 0 ? 0x7d6953 : Steel, .057f, .036f);
                                m.Bar(P(u + .186f, 4.684f), P(u + .186f, 5.358f), .077f, 2.48f, Ink);
                                m.Stud(u + .384f, 4.617f, 2.509f);
                                m.Stud(u + .384f, 5.435f, 2.509f);
                            }
                            m.Pipe(2.511f, Bare, .09f, P(x + .113f, 4.452f), P(x + 7.46f, 4.452f),
                                P(x + 7.467f, 5.42f));
                        }
                        m.Plate(2.431f, Shade, .238f, .09f, P(55.29f, 2.113f), P(55.997f, 5.908f),
                            P(62.49f, 5.908f), P(63.491f, 2.113f));
                        m.Plate(2.508f, _shadow, .171f, .067f, P(55.66f, 2.276f), P(56.223f, 5.741f),
                            P(62.245f, 5.741f), P(63.2f, 2.276f));
                        for (int j = 0; j < 3; j++)
                        {
                            float x = 56.119f + j * 1.092f;
                            m.Bar(P(x, 2.38f), P(x + 1.45f, 5.619f), .546f, 2.537f, _stripe);
                        }
                        Louvres(m, 60.123f, 2.739f, 6, 1.562f);
                        m.Studs(P(55.881f, 2.477f), P(62.951f, 2.477f), 12, 2.611f, .059f);
                        Wear(m, 56.49f, 61.357f, 4.112f, 2.628f, 49);
                        ServicePipe(m, 22.06f, 33.61f, 6.513f);
                        break;

                    case OpFrame.Walker:
                        // Paired dampers and their pinned clevises, mirrored
                        // about the centre, correspond to the opposed legs.
                        Damper(m, 4.278f, 1, 3.61f);
                        Damper(m, 15.633f, 1, 5.532f);
                        Damper(m, 38.363f, -1, 5.532f);
                        Damper(m, 49.723f, -1, 3.61f);
                        ServicePipe(m, 20.171f, 29.82f, 6.482f);
                        break;

                    case OpFrame.Wheeled:
                        Spare(m, 6.194f, 2.326f);
                        Spare(m, 18.198f, 2.326f);
                        ServicePipe(m, 12.211f, 24.132f, 4.546f);
                        m.Plate(2.57f, _paint, .355f, .143f, P(34.85f, 2.171f), P(35.62f, 4.167f),
                            P(41.123f, 4.169f), P(44.672f, 2.171f));
                        m.Bar(P(35.459f, 2.493f), P(43.461f, 2.493f), .347f, 2.67f, _stripe);
                        m.Bar(P(35.587f, 2.769f), P(42.793f, 2.769f), .113f, 2.68f, _trim);
                        m.Studs(P(35.651f, 2.298f), P(43.754f, 2.298f), 8, 2.717f);
                        for (int j = 0; j < 7; j++)
                        {
                            float x = 35.817f + j * .763f;
                            m.Bar(P(x, 3.086f), P(x + .364f, 3.814f), .349f, 2.628f, Shade);
                            m.Bar(P(x + .133f, 3.078f), P(x + .497f, 3.813f), .097f, 2.673f, Bare);
                        }
                        break;

                    case OpFrame.Gravity:
                        for (int i = 0; i < 3; i++)
                        {
                            float x = i == 0 ? 4.986f : i == 1 ? 15.71f : 34.18f;
                            m.Panel(x - 1.559f, .872f, x + 1.561f, 3.447f, 2.393f, Shade, .318f);
                            m.Panel(x - 1.393f, 1.017f, x + 1.381f, 3.27f, 2.459f, 0x485453, .276f);
                            for (int s = -1; s <= 1; s += 2)
                            {
                                float c = x + .638f * s;
                                m.Panel(c - .438f, 1.111f, c + .432f, 3.132f, 2.49f, Coal, .113f);
                                for (int j = 0; j < 8; j++)
                                {
                                    float y = 1.25f + j * .231f;
                                    m.Bar(P(c - .324f, y), P(c + .329f, y), .17f, 2.539f, 0x9b5434);
                                    m.Bar(P(c - .29f, y + .031f), P(c + .243f, y + .031f), .058f,
                                        2.573f, 0xd79c62);
                                }
                                m.Panel(c - .103f, 1.086f, c + .102f, 3.157f, 2.643f, Steel, .041f);
                                m.Stud(c, 1.295f, 2.691f);
                                m.Lamp(c - .051f, 2.471f, c + .051f, 2.961f, 2.701f, 0x9de7ca);
                            }
                        }
                        ServicePipe(m, 15.047f, 22.538f, 4.591f);
                        break;

                    case OpFrame.Base:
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
                        break;
                }
            }

            private void Boarding(Press m, float x, float r)
            {
                m.Panel(x, 2.129f, r, 5.813f, 2.374f, Shade, .213f);
                m.Panel(x + .134f, 2.296f, r - .179f, 5.669f, 2.463f, _shadow, .175f);
                float mid = (x + r) * .5f;
                Louvres(m, x + .463f, 4.307f, 4, r - x - .967f);
                m.Panel(x + .328f, 2.411f, r - .337f, 4.025f, 2.511f, _paint, .183f);
                m.Pipe(2.558f, Bare, .089f, P(mid - .41f, 3.17f), P(mid - .29f, 3.321f),
                    P(mid + .29f, 3.321f), P(mid + .41f, 3.17f));
                m.Studs(P(x + .512f, 2.623f), P(r - .523f, 2.623f), 7, 2.589f, .058f);
            }

            private void Damper(Press m, float x, int sign, float top)
            {
                var a = P(x, .937f);
                var b = P(x + sign * (top - .36f), top);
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
