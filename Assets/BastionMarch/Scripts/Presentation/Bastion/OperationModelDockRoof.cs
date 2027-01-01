using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class OperationSkin
        {
            // Project the station sockets onto the roof. Handrails and the
            // exhaust stack may only use the gaps between their base plates.
            private Vector2 WorkshopRoof(Press m, OperationHull hull, bool owner)
            {
                float y = _height;
                bool Hatch(float x, float half)
                {
                    if (!owner) return false;
                    foreach (var lift in hull.Lifts)
                    {
                        if (Mathf.Abs(x - (lift.X + .5f) * Pitch) < Pitch * .5f + half) return true;
                        if (lift.TripodCell >= 0 &&
                            Mathf.Abs(x - (lift.TripodCell + .5f) * Pitch) < Pitch * .5f + half) return true;
                    }
                    return false;
                }
                bool Clear(float x, float deck, float half)
                {
                    if (deck == y && Hatch(x, half)) return false;
                    foreach (var item in _aerials)
                    {
                        var foot = item.mast.localPosition;
                        if (Mathf.Abs(foot.y - deck) < .01f && Mathf.Abs(x - foot.x) < .578f + half) return false;
                    }
                    foreach (var post in hull.Posts)
                    {
                        if (post.Spec != null)
                        {
                            if (post.Spec.Bow || Mathf.Abs((float)(post.Pivot.Y - post.Spec.Elevation) - deck) > .01f)
                                continue;
                            // Low direct-fire mounts need a break in the
                            // guardrail. Their tubes sweep at railing height.
                            float clear = (float)post.Spec.Radius;
                            if (!post.Artillery && post.Spec.Elevation < 1.08)
                                clear = (float)post.Length + .18f;
                            if (Mathf.Abs(x - (float)post.Pivot.X) < clear + half) return false;
                            continue;
                        }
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
                    if (!Clear(x, y, .798f)) continue;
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
                    for (float x = stack; x < _end - .52f; x += .771f)
                    {
                        if (Hatch(x, .52f)) continue;
                        stack = x;
                        break;
                    }
                    Louvres(m, stack - .406f, y - .883f, 3, .823f);
                }
                void Rails(float left, float right, float deck)
                {
                    const float step = .15f;
                    float start = left + .137f;
                    for (float x = start; x < right; x += step)
                    {
                        if (x + step < right && Clear(x, deck, step) &&
                            (!chimney || deck != y || Mathf.Abs(x - stack) > .837f))
                            continue;
                        if (x - start >= .433f) Railings(m, start, x - .087f, deck);
                        start = x + step;
                    }
                }
                Rails(_crown, _end, y);
                // Only horizontal armour carries a walkway. Leave every
                // sloping shoulder and every underlying firing socket clear.
                if (hull.Design?.Modern == true)
                    foreach (var panel in hull.Panels)
                        if (panel.Normal.Y == 1 && panel.Start.Y < _height)
                            Rails((float)panel.End.X, (float)panel.Start.X, (float)panel.Start.Y);
                return P(stack, chimney ? y + .982f : y - .497f);
            }
        }
    }
}
