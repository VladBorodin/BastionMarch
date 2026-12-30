using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class LongCarriage
        {
            // Use the common elevation gear and recoil slide. Position and
            // length come exclusively from this hull's two weapon sockets.
            internal LongCarriage(Transform station, Material metal, Material flat, float length, float height)
            {
                Transform Part(string name, Press part, bool unlit = false)
                {
                    part.Mount(station, "Operation " + name, unlit ? flat : metal);
                    return station.GetChild(station.childCount - 1);
                }

                Part("pedestal", Pedestal()).localScale = new Vector3(1, (height + .045f) / 2.57f, 1);
                _slide = Part("barrel", Barrel());
                _slide.localScale = new Vector3(length / 10.5f, 1, 1);
                _saddle = Part("saddle", Saddle());
                _pinion = Part("pinion", Pinion());
                _pinion.localPosition = P(.12f, -1.775f);
                _ram = Part("jack", Ram());
                _ram.localPosition = JackFoot;
                _rod = Part("rod", Rod());
                _ready = Part("ready", Signal(true), true).gameObject;
                _fault = Part("offline", Signal(false), true).gameObject;
            }
        }

        internal sealed class OperationWeapons
        {
            private readonly LongCarriage _mount;
            private readonly Vector2 _axis, _nose;
            private readonly float _tube, _bore;
            private readonly float _scale;
            private readonly Transform _elevation, _slide, _sight, _kinetic, _optical, _flash;
            private readonly Discharge _blast;
            private readonly SpriteRenderer[] _jet, _wake;
            private readonly SpriteRenderer _spot, _core, _pilot;

            internal OperationWeapons(Transform parent, OperationHull hull, Material steel, Material flat,
                LongGunEffects fx)
            {
                _axis = P((float)hull.TurretPivot.X, (float)hull.TurretPivot.Y);
                _nose = P((float)hull.GunPivot.X, (float)hull.GunPivot.Y);
                _tube = (float)hull.BarrelLength;
                _bore = (float)hull.GunLength;
                var roof = Node(parent, "Operation turret");
                roof.localPosition = _axis;
                _scale = hull.Stationary || hull.Frame == OpFrame.Tracked ? .647f : .574f;
                roof.localScale = new Vector3(_scale, _scale, 1);
                _mount = new LongCarriage(roof, steel, flat, _tube / _scale, (_axis.y - (float)hull.Height) / _scale);
                _blast = new Discharge(fx);
                var post = Node(parent, "Operation bow gun");
                post.localPosition = _nose;
                _elevation = Node(post, "Operation bow bearing");
                _slide = Node(_elevation, "Operation bow slide");
                _kinetic = Node(_slide, "Operation muzzle brake");
                _optical = Node(_slide, "Operation aperture");
                _sight = Node(post, "Operation firing circuit");
                var b = new Press();
                b.Plate(2.954f, Shade, .631f, .061f, P(-1.43f, -.61f), P(-1.43f, .627f),
                    P(-.36f, .824f), P(.382f, .491f), P(.532f, -.341f), P(-.171f, -.721f));
                b.Panel(-1.309f, -.469f, -.516f, .426f, 3.082f, Steel);
                Slats(b, -1.213f, -.324f, -.615f, .244f, 3.106f, 5);
                b.Disk(0, 0, .595f, 3.62f, Steel, 24, .061f, .55f);
                b.Disk(0, 0, .512f, 3.67f, Bare, 24, .031f, .122f);
                b.Disk(0, 0, .389f, 3.69f, Coal, 16);
                b.Disk(0, 0, .213f, 3.72f, MarchPine, 12, .026f, .088f);
                for (int j = 0; j < 9; j++)
                {
                    var p = Polar(j * 2 * Mathf.PI / 9) * .452f;
                    b.Stud(p.x, p.y, 3.698f, .044f);
                }
                b.Mount(post, "Operation cheek", steel);
                b = new Press();
                b.Disk(0, 0, .096f, 3.763f, 0xe6b660, 12);
                b.Mount(_sight, "Operation safety", flat);
                b = new Press();
                b.Panel(-1.07f, -.353f, 1.669f, .341f, 3.24f, Moss, .119f);
                b.Panel(.562f, -.252f, 1.591f, .164f, 3.293f, Coal, .045f);
                Chevrons(b, .661f, -.179f, 5, .262f, 3.328f);
                b.Tube(-.332f, 1.516f, .437f, 3.037f, .096f, Steel);
                b.Tube(1.197f, 1.46f, .437f, 3.058f, .138f, Bare);
                b.Pipe(3.21f, CastMetal, .045f, P(-.948f, .208f), P(-.756f, .47f), P(.213f, .47f));
                b.Stud(-.86f, -.18f, 3.32f, .056f);
                b.Mount(_elevation, "Operation slide block", steel);
                b = new Press();
                b.Tube(.19f, _bore - .132f, 0, 2.88f, .169f, Bare);
                b.Tube(.537f, .571f * _bore, 0, 2.88f, .263f, Steel);
                for (int j = 0; j < 5; j++)
                {
                    float x = _bore * (.43f + j * .049f);
                    b.Tube(x, x + .135f, 0, 2.88f, .282f, j == 4 ? CastMetal : Shade);
                }
                b.Tube(1.22f, .51f * _bore, -.304f, 2.781f, .072f, Steel);
                b.Tube(_bore - .92f, _bore - .73f, 0, 2.88f, .208f, Coal);
                b.Mount(_slide, "Operation direct barrel", steel);
                b = new Press();
                b.Tube(_bore - .681f, _bore, 0, 2.88f, .266f, Shade);
                b.Tube(_bore - .13f, _bore, 0, 2.88f, .277f, Bare);
                for (int j = 0; j < 3; j++)
                    b.Box(_bore - .622f + .163f * j, -.117f, _bore - .536f + .163f * j, .13f, 3.177f, Ink);
                b.Mount(_kinetic, "Operation ports", steel);
                b = new Press();
                b.Tube(_bore - .86f, _bore, 0, 2.88f, .247f, Shade);
                for (int j = 0; j < 4; j++)
                    b.Tube(_bore - .819f + .235f * j, _bore - .712f + .235f * j, 0, 2.88f,
                        .301f, j == 3 ? 0x7ca8a7 : CastMetal);
                b.Mount(_optical, "Operation induction rings", steel);
                _flash = Node(fx.Body, "Operation direct flash");
                _spot = fx.SpriteView(_flash, Mask.Glow, 12);
                _core = fx.SpriteView(_flash, Mask.Glow, 14);
                _pilot = fx.SpriteView(_flash, Mask.Glow, 11);
                _jet = fx.Pool(_flash, 4, Mask.Flame, 13);
                _wake = fx.Pool(_flash, 6, Mask.Smoke, 11);
            }

            private const int CastMetal = 0xab7848;

            internal void Sample(float elevation, float direct, float since, float age, RangeWeapon weapon,
                bool working, bool bow, bool effects)
            {
                Vector2 along = Polar(elevation * Mathf.Deg2Rad);
                float rise = Mathf.Clamp01(since / .071f);
                float kick = .663f * rise * (2 - rise) * Mathf.SmoothStep(1, 0, (since - .071f) / .77f);
                _mount.Pose(elevation, along, kick, working);
                if (effects) _blast.Sample(_axis + along * (_tube - kick * _scale), along, elevation, since);

                bool machine = weapon == RangeWeapon.MachineGun;
                bool plasma = weapon == RangeWeapon.Plasma;
                bool beam = weapon == RangeWeapon.Laser || weapon == RangeWeapon.ContinuousLaser;
                float life = machine ? .1f * RangeArmament.Burst : plasma ? .329f :
                    weapon == RangeWeapon.ContinuousLaser ? .94f : .226f;
                bool active = age >= 0 && age < life;
                float pulse = machine ? Mathf.Repeat(age, .1f) : age;
                float slide = active && !beam ? (machine ? .11f : .213f) *
                    Mathf.Sin(Mathf.PI * Mathf.Clamp01(pulse / (machine ? .1f : life))) : 0;
                _elevation.localRotation = Quaternion.AngleAxis(direct, Vector3.forward);
                _slide.localPosition = P(-slide, 0);
                Visible(_kinetic, !beam && !plasma);
                Visible(_optical, beam || plasma);
                Visible(_sight, bow);
                if (!effects || !Visible(_flash, age >= 0 && age < life + .677f)) return;
                _flash.localPosition = _nose + Polar(direct * Mathf.Deg2Rad) * (_bore - slide);
                _flash.localRotation = _elevation.localRotation;
                float alpha = !active ? 0 : beam ? .89f + .11f * Mathf.Cos(age * 56) :
                    Mathf.Clamp01(1 - pulse / (machine ? .079f : life));
                float size = (machine ? 2.61f : plasma ? 5.94f : 4.12f) * (.44f + alpha);
                var tint = plasma ? new Color(.283f, .852f, 1, alpha) :
                    beam ? new Color(1, .157f, .056f, alpha) : new Color(1, .636f, .14f, alpha);
                Draw(_spot, default, 0, size, size, tint);
                Draw(_core, default, 0, .409f * size, .238f * size, new Color(1, .971f, .831f, alpha));
                Draw(_pilot, P(-.583f, 0), 0, 2.8f, 1.72f, beam || plasma ? tint : default);
                for (int i = 0; i < _jet.Length; i++)
                {
                    float angle = i == 2 ? 72 : i == 1 ? -72 : 0;
                    float length = size * (i == 0 ? .784f : .388f);
                    Draw(_jet[i], Polar(angle * Mathf.Deg2Rad) * (.307f * length), angle, length,
                        .384f * length, i == 3 ? new Color(1, 1, .91f, alpha) : tint);
                }
                for (int i = 0; i < _wake.Length; i++)
                {
                    float t = Mathf.Clamp01((age - .034f * i) / (life + .389f));
                    float r = .541f + 1.973f * t;
                    Draw(_wake[i], P((.76f + i * .291f) * t, (.718f + i % 3 * .603f) * t), t * 94 + i * 33,
                        r, r, new Color(.522f, .494f, .439f, (beam ? .11f : .51f) * Mathf.Sin(Mathf.PI * t)));
                }
            }
        }
    }
}
