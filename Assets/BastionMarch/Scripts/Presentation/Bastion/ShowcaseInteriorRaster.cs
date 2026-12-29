using System;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        // Intentionally low-resolution side elevations. Recipes are drawn from the
        // top left. The texture rows are inverted here, never in the deck layout.
        private sealed partial class Art
        {
            internal const int PixelsPerUnit = 80;
            internal const int DeckHeight = 2 * PixelsPerUnit;
            internal readonly int Width, Height;
            private readonly bool _powered;
            private readonly Color32[] _pixels;

            private const int Ink = 0x14191c;
            private const int Iron = 0x43494b;
            private const int Nickel = 0x99978a;
            private const int Copper = 0xbd7450;
            private const int Brass = 0xd3a354;
            private const int Enamel = 0x687564;
            private const int Cream = 0xf2deb3;
            private const int WorkLight = 0xffc971;
            private const int Mint = 0x92e4c9;

            internal Art(int cells, bool powered) : this(cells * PixelsPerUnit * 3, DeckHeight, powered) { }

            internal Art(int width, int height, bool powered)
            {
                Width = width;
                Height = height;
                _powered = powered;
                _pixels = new Color32[Width * Height];
            }

            // RGB values in artist space. Signed offsets describe the same
            // key light on a variety of painted or exposed metal surfaces.
            private static int Tint(int c, int shift) =>
                (Math.Clamp((c >> 16) + shift, 0, 255) << 16) |
                (Math.Clamp(((c >> 8) & 255) + shift, 0, 255) << 8) |
                Math.Clamp((c & 255) + shift, 0, 255);

            private static Color32 Paint(int c, int alpha) =>
                new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)alpha);

            private void Dot(int x, int y, int c, int alpha = 255)
            {
                if ((uint)x >= Width || (uint)y >= Height || alpha <= 0)
                    return;
                int index = (Height - 1 - y) * Width + x;
                var src = Paint(c, alpha);
                var dst = _pixels[index];
                if (alpha >= 255 || dst.a == 0)
                {
                    _pixels[index] = src;
                    return;
                }

                // Store straight alpha for Sprite-Unlit-Default.
                int back = (dst.a * (255 - alpha) + 127) / 255;
                int a = alpha + back;
                _pixels[index] = new Color32((byte)((src.r * alpha + dst.r * back) / a),
                    (byte)((src.g * alpha + dst.g * back) / a),
                    (byte)((src.b * alpha + dst.b * back) / a), (byte)a);
            }

            private void Rect(int x, int y, int w, int h, int c, int alpha = 255)
            {
                for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                    Dot(x + i, y + j, c, alpha);
            }

            private void Line(int x, int y, int endX, int endY, int c, int size = 1)
            {
                int dx = endX - x;
                int dy = endY - y;
                int steps = Math.Max(1, Math.Max(Math.Abs(dx), Math.Abs(dy)));
                for (int i = 0; i <= steps; i++)
                    Rect(x + dx * i / steps - size / 2, y + dy * i / steps - size / 2, size, size, c);
            }

            private void Ellipse(int x, int y, int rx, int ry, int c)
            {
                for (int j = -ry; j <= ry; j++)
                {
                    int span = (int)Math.Round(rx * Math.Sqrt(1.0 - j * j / (double)(ry * ry)));
                    Rect(x - span, y + j, span * 2 + 1, 1, c);
                }
            }

            private void Disc(int x, int y, int r, int c) => Ellipse(x, y, r, r, c);

            // Wall pools and broad contact shadows use the same smooth falloff.
            private void Pool(int x, int y, int rx, int ry, int c, int alpha)
            {
                for (int j = Math.Max(-ry, -y); j <= ry && y + j < Height; j++)
                for (int i = Math.Max(-rx, -x); i <= rx && x + i < Width; i++)
                {
                    float d = 1f - (float)(i * i) / (rx * rx) - (float)(j * j) / (ry * ry);
                    if (d > 0f)
                        Dot(x + i, y + j, c, (int)(alpha * d * d));
                }
            }

            private void Light(int x, int y, int rx, int ry, int c, int alpha)
            {
                if (_powered)
                    Pool(x, y, rx, ry, c, alpha);
            }

            private void Lamp(int x, int y, int width, int c)
            {
                Rect(x - 2, y - 2, width + 4, 7, Ink);
                Rect(x, y, width, 3, _powered ? c : 0x504b3f);
                if (!_powered)
                    return;
                Rect(x, y + 1, width, 1, Tint(c, 68));
                Pool(x + width / 2, y + 1, width + 8, 11, c, 66);
            }

            // Chipped rolled-steel plate, including the cast lip and lower return.
            private void Plate(int x, int y, int w, int h, int c, int cut = 2)
            {
                for (int j = 0; j < h; j++)
                {
                    int inset = Math.Max(0, cut - Math.Min(j, h - j - 1));
                    int run = w - 2 * inset;
                    int shade = j == 1 ? 69 : j == h - 2 ? -40 : 14 - 34 * j / h;
                    Rect(x + inset, y + j, run, 1, Ink);
                    if (j == 0 || j == h - 1)
                        continue;
                    Rect(x + inset + 1, y + j, run - 2, 1, Tint(c, shade));
                    Dot(x + inset + 1, y + j, Tint(c, 42));
                    Dot(x + w - inset - 2, y + j, Tint(c, -36));
                }
                if (w >= 30 && h >= 10)
                {
                    Rect(x + cut + 2, y + 2, w / 4, 1, Cream, 82);
                    Rect(x + w * 2 / 3, y + 1, 3, 1, c);
                    Line(x + cut + 4, y + 3, x + cut + 2, y + 6, Tint(c, 23));
                }
            }

            private void Bolt(int x, int y)
            {
                Disc(x, y, 2, Ink);
                Rect(x - 1, y - 1, 3, 2, Nickel);
                Dot(x - 1, y - 1, Cream);
            }

            private void MotorCase(int x, int y, int w, int h, int c)
            {
                Plate(x, y, w, h, c, 5);
                Bolt(x + 5, y + 5);
                Bolt(x + w - 6, y + 5);
                Bolt(x + 5, y + h - 6);
                Bolt(x + w - 6, y + h - 6);
            }

            private void Tube(int x, int y, int w, int h, int c, bool vertical = false)
            {
                int diameter = vertical ? w : h;
                for (int i = 0; i < diameter; i++)
                {
                    float t = i / (float)diameter;
                    int shade = t < 0.3f ? (int)(t * 210) - 17 : 57 - (int)(t * 124);
                    if (i == diameter / 4)
                        shade += 34;
                    int paint = i == 0 || i == diameter - 1 ? Ink : Tint(c, shade);
                    if (vertical)
                        Rect(x + i, y, 1, h, paint);
                    else
                        Rect(x, y + i, w, 1, paint);
                }
            }

            private void Cable(int x, int y, int endX, int endY, int sag, int c, int size = 3)
            {
                int steps = Math.Max(Math.Abs(endX - x), Math.Abs(endY - y)) + Math.Abs(sag) * 2 + 1;
                for (int layer = 0; layer < 2; layer++)
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    int px = x + (int)Math.Round((endX - x) * t);
                    int py = y + (int)Math.Round((endY - y) * t + 4 * sag * t * (1f - t));
                    if (layer == 0)
                        Rect(px - size / 2, py - size / 2, size, size, Ink);
                    else
                        Dot(px, py - (size - 3) / 2, c);
                }
            }

            private void Meter(int x, int y, int radius)
            {
                Disc(x, y, radius + 1, Ink);
                Disc(x, y - 1, radius - 1, Nickel);
                Disc(x, y, radius - 2, Ink);
                Disc(x, y, radius - 3, _powered ? Cream : 0x948978);
                int r = radius - 4;
                Line(x, y + 1, x + (_powered ? r / 2 : -r), y - (_powered ? r : 0), 0x99351f);
                Rect(x - 1, y, 2, 2, Ink);
            }

            private void Louvers(int x, int y, int width, int rows)
            {
                Rect(x - 1, y - 1, width + 2, rows * 4 + 2, Ink);
                for (int i = 0; i < rows; i++)
                {
                    Rect(x, y + i * 4, width, 1, Nickel);
                    Rect(x, y + i * 4 + 1, width, 1, Iron);
                }
            }

            private void Chevrons(int x, int y, int count)
            {
                Rect(x, y, count * 10 + 3, 8, Ink);
                for (int i = 0; i < count; i++)
                for (int j = 0; j < 6; j++)
                    Rect(x + i * 10 + 6 - j, y + j + 1, 5, 1, j == 0 ? Cream : Brass);
            }

            internal Color32[] Finish()
            {
                // Grain is coordinate-locked. Generating a sprite consumes no RNG.
                for (int i = 0; i < _pixels.Length; i++)
                {
                    var p = _pixels[i];
                    if (p.a != 255)
                        continue;
                    uint hash = unchecked((uint)i * 2654435761u);
                    hash ^= hash >> 15;
                    int delta = (int)((hash >> 3) & 15u) - 7;
                    if ((hash & 255u) == 1 && p.r > 60)
                        delta += 22;
                    _pixels[i] = Paint(Tint((p.r << 16) + (p.g << 8) + p.b, delta), 255);
                }
                return _pixels;
            }
        }
    }
}
