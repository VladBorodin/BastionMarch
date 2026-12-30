using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationModel
    {
        private sealed partial class Interior
        {
            private sealed class Bay
            {
                internal readonly OpRoom Room;
                internal int Occupants;
                internal bool Live { get; private set; }
                internal int Condition { get; private set; }
                private int _fire, _smoke;
                private float _heat;
                private Transform _body;
                private SpriteRenderer _glow;
                private SpriteRenderer[] _clouds, _tongues, _embers;

                internal Bay(OpRoom room) => Room = room;

                internal void Observe()
                {
                    Live = Room.Active;
                    Condition = 100 * Room.Hp / Room.MaxHp;
                    _fire = Room.Fire;
                    _smoke = Room.Smoke;
                    _heat = Mathf.Clamp01((float)Room.Heat * .01f);
                }

                internal void Fumes(Interior view, float time, bool cut, bool effects)
                {
                    bool show = effects && (_fire > 0 || cut && (_smoke > 0 || _heat > .32f));
                    if (!show)
                    {
                        if (_body) Visible(_body, false);
                        return;
                    }
                    if (!_body)
                    {
                        _body = Node(view._fx.Body, "Operation combustion " + Room.Id);
                        _glow = view._fx.SpriteView(_body, Mask.Glow, 5);
                        _clouds = view._fx.Pool(_body, 6, Mask.Smoke, 8);
                        _tongues = view._fx.Pool(_body, 6, Mask.Flame, 7);
                        _embers = view._fx.Pool(_body, 4, Mask.Spark, 9);
                    }
                    Visible(_body, true);
                    float fire = Mathf.Clamp01(_fire / 6f);
                    float soot = Mathf.Max(fire * .7f, Mathf.Clamp01(_smoke / 8f));
                    float seed = Room.Id * .7385f;
                    var source = Local(Room.Center) + new Vector2(.185f, cut ? -.672f : .394f);
                    float pulse = .9f + .1f * Mathf.Cos(time * 21 + seed);
                    float span = Mathf.Min(Room.Width * .88f, .622f + fire * .62f);
                    float intensity = Mathf.Max(fire * pulse, (_heat - .32f) * .73f);
                    Draw(_glow, source + Vector2.up * .466f, 0,
                        span * 4.42f, 3.17f, new Color(1, .273f, .041f, intensity));
                    for (int i = 0; i < _clouds.Length; i++)
                    {
                        float t = Mathf.Repeat(time * (cut ? .569f : .393f) + i * .38197f + seed, 1);
                        float ease = Mathf.Sin(t * Mathf.PI);
                        float r = cut ? .713f + t * .721f : 1 + t * (2.12f + fire * 2.67f);
                        float x = cut ? (t * 2 - 1) * (i % 2 == 0 ? 1 : -1) * Room.Width * .85f : -t * 3.2f;
                        float y = cut ? .68f + t * .762f : .438f + t * 5.151f;
                        Draw(_clouds[i], source + new Vector2(x, y), 54 * i + t * 77, 1.53f * r, .84f * r,
                            new Color(.135f, .127f, .116f, soot * ease * (cut ? .711f : .937f)));
                    }
                    for (int i = 0; i < _tongues.Length; i++)
                    {
                        float t = Mathf.Repeat(time * (1.615f + .125f * i) + .4433f * i + seed, 1);
                        float x = span * (.318f * i - .794f);
                        float wave = Mathf.Sin(t * Mathf.PI);
                        float h = (.523f + wave * fire + .262f * t) * (cut ? 1 : 1.379f);
                        float a = wave * Mathf.Clamp01(fire * 3.22f);
                        Draw(_tongues[i], source + new Vector2(x, h * .384f + t * .183f), 77 + t * 30,
                            h, span * (.378f + .201f * wave), new Color(1, .28f + i % 2 * .376f, .069f, a));
                    }
                    for (int i = 0; i < _embers.Length; i++)
                    {
                        float t = Mathf.Repeat(time * 1.57f + seed + .7233f * i, 1);
                        Draw(_embers[i], source + new Vector2(.366f * (i - 1.5f) - .21f * t, 1.61f * t),
                            99, .154f, .054f, new Color(1, .764f, .294f, Mathf.Sin(Mathf.PI * t) * fire));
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
                    Vector2 nozzle = _room != _target ? _workAt + new Vector2(-.83f, 1.042f) :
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
