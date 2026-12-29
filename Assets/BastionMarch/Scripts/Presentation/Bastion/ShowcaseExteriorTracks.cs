using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        private static void Track(Press m, BastionAttachmentLocalBounds bounds)
        {
            float l = (float)bounds.MinX * Pitch, r = (float)bounds.MaxX * Pitch;
            float top = (float)bounds.MaxDeck * Deck, bottom = (float)bounds.MinDeck * Deck;
            float h = top - bottom, w = r - l;
            if (h <= 0 || w < h * 2.8f) return;
            Vector2 Point(float x, float drop) => P(x, top - h * drop);

            // The gauge, wheelbase and number of paired bogies all follow the actual track footprint.
            var path = new[]
            {
                Point(l + .055f*h, .43f), Point(l + .11f*h, .23f), Point(l + .33f*h, .10f),
                Point(r - .33f*h, .10f), Point(r - .11f*h, .23f), Point(r - .055f*h, .43f),
                Point(r - .16f*h, .68f), Point(r - 1.08f*h, .946f), Point(l + 1.08f*h, .946f),
                Point(l + .16f*h, .68f)
            };
            m.Plate(.83f, Ink, 1.18f, .05f, path);
            // The return frame ties the top run directly into the hull. The continuous
            // inner guide rail meets every tyre even between the visible tread blocks.
            m.Panel(l + .42f, top - h * .55f, r - .42f, top + .011f, .94f, Shade, .14f);
            m.Panel(l + .70f, top - h * .27f, r - .70f, top + .018f, 1.03f, Coal, .071f);
            m.Panel(l + 1.07f * h, bottom + .017f * h, r - 1.07f * h, bottom + .14f * h,
                1.01f, Coal, .08f, .021f);
            m.Box(l + 1.12f * h, bottom + .102f * h, r - 1.12f * h, bottom + .128f * h, 1.025f, Steel);
            float start = l + 1.19f * h;
            float end = r - 1.19f * h;
            int pairs = Mathf.Max(1, Mathf.RoundToInt(((end - start) / (.80f * h) + 1) * .5f));
            float step = (end - start) / (pairs * 2 - 1);
            float radius = Mathf.Min(.316f * h, step * .47f);
            float centerY = bottom + .079f * h + radius;
            for (int i = 0; i < pairs; i++)
            {
                float x = start + (2 * i + .5f) * step;
                float high = top - .29f * h;
                var joint = P(x, high);
                var a = P(x - .5f * step, centerY);
                var b = P(x + .5f * step, centerY);
                // Front equalizer arms couple both rolling axles to the same hanger.
                m.Panel(x - .19f, high - .08f, x + .19f, top - .052f, 1.365f, Steel, .075f);
                m.Bar(joint, a, .138f, 1.38f, Steel, .034f);
                m.Bar(joint, b, .138f, 1.38f, Steel, .034f);
                m.Disk(x, high, .161f, 1.412f, Bare, 10, .032f, .12f);
                m.Disk(x, high, .106f, 1.43f, Coal, 8);
                m.Stud(x, high, 1.45f, .064f);
                RoadWheel(m, a, radius, i % 2 == 0 ? 0x605E50 : 0x514F43);
                RoadWheel(m, b, radius, 0x57574C);
            }

            Sprocket(m, Point(l + h * .421f, .443f), .314f * h);
            Sprocket(m, Point(r - h * .421f, .443f), .314f * h);
            for (int i = 0; i < path.Length; i++)
            {
                var a = path[i];
                var b = path[(i + 1) % path.Length];
                var tangent = (b - a).normalized;
                var n = Left(tangent);
                // Pins follow the closed perimeter, including the rising sections at either end.
                int count = Mathf.Max(1, Mathf.RoundToInt((b - a).magnitude / .29f));
                var half = (b - a) * (.44f / count);
                for (int j = 0; j < count; j++)
                {
                    var q = Vector2.Lerp(a, b, (j + .5f) / count);
                    int steel = (i + j) % 4 == 2 ? Bare : Steel;
                    m.Bar(q - half, q + half, h * .106f, 1.46f, Shade, .022f);
                    m.Bar(q - half * .7f, q + half * .7f, h * .062f, 1.48f, steel);
                    m.Disk(q.x, q.y, .031f, 1.49f, Coal, 6);
                }
            }

            // Articulated mudguards. Their return flanges remain visible with the side armour off.
            m.Panel(l + .3f, top - .21f, r - .3f, top + .01f, 1.51f, Coal, .075f);
            int guards = Mathf.Max(1, Mathf.RoundToInt((w - 1.5f) / 2.28f));
            float length = (w - 1.5f) / guards;
            for (int i = 0; i < guards; i++)
            {
                float a = l + .75f + length * i;
                float b = a + length - .04f;
                float y = top - (i % 3 == 2 ? .37f : .31f);
                m.Panel(a, y, b, top + .015f, 1.63f, i % 3 == 2 ? Steel : Moss, .082f);
                m.Box(a + .12f, y + .09f, b - .12f, y + .125f, 1.64f, Shade);
                m.Studs(P(a + .14f, top - .10f), P(b - .14f, top - .10f), 2, 1.65f, .035f);
                // Clevis sits across the mounting face in the outer shell rim.
                float pin = (a + b) * .5f;
                m.Panel(pin - .19f, top - .245f, pin + .19f, top + .116f, 1.963f, Shade, .073f, .035f, .71f);
                m.Box(pin - .162f, top - .035f, pin + .162f, top + .038f, 1.984f, Bare);
                m.Stud(pin, top - .129f, 1.987f, .057f);
            }
        }

        private static void RoadWheel(Press m, Vector2 center, float radius, int paint)
        {
            float x = center.x, y = center.y;
            m.Disk(x, y, radius, 1.16f, 0x262522, 20, .026f, .23f);
            m.Disk(x, y, radius * .85f, 1.21f, Bare, 20);
            m.Disk(x, y, radius * .78f, 1.23f, paint, 20, .048f, .11f);
            m.Disk(x, y, radius * .57f, 1.25f, Coal, 16);
            m.Disk(x, y, radius * .34f, 1.428f, Bare, 12, .028f, .12f);
            m.Disk(x, y, radius * .215f, 1.445f, Shade, 10);
            for (int j = 0; j < 6; j++)
            {
                var p = center + Polar(j * Mathf.PI / 3) * radius * .46f;
                m.Disk(p.x, p.y, radius * .065f, 1.29f, Bare, 6);
            }
        }

        private static void Sprocket(Press m, Vector2 center, float r)
        {
            float x = center.x, y = center.y;
            m.Disk(x, y, r, 1.23f, Steel, 24, .047f, .4f);
            m.Disk(x, y, r * .88f, 1.27f, Bare, 20);
            m.Disk(x, y, r * .81f, 1.30f, 0x655240, 20);
            for (int i = 0; i < 10; i++)
            {
                var p = center + Polar(i * Mathf.PI / 5) * r * .64f;
                m.Disk(p.x, p.y, r * .142f, 1.32f, Ink, 8);
            }
            m.Disk(x, y, r * .44f, 1.34f, Shade, 10, .041f, .16f);
            m.Disk(x, y, r * .31f, 1.41f, Rust, 8, .025f, .12f);
            m.Stud(x, y, 1.43f, .08f);
        }
    }
}
