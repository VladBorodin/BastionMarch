using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    // Behind each safe post there may be a second row. Its shape belongs to
    // this blueprint; changing layers only changes which row is projected.
    internal sealed class OperationWatch : IDisposable
    {
        private readonly OperationHull _hull;
        private readonly ShowcaseWatch _watch = new();
        private readonly List<Furniture> _spaces = new();
        private readonly HabitationKind?[] _plan;
        private readonly bool[] _rest, _damaged;
        private readonly List<int> _off = new();
        private readonly List<SpriteRenderer> _figures = new();
        private Transform _body;
        private int _rotation = int.MinValue, _tick = -1;
        private bool _refresh = true;
        private float _elapsed;
        private SpriteRenderer _orderly;
        private OpRoom _aisle;
        internal int Resting => _off.Count;
        internal bool IsResting(OpPerson p) => _rest[p.Id - 1];

        private sealed class Furniture
        {
            internal readonly OpRoom Room;
            internal readonly LivingFittings Layout;
            internal SpriteRenderer Image;

            internal Furniture(OpRoom room)
            {
                Room = room;
                Layout = new LivingFittings(room);
            }
        }

        internal OperationWatch(OperationHull hull)
        {
            _hull = hull;
            _rest = new bool[hull.Crew.People.Count];
            _damaged = new bool[hull.Rooms.Count];
            _plan = new HabitationKind?[hull.Rooms.Count];
            foreach (var room in hull.Rooms)
            {
                if (!room.Habitat.HasValue) continue;
                _plan[room.Id] = room.Habitat;
                _spaces.Add(new Furniture(room));
            }
        }

        internal string Habitat(int id) => id < 0 || id >= _plan.Length ? null :
            _hull.Rooms[id].IsCabin ? "Cabin" : _plan[id]?.ToString();

        internal bool Schedule(int rotation)
        {
            if (_rotation == rotation && _tick == _hull.Tick) return false;
            _rotation = rotation;
            _tick = _hull.Tick;
            _refresh = true;
            _off.Clear();
            Array.Clear(_rest, 0, _rest.Length);
            foreach (var room in _hull.Rooms)
                _damaged[room.Id] = room.Hp * 2 < room.MaxHp || room.Fire > 0 || room.Smoke > 3;
            if (rotation < 0) return true;
            int parity = 0;
            foreach (var team in _hull.Crew.Teams)
            {
                if (team.Ready < 2) continue;
                foreach (var p in team.People)
                {
                    if (!p.Ready || p.Room != team.Room) continue;
                    if ((parity++ & 1) == (rotation & 1)) continue;
                    _rest[p.Id - 1] = true;
                    _off.Add(p.Id);
                }
            }
            return true;
        }

        internal void Display(Transform parent, ShowcaseInterior kit, Material steel, Material sprites,
            float dt, bool visible, bool power)
        {
            if (_rotation >= 0) _elapsed += dt;
            _watch.Tick(dt);
            if (!visible)
            {
                if (_body) Visible(_body, false);
                return;
            }
            if (!_body)
            {
                _body = Node(parent, "Operation habitation");
                ShowcaseRooms.OperationLiving(_body, _hull, _plan, steel);
                foreach (var item in _spaces)
                {
                    var room = item.Room;
                    var r = Figure(room.IsCabin ? "Watch cabin" : "Living " + room.Habitat, sprites, 1);
                    r.transform.localPosition = new Vector3((float)room.Center.X, (float)room.Center.Y, .02f);
                    item.Image = r;
                }
            }
            Visible(_body, true);
            foreach (var item in _spaces)
            {
                bool broken = _damaged[item.Room.Id];
                item.Image.sprite = kit.Living(item.Layout, power && !broken, broken);
            }
            if (_refresh)
            {
                Seat(sprites);
                _refresh = false;
                _watch.Tick(0);
            }
            if (_orderly != null) Walk();
        }

        private SpriteRenderer Figure(string name, Material sprites, int order)
        {
            var tr = Node(_body, name);
            tr.gameObject.layer = _body.gameObject.layer;
            var sprite = tr.gameObject.AddComponent<SpriteRenderer>();
            sprite.sharedMaterial = sprites;
            sprite.sortingOrder = order;
            return sprite;
        }

        private void Seat(Material sprites)
        {
            _watch.Clear();
            foreach (var actor in _figures) actor.enabled = false;
            _orderly = null;
            int placed = 0;
            SpriteRenderer Next()
            {
                int id = _off[(placed + _rotation / 2 * 3) % Resting];
                if (_figures.Count == placed) _figures.Add(Figure("Resting", sprites, 4));
                var actor = _figures[placed++];
                actor.name = "Resting " + id;
                actor.enabled = true;
                actor.color = (id & 1) == 1 ? new Color(.84f, .95f, 1) : Color.white;
                return actor;
            }

            // One linen runner stays inside a single bunk passage. No shortcut
            // through a sanitary bulkhead or across the outline of the hull.
            if (Resting != 0)
                foreach (var room in _hull.Rooms)
                    if (_plan[room.Id] == HabitationKind.Bunks && room.Width >= 2 && !_damaged[room.Id])
                    {
                        _aisle = room;
                        _orderly = Next();
                        break;
                    }
            // Staff the mess and hygiene stations before filling the visible
            // berths. Each anchor belongs to the actual room-wide sprite.
            foreach (var item in _spaces)
            {
                if (item.Layout.Kind == HabitationKind.Bunks || _damaged[item.Room.Id]) continue;
                for (int i = 0; i < item.Layout.Seats && placed < Resting; i++)
                    SeatAt(item, i);
            }
            for (int slot = 0; slot < LivingFittings.MaxBeds && placed < Resting; slot++)
                foreach (var item in _spaces)
                {
                    if (placed == Resting) break;
                    if (item.Layout.Kind != HabitationKind.Bunks || _damaged[item.Room.Id] || slot >= item.Layout.Seats)
                        continue;
                    SeatAt(item, slot);
                }

            void SeatAt(Furniture item, int slot)
            {
                var room = item.Room;
                int shift = _rotation & 1;
                int seat = (slot + room.X + room.Y + shift) % item.Layout.Seats;
                _watch.Seat(Next(), item.Layout.Kind, room.X, room.Y, room.Width, shift, seat,
                    item.Layout.Anchor(seat));
            }
        }

        private void Walk()
        {
            float length = _aisle.Width * 240 - 130;
            const float pace = 43;
            float leg = length / pace + 3;
            float t = Mathf.Repeat(_elapsed + 5, leg * 2);
            bool back = t >= leg;
            if (back) t -= leg;
            float distance = Mathf.Min(length, pace * t);
            float x = _aisle.X * 3 + (65 + (back ? length - distance : distance)) / 80;
            _orderly.transform.localPosition = new Vector3(x, _aisle.Y * 2 + 13f / 80, -.54f);
            _orderly.flipX = back;
            _orderly.sprite = _watch.AisleFrame(distance < length, !back, distance, t);
        }

        public void Dispose() => _watch.Dispose();
    }

    internal static partial class ShowcaseRooms
    {
        internal static void OperationLiving(Transform parent, OperationHull hull, HabitationKind?[] plan, Material steel)
        {
            var b = new ShowcaseBatch();
            if (hull.Design != null) ShowcaseExterior.SectionFrames(parent, hull, steel);
            foreach (var room in hull.Rooms)
            {
                float x = room.X * 3, y = room.Y * 2, width = room.Width * 3;
                if (hull.Design != null && room.Role == OpRole.Shaft) continue;
                if (plan[room.Id].HasValue) Wall(b, x, y, width, true, false);
                else if (room.Role == OpRole.Shaft) Winders(b, x, y, width);
                else
                {
                    // Conceal the service pipes of the structural rear wall
                    // behind one continuous liner, just aft of the shutter ribs.
                    if (hull.Design != null) b.Rect(x, y, width, 2, .40f, 0x151c1e);
                    for (int i = 0; i < room.Width; i++) Grille(b, x + 3 * i, y, true);
                }
                if (hull.Design == null)
                {
                    Rail(b, x, y, width);
                    Rail(b, x, y + 2, width);
                    EndCap(b, x, y);
                    EndCap(b, x + width, y);
                }
            }
            b.Finish(parent, "Living bulkheads", steel);
        }
    }
}
