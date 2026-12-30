using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal static void BridgeSeat(Transform parent, Material steel, bool east)
        {
            var pier = LongGunEffects.Node(parent, east ? "East landing shoe" : "West landing shoe");
            // The truss tips out from behind the near cheek of the recess.
            pier.localPosition = new Vector3(east ? QuarryCrossing.Span : 0, 0, -2.72f);
            pier.localScale = new Vector3(east ? -1 : 1, 1, 1);
            var m = new Press();
            // The roadside warning mast is on the far shoulder.
            m.Panel(-.729f, -.097f, -.045f, .437f, -2.72f, Steel, .062f);
            m.Box(-.883f, -.033f, .043f, .077f, -2.69f, Bare);
            m.Panel(-.789f, .334f, .015f, .892f, -2.63f, Shade, .076f);
            m.Panel(-.497f, .579f, -.26f, 2.67f, -2.55f, Steel, .044f, .023f);
            m.Box(-.414f, .595f, -.364f, 2.543f, -2.54f, Rim);
            m.Panel(-.813f, 1.073f, .048f, 2.24f, -2.47f, Coal, .083f);
            for (int i = 0; i < 3; i++)
            {
                float y = 1.171f + i * .309f;
                m.Bar(P(-.683f, y), P(-.081f, y + .235f), .142f, -2.43f, Ochre);
            }
            m.Panel(-.721f, 2.467f, -.041f, 3.199f, -2.46f, Shade, .137f);
            m.Disk(-.38f, 2.814f, .251f, -2.38f, Ink, 16, .044f, .117f);
            m.Disk(-.38f, 2.814f, .154f, -2.34f, Bare, 14);
            m.Box(-.733f, 3.087f, -.018f, 3.174f, -2.292f, Rim);

            // Piles stop the rock face from crumbling into the receiver.
            m.Panel(-2.362f, -6.144f, .013f, -.428f, 6.647f, Coal, .087f);
            for (int j = 0; j < 11; j++)
            {
                float y = -1.588f - j * .419f;
                m.Box(-2.251f, y - .169f, -.098f, y + .064f, 6.681f, Shade);
                m.Box(-2.251f, y + .061f, -.098f, y + .113f, 6.699f, Steel);
            }
            for (int i = 0; i < 2; i++)
            {
                float x = -2.773f + i * 2.333f;
                float y = i == 0 ? -7.61f : -13.27f;
                m.Panel(x - .29f, y, x + .284f, -.293f, 6.72f, Shade, .12f);
                m.Box(x - .078f, y + .166f, x + .099f, -.4f, 6.745f, Ink);
                m.Box(x - .234f, y + .162f, x - .178f, -.39f, 6.757f, Bare);
                for (int k = 0; k < (i == 0 ? 3 : 5); k++)
                {
                    float v = -1.746f - k * 2.48f;
                    m.Panel(x - .417f, v - .173f, x + .418f, v + .184f, 6.804f, Steel, .054f);
                    m.Stud(x - .228f, v, 6.832f, .062f);
                    m.Stud(x + .222f, v, 6.832f, .062f);
                }
            }
            m.Bar(P(-2.741f, -1.438f), P(-.479f, -4.13f), .308f, 6.786f, Steel, .052f);
            m.Bar(P(-2.713f, -4.227f), P(-.48f, -6.68f), .211f, 6.783f, Steel, .041f);
            m.Bar(P(-2.769f, -6.72f), P(-.488f, -4.239f), .203f, 6.724f, Shade, .037f);
            m.Pipe(6.867f, Rust, .087f, P(-5.1f, -4.647f), P(-2.41f, -4.647f),
                P(-1.912f, -4.209f), P(-1.912f, -1.28f));
            m.Panel(-3.773f, -1.274f, .076f, -.071f, 6.91f, Shade, .149f);
            m.Panel(-3.621f, -1.144f, -.104f, -.223f, 6.961f, 0x756650, .093f);
            m.Panel(-3.47f, -.943f, -1.111f, -.439f, 7.008f, Coal, .048f);
            for (int j = 0; j < 5; j++)
            {
                float x = -3.318f + j * .409f;
                m.Bar(P(x, -.868f), P(x + .244f, -.498f), .157f, 7.039f, Ochre);
            }
            m.Disk(-.541f, -.705f, .318f, 7.031f, Steel, 16, .06f, .179f);
            m.Stud(-.541f, -.705f, 7.073f, .163f);
            m.Box(-3.884f, -.187f, .192f, 0, 7.104f, Bare);
            m.Box(-3.877f, -.132f, .162f, -.086f, 7.113f, Coal);
            m.Mount(pier, "Quarry abutment", steel);
        }

        internal sealed partial class BridgeRig
        {
            private const int Bays = 5;
            private const float Length = 5.84f;
            private const float PitchX = (QuarryCrossing.Span - Length) / (Bays - 1);

            // Five rigid sliding drawers. Heights and web depths decrease
            // towards the nose. The driving surfaces share the same datum.
            private static Press Truss(int index)
            {
                var m = new Press();
                float d = 8.724f - .345f * index;
                float low = -1.927f + index * .152f;
                int paint = index % 2 == 0 ? 0x986237 : 0x885735;
                m.Panel(0, low - .08f, Length, low + .184f, d, Steel, .065f, .038f);
                m.Box(.128f, low + .079f, Length - .096f, low + .122f, d + .013f, Rim);
                m.Panel(0, -.312f, Length, -.031f, d, Bare, .059f);
                m.Box(.021f, -.213f, Length - .044f, -.14f, d + .021f, Shade);
                for (int k = 0; k < 15; k++)
                {
                    float x = k * (Length / 15);
                    m.Box(x, -.087f, x + .372f, 0, d + .035f, k % 5 == 3 ? Chalk : Rim);
                }

                const float step = (Length - .48f) / 4;
                for (int j = 0; j <= 4; j++)
                {
                    float x = .24f + step * j;
                    if (j < 4)
                    {
                        bool up = j % 2 == 0;
                        Vector2 a = P(x, up ? low + .089f : -.25f);
                        Vector2 b = P(x + step, up ? -.25f : low + .089f);
                        m.Bar(a, b, .214f, d + .058f, paint, .034f);
                        m.Bar(a, b, .052f, d + .063f, Shade);
                        m.Bar(P(a.x, b.y), P(b.x, a.y), .097f, d - .038f, Steel, .018f);
                    }
                    m.Bar(P(x, low + .097f), P(x, -.227f), j % 4 == 0 ? .297f : .111f,
                        d + .073f, j % 4 == 0 ? Ochre : Steel, .025f);
                    for (int k = 0; k < 2; k++)
                    {
                        float y = k == 0 ? low + .149f : -.304f;
                        m.Panel(x - .177f, y - .154f, x + .179f, y + .149f, d + .108f, Bare, .056f);
                        m.Stud(x, y, d + .138f, .083f);
                    }
                }
                m.Box(.103f, low + .403f, .387f, -.578f, d + .147f, Coal);
                m.Box(.172f, low + .491f, .297f, -.673f, d + .152f, Amber);
                m.Disk(Length - .264f, low + .131f, .174f, d + .172f, Shade, 12, .028f, .094f);
                m.Stud(Length - .264f, low + .131f, d + .196f, .089f);
                return m;
            }
        }
    }
}
