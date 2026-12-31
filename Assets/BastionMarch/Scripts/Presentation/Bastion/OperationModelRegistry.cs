using System.Globalization;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class OperationSkin
        {
            private Transform Register(Press m, Press symbols, RectInt site, string text, bool owner)
            {
                int id = _frame switch
                {
                    OpFrame.Walker => owner ? 36 : 63,
                    OpFrame.Wheeled => 12,
                    OpFrame.Gravity => 8,
                    _ => 71
                };
                float cx = (site.x + site.width * .5f) * Pitch;
                float cy = (site.y + site.height * .5f) * Deck;
                float half = site.width * Pitch * .5f, h = site.height * Deck * .5f;
                bool tall = site.height > 1, narrow = site.width <= 2;
                float l = cx - half + .131f, r = cx + half - .131f;
                float b = cy - h + (site.width == 1 ? .51f : .133f), t = 2 * cy - b;
                float sweep = narrow ? .182f : tall ? 1.196f : .567f;
                void Emblem(float inset, float depth, int colour)
                {
                    m.Plate(depth, colour, .25f, .074f, P(l + inset, b + inset),
                        P(l + inset + sweep, t - inset), P(r - inset, t - inset),
                        P(r - inset - sweep, b + inset));
                }
                Emblem(0, 2.203f, Coal);
                Emblem(.089f, 2.297f, Press.Coated(_paint));
                Emblem(.193f, 2.401f, Blend(_shadow, Coal, .31f));
                if (!narrow)
                {
                    for (int j = 0; j < 3; j++)
                    {
                        float x = l + .697f + .411f * j;
                        m.Bar(P(x, b + .331f), P(x + sweep * .86f, t - .331f),
                            j == 0 ? .127f : .324f, 2.445f, j == 0 ? _trim : _stripe);
                    }
                    int bolts = Mathf.RoundToInt((r - l) * .855f);
                    m.Studs(P(l + 1.977f, b + .267f), P(r - sweep - .374f, b + .267f),
                        bolts, 2.468f);
                    m.Studs(P(l + 1.977f + sweep, t - .267f), P(r - .374f, t - .267f),
                        bolts, 2.468f);
                    Wear(m, l + 2.381f + sweep, r - .645f, t - .323f, 2.472f, bolts * 2);
                }

                // Both stencils use local coordinates. Compensate for the
                // mirrored eastern model without reversing either inscription.
                var marking = Node(_cover, "Operation hull number " + id);
                marking.localPosition = P(cx, cy);
                marking.localScale = new Vector3(owner ? 1 : -1, 1, 1);
                string digits = id.ToString("D2", CultureInfo.InvariantCulture);
                if (narrow)
                {
                    float lift = text.Length == 0 ? 0 : (t - b) * .123f;
                    Stencil(symbols, digits, 0, lift, 2 * half - 1.117f, (t - b) * .397f, _trim);
                    Stencil(symbols, text, 0, -(t - b) * .233f, 2 * half - 1.134f, (t - b) * .226f, _trim);
                    return marking;
                }

                float near = -half + sweep + 2.103f, far = half - sweep - .556f;
                float width = far - near;
                float number = Mathf.Min(width * .414f, tall ? 4.589f : 2.352f);
                if (text.Length == 0)
                {
                    Stencil(symbols, digits, (near + far) * .5f, 0, width * .73f,
                        tall ? 2.813f : .991f, _trim);
                    return marking;
                }
                Stencil(symbols, digits, near + number * .5f, 0, number, tall ? 2.627f : .956f, _trim);
                float start = near + number + .628f;
                symbols.Box(start - .319f, -h * .52f, start - .241f, h * .52f, 2.498f, _stripe);
                Stencil(symbols, text, (start + far) * .5f, tall ? .124f : 0,
                    far - start, tall ? 1.633f : .817f, _trim);
                if (tall)
                {
                    symbols.Box(start, -1.126f, far, -.967f, 2.506f, _stripe);
                    symbols.Box(start, -1.085f, start + (far - start) * .191f, -1.008f, 2.522f, _trim);
                }
                return marking;
            }

            // A compact single-line industrial alphabet. Each pair of digits
            // locates a control point on a 6 x 8 grid. Spaces lift the brush.
            // No dynamic fonts, TMP atlas writes or per-letter renderers.
            private static string Paths(char letter) => letter switch
            {
                '0' => "105061675818070110 1157",
                '1' => "063830 0060",
                '2' => "0718586765030060",
                '3' or 'З' => "08185867655424 546361501000",
                '4' => "580262 5850",
                '5' => "680804546361501001",
                '6' => "685818070110506163541404",
                '7' => "08686620",
                '8' => "145463615010010314 1405071858676554",
                '9' => "001050616758180705145464",
                'A' or 'А' => "00284860 1353",
                'B' or 'В' => "00085867655404 546361501000",
                'C' or 'С' => "6758180701105061",
                'D' => "00084867614000",
                'E' or 'Е' => "68080060 0444",
                'F' => "000868 0444",
                'G' => "675818070110606434",
                'H' or 'Н' => "0008 0464 6068",
                'I' => "0868 3830 0060",
                'J' => "28686150100102",
                'K' or 'К' => "0008 0468 2460",
                'L' => "080060",
                'M' or 'М' => "0008346860",
                'N' => "00086068",
                'O' or 'О' => "105061675818070110",
                'P' or 'Р' => "00085867655404",
                'Q' => "105061675818070110 3360",
                'R' => "00085867655404 3460",
                'S' => "675818070514546361501001",
                'T' or 'Т' => "0868 3830",
                'U' => "080110506168",
                'V' => "083068",
                'W' => "0810345068",
                'X' or 'Х' => "0068 0860",
                'Y' => "083430 3468",
                'Z' => "08680060",
                'Б' => "6808005061635404",
                'Г' => "000868",
                'Д' => "00026260 12285852",
                'Ё' => "66060060 0343 18 58",
                'Ж' => "3830 083460 003468",
                'И' => "08006860",
                'Й' => "06006660 18284858",
                'Л' => "0011286860",
                'П' => "00086860",
                'У' => "0833 103368",
                'Ф' => "3830 120306175766635212",
                'Ц' => "08015158 516160",
                'Ч' => "08051464 6860",
                'Ш' => "08006068 3038",
                'Щ' => "08015158 3831 516160",
                'Ъ' => "0818105061635414",
                'Ы' => "08003041433404 6068",
                'Ь' => "08005061635404",
                'Э' => "0718586761501001 2464",
                'Ю' => "0008 0424 302127385867615030",
                'Я' => "60681807051464 0034",
                '-' => "1454",
                _ => ""
            };

            private static void Stencil(Press m, string text, float cx, float cy, float width,
                float height, int tint)
            {
                if (text.Length == 0) return;
                float size = Mathf.Min(width / (9 * text.Length - 1), height / 9.5f);
                float offset = cx - (text.Length - 1) * 4.5f * size;
                foreach (char c in text)
                {
                    var path = Paths(c);
                    bool join = false;
                    Vector2 previous = default;
                    for (int k = 0; k < path.Length;)
                    {
                        if (path[k] == ' ')
                        {
                            join = false;
                            k++;
                            continue;
                        }
                        var point = P(offset + (path[k] - '3') * size, cy + (path[k + 1] - '4') * size);
                        k += 2;
                        if (join && previous != point)
                        {
                            float thick = 1.285f * size;
                            var delta = point - previous;
                            // Bridges across long rails hold a real stencil together.
                            if (delta.sqrMagnitude > 6.6f * 6.6f * size * size)
                            {
                                m.Bar(previous, previous + delta * .46f, thick, 2.54f, tint);
                                m.Bar(previous + delta * .54f, point, thick, 2.54f, tint);
                            }
                            else m.Bar(previous, point, thick, 2.54f, tint);
                        }
                        m.Disk(point.x, point.y, size * .637f, 2.541f, tint, 8);
                        previous = point;
                        join = true;
                    }
                    offset += 9 * size;
                }
            }
        }
    }
}
