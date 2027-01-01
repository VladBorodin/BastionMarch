using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationModel
    {
        private sealed partial class Interior
        {
            private sealed partial class Bay
            {
                internal readonly OpRoom Room;
                internal int Occupants;
                internal readonly bool Upper;
                internal bool Live { get; private set; }
                internal int Condition { get; private set; }
                internal bool Stocked { get; private set; }
                internal int Missiles { get; private set; }
                private int _parked, _inRepair;
                internal bool Parked(int slot) => (_parked & 1 << slot) != 0;
                internal bool InRepair(int slot) => (_inRepair & 1 << slot) != 0;
                internal int Foam { get; private set; }
                private bool _deluge;
                private Transform _nozzles;
                private SpriteRenderer[] _jet;
                private readonly OpMount _launcher;
                private int _fire, _smoke;
                private float _heat;
                // Quantise the already visible thermal state. One property
                // upload per changed band, never one per rendered frame.
                internal int Incandescence => Mathf.RoundToInt(15 * Mathf.Clamp01(
                    Mathf.Max((_heat - .35f) * 1.53f, _fire / 5f)));
                private Transform _body;
                private SpriteRenderer _glow;
                private SpriteRenderer[] _clouds, _tongues, _embers;

                internal Bay(OpRoom room, OperationHull hull)
                {
                    Room = room;
                    if (hull.Design?.Modern == true)
                    {
                        var block = hull.Design.Footprint(room.X + hull.DesignLeft, room.Y);
                        Upper = block.Height == 2 && block.Y < room.Y;
                    }
                    if (room.Instance < 0 || room.Key is not ('v' or 'w')) return;
                    foreach (var post in hull.Posts)
                        if (post.RoomId == room.Instance)
                        {
                            _launcher = post;
                            break;
                        }
                }

                internal void Observe(OperationHull hull)
                {
                    if (Room.Role == OpRole.Magazine)
                        Stocked = hull.Design == null ? hull.Shells > 0 : hull.ShellsAt(Room.Id) > 0;
                    Live = Room.Active;
                    if (hull.Tactical && Room.Role == OpRole.Hangar)
                    {
                        _parked = _inRepair = 0;
                        for (int i = 0; i < hull.PatrolFleet.Count; i++)
                        {
                            var vehicle = hull.PatrolFleet[i];
                            if (vehicle.Garage != Room.Id || !vehicle.Parked) continue;
                            _parked |= 1 << vehicle.Slot;
                            if (!vehicle.Ready) _inRepair |= 1 << vehicle.Slot;
                        }
                    }
                    if (hull.Tactical && Room.Role is OpRole.Radar or OpRole.Scanner)
                    {
                        Live = hull.RadarOnline && hull.Crew.CanWork(Room.Id);
                        Stocked = Live && hull.ScanLeft > 0;
                    }
                    _deluge = hull.Spraying(Room.Id);
                    if (Room.Role == OpRole.Suppression)
                    {
                        Foam = hull.FoamAt(Room.Id);
                        Live = hull.FoamOnline(Room.Id);
                    }
                    if (_launcher != null) Missiles = _launcher.Loaded;
                    if (Room.Role == OpRole.Shield)
                        foreach (var field in hull.Shields)
                            if (field.RoomId == Room.Id)
                            {
                                Live = field.Powered;
                                Stocked = field.Active;
                                break;
                            }
                    Condition = 100 * Room.Hp / Room.MaxHp;
                    _fire = Room.Fire;
                    _smoke = Room.Smoke;
                    _heat = Mathf.Clamp01((float)Room.Heat * .01f);
                }

                internal void Fumes(Interior view, float time, bool cut, bool effects)
                {
                    if (_deluge || _nozzles) Deluge(view, cut && effects);
                    bool show = cut && effects && (_fire > 0 || _smoke > 0 || _heat > .32f);
                    if (!show)
                    {
                        if (_body) Visible(_body, false);
                        return;
                    }
                    if (!_body)
                    {
                        _body = Node(view._fx.Body, "Operation combustion " + Room.Id);
                        _glow = view._fx.SpriteView(_body, Mask.Glow, 5);
                        _clouds = view._fx.Pool(_body, 10, Mask.Smoke, 8);
                        _tongues = view._fx.Pool(_body, 9, Mask.Flame, 7);
                        _embers = view._fx.Pool(_body, 4, Mask.Spark, 9);
                    }
                    Visible(_body, true);
                    float fire = Mathf.Clamp01(_fire / 6f);
                    float soot = Mathf.Max(fire * .7f, Mathf.Clamp01(_smoke / 8f));
                    float seed = Room.Id * .7385f;
                    CompartmentFire(time, fire, soot, seed);
                }

                private void Deluge(Interior view, bool enabled)
                {
                    float progress = view._advance;
                    if (!enabled || !_deluge || progress >= 1)
                    {
                        if (_nozzles) Visible(_nozzles, false);
                        return;
                    }
                    if (!_nozzles)
                    {
                        _nozzles = Node(view._fx.Body, "Deluge " + Room.Id);
                        _jet = view._fx.Pool(_nozzles, 18, Mask.Smoke, 10);
                    }
                    Visible(_nozzles, true);
                    var head = Local(Room.Center) + Vector2.up * .781f;
                    for (int i = 0; i < _jet.Length; i++)
                    {
                        float t = Mathf.Repeat(progress * 3.2f + i * .38197f, 1);
                        float spread = i % 3 - 1;
                        var at = head + new Vector2(t * spread * .78f, -t * 1.36f);
                        float opacity = Mathf.Sin(progress * Mathf.PI) * Mathf.Sin(t * Mathf.PI);
                        Draw(_jet[i], at, -90 + spread * 30, .32f + t * .46f, .079f + t * .43f,
                            new Color(.8f, .934f, 1, opacity * .91f));
                    }
                }

                // The flame starts at the same local repair point as the
                // nozzle. Plumes rise, then split and spread under this deck.
                // Reuse a single pool and stay inside the room's bounds.
                private void CompartmentFire(float time, float fire, float soot, float seed)
                {
                    float half = 1.5f * Room.Width;
                    var deck = Local(Room.Center) - Vector2.up;
                    float pulse = .9f + .06f * Mathf.Cos(time * 17 + seed) + .04f * Mathf.Sin(time * 31);
                    float strength = Mathf.Sqrt(fire) * pulse;
                    float heat = Mathf.Max(strength, Mathf.Clamp01((_heat - .32f) * .81f));
                    Draw(_glow, deck + new Vector2(.185f, .813f), 0,
                        Mathf.Min(2 * half - .52f, 1.97f + heat * 2.4f), 1.58f,
                        new Color(1, .32f, .041f, heat * .81f));

                    for (int i = 0; i < _clouds.Length; i++)
                    {
                        float t = Mathf.Repeat(time * (.527f + i * .027f) + i * .38197f + seed, 1);
                        float roll = Mathf.SmoothStep(0, 1, Mathf.Clamp01((t - .21f) / .79f));
                        float width = .677f + .589f * t + .39f * roll;
                        float size = .633f + .204f * t - .224f * roll;
                        float side = i % 2 == 0 ? 1 : -1;
                        float y = .76f + .783f * Mathf.SmoothStep(0, 1, Mathf.Min(1, 2.08f * t));
                        float x = Mathf.Lerp(.185f, side * (half - width * .54f - .154f), roll);
                        float curl = Mathf.Sin(14 * t + i) * (1 - roll);
                        float opacity = Mathf.Sin(t * Mathf.PI) * Mathf.Sqrt(soot);
                        Draw(_clouds[i], deck + new Vector2(x + .107f * curl, y), 14 * curl,
                            width, size, new Color(.15f + fire * .22f * (1 - t), .134f, .121f, opacity * .92f));
                    }
                    for (int i = 0; i < _tongues.Length; i++)
                    {
                        float t = Mathf.Repeat(time * (1.39f + .106f * i) + .38196f * i + seed, 1);
                        float wave = Mathf.Sin(t * Mathf.PI);
                        bool core = i >= 6;
                        float x = core ? (i - 7) * .181f : (i - 2.5f) * (.122f + strength * .042f);
                        float h = (.28f + strength * (.69f + .39f * t) + wave * .144f) * (core ? .59f : 1);
                        float bend = Mathf.Sin(7 * t + i * 2.155f);
                        float alpha = wave * Mathf.Clamp01(strength * 2.66f);
                        var at = deck + new Vector2(.185f + x + bend * .058f, .218f + h * .478f);
                        Draw(_tongues[i], at, 90 - bend * 12, h, (.321f + strength * .349f),
                            core ? new Color(1, .868f, .341f, alpha) : new Color(1, .25f + wave * .207f, .032f, alpha));
                    }
                    for (int i = 0; i < _embers.Length; i++)
                    {
                        float t = Mathf.Repeat(time * (1.34f + .158f * i) + seed + .7233f * i, 1);
                        float x = .315f * (i - 1.5f) + .185f + .147f * Mathf.Sin(i + t * 9.2f);
                        Draw(_embers[i], deck + new Vector2(x, .54f + 1.1f * t),
                            90 + 22 * Mathf.Cos(i * 3.27f + 9 * t), .126f, .038f,
                            new Color(1, .87f - .35f * t, .392f, Mathf.Sin(Mathf.PI * t) * strength));
                    }
                }
            }

            private sealed partial class Party
            {
                private Transform _tools;
                private SpriteRenderer _light;
                private SpriteRenderer[] _trail, _mist;

                internal void Work(Interior view, float time, bool effects)
                {
                    bool water = Duty is OpDuty.FightFire or OpDuty.Cool;
                    if (!effects || _attending < 1 || !(water || Duty is OpDuty.Repair or OpDuty.Seal))
                    {
                        if (_tools) Visible(_tools, false);
                        return;
                    }
                    if (!_tools)
                    {
                        _tools = Node(view._fx.Body, "Operation maintenance " + _team.Number);
                        _light = view._fx.SpriteView(_tools, Mask.Glow, 9);
                        _trail = view._fx.Pool(_tools, 10, Mask.Spark, 10);
                        _mist = view._fx.Pool(_tools, 4, Mask.Smoke, 9);
                    }
                    Visible(_tools, true);
                    if (water) Foam(time);
                    else Weld(time);
                }

                private void Foam(float time)
                {
                    // A remote pump feeds sprinklers in the target room.
                    // Local crews kneel and use their hose from the deck.
                    var operatorAt = _present[0].At;
                    Vector2 nozzle = _room != _target && !_fromDoor ? _workAt + new Vector2(-.83f, 1.042f) :
                        operatorAt + new Vector2(.299f * Mathf.Sign(_workAt.x - operatorAt.x), -.477f);
                    Vector2 impact = _workAt + new Vector2(.196f * Mathf.Sin(time * 5), -.289f);
                    var v = impact - nozzle;
                    float angle = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
                    _light.enabled = false;
                    for (int i = 0; i < _trail.Length; i++)
                    {
                        float t = Mathf.Repeat(time * 2.19f + i * .1f, 1);
                        var p = nozzle + t * v + Vector2.up * (.27f * t * (1 - t) + .128f * t * Mathf.Sin(i * 42));
                        Draw(_trail[i], p, angle + (1 - t * 2) * 11, .26f + v.magnitude * .15f,
                            .063f + t * .1f, new Color(.83f, .943f, .999f, .85f));
                    }
                    for (int i = 0; i < _mist.Length; i++)
                    {
                        float t = Mathf.Repeat(time * .981f + .25f * i, 1);
                        Draw(_mist[i], impact + new Vector2(.337f * t, .654f * t),
                            i * 58 + 28 * t, .546f + t, .322f + t * .789f,
                            new Color(.86f, .92f, .91f, .907f * (1 - t)));
                    }
                }

                private void Weld(float time)
                {
                    foreach (var m in _mist) m.enabled = false;
                    float a = .665f + .333f * Mathf.Sin(77f * time);
                    Draw(_light, _workAt, 0, 1.073f, 1.046f, new Color(.732f, .939f, 1, a));
                    for (int i = 0; i < _trail.Length; i++)
                    {
                        float t = Mathf.Repeat(time * 3.388f + i * .387f, 1);
                        float u = .621f * Mathf.Cos(i * 19.732f);
                        float v = .31f + .216f * Mathf.Sin(i * 9.812f);
                        var p = _workAt + new Vector2(u * t, t * (v - .993f * t));
                        Draw(_trail[i], p, Mathf.Atan2(v - 1.986f * t, u) * Mathf.Rad2Deg,
                            .195f, .057f, new Color(1, .816f - .257f * t, .432f, 1 - t * t));
                    }
                }
            }
        }
    }
}
