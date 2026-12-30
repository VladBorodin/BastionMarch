using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class RangeFx
    {
        // A countdown signals danger, not a prediction. Only lost packages
        // in a disclosed report can start this separate, longer-lived burst.
        private sealed class Magazine
        {
            private readonly Transform _at, _warning, _cooling, _blast;
            private readonly SpriteRenderer[] _lamps, _sprinkler, _mist, _jets, _detritus, _plume, _blastDust;
            private readonly SpriteRenderer _core, _spill;
            private float _started, _width;
            private bool _installed;

            internal Magazine(LongGunEffects fx)
            {
                _at = Node(fx.Body, "Range powder store");
                _warning = Node(_at, "Range magazine alarm");
                _lamps = fx.Pool(_warning, 4, Mask.Glow, 10);
                _cooling = Node(_at, "Range cooling");
                _sprinkler = fx.Pool(_cooling, 15, Mask.Spark, 9);
                _mist = fx.Pool(_cooling, 8, Mask.Smoke, 8);
                _blast = Node(_at, "Range detonation");
                _core = fx.SpriteView(_blast, Mask.Glow, 16);
                _spill = fx.SpriteView(_blast, Mask.Glow, 13);
                _jets = fx.Pool(_blast, 14, Mask.Flame, 12);
                _detritus = fx.Pool(_blast, 34, Mask.Spark, 15);
                _plume = fx.Pool(_blast, 14, Mask.Smoke, 11);
                _blastDust = fx.Pool(_blast, 10, Mask.Smoke, 10);
                Visible(_at, false);
            }

            internal void Bind(ModuleInstance store)
            {
                _started = float.NegativeInfinity;
                _installed = store != null;
                if (!_installed) return;
                _width = 3 * store.Definition.Size.Width;
                _at.localPosition = new Vector2(3 * store.Position.X + _width * .5f,
                    2 * store.Position.Deck + .86f);
            }

            internal void Detonate(float time) => _started = time;

            internal void Sample(RangeHazardReport report, float time, float age, bool cut)
            {
                float t = time - _started;
                bool blast = t >= 0 && t < 2.64f;
                bool warn = report != null && report.MagazineCountdown > 0;
                bool steam = report != null && report.Saved && age < .976f;
                bool cooling = report != null && report.PumpActive && (warn || steam);
                if (!Visible(_at, _installed && (warn || cooling || steam || blast)))
                {
                    Visible(_warning, false);
                    Visible(_cooling, false);
                    Visible(_blast, false);
                    return;
                }
                if (Visible(_warning, warn))
                {
                    bool urgent = report.MagazineCountdown == 1;
                    float beat = .5f + .5f * Mathf.Cos(time * (urgent ? 18 : 10));
                    for (int i = 0; i < 2; i++)
                    {
                        float light = .28f + .72f * (i == 0 ? beat : 1 - beat);
                        var p = new Vector2((i == 0 ? -.394f : .394f) * _width, .734f);
                        Draw(_lamps[i], p, 0, cut ? 2.57f : 4.2f, cut ? 1.7f : 3.2f,
                            new Color(1, urgent ? .106f : .567f, .046f, light));
                        Draw(_lamps[i + 2], p, 0, .63f, .51f, new Color(1, .84f, .44f, light));
                    }
                }
                if (Visible(_cooling, cooling || steam))
                {
                    float left = steam ? Mathf.Clamp01(1 - age) : 1;
                    for (int i = 0; i < _sprinkler.Length; i++)
                    {
                        float f = Mathf.Repeat(time * 2.11f + i * .285f, 1);
                        float fan = (i % 5 - 2) * .313f;
                        float x = _width * .284f * (i / 5 - 1) + fan * f;
                        Draw(_sprinkler[i], new Vector2(x, .92f - f * (1.1f + .46f * f)), -90 + fan * 48,
                            .46f, .203f, new Color(.623f, .876f, 1, cooling ? left * .98f : 0));
                    }
                    for (int i = 0; i < _mist.Length; i++)
                    {
                        float f = Mathf.Repeat(time * .79f + i * .417f, 1);
                        float x = _width * (i - 3.5f) * .108f;
                        float y = -.583f + f * (cut ? .72f : 1.42f);
                        Draw(_mist[i], new Vector2(x, y), i * 121 + f * 131, 1.42f + .67f * f, .68f + f,
                            new Color(.784f, .919f, .941f, left * .83f * Mathf.Sin(Mathf.PI * f)));
                    }
                }

                if (!Visible(_blast, blast)) return;
                // Radial flash, directed pressure jets, a low dust skirt,
                // falling plate fragments and a slower column of sooty gas.
                float hot = Mathf.Clamp01(1 - t / .71f);
                float rise = 1 - Mathf.Exp(-8.34f * t);
                float swell = 1 - Mathf.Exp(-3.77f * t);
                float tail = Mathf.Clamp01((2.64f - t) / 1.63f);
                float size = 8.44f + 14.33f * rise;
                Draw(_spill, new Vector2(0, 1.78f * swell), 0, size * 1.84f, size,
                    new Color(1, .224f + .347f * hot, .076f, hot));
                Draw(_core, new Vector2(0, .98f * rise), 0, size * .72f, size * .51f, White(hot));

                for (int i = 0; i < _jets.Length; i++)
                {
                    float angle = 6 + i * 13 + Mathf.Sin(i * 5.129f) * 12.7f;
                    float a = angle * Mathf.Deg2Rad;
                    float span = (2.7f + rise * (3.83f + i % 4 * 3.37f)) * (.62f + .38f * hot);
                    var p = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (.34f * span);
                    float c = Mathf.Clamp01(1 - t / (.49f + .129f * (i % 4)));
                    Draw(_jets[i], p, angle, span, span * (i % 3 == 0 ? .813f : .433f),
                        new Color(1, .153f + c * (.278f + .157f * (i % 4)), .051f + c * .174f, c));
                }

                for (int i = 0; i < _detritus.Length; i++)
                {
                    bool chunk = i % 4 == 0;
                    float vx = Mathf.Sin(4.036f * i + .69f) * (8.136f + 1.79f * (i % 7));
                    float vy = 2.47f + (i % 11) * 1.36f;
                    float f = Mathf.Max(0, t - .019f * (i % 5));
                    float y = f * (vy - 9.81f * f);
                    float tint = f < .81f || chunk ? 1 : Mathf.Clamp01((1.41f - f) * 1.61f);
                    if (y < -2.94f) tint = 0;
                    float a = chunk ? i * 227 + 419 * t : Mathf.Atan2(vy - 19.62f * f, vx) * Mathf.Rad2Deg;
                    Draw(_detritus[i], new Vector2(vx * f, y), a, chunk ? .84f : 1.336f, chunk ? .714f : .226f,
                        chunk ? new Color(.179f + hot * .528f, .163f, .135f, tint) :
                            new Color(1, .366f + hot * .528f, .097f + .238f * hot, tint));
                }

                for (int i = 0; i < _plume.Length; i++)
                {
                    float x = (1.21f + .372f * i) * Mathf.Sin(i * 4.61f) * swell - t * t * .771f;
                    float y = (i % 4 + .96f) * (.93f * swell + 1.192f * t);
                    float radius = 1.03f + (4.39f + .523f * (i % 6)) * swell + t * 1.83f;
                    float c = .116f + (i % 5) * .041f;
                    Draw(_plume[i], new Vector2(x, y), 133 * i + 37 * t, radius, radius * 1.11f,
                        new Color(c + hot * .85f, c + hot * .245f, c * .934f, tail * rise));
                }
                for (int i = 0; i < _blastDust.Length; i++)
                {
                    float x = (i - 4.5f) * (1.921f * rise + .793f * t);
                    float y = -.493f + (i % 3) * .32f + t * t;
                    float radius = 1 + swell * (2.26f + i % 3) + t;
                    Draw(_blastDust[i], new Vector2(x, y), i * 48, radius * 1.54f, radius,
                        new Color(.523f, .421f, .311f, Mathf.Clamp01(1 - t * .68f) * rise));
                }
            }
        }
    }
}
