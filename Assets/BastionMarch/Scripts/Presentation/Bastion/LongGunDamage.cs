using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>Local machine only. Transient contacts come from the shot
    /// report, persistent damage comes from the actual installed modules.</summary>
    internal sealed class LongGunDamage : IDisposable
    {
        private readonly LongGunEffects _effects;
        private readonly Material _flat;
        private readonly Burst _burst;
        private readonly Torch _repair;
        private FirstMarchBattery _machine;
        private Site[] _sites = Array.Empty<Site>();
        private int _count;
        internal int DamagedCount { get; private set; }

        internal LongGunDamage(Transform body, Material flat, Material sprites)
        {
            _effects = new LongGunEffects(body, sprites);
            _flat = flat;
            _burst = new Burst(_effects);
            _repair = new Torch(_effects);
        }

        // Bind once per assembly. Hull.Modules returns a snapshot, so do not
        // enumerate it every frame to rediscover the same module identities.
        private void Bind(FirstMarchBattery battery)
        {
            _machine = battery;
            int count = battery.Hull.ModuleCount;
            if (count > _sites.Length) Array.Resize(ref _sites, count);
            int i = 0;
            foreach (var module in battery.Hull.Modules)
            {
                _sites[i] ??= new Site(_effects, _flat, i);
                _sites[i].Bind(module);
                i++;
            }
            for (; i < _count; i++) _sites[i].Hide();
            _count = count;
        }

        internal void Sample(float time, FirstMarchBattery battery, Guid? activeRepair, bool cutaway)
        {
            if (_effects.Disposed) return;
            if (_machine != battery || _count != battery.Hull.ModuleCount) Bind(battery);
            DamagedCount = 0;
            bool welding = false;
            for (int i = 0; i < _count; i++)
            {
                var site = _sites[i];
                var module = site.Module;
                bool damaged = module.CurrentDurability < module.Definition.MaxDurability;
                if (damaged)
                {
                    DamagedCount++;
                    site.Sample(time, cutaway);
                }
                else site.Hide();

                if (activeRepair != module.Id) continue;
                _repair.Sample(site.Centre, time, cutaway);
                welding = true;
            }
            if (!welding) _repair.Hide();
        }

        internal void Impact(Vector2 localPoint, float age)
        {
            if (!_effects.Disposed) _burst.Sample(localPoint, age);
        }

        public void Dispose() => _effects.Dispose();

        private sealed class Site
        {
            internal ModuleInstance Module { get; private set; }
            internal Vector2 Centre { get; private set; }
            private readonly Transform _root, _tear;
            private readonly SpriteRenderer[] _smoke, _sparks;
            private readonly SpriteRenderer _heat, _flame;
            private float _offset;

            internal Site(LongGunEffects fx, Material flat, int index)
            {
                _root = Node(fx.Body, "Long gun damage " + index);
                Hide();
                _tear = Tear().Finish(_root, "Long gun torn plate", flat).transform;
                _tear.gameObject.layer = _root.gameObject.layer;
                _smoke = fx.Pool(_root, 4, Mask.Smoke, 4);
                _heat = fx.SpriteView(_root, Mask.Glow, 5);
                _flame = fx.SpriteView(_root, Mask.Flame, 6);
                _sparks = fx.Pool(_root, 3, Mask.Spark, 7);
            }

            internal void Bind(ModuleInstance module)
            {
                Module = module;
                var cell = module.Position;
                var size = module.Definition.Size;
                Centre = new Vector2((cell.X + .5f * size.Width) * 3, (cell.Deck + .5f * size.Height) * 2);
                _root.localPosition = Centre;
                _offset = cell.X * .714f + cell.Deck * 1.918f;
                _tear.localRotation = Quaternion.AngleAxis(27 * Mathf.Cos(_offset), Vector3.forward);
            }

            internal void Hide() => Visible(_root, false);

            internal void Sample(float time, bool cutaway)
            {
                Visible(_root, true);
                bool damaged = Module.TechnicalState == ModuleTechnicalState.Damaged;
                bool critical = Module.TechnicalState == ModuleTechnicalState.Critical;
                bool wrecked = Module.TechnicalState == ModuleTechnicalState.Destroyed;
                float loss = 1 - Module.CurrentDurability / (float)Module.Definition.MaxDurability;
                float strength = .32f + .68f * loss;
                if (Visible(_tear, !cutaway))
                    _tear.localScale = new Vector3(strength, strength, 1);

                float scale = cutaway ? .54f : 1;
                float t = time + _offset;
                var start = cutaway ? new Vector2(.48f, -.34f) : new Vector2(.03f, .022f);
                for (int j = 0; j < _smoke.Length; j++)
                {
                    float f = Mathf.Repeat(t * .476f + j * .25f, 1);
                    float dx = .37f * Mathf.Sin(_offset + f * 5.37f) * f - 1.11f * f * f;
                    float dy = f * (critical || wrecked ? 5.64f : 3.17f);
                    float size = scale * (.448f + f * 2.73f) * (.8f + strength * .61f);
                    float c = (wrecked ? .112f : critical ? .213f : .411f) + .053f * j;
                    float alpha = (1 - f) * Mathf.Clamp01(f * 9) * (damaged ? .62f : strength);
                    Draw(_smoke[j], start + new Vector2(dx, dy) * scale, j * 137 + 72 * f, size, size,
                        new Color(c, c * .912f, c * .806f, alpha * (cutaway ? .69f : .91f)));
                }

                float pulse = .74f + .16f * Mathf.Sin(17.431f * t) + .1f * Mathf.Sin(37.813f * t);
                float hot = critical ? 1 : wrecked ? .49f : 0;
                float radius = scale * (1.29f + 1.61f * pulse);
                Draw(_heat, start, 0, radius, radius, new Color(1, .264f, .05f, hot * pulse));
                Draw(_flame, start + new Vector2(0, .412f * pulse * scale), 101 + 9 * Mathf.Sin(7 * t),
                    1.99f * scale * pulse, 1.05f * scale, new Color(1, .342f + .424f * pulse, .105f, hot));
                for (int j = 0; j < _sparks.Length; j++)
                {
                    float f = Mathf.Repeat(t * 1.7f + j * .225f, 1);
                    float vx = .694f * Mathf.Sin(_offset + 7.61f * j);
                    var p = start + new Vector2(vx * f, f * (1.946f - .81f * f)) * scale;
                    Draw(_sparks[j], p, 90 - 33 * vx, .269f * scale, .106f * scale,
                        new Color(1, .691f, .226f, hot * (1 - f)));
                }
            }

            private static ShowcaseBatch Tear()
            {
                var b = new ShowcaseBatch();
                b.Disc(0, 0, .989f, .574f, -3.535f, 0x413730, 13);
                for (int j = 0; j < 11; j++)
                {
                    float a = j * 2.4f;
                    float x = Mathf.Cos(a), y = Mathf.Sin(a);
                    float reach = .864f + .113f * (j % 4);
                    b.Triangle(x * .269f - y * .118f, y * .163f + x * .126f,
                        x * reach, y * reach * .64f, x * .281f + y * .171f, y * .174f - x * .116f,
                        -3.546f, 0x211e1a);
                    b.Line(.54f * x, .29f * y, .761f * x, .422f * y,
                        .126f, -3.581f, j % 3 == 0 ? 0x918066 : 0x67452e);
                }
                b.Disc(0, 0, .61f, .356f, -3.593f, 0x181918, 11);
                b.Disc(-.049f, -.048f, .395f, .218f, -3.608f, 0x0d1110, 9);
                b.Line(-.429f, -.203f, .267f, -.301f, .05f, -3.632f, 0x995433);
                return b;
            }
        }

        private sealed class Torch
        {
            private readonly Transform _root;
            private readonly SpriteRenderer _light, _arc;
            private readonly SpriteRenderer[] _spray;

            internal Torch(LongGunEffects fx)
            {
                _root = Node(fx.Body, "Long gun repair");
                _light = fx.SpriteView(_root, Mask.Glow, 8);
                _arc = fx.SpriteView(_root, Mask.Glow, 9);
                _spray = fx.Pool(_root, 8, Mask.Spark, 10);
                Hide();
            }

            internal void Hide() => Visible(_root, false);

            internal void Sample(Vector2 centre, float time, bool cutaway)
            {
                Visible(_root, true);
                float flash = .71f + .19f * Mathf.Sin(time * 31) + .1f * Mathf.Cos(time * 43);
                float x = -.48f * Mathf.Cos(time * 2.36f);
                _root.localPosition = centre + new Vector2(x, (cutaway ? .28f : -.251f) - x * .14f);
                Draw(_light, default, 0, 2.11f, 2.11f, new Color(.403f, .836f, 1, flash));
                Draw(_arc, default, 0, .642f, .642f, new Color(.949f, 1, 1, 1));
                for (int i = 0; i < _spray.Length; i++)
                {
                    float f = Mathf.Repeat(time * 2.526f + i * .381f, 1);
                    float dx = -.871f + .264f * i;
                    float dy = .538f + (i % 3) * .27f;
                    var at = new Vector2(f * dx, f * (dy - 1.74f * f));
                    float angle = Mathf.Atan2(dy - 3.48f * f, dx) * Mathf.Rad2Deg;
                    Draw(_spray[i], at, angle, .288f, .095f, new Color(1, .748f, .352f, 1 - f));
                }
            }
        }
    }
}
