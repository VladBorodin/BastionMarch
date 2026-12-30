using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class RangeFx
    {
        internal void Impact(Vector2 localPoint, RangeWeapon weapon, float age, int slot = 0)
        {
            if (_fx.Disposed || !_enabled || (uint)slot >= _contacts.Length) return;
            _contacts[slot].Sample(localPoint, weapon, age);
        }

        // Silhouette-only normal for flashes on either projection. Detailed
        // integrity and exact face geometry enter only via the owner's Damage.
        private static float Outward(Vector2 p)
        {
            if (Mathf.Abs(p.y) < .002f) return -90;
            if (p.y < 0 || Mathf.Abs(p.y - 2 * Mathf.RoundToInt(p.y / 2)) < .002f) return 90;
            return p.x > 24 ? 0 : 180;
        }

        private sealed class Contact
        {
            private readonly Transform _root;
            private readonly SpriteRenderer[] _dust, _spalls, _tongues;
            private readonly SpriteRenderer _glow, _hot;

            internal Contact(LongGunEffects fx, string label)
            {
                _root = Node(fx.Body, label);
                _glow = fx.SpriteView(_root, Mask.Glow, 11);
                _hot = fx.SpriteView(_root, Mask.Glow, 15);
                _dust = fx.Pool(_root, 9, Mask.Smoke, 10);
                _tongues = fx.Pool(_root, 8, Mask.Flame, 12);
                _spalls = fx.Pool(_root, 23, Mask.Spark, 14);
            }

            internal void Hide() => Visible(_root, false);

            internal void Sample(Vector2 point, RangeWeapon weapon, float age)
            {
                if (!Visible(_root, age >= 0 && age < Lifetime)) return;
                _root.localPosition = point;
                bool piercing = weapon == RangeWeapon.Piercing;
                bool blast = weapon == RangeWeapon.HighExplosive;
                bool fuel = weapon == RangeWeapon.Incendiary;
                bool plasma = weapon == RangeWeapon.Plasma;
                bool held = weapon == RangeWeapon.ContinuousLaser;
                bool laser = held || weapon == RangeWeapon.Laser;
                bool burst = weapon == RangeWeapon.MachineGun;
                float expansion = blast ? 1.41f : plasma ? 1.21f : laser || burst ? .326f : piercing ? .539f : 1;
                float stop = held ? Continuous : burst ? Interval * (RangeArmament.Burst - 1) : 0;
                float after = Mathf.Max(0, age - stop);
                float elapsed = burst && age < stop ? Mathf.Repeat(age, Interval) : after;
                float life = fuel ? .694f : blast ? .43f : burst ? .089f : held ? .222f : .284f;
                float heat = Mathf.Clamp01(1 - elapsed / life);
                if (held) heat *= .861f + .139f * Mathf.Cos(age * 53);
                float scale = expansion * (1 - Mathf.Exp(-8.97f * elapsed));
                float outward = Outward(point);
                float radius = 6.84f * expansion + 5.61f * scale;
                Draw(_glow, default, 0, radius, radius, Colour(weapon, heat));
                Draw(_hot, default, 0, radius * .414f, radius * .414f, White(heat * heat));

                for (int i = 0; i < _tongues.Length; i++)
                {
                    float spread = blast || plasma ? 43 : piercing ? 8 : laser ? 16 : 27;
                    float a = outward + (i - 3.5f) * spread;
                    float r = Mathf.Deg2Rad * a;
                    float length = (.735f * expansion + scale * 2.947f) * (1.284f + .417f * (i % 3));
                    var at = new Vector2(Mathf.Cos(r), Mathf.Sin(r)) * (.284f * length);
                    if (fuel) at += new Vector2(0, 3.8f * elapsed - 8.2f * elapsed * elapsed);
                    var tint = i % 3 == 2 ? White(heat * .727f) : Colour(weapon, heat);
                    Draw(_tongues[i], at, fuel ? 82 + 4 * i : a, length, length * (piercing ? .277f : .687f), tint);
                }

                for (int i = 0; i < _spalls.Length; i++)
                {
                    // Repeated strikes and sustained cuts keep throwing new
                    // particles while earlier ones fall. No frame history.
                    float launch = held ? i * (Continuous / _spalls.Length) :
                        burst ? (i % RangeArmament.Burst) * Interval : 0;
                    float t = Mathf.Max(0, age - launch);
                    bool flake = !laser && !burst && !plasma && !fuel && i % 3 == 0;
                    float lifeSpan = flake ? .891f : fuel ? .759f : burst ? .193f : .459f;
                    float alpha = age < launch ? 0 : Mathf.Clamp01((lifeSpan - t) * 7.041f);
                    float spread = piercing ? 31 : blast || plasma ? 149 : 97;
                    float a = Mathf.Deg2Rad * (outward + spread * Mathf.Sin(i * 5.57f));
                    float speed = (4.62f + i % 9 * .948f) * (piercing ? 1.672f : laser ? .518f : 1);
                    float vx = Mathf.Cos(a) * speed;
                    float vy = Mathf.Sin(a) * speed + 1.87f;
                    var at = new Vector2(t * vx, t * (vy - t * 9.79f));
                    float tilt = flake ? i * 121 + t * 481 : Mathf.Atan2(vy - t * 19.58f, vx) * Mathf.Rad2Deg;
                    var tint = flake ? new Color(.294f, .241f, .177f, alpha) :
                        plasma && i % 3 != 1 ? Colour(weapon, alpha) : new Color(1, .52f + .36f * heat, .183f, alpha);
                    float streak = piercing ? 2.162f : burst || laser ? .713f : .961f;
                    Draw(_spalls[i], at, tilt, flake ? .569f : streak, flake ? .446f : fuel ? .307f : .171f, tint);
                }

                for (int i = 0; i < _dust.Length; i++)
                {
                    float t = age / Lifetime;
                    float swell = 1 - Mathf.Exp(-4.937f * t);
                    float x = Mathf.Cos(i * 2.416f) * swell * (.66f + i * .346f) * expansion - .841f * t;
                    float y = (i % 4 - 1) * .771f * swell * expansion + (i % 3 + .82f) * 1.786f * t;
                    float size = (.73f + 3.384f * swell + t * (2.18f + .349f * i)) * expansion;
                    float c = (plasma ? .451f : fuel ? .155f : .24f) + .051f * (i % 5);
                    float alpha = Mathf.Clamp01((1 - t) * 1.274f) * (burst || laser ? .52f : .921f);
                    var tint = plasma ? new Color(c * .788f, c, c + .104f, alpha) :
                        new Color(c + heat * .51f, c * .91f + heat * .138f, c * .798f, alpha);
                    Draw(_dust[i], new Vector2(x, y), 134 * i + t * 73, size, size * .913f, tint);
                }
            }
        }
    }
}
