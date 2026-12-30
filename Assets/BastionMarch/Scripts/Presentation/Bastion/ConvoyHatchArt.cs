using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        // Press uses the same metal, bevels and scene-owned mesh lifetime as
        // the adjacent running gear. Depth increases towards the viewer.
        internal sealed class HatchCastings
        {
            private readonly Transform _root;
            private readonly Material _steel, _flat;
            private const int Brass = 0xe7a342, Grip = 0x855536, Chrome = 0xc2bfa5;

            internal HatchCastings(Transform root, Material steel, Material flat, Lights lamps)
            {
                _root = root;
                _steel = steel;
                _flat = flat;

                var bed = new Press();
                bed.Panel(-1.413f, -.226f, 1.413f, .159f, 2.74f, Shade, .078f, .03f, 1.41f);
                bed.Panel(-1.27f, -.193f, 1.27f, .069f, 2.76f, Ink, .041f);
                bed.Box(-.64f, -.059f, .64f, -.032f, 2.77f, Steel);
                bed.Panel(-.976f, -.225f, .976f, -.101f, 1.741f, Steel, .031f);
                // Channels and two opposed shutter pockets below the armour.
                var signs = new Press();
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    float x = 1.023f * sign;
                    bed.Panel(x - .341f, -.301f, x + .341f, .136f, 2.96f, Moss, .086f, .039f, .32f);
                    bed.Panel(x - .293f, -.238f, x + .293f, .069f, 2.98f, Coal, .046f);
                    bed.Box(x - .241f, -.172f, x + .241f, -.027f, 3, Ink);
                    for (int i = 0; i < 4; i++)
                    {
                        float u = x - .181f + i * .12f;
                        signs.Plate(3.018f, Brass, 0, 0, P(u - .033f, -.163f), P(u + .032f, -.163f),
                            P(u + .084f, -.035f), P(u + .018f, -.035f));
                    }
                    bed.Studs(P(x - .24f, .025f), P(x + .24f, .025f), 3, 3.02f, .025f);
                    float pin = .785f * sign;
                    bed.Disk(pin, -.212f, .085f, 3.041f, Bare, 10, .016f, .08f);
                    bed.Disk(pin, -.212f, .061f, 3.049f, Ink, 12);
                    signs.Lamp(pin - .036f, -.239f, pin + .036f, -.185f, 3.061f, Amber);
                }
                // The sign remains readable on the cutaway without hiding
                // the car sill at y = .17 or the emblem on the outer cover.
                bed.Panel(-.752f, -.027f, .752f, .149f, 2.984f, Steel, .032f);
                bed.Box(-.32f, -.007f, .32f, .126f, 3.006f, Ink);
                bed.Studs(P(-.609f, .06f), P(.609f, .06f), 2, 3.03f, .039f);
                for (int i = -1; i <= 1; i++)
                {
                    float x = i * .163f;
                    signs.Bar(P(x - .061f, .089f), P(x, .033f), .031f, 3.02f, Chalk);
                    signs.Bar(P(x, .033f), P(x + .061f, .089f), .031f, 3.021f, Chalk);
                }
                bed.Mount(root, "Hatch coaming", steel);
                signs.Mount(root, "Hatch caution", flat, lamps);
            }

            private Transform Part(string name, Press casting, bool unlit = false)
            {
                casting.Mount(_root, name, unlit ? _flat : _steel);
                return _root.GetChild(_root.childCount - 1);
            }

            internal GameObject ClearSignal()
            {
                var m = new Press();
                for (int i = -1; i <= 1; i += 2)
                {
                    float x = .785f * i;
                    m.Box(x - .037f, -.24f, x + .037f, -.184f, 3.072f, 0x87f6cc);
                    m.Box(x - .037f, -.206f, x + .037f, -.191f, 3.076f, 0xd4ffda);
                }
                return Part("Hatch clearance", m, true).gameObject;
            }

            internal Transform Shutter(int sign)
            {
                var m = new Press();
                float x = .342f * sign;
                m.Panel(x - .339f, -.231f, x + .339f, -.008f, 2.841f, 0x735846, .036f, .02f, .34f);
                m.Box(x - .251f, -.165f, x + .251f, -.069f, 2.863f, Shade);
                for (int i = 0; i < 4; i++)
                {
                    float u = x - .196f + .129f * i;
                    m.Box(u - .027f, -.149f, u + .027f, -.082f, 2.877f, Bare);
                }
                m.Box(x - .287f, -.201f, x + .287f, -.18f, 2.858f, Brass);
                m.Panel(sign * .061f - .031f, -.214f, sign * .061f + .031f, -.012f,
                    2.88f, Steel, .013f);
                return Part("Hatch shutter", m);
            }

            internal Transform Link(int index)
            {
                var m = new Press();
                bool near = (index & 1) != 0;
                float z = (near ? 1.898f : 1.73f) + .002f * index;
                m.Panel(-.779f, -.044f, .779f, .044f, z, near ? 0x897357 : Steel, .024f, .012f, .092f);
                m.Box(-.731f, -.018f, .731f, .016f, z + .009f, near ? Grip : Shade);
                m.Box(-.673f, .021f, .673f, .031f, z + .014f, near ? Chrome : Bare);
                for (int j = -1; j <= 1; j++)
                {
                    float x = .775f * j;
                    if (near && j == 0) m.Disk(x, 0, .094f, z + .021f, Coal);
                    m.Disk(x, 0, .071f, z + .035f, near ? Steel : Shade, 10, .016f, .126f);
                    m.Stud(x, 0, z + .047f, .036f);
                }
                return Part("Hatch scissor " + index, m);
            }

            internal Transform Landing()
            {
                var m = new Press();
                m.Panel(-.985f, -.213f, .985f, 0, 2.621f, Steel, .042f, .019f, .77f);
                m.Box(-.929f, -.135f, .927f, -.047f, 2.639f, Ink);
                m.Box(-.936f, -.023f, .942f, 0, 2.651f, Chrome);
                m.Box(-.721f, -.199f, .712f, -.173f, 2.656f, Coal);
                for (int i = 0; i < 9; i++)
                {
                    float x = -.685f + .157f * i;
                    m.Plate(2.664f, i == 4 ? Chalk : Brass, 0, 0,
                        P(x, -.125f), P(x + .078f, -.125f), P(x + .112f, -.055f), P(x + .034f, -.055f));
                }
                m.Disk(-.816f, -.092f, .089f, 2.67f, Bare, 12, .016f, .115f);
                m.Disk(-.816f, -.092f, .064f, 2.69f, Coal);
                m.Stud(-.816f, -.092f, 2.7f, .049f);
                m.Disk(.868f, -.092f, .112f, 2.669f, Coal, 16, .02f, .082f);
                return Part("Hatch landing", m);
            }

            internal Transform Hoist()
            {
                var m = new Press();
                for (int i = -1; i <= 1; i += 2)
                {
                    float x = .088f * i;
                    m.Box(x - .019f, 0, x + .019f, 1, 2.671f, Ink);
                    m.Box(x - .012f, 0, x + .011f, 1, 2.677f, Bare);
                    m.Box(x - .009f, 0, x, 1, 2.685f, Chrome);
                }
                return Part("Hatch hoist", m);
            }

            internal Transform Pulley()
            {
                var m = new Press();
                m.Disk(0, 0, .088f, 2.702f, Ochre, 16, .013f, .037f);
                m.Disk(0, 0, .056f, 2.722f, Shade, 10);
                m.Box(-.019f, .033f, .019f, .083f, 2.733f, Chalk);
                m.Stud(0, 0, 2.74f, .031f);
                return Part("Hatch sheave", m);
            }

            internal Transform Screw()
            {
                var m = new Press();
                m.Box(-.057f, 0, .057f, 1, 2.071f, Shade);
                m.Box(-.043f, 0, .033f, 1, 2.085f, Bare);
                m.Box(-.023f, 0, .006f, 1, 2.093f, Chrome);
                m.Box(-.084f, .54f, .084f, .94f, 2.104f, Grip);
                m.Box(-.087f, .46f, .087f, .58f, 2.112f, Steel);
                return Part("Hatch levelling jack", m);
            }

            internal Transform Pad(string name)
            {
                var m = new Press();
                m.Panel(-.172f, .007f, .172f, .114f, 2.313f, Steel, .037f, .014f, .28f);
                m.Box(-.143f, 0, .143f, .034f, 2.322f, Ink);
                m.Box(-.133f, .092f, .133f, .114f, 2.331f, Brass);
                m.Disk(0, .092f, .061f, 2.456f, Shade, 10, .012f, .194f);
                m.Stud(0, .092f, 2.47f, .037f);
                return Part(name, m);
            }

            internal Transform Step(string name)
            {
                var m = new Press();
                m.Panel(-.189f, .012f, .19f, .086f, 2.295f, Bare, .015f, .009f, .45f);
                m.Box(-.182f, .064f, .182f, .085f, 2.313f, Chrome);
                m.Box(-.186f, .034f, -.098f, .083f, 2.317f, Brass);
                m.Disk(0, 0, .042f, 2.385f, Steel, 10);
                m.Stud(0, 0, 2.397f, .027f);
                return Part(name, m);
            }

            internal Transform Bridge()
            {
                var m = new Press();
                m.Panel(-1.114f, -.047f, 0, .029f, 2.335f, Shade, .036f, .012f);
                m.Box(-1.079f, -.017f, -.019f, .002f, 2.359f, Grip);
                m.Box(-1.06f, -.043f, -.033f, -.03f, 2.355f, Bare);
                return Part("Hatch bridge", m);
            }

            internal Transform Post()
            {
                var m = new Press();
                m.Bar(P(0, 0), P(.508f, 0), .052f, 2.409f, Ochre, .011f);
                m.Box(.121f, -.021f, .284f, .021f, 2.416f, Grip);
                m.Box(.125f, .006f, .28f, .016f, 2.42f, Brass);
                m.Disk(.508f, 0, .048f, 2.427f, Steel, 12, .009f, .072f);
                m.Stud(.508f, 0, 2.443f, .027f);
                return Part("Hatch rail post", m);
            }

            internal Transform Handrail()
            {
                var m = new Press();
                m.Tube(-1.114f, 0, 0, 2.392f, .034f, Brass);
                m.Tube(-.93f, -.181f, 0, 2.393f, .039f, 0x704734);
                m.Box(-.898f, .013f, -.208f, .021f, 2.437f, 0xc78b54);
                for (int k = 0; k < 2; k++)
                {
                    float x = k == 0 ? -.926f : -.217f;
                    m.Tube(x, x + .037f, 0, 2.403f, .044f, Bare);
                }
                return Part("Hatch rail", m);
            }
        }
    }
}
