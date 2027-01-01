using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        // A side projection made once when assembling the model. The same
        // closed solids supply the relief of the side plates and the small
        // articulated sprites. No extra camera, GPU readback or saved import.
        private sealed partial class Press
        {
            private void Project(int w, int h, int ppm, Vector2 origin, byte[] depth, Color32[] color = null)
            {
                Vector3 Pixel(int i)
                {
                    Vector3 v = _xyz[i];
                    return new Vector3((v.x - origin.x) * ppm - .5f, (v.y - origin.y) * ppm - .5f, -v.z * 64);
                }

                for (int k = 0; k < _indices.Count; k += 3)
                {
                    int i = _indices[k], j = _indices[k + 1], l = _indices[k + 2];
                    var a = Pixel(i);
                    var b = Pixel(j);
                    var c = Pixel(l);
                    var u = b - a;
                    var v = c - a;
                    float det = u.x * v.y - u.y * v.x;
                    if (Mathf.Abs(det) < .00001f) continue;
                    int x0 = Math.Max(0, Mathf.CeilToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
                    int x1 = Math.Min(w - 1, Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
                    int y0 = Math.Max(0, Mathf.CeilToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
                    int y1 = Math.Min(h - 1, Mathf.FloorToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
                    float scale = 1 / det;
                    Color32 tint = default;
                    if (color != null)
                    {
                        var n = (_normals[i] + _normals[j] + _normals[l]).normalized;
                        float facing = Mathf.Clamp01(n.x * .34f + n.y * .76f - n.z * .56f);
                        Color baseColor = _tints[i];
                        baseColor *= .49f + .86f * facing;
                        baseColor += new Color(.13f, .111f, .082f) * Mathf.SmoothStep(0, 1, (facing - .8f) * 5);
                        baseColor.a = 1;
                        tint = baseColor;
                    }
                    for (int y = y0; y <= y1; y++)
                    {
                        float row = y - a.y;
                        for (int x = x0; x <= x1; x++)
                        {
                            float s = ((x - a.x) * v.y - row * v.x) * scale;
                            float t = (row * u.x - (x - a.x) * u.y) * scale;
                            if (s < -.0001f || t < -.0001f || s + t > 1.0001f) continue;
                            int p = y * w + x;
                            int d = (int)(a.z + u.z * s + v.z * t + .5f);
                            if (d <= 0 || depth[p] > d) continue;
                            depth[p] = (byte)Math.Min(255, d);
                            if (color != null) color[p] = tint;
                        }
                    }
                }
            }

            internal static Texture2D Relief(float width, float height, Press face, Press belt)
            {
                const int ppm = 32;
                int w = Mathf.CeilToInt(width * ppm);
                int h = Mathf.CeilToInt(height * ppm);
                var depth = new byte[w * h];
                face.Project(w, h, ppm, default, depth);
                belt.Project(w, h, ppm, default, depth);
                // Integrate neighbouring depths for broad penumbrae. The
                // base level still supplies the exact silhouette at 32 px/m.
                var map = new Texture2D(w, h, TextureFormat.R8, true, true)
                {
                    hideFlags = HideFlags.DontSave, name = "Operation side relief",
                    wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear
                };
                map.SetPixelData(depth, 0);
                map.Apply(true, true);
                return map;
            }

            internal Transform Print(Transform parent, string name, ReconSheet sheet)
            {
                const int ppm = 96;
                var bounds = new Bounds(_xyz[0], Vector3.zero);
                foreach (var p in _xyz) bounds.Encapsulate(p);
                int w = Mathf.CeilToInt(bounds.size.x * ppm) + 6;
                int h = Mathf.CeilToInt(bounds.size.y * ppm) + 6;
                Vector2 min = (Vector2)bounds.min - Vector2.one * (3f / ppm);
                var colors = new Color32[w * h];
                Project(w, h, ppm, min, new byte[colors.Length], colors);
                return sheet.Place(parent, name, w, h, colors, ppm, min, -bounds.min.z);
            }
        }

        // All moving parts share one texture. A centred sprite sits under
        // a separate joint, so the axle, aerial and sight keep their pivots.
        internal sealed class ReconSheet : IDisposable
        {
            private readonly Texture2D _page;
            private readonly Material _material;
            private readonly List<Sprite> _parts = new();
            private int _x, _y, _line;

            internal Material Finish => _material;

            internal ReconSheet(Material sprites, int width = 512)
            {
                _material = sprites;
                _page = new Texture2D(width, 512, TextureFormat.RGBA32, true)
                {
                    name = "Operation reconnaissance", hideFlags = HideFlags.DontSave,
                    wrapMode = TextureWrapMode.Clamp
                };
                _page.SetPixels32(new Color32[_page.width * _page.height]);
            }

            internal Transform Place(Transform parent, string name, int w, int h, Color32[] pixels,
                int ppm, Vector2 min, float depth)
            {
                if (_x + w > _page.width)
                {
                    _x = 0;
                    _y += _line + 4;
                    _line = 0;
                }
                if (_y + h > _page.height || w > _page.width)
                    throw new InvalidOperationException("Reconnaissance sheet full at " + name);
                // Extend the edge colour into transparent texels. Bilinear
                // filtering and the first mip otherwise introduce a dark fringe.
                for (int j = 1; j < h - 1; j++)
                for (int i = 1; i < w - 1; i++)
                {
                    int k = j * w + i;
                    if (pixels[k].a != 0)
                    {
                        // Bake enamel grain in the sprite's own axes.
                        if (w >= 74 && h >= 38)
                        {
                            float amount = Mathf.PerlinNoise(i * .164f, j * .327f);
                            float grain = Mathf.PerlinNoise(i * 1.14f, j * .861f);
                            Color paint = pixels[k];
                            paint *= .878f + .129f * amount + .117f * grain;
                            paint.a = 1;
                            pixels[k] = paint;
                        }
                        continue;
                    }
                    Color32 c = pixels[k - 1];
                    if (c.a == 0) c = pixels[k + 1];
                    if (c.a == 0) c = pixels[k - w];
                    if (c.a == 0) c = pixels[k + w];
                    if (c.a == 0) continue;
                    c.a = 0;
                    pixels[k] = c;
                }
                _page.SetPixels32(_x, _y, w, h, pixels);
                var rect = new Rect(_x, _y, w, h);
                _x += w + 4;
                _line = Math.Max(_line, h);
                var sprite = Sprite.Create(_page, rect, Vector2.one * .5f, ppm, 0, SpriteMeshType.FullRect);
                sprite.name = name;
                sprite.hideFlags = HideFlags.DontSave;
                _parts.Add(sprite);
                var pivot = LongGunEffects.Node(parent, name);
                var plane = LongGunEffects.Node(pivot, "Operation scout print");
                var centre = min + rect.size * (.5f / ppm);
                plane.localPosition = new Vector3(centre.x, centre.y, -depth);
                var renderer = plane.gameObject.AddComponent<SpriteRenderer>();
                renderer.sprite = sprite;
                renderer.sharedMaterial = _material;
                return pivot;
            }

            internal void Seal() => _page.Apply(true, true);

            public void Dispose()
            {
                foreach (var part in _parts) Release(part);
                _parts.Clear();
                Release(_page);
            }

            private static void Release(Object item)
            {
                if (!item) return;
                if (Application.isPlaying) Object.Destroy(item);
                else Object.DestroyImmediate(item);
            }
        }
    }
}
