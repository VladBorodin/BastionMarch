using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        // A single carrier between two emergency ladders. Its sliding shutters
        // live outside both cutaways, so changing view doesn't reset the trip.
        internal sealed class FreightHoist
        {
            private readonly OpLift _lift;
            private readonly OperationHull _hull;
            private readonly Transform _root, _car, _cage, _crate, _light;
            private readonly Transform _trunk, _counterweight, _corridor, _indicator, _fault;
            private readonly Lights _lamps = new();
            private readonly Transform[] _shutters = new Transform[4];
            private readonly Transform[] _leaves;
            private readonly Material _steel, _sprites;
            private readonly ShowcaseInterior _kit;
            private readonly List<SpriteRenderer> _landing = new();
            private Transform _stand, _barrel;
            private float _start;
            private bool _demo, _built;
            private int _landingTick = -1;
            private int _riders, _patient, _stop;
            private ConvoyHatch _ramp;

            internal float Centre { get; }
            internal float Floor => _car.localPosition.y;
            internal bool Spans(float x) =>
                CargoShaftProjection.Inside(x, Centre - Pitch * .5f, Centre + Pitch * .5f);

            // Read only with the disclosed roster. A crew waiting on the
            // same landing is not part of the passenger manifest.
            internal bool Carries(int team, int person, int room, bool carried) =>
                (carried ? _patient == person : _riders == team) && _stop == room;

            internal FreightHoist(Transform parent, OperationHull hull, OpLift lift,
                Material finish, Material sprites, ShowcaseInterior kit)
            {
                _lift = lift;
                _hull = hull;
                if (hull.Tactical) _leaves = new Transform[2 * hull.Decks];
                _steel = finish;
                _sprites = sprites;
                _kit = kit;
                _root = Node(parent, "Freight shaft");
                Centre = (float)hull.Rooms[lift.Stops[0]].Center.X;
                _root.localPosition = new Vector3(Centre, 0, 0);
                _trunk = Node(_root, "Freight cutaway");
                _counterweight = Node(_trunk, "Balance weight");
                _corridor = Node(_root, "Freight corridor");
                _indicator = Node(_corridor, "Car position");
                _fault = Node(_indicator, "Out of service");
                _car = Node(_root, "Freight car");
                _cage = Node(_car, "Freight cage");
                _crate = Node(_cage, "Packed tripod");
                _light = Node(_cage, "Warning lamp");
                BuildCar();
                for (int i = 0; i < 4; i++)
                {
                    var tr = Node(_root, i < 2 ? "Keel hatch" : "Roof hatch");
                    _shutters[i] = tr;
                    var m = new Press();
                    m.Panel(-.36f, -.092f, .36f, .102f, 3.09f, 0x454947, .08f);
                    m.Panel(-.29f, -.067f, .29f, .071f, 3.17f, 0x99774a, .036f);
                    for (int j = -1; j <= 1; j++)
                        m.Bar(new(j * .17f - .04f, -.061f), new(j * .17f + .035f, .061f), .076f, 3.22f, Ink);
                    m.Mount(tr, "Locking shoe", finish);
                }
            }

            private void BuildCar()
            {
                var m = new Press();
                m.Panel(-.581f, .128f, .581f, 1.87f, .783f, 0x302d28);
                m.Panel(-.472f, .285f, .472f, 1.72f, .868f, 0x786146);
                m.Box(-.414f, .348f, .414f, 1.64f, .896f, 0x222b2e);
                for (int i = -3; i <= 3; i++)
                    m.Bar(new(i * .12f, .36f), new(i * .12f, 1.64f), .022f, .907f, 0x4b514c);
                for (int side = -1; side <= 1; side += 2)
                {
                    float c = side * .526f;
                    m.Panel(c - .066f, .16f, c + .066f, 1.82f, 1.14f, 0xca9347, .049f);
                    for (int j = 0; j < 2; j++)
                    {
                        float y = .37f + j * 1.22f;
                        m.Disk(c, y, .115f, 1.18f, Ink, 12);
                        m.Stud(c, y, 1.209f, .071f);
                    }
                }
                m.Panel(-.639f, .11f, .639f, .294f, 1.23f, Steel);
                m.Panel(-.63f, 1.69f, .63f, 1.877f, 1.23f, 0xe9a64c);
                for (int i = -2; i <= 2; i++)
                    m.Bar(new(i * .22f - .068f, 1.703f), new(i * .22f + .057f, 1.856f), .104f, 1.266f, Ink);
                for (int i = 0; i < 2; i++)
                    m.Panel(-.49f, .44f + i * .29f, .49f, .493f + i * .29f, 1.19f, Bare, .022f, .01f);
                m.Lamp(-.26f, 1.534f, .26f, 1.608f, .96f, 0xffcd86);
                m.Mount(_cage, "Cage and gate", _steel);
                var crate = new Press();
                crate.Panel(-.393f, .31f, .372f, 1.12f, 1.01f, 0x797448);
                crate.Box(-.31f, .42f, .309f, .896f, 1.048f, 0x494835);
                crate.Bar(new(-.286f, .448f), new(.297f, .861f), .068f, 1.068f, 0xb69b68);
                crate.Panel(-.403f, 1.095f, .399f, 1.212f, 1.1f, 0xad9463);
                crate.Mount(_crate, "Strapped case", _steel);
                var light = new Press();
                light.Lamp(-.101f, .143f, .101f, .246f, 1.31f, 0xff7c26);
                light.Mount(_light, "Signal", _steel);
            }

            internal void Ramp(OperationRoad road, Material flat, bool powered, float clearance, float progress)
            {
                float extension = _hull.Landing.Room == _lift.Stops[0] ?
                    OperationModel.Opening(_hull.Landing, progress) : 0;
                if (_hull.FieldOps && _lift.KeelOpen)
                    extension = _lift.OnGround ? 1 : Mathf.SmoothStep(0, 1, progress);
                bool fitted = road?.Hatch == _lift || road == null && extension > 0;
                if (!fitted && _ramp == null) return;
                if (_ramp == null)
                {
                    // Outboard of the carriers: the rear of the ramp cassette
                    // is at 1.33 + 1.75 m, clear of the 2.99 m mounting rail.
                    _ramp = new ConvoyHatch(_root.parent, _steel, flat, Centre);
                    _ramp.Root.localPosition += Vector3.back * 1.75f;
                }
                Visible(_shutters[0], !fitted);
                Visible(_shutters[1], !fitted);
                if (Visible(_ramp.Root, fitted))
                {
                    if (road != null) _ramp.Sample(road.HatchExtension, road.Ground, powered);
                    else _ramp.Sample(extension, _ => -clearance, powered);
                }
            }

            internal void Sample(float time, bool cut, bool observe, float progress, bool test, float ground,
                bool shaftCutaway, bool powered)
            {
                Visible(_car, cut);
                Visible(_cage, shaftCutaway);
                Visible(_trunk, cut && shaftCutaway);
                Visible(_corridor, cut && !shaftCutaway);
                if (cut && !_built)
                {
                    BuildShaft(_trunk, _counterweight, (float)_hull.Height, _steel, _lamps);
                    BuildCorridor(_corridor, _indicator, _fault, _hull.Decks, _steel, _lamps, _leaves);
                    _built = true;
                }
                if (_built) _lamps.SetPowered(powered);
                if (!observe) return;
                _riders = _lift.Load == OpFreight.Assault &&
                    _lift.Stage is OpLiftStage.Transit or OpLiftStage.Opening ? _lift.Team :
                    _lift.Calling ? 0 : _lift.ShuttleTeam;
                _patient = _lift.ShuttlePatient;
                _stop = _lift.Stops[_lift.Deck];
                float y = Mathf.SmoothStep(_lift.PreviousDeck, _lift.Deck, progress) * 2;
                float roof = _lift.RoofOpen ? Mathf.SmoothStep(0, 1, progress) : 0;
                float keel = _lift.OnGround ? 1 : _lift.KeelOpen ? Mathf.SmoothStep(0, 1, progress) : 0;
                bool loaded = _lift.Load == OpFreight.Tripod &&
                    _lift.Stage is OpLiftStage.Transit or OpLiftStage.Opening;
                if (test)
                {
                    if (!_demo) _start = time;
                    float t = Mathf.Repeat(time - _start, 10);
                    float u = Mathf.Clamp01((5 - Mathf.Abs(t - 5) - .8f) / 3.4f);
                    y = Mathf.SmoothStep(0, (float)_hull.Height - 2, u);
                    roof = Mathf.SmoothStep(0, 1, (.8f - Mathf.Abs(t - 5)) * 3);
                    keel = Mathf.SmoothStep(0, 1, (Mathf.Abs(t - 5) - 4.2f) * 3);
                    loaded = t < 5;
                }
                _demo = test;
                _car.localPosition = new Vector3(0, y, 0);
                _counterweight.localPosition = new Vector3(0, (float)_hull.Height - Deck - y, 0);
                _indicator.localPosition = new Vector3(0, Mathf.Round(y / Deck) * Deck, 0);
                Visible(_fault, _lift.Stalled || !powered);
                Visible(_indicator, Mathf.Abs(y - _indicator.localPosition.y) < .065f);
                Visible(_crate, loaded);
                bool active = test || _lift.Stage != OpLiftStage.Idle || _lift.ShuttleTeam != 0;
                Visible(_light, _lift.Stalled || active && Mathf.Sin(time * 10) > 0);
                if (_leaves != null && _built)
                    for (int leaf = 0; leaf < _leaves.Length; leaf++)
                    {
                        float delta = Mathf.Abs(y - leaf / 2 * Deck);
                        float open = active && powered && !_lift.Stalled ? Mathf.SmoothStep(1, 0, delta * 7) : 0;
                        _leaves[leaf].localPosition = Vector3.right * (leaf % 2 == 0 ? -.603f : .603f) * open;
                    }
                for (int i = 0; i < 4; i++)
                {
                    float travel = .359f + .704f * (i < 2 ? keel : roof);
                    _shutters[i].localPosition = new Vector3(i % 2 == 0 ? -travel : travel,
                        i < 2 ? 0 : (float)_hull.Height, 0);
                }
                Sentries(time, ground, progress);
                Tripod();
            }

            private void Sentries(float time, float ground, float progress)
            {
                int count = 0;
                if (_lift.OnGround)
                    foreach (var member in _hull.Crew.People)
                        if (member.Outside && member.Team == _lift.Team && member.Room == _lift.Stops[0]) count++;
                if (count == 0) _landingTick = -1;
                else if (_landingTick < 0) _landingTick = _hull.Tick;
                else if (_landingTick != _hull.Tick) progress = 1;
                for (int i = 0; i < count; i++)
                {
                    if (_landing.Count <= i)
                    {
                        var person = Node(_root, "Landing party").gameObject.AddComponent<SpriteRenderer>();
                        person.sharedMaterial = _sprites;
                        person.sprite = _kit.DeckHand(BrigadeType.Assault, false, i % 3);
                        person.flipX = i % 2 == 0;
                        person.sortingOrder = 5;
                        person.transform.localScale = Vector3.one * 1.11f;
                        _landing.Add(person);
                    }
                    var actor = _landing[i];
                    actor.enabled = true;
                    float target = (.65f + i / 2 * .78f) * (actor.flipX ? -1 : 1);
                    float arrival = Mathf.SmoothStep(0, 1, progress * 1.33f - i * .045f);
                    float drop = _hull.FieldOps ? ground - ConvoyHatch.FlatDeckHeight * (1-arrival) : ground * arrival;
                    actor.transform.localPosition = new Vector3(target * arrival,
                        .73f - drop + Mathf.Sin(time * 2.4f + i) * .012f, -4.58f);
                }
                for (int i = count; i < _landing.Count; i++) _landing[i].enabled = false;
            }

            private void Tripod()
            {
                var gun = _hull.Tripod;
                if (gun == null || gun.RoomId != _lift.Stops[0])
                {
                    if (_stand) Visible(_stand, false);
                    return;
                }
                if (!_stand)
                {
                    _stand = Node(_root, "Roof tripod");
                    _barrel = Node(_stand, "Portable machine gun");
                    var feet = new Press();
                    for (int i = -1; i <= 1; i++)
                    {
                        float x = i * .56f;
                        feet.Bar(new(0, -.048f), new(x, -.91f), .093f, 2.31f, Bare, .014f);
                        feet.Panel(x - .11f, -.956f, x + .11f, -.864f, 2.38f, Steel);
                    }
                    feet.Disk(0, 0, .159f, 2.42f, Steel, 14);
                    feet.Stud(0, 0, 2.54f, .078f);
                    feet.Mount(_stand, "Portable stand", _steel);
                    var gunner = new Press();
                    gunner.Panel(-.46f, -.117f, .343f, .099f, 2.55f, 0x383e41);
                    gunner.Panel(.28f, -.053f, 1.18f, .053f, 2.581f, Bare);
                    gunner.Panel(1.014f, -.079f, 1.185f, .079f, 2.61f, Ink);
                    gunner.Panel(-.389f, -.288f, -.088f, .052f, 2.66f, 0x85805a);
                    gunner.Box(-.301f, -.255f, -.24f, .036f, 2.705f, Amber);
                    gunner.Mount(_barrel, "Receiver", _steel);
                }
                Visible(_stand, true);
                _stand.localPosition = new Vector3((float)gun.Pivot.X - _root.localPosition.x, (float)gun.Pivot.Y, 0);
                _barrel.localRotation = Quaternion.Euler(0, 0, (float)gun.Angle);
            }
        }
    }
}
