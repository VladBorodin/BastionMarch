using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class RangeFx
    {
        private readonly List<Watch> _watch = new();
        private readonly List<Station> _stations = new();
        private readonly List<Fire> _fires = new();
        private FirstMarchBattery _own;
        private RangeFireReport _report;
        private DamageControlReport _repair;
        private RangeHazardReport _hazards;
        private Sprite _cover;
        private Welding _welder;
        private float _phaseStart;
        private int _phase = -1;

        // Only called on the home projection. Keep the report immutable and
        // bind the actual installed modules once per assembly, not per frame.
        internal void Damage(RangeFireReport fires, DamageControlReport repair, FirstMarchBattery equipment,
            RangeHazardReport hazards = null)
        {
            if (_fx.Disposed) return;
            if (_own != equipment)
            {
                foreach (var station in _stations) station.Hide();
                _stations.Clear();
                _lastSurvey = _phase = -1;
                _own = equipment;
                BindHazards();
                foreach (var module in equipment.Hull.Modules)
                    _stations.Add(new Station(_fx, module));
                _welder ??= new Welding(_fx);
                Reserve(4);
            }
            _report = fires;
            _repair = repair;
            if (!ReferenceEquals(_hazards, hazards))
            {
                _hazards = hazards;
                ReadHazards();
            }
            // Simulation resolves the whole phase before the replay reaches
            // the projectile. Preserve the last disclosed state until Damage
            // is called again at contact, including during a camera change.
            if (_lastSurvey != repair.Phase)
                foreach (var station in _stations) station.Capture();
            Inspect(equipment, repair.Phase);
            Reserve(fires.Sites.Count);
        }

        private void Reserve(int count)
        {
            while (_fires.Count < count) _fires.Add(new Fire(_fx, _fires.Count, _flat));
        }

        // Rebind after the cutaway is rebuilt. Watch and In cover are the
        // scene labels assigned by ShowcaseRooms.March to visible members,
        // never translated UI labels or invented representatives.
        internal void Crew(Transform rooms, ShowcaseCrew people)
        {
            if (_fx.Disposed) return;
            RestoreCrew();
            _watch.Clear();
            if (rooms == null) return;
            _cover = people.Cover();
            for (int i = 0; i < rooms.childCount; i++)
            {
                var child = rooms.GetChild(i);
                string name = child.gameObject.name;
                if (!name.StartsWith("Watch ", StringComparison.Ordinal) &&
                    !name.StartsWith("In cover ", StringComparison.Ordinal)) continue;
                if (!int.TryParse(name.AsSpan(name.LastIndexOf(' ') + 1), out var number)) continue;
                var sprite = child.GetComponent<SpriteRenderer>();
                if (sprite == null) continue;
                int rank = 0;
                foreach (var other in _watch)
                    if (other.Number == number) rank++;
                _watch.Add(new Watch(sprite, number, rank));
            }
            DamageFrame();
        }

        private void RestoreCrew()
        {
            foreach (var w in _watch) w.Restore();
        }

        private sealed class Watch
        {
            internal readonly int Number, Rank;
            private readonly SpriteRenderer _member;
            private readonly Sprite _rest;
            private readonly bool _facingLeft;
            internal readonly Vector3 At;
            private bool _changed;
            internal bool InCare { get; private set; }
            internal bool Valid => _member != null;
            internal Watch(SpriteRenderer member, int number, int rank)
            {
                _member = member;
                At = member.transform.localPosition;
                Number = number;
                Rank = rank;
                _rest = member.sprite;
                _facingLeft = member.flipX;
            }

            internal void Shelter(Sprite cover, float x)
            {
                if (!Valid || InCare) return;
                _changed = true;
                _member.sprite = cover;
                _member.transform.localPosition = new Vector3(x, At.y, At.z);
            }

            internal void Dress(Sprite pose, bool severe)
            {
                if (!Valid) return;
                _changed = true;
                InCare = severe;
                _member.sprite = pose;
                _member.transform.localPosition = At;
            }

            internal void Attend(Sprite pose, float x, bool left)
            {
                Shelter(pose, x);
                _member.flipX = left;
            }

            internal void Restore()
            {
                if (!_changed || !Valid) return;
                _changed = InCare = false;
                _member.transform.localPosition = At;
                _member.sprite = _rest;
                _member.flipX = _facingLeft;
            }
        }

        private void DamageFrame()
        {
            if (_own == null) return;
            if (_repair.Phase != _phase)
            {
                _phase = _repair.Phase;
                _phaseStart = _time;
                _showEvents = _enabled;
                if (_showEvents && _hazards?.Detonated == true) _magazine.Detonate(_time);
            }
            RestoreCrew();
            if (!_enabled) return;
            float since = _time - _phaseStart;
            HazardFrame(since);
            if (_cutaway && since >= 0 && since < .641f)
            {
                for (int i = 0; i < _repair.Hits.Count; i++)
                {
                    int number = _repair.Hits[i].TeamNumber;
                    foreach (var w in _watch)
                        if (w.Number == number) w.Shelter(_cover, w.At.x);
                }
            }

            for (int i = 0; i < _fires.Count; i++)
            {
                if (i >= _report.Sites.Count)
                {
                    _fires[i].Hide();
                    continue;
                }
                var fire = _report.Sites[i];
                if (!_own.Hull.TryGetModule(fire.ModuleId, out var module))
                {
                    _fires[i].Hide();
                    continue;
                }
                float x = 3 * module.Position.X, y = 2 * module.Position.Deck;
                float width = 3 * module.Definition.Size.Width;
                Vector2 seat = new(x + width - .581f, y + .414f);
                Vector2? nozzle = null;
                if (_cutaway && fire.Fighting && !fire.Destroyed)
                {
                    int j = 0;
                    foreach (var w in _watch)
                    {
                        if (w.Number != fire.TeamNumber || !w.Valid || w.InCare || w.At.x < x || w.At.x > x + width ||
                            w.At.y < y || w.At.y > y + 2) continue;
                        float pos = seat.x - .941f - j * .531f;
                        pos = Mathf.Max(pos, x + .284f);
                        w.Shelter(_cover, pos);
                        if (j++ == 0) nozzle = new Vector2(pos + .142f, w.At.y + .018f);
                    }
                }
                _fires[i].Sample(fire, seat, nozzle, _time, since, _cutaway, Ignition(fire.ModuleId, since));
            }
            foreach (var station in _stations) station.Sample(_time, _cutaway);
            bool work = _repair.State == DamageControlState.Repairing ||
                _repair.State == DamageControlState.Stabilizing && _repair.RemainingSteps == 0;
            if (work && _hazards?.SealTarget == null && _repair.TargetId is Guid target &&
                _own.Hull.TryGetModule(target, out var post))
            {
                var at = new Vector2((post.Position.X + .5f * post.Definition.Size.Width) * 3,
                    post.Position.Deck * 2 + (_cutaway ? .853f : .671f));
                _welder.Sample(at, _time);
            }
            else _welder.Hide();
        }

        // Faults vent grey smoke. Flames are reserved strictly for reported
        // fires and the temporary ignition effect at a point of impact.
        private sealed class Station
        {
            private readonly ModuleInstance _module;
            private readonly SpriteRenderer _vent, _glint;
            private readonly Vector2 _at;
            private float _loss;

            internal Station(LongGunEffects fx, ModuleInstance module)
            {
                _module = module;
                _at = new Vector2((module.Position.X + .49f * module.Definition.Size.Width) * 3,
                    module.Position.Deck * 2 + .98f);
                _vent = fx.SpriteView(fx.Body, Mask.Smoke, 3);
                _glint = fx.SpriteView(fx.Body, Mask.Spark, 4);
            }
            internal void Hide() => _vent.enabled = _glint.enabled = false;
            internal void Capture() =>
                _loss = 1 - _module.CurrentDurability / (float)_module.Definition.MaxDurability;

            internal void Sample(float time, bool cut)
            {
                float loss = _loss;
                if (loss <= 0)
                {
                    if (_vent.enabled || _glint.enabled) Hide();
                    return;
                }
                float t = Mathf.Repeat(time * .65f + _at.x * .712f + _at.y, 1);
                float r = (cut ? .481f : 1.651f) * (.742f + t) * (.613f + loss);
                float a = Mathf.Sin(t * Mathf.PI) * loss;
                var pos = _at + new Vector2(-.531f * t * t, t * (cut ? .426f : 2.19f));
                Draw(_vent, pos, 167 * t, r, r, new Color(.169f, .159f, .138f, a));
                Draw(_glint, _at + new Vector2(.275f * t, .719f * t - t * t), 28 - 92 * t,
                    .371f, .116f, new Color(1, .779f, .362f, loss < .56f ? 0 : 1 - t));
            }
        }

        private sealed class Welding
        {
            private readonly Transform _at;
            private readonly SpriteRenderer _light, _arc;
            private readonly SpriteRenderer[] _sparks;

            internal Welding(LongGunEffects fx)
            {
                _at = Node(fx.Body, "Range repair");
                _light = fx.SpriteView(_at, Mask.Glow, 9);
                _arc = fx.SpriteView(_at, Mask.Glow, 11);
                _sparks = fx.Pool(_at, 7, Mask.Spark, 10);
                Hide();
            }

            internal void Hide() => Visible(_at, false);

            internal void Sample(Vector2 at, float time)
            {
                Visible(_at, true);
                float x = .362f * Mathf.Cos(3 * time);
                _at.localPosition = at + new Vector2(x, .18f * x);
                float pulse = .754f + .246f * Mathf.Sin(38.63f * time);
                Draw(_light, default, 0, 1.95f, 1.76f, new Color(.359f, .742f, 1, pulse));
                Draw(_arc, default, 0, .471f, .49f, White(1));
                for (int i = 0; i < _sparks.Length; i++)
                {
                    float t = Mathf.Repeat(time * 2.94f + i * .418f, 1);
                    float v = .237f * (i - 3);
                    var p = new Vector2(v * t, t * (.919f - 1.724f * t));
                    float a = Mathf.Atan2(.919f - 3.448f * t, v) * Mathf.Rad2Deg;
                    Draw(_sparks[i], p, a, .215f, .104f, new Color(1, .754f, .331f, 1 - t));
                }
            }
        }
    }
}
