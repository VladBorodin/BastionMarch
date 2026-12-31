using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class OperationSkin
        {
            private readonly OpFrame _frame;
            private readonly Transform _cover, _mast, _beacon;
            internal Transform Mast => _mast;
            internal Texture2D Relief { get; }
            private readonly Transform[] _fans = new Transform[2];
            private readonly SpriteRenderer[] _exhaust;
            private readonly Lights _lights = new();
            private readonly int _paint, _shadow, _stripe, _trim;
            private readonly Vector2 _stack;
            private readonly float _width, _height, _crown, _end;
            private readonly Material _metal;

            internal OperationSkin(Transform root, OperationHull hull, bool owner, Material metal, Material flat,
                LongGunEffects fx)
            {
                _metal = metal;
                _cover = Node(root, "Operation side armour");
                _frame = hull.Frame;
                _width = (float)hull.Width;
                _height = (float)hull.Height;
                (_paint, _shadow, _stripe, _trim) = _frame switch
                {
                    OpFrame.Walker => (0xa97953, 0x775039, 0xe9a637, 0xedd4a1),
                    OpFrame.Wheeled => (0xa99869, 0x766f52, 0x833e28, 0xecd99d),
                    OpFrame.Gravity => (0x778784, 0x455b5c, 0x368883, 0xe1dfb8),
                    OpFrame.Base => (0x817d73, 0x545353, 0xa64634, 0xe6d7ab),
                    _ => (0x74785d, 0x454e41, 0xb65a32, 0xe4d8ac)
                };
                var envelope = new Press();
                var belt = new Press();
                var face = new Press();
                var symbols = new Press();

                float left = 0, right = _width;
                // The run boundaries and every beveled cheek come from the
                // same polygon as contact. No stair-step collision facade.
                for (int deck = 0; deck < hull.Decks; deck++)
                {
                    float bottom = deck * Deck;
                    foreach (var panel in hull.Panels)
                    {
                        if (panel.Normal.X == 0 || Mathf.Abs((float)panel.Start.Y + (float)panel.End.Y -
                            2 * bottom - Deck) > .001f) continue;
                        if (panel.Normal.X < 0) left = (float)panel.Start.X;
                        else right = (float)panel.End.X;
                    }
                    envelope.Panel(left, bottom, right, bottom + Deck, 1.53f, Shade, .017f, .008f);
                    if (hull.Design != null) WorkshopDeck(face, hull, owner, deck, left, right);
                    else if (deck == 0) Keel(face, left, right);
                    else if (deck == 1) Promenade(face, left, right);
                    else Gallery(face, left, right, bottom, deck);
                }
                _crown = left;
                _end = right;
                foreach (var p in hull.Panels) Armour(belt, p);
                var insignia = hull.Design == null ? Features(face, symbols, (float)hull.TurretPivot.X, owner)
                    : BuilderPlate(face, symbols, hull, owner);
                if (_frame == OpFrame.Tracked || hull.Design != null)
                {
                    Relief = Press.Relief(_width, _height, face, belt);
                    metal.SetTexture("_Relief", Relief);
                }
                envelope.Mount(_cover, "Operation pressure shell", metal);
                face.Mount(_cover, "Operation service doors", metal, _lights);
                symbols.Mount(insignia, "Operation insignia", flat);
                belt.Mount(root, "Operation plate edges", metal);
                var deckGear = new Press();
                _stack = hull.Design == null ? Topside(deckGear, (float)hull.TurretPivot.X)
                    : WorkshopRoof(deckGear, hull);
                deckGear.Mount(root, "Operation catwalks", metal, _lights);

                _mast = Node(root, "Operation mast");
                var pin = OperationBallistics.MastBase(hull);
                _mast.localPosition = P((float)pin.X, (float)pin.Y);
                _beacon = Aerial(_mast, metal, flat);
                _exhaust = fx.Pool(fx.Body, 16, Mask.Smoke, 3);
            }

            internal void Sample(float time, bool cut, bool powered, bool radio, bool effects)
            {
                Visible(_cover, !cut);
                Visible(_beacon, powered && radio);
                _mast.localRotation = Quaternion.AngleAxis(radio ? 0 : 68, Vector3.forward);
                _lights.SetPowered(powered);
                if (powered && !cut)
                    for (int i = 0; i < _fans.Length && _fans[i]; i++)
                        _fans[i].localRotation = Quaternion.AngleAxis((i == 0 ? 1 : -1) * time * 159,
                            Vector3.forward);
                if (!effects) return;
                for (int i = 0; i < _exhaust.Length; i++)
                {
                    float t = Mathf.Repeat(time * .292f + .381966f * i, 1);
                    float r = .83f + t * (3.3f + .357f * (i % 5));
                    float x = _stack.x - t * t * 7.24f + .197f * Mathf.Sin(i * 5.2f + time);
                    float y = _stack.y + t * (4.07f + .535f * (i % 3));
                    Draw(_exhaust[i], P(x, y), 127 * i + t * 44, r * 1.372f, r,
                        new Color(.49f, .475f, .443f, powered ? .73f * (1 - t) * Mathf.Min(1, t * 19) : 0));
                }
            }

            private void Armour(Press m, OpPanel panel)
            {
                var a = P((float)panel.Start.X, (float)panel.Start.Y);
                var b = P((float)panel.End.X, (float)panel.End.Y);
                var inward = -P((float)panel.Normal.X, (float)panel.Normal.Y);
                var u = (b - a).normalized;
                float length = (b - a).magnitude;
                if (Mathf.Abs(u.x * u.y) > .001f)
                {
                    var knee = P(inward.x > 0 ? a.x : b.x, Mathf.Min(a.y, b.y));
                    m.Plate(1.619f, Coal, 1.88f, .039f, a, b, knee);
                    Vector2 insetA = Vector2.Lerp(a, knee, .084f);
                    Vector2 insetB = Vector2.Lerp(b, knee, .084f);
                    Vector2 toe = Vector2.Lerp(knee, (a + b) * .5f, .092f);
                    m.Plate(1.772f, _shadow, .231f, .054f, insetA, insetB, toe);
                    m.Plate(1.862f, _paint, .161f, .041f, Vector2.Lerp(insetA, toe, .125f),
                        Vector2.Lerp(insetB, toe, .125f), Vector2.Lerp(toe, (a + b) * .5f, .19f));
                    int count = Mathf.RoundToInt(length * .51f);
                    for (int i = 0; i < count; i++)
                    {
                        float t = (i + .5f) / count;
                        var p = Vector2.Lerp(insetA, insetB, t);
                        var n = Vector2.Lerp(p, knee, .477f);
                        m.Bar(n, p, .147f, 1.968f, Steel, .028f);
                        m.Stud(n.x, n.y, 1.982f, .058f);
                    }
                    m.Bar(knee, a, .089f, 1.91f, Bare);
                    m.Bar(knee, b, .089f, 1.91f, Bare);
                }

                // The raised metal strip itself is a continuous deformable
                // mesh owned by OperationModel. These are its fasteners.
                float thickness = .094f + panel.Thickness * .00216f;
                int studs = Mathf.Max(2, Mathf.CeilToInt(length / 1.15f));
                var offset = inward * thickness * .49f;
                m.Studs(a + offset + u * .171f, b + offset - u * .171f, studs, 2.892f, .039f);
            }

            private void Keel(Press m, float left, float right)
            {
                m.Panel(left + .073f, .064f, right - .073f, 2.13f, 1.751f, _shadow, .158f);
                int count = Mathf.RoundToInt(_width / 3.78f);
                float span = (_width - .32f) / count;
                for (int i = 0; i < count; i++)
                {
                    float x = left + .16f + i * span;
                    float t = i % 4 == 2 ? .319f : .226f;
                    m.Plate(1.923f, i % 3 == 2 ? _shadow : _paint, .317f, .06f,
                        P(x, t), P(x + .31f, 1.917f), P(x + span + (i == count - 1 ? -.111f : .214f), 1.917f),
                        P(x + span - .093f, t));
                    m.Panel(x + .273f, .399f, x + span - .397f, 1.329f, 1.991f, _shadow, .104f);
                    if ((i + (int)_frame) % 4 == 1)
                        Slats(m, x + .371f, .51f, x + span - .524f, 1.2f, 2.11f, 4);
                    else
                    {
                        m.Box(x + .49f, .861f, x + span - .594f, 1.084f, 2.041f, Shade);
                        m.Box(x + .53f, 1.049f, x + span - .573f, 1.094f, 2.048f, Bare);
                        m.Studs(P(x + .527f, .592f), P(x + span - .637f, .592f), 4, 2.113f);
                    }
                    for (int j = 0; j < 2; j++)
                    {
                        float p = x + (j == 0 ? .633f : span - .683f);
                        m.Panel(p - .253f, 1.495f, p + .253f, 1.869f, 2.17f, Shade, .049f);
                        m.Stud(p, 1.68f, 2.187f, .075f);
                    }
                    Wear(m, x + .438f, x + span - .369f, 1.409f, 2.12f, 9);
                }
                MarchStringer(m, left + .211f, right - .227f, 1.976f);
            }

            private void Promenade(Press m, float left, float right)
            {
                m.Panel(left, 1.819f, right, 4.12f, 1.739f, _paint, .142f);
                int count = Mathf.CeilToInt((right - left) / 7.7f);
                float w = (right - left - .31f) / count;
                for (int i = 0; i < count; i++)
                {
                    float x = left + .158f + w * i;
                    m.Panel(x, 2.118f, x + w - .049f, 3.971f, 1.911f, i % 2 == 0 ? _shadow : Steel, .153f);
                    m.Panel(x + .168f, 2.342f, x + w - .28f, 3.82f, 1.982f, _paint);
                    if (_frame == OpFrame.Wheeled && i >= count - 2)
                    {
                        if (i == count - 2) MarchPort(m, x + .332f, 2.772f, 1, (w - 1.49f) / 3);
                        else Slats(m, x + 4.914f, 3.22f, x + w - .971f, 3.66f, 2.097f, 3);
                    }
                    else if (i % 3 == 0) Slats(m, x + .401f, 2.587f, x + w - 1.214f, 3.578f, 2.097f, 6);
                    else
                    {
                        MarchPort(m, x + .332f, 2.772f, 3, (w - 1.49f) / 3);
                        m.Studs(P(x + .423f, 2.472f), P(x + w - 1.212f, 2.472f), 7, 2.157f);
                    }
                    m.Pipe(2.297f, Bare, .071f, P(x + w - .584f, 3.777f), P(x + w - .584f, 2.518f),
                        P(x + w - .849f, 2.226f), P(x + w - 1.412f, 2.226f));
                    Wear(m, x + .273f, x + w - .549f, 3.701f, 2.146f, 13);
                }
            }

            private void Gallery(Press m, float left, float right, float y, int deck)
            {
                m.Panel(left, y + .021f, right, y + Deck, 1.738f, _shadow, .071f);
                int count = Mathf.Max(2, Mathf.RoundToInt((right - left) / 6.37f));
                float span = (right - left - .227f) / count;
                for (int i = 0; i < count; i++)
                {
                    float x = left + .119f + span * i;
                    int tint = (i + deck) % 2 == 0 ? _paint : _shadow;
                    m.Panel(x, y + .087f, x + span - .034f, y + 1.927f, 1.829f, tint, .151f);
                    if (i == count - 1)
                    {
                        MarchPort(m, x + .213f, y + .941f, 4, (span - .317f) * .25f);
                        m.Panel(x + .326f, y + .401f, x + span - .39f, y + .664f, 1.94f, Steel, .063f);
                        m.Box(x + .424f, y + .493f, x + span - .512f, y + .569f, 1.99f, _stripe);
                    }
                    else if ((i + deck) % 3 == 0)
                    {
                        Slats(m, x + .389f, y + .551f, x + span - 1.301f, y + 1.572f, 2.07f, 5);
                        Chevrons(m, x + span - 1.07f, y + .742f, 2, .534f, 2.117f);
                    }
                    else
                    {
                        m.Panel(x + .287f, y + .404f, x + span - .274f, y + 1.641f, 1.907f, _paint);
                        if (_frame == OpFrame.Tracked && y + Deck == _height && i == count - 2)
                            OilStation(m, x, y, span);
                        m.Studs(P(x + .438f, y + 1.498f), P(x + span - .451f, y + 1.498f), 7, 1.968f);
                        m.Bar(P(x + .62f, y + .628f), P(x + span - .917f, y + .628f), .091f, 1.939f, Shade);
                        m.Pipe(2.017f, Bare, .047f, P(x + .789f, y + .916f), P(x + .956f, y + 1.117f),
                            P(x + 1.683f, y + 1.117f), P(x + 1.807f, y + .916f));
                    }
                    Wear(m, x + .218f, x + span - .273f, y + 1.732f, 2.116f, 9);
                }
                MarchStringer(m, left + .1f, right - .1f, y + .052f);
            }
        }
    }
}
