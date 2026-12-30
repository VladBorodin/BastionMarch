using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal const float MarchChimneyX = 13.47f;
        internal const float MarchChimneyY = 9.765f;

        private static void MarchRoof(Press m, FirstMarchBattery battery, bool artillery = false)
        {
            m.Panel(12.08f, 7.964f, 35.92f, 8.127f, 1.49f, Steel, .044f, .022f, .91f);
            m.Panel(12.37f, 8.09f, 16.23f, 8.41f, 1.58f, Shade, .124f, .041f, .81f);
            if (battery.Generator != null)
            {
                MarchStack(m, MarchChimneyX, MarchChimneyY);
                MarchStack(m, MarchChimneyX + 1.04f, MarchChimneyY - .23f);
            }
            for (int i = 0; i < 4; i++)
            {
                float x = 15.18f + i * .203f;
                m.Panel(x, 8.22f, x + .113f, 8.514f, 1.61f, Bare, .05f, .023f);
            }
            m.Panel(16.48f, 8.04f, 19.61f, 8.39f, 1.35f, Olive, .135f);
            Slats(m, 16.69f, 8.152f, 19.45f, 8.383f, 1.43f, 1);
            MarchRail(m, 16.26f, 20.25f, 6);
            m.Panel(20.92f, 8.01f, 24.03f, 8.416f, 1.53f, Steel, .122f);
            m.Panel(21.33f, 8.33f, 23.61f, 8.53f, 1.65f, Moss, .081f);

            if (battery.Radio != null)
            {
                const float mast = 25.31f;
                m.Panel(24.47f, 8.07f, 26.48f, 8.41f, 1.59f, Moss, .08f);
                for (int side = -1; side <= 1; side += 2)
                {
                    m.Bar(P(mast + .68f * side, 8.31f), P(mast, 9.35f), .086f, 1.13f, Steel, .021f);
                    m.Bar(P(mast + 1.38f * side, 8.14f), P(mast, 9.69f), .022f, 1.04f, Coal);
                }
                m.Box(mast - .082f, 8.21f, mast + .082f, 9.54f, 1.21f, Coal);
                m.Box(mast - .032f, 9.45f, mast + .032f, 10.316f, 1.23f, Steel);
                m.Bar(P(mast - .91f, 9.59f), P(mast + .88f, 9.59f), .083f, 1.26f, Shade, .018f);
                m.Bar(P(mast - .68f, 9.89f), P(mast + .51f, 9.89f), .055f, 1.26f, Steel, .014f);
                for (int i = 0; i < 4; i++)
                    m.Box(mast - .138f, 8.59f + i * .121f, mast + .138f, 8.647f + i * .121f, 1.29f, Bare);
                m.Panel(mast - .078f, 10.19f, mast + .078f, 10.35f, 1.36f, Rust, .03f);
                m.Lamp(mast - .051f, 10.25f, mast + .051f, 10.334f, 1.38f, 0xff9a5c);
                if (!battery.Convoy)
                {
                    m.Bar(P(18.47f, 8.11f), P(18.47f, 9.14f), .049f, .93f, Steel);
                    Cable(m, P(18.47f, 9.13f), P(mast - .90f, 9.59f), .51f);
                    Cable(m, P(mast + .84f, 9.59f), P(29.97f, 9.11f), .328f);
                }
            }

            if (battery.Convoy)
            {
                ConvoyRoof(m, battery, artillery);
                return;
            }
            // Raised observation trunk and alternating protected periscopes.
            m.Plate(1.37f, Shade, .97f, .072f, P(27.27f, 8.07f), P(27.83f, 8.79f),
                P(32.68f, 8.79f), P(33.42f, 8.41f), P(33.42f, 8.07f));
            m.Panel(28.047f, 8.21f, 32.39f, 9.033f, 1.52f, MarchPine, .122f, .044f, .43f);
            m.Panel(27.838f, 8.98f, 32.609f, 9.14f, 1.72f, Steel, .069f, .03f, .75f);
            m.Panel(28.24f, 8.44f, 32.17f, 8.91f, 1.58f, Ink, .114f);
            for (int i = 0; i < 6; i++)
            {
                float x = 28.45f + i * .60f;
                m.Lamp(x, 8.55f, x + .388f, 8.765f, 1.65f, i == 3 ? Ochre : 0x805831);
                m.Lamp(x, 8.55f, x + .388f, 8.605f, 1.66f, Glow);
            }
            m.Studs(P(28.42f, 8.326f), P(31.99f, 8.326f), 8, 1.62f);
            MarchRail(m, 32.81f, 35.51f, 4);
            m.Bar(P(35.19f, 8.07f), P(35.19f, 8.82f), .092f, 1.44f, Shade, .019f);
            m.Disk(35.19f, 8.71f, .153f, 1.52f, Bare, 14, .037f, .19f);
            m.Lamp(35.16f, 8.635f, 35.27f, 8.78f, 1.55f, Amber);
        }

        private static void MarchStack(Press m, float x, float y)
        {
            m.Panel(x - .297f, 8.276f, x + .297f, y - .186f, 1.19f, Shade, .072f, .048f, .55f);
            m.Box(x - .145f, 8.461f, x - .06f, y - .21f, 1.24f, Bare);
            m.Panel(x - .352f, 8.244f, x + .351f, 8.66f, 1.672f, Steel, .075f);
            m.Panel(x - .344f, y - .371f, x + .344f, y - .246f, 1.294f, 0x735342, .042f);
            m.Plate(1.36f, Coal, .476f, .045f, P(x - .468f, y), P(x + .273f, y),
                P(x + .319f, y - .232f), P(x - .32f, y - .232f));
            m.Box(x - .434f, y - .089f, x + .232f, y - .043f, 1.38f, Bare);
            m.Studs(P(x - .212f, 8.519f), P(x + .212f, 8.519f), 3, 1.696f, .037f);
        }

        private static void MarchRail(Press m, float left, float right, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float x = Mathf.Lerp(left, right, i / (count - 1f));
                m.Bar(P(x, 8.06f), P(x, 8.673f), .053f, 1.78f, Steel, .012f);
                m.Box(x - .073f, 8.07f, x + .073f, 8.174f, 1.84f, Bare);
            }
            m.Bar(P(left, 8.63f), P(right, 8.63f), .066f, 1.81f, Bare, .017f);
            m.Bar(P(left, 8.39f), P(right, 8.39f), .032f, 1.81f, Shade);
        }
    }
}
