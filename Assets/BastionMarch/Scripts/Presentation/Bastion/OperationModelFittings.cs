using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class OperationSkin
        {
            private Transform Foundry(Press m, Press symbols, float gun, bool owner)
            {
                float centre = Mathf.Min(_width * .635f, gun + 1.37f);
                // One large diagonal load path interrupts the belts. Its
                // built-up cheeks are also the boarding and inspection hatches.
                float l = centre - 4.65f, r = centre + 4.65f;
                float high = _height - 2.147f;
                m.Plate(2.58f, Shade, .582f, .097f, P(l - 1.18f, .368f), P(l + .706f, high),
                    P(r + 1.143f, high), P(r - .42f, .368f));
                m.Plate(2.674f, _shadow, .233f, .087f, P(l - .992f, .518f), P(l + .848f, high - .128f),
                    P(r + .993f, high - .128f), P(r - .491f, .518f));
                float row = Mathf.Min(high - .741f, 4.392f);
                m.Plate(2.752f, _paint, .142f, .053f, P(l - .53f, .758f), P(l + .716f, row),
                    P(r + .184f, row), P(r - .622f, .758f));
                m.Bar(P(l + .849f, .927f), P(l + 2.005f, row - .153f), .431f, 2.785f, _stripe);
                m.Bar(P(l + 1.223f, .927f), P(l + 2.379f, row - .153f), .089f, 2.799f, _trim);
                m.Bar(P(l + .051f, .912f), P(l + 1.201f, row - .173f), .087f, 2.798f, Bare, .019f);
                for (int i = 0; i < 2; i++)
                {
                    float y = i == 0 ? .863f : row - .113f;
                    m.Studs(P(l + (i == 0 ? -.284f : .917f), y), P(r - .871f, y), 14, 2.786f, .048f);
                }
                Wear(m, l + 1.187f, r - .348f, row - .251f, 2.797f, 29);
                Wear(m, l + .3f, r - 1, 1.033f, 2.797f, 19);
                Slats(m, l + 1.013f, row + .142f, r - .242f, high - .271f, 2.792f,
                    Mathf.Max(3, Mathf.RoundToInt((high - row) * 4)));
                m.Pipe(2.88f, Bare, .065f, P(r - .627f, 1.479f), P(r - .416f, 1.736f),
                    P(r + .342f, high - .821f), P(r + .111f, high - .461f));

                const int id = 4;
                var marking = Node(_cover, "Operation hull number " + id);
                marking.localPosition = new Vector3(centre + .51f, (row + .78f) * .5f, -.313f);
                if (!owner) marking.localScale = new Vector3(-1, 1, 1);
                Stencil(symbols, "04", 0, 0, 3.931f, 2.203f, _trim);
                for (int i = 0; i < 3; i++)
                    symbols.Bar(P(2.398f + .29f * i, -.988f), P(2.609f + .29f * i, -.458f),
                        .143f, 2.536f, i == 1 ? _trim : _stripe);

                // Two counter-rotating intake fans under bars. Their axes
                // are independent of module positions in the opaque view.
                float vent = Mathf.Max(7.14f, _width * .238f);
                m.Panel(vent - 2.768f, .877f, vent + 2.763f, 3.677f, 2.581f, _shadow, .29f);
                m.Panel(vent - 2.495f, 1.13f, vent + 2.507f, 3.469f, 2.643f, Coal, .187f);
                for (int i = 0; i < 2; i++)
                {
                    var rotor = new Press();
                    Fan(rotor, 0, 0, i == 0 ? 1 : -1);
                    rotor.Mount(_cover, "Operation ventilator " + i, _metal);
                    _fans[i] = _cover.GetChild(_cover.childCount - 1);
                    _fans[i].localPosition = new Vector3(vent + (i == 0 ? -1.176f : 1.176f), 2.301f, -.393f);
                }
                for (int j = 0; j < 5; j++)
                {
                    float x = vent - 2.251f + j * 1.122f;
                    m.Bar(P(x, 1.124f), P(x + .41f, 3.436f), .083f, 3.067f, Steel, .021f);
                }
                m.Studs(P(vent - 2.534f, 3.518f), P(vent + 2.516f, 3.518f), 11, 2.692f);
                m.Pipe(2.753f, 0xa57955, .096f, P(vent - 3.226f, 3.443f), P(vent - 3.226f, .937f),
                    P(vent - 2.829f, .546f), P(vent + 3.267f, .546f), P(vent + 3.897f, 1.119f));
                // Separated nose and stern lights, set into sacrificial ribs.
                for (int i = 0; i < 2; i++)
                {
                    float x = i == 0 ? .184f : _width - 1.862f;
                    m.Panel(x, .283f, x + 1.669f, 1.766f, 2.536f, _shadow, .176f);
                    m.Panel(x + .119f, .611f, x + 1.534f, 1.449f, 2.637f, Ink, .111f);
                    for (int j = 0; j < 4; j++)
                    {
                        float u = x + .219f + j * .316f;
                        m.Lamp(u, .743f, u + .215f, 1.327f, 2.686f, i == 0 ? 0xb84024 : Amber);
                        m.Lamp(u, 1.114f, u + .215f, 1.297f, 2.701f, i == 0 ? 0xe66342 : Glow);
                    }
                }
                for (int i = 0; i < 5; i++)
                {
                    float x = 14.51f + i * 9.81f;
                    if (x + 1.5f > l && x < r) continue;
                    float top = i is 1 or 2 or 3 ? 8.19f : 5.84f;
                    m.Plate(2.589f, 0x918b77, .716f, .092f, P(x, .176f), P(x + .42f, top),
                        P(x + 1.239f, top), P(x + 1.668f, .176f));
                    m.Bar(P(x + .803f, .633f), P(x + .803f, top - .381f), .29f, 2.621f, _stripe);
                    m.Panel(x + .067f, 2.1f, x + 1.591f, 2.63f, 2.733f, Steel, .076f);
                    m.Studs(P(x + .212f, 2.39f), P(x + 1.436f, 2.39f), 4, 2.778f);
                }
                Outfitting(m);
                return marking;
            }

            private Vector2 Topside(Press m, float gun)
            {
                float y = _height;
                float x = _crown + 3.354f;
                const float h = 2.522f;
                m.Panel(_crown + .269f, y, gun - 1.697f, y + .217f, .551f, Shade, .09f);
                m.Panel(x - .58f, y + .132f, x + .547f, y + h, .778f, Steel, .172f);
                for (int i = 0; i < 3; i++)
                    m.Bar(P(x - .501f, y + h - .266f - .142f * i), P(x + .47f, y + h - .266f - .142f * i),
                        .067f, .811f, Ink);
                m.Panel(x - .61f, y + h - .158f, x + .591f, y + h + .04f, .986f, Shade, .064f);
                m.Pipe(.893f, Bare, .072f, P(x + .279f, y + .357f), P(x + .723f, y + .357f),
                    P(x + .896f, y + .149f), P(x + 1.256f, y + .151f));
                Railings(m, _crown + .108f, gun - 2.08f, y);
                if (_end - gun > 5)
                {
                    Railings(m, gun + 2.173f, _end - .179f, y);
                    m.Panel(_end - 3.11f, y, _end - .279f, y + .429f, .918f, Steel, .119f);
                    m.Lamp(_end - 1.587f, y + .16f, _end - .569f, y + .279f, .977f, Amber);
                }
                return P(x, y + h);
            }

            private static void Railings(Press m, float a, float b, float y)
            {
                int n = Mathf.CeilToInt((b - a) / .931f);
                for (int i = 0; i <= n; i++)
                {
                    float x = Mathf.Lerp(a, b, (float)i / n);
                    m.Bar(P(x, y), P(x, y + .711f), .061f, 1.039f, Steel);
                }
                m.Bar(P(a, y + .322f), P(b, y + .322f), .062f, 1.041f, Steel);
                m.Bar(P(a, y + .703f), P(b, y + .703f), .072f, 1.043f, Bare, .012f);
            }

            private Transform Aerial(Transform root, Material metal, Material flat, bool radar, int room)
            {
                var m = new Press();
                if (room >= 0)
                    m.Casting(OperationBallistics.MastProfile(_hull, room), false, 1.25f, Shade);
                else for (int side = -1; side <= 1; side += 2)
                    m.Bar(P(side * .31f, .323f), P(0, 1.767f), .063f, 1.349f, Steel, .017f);
                m.Panel(-.407f, room >= 0 ? 0 : -.053f, .407f, .421f, 1.291f, Shade, .084f);
                m.Bar(P(0, .13f), P(0, 2.43f), .086f, 1.419f, Bare, .019f);
                if (radar)
                {
                    // The reflector is mounted in its own trunnion, on the same
                    // mast frame used for ballistic contact and clipped prints.
                    m.Panel(-.68f, 1.91f, .68f, 2.444f, 1.466f, Steel, .09f, .038f);
                    m.Panel(-.657f, 1.922f, .657f, 2.386f, 1.49f, Ink, .046f, .017f);
                    for (int i = -4; i <= 4; i++)
                    {
                        float x = i * .137f;
                        m.Bar(P(x - .04f, 1.924f), P(x + .04f, 2.38f), .04f, 1.512f, Bare, .008f);
                    }
                    m.Bar(P(-.645f, 2.15f), P(.645f, 2.15f), .061f, 1.534f, Steel, .016f);
                    m.Disk(0, 2.15f, .112f, 1.547f, Ochre, 10, .016f, .043f);
                    m.Stud(0, 2.15f, 1.552f, .056f);
                    m.Panel(-.089f, 1.71f, .089f, 1.88f, 1.474f, Bare, .031f);
                }
                else if (room >= 0)
                    for (int i = 0; i < 6; i++)
                        m.Box(-.068f, .612f + .274f * i, .068f, .714f + .274f * i, 1.471f,
                            i % 2 == 0 ? Rust : Rim);
                else for (int i = 0; i < 4; i++)
                    m.Bar(P(-.342f, 1.329f + .267f * i), P(.342f, 1.329f + .267f * i),
                        .068f, 1.471f, Steel);
                m.Stud(0, .244f, 1.479f, .12f);
                m.Mount(root, "Operation receiver", metal);
                var light = new Press();
                light.Disk(0, 2.382f, room >= 0 ? .067f : .103f, 1.569f, 0xf4723f, 9);
                light.Disk(0, 2.397f, .051f, 1.592f, Glow, 8);
                light.Mount(root, "Operation marker light", flat);
                return root.GetChild(root.childCount - 1);
            }
        }
    }
}
