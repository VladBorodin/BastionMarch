using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class LongCarriage
        {
            internal Transform Slide => _slide;
            internal Transform PedestalMesh { get; }

            // Use the common elevation gear and recoil slide. Position and
            // length come exclusively from the installed weapon socket.
            internal LongCarriage(Transform station, Material metal, Material flat, float length, float height, bool quadrant = false)
            {
                Transform Part(string name, Press part, bool unlit = false)
                {
                    part.Mount(station, "Operation " + name, unlit ? flat : metal);
                    return station.GetChild(station.childCount - 1);
                }

                var foot = Pedestal();
                var saddle = Saddle();
                var barrel = Barrel();
                if (quadrant) Quadrant(foot, saddle, barrel);
                PedestalMesh = Part("pedestal", foot);
                PedestalMesh.localScale = new Vector3(1, (height + .045f) / 2.57f, 1);
                _slide = Part("barrel", barrel);
                _slide.localScale = new Vector3(length / 10.5f, 1, 1);
                _saddle = Part("saddle", saddle);
                _pinion = Part("pinion", Pinion());
                _pinion.localPosition = P(.12f, -1.775f);
                _ram = Part("jack", Ram());
                _ram.localPosition = JackFoot;
                _rod = Part("rod", Rod());
                _ready = Part("ready", Signal(true), true).gameObject;
                _fault = Part("offline", Signal(false), true).gameObject;
            }
        }

        internal sealed partial class OperationWeapons
        {
            private readonly Auxiliary[] _auxiliary;
            private readonly float _seconds;
            private readonly LongCarriage _mount;
            private readonly Vector2 _axis, _nose;
            private Vector2 _roofAxis, _noseAxis, _roofTip, _noseTip;
            private readonly float _tube, _bore;
            private readonly float _scale;
            private readonly Transform _elevation, _slide, _sight, _kinetic, _optical, _flash;
            private readonly Transform _cheek;
            private readonly Discharge _blast;
            private readonly SpriteRenderer[] _jet, _wake;
            private readonly SpriteRenderer _spot, _core, _pilot;

            internal OperationWeapons(Transform parent, OperationHull hull, Material steel, Material flat,
                LongGunEffects fx)
            {
                // Older hulls have two dedicated sockets and a secondary battery.
                // A custom frame has only the sockets that its owner built.
                _seconds=(float)(hull.Tactical ? OperationEngagement.TacticalSeconds : BastionOperation.PhaseSeconds);
                if (hull.Design?.Modern == true || hull.Outpost)
                {
                    _auxiliary = new Auxiliary[hull.Posts.Count];
                    for (int i = 0; i < _auxiliary.Length; i++)
                        _auxiliary[i] = new Auxiliary(parent, hull.Posts[i], steel, flat, fx);
                    return;
                }
                _axis = P((float)hull.TurretPivot.X, (float)hull.TurretPivot.Y);
                _nose = P((float)hull.GunPivot.X, (float)hull.GunPivot.Y);
                _tube = (float)hull.BarrelLength;
                _bore = (float)hull.GunLength;
                var roof = Node(parent, "Operation turret");
                roof.localPosition = _axis;
                _scale = hull.Stationary || hull.Frame == OpFrame.Tracked ? .647f : .574f;
                roof.localScale = new Vector3(_scale, _scale, 1);
                _mount = new LongCarriage(roof, steel, flat, _tube / _scale, (_axis.y - (float)hull.Height) / _scale,
                    hull.Frame == OpFrame.Tracked);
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
                _cheek = post.GetChild(post.childCount - 1);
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
                _auxiliary = new Auxiliary[hull.Posts.Count - 2];
                for (int i = 0; i < _auxiliary.Length; i++)
                    _auxiliary[i] = new Auxiliary(parent, hull.Posts[2 + i], steel, flat, fx);
            }

            private const int CastMetal = 0xab7848;

            internal void Muzzle(bool turret, out Vector2 position, out Vector2 direction)
            {
                position = turret ? _roofTip : _noseTip;
                direction = turret ? _roofAxis : _noseAxis;
            }

            // Return the moving steel, including the actual recoil transform.
            // A pedestal hit must stay put when the tube above it elevates.
            internal Transform Metal(int id, bool barrel) => _mount == null ? _auxiliary[id].Metal(barrel) : id switch
            {
                0 => barrel ? _mount.Slide : _mount.PedestalMesh,
                1 => barrel ? _slide : _cheek,
                _ => _auxiliary[id - 2].Metal(barrel)
            };

            internal void Before()
            {
                foreach (var post in _auxiliary) post.Before();
            }

            internal void SampleAuxiliary(float phase, float swing, bool observe, bool animate, bool effects,
                ref float roofAge, ref float noseAge, ref RangeWeapon direct)
            {
                // Every mount has its own slide and flash. One large discharge
                // can light the surrounding armour and drive the long smoke wake.
                if (_mount == null) roofAge = noseAge = 10;
                float heaviest = 0, brightest = 0;
                foreach (var post in _auxiliary)
                {
                    post.Sample(phase * _seconds, swing, observe, animate, effects);
                    if (_mount != null || !effects || post.Age >= 1) continue;
                    var weapon = post.Weapon;
                    float power = weapon.Spec?.PowerPercent ?? 100;
                    if (weapon.Artillery && power > heaviest)
                    {
                        heaviest = power;
                        _roofTip = post.Tip;
                        _roofAxis = post.Axis;
                        roofAge = post.Age;
                    }
                    else if (!weapon.Artillery && power > brightest)
                    {
                        brightest = power;
                        _noseTip = post.Tip;
                        _noseAxis = post.Axis;
                        noseAge = post.Pulse;
                        direct = weapon.Weapon;
                    }
                }
            }

            // The trunnion is exactly the pivot used to launch the shot. Rear
            // guns turn through 180 degrees in local coordinates on either bank.
            private sealed class Auxiliary
            {
                private readonly OpMount _post;
                private readonly Vector2 _pivot;
                private readonly Transform _bearing, _tube, _flash;
                private readonly Transform _ring;
                private readonly SpriteRenderer _spark, _glow;
                private readonly LongCarriage _mount;
                private readonly Discharge _salvo;
                private readonly Cradle _cradle;
                private readonly float _scale;
                private bool _damage;
                private float _from;
                internal OpMount Weapon => _post;
                internal Vector2 Tip { get; private set; }
                internal Vector2 Axis { get; private set; }
                internal float Age { get; private set; }
                internal float Pulse { get; private set; }

                internal Auxiliary(Transform parent, OpMount post, Material steel, Material flat, LongGunEffects fx)
                {
                    _post = post;
                    Before();
                    _pivot = P((float)post.Pivot.X, (float)post.Pivot.Y);
                    var root = Node(parent, "Operation station " + post.Id);
                    root.localPosition = _pivot;
                    if (post.Spec != null)
                    {
                        _ring = Seat(root, post, steel);
                        _bearing = Node(root, "Operation gun axis");
                        _tube = Node(_bearing, "Operation gun recoil");
                        Ordnance(_tube, post, steel, flat);
                        if (post.Spec.Turret) _cradle = new Cradle(_bearing, post, steel);
                    }
                    else if (post.Artillery)
                    {
                        _scale = .386f;
                        root.localScale = new Vector3(_scale, _scale, 1);
                        _mount = new LongCarriage(root, steel, flat, (float)post.Length / _scale, .94f / _scale);
                    }
                    else
                    {
                        var baseplate = new Press();
                        baseplate.Panel(-.67f, -.707f, .67f, -.509f, 2.67f, Steel, .044f);
                        baseplate.Panel(-.543f, -.55f, .543f, -.452f, 2.7f, Bare, .023f);
                        baseplate.Bar(P(-.426f,-.5f), P(-.14f,.014f), .123f, 2.81f, Steel);
                        baseplate.Bar(P(.426f,-.5f), P(.12f,.014f), .123f, 2.81f, Steel);
                        baseplate.Studs(P(-.54f,-.607f), P(.54f,-.607f), 5, 2.91f, .039f);
                        baseplate.Mount(root, "Operation ring", steel);
                        _ring = root.GetChild(root.childCount - 1);
                        _bearing = Node(root, "Operation gun axis");
                        _tube = Node(_bearing, "Operation gun recoil");
                        var gun = new Press();
                        gun.Tube(.21f, (float)post.Length, 0, 3.04f, .064f, Bare);
                        gun.Tube(.252f, 1.24f, 0, 3.07f, .115f, Steel);
                        gun.Tube(1.724f, (float)post.Length, 0, 3.08f, .104f, Shade);
                        for (int j = 0; j < 5; j++)
                            gun.Box(.54f + .137f * j, -.044f, .62f + .137f * j, .044f, 3.2f, Coal);
                        gun.Panel(-.682f,-.146f,.437f,.178f,3.257f,Shade,.064f);
                        gun.Panel(-.61f,-.096f,-.067f,.112f,3.304f,Moss,.031f);
                        gun.Panel(-.246f,.176f,.23f,.291f,3.238f,Steel,.026f);
                        gun.Box(.078f,.199f,.169f,.264f,3.364f,0xe6b660);
                        gun.Disk(0,0,.172f,3.39f,CastMetal,14,.019f,.035f);
                        gun.Stud(0,0,3.409f,.061f);
                        gun.Mount(_tube, "Operation automatic gun", steel);
                    }
                    if (post.Spec is { Energy: false, Rocket: false } &&
                        (post.Heavy || post.Artillery && (post.InBow || post.Spec.Turret)))
                    {
                        _salvo = new Discharge(fx);
                        return;
                    }
                    _flash = Node(fx.Body, "Operation post flash");
                    _spark = fx.SpriteView(_flash, Mask.Flame, 13);
                    _glow = fx.SpriteView(_flash, Mask.Glow, 12);
                }

                internal Transform Metal(bool barrel) => barrel ? _mount?.Slide ?? _tube : _mount?.PedestalMesh ?? _ring;

                internal void Before() => _from = (float)_post.Angle;

                internal void Sample(float seconds, float swing, bool observe, bool animate, bool effects)
                {
                    if (observe) _damage = _post.Hp <= 0;
                    float angle = Mathf.LerpAngle(_from, (float)_post.Angle, swing);
                    Axis = Polar(angle * Mathf.Deg2Rad);
                    Age = animate && _post.Status == "fired" ? seconds : 10;
                    if (_post.Spec != null)
                    {
                        SampleBattery(angle, effects);
                        return;
                    }
                    float age = Age;
                    var along = Axis;
                    bool heavy = _mount != null;
                    float pulse = heavy ? age : Mathf.Repeat(age, .094f);
                    float kick = pulse < .36f && age < .57f ? Mathf.Sin(Mathf.PI * pulse / (heavy ? .36f : .094f)) : 0;
                    float slide = kick * (heavy ? .23f : .062f);
                    if (heavy) _mount.Pose(angle, along, slide / _scale, !_damage);
                    else
                    {
                        _bearing.localRotation = Quaternion.AngleAxis(_damage ? (_post.Id == 3 ? 193 : -13) : angle,
                            Vector3.forward);
                        _tube.localPosition = P(-slide, 0);
                    }
                    if (!Visible(_flash, effects && age < (heavy ? .237f : .56f))) return;
                    _flash.localPosition = _pivot + along * ((float)_post.Length - slide);
                    float fade = Mathf.Clamp01(1 - pulse / (heavy ? .237f : .086f));
                    float size = (heavy ? 4.36f : 1.27f) * (.36f + fade);
                    Draw(_spark, along * (.37f * size), angle, size, size * .386f,
                        new Color(1, .817f, .54f, fade));
                    Draw(_glow, default, angle, size * 1.48f, size, new Color(1, .482f, .078f, .86f * fade));
                }

                private void SampleBattery(float angle, bool effects)
                {
                    var spec = _post.Spec;
                    bool beam = _post.Weapon is RangeWeapon.Laser or RangeWeapon.ContinuousLaser;
                    bool plasma = _post.Weapon == RangeWeapon.Plasma;
                    float beat = spec.Burst > 1 ? Mathf.Min(.1f, .6f / spec.Burst) : spec.Heavy ? .46f :
                        _post.Weapon == RangeWeapon.ContinuousLaser ? .94f : .284f;
                    float life = beat * spec.Burst;
                    Pulse = Age < life ? Mathf.Repeat(Age, beat) : 10;
                    float recoil = beam || spec.Rocket ? 0 : Mathf.Min((float)_post.Length * .043f, .51f);
                    if (Pulse < beat && recoil > 0 && !spec.Bow && Axis.y > .001f)
                    {
                        // Limit the breech travel against the local deck at
                        // high elevation. Sample only the active recoil stroke.
                        var profile = _post.BarrelProfile;
                        for (int i = 0; i < profile.Count; i++)
                        {
                            var p = profile[i];
                            double height = spec.Elevation + Axis.y * p.X + Axis.x * p.Y;
                            recoil = Mathf.Min(recoil, Mathf.Max(0, (float)height / Axis.y));
                        }
                    }
                    float slide = Pulse < beat ? recoil * Mathf.Sin(Mathf.PI * Pulse / beat) : 0;
                    _bearing.localRotation = Quaternion.AngleAxis(angle, Vector3.forward);
                    _tube.localPosition = P(-slide, 0);
                    _cradle?.Recoil(slide, Pulse);
                    Tip = _pivot + Axis * ((float)_post.Length - slide);
                    if (_salvo != null)
                    {
                        _salvo.Sample(Tip, Axis, angle, effects ? Age : 10);
                        return;
                    }
                    if (!Visible(_flash, effects && Age < life)) return;
                    _flash.localPosition = Tip;
                    float fade = beam ? .87f + .13f * Mathf.Cos(Age * 57) :
                        Mathf.Clamp01(1 - Pulse / (beat * .84f));
                    float size = (spec.Light ? 1.36f : spec.Heavy ? 6.24f : 3.13f) * (.44f + fade);
                    Color tint = beam ? new Color(1, .138f, .043f, fade) :
                        plasma ? new Color(.22f, .78f, 1, fade) : new Color(1, .509f, .067f, fade);
                    Draw(_spark, Axis * (.34f * size), angle, size, size * (beam ? .126f : .43f),
                        new Color(1, .924f, .733f, fade));
                    Draw(_glow, default, angle, size * 1.49f, size, tint);
                }
            }

            internal void Sample(float elevation, float direct, float since, float age, RangeWeapon weapon,
                bool working, bool bow, bool effects)
            {
                if (_mount == null) return;
                Vector2 along = Polar(elevation * Mathf.Deg2Rad);
                float rise = Mathf.Clamp01(since / .071f);
                float kick = .663f * rise * (2 - rise) * Mathf.SmoothStep(1, 0, (since - .071f) / .77f);
                _mount.Pose(elevation, along, kick, working);
                _roofAxis = along;
                _roofTip = _axis + along * (_tube - kick * _scale);
                if (effects) _blast.Sample(_roofTip, along, elevation, since);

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
                _noseAxis = Polar(direct * Mathf.Deg2Rad);
                _noseTip = _nose + _noseAxis * (_bore - slide);
                Visible(_kinetic, !beam && !plasma);
                Visible(_optical, beam || plasma);
                Visible(_sight, bow);
                if (!effects || !Visible(_flash, age >= 0 && age < life + .677f)) return;
                _flash.localPosition = _noseTip;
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
