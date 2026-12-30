using System;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>Camera-local windborne fines and rain. The optical relay is a
    /// separate remote scene. The instrument canvas is nearer, at order 30.</summary>
    internal sealed class ArcWeatherView : IDisposable
    {
        private readonly LongGunEffects _effects;
        private readonly Transform _field, _shower;
        private readonly SpriteRenderer[] _flurries, _drops, _mist;
        private readonly SpriteRenderer _overcast;

        internal ArcWeatherView(Transform root, Material flat, Material sprites)
        {
            _field = Node(root, "Range weather");
            _effects = new LongGunEffects(_field, sprites);
            _overcast = _effects.SpriteView(_field, Mask.Glow, 17);
            _mist = _effects.Pool(_field, 13, Mask.Smoke, 18);
            _flurries = _effects.Pool(_field, 66, Mask.Spark, 19);
            _shower = Node(_field, "Range rain");
            _drops = _effects.Pool(_shower, 154, Mask.Spark, 20);
            Visible(_field, false);
        }

        internal void Sample(Camera camera, RangeWeather weather, float time)
        {
            if (_effects.Disposed || !Visible(_field, camera != null && weather != RangeWeather.Calm)) return;
            float width = camera.aspect, height = 2 * camera.orthographicSize;
            // Keep particle sizes in fractions of the view height so zooming
            // from the battery to the scout does not change streak thickness.
            Vector3 eye = camera.transform.position;
            _field.position = new Vector3(eye.x, eye.y, eye.z + 24);
            _field.localScale = new Vector3(height, height, 1);
            bool rain = weather == RangeWeather.Rain;
            int sign = weather == RangeWeather.WestWind ? -1 : 1;
            float rush = time + .125f * Mathf.Sin(time * 2.61f);
            float gust = .763f + .237f * Mathf.Sin(time * 2.61f + .45f);
            Visible(_shower, rain);
            Draw(_overcast, new Vector2(0, .28f), 0, width * 5, 5,
                new Color(.21f, .29f, .344f, rain ? .174f : 0));
            for (int i = 0; i < _mist.Length; i++)
            {
                float f = Mathf.Repeat(i * .3661f + (rain ? time * .017f : rush * (.121f + .014f * (i % 5))), 1);
                float y = .04f * Mathf.Sin(i * 3.91f + 6.28f * f) + Mathf.Repeat(.382f * i, .84f) - .421f;
                float alpha = Mathf.Sin(f * Mathf.PI);
                float w = .416f + i % 4 * .103f;
                var tint = rain ? new Color(.483f, .59f, .622f, .163f * alpha) :
                    new Color(.946f, .811f, .558f, .219f * alpha * gust);
                Draw(_mist[i], new Vector2((f - .5f) * sign * (width + w), y), 4.31f * Mathf.Sin(i + 3 * f),
                    w, w * (rain ? .426f : .158f), tint);
            }

            for (int i = 0; i < _flurries.Length; i++)
            {
                if (rain) Raindrop(_flurries[i], i, time, width);
                else Chaff(_flurries[i], i, rush, width, sign, gust);
            }
            if (!rain) return;
            for (int i = 0; i < _drops.Length; i++)
                Raindrop(_drops[i], i + _flurries.Length, time, width);
        }

        private static void Chaff(SpriteRenderer view, int i, float t, float width, int sign, float gust)
        {
            float u = .221f + .041f * (i % 7);
            float x = Mathf.Repeat(.61803f * i + t * u, 1);
            float y = Mathf.Repeat(i * .467831f + .051f, 1);
            float curl = i * .561f + 7.231f * x;
            float a = Mathf.Clamp01(14 * Mathf.Min(x, 1 - x)) * gust;
            float length = (.011f + .0094f * (i % 6)) * (.68f + .51f * gust);
            var at = new Vector2((x - .5f) * (width + .11f) * sign,
                y - .5f + .024f * Mathf.Sin(curl));
            var color = i % 4 == 2 ? new Color(.381f, .313f, .243f, .64f * a) :
                new Color(1, .872f, .605f, .676f * a);
            Draw(view, at, (sign < 0 ? 180 : 0) + sign * 5.84f * Mathf.Cos(curl), length, .00642f, color);
        }

        private static void Raindrop(SpriteRenderer view, int i, float t, float width)
        {
            // Different sizes, speeds and opacities give two depths of rain.
            float speed = .682f + .0591f * (i % 13);
            float y = .549f - 1.098f * Mathf.Repeat(i * .39281f + t * speed, 1);
            float x = Mathf.Repeat(i * .618034f + .341f - y * .118f / width, 1);
            var at = new Vector2(width * (x - .5f), y);
            bool close = i % 4 == 1;
            float depth = close ? 1 : .651f;
            float length = depth * (.0214f + .0067f * (i % 5));
            var tint = i % 5 == 3 ? new Color(.182f, .249f, .258f, .41f * depth) :
                new Color(.797f, .904f, .988f, .54f * depth);
            Draw(view, at, -83.27f, length, .0046f * depth, tint);
        }

        public void Dispose()
        {
            if (!_effects.Disposed && _field != null) Visible(_field, false);
            _effects.Dispose();
        }
    }
}
