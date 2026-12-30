using System;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>Survey road in section. Only the launch gear is mirrored.
    /// The shaft, both landing shoes and their beacons stay in place.</summary>
    internal sealed class QuarryCrossing : IDisposable
    {
        private const float West = (float)RangeIntel.GapWest;
        internal const float Span = (float)(RangeIntel.GapEast - RangeIntel.GapWest);
        private readonly Transform _site, _launcher;
        private readonly ShowcaseExterior.BridgeRig _rig;
        private readonly LongGunEffects _effects;
        private readonly SpriteRenderer[] _dust, _lights, _glass, _fall;

        internal QuarryCrossing(Transform root, Material steel, Material flat, Material sprites)
        {
            _site = Node(root, "Quarry crossing");
            _site.localPosition = new Vector3(West, 0, 0);
            QuarryWalls.Build(_site, flat);
            ShowcaseExterior.BridgeSeat(_site, steel, false);
            ShowcaseExterior.BridgeSeat(_site, steel, true);
            _launcher = Node(_site, "Bridge launch bank");
            _rig = new ShowcaseExterior.BridgeRig(_launcher, steel);

            _effects = new LongGunEffects(_site, sprites);
            // The original road has a foreground tray at z=-6.3. Keep the
            // low dust in front of the tray and behind the moving lattice.
            var haze = Node(_site, "Drifting quarry dust");
            haze.localPosition = new Vector3(0, 0, -1.32f);
            _fall = _effects.Pool(haze, 10, Mask.Smoke, 1);
            _lights = _effects.Pool(_site, 2, Mask.Glow, 2);
            _glass = _effects.Pool(_site, 2, Mask.Glow, 3);
            var work = Node(_launcher, "Bridge seating dust");
            work.localPosition = new Vector3(0, 0, -4.43f);
            _dust = _effects.Pool(work, 8, Mask.Smoke, 6);
            Sample(0, false, 0);
        }

        internal void Sample(float progress, bool fromEast, float time, bool manual = false)
        {
            if (_effects.Disposed) return;
            float p = Mathf.Clamp01(progress);
            _launcher.localPosition = new Vector3(fromEast ? Span : 0, 0, 0);
            _launcher.localScale = new Vector3(fromEast ? -1 : 1, 1, 1);
            _rig.Pose(p, manual);

            for (int i = 0; i < _lights.Length; i++)
            {
                var at = new Vector2(i == 0 ? -.38f : Span + .38f, 2.814f);
                float pulse = .65f + .35f * Mathf.Cos(time * 7.7f + i * 2.83f);
                var color = p >= 1 ? new Color(.52f, 1, .71f, .8f) :
                    p > 0 ? new Color(1, .66f, .15f, pulse) : new Color(1, .22f, .09f, .81f);
                Draw(_lights[i], at, 0, 1.74f, 1.56f, color);
                Draw(_glass[i], at, 0, .66f, .54f, new Color(color.r, color.g, color.b, 1));
            }

            // Cold air rises out of the open cut, even with no one nearby.
            for (int i = 0; i < _fall.Length; i++)
            {
                float t = Mathf.Repeat(time * (.074f + i * .005f) + i * .419f, 1);
                float x = 1.69f + Mathf.Repeat(i * 5.138f, Span - 3.38f) + .58f * Mathf.Sin(i + 5 * t);
                float y = -7.76f + 8.29f * t;
                float a = .16f * Mathf.Sin(t * Mathf.PI);
                Draw(_fall[i], new Vector2(x, y), i * 136 + t * 79, 4 + 3 * t, 3 + t,
                    new Color(.827f, .663f, .403f, a));
            }

            // Work dust belongs to the measured operation, so rewinding,
            // cancelling or restarting the exercise cannot leave a plume.
            for (int i = 0; i < _dust.Length; i++)
            {
                bool near = i < 4;
                float t = Mathf.Clamp01((p - (near ? .091f : .872f) - .009f * (i % 4)) / (near ? .274f : .096f));
                float a = Mathf.Sin(t * Mathf.PI) * .52f;
                float dx = (.85f + i % 4 * .76f) * t;
                float y = -.37f + t * (1.51f + i % 3 * .427f);
                float w = .734f + 2.98f * t;
                Draw(_dust[i], new Vector2(near ? dx : Span - dx, y), 127 * i + t * 42, w, w * .73f,
                    new Color(.864f, .679f, .421f, a));
            }
        }

        public void Dispose()
        {
            if (!_effects.Disposed && _site != null) Visible(_site, false);
            _effects.Dispose();
        }
    }
}
