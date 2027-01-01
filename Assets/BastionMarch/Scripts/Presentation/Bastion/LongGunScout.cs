using System;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>A projection of the last visible ground position. The scout
    /// does not advance between observations or remember a hidden route.</summary>
    internal sealed class LongGunScout : IDisposable
    {
        private const float Radius = .436f;
        private readonly bool _enemy;
        private readonly Transform _truck, _standard, _mast, _binoculars, _engineers;
        private readonly Material _steel;
        private readonly ShowcaseExterior.ReconSheet _sheet;
        private ShowcaseExterior.ReconSheet _detachment;
        private ShowcaseExterior.EngineerParty _party;
        private EngineerMission _mission;
        private bool _dismounted, _working;
        private readonly Transform[] _wheels = new Transform[3];
        private readonly LongGunEffects _effects;
        private readonly SpriteRenderer[] _dust, _ground;
        private readonly SpriteRenderer _lamp, _beam;
        private bool _visible;
        private float _x, _time, _lastMotion, _mastLevel, _stride;
        private int _facing;

        internal LongGunScout(Transform root, Material steel, Material flat, Material sprites, bool enemy, bool printed = false)
        {
            _enemy = enemy;
            _steel = steel;
            _truck = Node(root, enemy ? "Long gun enemy scout" : "Long gun scout");
            Visible(_truck, false);
            _standard = Node(_truck, "Reconnaissance chassis");
            if (printed) _sheet = new ShowcaseExterior.ReconSheet(sprites);
            ShowcaseExterior.ScoutCar(_standard, steel, flat, enemy, _wheels, out _mast, out _binoculars, _sheet);
            _engineers = ShowcaseExterior.ScoutHoist(_standard, steel, _sheet);
            _sheet?.Seal();
            Visible(_engineers, false);
            _effects = new LongGunEffects(_truck, sprites);
            if (printed)
            {
                _ground = _effects.Pool(_truck, 5, Mask.Glow, -9);
                foreach (var r in _ground) r.name = "Operation contact shade";
            }
            _dust = _effects.Pool(_truck, 6, Mask.Smoke, 3);
            _lamp = _effects.SpriteView(_truck, Mask.Glow, 5);
            _beam = _effects.SpriteView(_truck, Mask.Flame, 4);
        }

        internal void Mission(EngineerMission mission, bool dismounted, bool working = false)
        {
            if (_effects.Disposed) return;
            _mission = mission;
            _dismounted = dismounted;
            _working = working;
            Visible(_engineers, mission == EngineerMission.BridgeLayer);
        }

        internal void Sample(float? x, float time, bool returning, float lift = 0)
        {
            if (_effects.Disposed) return;
            if (!x.HasValue)
            {
                if (_visible)
                {
                    Visible(_truck, false);
                    _truck.localPosition = default;
                    _x = _time = _lastMotion = _mastLevel = 0;
                    _visible = false;
                }
                return;
            }

            float at = x.Value;
            // Do not infer motion across a gap in visibility or a time reset.
            if (!_visible || time < _time)
            {
                _lastMotion = time - 2;
                _mastLevel = 0;
                _stride = 0;
                _facing = _enemy == returning ? 1 : -1;
            }
            else
            {
                float travel = at - _x;
                if (travel != 0)
                {
                    // A redirected patrol may move homewards without Recall.
                    // Preserve its last real heading while halted or building.
                    int next = travel > 0 ? 1 : -1;
                    _stride = ShowcaseExterior.EngineerParty.AdvanceStride(_stride, travel, next != _facing);
                    _facing = next;
                    _lastMotion = time;
                }
                // Fold faster than the motor extends the mast. A frame at
                // rest during a turn must not pop the aerial upright.
                float rate = time - _lastMotion > .19f ? 1.29f : -2.91f;
                _mastLevel = Mathf.Clamp01(_mastLevel + (time - _time) * rate);
            }
            _x = at;
            _time = time;
            _visible = true;
            int sign = _facing;
            _truck.localPosition = new Vector3(at, lift, -3.64f);
            _truck.localScale = new Vector3(sign, 1, 1);
            bool foot = _mission == EngineerMission.Foot;
            bool team = foot || _mission == EngineerMission.Carrier;
            Visible(_standard, !team);
            if (team)
            {
                if (_party == null)
                {
                    if (_sheet != null) _detachment = new ShowcaseExterior.ReconSheet(_sheet.Finish, 1024);
                    _party = new ShowcaseExterior.EngineerParty(_truck, _steel, _enemy, _detachment);
                    _detachment?.Seal();
                }
                _party.Sample(foot, _dismounted, _working, time, time - _lastMotion, at, sign, _stride);
            }
            else _party?.Hide();
            for (int i = 0; i < _wheels.Length; i++)
            {
                float angle = sign * (i * 131 - at / Radius * Mathf.Rad2Deg);
                _wheels[i].localRotation = Quaternion.AngleAxis(angle, Vector3.forward);
            }

            if (_ground != null) GroundContact(foot, team);

            float pause = time - _lastMotion;
            float parked = Mathf.SmoothStep(0, 1, _mastLevel);
            float sway = Mathf.Sin(4.47f * time) * (1.3f + parked);
            _mast.localRotation = Quaternion.AngleAxis(-12 - 72 * parked + sway, Vector3.forward);
            _binoculars.localRotation = Quaternion.AngleAxis(3 + 5.1f * parked * Mathf.Sin(time * 1.87f),
                Vector3.forward);
            float lamp = _mission == EngineerMission.Carrier ? 2.44f : 1.951f;
            Draw(_lamp, new Vector2(lamp, .963f), 0, .89f, .71f, new Color(1, .796f, .376f, foot ? 0 : .73f));
            Draw(_beam, new Vector2(lamp+1.177f, .658f), -14, 2.891f, .917f, new Color(1, .78f, .342f, foot ? 0 : .181f));
            float dust = Mathf.Clamp01(1 - pause * 1.83f);
            for (int i = 0; i < _dust.Length; i++)
            {
                float f = Mathf.Repeat(time * 1.39f + i / (float)_dust.Length, 1);
                float y = .098f + (.44f + (i % 3) * .084f) * f;
                float r = (.326f + .991f * f) * (foot ? .39f : 1);
                Draw(_dust[i], new Vector2(-1.55f - f * 2.17f, y), i * 137 + 51 * f,
                    r * 1.64f, r, new Color(.767f, .61f, .407f, .53f * dust * (1 - f)));
            }
            Visible(_truck, true);
        }

        private void GroundContact(bool onFoot, bool team)
        {
            // Light is diffuse at the ground. Keep a narrower patch directly
            // under each tyre. Contact shadows belong to the unit, not its FX.
            Color shade = new(.084f, .059f, .044f, onFoot ? 0 : .68f);
            Draw(_ground[0], new Vector2(-.147f, .048f), 0, team ? 10.36f : 8.67f, 1.18f, shade);
            for (int i = 0; i < 4; i++)
            {
                float x = 0;
                if (team) x = ShowcaseExterior.EngineerParty.HubX(i);
                else if (i < _wheels.Length) x = _wheels[i].localPosition.x;
                shade.a = onFoot || (!team && i == 3) ? 0 : .79f;
                Draw(_ground[i + 1], new Vector2(x, .013f), 0, 1.968f, .392f, shade);
            }
        }

        public void Dispose()
        {
            if (!_effects.Disposed && _truck != null) Visible(_truck, false);
            if (!_effects.Disposed)
            {
                _sheet?.Dispose();
                _detachment?.Dispose();
            }
            _effects.Dispose();
        }
    }

    internal static partial class ShowcaseExterior
    {
        internal static void ScoutCar(Transform truck, Material steel, Material flat, bool enemy,
            Transform[] wheels, out Transform mast, out Transform binoculars, ReconSheet sheet = null)
        {
            Transform Part(Press p, string name, bool paint = false)
            {
                if (sheet != null) return p.Print(truck, "Long gun scout " + name, sheet);
                p.Mount(truck, "Long gun scout " + name, paint ? flat : steel);
                return truck.GetChild(truck.childCount - 1);
            }

            int enamel = enemy ? 0x855445 : MarchPine;
            var car = new Press();
            car.Panel(-2.115f, .47f, 2.122f, .824f, .27f, Coal, .098f, .036f, .662f);
            car.Plate(.448f, Steel, .758f, .063f, P(-2.16f, .751f), P(-1.979f, 1.24f),
                P(-1.597f, 1.482f), P(.684f, 1.482f), P(1.963f, 1.096f),
                P(2.16f, .74f), P(2.061f, .578f), P(-2.03f, .578f));
            car.Plate(.564f, enamel, .112f, .048f, P(-2.023f, .87f), P(-1.917f, 1.209f),
                P(-1.567f, 1.425f), P(.669f, 1.425f), P(1.901f, 1.055f),
                P(1.946f, .873f), P(1.679f, .813f), P(-1.91f, .813f));
            car.Plate(.66f, Olive, .63f, .043f, P(-.822f, 1.349f), P(-.569f, 1.669f),
                P(.451f, 1.669f), P(.893f, 1.345f));
            car.Panel(-.616f, 1.596f, .504f, 1.702f, .686f, Steel, .036f, .012f);
            car.Panel(-.532f, 1.397f, .581f, 1.562f, .705f, Ink, .042f, .014f);
            for (int i = 0; i < 3; i++)
            {
                float x = -.459f + i * .336f;
                car.Box(x, 1.463f, x + .24f, 1.523f, .724f, 0xb58545);
                car.Box(x, 1.465f, x + .24f, 1.481f, .729f, Chalk);
            }
            car.Panel(.003f, .557f, .738f, 1.339f, .686f, Shade, .061f);
            car.Panel(.048f, .628f, .69f, 1.304f, .723f, enamel, .034f, .018f);
            car.Box(.16f, 1.149f, .532f, 1.186f, .753f, Bare);
            car.Box(.173f, 1.144f, .51f, 1.169f, .754f, Ink);
            car.Stud(.121f, .727f, .764f, .026f);
            car.Stud(.613f, .727f, .764f, .026f);
            car.Panel(.873f, .948f, 1.449f, 1.158f, .691f, Coal, .039f);
            Slats(car, .912f, .984f, 1.386f, 1.128f, .724f, 2);
            car.Panel(-2.12f, .82f, -1.834f, 1.197f, .668f, Shade, .056f);
            car.Box(-2.099f, .952f, -1.923f, 1.088f, .679f, 0xc84425);
            car.Panel(1.654f, .893f, 2.063f, 1.061f, .691f, Ink, .048f);
            car.Box(1.837f, .936f, 2.032f, 1.021f, .712f, Glow);
            car.Bar(P(-2.084f, .529f), P(-1.943f, .853f), .122f, .773f, Steel, .019f);
            car.Panel(1.693f, .503f, 2.158f, .674f, .772f, Steel, .046f);
            car.Stud(2.032f, .58f, .799f, .049f);
            car.Studs(P(-1.64f, 1.355f), P(-.876f, 1.355f), 5, .744f, .023f);
            Part(car, "armoured hull");

            // Silhouettes remain distinct even if the paint colours blur.
            var marks = new Press();
            marks.Panel(-1.741f, .911f, -.263f, 1.314f, .768f, enemy ? 0x9e4229 : MarchPine, .071f);
            if (enemy)
            {
                for (int i = 0; i < 2; i++)
                {
                    float x = -1.533f + i * .543f;
                    marks.Bar(P(x, 1.265f), P(x + .373f, 1.119f), .123f, .816f, Chalk);
                    marks.Bar(P(x, .967f), P(x + .373f, 1.119f), .123f, .816f, Chalk);
                }
            }
            else
            {
                marks.Bar(P(-1.562f, .961f), P(-1.288f, 1.261f), .175f, .816f, Chalk);
                marks.Bar(P(-1.237f, .961f), P(-.953f, 1.261f), .212f, .816f, Ochre);
                marks.Bar(P(-.91f, .961f), P(-.625f, 1.261f), .092f, .816f, Chalk);
            }
            Part(marks, "paint", true);

            for (int i = 0; i < wheels.Length; i++)
            {
                float x = i == 0 ? -1.448f : i == 1 ? -.364f : 1.288f;
                var wheel = new Press();
                wheel.Disk(0, 0, .436f, .82f, 0x242421, 32, .045f, .23f);
                wheel.Disk(0, 0, .359f, .854f, Ink, 30);
                wheel.Disk(0, 0, .287f, .877f, Bare, 24, .038f, .063f);
                wheel.Disk(0, 0, .224f, .901f, Shade, 22);
                for (int j = 0; j < 5; j++)
                {
                    Vector2 v = Polar(j * 2 * Mathf.PI / 5);
                    wheel.Bar(v * .119f, v * .251f, .074f, .917f, Steel);
                    wheel.Bar(v * .347f, v * .411f, .081f, .936f, 0x484742);
                }
                wheel.Bar(P(.153f, 0), P(.324f, 0), .075f, .944f, enemy ? Rust : Ochre);
                wheel.Disk(0, 0, .143f, .955f, Bare, 10, .016f, .071f);
                wheel.Disk(0, 0, .104f, .972f, Coal, 10);
                wheel.Stud(0, 0, .979f, .061f);
                wheels[i] = Part(wheel, "wheel " + i);
                wheels[i].localPosition = P(x, .436f);
            }

            var aerial = new Press();
            aerial.Bar(P(0, 0), P(-1.756f, 0), .032f, .579f, Ink);
            aerial.Bar(P(0, 0), P(-.49f, 0), .079f, .61f, Bare);
            for (int i = 0; i < 3; i++)
                aerial.Box(-.134f - i * .081f, -.071f, -.086f - i * .081f, .072f, .646f, Shade);
            aerial.Disk(0, 0, .098f, .749f, Steel, 12, .019f, .082f);
            aerial.Stud(0, 0, .766f, .049f);
            aerial.Disk(-1.76f, 0, .044f, .638f, 0xad5e33, 8);
            mast = Part(aerial, "aerial");
            mast.localPosition = P(-.344f, 1.717f);

            var sight = new Press();
            for (int i = 0; i < 2; i++)
            {
                float x = -.104f + i * .128f, y = .112f - i * .164f;
                float z = .631f + i * .147f;
                sight.Tube(x - .19f, x + .367f, y, z, .101f, Moss);
                sight.Tube(x - .296f, x - .166f, y, z, .073f, Ink);
                sight.Tube(x + .244f, x + .467f, y, z, .126f, Steel);
                sight.Tube(x + .404f, x + .489f, y, z, .133f, Ink);
                sight.Tube(x + .482f, x + .513f, y, z, .089f, 0x92d0b1);
            }
            sight.Disk(0, -.12f, .129f, .917f, Shade, 12, .026f, .065f);
            sight.Stud(0, -.12f, .937f, .057f);
            binoculars = Part(sight, "binoculars");
            binoculars.localPosition = P(.167f, 1.879f);
        }
    }
}
