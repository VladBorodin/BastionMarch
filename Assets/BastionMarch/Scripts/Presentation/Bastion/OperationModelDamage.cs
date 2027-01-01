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
            private readonly Transform _outside, _inside, _root, _chassis;
            private readonly ShowcaseExterior.OperationSkin _skin;
            private readonly ShowcaseExterior.OperationWeapons _arms;
            private readonly List<Record> _marks = new();
            private readonly Dictionary<int, Record> _observed = new();
            private readonly List<Annealing> _thermal = new();
            private readonly Ejecta[] _flashes = new Ejecta[6];
            private int _cursor, _next, _lastTick = -1;

            internal HullMarks(Transform parent, OperationHull hull, bool owner, Material flat, LongGunEffects fx,
                ShowcaseExterior.OperationWeapons arms, ShowcaseExterior.OperationSkin skin, Transform chassis)
            {
                _root = parent;
                _arms = arms;
                _skin = skin;
                _chassis = chassis;
                _hull = hull;
                _owner = owner;
                _fx = fx;
                _strip = new Laminate(parent, hull, flat);
                _atlas = new Decals();
                _outside = Node(parent, "Operation scars");
                _inside = owner ? Node(parent, "Operation spall") : null;
                for (int i = 0; i < _flashes.Length; i++) _flashes[i] = new Ejecta(fx, i);
            }

            internal bool HasSurface(int index) => _observed.TryGetValue(index, out var r) && r.HasMetal;

            internal bool TryPosition(int scarIndex, out Vector2 position)
            {
                position = default;
                if (!_observed.TryGetValue(scarIndex, out var record) || !record.Shown) return false;
                position = record.Point;
                return true;
            }

            private Transform Part(OpScar item)
            {
                if (item.Surface == OpSurface.Mast) return _skin.MastAt(item.RoomId);
                if (item.Surface == OpSurface.Drive) return _chassis;
                if (item.Surface is OpSurface.Base or OpSurface.Barrel && (uint)item.StationId < _hull.Posts.Count)
                    return _arms.Metal(item.StationId, item.Surface == OpSurface.Barrel);
                return null;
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
                    var part = Part(item);
                    // Legacy replays can contain coarse equipment hits with
                    // no corresponding steel. Do not invent a floating wound.
                    if (item.External && panel == null && !part) continue;
                    var record = new Record(item, panel, _marks.Count, _fx, item.External ? _outside : _inside,
                        _root, part);
                    _marks.Add(record);
                    _observed.Add(_cursor, record);
                    if (item.External && panel != null)
                    {
                        _strip.Dent(item);
                        deformation = true;
                    }
                    if (!record.HasMetal || !animate || item.Tick != _lastTick || item.Mark == OpMark.Patch) continue;
                    // A through-hit can leave several simultaneous concentric
                    // records (oxide, melt, hole). It has one point of origin.
                    bool duplicate = false;
                    foreach (var flash in _flashes)
                        if (flash.Same(item)) { duplicate = true; break; }
                    if (!duplicate) _flashes[_next++ % _flashes.Length].Emit(item, record.Outward,
                        record.Attached ? record.Point : Local(item.Point), time);
                }
                if (deformation) _strip.Commit();
                foreach (var mark in _marks) mark.Read(time, _atlas);
            }

            internal void Contact(Vector2 point, Vector2 incoming, RangeWeapon weapon, float time)
            {
                // A historical bounding box could report a hit in empty air.
                // The fallback for rounds traversing an existing hole must
                // not bring that rejected contact back as a second flash.
                for (int i = _cursor - 1; i >= 0; i--)
                {
                    var item = _hull.Scars[i];
                    if (item.Tick != _lastTick) break;
                    if (item.External && Vector2.Distance(point, Local(item.Point)) < .053f) return;
                }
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
                int index = 0;
                foreach (var mark in _marks)
                {
                    if (cut == mark.External) continue;
                    mark.Follow(_root);
                    if (!effects || !mark.Shown) continue;
                    float temperature = mark.At(time);
                    if (temperature < .05f) continue;
                    if (index == _thermal.Count) _thermal.Add(new Annealing(_fx, index));
                    _thermal[index++].Sample(mark, temperature);
                }
                for (; index < _thermal.Count; index++) _thermal[index].Hide();
                if (effects) foreach (var flash in _flashes) flash.Sample(time, cut);
            }

            public void Dispose()
            {
                foreach (var mark in _marks) mark.ReleasePrint();
                _atlas.Dispose();
            }

            private sealed class Record
            {
                private readonly OpScar _key;
                private readonly SpriteRenderer _paint;
                private readonly MetalPrint _print;
                private readonly Transform _attachment;
                private readonly Vector2 _anchor, _axis;
                private Sprite _cold;
                internal readonly bool External, Surface, Reverse;
                internal readonly int Id;
                internal readonly float Width, Height;
                internal readonly Vector2 Outward;
                internal Vector2 Point { get; private set; }
                internal float Rotation { get; private set; }
                internal Sprite Lip { get; private set; }
                internal bool Attached { get; }
                internal bool HasMetal => _print == null || !_print.Empty;
                internal bool Shown => _paint && _paint.enabled && _paint.gameObject.activeInHierarchy && _paint.sprite;
                internal OpMark Mark { get; private set; }
                private float _before, _goal, _at;
                private bool _ready;

                internal Record(OpScar scar, OpPanel panel, int id, LongGunEffects fx, Transform parent,
                    Transform root, Transform part)
                {
                    _key = scar;
                    Id = id;
                    External = scar.External;
                    Surface = panel != null;
                    Vector2 direction = Local(scar.Direction).normalized;
                    Outward = Surface ? Local(panel.Normal) : External ? -direction : direction;
                    Point = Local(scar.Point);
                    if (part)
                    {
                        Attached = true;
                        // The collision is in unrecoiled metres. The carriage
                        // mesh, by contrast, has its own longitudinal scale.
                        // Resolve the part axes without applying that scale twice.
                        var frame = MetalPrint.ToHull(part, root);
                        Vector2 x = frame.MultiplyVector(Vector3.right).normalized;
                        Vector2 y = new(-x.y, x.x);
                        Vector2 Along(OpPoint v) => x * (float)v.X + y * (float)v.Y;
                        Point = (Vector2)frame.MultiplyPoint3x4(Vector3.zero) + Along(scar.SurfacePoint);
                        Outward = Along(scar.SurfaceNormal).normalized;
                        direction = Along(scar.SurfaceDirection).normalized;
                    }
                    if (Outward.magnitude < .5f) Outward = new Vector2(0, 1);
                    Vector2 tangent = new(Outward.y, -Outward.x);
                    float radius = Mathf.Max(.091f, (float)scar.Size);
                    bool scrape = scar.Mark is OpMark.Scratch or OpMark.Ricochet;
                    float run = Vector2.Dot(tangent, direction);
                    Reverse = scrape && run < 0;
                    // The atlas includes spalled edges and a soot halo. Its
                    // central opening occupies about one third of the width.
                    bool pierced = scar.Mark is OpMark.Hole or OpMark.Patch;
                    Width = radius * (scrape ? 9.17f : (pierced ? 5.538f : 3.881f) + .639f * Mathf.Abs(run));
                    Height = radius * (scrape ? 3.2f : pierced ? 5.538f : 3.891f);
                    Rotation = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;
                    if (part)
                    {
                        float depth = scar.Surface == OpSurface.Drive ? .64f : Mathf.Max(.074f, (float)scar.SurfaceDepth);
                        Height = Mathf.Min(Height, depth * 1.68f);
                        Width = Mathf.Min(Width, depth * (scrape ? 5.2f : 3.68f));
                        Point -= Outward * (.234f * Height);
                        _print = MetalPrint.Project(root, part, scar.Surface == OpSurface.Drive,
                            Point, Rotation, Reverse ? -Width : Width, Height, out _attachment);
                        var local = MetalPrint.ToHull(_attachment, root).inverse;
                        _anchor = local.MultiplyPoint3x4(Point);
                        _axis = local.MultiplyVector(tangent);
                    }
                    else if (Surface)
                    {
                        Vector2 start = Local(panel.End), end = Local(panel.Start);
                        float a = Vector2.Dot(start - Point, tangent);
                        float b = Vector2.Dot(end - Point, tangent);
                        float offset = scrape ? Mathf.Clamp(Width * .268f * run, Mathf.Min(a, b), Mathf.Max(a, b)) : 0;
                        Point += tangent * offset - Outward * (.344f * Height);
                        float scale = Reverse ? -Width : Width;
                        _print = MetalPrint.Panel((a - offset) / scale, (b - offset) / scale);
                    }
                    _paint = fx.SpriteView(parent, Mask.Smoke, External ? 6 : 3);
                    _paint.gameObject.name = "Operation wound " + id;
                    Draw(_paint, Point, Rotation, Width, Height, Color.white);
                    _paint.flipX = Reverse;
                }

                internal void Follow(Transform root)
                {
                    if (!Attached) return;
                    _paint.enabled = _attachment && _attachment.gameObject.activeInHierarchy;
                    if (!_paint.enabled) return;
                    var frame = MetalPrint.ToHull(_attachment, root);
                    Point = frame.MultiplyPoint3x4(_anchor);
                    var axis = frame.MultiplyVector(_axis);
                    Rotation = Mathf.Atan2(axis.y, axis.x) * Mathf.Rad2Deg;
                    Draw(_paint, Point, Rotation, Width, Height, Color.white);
                }

                internal void ReleasePrint()
                {
                    if (_print == null || !_ready) return;
                    Release(_cold);
                    Release(Lip);
                }

                internal void Read(float time, Decals atlas)
                {
                    var mark = _key.Seal > 0 ? OpMark.Patch : _key.Mark;
                    if (!_ready || mark != Mark)
                    {
                        ReleasePrint();
                        Mark = mark;
                        var paint = atlas.Plate(mark, Id, Surface);
                        var lip = atlas.Plate(mark, Id, Surface, true);
                        _cold = _print != null ? _print.Crop(paint) : paint;
                        _paint.sprite = _cold;
                        Lip = _print != null ? _print.Crop(lip) : lip;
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

                internal void Sample(Record mark, float heat)
                {
                    Visible(_at, true);
                    _at.localPosition = mark.Point;
                    _at.localRotation = Angle(mark.Rotation);
                    if (_lip.sprite != mark.Lip) _lip.sprite = mark.Lip;
                    _lip.flipX = mark.Reverse;
                    float strength = Mathf.SmoothStep(0, 1, (heat - .045f) * 1.85f);
                    float size = .79f + heat * 1.31f;
                    float incandescent = Mathf.SmoothStep(0, 1, (heat - .24f) / .76f);
                    // Thin steel receives its spill light from the hull shader.
                    // A broad unmasked halo would float across a barrel gap.
                    if (mark.Attached) _halo.enabled = false;
                    else Draw(_halo, default, 0, mark.Width * size, mark.Height * size,
                        new Color(1, .059f + heat * .247f, .027f, heat * heat * .49f));
                    Draw(_lip, default, 0, mark.Width, mark.Height,
                        new Color(1, .037f + .866f * incandescent, .015f + .642f * incandescent * incandescent, strength));
                }
            }
        }
    }
}
