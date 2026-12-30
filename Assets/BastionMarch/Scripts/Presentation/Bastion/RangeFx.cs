using System;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>One view of one hull. The optical relay is a separate
    /// instance and receives no equipment, crews, fire or integrity data.
    /// All coordinates and delivery segments are already observer-local.</summary>
    internal sealed partial class RangeFx : IDisposable
    {
        internal static readonly Vector2 Pivot = new((float)RangeArmament.AxisX, (float)RangeArmament.AxisY);
        internal const float Reach = (float)RangeArmament.Barrel;
        internal const int ContactSlots = 4;
        private const float Interval = .1f;
        private const float Continuous = .94f, Pulse = .22f;
        private readonly Transform _view, _dynamic, _flash;
        private readonly Material _flat;
        private readonly LongGunEffects _fx;
        private readonly ShowcaseExterior.RangeStation _mount;
        private readonly SpriteRenderer[] _muzzle, _sleeve;
        private readonly Flight[] _flights;
        private int _rayCount, _boltCount;
        private readonly Contact[] _contacts;
        private readonly Sprite _strip;
        private bool _enabled, _cutaway;
        private float _time;

        internal RangeFx(Transform body, Material steel, Material flat, Material sprites)
        {
            _flat = flat;
            _view = Node(body, "Range armament");
            _mount = new ShowcaseExterior.RangeStation(_view, steel, flat);
            _dynamic = Node(_view, "Range effects");
            _fx = new LongGunEffects(_dynamic, sprites);

            _flash = Node(_dynamic, "Range discharge");
            _muzzle = _fx.Pool(_flash, 3, Mask.Glow, 12);
            _sleeve = _fx.Pool(_flash, 4, Mask.Flame, 13);
            _strip = Strip();
            _flights = new[] { new Flight(_fx, _strip, ""), new Flight(_fx, _strip, "second ") };
            _contacts = new Contact[ContactSlots]
            {
                new(_fx, "Range contact"), new(_fx, "Range second contact"),
                new(_fx, "Range third contact"), new(_fx, "Range fourth contact")
            };
            PrepareScars();
            Sample(0, true, false, RangeWeapon.Standard, 0, 2);
        }

        // Sample starts a new presentation frame. A caller then supplies
        // just the paths and contact still visible in that frame. No hidden
        // track, old relay bearing or cached impact remains in the next one.
        internal void Sample(float time, bool enabled, bool cutaway, RangeWeapon weapon, float degrees,
            float age, bool visibleMount = true)
        {
            if (_fx.Disposed) return;
            _enabled = enabled;
            _cutaway = cutaway;
            _time = time;
            bool direct = RangeArmament.Direct(weapon);
            if (!direct) degrees = 0;
            bool burst = weapon == RangeWeapon.MachineGun;
            bool plasma = weapon == RangeWeapon.Plasma;
            float since = burst ? Mathf.Repeat(age, Interval) : age;
            float stop = burst ? Interval * RangeArmament.Burst : plasma ? .31f :
                weapon == RangeWeapon.ContinuousLaser ? Continuous : Pulse;
            bool shooting = direct && age >= 0 && age < stop && visibleMount && enabled;
            float slide = shooting && (burst || plasma) ?
                (burst ? .139f : .223f) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(since / (burst ? Interval : .31f))) : 0;
            _mount.Pose(weapon, degrees, slide, visibleMount);
            Visible(_dynamic, enabled);
            _rayCount = _boltCount = 0;
            foreach (var flight in _flights)
            {
                Visible(flight.Ray, false);
                Visible(flight.Bolt, false);
            }
            foreach (var hit in _contacts) hit.Hide();
            Visible(_scars, !cutaway);
            DamageFrame();
            if (!Visible(_flash, shooting)) return;
            float a = degrees * Mathf.Deg2Rad;
            var along = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            _flash.localPosition = Pivot + along * (Reach - slide);
            float strength = weapon == RangeWeapon.ContinuousLaser
                ? .8f + .2f * Mathf.Sin(time * 48) : Mathf.Clamp01(1 - since / (burst ? .067f : stop));
            var color = Colour(weapon, strength);
            float size = (burst ? 1.94f : plasma ? 4.81f : 2.92f) * (.47f + strength);
            Draw(_muzzle[0], default, 0, size, size, color);
            Draw(_muzzle[1], default, degrees, size * .32f, size * .221f, White(strength));
            Draw(_muzzle[2], along * -1.337f, degrees, 2.574f, 1.35f,
                Colour(weapon, plasma ? strength * .7f : 0));
            for (int i = 0; i < _sleeve.Length; i++)
            {
                float angle = degrees + (i == 0 || i == 3 ? 0 : i == 2 ? 63 : -63);
                float width = size * (i == 0 ? .831f : .372f);
                var dir = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                Draw(_sleeve[i], dir * (.295f * width), angle, width, .672f * width,
                    i == 3 ? White(burst || plasma ? strength * .76f : 0) :
                    Colour(weapon, burst || plasma ? strength : 0));
            }
        }

        private static Color Colour(RangeWeapon weapon, float alpha) => weapon switch
        {
            RangeWeapon.Plasma => new Color(.32f, .941f, 1, alpha),
            RangeWeapon.Laser => new Color(1, .239f, .091f, alpha),
            RangeWeapon.ContinuousLaser => new Color(1, .537f, .091f, alpha),
            RangeWeapon.MachineGun => new Color(1, .811f, .291f, alpha),
            RangeWeapon.Piercing => new Color(1, .814f, .53f, alpha),
            RangeWeapon.Incendiary => new Color(1, .241f, .051f, alpha),
            _ => new Color(1, .511f, .096f, alpha)
        };

        private static Color White(float alpha) => new(1, .977f, .891f, alpha);

        internal void Bolt(Vector2 localPoint, Vector2 direction, bool visible)
        {
            if (_fx.Disposed || !_enabled || !visible || _boltCount >= _flights.Length) return;
            var flight = _flights[_boltCount++];
            Visible(flight.Bolt, true);
            flight.Bolt.localPosition = localPoint;
            flight.Bolt.localRotation = Quaternion.AngleAxis(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg,
                Vector3.forward);
            float pulse = .813f + .187f * Mathf.Sin(38.55f * _time);
            // The core is at the simulated point. The hot wake extends only
            // backwards, so no glow is extrapolated towards a future hit.
            Draw(flight.Bloom[0], default, 0, 6, 4.21f, new Color(.13f, .622f, .955f, .714f * pulse));
            Draw(flight.Bloom[1], default, 0, 2.94f, 2.116f, new Color(.51f, 1, .92f, .94f));
            for (int i = 0; i < 4; i++)
            {
                float t = Mathf.Repeat(i * .25f + _time * 3.18f, 1);
                var p = new Vector2(-.663f - 3.422f * t, .213f * Mathf.Sin(t * 11) * t);
                Draw(flight.Bloom[i + 2], p, 0, 4.01f, 1.66f * (1 - t), new Color(.227f, .776f, 1, .92f * (1 - t)));
            }
            Draw(flight.Bloom[6], default, 0, 1.771f, 1.428f * pulse, White(1));
        }

        public void Dispose()
        {
            if (_fx.Disposed) return;
            RestoreCrew();
            _aid?.Release();
            if (_view != null) Visible(_view, false);
            _fx.Dispose();
            if (_strip == null) return;
            var sheet = _strip.texture;
            if (Application.isPlaying) { Object.Destroy(_strip); Object.Destroy(sheet); }
            else { Object.DestroyImmediate(_strip); Object.DestroyImmediate(sheet); }
        }
    }
}
