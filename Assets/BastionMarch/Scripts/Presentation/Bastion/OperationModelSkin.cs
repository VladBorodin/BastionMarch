using BastionMarch.Simulation.Combat;
using System.Collections.Generic;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class OperationSkin
        {
            private readonly OpFrame _frame;
            private readonly Transform _cover;
            private readonly OperationHull _hull;
            private readonly List<(int room, Transform mast, Transform light)> _aerials = new();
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
                _hull = hull;
                _cover = Node(root, "Operation side armour");
                _frame = hull.Frame;
                _width = (float)hull.Width;
                _height = (float)hull.Height;
                int finish = hull.Design?.Paint ?? 0;
                (_paint, _shadow, _stripe, _trim) = Finish(_frame, finish);
                metal.SetFloat("_Livery", finish);
                var envelope = new Press();
                var belt = new Press();
                var face = new Press();
                var symbols = new Press();

                var layout = new SideLayout(hull.Columns, hull.Decks);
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
                    layout.Open(deck, left, right);
                }
                _crown = left;
                _end = right;
                foreach (var p in hull.Panels) Armour(belt, p);
                RivetedSkin(face, layout);
                var insignia = _frame == OpFrame.Base
                    ? Foundry(face, symbols, (float)hull.TurretPivot.X, owner)
                    : FitSide(face, symbols, layout, hull, owner);
                Relief = Press.Relief(_width, _height, face, belt);
                metal.SetTexture("_Relief", Relief);
                envelope.Mount(_cover, "Operation pressure shell", metal);
                face.Mount(_cover, "Operation service doors", metal, _lights);
                symbols.Mount(insignia, "Operation insignia", metal);
                belt.Mount(root, "Operation plate edges", metal);
                // Only externally mounted radio equipment contributes to the
                // silhouette. A disabled or missing post never spawns a spare.
                if (hull.Design?.Modern == true)
                {
                    foreach (var room in hull.Aerials)
                        Install(room.Id, OperationBallistics.MastBase(hull, room.Id), room.Key == 'A');
                }
                else Install(-1, OperationBallistics.MastBase(hull), false);
                var deckGear = new Press();
                _stack = _frame == OpFrame.Base ? Topside(deckGear, (float)hull.TurretPivot.X)
                    : WorkshopRoof(deckGear, hull, owner);
                deckGear.Mount(root, "Operation catwalks", metal, _lights);

                _exhaust = fx.Pool(fx.Body, 16, Mask.Smoke, 3);

                void Install(int room, OpPoint pin, bool radar)
                {
                    var mast = Node(root, room < 0 ? "Operation mast" : "Operation mast " + room);
                    mast.localPosition = P((float)pin.X, (float)pin.Y);
                    _aerials.Add((room, mast, Aerial(mast, metal, flat, radar, room)));
                }
            }

            internal Transform MastAt(int room)
            {
                foreach (var item in _aerials)
                    if (item.room < 0 || item.room == room) return item.mast;
                return null;
            }

            internal void Sample(float time, bool cut, bool powered, bool radio, bool effects, bool observe)
            {
                Visible(_cover, !cut);
                if (observe)
                    foreach (var item in _aerials)
                    {
                        float angle = item.room < 0 ? radio ? 0 : 68 :
                            (float)OperationBallistics.MastAngle(_hull, item.room);
                        Visible(item.light, powered && angle == 0);
                        item.mast.localRotation = Quaternion.AngleAxis(angle, Vector3.forward);
                    }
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
                    m.Plate(1.862f, Press.Coated(_paint), .161f, .041f, Vector2.Lerp(insetA, toe, .125f),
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
        }
    }
}
