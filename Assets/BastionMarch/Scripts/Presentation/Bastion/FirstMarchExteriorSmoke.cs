using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class FirstMarchExterior
    {
        // Scene-owned vapour and headlight. No ParticleSystem clock, simulation
        // RNG or new sprites on a tick. The two stacks breathe out of phase.
        private sealed class Exhaust : IDisposable
        {
            private const int PerPipe = 18;
            private const float Life = 2.45f;
            private readonly SpriteRenderer[] _clouds;
            private readonly Sprite _smoke, _beam;
            private readonly GameObject _headlamp;
            private readonly float[] _age;
            private float _next;
            private int _slot;

            internal Exhaust(Transform body, Transform cover, Material sprites, bool generator)
            {
                _beam = Paint(true);
                var light = Emitter(cover, "March headlight", _beam, sprites);
                light.transform.localPosition = new Vector3(44.78f, 2.89f, -3.08f);
                light.transform.localRotation = Quaternion.AngleAxis(-12f, Vector3.forward);
                light.transform.localScale = new Vector3(8.7f, 3.4f, 1);
                light.color = new Color(1f, .83f, .48f, .22f);
                _headlamp = light.gameObject;

                if (!generator) return;
                _smoke = Paint(false);
                var plume = new GameObject("March smoke").transform;
                plume.SetParent(body, false);
                _clouds = new SpriteRenderer[PerPipe * 2];
                _age = new float[_clouds.Length];
                for (int i = 0; i < _clouds.Length; i++)
                {
                    _clouds[i] = Emitter(plume, "Exhaust " + i, _smoke, sprites);
                    _clouds[i].enabled = false;
                    _age[i] = Life;
                }
            }

            private static SpriteRenderer Emitter(Transform parent, string name, Sprite sprite, Material material)
            {
                var node = new GameObject(name, typeof(SpriteRenderer));
                node.transform.SetParent(parent, false);
                var renderer = node.GetComponent<SpriteRenderer>();
                renderer.sharedMaterial = material;
                renderer.sprite = sprite;
                renderer.sortingOrder = 2;
                return renderer;
            }

            private static Sprite Paint(bool cone)
            {
                const int size = 96;
                var pixels = new Color32[size * size];
                for (int j = 0; j < size; j++)
                for (int i = 0; i < size; i++)
                {
                    float u = (i + .5f) / size, v = (j + .5f) / size;
                    float x = 2 * u - 1, y = 2 * v - 1;
                    float a;
                    if (cone)
                    {
                        float spread = .111f + .88f * u;
                        a = (1 - u) * Mathf.SmoothStep(1, 0, Mathf.Abs(y) / spread);
                    }
                    else
                    {
                        float billow = Mathf.PerlinNoise(u * 3.7f, v * 3.7f) * .78f
                                     + Mathf.PerlinNoise(u * 11.3f, v * 11.3f) * .22f;
                        float falloff = Mathf.Clamp01(1 - x * x - y * y);
                        a = falloff * Mathf.SmoothStep(0, 1, falloff + .91f * billow - .34f);
                    }
                    pixels[j * size + i] = new Color32(255, 255, 255, (byte)(255 * a));
                }

                var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
                {
                    name = cone ? "March light cone" : "March exhaust",
                    hideFlags = HideFlags.DontSave,
                    wrapMode = TextureWrapMode.Clamp
                };
                texture.SetPixels32(pixels);
                texture.Apply(true, true);
                var sprite = Sprite.Create(texture, new Rect(0, 0, size, size),
                    new Vector2(cone ? 0f : .5f, .5f), size, 0, SpriteMeshType.FullRect);
                sprite.name = texture.name;
                sprite.hideFlags = HideFlags.DontSave;
                return sprite;
            }

            internal void Sample(float advance, bool powered, float speed, float dt, bool lamp)
            {
                if (_headlamp.activeSelf != lamp) _headlamp.SetActive(lamp);
                if (_clouds == null) return;
                if (dt <= 0)
                {
                    if (advance != 0)
                    {
                        _next = _slot = 0;
                        for (int i = 0; i < _clouds.Length; i++)
                        {
                            _age[i] = Life;
                            _clouds[i].enabled = false;
                        }
                    }
                    return;
                }

                float load = Mathf.Clamp01(Mathf.Abs(speed) / 5f);
                for (int i = 0; i < _clouds.Length; i++)
                {
                    if (_age[i] < Life) Drift(i, dt, advance, load);
                }

                if (!powered) return;
                // Preserve fractional birth times across slow frames. Only
                // the last lifetime of emissions can be visible after a seek.
                _next -= Mathf.Min(dt, Life);
                while (_next < 0)
                {
                    int pipe = _slot % 2;
                    var fresh = _clouds[_slot];
                    _age[_slot] = 0;
                    fresh.transform.localPosition = new Vector3(ShowcaseExterior.MarchChimneyX + pipe * 1.04f,
                        ShowcaseExterior.MarchChimneyY - pipe * .23f, -.61f);
                    fresh.enabled = true;
                    Drift(_slot, -_next, advance * (-_next / dt), load);
                    _slot = (_slot + 1) % _clouds.Length;
                    _next += Life / _clouds.Length;
                }
            }

            private void Drift(int i, float dt, float advance, float load)
            {
                var puff = _clouds[i];
                float t = (_age[i] += dt) / Life;
                if (t >= 1)
                {
                    puff.enabled = false;
                    return;
                }

                // Leave the cloud behind as the hull advances. A weak
                // crosswind carries an idling engine's exhaust aft.
                var tr = puff.transform;
                float mid = t - .5f * dt / Life;
                float rise = 1.53f - mid * .84f + .19f * Mathf.Cos(i * 2.41f);
                tr.localPosition += new Vector3(-advance - dt * (.41f + .96f * mid), rise * dt, 0);
                tr.localRotation = Quaternion.AngleAxis(i * 137 + t * 57, Vector3.forward);
                float scale = .71f + t * (2.85f + .5f * Mathf.Sin(i));
                tr.localScale = new Vector3(scale * (1 + t * .36f), scale, 1);
                float dye = .22f + .36f * t;
                float alpha = (.34f + .28f * load) * (1 - t) * (1 - t);
                puff.color = new Color(dye, dye * .96f, dye * .915f, alpha);
            }

            public void Dispose()
            {
                Release(_smoke);
                Release(_beam);
            }

            private static void Release(Sprite sprite)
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
        }
    }
}
