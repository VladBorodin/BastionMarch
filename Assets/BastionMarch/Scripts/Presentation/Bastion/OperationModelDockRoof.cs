using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class OperationSkin
        {
            // The through shaft has a full-height load path. Keep the vehicle
            // mark and the boarding hatch on that trunk even on a short hull.
            private Transform BuilderPlate(Press m, Press symbols, OperationHull hull, bool owner)
            {
                float x = owner ? (float)hull.Find(OpRole.Shaft).Center.X : (_crown + _end) * .5f;
                int id = _frame switch
                {
                    OpFrame.Walker => 36, OpFrame.Wheeled => 12, OpFrame.Gravity => 8, _ => 71
                };
                var marking = Node(_cover, "Operation hull number " + id);
                marking.localPosition = P(x, 2.923f);
                marking.localScale = new Vector3(owner ? .529f : -.529f, .529f, 1);
                Digit(symbols, -1.932f, id / 10);
                Digit(symbols, .149f, id % 10);
                m.Panel(x - 1.418f, .127f, x + 1.416f, _height - .212f, 2.593f, Steel, .205f);
                m.Panel(x - 1.269f, .296f, x + 1.269f, _height - .309f, 2.634f, _shadow, .133f);
                for (int i = 0; i < 2; i++)
                {
                    float seam = x + (i == 0 ? -1.29f : 1.29f);
                    m.Studs(P(seam, .391f), P(seam, _height - .541f), hull.Decks * 3, 2.699f);
                    for (int deck = 0; deck < hull.Decks; deck++)
                    {
                        float y = deck * Deck;
                        m.Panel(seam - .132f, y + .685f, seam + .132f, y + 1.296f, 2.708f, Bare, .051f);
                        m.Tube(seam - .118f, seam + .109f, y + .991f, 2.839f, .142f, Shade);
                    }
                }
                m.Panel(x - 1.129f, .362f, x + 1.129f, 1.979f, 2.759f, _paint, .154f);
                m.Panel(x - .945f, .514f, x + .945f, 1.814f, 2.793f, Coal, .149f);
                for (int j = 0; j < 5; j++)
                {
                    float y = .603f + j * .218f;
                    m.Panel(x - .86f, y, x + .866f, y + .205f, 2.807f, j == 3 ? _stripe : Steel, .049f);
                }
                m.Lamp(x - .377f, 1.783f, x + .377f, 1.853f, 2.834f, Amber);
                m.Panel(x - 1.098f, 2.024f, x + 1.102f, 3.76f, 2.687f, _paint, .136f);
                m.Bar(P(x - 1.042f, 2.073f), P(x + 1.042f, 2.073f), .122f, 2.711f, _stripe);
                for (int deck = 2; deck < hull.Decks; deck++)
                {
                    float y = deck * Deck;
                    Slats(m, x - .946f, y + .301f, x + .932f, y + 1.513f, 2.691f, 6);
                    m.Pipe(2.778f, Bare, .066f, P(x - .762f, y + .217f),
                        P(x - 1.03f, y + .484f), P(x - 1.03f, y + 1.589f),
                        P(x - .71f, y + 1.804f), P(x + .776f, y + 1.804f));
                    Wear(m, x - .73f, x + .98f, y + .344f, 2.781f, 16);
                }
                // Signal lamps clear the direct-fire mount at the front.
                for (int i = 0; i < 2; i++)
                {
                    float u = i == 0 ? .317f : _width - 2.778f;
                    m.Panel(u, .416f, u + .56f, 1.574f, 2.716f, Coal, .098f);
                    for (int k = 0; k < 3; k++)
                        m.Lamp(u + .131f, .584f + .298f * k, u + .434f, .823f + .298f * k,
                            2.746f, i == 0 ? 0xcd672a : Amber);
                }
                return marking;
            }

            // Project the station sockets onto the roof. Handrails and the
            // exhaust stack may only use the gaps between their base plates.
            private Vector2 WorkshopRoof(Press m, OperationHull hull)
            {
                float y = _height;
                float mast = (float)OperationBallistics.MastBase(hull).X;
                bool Clear(float x, float half)
                {
                    if (Mathf.Abs(x - mast) < .578f + half) return false;
                    foreach (var post in hull.Posts)
                    {
                        if (post == hull.Bow) continue;
                        float extra = post == hull.Roof ? 2.186f : post.Artillery ? 1.419f : .756f;
                        if (Mathf.Abs(x - (float)post.Pivot.X) < extra + half) return false;
                    }
                    return true;
                }

                float stack = _crown + .71f;
                bool chimney = false;
                for (float x = _crown + .991f; x < _end - .911f; x += .251f)
                {
                    if (!Clear(x, .798f)) continue;
                    stack = x;
                    chimney = true;
                    break;
                }
                if (chimney)
                {
                    float high = y + .982f;
                    m.Panel(stack - .71f, y, stack + .719f, y + .222f, .526f, Shade);
                    m.Panel(stack - .407f, y + .135f, stack + .412f, high, .719f, Steel, .082f);
                    for (int k = 0; k < 3; k++)
                        m.Box(stack - .397f, high - .572f + .142f * k, stack + .393f,
                            high - .498f + .142f * k, .796f, Ink);
                    m.Panel(stack - .489f, high - .12f, stack + .489f, high, .873f, Shade, .052f);
                    m.Pipe(.825f, Rust, .068f, P(stack + .181f, high - .707f),
                        P(stack + .517f, high - .707f), P(stack + .613f, y + .123f));
                }
                else
                {
                    // A very crowded roof vents through the aft side instead.
                    Louvres(m, stack - .406f, y - .883f, 3, .823f);
                }
                const float step = .15f;
                float start = _crown + .137f;
                for (float x = start; x < _end; x += step)
                {
                    if (x + step < _end && Clear(x, step) && (!chimney || Mathf.Abs(x - stack) > .837f))
                        continue;
                    if (x - start >= .433f) Railings(m, start, x - .087f, y);
                    start = x + step;
                }
                return P(stack, chimney ? y + .982f : y - .497f);
            }
        }
    }
}
