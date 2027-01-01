using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class OperationSkin
        {
            private static (int plate, int skirt, int band, int stencil) Finish(OpFrame frame, int paint) =>
                paint switch
                {
                    1 => (0xc3a777, 0x856848, 0x933e27, 0xf6e8bc),
                    2 => (0x778994, 0x42515c, 0xe59a38, 0xeae3c9),
                    3 => (0xaa5e40, 0x683728, 0xe5b963, 0xffe6bd),
                    4 => (0x79845b, 0x46523d, 0xb57036, 0xeee2ba),
                    5 => (0xc6a271, 0x826348, 0x98482d, 0xffe7b6),
                    _ => frame switch
                    {
                        OpFrame.Walker => (0xb07c50, 0x664737, 0xe6a43b, 0xedd4a1),
                        OpFrame.Wheeled => (0xb3a472, 0x69634d, 0x93492b, 0xeee3b9),
                        OpFrame.Gravity => (0x829799, 0x384f52, 0x439c95, 0xe5e2c3),
                        OpFrame.Base => (0x817d73, 0x545353, 0xa64634, 0xe6d7ab),
                        _ => (0x808766, 0x465343, 0xc85930, 0xf1dfae)
                    }
                };

            // Only the assembly pass needs this occupancy map. Reserve space
            // against the polygon, then fit independent assemblies to free spans.
            // Collision, simulation and damage decals still use OpPanel.
            private sealed class SideLayout
            {
                internal readonly int[] Left, Right;
                private readonly bool[,] _installed;
                internal int Rows => Left.Length;

                internal SideLayout(int columns, int rows)
                {
                    Left = new int[rows];
                    Right = new int[rows];
                    _installed = new bool[columns, rows];
                }

                internal void ReserveSignals() =>
                    _installed[0, 0] = _installed[_installed.GetLength(0) - 1, 0] = true;

                internal void Open(int row, float l, float r)
                {
                    Left[row] = Mathf.RoundToInt(l / Pitch);
                    Right[row] = Mathf.RoundToInt(r / Pitch);
                }

                private bool Fits(int x, int row, int width, int height)
                {
                    for (int j = row; j < row + height; j++)
                    {
                        if (x < Left[j] || x + width > Right[j]) return false;
                        for (int i = x; i < x + width; i++)
                            if (_installed[i, j]) return false;
                    }
                    return true;
                }

                private void Reserve(RectInt site)
                {
                    for (int j = site.y; j < site.yMax; j++)
                    for (int i = site.x; i < site.xMax; i++) _installed[i, j] = true;
                }

                internal bool Fix(OpRoom room)
                {
                    if (room == null || !Fits(room.X, room.Y, room.Width, room.Height)) return false;
                    Reserve(new RectInt(room.X, room.Y, room.Width, room.Height));
                    return true;
                }

                internal void Column(int x)
                {
                    for (int j = 0; j < Rows; j++)
                        if (Left[j] <= x && x < Right[j]) _installed[x, j] = true;
                }

                // Favour a two-deck panel and contiguous runs. An equal score
                // always picks the same site, regardless of RNG or language.
                internal RectInt Fit(float x, float y, int width, int height, int minWidth, int minHeight = 1)
                {
                    var site = new RectInt();
                    float best = float.PositiveInfinity;
                    for (int h = height; h >= minHeight; h--)
                    for (int w = width; w >= minWidth; w--)
                    for (int j = 0; j + h <= Rows; j++)
                    for (int i = Left[j]; i + w <= Right[j]; i++)
                    {
                        float cost = Mathf.Abs((i + w * .5f) * Pitch - x)
                            + Mathf.Abs((j + h * .5f) * Deck - y) * 2.5f
                            + (height - h) * 12 + (width - w) * 5;
                        if (cost >= best || !Fits(i, j, w, h)) continue;
                        best = cost;
                        site = new RectInt(i, j, w, h);
                    }
                    Reserve(site);
                    return site;
                }
            }

            // A continuous lower skirt supports staggered sheets up to two
            // decks high. At a shoulder the narrow upper course ends in a
            // shorter cheek. Neither the joins nor their paint repeat per cell.
            private void RivetedSkin(Press m, SideLayout layout)
            {
                Course(m, 0, _width, 0, Deck, 0);
                for (int y = 1; y < layout.Rows; y += 2)
                {
                    int upper = Mathf.Min(y + 1, layout.Rows - 1);
                    float l = layout.Left[upper] * Pitch, r = layout.Right[upper] * Pitch;
                    float a = layout.Left[y] * Pitch, b = layout.Right[y] * Pitch;
                    Course(m, a, l, y * Deck, (y + 1) * Deck, y);
                    Course(m, l, r, y * Deck, (upper + 1) * Deck, y);
                    Course(m, r, b, y * Deck, (y + 1) * Deck, y);
                }
            }

            private void Course(Press m, float left, float right, float low, float high, int deck)
            {
                float width = right - left;
                if (width < .1f) return;
                bool skirt = deck == 0;
                float bottom = low + (skirt ? .174f : .07f), top = high - .073f;
                m.Panel(left + .016f, low + .028f, right - .016f, high - .018f, 1.68f, Coal, .112f);
                int count = Mathf.Max(1, Mathf.RoundToInt(width / (skirt ? 6.35f : 10.77f)));
                float a = left + .057f, b = a;
                for (int i = 0; i < count; i++)
                {
                    int index = (i * 3 + deck * 5 + (int)_frame) % 7;
                    float c = i == count - 1 ? right - .068f :
                        left + width * (i + 1 + .18f * Mathf.Sin(3.193f * index + 2.6f * i + deck)) / count;
                    float d = i == count - 1 ? c : c + (index < 3 ? -.22f : .36f) * (top - bottom);
                    int tone = skirt ? _shadow : _paint;
                    if (index == 1 || index == 4) tone = Blend(tone, _shadow, .32f);
                    if (index == 3) tone = Blend(tone, Rim, .2f);
                    if (index == 5) tone = Blend(tone, Bare, .28f);
                    float seat = 1.813f + .022f * (index % 3);
                    m.Plate(seat, Press.Coated(tone), .19f, .059f,
                        P(a, bottom), P(b, top), P(d, top), P(c, bottom));
                    float l = Mathf.Max(a, b) + .21f, r = Mathf.Min(c, d) - .21f;
                    if (r - l > 1)
                    {
                        int bolts = Mathf.Max(2, Mathf.CeilToInt((r - l) * .793f));
                        m.Studs(P(l, top - .188f), P(r, top - .188f), bolts, seat + .035f, .044f);
                        m.Studs(P(l, bottom + .174f), P(r, bottom + .174f), bolts, seat + .038f, .037f);
                        Wear(m, l, r, top - .065f, seat + .011f, bolts * 2);
                        // A scarfed joint and a narrow welding land, arranged
                        // independently of the deck grid. Break the long seam
                        // with short bolted splints at the actual sheet edges.
                        var lower = P(a + .109f, bottom + .127f);
                        var upper = P(b + .109f, top - .134f);
                        m.Bar(lower, upper, .086f, seat + .019f, Steel, .027f);
                        if (!skirt && i > 0 && top - bottom > 3.2f)
                        {
                            var seam = Vector2.Lerp(lower, upper, .372f + .044f * index);
                            m.Panel(seam.x - .476f, seam.y - .157f, seam.x + .249f, seam.y + .157f,
                                1.921f, Press.Coated(_shadow), .071f);
                            m.Stud(seam.x - .352f, seam.y, 1.958f, .061f);
                            m.Stud(seam.x + .121f, seam.y, 1.958f, .061f);
                        }
                        if (skirt)
                        {
                            m.Bar(P(l, top - .348f), P(r, top - .348f),
                                .136f, seat + .039f, Blend(_shadow, Coal, .33f), .057f);
                            m.Box(l, bottom + .238f, r, bottom + .291f, seat + .035f, Steel);
                        }
                        else if (index % 2 == 0)
                        {
                            float e = Mathf.Min(r - .43f, l + .811f);
                            m.Box(l, bottom + .452f, e, bottom + .774f, seat + .014f, _shadow);
                            for (int k = 0; k < 3; k++)
                                m.Box(l + .074f, bottom + .509f + k * .089f, e - .046f - .082f * k,
                                    bottom + .557f + k * .089f, seat + .019f, k == 1 ? _trim : Bare);
                        }
                    }
                    a = c + .063f;
                    b = d + .063f;
                }
                if (!skirt)
                {
                    m.Panel(left + .059f, low - .143f, right - .063f, low + .117f, 1.891f, Shade, .074f);
                    m.Panel(left + .127f, low - .071f, right - .14f, low + .093f, 1.936f, Steel, .036f);
                    m.Box(left + .185f, low + .027f, right - .186f, low + .067f, 1.955f, Bare);
                }
            }

            private static int Blend(int a, int b, float t)
            {
                Color32 c = Color32.Lerp(ShowcaseBatch.Paint(a), ShowcaseBatch.Paint(b), t);
                return (c.r << 16) | (c.g << 8) | c.b;
            }
        }
    }
}
