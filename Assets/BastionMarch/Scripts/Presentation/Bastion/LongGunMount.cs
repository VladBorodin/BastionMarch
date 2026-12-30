using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class LongCarriage
        {
            // Fixed foot spans grid X 9.5..11.5. The open central well lets
            // the breech descend between the cheeks on a steep shot.
            private static Press Pedestal()
            {
                var m = new Press();
                m.Panel(-2.992f, -2.57f, 2.992f, -2.318f, 1.79f, Coal, .071f, .036f, 1.2f);
                m.Panel(-2.788f, -2.424f, 2.788f, -2.207f, 2.13f, Bare, .068f);
                m.Panel(-2.671f, -2.313f, 2.671f, -2.048f, 2.28f, MarchPine, .071f);
                m.Box(-2.492f, -2.235f, 2.492f, -2.162f, 2.31f, Shade);
                m.Studs(P(-2.46f, -2.19f), P(2.46f, -2.19f), 18, 2.334f, .055f);
                m.Plate(1.11f, Shade, 1.29f, .067f, P(-2.574f, -2.104f), P(-1.667f, -.281f),
                    P(-.46f, .387f), P(.571f, .307f), P(1.819f, -2.093f));

                // Rear gun-layer's shelter, glazed slit, handrail and signal box.
                m.Plate(1.882f, Olive, .76f, .08f, P(-2.727f, -2.11f), P(-2.843f, -.64f),
                    P(-2.513f, -.071f), P(-1.607f, -.071f), P(-1.213f, -.479f), P(-1.497f, -2.11f));
                m.Panel(-2.581f, -.236f, -1.353f, -.019f, 2.02f, Steel, .053f);
                m.Panel(-2.633f, -.721f, -1.594f, -.313f, 2.07f, Coal, .083f);
                for (int j = 0; j < 3; j++)
                {
                    float x = -2.563f + j * .311f;
                    m.Box(x, -.631f, x + .246f, -.379f, 2.084f, Ink);
                    m.Box(x, -.481f, x + .246f, -.425f, 2.095f, 0x9e7851);
                }
                m.Panel(-2.683f, -1.997f, -1.651f, -.827f, 2.035f, Moss, .119f);
                Slats(m, -2.57f, -1.866f, -1.774f, -1.334f, 2.135f, 4);
                m.Panel(-2.527f, -1.234f, -1.857f, -.939f, 2.16f, Ink, .041f);
                m.Pipe(2.24f, Bare, .049f, P(-2.763f, -1.86f), P(-2.958f, -1.729f),
                    P(-2.958f, -.726f), P(-2.741f, -.64f));
                m.Studs(P(-2.553f, -1.955f), P(-1.838f, -1.955f), 3, 2.157f);

                // Trunnion pedestal and the cast forward leg of the triangle.
                m.Plate(2.473f, MarchPine, .359f, .061f,
                    P(-2.078f, -2.117f), P(-.859f, .268f), P(-.411f, .475f), P(.538f, -.19f),
                    P(.527f, -.641f), P(-1.056f, -2.117f));
                m.Bar(P(-1.618f, -1.917f), P(-.618f, -.483f), .281f, 2.533f, Shade, .046f);
                m.Bar(P(-1.54f, -1.878f), P(-.659f, -.578f), .072f, 2.557f, Bare);
                m.Plate(2.541f, Steel, .34f, .069f, P(-.267f, -.556f), P(0, .224f),
                    P(.707f, .139f), P(2.352f, -2.114f), P(1.473f, -2.114f));
                m.Bar(P(.553f, -.541f), P(1.761f, -1.903f), .277f, 2.597f, Ink, .057f);
                m.Bar(P(.633f, -.553f), P(1.835f, -1.939f), .061f, 2.629f, Rim);
                m.Pipe(2.653f, Rust, .041f, P(.289f, -.439f), P(.512f, -.82f),
                    P(1.464f, -1.861f), P(1.821f, -1.865f));

                m.Disk(0, 0, .819f, 2.694f, Steel, 36, .074f, .64f);
                m.Disk(0, 0, .695f, 2.716f, 0x746e54, 32, .045f, .105f);
                m.Disk(0, 0, .547f, 2.757f, Ink, 32);
                m.Disk(0, 0, .464f, 2.781f, Bare, 24, .056f, .21f);
                m.Disk(0, 0, .378f, 2.799f, Coal, 20);
                m.Disk(0, 0, .263f, 2.816f, 0x996342, 10, .05f, .159f);
                m.Stud(0, 0, 2.864f, .137f);
                for (int i = 0; i < 14; i++)
                {
                    var r = Polar(i * Mathf.PI / 7) * .608f;
                    m.Stud(r.x, r.y, 2.758f, .052f);
                }

                m.Disk(JackFoot.x, JackFoot.y, .287f, 2.544f, Bare, 18, .046f, .27f);
                m.Disk(JackFoot.x, JackFoot.y, .211f, 2.588f, Shade, 16);
                m.Stud(JackFoot.x, JackFoot.y, 2.607f, .116f);
                return m;
            }

            private static Press Signal(bool ready)
            {
                var m = new Press();
                if (ready)
                {
                    m.Box(-2.449f, -1.174f, -2.251f, -1.019f, 2.183f, 0xe6b853);
                    m.Box(-2.141f, -1.174f, -1.938f, -1.019f, 2.183f, Glow);
                }
                else m.Box(-2.444f, -1.155f, -1.938f, -1.046f, 2.183f, 0xe84523);
                return m;
            }

            private static Press Ram()
            {
                var m = new Press();
                m.Tube(0, 2.376f, 0, 1.974f, .208f, 0x86552f);
                m.Tube(.163f, .358f, 0, 1.974f, .244f, Steel);
                m.Tube(2.101f, 2.334f, 0, 1.974f, .247f, Bare);
                m.Tube(2.165f, 2.273f, 0, 1.974f, .258f, Shade);
                m.Box(.485f, -.089f, 1.928f, .038f, 2.188f, Rust);
                m.Box(.562f, .027f, 1.876f, .074f, 2.2f, 0xd19255);
                return m;
            }

            private static Press Rod()
            {
                var m = new Press();
                m.Tube(0, 2.39f, 0, 1.924f, .127f, Bare);
                m.Box(.193f, -.016f, 2.31f, .027f, 2.058f, Chalk);
                return m;
            }

            private static Press Pinion()
            {
                var m = new Press();
                m.Disk(0, 0, .274f, 2.286f, CastBronze, 22, .029f, .183f);
                for (int i = 0; i < 10; i++)
                {
                    var n = Polar(i * Mathf.PI / 5);
                    m.Bar(n * .229f, n * .335f, .09f, 2.296f, CastBronze, .013f);
                }
                m.Disk(0, 0, .189f, 2.307f, Shade, 14);
                m.Stud(0, 0, 2.318f, .092f);
                m.Bar(P(.123f, 0), P(.236f, 0), .044f, 2.332f, Rim);
                return m;
            }

            private const int CastBronze = 0x9e7148;
        }
    }
}
