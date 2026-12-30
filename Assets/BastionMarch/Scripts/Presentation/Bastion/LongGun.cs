using System;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>Hull-local roof mount. The parent supplies the facing and
    /// the shot clock. Sampling a frame is independent of playback order.</summary>
    internal sealed class LongGun : IDisposable
    {
        internal static readonly Vector2 Pivot = new((float)GunneryArc.AxisX, (float)GunneryArc.AxisY);
        internal const float Length = (float)GunneryArc.Barrel;
        internal float Recoil { get; private set; }
        internal Vector2 Muzzle { get; private set; }
        private readonly ShowcaseExterior.LongCarriage _mount;
        private readonly LongGunEffects _effects;
        private readonly LongGunEffects.Discharge _flash;

        internal LongGun(Transform body, Material steel, Material flat, Material sprites)
        {
            _mount = new ShowcaseExterior.LongCarriage(body, steel, flat);
            _effects = new LongGunEffects(body, sprites);
            _flash = new LongGunEffects.Discharge(_effects);
            Sample(35, 2, true);
        }

        internal void Sample(float degrees, float sinceShot, bool working)
        {
            if (_effects.Disposed) return;
            float a = degrees * Mathf.Deg2Rad;
            var along = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            bool firing = sinceShot >= 0 && sinceShot < LongGunEffects.Lifetime;
            // Impulse and hydraulic return use the same local slide. The shot
            // itself originates at the unrecoiled tip, even on a long frame.
            const float kick = .064f;
            float impulse = firing ? Mathf.Clamp01(sinceShot / kick) : 0;
            float restore = Mathf.Clamp01((sinceShot - kick) / .64f);
            Recoil = .70f * impulse * (2 - impulse) * Mathf.SmoothStep(1, 0, restore);
            _mount.Pose(degrees, along, Recoil, working);
            Muzzle = Pivot + along * (Length - Recoil);
            _flash.Sample(Pivot + along * Length, along, degrees, sinceShot);
        }

        // All Showcase meshes belong to the owning scene. The atlas and its
        // sprites have a separate lifetime, including on an aborted replay.
        public void Dispose() => _effects.Dispose();
    }

    internal static partial class ShowcaseExterior
    {
        internal sealed partial class LongCarriage
        {
            private static readonly Vector2 JackFoot = P(2.16f, -1.817f);
            private readonly Transform _slide, _saddle, _pinion, _ram, _rod;
            private readonly GameObject _ready, _fault;

            internal LongCarriage(Transform body, Material metal, Material flat)
            {
                var station = LongGunEffects.Node(body, "Long gun station");
                station.localPosition = LongGun.Pivot;
                Transform Mount(string name, Press part, bool unlit = false)
                {
                    part.Mount(station, "Long gun " + name, unlit ? flat : metal);
                    return station.GetChild(station.childCount - 1);
                }

                Mount("pedestal", Pedestal());
                _slide = Mount("barrel", Barrel());
                _saddle = Mount("saddle", Saddle());
                _pinion = Mount("pinion", Pinion());
                _pinion.localPosition = P(.12f, -1.775f);
                _ram = Mount("jack", Ram());
                _ram.localPosition = JackFoot;
                _rod = Mount("rod", Rod());
                _ready = Mount("ready", Signal(true), true).gameObject;
                _fault = Mount("offline", Signal(false), true).gameObject;
            }

            internal void Pose(float degrees, Vector2 along, float recoil, bool working)
            {
                _slide.localRotation = _saddle.localRotation = Turn(degrees);
                _slide.localPosition = -along * recoil;
                // The elevation pinion meshes with the toothed sector and
                // turns against it. Its pitch radius is one fifth as large.
                _pinion.localRotation = Turn(-5 * degrees);
                Vector2 eye = along * 2.946f - Left(along) * .683f;
                Vector2 v = eye - JackFoot;
                float angle = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
                _ram.localRotation = Turn(angle);
                _rod.localPosition = eye;
                _rod.localRotation = Turn(angle + 180);
                if (_ready.activeSelf != working) _ready.SetActive(working);
                if (_fault.activeSelf == working) _fault.SetActive(!working);
            }

            private static Quaternion Turn(float degrees) =>
                Quaternion.AngleAxis(degrees, Vector3.forward);
        }
    }
}
