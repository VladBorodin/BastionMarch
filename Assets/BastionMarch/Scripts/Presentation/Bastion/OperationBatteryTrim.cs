using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class OperationSkin
        {
            // Access to the recoil oil circuit on the tracked battery. Everything
            // stays within the door and is part of the existing side mesh.
            private void OilStation(Press m, float x, float y, float span)
            {
                const int oxide = 0x98442b;
                float r = x + span - .513f;
                float l = r - 2.69f;
                m.Panel(l, y + .49f, r, y + 1.352f, 2.11f, Shade, .102f, .039f);
                m.Panel(l + .083f, y + .576f, r - .081f, y + 1.26f, 2.159f, Ink, .075f);
                for (int j = 0; j < 2; j++)
                {
                    float high = y + .741f + .347f * j;
                    m.Tube(l + .162f, r - .146f, high, 2.215f, .095f, j == 1 ? 0xb87646 : Steel);
                    for (int k = 0; k < 2; k++)
                    {
                        float a = l + .291f + 1.91f * k;
                        m.Tube(a, a + .161f, high, 2.234f, .126f, Bare);
                        m.Tube(a + .071f, a + .101f, high, 2.235f, .131f, Coal);
                    }
                }
                m.Panel(l + .641f, y + .531f, l + 1.729f, y + 1.38f, 2.34f, _shadow, .11f, .053f);
                m.Panel(l + .681f, y + .684f, l + 1.686f, y + 1.269f, 2.399f, _paint, .068f);
                for (int j = 0; j < 2; j++)
                {
                    float p = l + .864f + .45f * j;
                    m.Bar(P(p, y + .69f), P(p + .203f, y + 1.249f), .127f, 2.413f, j == 0 ? oxide : _trim);
                    m.Stud(p, y + .606f, 2.406f, .035f);
                }
                m.Disk(r - .663f, y + .91f, .237f, 2.395f, Coal, 16, .03f, .12f);
                m.Disk(r - .663f, y + .91f, .192f, 2.448f, oxide, 12, .035f, .071f);
                m.Bar(P(r - .799f, y + .802f), P(r - .524f, y + 1.014f), .056f, 2.501f, Bare);
                m.Stud(r - .663f, y + .91f, 2.511f, .046f);
                // Maker's plate, inspection glass, retaining clamps and weld.
                float plate = x + 2.082f;
                m.Panel(plate, y + .772f, plate + .937f, y + 1.23f, 2.103f, Coal, .035f);
                for (int j = 0; j < 4; j++)
                {
                    float p = plate + .109f + j * .193f;
                    m.Lamp(p, y + 1.08f, p + .142f, y + 1.154f, 2.129f, j < 3 ? 0x9ac4b2 : 0x624731);
                    m.Box(p, y + .861f, p + (j < 2 ? .166f : .07f), y + .889f, 2.136f, Bare);
                }
                for (int j = 0; j < 3; j++)
                {
                    float u = x + .491f + (span - 1.62f) * j * .5f;
                    m.Panel(u, y + 1.699f, u + .684f, y + 1.93f, 2.225f, Steel, .044f);
                    m.Tube(u + .061f, u + .619f, y + 1.849f, 2.244f, .067f, Bare);
                    m.Tube(u + .22f, u + .46f, y + 1.849f, 2.259f, .088f, Shade);
                }
            }
        }

        internal sealed partial class LongCarriage
        {
            // The quadrant is bolted to the pedestal. The index is attached
            // to the elevating saddle and moves across the fixed scale.
            private static void Quadrant(Press foot, Press saddle, Press tube)
            {
                for (int deg = -12; deg <= 84; deg += 3)
                {
                    var n = Polar(deg * Mathf.Deg2Rad);
                    bool major = deg % 15 == 0;
                    foot.Bar(n * .568f, n * (major ? .689f : .619f), major ? .024f : .013f, 2.878f,
                        deg >= 72 ? 0xd76233 : Chalk);
                }
                saddle.Plate(2.926f, 0xcb552a, .05f, .014f, P(.212f, -.071f), P(.212f, .072f), P(.546f, 0));
                saddle.Disk(0, 0, .224f, 2.949f, Shade, 10, .032f, .134f);
                saddle.Disk(0, 0, .159f, 2.972f, CastBronze, 8, .019f, .051f);
                saddle.Bar(P(-.082f, 0), P(.084f, 0), .051f, 2.988f, Ink);
                foot.Pipe(2.266f, CastBronze, .032f, P(-2.575f, -.859f), P(-2.575f, -.632f),
                    P(-2.464f, -.519f), P(-1.459f, -.519f), P(-1.121f, -.21f));
                for (int j = 0; j < 2; j++)
                {
                    float x = -2.396f + j * .616f;
                    foot.Bar(P(x, -.592f), P(x, -.458f), .073f, 2.313f, Steel, .012f);
                }
                tube.Tube(4.692f, 5.127f, 0, 1.08f, .404f, 0x98432e);
                tube.Tube(5.184f, 5.303f, 0, 1.08f, .404f, Chalk);
                for (int j = 0; j < 9; j++)
                {
                    float x = 6.611f + j * .084f;
                    tube.Box(x, -.018f, x + .04f, j % 4 == 0 ? .144f : .072f, 1.414f, Bare);
                }
            }
        }
    }
}
