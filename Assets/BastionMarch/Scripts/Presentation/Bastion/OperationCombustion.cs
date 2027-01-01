using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationModel
    {
        // Only confirmed, exterior sites can radiate or vent. An observation
        // samples the strength, movement only updates the attachment frame.
        private readonly Vent[] _vents = new Vent[3];
        private Vector2 _mouth, _axis;
        private float _fired = -10, _origin, _age = 10;
        private SpriteRenderer[] _vapour;
        private Transform _wake;

        private void ObserveHeat()
        {
            int occupied = 0;
            for (int i = _hull.Scars.Count - 1; i >= 0; i--)
            {
                var scar = _hull.Scars[i];
                if (!scar.External || scar.Mark == OpMark.Patch || scar.Seal > 0 || !_marks.HasSurface(i)) continue;
                float fire = 0, fumes = 0;
                if (_owner && scar.Open && (uint)scar.RoomId < _hull.Rooms.Count)
                {
                    var room = _hull.Rooms[scar.RoomId];
                    fire = Mathf.Clamp01(room.Fire / 6f);
                    fumes = Mathf.Clamp01(room.Smoke / 8f);
                }
                float heat = Mathf.Clamp01((float)scar.Heat * .01f);
                float rank = heat + fire * 2 + fumes * .4f;
                if (rank < .12f) continue;
                int index = occupied;
                for (int k = 0; k < occupied; k++)
                {
                    var v = _vents[k];
                    if (v.Station != scar.StationId || (v.LocalHit - Local(scar.Point)).sqrMagnitude > .32f) continue;
                    index = rank > v.Rank ? k : -1;
                    break;
                }
                if (index < 0) continue;
                if (index == _vents.Length)
                {
                    index = 0;
                    for (int k = 1; k < _vents.Length; k++)
                        if (_vents[k].Rank < _vents[index].Rank) index = k;
                    if (rank <= _vents[index].Rank) continue;
                }
                if (index == occupied) occupied++;
                var site = _vents[index] ??= new Vent(_effects, index);
                site.Rank = rank;
                site.Index = i;
                site.LocalHit = Local(scar.Point);
                site.Station = scar.StationId;
                site.Heat = heat;
                site.Fire = fire;
                site.Soot = Mathf.Max(Mathf.Max(fumes, fire), Mathf.Clamp01((heat - .33f) * 1.4f));
                site.Size = Mathf.Clamp((float)scar.Size * 1.55f, .29f, 1.35f);
            }
            for (int i = occupied; i < _vents.Length; i++)
                if (_vents[i] != null) _vents[i].Index = -1;
        }

        private void Atmosphere(float time, bool outside, bool effects, float roof, float bow, RangeWeapon weapon)
        {
            Vector4 hot = default;
            foreach (var vent in _vents)
            {
                if (vent == null) break;
                Vector2 pos = default;
                if (!Visible(vent.Root, outside && effects && vent.Index >= 0 && _marks.TryPosition(vent.Index, out pos))) continue;
                float energy = vent.Sample(time, pos);
                if (energy > hot.w) hot = new Vector4(pos.x, pos.y, 1.61f / vent.Size, energy);
            }
            _steel.SetVector("_Embers", hot);

            // The metal recoils. Ejected propellant keeps its release point,
            // compensating for vehicle travel even across a scenery rebase.
            if (roof < _age && roof >= 0 && roof < .52f && effects)
            {
                _arms.Muzzle(true, out _mouth, out _axis);
                _origin = _distance;
                _fired = time - roof;
                if (!_wake)
                {
                    _wake = Node(_effects.Body, "Operation muzzle drift");
                    _vapour = _effects.Pool(_wake, 12, Mask.Smoke, 10);
                }
            }
            _age = roof;
            float age = time - _fired;
            if (_wake && Visible(_wake, effects && age >= 0 && age < 2.45f))
            {
                Vector2 cross = new(-_axis.y, _axis.x);
                for (int i = 0; i < _vapour.Length; i++)
                {
                    float t = Mathf.Clamp01((age - i * .013f) / (1.72f + i % 4 * .194f));
                    float expansion = 1 - Mathf.Exp(-5.1f * t);
                    float radius = .32f + expansion * (1.81f + .46f * (i % 5));
                    Vector2 aim = i < 6 ? _axis * (1.34f + i * .789f) : _axis * -.39f +
                        cross * ((i % 2 == 0 ? 1 : -1) * (1.23f + .62f * (i % 3)));
                    var offset = new Vector2(_origin - _distance - 2.92f * t * t, 3.13f * t * t);
                    var soot = Color.Lerp(new Color(1, .61f, .26f), new Color(.714f, .647f, .53f), expansion);
                    soot.a = .569f * (1 - t) * Mathf.Min(1, 18 * t);
                    Draw(_vapour[i], _mouth + offset + aim * expansion, i * 139 + 61 * t, radius * 1.29f, radius, soot);
                }
            }

            Vector4 light = default;
            if (effects && Mathf.Min(roof, bow) < .57f)
            {
                bool main = roof <= bow;
                _arms.Muzzle(main, out var mouth, out _);
                float since = main ? roof : bow;
                if (!main && weapon == RangeWeapon.MachineGun && _hull.Design?.Modern != true)
                    since = Mathf.Repeat(since, .1f);
                float strength = Mathf.Clamp01(1 - since * (main ? 3.9f : 5.2f));
                var tint = !main && weapon == RangeWeapon.Plasma ? new Vector4(.24f, .76f, 1, 0)
                    : new Vector4(1, !main && (weapon is RangeWeapon.Laser or RangeWeapon.ContinuousLaser) ? .13f : .52f, .107f, 0);
                light = new Vector4(mouth.x, mouth.y, main ? .418f : .817f, strength * (main ? 1.3f : .73f));
                _steel.SetVector("_TintFlash", tint);
            }
            _steel.SetVector("_Discharge", light);
        }

        private sealed class Vent
        {
            internal readonly Transform Root;
            internal int Index, Station;
            internal Vector2 LocalHit;
            internal float Rank, Heat, Fire, Soot, Size;
            private readonly SpriteRenderer[] _smoke, _tongues, _sparks;

            internal Vent(LongGunEffects fx, int n)
            {
                Root = Node(fx.Body, "Operation vent " + n);
                _smoke = fx.Pool(Root, 9, Mask.Smoke, 9);
                _tongues = fx.Pool(Root, 7, Mask.Flame, 10);
                _sparks = fx.Pool(Root, 6, Mask.Spark, 11);
            }

            internal float Sample(float time, Vector2 position)
            {
                Root.localPosition = position;
                float seed = LocalHit.x * .153f + LocalHit.y * .764f + Station * 1.323f;
                float pulse = .9f + .062f * Mathf.Cos(time * 17 + seed) + .038f * Mathf.Sin(time * 33);
                for (int i = 0; i < _smoke.Length; i++)
                {
                    float t = Mathf.Repeat(time * .54f + .382f * i + seed, 1);
                    float size = Size * (.34f + 3.27f * t);
                    var p = Size * new Vector2(-1.39f * t * t + .34f * t * Mathf.Cos(i * 3.1f + time),
                        t * (2.43f + .416f * (i % 3)));
                    Draw(_smoke[i], p, t * 71 + 137 * i, size * 1.31f, size,
                        new Color(.34f, .317f, .299f, Soot * .88f * (1 - t) * Mathf.Min(1, t * 9)));
                }
                for (int i = 0; i < _tongues.Length; i++)
                {
                    float t = Mathf.Repeat(time * (1.41f + .053f * i) + .419f * i + seed, 1);
                    float angle = 97 + 14 * Mathf.Sin(seed + t * 7 - i);
                    float r = Size * Fire * pulse * (1.26f + .39f * (i % 3));
                    var p = new Vector2((i % 3 - 1) * Size * .24f - .17f * r * t, (.31f + .5f * t) * r);
                    var tint = Color.Lerp(new Color(1, .967f, .64f), new Color(1, .198f, .038f), t);
                    tint.a = (1 - t * t) * Mathf.Min(1, t * 8);
                    Draw(_tongues[i], p, angle, r * (1 - t * .57f), r * .46f, tint);
                }
                for (int i = 0; i < _sparks.Length; i++)
                {
                    float t = Mathf.Repeat(time * .83f + seed + .319f * i, 1);
                    float x = Mathf.Sin(1.7f * i + seed) * .63f;
                    var p = Size * new Vector2(t * (x - t * 1.13f), t * (2.7f + .381f * (i % 3)));
                    Draw(_sparks[i], p, 94 - 21 * x + 24 * t, .111f * Size, .047f * Size,
                        new Color(1, .676f, .201f, Fire * (1 - t)));
                }
                return (.51f * Heat + .86f * Fire) * pulse;
            }
        }
    }
}
