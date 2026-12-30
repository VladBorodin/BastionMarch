using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationModel
    {
        private sealed class HullMarks : IDisposable
        {
            private readonly OperationHull _hull;
            private readonly bool _owner;
            private readonly Laminate _strip;
            private readonly Decals _atlas;
            private readonly LongGunEffects _fx;
            private readonly Transform _outside, _inside;
            private readonly List<Record> _marks = new();
            private readonly List<Annealing> _thermal = new();
            private readonly Ejecta[] _flashes = new Ejecta[6];
            private int _cursor, _next, _lastTick = -1;

            internal HullMarks(Transform parent, OperationHull hull, bool owner, Material flat, LongGunEffects fx)
            {
                _hull = hull;
                _owner = owner;
                _fx = fx;
                _strip = new Laminate(parent, hull, flat);
                _atlas = new Decals();
                _outside = Node(parent, "Operation scars");
                _inside = owner ? Node(parent, "Operation spall") : null;
                for (int i = 0; i < _flashes.Length; i++) _flashes[i] = new Ejecta(fx, i);
            }

            // The only read of changing scar data is gated by observation.
            // Retaining the object as a key cannot change an undisclosed frame.
            internal void Observe(float time, bool animate)
            {
                if (_lastTick == _hull.Tick && _cursor == _hull.Scars.Count) return;
                _lastTick = _hull.Tick;
                bool deformation = false;
                for (; _cursor < _hull.Scars.Count; _cursor++)
                {
                    var item = _hull.Scars[_cursor];
                    if (!item.External && !_owner) continue;
                    OpPanel panel = item.PanelId < 0 ? null : _hull.Panels[item.PanelId];
                    var record = new Record(item, panel, _marks.Count, _fx, item.External ? _outside : _inside);
                    _marks.Add(record);
                    if (item.External && panel != null)
                    {
                        _strip.Dent(item);
                        deformation = true;
                    }
                    if (!animate || item.Tick != _lastTick || item.Mark == OpMark.Patch) continue;
                    // A through-hit can leave several simultaneous concentric
                    // records (oxide, melt, hole). It has one point of origin.
                    bool duplicate = false;
                    foreach (var flash in _flashes)
                        if (flash.Same(item)) { duplicate = true; break; }
                    if (!duplicate) _flashes[_next++ % _flashes.Length].Emit(item, record.Outward, time);
                }
                if (deformation) _strip.Commit();
                foreach (var mark in _marks) mark.Read(time, _atlas);
            }

            internal void Contact(Vector2 point, Vector2 incoming, RangeWeapon weapon, float time)
            {
                foreach (var flash in _flashes)
                    if (flash.Same(point, _lastTick)) return;
                var hit = _flashes[_next++ % _flashes.Length];
                hit.Emit(point, -incoming, weapon, weapon == RangeWeapon.MachineGun ? .084f : .261f,
                    time, _lastTick, true, false, weapon == RangeWeapon.HighExplosive);
                hit.Sample(time, false);
            }

            internal void Sample(float time, bool cut, bool effects)
            {
                Visible(_outside, !cut);
                if (_inside != null) Visible(_inside, cut);
                if (!effects) return;
                int index = 0;
                foreach (var mark in _marks)
                {
                    if (cut == mark.External) continue;
                    float temperature = mark.At(time);
                    if (temperature < .05f) continue;
                    if (index == _thermal.Count) _thermal.Add(new Annealing(_fx, index));
                    _thermal[index++].Sample(mark, _atlas, temperature);
                }
                for (; index < _thermal.Count; index++) _thermal[index].Hide();
                foreach (var flash in _flashes) flash.Sample(time, cut);
            }

            public void Dispose() => _atlas.Dispose();

            private sealed class Record
            {
                private readonly OpScar _key;
                private readonly SpriteRenderer _paint;
                internal readonly bool External, Surface, Reverse;
                internal readonly int Id;
                internal readonly float Width, Height, Rotation;
                internal readonly Vector2 Point, Outward;
                internal OpMark Mark { get; private set; }
                private float _before, _goal, _at;
                private bool _ready;

                internal Record(OpScar scar, OpPanel panel, int id, LongGunEffects fx, Transform parent)
                {
                    _key = scar;
                    Id = id;
                    External = scar.External;
                    Surface = panel != null;
                    Vector2 direction = Local(scar.Direction).normalized;
                    Outward = Surface ? Local(panel.Normal) : External ? -direction : direction;
                    if (Outward.magnitude < .5f) Outward = new Vector2(0, 1);
                    Vector2 tangent = new(Outward.y, -Outward.x);
                    float radius = Mathf.Max(.091f, (float)scar.Size);
                    bool scrape = scar.Mark is OpMark.Scratch or OpMark.Ricochet;
                    float run = Vector2.Dot(tangent, direction);
                    // The atlas includes spalled edges and a soot halo. Its
                    // central opening occupies about one third of the width.
                    bool pierced = scar.Mark is OpMark.Hole or OpMark.Patch;
                    Width = radius * (scrape ? 9.17f : (pierced ? 5.538f : 3.881f) + .639f * Mathf.Abs(run));
                    Height = radius * (scrape ? 3.2f : pierced ? 5.538f : 3.891f);
                    Point = Local(scar.Point);
                    Rotation = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;
                    if (Surface)
                    {
                        Vector2 start = Local(panel.End), end = Local(panel.Start);
                        float segment = Vector2.Distance(start, end);
                        float limit = Mathf.Min(.39f * Width, segment * .48f);
                        float along = Vector2.Dot(Point - start, tangent);
                        float offset = scrape ? Width * .268f * run : 0;
                        float t = Mathf.Clamp(along + offset, limit, segment - limit);
                        // Crop at the exposed lip. A grazing trail stays on
                        // this panel instead of floating above the next deck.
                        Point += tangent * (t - along) - Outward * (.344f * Height);
                    }
                    _paint = fx.SpriteView(parent, Mask.Smoke, External ? 6 : 3);
                    _paint.gameObject.name = "Operation wound " + id;
                    Draw(_paint, Point, Rotation, Width, Height, Color.white);
                    _paint.flipX = Reverse = scrape && run < 0;
                }

                internal void Read(float time, Decals atlas)
                {
                    var mark = _key.Seal > 0 ? OpMark.Patch : _key.Mark;
                    if (!_ready || mark != Mark)
                    {
                        Mark = mark;
                        _paint.sprite = atlas.Plate(mark, Id, Surface);
                        _ready = true;
                    }
                    float heat = mark == OpMark.Patch ? 0 : Mathf.Clamp01((float)_key.Heat * .01f);
                    if (heat == _goal) return;
                    // Flash heating is immediate. Interpolate only a measured
                    // drop, down to the next published temperature, no further.
                    _before = heat >= _goal || mark == OpMark.Patch ? heat : At(time);
                    _goal = heat;
                    _at = time;
                }

                internal float At(float time) => Mathf.SmoothStep(_before, _goal, (time - _at) / .821f);
            }

            private sealed class Annealing
            {
                private readonly Transform _at;
                private readonly SpriteRenderer _halo, _lip;

                internal Annealing(LongGunEffects fx, int n)
                {
                    _at = Node(fx.Body, "Operation hot metal " + n);
                    _halo = fx.SpriteView(_at, Mask.Glow, 7);
                    _lip = fx.SpriteView(_at, Mask.Glow, 8);
                }

                internal void Hide() => Visible(_at, false);

                internal void Sample(Record mark, Decals atlas, float heat)
                {
                    Visible(_at, true);
                    _at.localPosition = mark.Point;
                    _at.localRotation = Angle(mark.Rotation);
                    var shape = atlas.Plate(mark.Mark, mark.Id, mark.Surface, true);
                    if (_lip.sprite != shape) _lip.sprite = shape;
                    _lip.flipX = mark.Reverse;
                    float strength = Mathf.SmoothStep(0, 1, heat * 1.458f);
                    float size = .64f + heat * 1.637f;
                    Draw(_halo, default, 0, mark.Width * size, mark.Height * size,
                        new Color(1, .092f + heat * .247f, .027f, heat * heat * .682f));
                    Draw(_lip, default, 0, mark.Width, mark.Height,
                        new Color(1, .033f + .86f * heat * heat, .033f + .609f * heat * heat * heat, strength));
                }
            }
        }
    }
}
