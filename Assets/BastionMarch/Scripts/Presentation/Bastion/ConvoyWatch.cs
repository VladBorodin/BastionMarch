using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// A ship's presentation clock. The watch partitions representatives of
    /// its existing teams without moving the brigades or changing their work.
    /// </summary>
    internal sealed partial class ConvoyWatch : IDisposable
    {
        private const double WatchDuration = 60;
        private readonly ShowcaseWatch _rooms = new();
        private readonly List<Member> _duty = new();
        private readonly List<Member> _rest = new();
        private readonly List<Messenger> _aisles = new();
        private HabitationPlan _plan;
        private double _elapsed, _inWatch;
        private int _rotation;
        private bool _alarm;

        internal int WatchIndex => _rotation & 1;
        internal int OnDuty => _duty.Count;
        internal int Resting => _rest.Count;

        private readonly struct Member
        {
            internal readonly string Label;
            internal readonly int Number;
            internal readonly BrigadeType Type;
            internal readonly ModuleInstance Post;

            internal Member(FirstMarchAssignment assignment, int place, int number)
            {
                Label = $"{assignment.Brigade.Number}.{place + 1}";
                Number = number;
                Type = assignment.Brigade.Type;
                Post = assignment.Current;
            }
        }

        internal void BeginLayout(FirstMarchScenario state, bool alarm)
        {
            Clear();
            _plan = state.Habitation;
            _alarm = alarm || state.Crew.Alert || !state.Battery.Assess().HasPower;
            _duty.Clear();
            _rest.Clear();
            int number = 0;
            foreach (var team in state.Crew.Assignments)
            {
                if (team.Current == null) continue;
                // Continue parity across odd-sized teams. Three-person crews
                // alternate 2/1 and 1/2 without losing their home station.
                for (int i = 0; i < team.Brigade.CurrentPersonnel; i++)
                {
                    var member = new Member(team, i, number++);
                    if (_alarm || (member.Number & 1) == WatchIndex)
                        _duty.Add(member);
                    else
                        _rest.Add(member);
                }
            }
        }

        internal void Post(Transform parent, ModuleInstance module, ShowcaseCrew people,
            Material sprites, bool lit)
        {
            int count = 0;
            foreach (var member in _duty)
                if (member.Post == module) count++;
            if (count == 0) return;

            float width = module.Definition.Size.Width * 3f;
            float spacing = Mathf.Min(width / count, 1.08f);
            float middle = module.Position.X * 3f + width * .5f;
            bool helm = module.Definition.Id == FirstMarchCatalog.HelmId;
            int seat = 0;
            foreach (var member in _duty)
            {
                if (member.Post != module) continue;
                float u = middle + (seat - (count - 1) * .5f) * spacing;
                if (helm && seat < 3)
                {
                    // The single wheel in FirstMarchInteriorArt is at (221,91).
                    // One operator grips it, the others keep the log and observe.
                    int pixel = seat switch { 0 => 176, 1 => 329, _ => 86 };
                    u = module.Position.X * 3f + pixel / 80f;
                }
                var figure = Figure(parent, "Watch " + member.Label, sprites);
                figure.transform.localPosition = new Vector3(u, module.Position.Deck * 2f + .55f, -.44f);
                figure.sprite = people.Get(member.Type);
                figure.flipX = u > middle;
                if (!lit) figure.color = new Color(.87f, .74f, .64f);
                Equip(figure, member, sprites, seat++);
            }
        }

        private static SpriteRenderer Figure(Transform parent, string name, Material sprites)
        {
            var figure = new GameObject(name, typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            figure.transform.SetParent(parent, false);
            figure.sharedMaterial = sprites;
            figure.sortingOrder = 4;
            return figure;
        }

        internal void Living(Transform parent, Material sprites, bool powered)
        {
            if (_alarm || !powered || Resting == 0) return;
            int placed = 0;
            SpriteRenderer Next()
            {
                // Rotate who is on laundry and mess duty every time a watch
                // comes round, independently of camera and layer changes.
                var member = _rest[(placed++ + _rotation / 2 * 5) % Resting];
                var actor = Figure(parent, "Resting " + member.Label, sprites);
                actor.color = (member.Number & 1) == 0 ? new Color(.82f, .94f, 1f) : Color.white;
                return actor;
            }

            foreach (var room in _plan.Rooms)
                if (placed < Resting && !room.Damaged && room.Kind != HabitationKind.Bunks)
                    _rooms.Seat(Next(), room, WatchIndex, 0);

            // Match the open bulkheads in ShowcaseLivingDeck. Only the leftmost
            // room of each connected run can start an aisle, so walkers never
            // intersect one another or pass through a washroom or a grille.
            foreach (var room in _plan.Rooms)
            {
                if (placed >= Resting || _aisles.Count == 3) break;
                if (!CanStart(room)) continue;
                var origin = room.Position;
                var left = _plan.RoomAt(new GridPosition(origin.X - 1, origin.Deck));
                var right = _plan.RoomAt(new GridPosition(origin.X + room.Width, origin.Deck));
                if (CanStart(left) || right == null || right.Damaged || right.Kind != HabitationKind.Bunks)
                    continue;
                _aisles.Add(new Messenger(Next(), room, right, _aisles.Count));
            }

            // Spread sleepers across the visible row, never reuse a bed.
            for (int slot = 0; slot < 8 && placed < Resting; slot++)
                foreach (var room in _plan.Rooms)
                    if (placed < Resting && !room.Damaged && room.Kind == HabitationKind.Bunks &&
                        slot < (room.Width == 2 ? 8 : 2))
                        _rooms.Seat(Next(), room, WatchIndex, slot);
            Draw(0);
        }

        private static bool CanStart(HabitationRoom room) => room != null && !room.Damaged &&
            room.Kind is HabitationKind.Bunks or HabitationKind.Utility;

        private readonly struct Messenger
        {
            private readonly SpriteRenderer _figure;
            private readonly float _start, _length, _floor, _pace, _offset;
            private readonly bool _linen;

            internal Messenger(SpriteRenderer figure, HabitationRoom left, HabitationRoom right, int index)
            {
                _figure = figure;
                _figure.sortingOrder = 5;
                _linen = left.Kind == HabitationKind.Utility || index == 2;
                _start = left.Position.X * 240 + (left.Kind == HabitationKind.Utility ? 193 : 145);
                _length = right.Position.X * 240 + (right.Width == 2 ? 407 : 154) - _start;
                _floor = left.Position.Deck * 2 + 13f / 80;
                _pace = 42 + 3 * index;
                _offset = 4.3f + index * 6.7f;
            }

            internal void Draw(ShowcaseWatch art, float time)
            {
                if (_figure == null) return;
                float travel = _length / _pace;
                float stop = _linen ? 4 : 7;
                float half = stop + travel;
                float t = (time + _offset) % (half * 2);
                bool returning = t >= half;
                if (returning) t -= half;
                bool moving = t >= stop;
                float distance = moving ? (t - stop) * _pace : 0;
                float x = _start + (returning ? _length - distance : distance);
                _figure.transform.localPosition = new Vector3(x / 80, _floor, -.46f);
                _figure.flipX = moving ? returning : !returning;
                _figure.sprite = art.AisleFrame(moving, _linen && (!moving || !returning), distance, t);
            }
        }

        internal void ChangeWatch()
        {
            if (_alarm) return;
            _inWatch = 0;
            _rotation++;
        }

        // A shift change asks the owner to rebuild the visible layer once.
        internal bool Tick(float seconds)
        {
            if (seconds <= 0) return false;
            _stationTime += seconds;
            foreach (var tool in _tools) tool.Draw((float)_stationTime);
            if (_alarm) return false;
            _elapsed += seconds;
            _inWatch += seconds;
            int shifts = (int)(_inWatch / WatchDuration);
            _inWatch -= shifts * WatchDuration;
            _rotation += shifts;
            Draw(seconds);
            return shifts > 0;
        }

        private void Draw(float seconds)
        {
            _rooms.Tick(seconds);
            foreach (var route in _aisles) route.Draw(_rooms, (float)_elapsed);
        }

        // The layout owner releases its GameObjects. A different view must
        // not reset this ship's watch, schedule or animation position.
        internal void Clear()
        {
            _aisles.Clear();
            _tools.Clear();
            _rooms.Clear();
        }

        public void Dispose()
        {
            Clear();
            _duty.Clear();
            _rest.Clear();
            _plan = null;
            _rooms.Dispose();
            ReleaseTools();
        }
    }
}
