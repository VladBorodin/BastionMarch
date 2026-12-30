using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class ConvoyGear
        {
            private static SpriteRenderer Mist(Transform parent, string label, Sprite sprite, Material material)
            {
                var node = new GameObject(label, typeof(SpriteRenderer));
                node.transform.SetParent(parent, false);
                var view = node.GetComponent<SpriteRenderer>();
                view.sharedMaterial = material;
                view.sprite = sprite;
                view.sortingOrder = 2;
                return view;
            }

            // The broad arcs follow the pole shoes. There is no exhaust cone
            // under the vehicle. The soft footprint is a separate dust mask.
            private static Sprite SoftSprite(bool field)
            {
                const int width = 128, height = 80;
                var pixels = new Color32[width * height];
                for (int j = 0; j < height; j++)
                for (int i = 0; i < width; i++)
                {
                    float x = 2 * (i + .5f) / width - 1, y = 2 * (j + .5f) / height - 1;
                    float a;
                    if (field)
                    {
                        float edges = Mathf.SmoothStep(1, 0, Mathf.Abs(x));
                        float arch = y + .44f * (1 - x * x);
                        float halo = .59f * Mathf.Exp(-8 * (arch - .98f) * (arch - .98f));
                        float contour = Mathf.Exp(-232 * arch * arch) +
                            .83f * Mathf.Exp(-238 * (arch - .322f) * (arch - .322f));
                        a = (halo + contour + .13f) * Mathf.Sqrt(edges) * Mathf.Clamp01(4 * (1 - y * y));
                    }
                    else
                    {
                        float cloud = Mathf.PerlinNoise(x * 2.24f + 3, y * 1.37f + 3);
                        float falloff = Mathf.Clamp01(1 - x * x - y * y);
                        a = Mathf.SmoothStep(0, 1, falloff + .91f * cloud - .354f) * falloff;
                    }
                    pixels[j * width + i] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(a)));
                }

                var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
                {
                    name = field ? "Convoy flux" : "Convoy gravel",
                    hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp
                };
                texture.SetPixels32(pixels);
                texture.Apply(true, true);
                var sprite = Sprite.Create(texture, new Rect(0, 0, width, height),
                    new Vector2(.5f, .5f), width, 0, SpriteMeshType.FullRect);
                sprite.name = texture.name;
                sprite.hideFlags = HideFlags.DontSave;
                return sprite;
            }

            private static void ReleaseSprite(Sprite sprite)
            {
                if (sprite == null) return;
                var texture = sprite.texture;
                if (Application.isPlaying)
                {
                    Object.Destroy(sprite);
                    Object.Destroy(texture);
                }
                else
                {
                    Object.DestroyImmediate(sprite);
                    Object.DestroyImmediate(texture);
                }
            }

            private sealed class Dust : IDisposable
            {
                private struct Puff
                {
                    internal SpriteRenderer View;
                    internal float Age, Mass, Drift, X;
                }

                private readonly Sprite _mask;
                private readonly Puff[] _puffs = new Puff[32];
                private readonly List<(float rear, float front, float density)> _sources = new();
                private int _next;
                private float _travel;

                internal Dust(Transform body, Material sprites)
                {
                    var cloud = new GameObject("Convoy dust").transform;
                    cloud.SetParent(body, false);
                    _mask = SoftSprite(false);
                    for (int i = 0; i < _puffs.Length; i++)
                    {
                        var view = Mist(cloud, "Gravel " + i, _mask, sprites);
                        view.enabled = false;
                        _puffs[i] = new Puff { View = view, Age = 1 };
                    }
                }

                internal void Trail(float rear, float front, float density) => _sources.Add((rear, front, density));

                internal void Sample(float advance, Func<float, float> ground, float speed, float dt)
                {
                    if (dt <= 0)
                    {
                        // Selecting another road rewinds the hull without a
                        // passage of time. Leave no dust from the old surface.
                        if (advance != 0)
                        {
                            _travel = _next = 0;
                            for (int i = 0; i < _puffs.Length; i++)
                            {
                                _puffs[i].Age = 1;
                                _puffs[i].View.enabled = false;
                            }
                        }
                        return;
                    }
                    for (int i = 0; i < _puffs.Length; i++)
                    {
                        ref var p = ref _puffs[i];
                        if (p.Age >= 1) continue;
                        p.Age += dt * (1.21f + .07f * (i % 5));
                        if (p.Age >= 1)
                        {
                            p.View.enabled = false;
                            continue;
                        }
                        p.X += p.Drift * dt - advance;
                        Paint(ref p, ground(p.X), i);
                    }
                    if (_sources.Count == 0 || Mathf.Abs(speed) < .17f) return;
                    _travel += Mathf.Abs(advance);
                    if (_travel < .798f) return;
                    _travel %= .798f;
                    float strength = Mathf.Min(1, .17f + Mathf.Abs(speed) * .14f);
                    foreach (var source in _sources)
                    {
                        float x = speed > 0 ? source.rear : source.front;
                        Spawn(x, ground(x), speed, source.density * strength);
                    }
                }

                internal void Touch(Vector2 foot, float speed)
                {
                    if (Mathf.Abs(speed) < .12f) return;
                    Spawn(foot.x, foot.y, speed, .82f);
                }

                private void Spawn(float x, float y, float speed, float weight)
                {
                    ref var p = ref _puffs[_next];
                    p.X = x;
                    p.Age = 0;
                    p.Mass = weight;
                    p.Drift = -.115f * speed + .33f * Mathf.Sin(_next * 17f);
                    p.View.enabled = true;
                    Paint(ref p, y, _next);
                    _next = (_next + 1) % _puffs.Length;
                }

                private static void Paint(ref Puff p, float ground, int i)
                {
                    float t = p.Age, scale = .94f + 2.31f * t;
                    float rise = t * (.30f + .061f * (i % 5));
                    p.View.transform.localPosition = new Vector3(p.X, ground + .089f + rise, -2.276f);
                    p.View.transform.localScale = new Vector3(scale, scale * (.61f + .141f * t), 1);
                    p.View.transform.localRotation = Quaternion.AngleAxis((i % 3 - 1) * (7 + 16 * t), Vector3.forward);
                    p.View.color = new Color(.778f, .654f, .469f, .473f * p.Mass * (1 - t) * (1 - t));
                }

                public void Dispose() => ReleaseSprite(_mask);
            }
        }
    }
}
