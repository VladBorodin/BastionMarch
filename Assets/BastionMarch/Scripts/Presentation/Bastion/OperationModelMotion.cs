using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        // Reuse the proven bogie parts, suspension and inverse kinematics.
        // Each train fits the actual width. Distances are transformed into
        // its construction units so the contact patch stays fixed on stance.
        internal sealed class OperationBogie : IDisposable
        {
            private readonly ConvoyGear _gear;
            private readonly MarchTrack[] _trains;
            private readonly Transform _dust;
            private readonly float _scale;
            private readonly float[] _trainStarts, _trainScales;
            private float _localScale;
            private readonly Func<float, float> _ground;
            private readonly float _rise, _half, _span;
            private float _height, _origin, _sin, _cos;
            private OperationRoad _road;
            internal Transform Chassis { get; }
            internal GroundContact Contact { get; }

            internal OperationBogie(Transform parent, OperationHull hull, Material steel, Material flat,
                Material sprites)
            {
                var chassis = Chassis = Node(parent, "Operation running gear");
                float width = (float)hull.Width;
                Contact = new GroundContact(width);
                if (hull.Stationary)
                {
                    Foundation(width).Mount(chassis, "Operation caissons", steel);
                    Contact.Add(.45f, width - .45f, .52f);
                    Contact.Upload();
                    return;
                }
                float clearance = hull.Frame switch
                {
                    OpFrame.Walker => 3.46f,
                    OpFrame.Wheeled => 2.56f,
                    OpFrame.Gravity => 2.16f,
                    _ => 2.6f
                };
                _rise = clearance * .5f;
                _half = width * .5f;
                _ground = LocalHeight;
                float scale = 2 / clearance;
                var sections = hull.Design == null ? null : DriveSections(hull, width);
                // Legacy factory hulls spread their bogies evenly. The number of
                // powered sections is still the number of actual engine rooms.
                int groups = sections == null ? hull.Rooms.Count(r => r.Role == OpRole.Engine) : sections.Length - 1;
                _span = width / groups;
                float span = _span;
                _scale = scale;

                if (hull.Frame == OpFrame.Tracked)
                {
                    var mounts = new Press();
                    _trains = new MarchTrack[groups];
                    _trainStarts = new float[groups];
                    _trainScales = new float[groups];
                    for (int i = 0; i < groups; i++)
                    {
                        float from = sections == null ? span * i : sections[i];
                        float run = sections == null ? span - .57f : sections[i + 1] - from - .57f;
                        int bays = Mathf.Clamp(Mathf.RoundToInt(run / (Pitch * scale)), sections == null ? 3 : 2, 16);
                        var template = new BastionAttachmentLocalBounds(.06m, -1.30m, bays - .06m, 0);
                        float stretch = run / (Pitch * bays);
                        if (sections == null) _scale = stretch;
                        var carrier = Node(chassis, "Operation track " + i);
                        _trainStarts[i] = from + .285f;
                        _trainScales[i] = stretch;
                        carrier.localPosition = P(_trainStarts[i], 0);
                        carrier.localScale = new Vector3(stretch, scale, 1);
                        _trains[i] = new MarchTrack(carrier, i, template, steel);
                        Contact.Add(_trainStarts[i] + stretch * _trains[i].FirstRoller,
                            _trainStarts[i] + stretch * _trains[i].LastRoller, 1.36f);
                        Saddle(mounts, hull, _trainStarts[i], run);
                    }
                    mounts.Mount(chassis, "Operation suspension rail", steel);
                }

                var gear = Node(chassis, "Operation carriers");
                gear.localScale = new Vector3(_scale, scale, 1);
                _gear = new ConvoyGear(gear, steel, flat, sprites);
                _dust = gear.GetChild(0);
                if (sections != null)
                    for (int i = 0; i < sections.Length; i++) sections[i] /= _scale;
                _gear.FitOperation(hull.Frame, width / _scale, groups, sections, Contact, _scale);
                Contact.Upload();
            }

            // The rigid beam sits behind the moving top run. The two angled
            // ends of each clamp wrap across the keel. Preserve the hatch by
            // splitting the beam at any intervening freight shaft.
            private static void Saddle(Press m, OperationHull hull, float left, float span)
            {
                float l = left + .513f, r = left + span - .513f;
                void Mount(float a, float b)
                {
                    if (b - a < .87f) return;
                    m.Panel(a, -.334f, b, .067f, 1.494f, Ink, .088f);
                    m.Panel(a + .063f, -.155f, b - .063f, .046f, 2.013f, Coal, .072f, .031f);
                    int count = Mathf.Clamp(Mathf.CeilToInt((b - a) / 5.35f), 1, 6);
                    for (int j = 0; j < count; j++)
                    {
                        float x = Mathf.Lerp(a, b, (j + .5f) / count);
                        float half = Mathf.Min(.871f, .42f * (b - a) / count);
                        m.Plate(2.917f, Coal, .317f, .052f, P(x - half, -.173f),
                            P(x - half * .562f, .317f), P(x + half * .562f, .317f), P(x + half, -.173f));
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float seat = x + side * half * .588f;
                            m.Bar(P(seat, -.142f), P(x + side * half * .311f, .234f),
                                .139f, 2.938f, Steel, .028f);
                            m.Stud(seat, -.081f, 2.953f, .052f);
                        }
                        m.Disk(x, .099f, .139f, 2.964f, Steel, 12, .023f, .129f);
                        m.Stud(x, .099f, 2.979f, .081f);
                    }
                }
                // Lift order is not part of the visual contract.
                while (l < r)
                {
                    float stop = r;
                    foreach (var lift in hull.Lifts)
                    {
                        float edge = lift.X * Pitch;
                        if (edge + Pitch > l) stop = Mathf.Min(stop, edge);
                    }
                    Mount(l, stop);
                    l = stop + Pitch;
                }
            }

            // A drive owns the section up to the next drive's halfway point.
            // Short sections borrow enough space for a roller pair and wide
            // ones are capped at the suspension builder's sixteen-bay limit.
            private static float[] DriveSections(OperationHull hull, float width)
            {
                var slots = hull.Rooms.Where(r => r.Role == OpRole.Engine)
                    .OrderBy(r => r.X).Select(r => (float)r.Center.X).ToArray();
                var limits = new float[slots.Length + 1];
                limits[slots.Length] = width;
                float shortest = Mathf.Min(width / slots.Length, hull.Frame == OpFrame.Tracked ? 5.17f : 3.2f);
                float longest = hull.Frame == OpFrame.Tracked ? Mathf.Max(width / slots.Length, 37.46f) : width;
                for (int i = 1; i < slots.Length; i++)
                {
                    int after = slots.Length - i;
                    float a = Mathf.Max(limits[i - 1] + shortest, width - after * longest);
                    float b = Mathf.Min(limits[i - 1] + longest, width - after * shortest);
                    limits[i] = Mathf.Clamp((slots[i - 1] + slots[i]) * .5f, a, b);
                }
                return limits;
            }

            // Each train has its own origin and nonuniform mesh scale.
            private float LocalHeight(float u)
            {
                float x = _origin + u * _localScale;
                float y = _road != null ? _road.Ground(x) : (-_height - (x - _half) * _sin) / _cos;
                return y * _rise;
            }

            internal void Sample(float distance, float travel, float speed, float dt, bool powered, bool effects,
                float height, float pitch, OperationRoad road)
            {
                if (_gear == null) return;
                _height = height;
                _sin = Mathf.Sin(pitch * Mathf.Deg2Rad);
                _cos = Mathf.Cos(pitch * Mathf.Deg2Rad);
                _road = road;
                _origin = 0;
                _localScale = _scale;
                Visible(_dust, effects);
                _gear.Sample(distance / _scale, travel / _scale, _ground, powered, speed / _scale, dt,
                    road?.Boost == true ? 1 : 0);
                _gear.FootContacts(Contact, _scale);
                if (_trains == null) return;
                for (int i = 0; i < _trains.Length; i++)
                {
                    _origin = _trainStarts[i];
                    _localScale = _trainScales[i];
                    _trains[i].Sample(distance / _localScale, _ground);
                }
            }

            private static Press Foundation(float width)
            {
                var m = new Press();
                m.Panel(.058f, -1.997f, width - .058f, .021f, .31f, Coal, .039f);
                int n = Mathf.CeilToInt(width / 5.7f);
                float step = width / n;
                for (int i = 0; i < n; i++)
                {
                    float x = i * step;
                    m.Panel(x, -1.998f, x + step - .041f, -.087f, 1.06f,
                        i % 2 == 0 ? 0x746e60 : 0x67675f, .066f);
                    if (i % 3 == 0)
                    {
                        Slats(m, x + .719f, -1.42f, x + step - .75f, -.59f, 1.37f, 4);
                        Chevrons(m, x + 1.29f, -1.873f, 11, .248f, 1.46f);
                    }
                    else
                    {
                        m.Panel(x + .52f, -1.99f, x + step - .67f, -.334f, 1.17f, Shade, .154f);
                        for (int j = 0; j < 5; j++)
                        {
                            float y = -1.93f + .274f * j;
                            m.Panel(x + .74f, y, x + step - .89f, y + .243f, 1.25f, Steel, .044f, .028f);
                        }
                        m.Lamp(x + 1.24f, -.51f, x + step - 1.54f, -.439f, 1.31f, Amber);
                    }

                    m.Plate(1.639f, 0x81796a, .611f, .068f, P(x + .058f, -2), P(x + .326f, -.017f),
                        P(x + .663f, -.017f), P(x + .931f, -2));
                    m.Panel(x + .062f, -1.997f, x + 1.017f, -1.773f, 1.769f, Shade, .049f);
                    m.Stud(x + .506f, -.355f, 1.72f, .084f);
                    Wear(m, x + .663f, x + step, -.217f, 1.473f, 12);
                }
                m.Panel(.037f, -.233f, width - .047f, .021f, 1.971f, Steel, .047f);
                return m;
            }

            public void Dispose() => _gear?.Dispose();
        }

        internal sealed partial class ConvoyGear
        {
            internal void FitOperation(OpFrame drive, float width, int groups, float[] sections,
                GroundContact shadow, float scale)
            {
                _centre = width * .5f;
                var beam = new Press();
                float span = width / groups;
                for (int i = 0; i < groups; i++)
                {
                    float left = (sections == null ? span * i : sections[i]) + .441f;
                    float right = (sections == null ? span * (i + 1) : sections[i + 1]) - .441f;
                    if (drive == OpFrame.Tracked)
                    {
                        float inset = Mathf.Min(1.9f, .43f * (right - left));
                        _dust.Trail(left + inset, right - inset, 1);
                        continue;
                    }
                    float spacing = drive switch
                    {
                        OpFrame.Walker => 5.61f,
                        OpFrame.Wheeled => 3.27f,
                        _ => 4.93f
                    };
                    int count = Mathf.Max(1, Mathf.FloorToInt((right - left) / spacing));
                    float pitch = (right - left) / count;
                    Crossmember(beam, left, right, count);
                    for (int j = 0; j < count; j++)
                    {
                        float x = left + (j + .5f) * pitch;
                        switch (drive)
                        {
                            case OpFrame.Wheeled:
                                _axles.Add(new Axle(this, beam, AxleCount, x));
                                shadow.Add(x * scale - .18f, x * scale + .18f, .83f);
                                break;
                            case OpFrame.Walker:
                                _legs.Add(new Leg(this, beam, FootCount, x, true));
                                _legs.Add(new Leg(this, beam, FootCount, x, false));
                                break;
                            case OpFrame.Gravity:
                                if (_field == null) _field = SoftSprite(true);
                                _emitters.Add(new FieldUnit(this, beam, EmitterCount, x, pitch));
                                shadow.Add(x * scale, x * scale, pitch * scale * .68f, .29f);
                                break;
                        }
                    }
                    if (drive != OpFrame.Walker)
                        _dust.Trail(left + pitch * .5f, right - pitch * .5f, drive == OpFrame.Wheeled ? .81f : .45f);
                }
                beam.Mount(_body, "Operation drive rail", _steel);
            }

            internal void FootContacts(GroundContact shadow, float scale)
            {
                if (_legs.Count == 0) return;
                shadow.Clear();
                foreach (var leg in _legs)
                {
                    float x = leg.SoleX * scale;
                    shadow.Add(x - .29f, x + .29f, .48f, leg.Weight);
                }
                shadow.Upload();
            }
        }
    }
}
