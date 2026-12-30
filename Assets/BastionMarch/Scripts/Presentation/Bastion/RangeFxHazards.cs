using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class RangeFx
    {
        private readonly List<Compartment> _smoke = new();
        private readonly List<Breach> _breaches = new();
        private Magazine _magazine;
        private Aid _aid;
        private bool _showEvents;

        // Only the owner calls Damage. The relay never allocates a magazine,
        // injury roster, openings or a model of what is behind the armour.
        private void BindHazards()
        {
            _hazards = null;
            foreach (var cloud in _smoke) cloud.Hide();
            foreach (var hole in _breaches) hole.Hide();
            _magazine ??= new Magazine(_fx);
            _magazine.Bind(_own.Store);
            _aid ??= new Aid(_fx, _flat);
            _aid.Bind(_own);
        }

        // Grow pools on disclosure only. Copy injuries at this boundary:
        // the live roster may already have advanced past a pending impact.
        private void ReadHazards()
        {
            _aid.Capture(_hazards);
            int i = 0;
            if (_hazards != null)
            {
                for (int j = 0; j < _hazards.Sites.Count; j++)
                {
                    var site = _hazards.Sites[j];
                    if (site.Smoke == 0 && !site.Spread && !site.Blast ||
                        !_own.Hull.TryGetModule(site.ModuleId, out var module)) continue;
                    if (i == _smoke.Count) _smoke.Add(new Compartment(_fx, i));
                    _smoke[i++].Bind(site, module);
                }
            }
            for (; i < _smoke.Count; i++) _smoke[i].Hide();

            i = 0;
            if (_hazards != null)
            {
                for (; i < _hazards.Breaches.Count; i++)
                {
                    if (i == _breaches.Count) _breaches.Add(new Breach(_fx, _view, _flat, i));
                    var hole = _hazards.Breaches[i];
                    _breaches[i].Bind(hole, _hazards.Sealing && _hazards.SealTarget == hole.Face);
                }
            }
            for (; i < _breaches.Count; i++) _breaches[i].Hide();
        }

        private void HazardFrame(float since)
        {
            float age = _showEvents ? since : 10;
            _magazine.Sample(_hazards, _time, age, _cutaway);
            _aid.Sample(_watch, _hazards, _time, age, _cutaway, _cover);
            foreach (var room in _smoke) room.Sample(_time, age, _cutaway);
            foreach (var hole in _breaches) hole.Sample(_time, age);
        }

        private float Ignition(Guid id, float since)
        {
            if (!_showEvents || _hazards == null || since > .57f) return 1;
            for (int i = 0; i < _hazards.Sites.Count; i++)
            {
                var site = _hazards.Sites[i];
                if (site.ModuleId == id && site.Spread) return Mathf.SmoothStep(.18f, 1, since / .57f);
            }
            return 1;
        }

        private sealed class Compartment
        {
            private readonly Transform _at, _transfer;
            private readonly SpriteRenderer[] _cloud, _front, _flecks;
            private readonly SpriteRenderer _flare;
            private RangeHazardSite _site;
            private bool _active;
            private float _width, _height, _seed;
            private Vector2 _inlet;

            internal Compartment(LongGunEffects fx, int n)
            {
                _at = Node(fx.Body, "Range smoke " + n);
                _cloud = fx.Pool(_at, 8, Mask.Smoke, 5);
                _transfer = Node(_at, "Range spread " + n);
                _flare = fx.SpriteView(_transfer, Mask.Glow, 6);
                _front = fx.Pool(_transfer, 6, Mask.Smoke, 7);
                _flecks = fx.Pool(_transfer, 7, Mask.Spark, 9);
                Hide();
            }

            internal void Bind(RangeHazardSite site, ModuleInstance module)
            {
                _site = site;
                _active = true;
                _at.localPosition = new Vector2(3 * site.Position.X, 2 * site.Position.Deck);
                _seed = .714f * site.Position.X + .514f * site.Position.Deck;
                _width = module.Definition.Size.Width * 3;
                _height = module.Definition.Size.Height * 2;

                // Start just inside the receiving boundary. The source cell is
                // supplied by the hazard solver. Visual adjacency grants no path.
                _inlet = new Vector2(.51f * _width, .68f * _height);
                if ((site.From ?? site.SmokeFrom) is GridPosition source)
                {
                    int dx = source.X - site.Position.X, dy = source.Deck - site.Position.Deck;
                    if (dy < 0 || dy >= module.Definition.Size.Height)
                        _inlet = new Vector2(Mathf.Clamp(3 * dx + 1.5f, .52f, _width - .52f),
                            dy < 0 ? .29f : _height - .23f);
                    else
                        _inlet = new Vector2(dx < 0 ? .18f : _width - .18f, 2 * dy + 1.21f);
                }
            }

            internal void Hide()
            {
                _active = false;
                Visible(_at, false);
            }

            internal void Sample(float time, float age, bool cut)
            {
                if (!_active) return;
                bool entering = (_site.Spread || _site.SmokeFrom.HasValue) && age >= 0 && age < .85f;
                bool hit = _site.Blast && age >= 0 && age < .54f;
                if (!Visible(_at, _site.Smoke > 0 || entering || hit)) return;
                float density = Mathf.Clamp01(_site.Smoke / 8f);
                float heat = Mathf.Clamp01(_site.Fire / 6f);
                float elapsed = time + _seed;
                for (int i = 0; i < _cloud.Length; i++)
                {
                    float f = Mathf.Repeat(.39f * elapsed + i * .381f, 1);
                    float u = (i + .5f) / _cloud.Length;
                    float swell = Mathf.Sin(f * Mathf.PI);
                    float alpha = density > 0 ? (.27f + .62f * density) * (.44f + .56f * swell) : 0;
                    float c = .488f - density * .321f + .063f * (i % 3);
                    float x = _width * (.029f + .94f * u) + .114f * Mathf.Cos(4 * elapsed + i);
                    float y = _height - .31f - (.91f - .51f * f) * density * (i % 2 == 0 ? .91f : .396f);
                    float width = _width * (.28f + .162f * swell);
                    float height = .51f + density * .78f;
                    if (!cut)
                    {
                        x -= f * f * 1.137f;
                        y = .91f + (1.13f + 2.92f * density) * f;
                        width = height = 1.04f + density * 1.22f + f * 1.79f;
                        alpha *= swell * .81f;
                    }
                    if (entering)
                    {
                        float edge = _inlet.x < _width * .5f ? u : 1 - u;
                        alpha *= Mathf.Clamp01((age - edge * .47f) * 4.65f);
                    }
                    Draw(_cloud[i], new Vector2(x, y), cut ? 4 * Mathf.Sin(i + elapsed) : i * 31 + 67 * f,
                        width, height, new Color(c + heat * .125f, c * .961f, c * .893f, alpha));
                }
                if (!Visible(_transfer, entering || hit)) return;
                float progress = Mathf.Clamp01(age / (hit ? .54f : .85f));
                var source = hit && !_site.Spread ? new Vector2(.49f * _width, .48f * _height) : _inlet;
                var seat = new Vector2(_width - .58f, .485f);
                bool hot = hit || _site.Spread && _site.Fire > 0;
                var target = hot ? seat : new Vector2(.5f * _width, _height - .48f);
                var tip = Vector2.Lerp(source, target, progress * 1.31f);
                Draw(_flare, tip, 0, hit ? 4.33f : 2.36f, 2.26f,
                    new Color(1, .411f, .086f, hot ? 1 - progress : 0));
                for (int i = 0; i < _front.Length; i++)
                {
                    float f = Mathf.Clamp01(progress * 1.82f - i * .138f);
                    var p = Vector2.Lerp(source, target, f);
                    p.y += .44f * Mathf.Sin(f * Mathf.PI);
                    float hue = hot ? .77f * (1 - f) : 0;
                    Draw(_front[i], p, i * 115 + f * 52, .64f + f, .391f + .85f * f,
                        new Color(.254f + hue, .243f + .42f * hue, .194f,
                            .84f * Mathf.Sin(Mathf.PI * f)));
                }
                for (int i = 0; i < _flecks.Length; i++)
                {
                    float f = Mathf.Clamp01(progress * 1.47f - i * .076f);
                    float direction = hit ? (i - 3) * .064f : target.x < source.x ? -.13f : .13f;
                    var p = Vector2.Lerp(source, target, f) + new Vector2(f * direction,
                        (.18f + i * .126f) * Mathf.Sin(f * Mathf.PI));
                    Draw(_flecks[i], p, 67 - f * 134, .31f, .132f,
                        new Color(1, .767f, .311f, hot && f > 0 ? 1 - f : 0));
                }
            }
        }
    }
}
