using System;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationModel
    {
        // Cold metal and the emissive lip share the exact same irregular
        // rim. The hole remains after its incandescent edge disappears.
        private sealed class Decals : IDisposable
        {
            private const int Tile = 96;
            private const int Variants = 3;
            private const int Marks = (int)OpMark.Patch + 1;
            private readonly Texture2D _texture;
            private readonly Sprite[] _cells = new Sprite[Marks * Variants * 4];

            internal Decals()
            {
                const int width = Marks * Tile, height = Variants * Tile * 2;
                var pixels = new Color32[width * height];
                for (int variation = 0; variation < Variants; variation++)
                for (int mark = 0; mark < Marks; mark++)
                {
                    int corner = variation * 2 * Tile * width + mark * Tile;
                    for (int y = 0; y < Tile; y++)
                    for (int x = 0; x < Tile; x++)
                    {
                        int n = corner + y * width + x;
                        Etch((OpMark)mark, variation, x, y, out pixels[n], out pixels[n + Tile * width]);
                    }
                }
                _texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
                {
                    name = "Operation steel fractures", wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave
                };
                _texture.SetPixels32(pixels);
                _texture.Apply(true, true);
                for (int i = 0; i < _cells.Length; i++)
                {
                    int mark = i / 4 % Marks;
                    int variation = i / (4 * Marks);
                    var rect = new Rect(mark * Tile, (variation * 2 + i % 2) * Tile,
                        Tile, i % 4 >= 2 ? Tile * .6875f : Tile);
                    var sprite = Sprite.Create(_texture, rect, new Vector2(.5f, .5f),
                        Tile, 0, SpriteMeshType.FullRect);
                    sprite.hideFlags = HideFlags.DontSave;
                    _cells[i] = sprite;
                }
            }

            internal Sprite Plate(OpMark mark, int id, bool surface, bool heat = false) =>
                _cells[4 * ((int)mark + id % Variants * Marks) + (surface ? 2 : 0) + (heat ? 1 : 0)];

            private static void Etch(OpMark mark, int seed, int u, int v, out Color32 paint, out Color32 glow)
            {
                float x = 2 * (u + .5f) / Tile - 1, y = 2 * (v + .5f) / Tile - 1;
                float angle = Mathf.Atan2(y, x);
                float r = Mathf.Sqrt(x * x + y * y);
                float grain = Mathf.Repeat(Mathf.Sin(21.316f * u + 72.81f * v + seed * 2.82f) * 1424, 1);
                float crust = Mathf.Sin(7 * angle + 1.22f * seed) + .58f * Mathf.Cos(12 * angle - seed);
                float tear = Mathf.Sin(17 * angle + seed + .877f * crust);
                float edge = r + .044f * crust + .048f * grain + .023f * tear;
                // Laser burns follow the surface tangent. A dark glassy
                // centre is bordered by oxide, fused beads and slag, without
                // the radial tears of a kinetic penetration.
                float ripple = 0;
                if (mark == OpMark.Melt)
                {
                    ripple = Mathf.PerlinNoise(3 + x * 6 + seed, 7 + y * 4);
                    float bead = Mathf.PerlinNoise(17 + x * 13, 9 + y * 16 + seed);
                    float path = y - x * (.135f - seed * .11f) + .049f * Mathf.Sin(8 * x + seed);
                    edge = Mathf.Sqrt(x * x * .73f + path * path * 1.53f)
                        + .144f * (ripple - .5f) + .103f * (bead - .47f) + .064f * (grain - .5f);
                }
                float shine = Mathf.Clamp01(.61f * x - .739f * y + .311f + grain * .37f);
                float opacity = Mathf.Clamp01((.89f - edge) * 2.1f) * (.64f + grain * .35f);
                float light = 0;
                int color = 0x221f1c;
                switch (mark)
                {
                    case OpMark.Patch:
                    {
                        float a = Mathf.Abs(x), b = Mathf.Abs(y + .211f);
                        float border = Mathf.Max(Mathf.Max(a - .773f, b - .501f), a + b - 1.131f);
                        if (border < 0)
                        {
                            opacity = 1;
                            color = border > -.047f ? 0x25231e : border > -.086f ?
                                (y > -.223f ? 0xdbb87c : 0x443825) : 0x6a6856;
                            if (a < .479f && b < .289f)
                                color = Mathf.Repeat(x + .61f * y, .339f) < .186f ? 0xc08237 : 0x3c382c;
                            float dx = a - .583f, dy = b - .336f;
                            float bolt = dx * dx + dy * dy;
                            if (bolt < .0059f) color = bolt > .003f ? 0x1e2221 : 0xbfb594;
                        }
                        break;
                    }
                    case OpMark.Ricochet:
                    case OpMark.Scratch:
                    {
                        float path = Mathf.Abs(y - x * .153f + .022f * crust + .044f * grain);
                        float run = Mathf.Max(0, .87f - Mathf.Abs(x));
                        float groove = path / Mathf.Max(.021f, run);
                        opacity = Mathf.Clamp01((.491f - groove) * 8) * Mathf.Clamp01(run * 12);
                        color = groove < .081f ? 0xb7b19a : groove < .188f ?
                            0x443a34 : y > 0 ? 0x7d7e71 : 0x302a23;
                        if (mark == OpMark.Ricochet && Mathf.Abs(x - .46f) + path < .31f)
                        {
                            opacity = 1;
                            color = y < -.051f ? 0xdec493 : 0x554331;
                        }
                        light = Mathf.Clamp01((.24f - groove) * 6);
                        break;
                    }
                    case OpMark.Dent:
                    case OpMark.Spall:
                    case OpMark.Blast:
                        if (edge < .579f || r < .813f && tear > .76f)
                        {
                            bool splash = mark != OpMark.Dent;
                            opacity = 1;
                            color = edge > .412f ?
                                (shine > .648f ? 0xc0ad87 : 0x574839) :
                                splash && edge < .32f ? 0x151719 : shine > .419f ? 0x766354 : 0x292925;
                            light = Mathf.Clamp01(1 - 4.77f * Mathf.Abs(edge - .376f));
                        }
                        break;
                    default:
                    {
                        bool hole = mark == OpMark.Hole;
                        bool melt = mark == OpMark.Melt;
                        if (edge < .663f || grain + edge < 1.07f && r < .889f)
                        {
                            opacity = Mathf.Clamp01((1 - edge) * 2.7f);
                            color = edge > .529f ? 0x292827 : edge > .437f ?
                                (shine > .534f ? 0x674936 : 0x403332) :
                                melt ? 0x643a28 : 0x221e1b;
                        }
                        // Torn plies have a wider soot print than the actual
                        // aperture. Keep the centre black when the glow dies.
                        if (hole && edge < .839f)
                        {
                            opacity = Mathf.Max(opacity, .777f + .167f * grain);
                            color = edge > .697f ? 0x3c3029 : 0x1b1715;
                            if (tear > .736f && edge < .729f)
                                color = shine > .457f ? 0xdbac71 : 0x8f4e2f;
                        }
                        if (hole && (edge < .484f || tear > .757f && r < .57f))
                        {
                            opacity = 1;
                            color = edge < .336f ? 0x06080a : shine > .473f ? 0xedd1a1 : 0x9b5938;
                        }
                        // Temper colours survive cooling. The cut is dark at
                        // its centre, with a bright, uneven fused rim. Use the
                        // same edge for the emissive pass as for the cold pit.
                        if (melt && edge < .714f)
                        {
                            float pool = edge + .017f * (ripple - .45f);
                            opacity = Mathf.Max(opacity, .74f + .23f * grain);
                            color = pool > .642f ? 0x322c25 : pool > .534f ? 0x343338 :
                                pool > .443f ? 0x47343a : pool > .386f ? 0x9c6544 :
                                pool > .289f ? (shine + grain * .3f > .573f ? 0xe7be82 : 0x80472b) :
                                pool > .231f ? 0x492c21 : 0x120f0f;
                            float lip = Mathf.Clamp01(1 - 9.3f * Mathf.Abs(pool - .343f));
                            light = lip * (.59f + .41f * grain) + Mathf.Clamp01(1 - 4.77f * pool) * .22f;
                            if (grain > .882f && ripple > .5f && pool > .394f && pool < .553f)
                            {
                                color = 0xbd8052;
                                light = grain * .84f;
                            }
                        }
                        if (!melt)
                            light = hole ? Mathf.Clamp01(1 - 8.144f * Mathf.Abs(edge - .391f)) :
                                Mathf.Clamp01(1.08f - 1.851f * edge + .332f * grain);
                        break;
                    }
                }
                float fade = Mathf.Clamp01((.971f - r) * 14);
                paint = ShowcaseBatch.Paint(color);
                paint.a = (byte)(255 * opacity * fade);
                glow = new Color32(255, 255, 255, (byte)(255 * light * opacity * fade));
            }

            public void Dispose()
            {
                foreach (var sprite in _cells) Release(sprite);
                Release(_texture);
            }
        }
    }
}
