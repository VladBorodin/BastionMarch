using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        private static void Broadside(Press m)
        {
            // Armoured belts follow the service groups, not the compartment boundaries.
            // Horizontal runs are deliberately staggered across the transverse frames.
            m.Panel(.08f, .18f, 35.92f, .91f, 1.99f, Coal, .19f);
            m.Panel(.12f, .48f, 6.32f, 1.89f, 2.01f, Olive, .18f);
            m.Panel(6.09f, .63f, 15.45f, 3.94f, 2.02f, Moss, .2f);
            m.Panel(17.68f, .32f, 30.98f, 3.94f, 2.01f, Steel, .13f);

            Aft(m);
            UpperBelt(m);
            Forward(m);
            LiftCover(m);
            Skirts(m, .31f, 14.85f, 5);
            Skirts(m, 18.18f, 30.71f, 5);
        }

        private static void Aft(Press m)
        {
            // Rear access grille, tubular tow rail and separate lower cooler header.
            Slats(m, .52f, .86f, 3.81f, 1.68f, 2.1f, 5);
            m.Panel(3.96f, .68f, 5.86f, 1.78f, 2.16f, Moss, .18f);
            m.Panel(4.09f, .78f, 5.74f, 1.69f, 2.23f, Steel, .11f);
            m.Studs(P(4.23f, 1.52f), P(5.58f, 1.52f), 4, 2.24f);
            m.Pipe(2.31f, Bare, .059f, P(4.42f, 1.12f), P(4.57f, 1.29f), P(5.22f, 1.29f), P(5.39f, 1.12f));
            m.Panel(.01f, .4f, .51f, 1.89f, 2.38f, Shade, .18f);
            m.Panel(.11f, 1.08f, .37f, 1.74f, 2.42f, Ink, .08f);
            m.Lamp(.13f, 1.39f, .32f, 1.62f, 2.45f, 0xC4522F);
            m.Pipe(2.26f, Steel, .106f, P(3.62f, .81f), P(3.86f, .53f),
                P(6.34f, .53f), P(6.75f, .93f), P(11.25f, .93f));

            // Two counter-rotating intake fans, protective bars and the oil return manifold.
            m.Plate(2.2f, 0x70725B, .29f, .086f, P(6.25f, 1.63f), P(6.25f, 3.73f),
                P(11.46f, 3.73f), P(11.46f, 1.5f), P(11.1f, 1.18f), P(6.76f, 1.18f));
            m.Panel(6.49f, 1.43f, 11.24f, 3.48f, 2.28f, Coal, .2f);
            m.Lamp(6.88f, 1.49f, 8.54f, 1.54f, 2.30f, Amber);
            m.Lamp(9.14f, 1.49f, 10.83f, 1.54f, 2.30f, Amber);
            Fan(m, 7.72f, 2.45f, 1);
            Fan(m, 10.01f, 2.45f, -1);
            for (int i = 0; i < 4; i++)
            {
                float y = 1.80f + .43f * i;
                m.Bar(P(6.54f, y), P(11.2f, y), .064f, 2.61f, Steel, .022f);
            }
            m.Studs(P(6.53f, 3.61f), P(11.12f, 3.61f), 8, 2.22f);
            m.Studs(P(6.9f, 1.29f), P(10.98f, 1.29f), 7, 2.22f);

            m.Panel(11.6f, .46f, 14.92f, 3.83f, 2.13f, 0x74775E, .15f);
            m.Panel(11.76f, 1.38f, 14.24f, 3.51f, 2.22f, Shade, .16f);
            m.Panel(11.87f, 1.49f, 14.14f, 3.39f, 2.25f, Moss, .155f);
            Slats(m, 12.06f, 2.39f, 13.94f, 3.18f, 2.27f, 4);
            Chevrons(m, 12.25f, 1.91f, 6, .35f, 2.27f);
            m.Box(11.73f, .91f, 14.68f, 1.19f, 2.16f, Coal);
            for (int i = 0; i < 2; i++)
            {
                float x = 14.41f + .24f * i;
                m.Pipe(2.4f, i == 0 ? Bare : 0xAD7950, .079f,
                    P(x, 3.88f), P(x, 1.43f - .19f*i), P(x - .38f, 1.05f - .19f*i),
                    P(11.28f, 1.05f - .19f*i));
                m.Panel(14.295f, 1.8f + 1.49f*i, 14.79f, 1.96f + 1.49f*i, 2.53f, Steel, .061f);
            }
            Wear(m, 11.77f, 14.75f, 3.776f, 2.15f, 9);
        }

        private static void Fan(Press m, float x, float y, int handed)
        {
            var c = P(x, y);
            m.Disk(x, y, .982f, 2.34f, Steel, 30, .055f, .17f);
            m.Disk(x, y, .86f, 2.38f, Ink, 30);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI / 6;
                var outer = Polar(a + handed * .30f);
                var normal = Left(outer) * handed;
                var root = c + Polar(a) * .17f;
                m.Plate(2.42f, 0x3A433E, .046f, .02f,
                    root, root + normal * .08f, c + outer * .802f + normal * .148f, c + outer * .74f - normal * .13f);
                var p = c + Polar(a) * .92f;
                m.Disk(p.x, p.y, .04f, 2.36f, Shade, 7);
            }
            m.Disk(x, y, .268f, 2.48f, Steel, 12, .028f, .2f);
            m.Disk(x, y, .18f, 2.51f, Coal, 10);
            m.Stud(x, y, 2.55f, .078f);
            m.Lamp(x - .072f, y - .037f, x + .072f, y + .036f, 2.62f, Amber);
        }

        private static void UpperBelt(Press m)
        {
            // Short service panels give the upper deck a lower apparent height.
            m.Panel(9.06f, 3.88f, 26.93f, 5.92f, 2.03f, Moss, .21f);
            m.Panel(9.16f, 4.12f, 11.62f, 5.77f, 2.13f, 0x666B56, .139f);
            Slats(m, 9.43f, 4.41f, 11.35f, 5.55f, 2.21f, 7);
            m.Panel(11.75f, 4.03f, 15.34f, 5.83f, 2.17f, 0x7B7C64, .19f);
            m.Panel(11.95f, 4.22f, 14.72f, 5.62f, 2.24f, Moss, .105f);
            m.Studs(P(12.13f, 4.42f), P(14.52f, 4.42f), 4, 2.25f);
            for (int i = 0; i < 3; i++)
            {
                float x = 12.17f + .81f * i;
                m.Panel(x, 4.94f, x + .64f, 5.39f, 2.34f, Shade, .086f);
                m.Box(x + .09f, 5.044f, x + .54f, 5.227f, 2.35f, Ink);
                m.Box(x + .14f, 5.041f, x + .46f, 5.087f, 2.36f, Bare);
            }
            m.Plate(2.19f, 0x75785F, .26f, .078f, P(17.83f, 4.09f), P(17.83f, 5.85f),
                P(22.36f, 5.85f), P(21.54f, 4.09f));
            for (int i = 0; i < 2; i++)
            {
                float x = 18.17f + i * 1.64f;
                m.Panel(x, 4.54f, x + 1.49f, 5.63f, 2.27f, Moss, .08f);
                m.Bar(P(x + .32f, 5.12f), P(x + 1.15f, 5.12f), .121f, 2.31f, Shade, .036f);
                m.Studs(P(x + .13f, 4.69f), P(x + 1.31f, 4.69f), 3, 2.28f);
                m.Studs(P(x + .13f, 5.48f), P(x + 1.31f, 5.48f), 3, 2.28f);
            }
            m.Plate(2.25f, 0x81816A, .29f, .078f, P(21.63f, 4.12f),
                P(22.48f, 5.84f), P(26.77f, 5.84f), P(26.77f, 4.12f));
            m.Bar(P(22.235f, 4.15f), P(23.05f, 5.8f), .276f, 2.28f, Ochre);
            m.Bar(P(22.54f, 4.15f), P(23.355f, 5.8f), .077f, 2.29f, Chalk);
            m.Panel(23.47f, 4.69f, 26.4f, 5.51f, 2.35f, Shade, .14f);
            m.Panel(23.61f, 4.83f, 26.26f, 5.37f, 2.39f, Coal, .085f);
            for (int i = 0; i < 7; i++)
            {
                float x = 23.79f + i * .333f;
                m.Bar(P(x, 4.89f), P(x + .21f, 5.32f), .14f, 2.46f, Bare, .046f);
            }
            m.Studs(P(23.11f, 4.33f), P(26.54f, 4.33f), 6, 2.28f);
            Wear(m, 23.57f, 26.69f, 5.77f, 2.26f, 14);
            m.Panel(9.21f, 3.865f, 26.92f, 4.075f, 2.49f, Steel, .082f, .027f);
            m.Box(9.38f, 4.01f, 26.8f, 4.048f, 2.50f, Bare);
            m.Studs(P(9.46f, 3.946f), P(26.74f, 3.946f), 19, 2.51f, .036f);
        }

        private static void Forward(Press m)
        {
            // Long uninterrupted plate for the unit stencil. Parallel angled straps
            // turn into the leading cheeks instead of subdividing the whole deck.
            m.Plate(2.16f, 0x73775E, .29f, .09f, P(17.9f, .73f), P(17.9f, 3.81f),
                P(25.73f, 3.81f), P(24.23f, .73f));
            m.Plate(2.16f, Moss, .32f, .08f, P(24.37f, .73f), P(25.87f, 3.81f),
                P(30.82f, 3.81f), P(30.82f, .73f));
            m.Studs(P(18.47f, 3.625f), P(25.28f, 3.625f), 9, 2.2f);
            m.Studs(P(18.47f, .93f), P(23.94f, .93f), 8, 2.2f);
            m.Bar(P(24.23f, .89f), P(25.57f, 3.635f), .163f, 2.22f, Bare, .047f);
            m.Bar(P(24.1f, .89f), P(25.44f, 3.635f), .062f, 2.23f, Coal);
            m.Bar(P(23.65f, .89f), P(24.99f, 3.635f), .25f, 2.24f, Ochre);
            m.Bar(P(23.36f, .89f), P(24.70f, 3.635f), .078f, 2.24f, Chalk);
            m.Pipe(2.35f, Steel, .067f, P(18.8f, 3.34f), P(18.96f, 3.19f),
                P(18.96f, 1.36f), P(18.8f, 1.18f));
            Stencil(m);
            Wear(m, 18.67f, 25.22f, 3.74f, 2.26f, 21);
            Wear(m, 18.67f, 23.03f, 1.49f, 2.28f, 14);

            Slats(m, 26.03f, 2.26f, 30.18f, 3.59f, 2.22f, 7);
            m.Lamp(26.24f, 2.3f, 30.02f, 2.35f, 2.26f, Ochre);
            m.Panel(25.48f, .85f, 30.14f, 2.08f, 2.24f, Steel, .18f);
            m.Panel(25.73f, 1.01f, 29.91f, 1.91f, 2.27f, Shade, .13f);
            for (int i = 0; i < 4; i++)
            {
                float x = 25.92f + .966f * i;
                m.Panel(x, 1.1f, x + .794f, 1.82f, 2.38f, i == 1 ? 0x966134 : Olive, .095f);
                m.Studs(P(x + .15f, 1.27f), P(x + .64f, 1.27f), 2, 2.41f);
            }
            m.Pipe(2.52f, Bare, .088f, P(30.48f, 3.62f), P(30.48f, 1.11f), P(30.03f, .72f), P(25.89f, .72f));
            m.Panel(30.29f, 1.7f, 30.64f, 1.88f, 2.59f, Shade, .048f);
            m.Panel(30.29f, 3.02f, 30.64f, 3.20f, 2.59f, Shade, .048f);
        }

        private static void LiftCover(Press m)
        {
            // The broad shaft cap carries the colony foundry mark: a low sun over three quarry benches.
            m.Panel(14.86f, .07f, 18.18f, 5.94f, 2.56f, Coal, .33f, .08f, .61f);
            m.Panel(15.06f, .2f, 17.98f, 5.82f, 2.62f, 0x495040, .235f, .088f);
            m.Panel(15.27f, 1.65f, 17.77f, 5.56f, 2.70f, 0x84472B, .20f, .064f);
            m.Panel(15.42f, 1.84f, 17.63f, 5.4f, 2.72f, 0xA05230, .19f);
            m.Disk(16.52f, 4.36f, .696f, 2.75f, Chalk, 36);
            m.Box(15.75f, 3.64f, 17.30f, 4.14f, 2.76f, 0x9E502F);
            for (int i = 0; i < 3; i++)
            {
                float y = 3.75f - i * .38f, half = .836f - i * .204f;
                m.Plate(2.77f, Chalk, 0, 0, P(16.52f - half, y + .231f), P(16.52f + half, y + .231f),
                    P(16.52f + half - .12f, y), P(16.52f - half + .12f, y));
            }
            m.Box(16.432f, 2.27f, 16.61f, 4.38f, 2.78f, 0x944B2C);
            m.Bar(P(15.98f, 2.69f), P(16.52f, 2.39f), .123f, 2.79f, Chalk);
            m.Bar(P(17.06f, 2.69f), P(16.52f, 2.39f), .123f, 2.79f, Chalk);
            for (int i = -1; i <= 1; i += 2)
                m.Studs(P(16.52f + i * 1.26f, .65f), P(16.52f + i * 1.26f, 5.49f), 9, 2.67f, .054f);
            Wear(m, 15.65f, 17.41f, 4.19f, 2.8f, 8);
            Wear(m, 15.6f, 17.36f, 5.35f, 2.8f, 7);
            Slats(m, 15.46f, .48f, 17.58f, 1.36f, 2.74f, 5);
        }

        private static void Stencil(Press m)
        {
            // Cut steel stencils leave unpainted bridges across both digits.
            m.Bar(P(19.77f, 2.88f), P(20.3f, 3.19f), .303f, 2.21f, Chalk);
            m.Box(20.26f, 2.51f, 20.62f, 3.31f, 2.22f, Chalk);
            m.Box(20.26f, 1.31f, 20.62f, 2.42f, 2.22f, Chalk);
            m.Box(19.86f, 1.27f, 21.01f, 1.51f, 2.23f, Chalk);
            m.Box(21.33f, 3.03f, 22.87f, 3.31f, 2.22f, Chalk);
            m.Box(21.33f, 2.78f, 21.59f, 3.04f, 2.23f, Chalk);
            m.Plate(2.23f, Chalk, 0, 0, P(22.46f, 3.06f), P(22.87f, 3.06f), P(22.54f, 2.39f), P(22.14f, 2.39f));
            m.Plate(2.23f, Chalk, 0, 0, P(22.09f, 2.29f), P(22.49f, 2.29f), P(21.99f, 1.27f), P(21.6f, 1.27f));
            m.Box(21.55f, 1.8f, 22.46f, 1.947f, 2.24f, Chalk);
            Wear(m, 20.22f, 22.7f, 3.218f, 2.29f, 11);
        }

        private static void Skirts(Press m, float left, float right, int count)
        {
            float length = (right - left) / count;
            for (int i = 0; i < count; i++)
            {
                float x = left + i * length, r = x + length - .036f;
                float y = i == 1 || i == count - 2 ? .058f : .141f;
                m.Plate(2.40f, i == 1 ? Olive : Moss, .41f, .047f,
                    P(x, .745f), P(r, .745f), P(r - .208f, y), P(x + .19f, y));
                m.Box(x + .32f, y + .14f, r - .34f, y + .183f, 2.42f, Shade);
                for (int j = 0; j < 2; j++)
                {
                    float q = j == 0 ? x + .41f : r - .76f;
                    m.Panel(q, .567f, q + .365f, .82f, 2.66f, Steel, .05f, .024f);
                    m.Stud(q + .18f, .674f, 2.67f, .05f);
                }
                Wear(m, x + .35f, r - .31f, y + .12f, 2.46f, 7);
            }
            m.Panel(left + .06f, .17f, left + .231f, .61f, 2.61f, Rust, .055f);
            m.Panel(right - .31f, .16f, right - .08f, .60f, 2.7f, Bare, .043f);
        }

        private static void Slats(Press m, float l, float b, float r, float t, float d, int count)
        {
            m.Panel(l, b, r, t, d, Shade, .087f, .034f);
            m.Box(l + .082f, b + .069f, r - .082f, t - .069f, d + .01f, Ink);
            float step = (t - b - .15f) / count;
            for (int i = 0; i < count; i++)
            {
                float y = b + .074f + (i + .42f) * step;
                m.Bar(P(l + .113f, y), P(r - .113f, y), step * .56f, d + .065f, Steel, step * .159f);
            }
            int bars = Mathf.FloorToInt((r - l) / 1.31f);
            for (int j = 1; j <= bars; j++)
            {
                float x = l + (r - l) * j / (bars + 1);
                m.Bar(P(x, b + .013f), P(x, t - .013f), .084f, d + .096f, Bare, .021f);
            }
        }

        private static void Chevrons(Press m, float x, float y, int count, float h, float d)
        {
            m.Box(x, y, x + (count + .55f) * .55f * h, y + h, d, Coal);
            for (int i = 0; i < count; i++)
            {
                float q = x + i * h * .55f;
                m.Plate(d + .01f, Ochre, 0, 0, P(q, y), P(q + .5f*h, y + h),
                    P(q + .816f*h, y + h), P(q + .315f*h, y));
            }
        }

        // Deterministic chipped paint and runoff. Cosmetic weathering carries no damage state.
        private static void Wear(Press m, float l, float r, float y, float d, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float x = l + (r - l - .145f) * Mathf.Repeat((i + y) * .618034f, 1f);
                float t = y - .018f * (i * 3 % 5);
                float w = .032f + i * 7 % 13 * .011f;
                if (i % 5 == 2)
                    m.Plate(d, 0x4C5043, 0, 0, P(x, t), P(x + .029f, t), P(x - .017f, t - .088f - .05f * (i % 3)));
                m.Box(x, t, x + w, t + .021f, d + .004f, i % 4 == 2 ? Rust : Shade);
                m.Box(x, t + .021f, x + w * .67f, t + .034f, d + .008f, Bare);
            }
        }
    }
}
