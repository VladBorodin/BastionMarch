using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationModel
    {
        private FieldArt _fieldArt;

        // A disclosed optical contact carries just a point and a normal.
        // Never consult the remote generator, charge, geometry or crew.
        internal void RemoteFieldHit(OpPoint point, OpPoint normal, float time)
        {
            if (_owner || !_canEmit || _effects.Disposed || Root == null) return;
            _fieldArt ??= new FieldArt(_effects, null);
            _fieldArt.Strike(point, normal, time, 30, false);
        }

        private sealed class FieldArt : IDisposable
        {
            private readonly LongGunEffects _fx;
            private readonly OperationHull _hull;
            private readonly List<Span> _faces = new();
            private readonly Pulse[] _pulses = new Pulse[6];
            private Texture2D _sheet;
            private Sprite _wave;
            private readonly Texture2D _edge;
            private readonly Sprite _rim;
            private int _tick = -1, _seen, _next;

            internal FieldArt(LongGunEffects fx, OperationHull hull)
            {
                _fx = fx;
                _hull = hull;
                if (hull == null) return;
                const int size=32;
                _edge = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "Operation shield edge", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp
                };
                var gradient = new Color32[size*size];
                for (int y = 0; y < size; y++)
                {
                    float d = Mathf.Abs(y - 15.5f);
                    var tint = new Color(1, 1, 1, .77f * Mathf.Exp(-d * d * .31f) + .23f * Mathf.Exp(-d * .2f));
                    // Taper the ends so the cross section reads as a field
                    // instead of an opaque selection rectangle around the hull.
                    for (int x = 0; x < size; x++)
                    {
                        float end = Mathf.SmoothStep(.05f, 1, Mathf.Min(x, size - x - 1) / 4f);
                        gradient[y*size+x] = new Color(1, 1, 1, tint.a * end);
                    }
                }
                _edge.SetPixels32(gradient);
                _edge.Apply(false, true);
                _rim = Sprite.Create(_edge, new Rect(0,0,size,size), new Vector2(.5f,.5f), size, 0, SpriteMeshType.FullRect);
                _rim.hideFlags = HideFlags.DontSave;
                foreach (var field in hull.Shields)
                {
                    Vector2 a = Local(field.Start), z = Local(field.End);
                    var root = Node(fx.Body, "Shield projection " + field.RoomId);
                    if (field.Side != OpShieldSide.Global)
                    {
                        _faces.Add(new Span(root, fx, _rim, field, a, z));
                        continue;
                    }
                    var b = new Vector2(z.x, a.y);
                    var c = new Vector2(a.x, z.y);
                    _faces.Add(new Span(root, fx, _rim, field, a, b));
                    _faces.Add(new Span(root, fx, _rim, field, b, z));
                    _faces.Add(new Span(root, fx, _rim, field, z, c));
                    _faces.Add(new Span(root, fx, _rim, field, c, a));
                }
            }

            internal void Sample(float time, bool observe, bool animate, bool effects)
            {
                if (_hull != null && observe)
                {
                    if (_tick != _hull.Tick)
                    {
                        _tick = _hull.Tick;
                        _seen = 0;
                    }
                    foreach (var face in _faces) face.Observe(time, animate);
                    // Consume suppressed observations too. Re-enabling effects
                    // or rebuilding the model cannot re-emit a previous shot.
                    while (_seen < _hull.ShieldHits.Count)
                    {
                        var hit = _hull.ShieldHits[_seen++];
                        if (!animate) continue;
                        bool broken = false;
                        foreach (var emitter in _hull.Shields)
                            if (emitter.RoomId == hit.RoomId) broken = !emitter.Active;
                        Strike(hit.Local, hit.Normal, time, hit.Absorbed, broken);
                    }
                }
                foreach (var face in _faces) face.DrawAt(time, effects);
                foreach (var pulse in _pulses) pulse?.DrawAt(time, effects);
            }

            internal void Strike(OpPoint at, OpPoint normal, float time, int absorbed, bool broken)
            {
                if (!_wave) BakeArc();
                var pulse = _pulses[_next] ??= new Pulse(_fx, _wave, _next);
                _next = (_next + 1) % _pulses.Length;
                pulse.Set(Local(at), Local(normal), time, absorbed, broken, _next);
            }

            private sealed class Span
            {
                private readonly OpShield _field;
                private readonly SpriteRenderer _band, _runner, _edge, _front;
                private readonly Vector2 _center, _direction, _optical;
                private readonly float _angle, _length, _span;
                private float _transition = -10, _reserve;
                private bool _on;

                internal Span(Transform root, LongGunEffects fx, Sprite rim, OpShield field, Vector2 a, Vector2 b)
                {
                    _field = field;
                    _center = .5f * (a + b);
                    _direction = (b - a).normalized;
                    _angle = Mathf.Atan2(_direction.y, _direction.x) * Mathf.Rad2Deg;
                    _length = (b - a).magnitude;
                    // Offset the upper corona only. A thinner filament and
                    // impact arcs stay on the true intersection surface.
                    const float lift = .58f;
                    float corona = field.Side == OpShieldSide.Top ? lift : 0;
                    if (field.Side == OpShieldSide.Global)
                    {
                        if (a.y != b.y) corona = lift * .5f;
                        else if (a.y == (float)field.End.Y) corona = lift;
                    }
                    _optical = _center + Vector2.up * corona;
                    _span = _length + (a.y != b.y ? 2 * corona : 0);
                    // Hardware depth naturally occludes the bright edge. Only
                    // a faint continuation remains over barrels and wheels.
                    var behind = Node(root, "Shield behind fittings");
                    behind.localPosition = Vector3.forward * 7.3f;
                    _band = fx.SpriteView(behind, Mask.Glow, 12);
                    _runner = fx.SpriteView(behind, Mask.Glow, 13);
                    _edge = fx.SpriteView(behind, Mask.Glow, 13);
                    _front = fx.SpriteView(root, Mask.Glow, 13);
                    _edge.sprite = _front.sprite = rim;
                }

                internal void Observe(float time, bool animate)
                {
                    _reserve = (float)_field.Charge / _field.Capacity;
                    if (_on == _field.Active) return;
                    _on = _field.Active;
                    _transition = animate ? time : -10;
                }

                internal void DrawAt(float time, bool effects)
                {
                    if (!effects) _transition = -10;
                    float t = Mathf.Clamp01((time - _transition) / .77f);
                    if (!effects || !_on && t >= 1)
                    {
                        _edge.enabled = _front.enabled = _band.enabled = _runner.enabled = false;
                        return;
                    }
                    float wave = 1 - t;
                    float strength = _on ? .18f + .21f * _reserve + .48f * wave :
                        wave * (.4f + .3f * Mathf.Cos(49 * t));
                    var tint = _on ? new Color(.11f, .74f, 1) : new Color(1, .46f, .15f);
                    tint.a = Mathf.Min(.81f, 1.12f * strength);
                    Draw(_edge, _optical, _angle, _span, .89f + .46f * wave, tint);
                    tint.a = .23f * strength;
                    Draw(_front, _center, _angle, _length, .55f, tint);
                    tint.a = .47f * strength;
                    Draw(_band, _optical, _angle, _span, 1.65f + .8f * wave, tint);
                    float position = t < 1 ? t : Mathf.PingPong(time * .31f + _field.RoomId * .37f, 1);
                    float width = Mathf.Min(12, _span * .65f);
                    var spot = _optical + (_span - width) * (position - .5f) * _direction;
                    tint.a = strength;
                    Draw(_runner, spot, _angle, width, .46f + .64f * wave, tint);
                }
            }

            // The curve is tangent to the physical shield at the point of
            // contact. A pair of successive ripples travels out from there.
            private sealed class Pulse
            {
                private readonly Transform _root;
                private readonly SpriteRenderer _arc, _wake, _bloom, _flash;
                private readonly SpriteRenderer[] _spokes;
                private float _start, _scale;
                private bool _broken;
                private int _seed;

                internal Pulse(LongGunEffects fx, Sprite wave, int index)
                {
                    _root = Node(fx.Body, "Shield discharge " + index);
                    _bloom = fx.SpriteView(_root, Mask.Glow, 14);
                    _wake = fx.SpriteView(_root, Mask.Glow, 15);
                    _arc = fx.SpriteView(_root, Mask.Glow, 16);
                    _wake.sprite = _arc.sprite = wave;
                    _spokes = fx.Pool(_root, 15, Mask.Spark, 17);
                    _flash = fx.SpriteView(_root, Mask.Glow, 18);
                }

                internal void Set(Vector2 at, Vector2 normal, float time, int absorbed, bool broken, int seed)
                {
                    _root.localPosition = new Vector3(at.x, at.y, 7.3f);
                    _root.localRotation = Angle(Mathf.Atan2(normal.y, normal.x) * Mathf.Rad2Deg - 90);
                    _scale = .61f + .64f * Mathf.Sqrt(Mathf.Clamp01(absorbed / 56f));
                    _broken = broken;
                    _seed = seed;
                    _start = time;
                    Visible(_root, true);
                    DrawAt(time, true);
                }

                internal void DrawAt(float time, bool effects)
                {
                    if (!_root.gameObject.activeSelf) return;
                    float t = Mathf.Clamp01((time - _start) / 1.08f);
                    if (!effects || t >= 1)
                    {
                        Visible(_root, false);
                        return;
                    }
                    float faded = 1 - t, wave = Mathf.Sqrt(t);
                    var cold = new Color(.14f, .69f, 1);
                    var warm = new Color(1, .46f, .12f);
                    var rim = _broken ? Color.Lerp(cold, warm, Mathf.Min(1, t * 5 + .32f)) : cold;
                    var light = Color.Lerp(rim, Color.white, .33f);
                    rim.a = .84f * faded * faded;
                    Draw(_bloom, Vector2.zero, 0, (6 + 8 * wave) * _scale, 5 * _scale, rim);
                    float length = (3 + 15 * wave) * _scale;
                    light.a = Mathf.Sqrt(faded);
                    Draw(_arc, Vector2.zero, 0, length, length * 1.09f, light);
                    Draw(_wake, new Vector2(0, -.28f * wave), 0, length * .73f, length * .84f, rim);
                    float core = Mathf.Max(0, 1 - 2.8f * t);
                    Draw(_flash, Vector2.zero, 0, (2.1f + 2.7f * core) * _scale, 2 * core, new Color(1, 1, 1, core));
                    for (int i = 0; i < _spokes.Length; i++)
                    {
                        float phase = (i + 17 * _seed) * 2.39996f;
                        float speed = 1 + .76f * Mathf.Cos(phase * 1.69f + _seed);
                        float age = Mathf.Clamp01(t * (1.93f + .81f * Mathf.Sin(phase * 2.2f)));
                        float lengthen = (2 * age - age * age) * speed;
                        var direction = new Vector2(Mathf.Cos(phase), .14f + .9f * Mathf.Sin(phase));
                        if (!_broken) direction.y = Mathf.Abs(direction.y);
                        var at = direction * (lengthen * _scale * 2.2f);
                        if (_broken) at.y -= age * age * 1.85f;
                        light.a = (1 - age) * (.79f + .21f * Mathf.Cos(phase * 3.73f));
                        Draw(_spokes[i], at, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg,
                            (.055f + .19f * speed) * (1 - age), .068f, light);
                    }
                }
            }

            private void BakeArc()
            {
                const int width = 256, height = 96;
                var pixels = new Color32[width * height];
                for (int i = 0; i < width; i++)
                {
                    float x = 2 * (i + .5f) / width - 1;
                    float bow = .45f * x * x;
                    float noise = Mathf.PerlinNoise(.078f * i, 7.7f) - .5f;
                    float jitter = .033f * noise;
                    for (int j = 0; j < height; j++)
                    {
                        float y = 2 * (j + .5f) / height - 1 - bow;
                        float filament = Mathf.Abs(y - jitter);
                        float echo = Mathf.Abs(y - .19f * (1 - x * x) + .09f * noise);
                        float falloff = Mathf.Clamp01(1 - x * x);
                        float line = Mathf.Exp(-530 * filament * filament) +
                            .61f * Mathf.Exp(-8 * filament) + .52f * Mathf.Clamp01(1 - 29 * echo);
                        pixels[j * width + i] = new Color(1, 1, 1, line * falloff * (.85f + .3f * noise));
                    }
                }
                _sheet = new Texture2D(width, height, TextureFormat.RGBA32, true)
                {
                    name = "Operation ionisation", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp
                };
                _sheet.SetPixels32(pixels);
                _sheet.Apply(true, true);
                _wave = Sprite.Create(_sheet, new Rect(0, 0, width, height), new Vector2(.5f, .5f),
                    width, 0, SpriteMeshType.FullRect);
                _wave.hideFlags = HideFlags.DontSave;
            }

            public void Dispose()
            {
                Release(_wave);
                Release(_sheet);
                Release(_rim);
                Release(_edge);
            }
        }
    }
}
