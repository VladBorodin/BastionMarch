using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class RangeFx
    {
        // A longitudinally uniform strip reaches both endpoints exactly,
        // including a short crop at either end of a much longer shot.
        private static Sprite Strip()
        {
            const int n = 32;
            var pixels = new Color32[n * n];
            for (int j = 0; j < n; j++)
            {
                float a = Mathf.Abs((j + .5f) * 2 / n - 1);
                byte alpha = (byte)(255 * Mathf.SmoothStep(1, 0, a));
                for (int i = 0; i < n; i++) pixels[j * n + i] = new Color32(255,255,255,alpha);
            }
            var tube = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                name = "Range light profile", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp
            };
            tube.SetPixels32(pixels);
            tube.Apply(false, true);
            var view = Sprite.Create(tube, new Rect(0,0,n,n), new Vector2(.5f,.5f), n, 0, SpriteMeshType.FullRect);
            view.hideFlags = HideFlags.DontSave;
            return view;
        }

        // Up to one new discharge per side in a phase. The old bolt of
        // either side may still be in flight when both guns fire together.
        private sealed class Flight
        {
            internal readonly Transform Ray, Bolt;
            internal readonly SpriteRenderer[] Bloom, Tracers;
            internal readonly SpriteRenderer Veil, Column, Core;

            internal Flight(LongGunEffects fx, Sprite strip, string name)
            {
                Ray = Node(fx.Body, "Range " + name + "ray");
                Bolt = Node(fx.Body, "Range " + name + "plasma");
                Bloom = fx.Pool(Bolt, 7, Mask.Glow, 15);
                Tracers = fx.Pool(Ray, RangeArmament.Burst * 2, Mask.Spark, 13);
                Veil = Beam(11);
                Column = Beam(12);
                Core = Beam(13);

                SpriteRenderer Beam(int order)
                {
                    var beam = fx.SpriteView(Ray, Mask.Glow, order);
                    beam.sprite = strip;
                    return beam;
                }
            }
        }

        internal void Ray(Vector2 localFrom, Vector2 localTo, RangeWeapon weapon, float age, float travel)
        {
            if (_fx.Disposed || !_enabled || age < 0 || !RangeArmament.Direct(weapon) ||
                weapon == RangeWeapon.Plasma) return;
            Vector2 v = localTo - localFrom;
            float length = v.magnitude;
            bool burst = weapon == RangeWeapon.MachineGun;
            bool continuous = weapon == RangeWeapon.ContinuousLaser;
            float flight = Mathf.Max(.12f, travel);
            float duration = burst ? flight + Interval * (RangeArmament.Burst - 1) :
                continuous ? Continuous : Pulse;
            if (age >= duration || length < .001f || _rayCount >= _flights.Length) return;
            var path = _flights[_rayCount++];
            Visible(path.Ray, true);
            path.Ray.localPosition = localFrom;
            path.Ray.localRotation = Quaternion.AngleAxis(Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg, Vector3.forward);
            if (!burst)
            {
                foreach (var t in path.Tracers) if (t.enabled) t.enabled = false;
                Vector2 center = new(length * .5f, 0);
                float flash = continuous ? .868f + .129f * Mathf.Cos(61.83f * age) :
                    Mathf.SmoothStep(1, 0, (age - .067f) / .153f);
                float width = continuous ? .281f : .394f;
                Draw(path.Veil, center, 0, length, width * 4.27f, Colour(weapon, .322f * flash));
                Draw(path.Column, center, 0, length, width * 1.73f, Colour(weapon, .989f * flash));
                Draw(path.Core, center, 0, length, width * .711f, White(flash));
                return;
            }

            path.Veil.enabled = path.Column.enabled = path.Core.enabled = false;
            for (int i = 0; i < RangeArmament.Burst; i++)
            {
                float f = (age - i * Interval) / flight;
                // The tracer is the bright tail of the projectile. Clip the
                // tail at the muzzle, and never reach past the impact point.
                float head = length * Mathf.Clamp01(f);
                float tail = Mathf.Min(head, Mathf.Min(8, length * .188f));
                float a = f >= 0 && f < 1 ? 1 : 0;
                Draw(path.Tracers[i * 2], new Vector2(head - tail * .5f, 0), 0, tail, .467f,
                    new Color(1, .448f, .103f, a));
                Draw(path.Tracers[i * 2 + 1], new Vector2(head - tail * .219f, 0), 0, tail * .438f, .251f, White(a));
            }
        }
    }
}
