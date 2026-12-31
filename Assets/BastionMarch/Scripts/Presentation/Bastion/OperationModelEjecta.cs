using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationModel
    {
        private sealed class Ejecta
        {
            private readonly Transform _at;
            private readonly SpriteRenderer[] _tongues, _fragments, _smoke;
            private readonly SpriteRenderer _spill, _core;
            private Vector2 _point;
            private float _bearing, _atTime, _size;
            private int _tick = -1;
            private bool _big, _outside, _glance, _hot, _spent = true;
            private Color _color;

            internal Ejecta(LongGunEffects fx, int n)
            {
                _at = Node(fx.Body, "Operation shower " + n);
                _spill = fx.SpriteView(_at, Mask.Glow, 11);
                _core = fx.SpriteView(_at, Mask.Glow, 16);
                _tongues = fx.Pool(_at, 5, Mask.Flame, 12);
                _fragments = fx.Pool(_at, 17, Mask.Spark, 14);
                _smoke = fx.Pool(_at, 7, Mask.Smoke, 10);
                Visible(_at, false);
            }

            internal bool Same(OpScar scar) => !_spent && scar.External == _outside && _tick == scar.Tick &&
                Vector2.Distance(_point, Local(scar.Point)) < .044f;

            internal bool Same(Vector2 point, int tick) => _outside && tick == _tick &&
                Vector2.Distance(_point, point) < .053f;

            internal void Emit(OpScar scar, Vector2 outward, Vector2 visible, float time)
            {
                var incoming = Local(scar.Direction).normalized;
                bool reflected = scar.Mark == OpMark.Ricochet;
                var normal = reflected ? incoming - outward * (2 * Vector2.Dot(incoming, outward)) : outward;
                Emit(Local(scar.Point), normal, scar.Weapon, (float)scar.Size, time, scar.Tick, scar.External,
                    reflected, scar.Mark == OpMark.Blast || scar.Size >= 1);
                _at.localPosition = visible;
            }

            internal void Emit(Vector2 at, Vector2 normal, RangeWeapon weapon, float radius, float time, int tick,
                bool external, bool glance, bool blast)
            {
                _at.localPosition = _point = at;
                _outside = external;
                _tick = tick;
                _spent = false;
                _big = blast;
                _glance = glance;
                _hot = weapon is RangeWeapon.Incendiary or RangeWeapon.Plasma or
                    RangeWeapon.ContinuousLaser or RangeWeapon.Laser;
                _bearing = Mathf.Atan2(normal.y, normal.x) * Mathf.Rad2Deg;
                _atTime = time;
                _size = (.33f + radius * 2.154f) * (external || blast ? 1 : .53f);
                _color = weapon switch
                {
                    RangeWeapon.Plasma => new Color(.357f, .853f, 1),
                    RangeWeapon.Laser => new Color(1, .264f, .089f),
                    RangeWeapon.Incendiary => new Color(1, .337f, .066f),
                    _ => new Color(1, .583f, .163f)
                };
            }

            internal void Sample(float time, bool cut)
            {
                if (_spent) return;
                float age = time - _atTime;
                float end = _big ? 1.99f : _glance ? .71f : 1.098f;
                _spent = age >= end;
                if (!Visible(_at, !_spent && age >= 0 && (_outside || cut))) return;
                float f = age / end;
                float flash = Mathf.Clamp01(1 - age / (_big ? .48f : _hot ? .32f : .171f));
                float wave = 1 - Mathf.Exp(-8.476f * age);
                var light = _color;
                light.a = flash;
                float radius = (4.72f + wave * 6.46f) * _size;
                Draw(_spill, default, 0, radius, radius, light);
                Draw(_core, default, 0, radius * .62f, radius * .47f, new Color(1, .987f, .796f, flash * flash));
                for (int i = 0; i < _tongues.Length; i++)
                {
                    float theta = _bearing + (i - 2) * (_glance ? 4 : _big ? 44 : 26);
                    float span = (.82f + wave * 3.557f) * (.89f + .192f * (i % 3)) * _size;
                    var p = new Vector2(Mathf.Cos(theta * Mathf.Deg2Rad), Mathf.Sin(theta * Mathf.Deg2Rad));
                    Draw(_tongues[i], p * (.32f * span), theta, span, span * (_glance ? .17f : .479f), light);
                }
                for (int i = 0; i < _fragments.Length; i++)
                {
                    float t = Mathf.Max(0, age - i % 4 * .021f);
                    float angle = (_bearing + (_glance ? 14 : _big ? 118 : 76) *
                        Mathf.Sin(i * 7.062f + _point.x)) * Mathf.Deg2Rad;
                    float speed = (4.78f + i % 9 * .871f) * Mathf.Sqrt(_size);
                    float u = Mathf.Cos(angle) * speed;
                    float v = Mathf.Sin(angle) * speed + (_big ? 4.27f : 1.16f);
                    bool chip = !_glance && !_hot && i % 4 == 0;
                    var p = new Vector2(t * u, t * (v - t * 9.81f));
                    float a = Mathf.Clamp01(((_big ? 1.16f : .604f) - t) * 4.11f);
                    if (p.y + _point.y < -2.02f || t <= 0) a = 0;
                    float tilt = chip ? 77 * i + t * 512 : Mathf.Atan2(v - 19.62f * t, u) * Mathf.Rad2Deg;
                    Draw(_fragments[i], p, tilt, (chip ? .487f : .871f) * _size,
                        chip ? .393f * _size : .193f, chip ? new Color(.274f, .237f, .19f, a) :
                        new Color(1, .617f + .31f * flash, .257f, a));
                }
                for (int i = 0; i < _smoke.Length; i++)
                {
                    float w = (.68f + 2.51f * wave + f * 2.377f) * _size;
                    float gray = .186f + .05f * (i % 4);
                    float x = Mathf.Cos(i * 3.76f) * (1.01f + .224f * i) * wave * _size - age * age;
                    float y = (i % 4 + .417f) * age * 1.114f;
                    Draw(_smoke[i], new Vector2(x, y), i * 41 + age * 51, w, w * .972f,
                        new Color(gray + flash * .54f, gray * .947f, gray * .881f, wave * (1 - f)));
                }
            }
        }
    }
}
