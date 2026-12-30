using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class RangeFx
    {
        private sealed class Fire
        {
            private readonly Transform _at, _hose, _shower, _tool;
            private readonly SpriteRenderer[] _smoke, _flame, _ash, _spray, _foam;
            private readonly SpriteRenderer _heat, _jet, _steam;

            internal Fire(LongGunEffects fx, int n, Material flat)
            {
                _at = Node(fx.Body, "Range fire " + n);
                _smoke = fx.Pool(_at, 5, Mask.Smoke, 4);
                _heat = fx.SpriteView(_at, Mask.Glow, 5);
                _flame = fx.Pool(_at, 5, Mask.Flame, 6);
                _ash = fx.Pool(_at, 4, Mask.Spark, 7);
                _steam = fx.SpriteView(_at, Mask.Smoke, 8);
                _hose = Node(_at, "Range hose " + n);
                _jet = fx.SpriteView(_hose, Mask.Spark, 8);
                _tool = Extinguisher().Finish(_hose, "Range extinguisher", flat).transform;
                _spray = fx.Pool(_hose, 8, Mask.Smoke, 9);
                _shower = Node(_at, "Range foam " + n);
                _foam = fx.Pool(_shower, 11, Mask.Spark, 9);
                Hide();
            }

            internal void Hide() => Visible(_at, false);

            internal void Sample(RangeFireSite site, Vector2 seat, Vector2? nozzle, float time, float age,
                bool cut, float growth)
            {
                bool lit = site.Intensity > 0;
                if (!Visible(_at, lit || age < .91f && !site.Destroyed)) return;
                _at.localPosition = seat;
                float t = time + seat.x * .675f;
                bool hose = cut && nozzle.HasValue && site.Fighting && (lit || age < .47f);
                if (Visible(_hose, hose)) Suppress(nozzle.GetValueOrDefault() - seat, t);
                if (Visible(_shower, cut && site.Pump && (lit || age < .47f))) Foam(t);
                float left = lit ? 1 : Mathf.Clamp01(1 - age / .91f);
                float steam = site.Fighting || site.Pump ? left : 0;
                float w = .583f + .138f * Mathf.Cos(t * 14);
                Draw(_steam, new Vector2(-.121f, .163f), t * 143, w, w * .731f,
                    new Color(.86f, .924f, .893f, cut ? steam * .624f : 0));

                float strength = Mathf.Clamp01(site.Intensity / 6f);
                float pulse = .813f + .104f * Mathf.Cos(t * 17.76f) + .083f * Mathf.Sin(t * 42);
                float scale = (cut ? .734f : 1.391f) * (.59f + .51f * strength) * growth;
                float size = scale * (1.59f + 1.733f * pulse);
                Draw(_heat, new Vector2(0, .262f * scale), 0, size, size,
                    new Color(1, .273f, .053f, lit ? pulse : 0));
                for (int i = 0; i < _flame.Length; i++)
                {
                    float f = .746f + .251f * Mathf.Sin(15.67f * t + 5.84f * i);
                    float dx = Mathf.Sin(4.21f * i);
                    float life = (i == 0 ? 1.94f : 1.543f - .137f * i) * scale * f;
                    float a = 96 + 13.41f * Mathf.Sin(t * 7.19f + i);
                    var p = new Vector2(.27f * scale * dx, life * .359f);
                    Draw(_flame[i], p, a, life, scale * (.768f - .057f * i),
                        new Color(1, .277f + i * .121f, .043f + i * .048f, lit ? .962f : 0));
                }
                for (int i = 0; i < _smoke.Length; i++)
                {
                    float f = Mathf.Repeat(t * .662f + .2f * i, 1);
                    float x = cut ? -.558f * f * f : -1.613f * f * f;
                    float y = cut ? 1.118f * f : 5.811f * f;
                    float radius = scale * (.54f + (cut ? 1.14f : 2.178f) * f);
                    float c = lit ? .121f + i * .052f : .671f;
                    float alpha = Mathf.Clamp01(f * 9) * (1 - f) * left * growth;
                    Draw(_smoke[i], new Vector2(x, y), 157 * i + 71 * f, radius * (cut ? 1.41f : 1),
                        radius, new Color(c, c * .943f, c * .821f, alpha));
                }
                for (int i = 0; i < _ash.Length; i++)
                {
                    float f = Mathf.Repeat(t * 1.54f + .28f * i, 1);
                    float x = .431f * Mathf.Cos(i * 5.671f) * f;
                    var p = new Vector2(x, f * (2.483f - .797f * f)) * scale;
                    Draw(_ash[i], p, 81 - 52 * x, .186f * scale, .082f * scale,
                        new Color(1, .731f, .237f, lit ? 1 - f : 0));
                }
            }

            private void Suppress(Vector2 origin, float time)
            {
                var tip = origin + new Vector2(.154f, .031f);
                _tool.localPosition = origin;
                var end = new Vector2(-.061f, .049f + .047f * Mathf.Cos(8 * time));
                Vector2 v = end - tip;
                Draw(_jet, (tip + end) * .5f, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg,
                    v.magnitude, .182f, new Color(.568f, .887f, 1, .943f));
                for (int i = 0; i < _spray.Length; i++)
                {
                    float f = Mathf.Repeat(3.381f * time + i * .124f, 1);
                    float jitter = .131f * f * Mathf.Sin(time * 21 + i * 2.581f);
                    var at = tip + v * f + new Vector2(0, f * (1 - f) * .208f + jitter);
                    float r = .083f + .153f * f;
                    Draw(_spray[i], at, i * 113f, r * 1.28f, r, new Color(.863f, .954f, 1, .937f));
                }
            }

            private static ShowcaseBatch Extinguisher()
            {
                var b = new ShowcaseBatch();
                // The bottle sits in front of the planted knee. The lance
                // overlaps the raised glove of the existing crouched pose.
                b.Plate(.026f, -.376f, .172f, .31f, -5.81f, 0x191d1b);
                b.Plate(.043f, -.357f, .135f, .277f, -5.83f, 0xaf4127);
                b.Rect(.047f, -.224f, .124f, .053f, -5.87f, 0xd5be87);
                b.Rect(.131f, -.329f, .021f, .216f, -5.91f, 0xe36b3c);
                b.Rect(.086f, -.097f, .043f, .116f, -5.94f, 0xb99c67);
                b.Line(-.163f, -.095f, -.024f, .002f, .102f, -5.82f, 0x25231e);
                b.Line(-.153f, -.087f, -.015f, .008f, .067f, -5.87f, 0x979664);
                b.Line(-.059f, -.006f, .184f, .038f, .075f, -5.964f, 0x192225);
                b.Line(.023f, .027f, .151f, .046f, .026f, -5.982f, 0xb8bca9);
                b.Disc(-.024f, -.005f, .043f, .046f, -5.997f, 0xcd9454, 8);
                return b;
            }

            private void Foam(float time)
            {
                // A powered manifold is independent of the local watch.
                // Show overhead suppression only on the allocated station.
                for (int i = 0; i < _foam.Length; i++)
                {
                    float f = Mathf.Repeat(time * 2.486f + i * .389f, 1);
                    float x = .511f * Mathf.Cos(i * 5.611f);
                    var at = new Vector2(-.161f + x * f, 1.441f - 1.382f * f);
                    Draw(_foam[i], at, -90 + x * 44, .298f, .154f,
                        new Color(.791f, .932f, .989f, 1 - .51f * f));
                }
            }
        }
    }
}
