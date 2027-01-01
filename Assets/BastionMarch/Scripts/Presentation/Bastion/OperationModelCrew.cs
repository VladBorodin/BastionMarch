using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationModel
    {
        private sealed partial class Interior
        {
            private void SnapshotRoster()
            {
                foreach (var bay in _bays) bay.Occupants = 0;
                foreach (var team in _parties) team.Reset(this);
                // Roster IDs survive a refit. Personnel in reserve or in the
                // roll of honour no longer have a station or an actor on board.
                foreach (var person in _crew) person?.Read(this);
                foreach (var person in _crew) person?.Allocate(this);
                foreach (var team in _parties) team.Formation(this);
                foreach (var person in _crew) person?.Route(this);
            }

            private sealed class Person
            {
                private readonly OpPerson _member;
                private readonly Party _team;
                private readonly BrigadeType _trade;
                private OpHealth _health;
                private bool _visible, _carried, _specialist, _left;
                private bool _betweenDecks;
                private Party _carrier;
                private int _room, _from, _index;
                private Vector2 _start, _end;
                private float _portal, _length, _offset;
                private SpriteRenderer _figure, _shadow, _contact;
                internal Vector2 Location => _end;
                internal Vector2 At { get; private set; }

                internal Person(OpPerson member, Party team)
                {
                    _member = member;
                    _team = team;
                    _trade = team.Trade;
                }

                internal void Read(Interior view)
                {
                    _health = _member.Health;
                    bool previouslyVisible = _visible;
                    _visible = !_member.Outside && !view._living.IsResting(_member) && (_member.Alive ||
                        _member.DeathTick == view._hull.Tick && _member.DeathSortie == view._hull.Crew.Sorties);
                    _specialist = _carried = false;
                    _betweenDecks = false;
                    _carrier = null;
                    if (!_visible) return;
                    _room = _member.Room;
                    _from = _member.From;
                    _index = view._bays[_room].Occupants++;
                    _start = previouslyVisible && view._tick >= 0 ? _end : Local(view._bays[_from].Room.Center);
                    if (_member.Ready) _team.Enlist(this, _room);
                }

                internal void Allocate(Interior view)
                {
                    if (!_visible) return;
                    var bay = view._bays[_room];
                    _end = Local(bay.Room.Center);
                    if (_team.Duty == OpDuty.Watch && bay.Room.Role is not (OpRole.Shaft or OpRole.Hull))
                        _end.x = (float)bay.Room.Min.X + bay.Station(_index);
                    else
                    {
                        float width = bay.Room.Width * 3;
                        float gap = Mathf.Min(1.63f, (width - .98f) / Mathf.Max(1, bay.Occupants - 1));
                        _end.x += (_index - .5f * (bay.Occupants - 1)) * gap;
                    }
                    _left = bay.Occupants > 1 ? _index % 2 == 1 : (_member.Id & 1) != 0;
                    _offset = 0;
                }

                internal void Place(Interior view, float x, bool left, bool work, float offset = 0)
                {
                    var r = view._bays[_room].Room;
                    _end.x = Mathf.Clamp(x, (float)r.Min.X + .33f, (float)r.Max.X - .33f);
                    _offset = offset;
                    _left = left;
                    _specialist = work;
                }

                internal void Lift(Party carrier)
                {
                    _carried = true;
                    _carrier = carrier;
                }

                internal void Route(Interior view)
                {
                    if (!_visible) return;
                    if (_from == _room && view._tick < 0) _start = _end;
                    _portal = _start.x;
                    var crossing = (_carrier ?? _team).Roster;
                    bool travel = (_carried || _member.Ready) && crossing.Room == _room && crossing.InTransit;
                    int destination = travel ? crossing.TransitTo : _room;
                    if (travel && !crossing.LadderSide.HasValue)
                    {
                        var next = view._bays[destination].Room;
                        float offset = Mathf.Clamp(_end.x - (float)view._bays[_room].Room.Center.X, -.91f, .91f);
                        _end = Vector2.Lerp(_start, Local(next.Center) + Vector2.right * offset,
                            1f / (crossing.TransitLength - crossing.TransitStep + 1));
                    }
                    if (_from != destination)
                    {
                        foreach (var door in view._doors)
                        {
                            var w = door.Wall;
                            if (!(w.A == _from && w.B == destination || w.B == _from && w.A == destination)) continue;
                            _portal = (float)(w.Start.X + w.End.X) * .5f;
                            // An open vertical shaft has two escape ladders.
                            // Reserve the middle for the actual travelling car.
                            if (w.MaxHp == 0 && w.Passage && w.Start.Y == w.End.Y)
                                _portal += (crossing.LadderSide.HasValue ?
                                    crossing.LadderSide == CargoShaftSide.Left ? -1 : 1 : _start.x < _portal ? -1 : 1) *
                                    (float)(w.End.X - w.Start.X) * CargoShaftProjection.LadderAxis;
                            if (travel && crossing.LadderSide.HasValue)
                            {
                                _betweenDecks = true;
                                _end = new Vector2(_portal, (float)w.Start.Y + (_index % 3 - 1) * .29f);
                            }
                            break;
                        }
                    }
                    _length = Mathf.Abs(_start.x - _portal) + Mathf.Abs(_start.y - _end.y) +
                        Mathf.Abs(_end.x - _portal);
                }

                // Horizontal runs on either deck and a separate climb through
                // their common hatch. Never interpolate diagonally through steel.
                private Vector2 Travel(float progress, out bool climbing, out bool left)
                {
                    float d = _length * progress;
                    climbing = false;
                    left = _left;
                    float first = Mathf.Abs(_start.x - _portal);
                    if (d < first)
                    {
                        left = _start.x > _portal;
                        return new Vector2(Mathf.Lerp(_start.x, _portal, d / first), _start.y);
                    }
                    d -= first;
                    float climb = Mathf.Abs(_end.y - _start.y);
                    if (d < climb)
                    {
                        climbing = true;
                        return new Vector2(_portal, Mathf.Lerp(_start.y, _end.y, d / climb));
                    }
                    if (progress < 1) left = _end.x < _portal;
                    float last = Mathf.Abs(_end.x - _portal);
                    return new Vector2(last < .001f ? _end.x : Mathf.Lerp(_portal, _end.x, (d - climb) / last), _end.y);
                }

                internal void Pose(Interior view, float time, float progress)
                {
                    if (!_visible)
                    {
                        if (_figure) _figure.enabled = false;
                        if (_shadow) _shadow.enabled = _contact.enabled = false;
                        return;
                    }
                    if (!_figure)
                    {
                        var tr = Node(view._inside, "Crew " + _member.Id);
                        _figure = tr.gameObject.AddComponent<SpriteRenderer>();
                        _figure.sharedMaterial = view._sprites;
                        var back = Node(view._inside, "Cast shadow " + _member.Id);
                        _shadow = back.gameObject.AddComponent<SpriteRenderer>();
                        _shadow.sharedMaterial = view._sprites;
                        _shadow.sortingOrder = 3;
                        _contact = view._fx.SpriteView(view._inside, Mask.Glow, 3);
                    }
                    _figure.enabled = true;
                    float t = Mathf.Clamp01(progress);
                    if (_from != _room && !_carried)
                        t = Mathf.Clamp01((t - _offset) / Mathf.Max(.79f, 1 - _offset));
                    At = Travel(t, out bool ladder, out bool left);
                    if (_betweenDecks && t >= 1) ladder = true;
                    bool across = false;
                    foreach (var hoist in view._hoists)
                    {
                        if ((_carried || _health is OpHealth.Fit or OpHealth.Light) &&
                            hoist.Carries(_member.Team, _member.Id, _room, _carried) &&
                            (_from == _room || _start.y != _end.y || t >= 1))
                        {
                            Ride(view, hoist);
                            return;
                        }
                        if (hoist.Spans(At.x)) across = true;
                    }
                    // The landing doors occlude a worker behind them. A
                    // horizontal crossing stays in front of those same doors.
                    if (ladder && across && !view._shaftCutaway)
                    {
                        _figure.enabled = _shadow.enabled = _contact.enabled = false;
                        return;
                    }
                    float opacity = CargoShaftProjection.Opacity(view._shaftCutaway, across && !ladder);
                    bool moving = _betweenDecks || t < 1 && _length > .14f;
                    bool prone = _health != OpHealth.Fit && _health != OpHealth.Light;
                    bool work = !moving && _specialist;
                    bool shortPose = !prone && !work && (moving || _health == OpHealth.Light ||
                        _team.Duty == OpDuty.Blocked);
                    // The new standing drawing is 96 px tall. Align the
                    // 72 px travel and 80 px service sets on the same sill.
                    bool standing = !shortPose && !work && !prone;
                    if (standing && _team.Duty == OpDuty.Watch && (_index & 1) != 0 &&
                        ShowcaseRooms.RaisedRack(view._bays[_room].Room))
                        At += Vector2.up * ShowcaseRooms.RackRise;
                    float scale = shortPose ? 1.43f : 1.151f;
                    float y = At.y - (standing ? .23f : shortPose ? .285f : .357f);
                    float pulse = Mathf.Sin((1.41f + _member.Id % 5 * .177f) * time + _member.Id * 2.313f);
                    if (prone)
                    {
                        _figure.sprite = view._kit.Casualty(_health, _carried);
                        if (_carried && moving) y += .012f * Mathf.Cos(t * _length * 18);
                    }
                    else if (moving)
                    {
                        float pace = view._hull.Tactical ? 8.15f : 10.77f;
                        int phase = Mathf.FloorToInt(_length * t * (ladder ? 23.6f : pace));
                        if (ladder && _start.y > _end.y) phase = -phase;
                        _figure.sprite = view._wardrobe.Preview(ladder, phase);
                    }
                    else if (work)
                    {
                        var duty = _team.Duty;
                        _figure.sprite = view._kit.Specialist(duty is OpDuty.Aid or OpDuty.Treat,
                            duty is OpDuty.Cool or OpDuty.FightFire,
                            Mathf.Sin(time * 16.8f + _member.Id) > 0);
                    }
                    else if (_health == OpHealth.Light || _team.Duty == OpDuty.Blocked)
                        _figure.sprite = view._wardrobe.Cover();
                    else
                    {
                        _figure.sprite = view._kit.DeckHand(_trade, pulse > .51f, _member.Id % 3);
                        y += .011f * pulse;
                    }
                    _figure.transform.localScale = new Vector3(scale, scale, 1);
                    _figure.transform.localPosition = new Vector3(At.x, y, opacity < 1 ? -1.42f : -.45f);
                    _figure.flipX = left;
                    _figure.sortingOrder = _carried ? 6 : prone || work ? 5 : 4;
                    var tint = _health == OpHealth.Light ? new Color(1, .74f, .52f) :
                        _trade == BrigadeType.Medical && !prone ? new Color(.84f, 1, .99f) : Color.white;
                    var light = view._bays[_room].BodyLight(At.x, out float cast);
                    tint.a *= opacity;
                    _figure.color = light * tint;
                    _shadow.enabled = true;
                    _shadow.sprite = _figure.sprite;
                    _shadow.flipX = left;
                    _shadow.color = new Color(.016f, .026f, .034f, .52f * opacity);
                    _shadow.transform.localPosition = new Vector3(At.x + cast, y - .036f, -.26f);
                    _shadow.transform.localScale = new Vector3(scale * 1.05f, scale * .937f, 1);
                    _contact.enabled = !ladder && !_carried && opacity == 1;
                    _contact.color = new Color(.025f, .018f, .012f, .84f);
                    _contact.transform.localPosition = new Vector3(At.x, At.y - .858f, -.376f);
                    _contact.transform.localScale = new Vector3(prone ? 2 : 1.19f, .189f, 1);
                }

                // Reuse each member's own actor. Only the disclosed manifest
                // rides, in two staggered ranks behind the car's safety bars.
                private void Ride(Interior view, ShowcaseExterior.FreightHoist hoist)
                {
                    At = new Vector2(hoist.Centre + (_index % 3 - 1) * .274f, hoist.Floor + 1);
                    _shadow.enabled = _contact.enabled = false;
                    _figure.enabled = view._shaftCutaway;
                    if (!_figure.enabled) return;
                    int row = _index / 3 % 2;
                    _figure.sprite = _carried ? view._kit.Casualty(_health, true) :
                        view._kit.DeckHand(_trade, false, _member.Id % 3);
                    _figure.transform.localPosition = new Vector3(At.x, At.y - row * .127f, -1.114f);
                    _figure.transform.localScale = Vector3.one * (1.016f - row * .105f);
                    _figure.sortingOrder = 4 + row;
                    _figure.flipX = _left;
                    _figure.color = view._bays[_room].BodyLight(At.x, out _);
                }
            }

            private sealed partial class Party
            {
                private readonly OpTeam _team;
                private readonly Person[] _present;
                private int _attending, _room, _target;
                private Person _patient, _aid;
                private Vector2 _workAt;
                private bool _fromDoor;
                internal OpDuty Duty { get; private set; }
                internal BrigadeType Trade { get; }
                internal OpTeam Roster => _team;

                internal Party(OpTeam team)
                {
                    _team = team;
                    _present = new Person[team.Capacity];
                    Trade = team.Role switch
                    {
                        OpRole.Command or OpRole.Helm => BrigadeType.Officer,
                        OpRole.Radio or OpRole.Radar or OpRole.Scanner or OpRole.Scouts => BrigadeType.Signal,
                        OpRole.Assault => BrigadeType.Assault,
                        OpRole.Engine => BrigadeType.Driver,
                        OpRole.Hospital => BrigadeType.Medical,
                        OpRole.Turret or OpRole.Gun => BrigadeType.Gunner,
                        OpRole.Magazine or OpRole.Fuel or OpRole.Hangar or OpRole.Feed => BrigadeType.Logistics,
                        OpRole.Workshop or OpRole.Pump => BrigadeType.Mechanic,
                        _ => BrigadeType.Engineer
                    };
                }

                internal void Reset(Interior view)
                {
                    Duty = _team.Duty;
                    _room = _team.Room;
                    _target = _team.Target < 0 ? _room : _team.Target;
                    _attending = 0;
                    _patient = _team.Carrying > 0 ? view._crew[_team.Carrying - 1] : null;
                    _aid = _team.Assisted > 0 ? view._crew[_team.Assisted - 1] : null;
                    _workAt = _team.SealSite != null ? Local(_team.SealSite.Point)
                        : Local(view._bays[_target].Room.Center) + new Vector2(.185f, -.268f);
                    var target = view._bays[_target].Room;
                    var bay = view._bays[_room].Room;
                    _fromDoor = view._hull.Tactical && Duty == OpDuty.FightFire && bay.Role != OpRole.Pump &&
                        target.Y == bay.Y && (target.Max.X == bay.Min.X || target.Min.X == bay.Max.X);
                    if (_fromDoor)
                        _workAt.x = target.X < bay.X ? (float)bay.Min.X - .64f : (float)bay.Max.X + .64f;
                }

                internal void Enlist(Person person, int room)
                {
                    if (_room == room && _attending < _present.Length) _present[_attending++] = person;
                }

                internal void Formation(Interior view)
                {
                    if (_attending == 0) return;
                    var bay = view._bays[_room].Room;
                    if (_patient != null && _attending >= 2)
                    {
                        float x = Mathf.Clamp(_patient.Location.x, (float)bay.Min.X + 1.03f, (float)bay.Max.X - 1.03f);
                        _patient.Place(view, x, false, false);
                        _patient.Lift(this);
                        _present[0].Place(view, x - .67f, false, false);
                        _present[1].Place(view, x + .67f, true, false);
                        return;
                    }
                    if (Duty is OpDuty.Aid or OpDuty.Treat or OpDuty.Repair or OpDuty.Seal or
                        OpDuty.Cool or OpDuty.FightFire)
                    {
                        if (_aid != null) _workAt = _aid.Location;
                        float x = _room != _target ? (float)bay.Center.X : _workAt.x;
                        if (_fromDoor) x = _workAt.x < x ? (float)bay.Min.X : (float)bay.Max.X;
                        bool left = x < bay.Center.X;
                        _present[0].Place(view, x + (left ? .732f : -.732f), left, true);
                        if (_attending > 1)
                            _present[1].Place(view, x + (left ? 1.277f : -1.277f), left, false);
                    }
                    else if (Duty is OpDuty.Move or OpDuty.Evacuate)
                    {
                        for (int i = 0; i < _attending; i++)
                            _present[i].Place(view, _present[i].Location.x, i % 2 != 0, false,
                                view._hull.Tactical && _team.InTransit ? 0 : Mathf.Min(.21f, i * .052f));
                    }
                }
            }
        }
    }
}
