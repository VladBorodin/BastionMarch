using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class RangeFx
    {
        private Transform _scars;
        private readonly Mark[] _marks = new Mark[32];
        private int _cursor;
        private readonly List<Plate> _plates = new();
        private int _lastSurvey = -1;
        internal int ScarCount { get; private set; }

        private void PrepareScars()
        {
            _scars = Node(_view, "Range scars");
            for (int i = 0; i < _marks.Length; i++)
                _marks[i] = new Mark(_scars, i, _flat);
        }

        // Surface evidence only. A scorch on a visible enemy is not an
        // assertion of damage, a breach, a fire or even a disabled plate.
        internal void Scar(Vector2 localPoint, RangeWeapon weapon)
        {
            if (_fx.Disposed || localPoint.x < -.002f || localPoint.x > 48.002f ||
                localPoint.y < -.002f || localPoint.y > 8.002f) return;
            bool thermal = weapon is RangeWeapon.Incendiary or RangeWeapon.ContinuousLaser or
                RangeWeapon.Laser or RangeWeapon.Plasma;
            float size = weapon switch
            {
                RangeWeapon.MachineGun => .418f,
                RangeWeapon.Piercing => .747f,
                RangeWeapon.HighExplosive => 1.438f,
                RangeWeapon.Plasma => 1.261f,
                RangeWeapon.Laser => .611f,
                RangeWeapon.ContinuousLaser => .806f,
                _ => 1
            };
            for (int i = 0; i < ScarCount; i++)
            {
                var old = _marks[i];
                if (old.Thermal != thermal || Vector2.Distance(old.Point, localPoint) > .026f) continue;
                old.Place(localPoint, thermal, Mathf.Min(1.7f, Mathf.Max(old.Size, size) + .141f));
                return;
            }
            _marks[_cursor].Place(localPoint, thermal, size);
            _cursor = (_cursor + 1) % _marks.Length;
            ScarCount = Mathf.Min(ScarCount + 1, _marks.Length);
            Visible(_scars, !_cutaway);
        }

        private sealed class Mark
        {
            private readonly Transform _at, _burn, _chip;
            internal bool Thermal { get; private set; }
            internal Vector2 Point { get; private set; }
            internal float Size { get; private set; }

            internal Mark(Transform parent, int n, Material flat)
            {
                _at = Node(parent, "Range scar " + n);
                _burn = Trace(n, true).Finish(_at, "Molten lip", flat).transform;
                _chip = Trace(n, false).Finish(_at, "Shrapnel scar", flat).transform;
                Visible(_at, false);
            }

            internal void Place(Vector2 at, bool thermal, float size)
            {
                Thermal = thermal;
                Point = at;
                Size = size;
                _at.localPosition = at;
                _at.localRotation = Quaternion.AngleAxis(Outward(at) - 90, Vector3.forward);
                _at.localScale = new Vector3(size, size, 1);
                Visible(_burn, thermal);
                Visible(_chip, !thermal);
                Visible(_at, true);
            }

            private static ShowcaseBatch Trace(int n, bool heat)
            {
                var b = new ShowcaseBatch();
                int rim = heat ? 0x984625 : 0x867c69;
                // The contact is the origin. Jagged scrape and molten runout
                // extend inward across the flank rather than into the sky.
                b.Disc(0, -.219f, .486f, .277f, -4.047f, heat ? 0x3e3028 : 0x373532, 11);
                for (int j = 0; j < 11; j++)
                {
                    float angle = (j + .285f) * .281f;
                    float t = Mathf.Abs(Mathf.Sin(n * 1.271f + j * 2.521f));
                    float x = Mathf.Cos(angle) * (.456f + .349f * t);
                    float y = -.067f - Mathf.Sin(angle) * (.327f + .342f * t);
                    b.Triangle(-.083f + .297f * x, -.146f, .069f + .327f * x, -.121f, x, y,
                        -4.061f, j % 3 == 0 ? 0x161b19 : 0x28251f);
                    if (heat)
                        b.Line(x * .5f, y * .528f, x * .87f, y * .914f, .044f, -4.076f, 0x844022);
                    else b.Triangle(x * .483f, y * .573f, x * .67f, y * .913f,
                        x * .63f + .137f, y * .573f, -4.08f, j % 3 == 1 ? 0xc3ac81 : 0x786952);
                }
                b.Disc(.012f, -.142f, .277f, .153f, -4.091f, rim, 10);
                b.Disc(0, -.181f, .201f, .118f, -4.107f, 0x171719, 9);
                if (heat)
                {
                    b.Line(-.137f, -.307f, .123f, -.273f, .074f, -4.125f, 0xd4672b);
                    b.Line(-.063f, -.299f, .11f, -.286f, .034f, -4.147f, 0xfbaa4f);
                }
                return b;
            }
        }

        private sealed class Plate
        {
            private readonly BastionHullFace _face;
            private readonly Transform _wear, _break;
            private readonly float _width;

            internal Plate(BastionHullFace face, Transform parent, Material material, int index)
            {
                _face = face;
                var segment = BastionLocalBoundarySegment.FromFace(face);
                Vector2 a = new(3 * (float)segment.StartX, 2 * (float)segment.StartDeck);
                Vector2 b = new(3 * (float)segment.EndX, 2 * (float)segment.EndDeck);
                _width = (b - a).magnitude;
                _wear = Node(parent, "Range plate " + index);
                _wear.localPosition = (a + b) * .5f;
                float angle = face.Direction switch
                {
                    GridDirection.Left => 90,
                    GridDirection.Right => -90,
                    GridDirection.Down => 180,
                    _ => 0
                };
                _wear.localRotation = Quaternion.AngleAxis(angle, Vector3.forward);

                var marks = new ShowcaseBatch();
                marks.Rect(-.49f, -.158f, .98f, .138f, -3.711f, 0x392f28);
                for (int j = 0; j < 7; j++)
                {
                    float x = -.484f + j * .138f;
                    float d = .19f + .291f * Mathf.Abs(Mathf.Sin(j * .956f + index * 2.35f));
                    marks.Triangle(x, -.063f, x + .137f, -.109f, x + .036f, -d,
                        -3.722f, j % 2 == 0 ? 0x2a2520 : 0x4c4334);
                    marks.Line(x, -.081f, x + .091f, -.101f, .031f, -3.731f, 0xbc9a69);
                    if (j % 2 == 1)
                        marks.Line(x + .04f, -.08f, x + .089f, -d * 1.22f, .019f, -3.755f, 0x161918);
                }
                marks.Finish(_wear, "Range spalling", material);
                var edge = new ShowcaseBatch();
                edge.Rect(-.257f, -.207f, .517f, .224f, -3.821f, 0x161819);
                edge.Triangle(-.245f, -.179f, .161f, -.182f, -.113f, -.458f, -3.828f, 0x13181a);
                edge.Line(-.307f, -.049f, -.188f, -.317f, .043f, -3.84f, 0xcf945a);
                edge.Line(.219f, -.259f, .337f, .052f, .041f, -3.84f, 0x92755a);
                _break = edge.Finish(_wear, "Range torn edge", material).transform;
                Visible(_wear, false);
            }

            internal void Survey(FirstMarchBattery battery)
            {
                if (!Visible(_wear, battery.Hull.TryGetBaseArmor(_face, out var armor) && !armor.IsIntact)) return;
                float loss = 1 - armor.CurrentIntegrity / (float)armor.Definition.MaximumIntegrity;
                _wear.localScale = new Vector3(_width * (.263f + .737f * loss), .39f + .61f * loss, 1);
                Visible(_break, armor.IsDestroyed);
            }
        }

        private void Inspect(FirstMarchBattery battery, int phase)
        {
            if (_lastSurvey == phase) return;
            _lastSurvey = phase;
            if (_plates.Count == 0)
                foreach (var face in battery.Hull.HullMask.EnumerateExteriorFaces())
                    _plates.Add(new Plate(face, _view, _flat, _plates.Count));
            // Pristine faces return newly constructed snapshots. Inspect
            // once per phase, not on camera, language or playback updates.
            foreach (var plate in _plates) plate.Survey(battery);
        }
    }
}
