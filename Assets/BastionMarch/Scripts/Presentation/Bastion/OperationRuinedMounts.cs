using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class OperationWeapons
        {
            private Transform[] _remnants;

            // Sample after the hit was projected and before updating its
            // visibility. A wreck has no standing silhouette in this ruleset.
            // Retain its joint for a future repair and its marks underneath.
            internal void ShowLosses(Transform root, OperationHull hull, Material steel)
            {
                for (int i = 0; i < hull.Posts.Count; i++)
                {
                    var p = hull.Posts[i];
                    bool ruined = p.Hp <= 0;
                    var piece = _remnants?[i];
                    if (!piece && !ruined) continue;
                    if (!piece)
                    {
                        _remnants ??= new Transform[hull.Posts.Count];
                        piece = _remnants[i] = Node(root, "Operation wreck " + i);
                        bool bow = p.Spec?.Bow ?? i == 1;
                        double deck = p.Spec != null ? p.Pivot.Y - p.Spec.Elevation : bow ? p.Pivot.Y : hull.Height;
                        piece.localPosition = P((float)p.Pivot.X, (float)deck);
                        if (bow) piece.localRotation = Quaternion.Euler(0, 0, -90);
                        float scale = p.Spec != null ? bow ? .49f : (float)p.Spec.Radius / 1.86f :
                            i == 0 ? 1 : p.Artillery ? .63f : .394f;
                        piece.localScale = new Vector3(scale, scale, 1);
                        BrokenRing().Mount(piece, "Twisted seat", steel);
                    }
                    Visible(Metal(i, false).parent, !ruined);
                    Visible(piece, ruined);
                }
            }

            private static Press BrokenRing()
            {
                var m = new Press();
                m.Panel(-1.863f, -.024f, 1.811f, .136f, 2.45f, Coal, .041f);
                m.Plate(2.517f, 0x383430, .237f, .016f,
                    P(-1.67f, .011f), P(-1.62f, .237f), P(-1.184f, .289f),
                    P(-.784f, .222f), P(-.537f, .054f));
                m.Plate(2.551f, 0x643a2a, .262f, .021f,
                    P(.338f, .023f), P(.775f, .345f), P(1.663f, .208f), P(1.747f, .021f));
                m.Bar(P(.69f, .171f), P(1.477f, .109f), .047f, 2.59f, Ink);
                for (int i = 0; i < 6; i++)
                {
                    float x = -1.534f + i * .604f;
                    m.Stud(x, .079f, 2.584f, .039f);
                    if (i < 2 || i > 3) continue;
                    m.Bar(P(x, .084f), P(x + .156f, .379f - .062f * i), .091f, 2.587f, Bare, .014f);
                }
                return m;
            }
        }
    }
}
