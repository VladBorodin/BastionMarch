using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        /// <summary>
        /// Running gear follows the actual external mounts. Each part is
        /// assembled once, at the same scale as the tracked carriage.
        /// </summary>
        internal sealed partial class ConvoyGear : IDisposable
        {
            private readonly Transform _body;
            private readonly Material _steel, _flat, _sprites;
            private readonly List<Axle> _axles = new();
            private readonly List<Leg> _legs = new();
            private readonly List<FieldUnit> _emitters = new();
            private readonly Dust _dust;
            private Sprite _field;
            private float _fieldTime;
            private float _treadBlur;
            private float _centre = FirstMarchRoad.HalfWidth;

            internal int AxleCount => _axles.Count;
            internal int FootCount => _legs.Count;
            internal int EmitterCount => _emitters.Count;

            internal ConvoyGear(Transform body, Material steel, Material flat, Material sprites)
            {
                _body = body;
                _steel = steel;
                _flat = flat;
                _sprites = sprites;
                _dust = new Dust(body, sprites);
            }

            internal void Add(BastionExteriorAttachment part, MarchChassis chassis)
            {
                var bounds = part.ContactBounds[0];
                float left = (float)bounds.MinX * Pitch, right = (float)bounds.MaxX * Pitch;
                if (part.Kind == BastionExteriorAttachmentKind.TrackedRunningGear)
                {
                    _dust.Trail(left + 2.2f, right - 2.2f, 1);
                    return;
                }

                var supports = FirstMarchRoad.GetSupports((int)bounds.MinX,
                    (int)decimal.Ceiling(bounds.MaxX), chassis);
                int count = supports.Length;
                var frame = new Press();
                float span = (right - left) / count;
                Crossmember(frame, left, right, count);
                foreach (var support in supports)
                {
                    float x = (float)support;
                    switch (part.Kind)
                    {
                        case BastionExteriorAttachmentKind.WheeledRunningGear:
                            _axles.Add(new Axle(this, frame, AxleCount, x));
                            break;
                        case BastionExteriorAttachmentKind.WalkingRunningGear:
                            _legs.Add(new Leg(this, frame, FootCount, x, true));
                            _legs.Add(new Leg(this, frame, FootCount, x, false));
                            break;
                        case BastionExteriorAttachmentKind.GravityRunningGear:
                            if (_field == null) _field = SoftSprite(true);
                            _emitters.Add(new FieldUnit(this, frame, EmitterCount, x, span));
                            break;
                    }
                }
                frame.Mount(_body, "Convoy cradle", _steel);
                if (part.Kind != BastionExteriorAttachmentKind.WalkingRunningGear)
                    _dust.Trail((float)supports[0], (float)supports[count - 1],
                        part.Kind == BastionExteriorAttachmentKind.WheeledRunningGear ? .8f : .43f);
            }

            internal void Sample(float distance, float advance, Func<float, float> ground, bool powered,
                float speed, float dt, float fieldBoost)
            {
                // The reinforced span is a virtual support over a physical gap.
                // There is no road underneath it to kick up grit.
                bool suspended = EmitterCount > 0 && (fieldBoost > 0 || !powered);
                _dust.Sample(advance, ground, suspended ? 0 : speed, dt);
                if (AxleCount + FootCount > 0)
                {
                    var axis = _body.right;
                    if (AxleCount > 0)
                    {
                        // React to a dropped frame at once. Let the fine cuts
                        // reappear gradually as frame times stabilise.
                        float blur = Axle.Exposure(advance);
                        _treadBlur = dt <= 0 || speed == 0 ? 0 : Mathf.Max(blur, _treadBlur - 6 * dt);
                        foreach (var axle in _axles)
                            axle.Roll(distance, axis, ground, _treadBlur);
                    }
                    foreach (var leg in _legs)
                        leg.Step(distance, axis, ground, speed, dt > 0 ? _dust : null, _centre);
                    Flex();
                }
                if (EmitterCount == 0) return;
                if (powered) _fieldTime = Mathf.Repeat(_fieldTime + dt, 60);
                foreach (var unit in _emitters)
                    unit.Hover(_fieldTime, ground, powered, Mathf.Clamp01(fieldBoost));
            }

            private Transform Mount(string label, Press part, bool unlit = false)
            {
                part.Mount(_body, label, unlit ? _flat : _steel);
                return _body.GetChild(_body.childCount - 1);
            }

            private static void Crossmember(Press frame, float left, float right, int count)
            {
                frame.Panel(left, -.279f, right, .047f, .81f, Shade, .098f, .04f, 1.17f);
                frame.Box(left + .153f, -.207f, right - .153f, -.171f, .84f, Bare);
                float step = (right - left) / count;
                for (int i = 0; i < count; i++)
                {
                    float x = left + step * i;
                    frame.Panel(x + .067f, -.213f, x + step - .074f, .047f, 1.04f,
                        i % 2 == 0 ? Moss : Steel, .053f);
                    frame.Studs(P(x + .25f, -.095f), P(x + step - .25f, -.095f), 4, 1.09f);
                }
            }

            private static Quaternion Angle(Vector2 along) =>
                Quaternion.AngleAxis(Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg, Vector3.forward);

            // Barrel and rod have separate pivots. A sliding rod disappears
            // inside its sleeve as the mounting eyes approach one another.
            private sealed class Ram
            {
                private readonly Transform _sleeve, _rod;
                private readonly float _length;

                internal Ram(ConvoyGear owner, float length, float d, int tint)
                {
                    _length = length;
                    float bore = d - .126f;
                    var sleeve = new Press();
                    sleeve.Tube(.023f, length, 0, bore, .126f, tint);
                    // Black end seals and an external hydraulic supply pipe.
                    sleeve.Tube(.103f, .163f, 0, bore, .141f, Coal);
                    sleeve.Tube(length - .173f, length - .148f, 0, bore, .135f, Ink);
                    sleeve.Tube(length - .132f, length, 0, bore, .15f, Steel);
                    sleeve.Tube(length - .066f, length - .047f, 0, bore, .156f, Bare);
                    sleeve.Tube(length, length + .018f, 0, bore, .105f, Coal);
                    sleeve.Pipe(d + .018f, Shade, .021f, P(.119f, .028f), P(.19f, .112f),
                        P(length - .226f, .112f), P(length - .16f, .048f));
                    sleeve.LoadPin(Vector2.zero, .149f, d + .044f, Bare);
                    _sleeve = owner.Mount("Convoy ram", sleeve);
                    var rod = new Press();
                    rod.Tube(0, 1, 0, bore, .075f, 0xaaa590);
                    rod.Box(0, -.048f, 1, -.022f, bore + .074f, Steel);
                    rod.Box(0, .011f, 1, .031f, bore + .076f, Chalk);
                    _rod = owner.Mount("Convoy piston", rod);
                }

                internal void Between(Vector2 a, Vector2 b)
                {
                    var v = b - a;
                    float length = v.magnitude;
                    _sleeve.localPosition = _rod.localPosition = a;
                    _sleeve.localRotation = _rod.localRotation = Angle(v);
                    _rod.localScale = new Vector3(length, 1, 1);
                    _sleeve.localScale = new Vector3(Mathf.Min(1, length / _length), 1, 1);
                }
            }

            // Mesh ownership follows FirstMarchExterior and its scene root.
            public void Dispose()
            {
                _dust.Dispose();
                ReleaseSprite(_field);
            }
        }
    }
}
