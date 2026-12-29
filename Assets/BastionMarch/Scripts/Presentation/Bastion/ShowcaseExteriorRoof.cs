using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        private static void Roof(Press m)
        {
            // Fixed utility strip on the flat third deck. Both ends are kept inside the terrace,
            // independent of the selected stern and foredeck slope.
            m.Panel(9.14f, 5.985f, 26.81f, 6.126f, 1.42f, Steel, .048f, .026f, .94f);
            m.Panel(9.47f, 6.08f, 12.02f, 6.35f, 1.50f, Shade, .104f, .036f, .78f);
            Exhaust(m, 10.02f, 7.07f);
            Exhaust(m, 10.82f, 6.94f);
            for (int i = 0; i < 3; i++)
            {
                float x = 11.35f + .178f * i;
                m.Panel(x, 6.16f, x + .113f, 6.41f, 1.66f, Bare, .05f, .023f);
            }

            // Radio feed mast with a pair of guys, an insulated yard and a sagging cable.
            float mast = 14.76f;
            m.Panel(13.71f, 6.03f, 15.92f, 6.39f, 1.57f, Moss, .11f, .052f, .94f);
            m.Bar(P(mast - .69f, 6.34f), P(mast, 7.28f), .076f, 1.07f, Steel, .021f);
            m.Bar(P(mast + .64f, 6.34f), P(mast, 7.28f), .076f, 1.07f, Steel, .021f);
            m.Bar(P(mast, 6.3f), P(mast, 7.49f), .159f, 1.21f, Coal, .03f);
            m.Bar(P(mast, 7.45f), P(mast, 8.04f), .058f, 1.23f, Steel, .014f);
            m.Bar(P(mast - .66f, 7.27f), P(mast + .94f, 7.39f), .069f, 1.25f, Coal, .02f);
            m.Box(mast - .126f, 7.22f, mast + .124f, 7.48f, 1.29f, Bare);
            m.Panel(mast - .065f, 7.91f, mast + .061f, 8.05f, 1.29f, Rust, .03f, .017f);
            m.Lamp(mast - .046f, 7.965f, mast + .044f, 8.024f, 1.31f, Amber);
            for (int i = 0; i < 4; i++)
                m.Box(mast - .127f, 6.52f + i * .12f, mast + .132f, 6.578f + i * .12f, 1.28f, Bare);
            Cable(m, P(11.45f, 6.40f), P(mast - .65f, 7.27f), .40f);
            Cable(m, P(mast + .89f, 7.39f), P(22.54f, 7.16f), .38f);
            Cable(m, P(22.54f, 7.15f), P(25.70f, 6.58f), .32f);
            m.Bar(P(22.54f, 6.11f), P(22.54f, 7.21f), .069f, .99f, Coal, .02f);

            // Raised relay enclosure, ribbed cooling trunk and protected inspection glazing.
            m.Plate(1.34f, Shade, .81f, .064f, P(16.05f, 6.08f), P(16.68f, 6.78f),
                P(20.64f, 6.78f), P(21.57f, 6.37f), P(21.57f, 6.08f));
            m.Panel(16.85f, 6.16f, 20.25f, 6.87f, 1.53f, Moss, .11f, .042f, .45f);
            m.Panel(16.67f, 6.81f, 20.48f, 6.964f, 1.71f, Steel, .061f, .025f, .72f);
            Slats(m, 17.02f, 6.21f, 17.95f, 6.67f, 1.56f, 3);
            m.Panel(18.14f, 6.37f, 20.07f, 6.72f, 1.6f, Ink, .075f, .03f);
            for (int i = 0; i < 4; i++)
            {
                float x = 18.27f + i * .432f;
                m.Lamp(x, 6.486f, x + .33f, 6.635f, 1.61f, i == 2 ? Ochre : 0x735C3C);
                m.Lamp(x, 6.47f, x + .329f, 6.504f, 1.62f, Amber);
            }
            m.Studs(P(18.42f, 6.246f), P(19.98f, 6.246f), 5, 1.61f, .032f);

            // Stepped coaming and removable safety rail.
            m.Panel(22.29f, 6.06f, 24.9f, 6.34f, 1.23f, Moss, .107f, .046f, .6f);
            m.Panel(23.37f, 6.27f, 24.62f, 6.53f, 1.34f, Steel, .08f, .027f, .51f);
            m.Panel(25.31f, 6.1f, 26.31f, 6.34f, 1.21f, Shade, .065f);
            m.Bar(P(25.70f, 6.2f), P(25.70f, 6.63f), .088f, 1.19f, Shade, .02f);
            m.Disk(25.73f, 6.59f, .114f, 1.32f, Steel, 10, .032f, .2f);
            m.Lamp(25.68f, 6.54f, 25.79f, 6.64f, 1.36f, Amber);
            Rail(m, 11.78f, 13.72f, 3);
            Rail(m, 20.78f, 24.91f, 5);
        }

        private static void Rail(Press m, float left, float right, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float x = left + (right - left) * i / (count - 1);
                m.Bar(P(x, 6.04f), P(x, 6.59f), .044f, 1.82f, Steel, .012f);
                m.Box(x - .08f, 6.041f, x + .08f, 6.153f, 1.86f, Bare);
            }
            m.Bar(P(left, 6.55f), P(right, 6.55f), .056f, 1.84f, Bare, .014f);
            m.Bar(P(left, 6.35f), P(right, 6.35f), .029f, 1.83f, Coal);
        }

        private static void Exhaust(Press m, float x, float height)
        {
            m.Panel(x - .267f, 6.2f, x + .266f, height - .04f, .98f, Coal, .06f, .038f, .45f);
            m.Box(x - .19f, 6.28f, x - .082f, height - .09f, 1.0f, Steel);
            m.Panel(x - .315f, height - .163f, x + .324f, height, 1.11f, Shade, .047f, .02f, .59f);
            m.Panel(x - .319f, 6.2f, x + .311f, 6.52f, 1.2f, Moss, .029f, .02f, .43f);
            m.Box(x - .286f, 6.466f, x + .28f, 6.488f, 1.23f, Rim);
        }

        private static void Cable(Press m, Vector2 a, Vector2 b, float sag)
        {
            var previous = a;
            for (int i = 1; i <= 16; i++)
            {
                float t = i / 16f;
                var next = Vector2.Lerp(a, b, t) - P(0, 4 * t * (1 - t) * sag);
                m.Bar(previous, next, .028f, .84f, Coal);
                previous = next;
            }
        }
    }
}
