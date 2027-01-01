using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        private sealed partial class Press
        {
            // A cast rim and a return into a blind recess. Inner and outer
            // bevels face opposite ways. Only the floor reaches across the
            // aperture, so a recessed leaf can sit below the raised lip.
            internal void Recess(float l, float b, float r, float t, float lip, float floor,
                float cut, float width, int casting, int well)
            {
                Vector2[] Ring(float offset)
                {
                    float corner = cut - .58f * offset;
                    float a = l + offset, u = t - offset, e = r - offset, d = b + offset;
                    return new[]
                    {
                        P(a, d + corner), P(a, u - corner), P(a + corner, u), P(e - corner, u),
                        P(e, u - corner), P(e, d + corner), P(e - corner, d), P(a + corner, d)
                    };
                }

                float bevel = width * .27f;
                var outside = Ring(0);
                var edge = Ring(bevel);
                var opening = Ring(width - bevel);
                var sill = Ring(width);
                Wall(edge, outside, lip, lip - bevel, casting, true);
                Wall(outside, outside, lip - bevel, floor, casting, false);
                System.Array.Reverse(edge);
                System.Array.Reverse(opening);
                Wall(edge, opening, lip, lip, casting, true);
                System.Array.Reverse(sill);
                Wall(opening, sill, lip, lip - bevel, casting, true);
                Wall(sill, sill, lip - bevel, floor, well, false);
                System.Array.Reverse(sill);
                Face(sill, floor, well, .15f);
            }

            // Opaque stencil ink has a separate response to flaking paint.
            // Keep the flag on the insignia itself, including mirrored hulls.
            internal void StencilInk()
            {
                for (int i = 0; i < _tints.Count; i++)
                {
                    var c = _tints[i];
                    c.a = 192;
                    _tints[i] = c;
                }
            }
        }

        internal sealed partial class OperationSkin
        {
            private void AccessPanels(Press m, SideLayout layout)
            {
                // Pick blank spans after the doors, vents and all other
                // working parts. Short or densely equipped hulls can skip
                // these fittings. A hatch here is not a new personnel exit.
                var panel = layout.Fit(_width * .191f, 4.85f, 2, 1, 1);
                if (panel.width > 0) Inspection(m, panel);
                if (_width < 36) return;
                var tray = layout.Fit(_width * .43f, 2.71f, 3, 1, 2);
                if (tray.width >= 2) Haulage(m, tray);
            }

            // Hinged service panel, positive-locking dogs, recessed handle
            // and a step immediately under the latch. A second bay can carry
            // the connections with small replaceable strainers.
            private void Inspection(Press m, RectInt panel)
            {
                float x = panel.x * Pitch, b = panel.y * Deck;
                float door = x + 1.5f;
                m.Recess(x + .22f, b + .12f, x + 2.78f, b + 1.89f, 2.295f, 1.939f,
                    .293f, .156f, Press.Coated(_shadow), Ink);
                m.Panel(x + .445f, b + .347f, x + 2.561f, b + 1.682f, 2.094f,
                    Press.Coated(_paint), .204f, .071f);
                m.Panel(x + .631f, b + .512f, x + 2.331f, b + 1.504f, 2.121f,
                    Press.Coated(Blend(_paint, _shadow, .48f)), .181f, .065f);
                m.Box(x + .817f, b + .664f, x + 1.433f, b + .82f, 2.141f, Coal);
                m.Box(x + .865f, b + .702f, x + 1.382f, b + .772f, 2.157f, Bare);
                m.Disk(x + 1.997f, b + 1.071f, .274f, 2.173f, Coal, 16, .046f, .109f);
                m.Disk(x + 1.997f, b + 1.071f, .196f, 2.227f, Steel, 12, .039f, .067f);
                m.Bar(P(x + 1.508f, b + .898f), P(x + 2.091f, b + 1.111f), .122f, 2.251f, Bare, .043f);
                m.Stud(x + 1.997f, b + 1.071f, 2.257f, .071f);
                for (int j = 0; j < 2; j++)
                {
                    float y = b + .682f + j * .674f;
                    m.Panel(x + .247f, y - .083f, x + .784f, y + .083f, 2.339f, Steel, .048f);
                    m.Bar(P(x + .426f, y - .159f), P(x + .426f, y + .159f), .131f, 2.419f, Bare, .054f);
                    m.Stud(x + .68f, y, 2.367f, .033f);
                    m.Panel(x + 2.241f, y - .082f, x + 2.632f, y + .082f, 2.361f, Shade, .044f);
                    m.Stud(x + 2.523f, y, 2.392f, .066f);
                }
                m.Box(door - .512f, b + .172f, door + .629f, b + .267f, 2.307f, Ink);
                m.Tube(door - .444f, door + .558f, b + .205f, 2.391f, .044f, Bare);
                m.Box(x + .887f, b + 1.729f, x + 2.051f, b + 1.819f, 2.306f, _stripe);
                if (panel.width < 2) return;

                float u = x + Pitch;
                m.Recess(u + .141f, b + .252f, u + 2.727f, b + 1.729f, 2.167f, 1.915f,
                    .223f, .131f, Press.Coated(_shadow), Coal);
                for (int k = 0; k < 2; k++)
                {
                    float port = u + .706f + k * 1.125f;
                    m.Disk(port, b + 1.019f, .402f, 1.968f, Steel, 20, .061f, .114f);
                    m.Disk(port, b + 1.019f, .294f, 2.037f, Ink, 16);
                    m.Disk(port, b + 1.019f, .187f, 2.092f, k == 0 ? Rust : Bare, 8, .048f, .074f);
                    m.Stud(port, b + 1.019f, 2.136f, .081f);
                    m.Bar(P(port, b + .851f), P(port + .172f, b + .619f), .048f, 2.117f, Bare);
                    m.Box(port + .471f, b + .692f, port + .64f, b + 1.313f, 2.141f, Ink);
                    for (int j = 0; j < 5; j++)
                    {
                        float y = b + .735f + .124f * j;
                        m.Box(port + .461f, y, port + .65f, y + .039f, 2.162f, Bare);
                    }
                }
            }

            // Heavy towing bridle stowed in two saddles with keeper pins.
            // The rope follows its own shallow sag, clear of the lower belt.
            private void Haulage(Press m, RectInt tray)
            {
                float l = tray.x * Pitch + .624f, r = tray.xMax * Pitch - .624f;
                float b = tray.y * Deck, y = b + 1.388f;
                int steps = Mathf.CeilToInt((r - l) * 2.4f);
                for (int k = 0; k < 2; k++)
                {
                    Vector2 At(float t) => P(Mathf.Lerp(l, r, t), y - .204f * k - t * (1 - t) * (2.498f + .323f * k));
                    var previous = At(0);
                    for (int j = 1; j <= steps; j++)
                    {
                        var next = At((float)j / steps);
                        m.Bar(previous, next, .161f, 2.053f, Ink);
                        m.Bar(previous, next, .109f, 2.084f, k == 1 ? 0x756052 : Steel);
                        m.Bar(previous + Vector2.up * .027f, next + Vector2.up * .027f, .026f, 2.093f, Bare);
                        previous = next;
                    }
                    float x = k == 0 ? l : r, sign = k == 0 ? 1 : -1;
                    m.Panel(x - .414f, y - .589f, x + .414f, y + .411f, 2.041f,
                        Press.Coated(_shadow), .178f, .054f);
                    m.Disk(x, y - .103f, .306f, 2.152f, Steel, 16, .069f, .128f);
                    m.Disk(x, y - .103f, .182f, 2.165f, Ink);
                    m.Stud(x, y - .103f, 2.211f, .097f);
                    m.Bar(P(x + sign * .601f, y + .091f), P(x + sign * .862f, y - .593f),
                        .313f, 2.182f, Shade, .032f);
                    m.Bar(P(x + sign * .624f, y + .052f), P(x + sign * .837f, y - .546f),
                        .143f, 2.191f, _stripe);
                }
                m.Panel((l + r) * .5f - .248f, b + .194f, (l + r) * .5f + .248f, b + 1.042f,
                    2.169f, Steel, .126f);
                m.Stud((l + r) * .5f, b + .876f, 2.21f, .073f);
                m.Stud((l + r) * .5f, b + .379f, 2.21f, .073f);
            }
        }
    }
}
