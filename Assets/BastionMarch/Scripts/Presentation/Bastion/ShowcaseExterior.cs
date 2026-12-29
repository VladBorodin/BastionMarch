using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Side-elevation kit for the survey machine. The shell follows actual cells;
    /// wedge insets, track envelopes and weapon origins come directly from the draft.
    /// No visual part contributes a hit surface or occupies a compartment.
    /// </summary>
    internal static partial class ShowcaseExterior
    {
        private const float Pitch = 3f;
        private const float Deck = 2f;

        // Tint only the circuits fed by the generator. Each lamp is part of an
        // existing mesh, so switching power creates neither materials nor draw calls.
        internal sealed class Lights
        {
            private readonly System.Collections.Generic.List<System.Action<bool>> _banks = new();
            private bool _powered = true;

            internal void Register(System.Action<bool> refresh) => _banks.Add(refresh);

            internal void SetPowered(bool powered)
            {
                if (_powered == powered) return;
                _powered = powered;
                foreach (var update in _banks) update(powered);
            }
        }

        internal static Lights Build(Transform facade, Transform attachments, Bastion hull,
            BastionArmorContour contour, Material metal)
        {
            var skin = new Press();
            var fittings = new Press();
            var mask = hull.HullMask;
            Skin(skin, mask);
            Perimeter(skin, fittings, contour);

            // The broad overlapping belts and roof fittings are authored for this cut of the hull.
            bool surveyHull = IsSurveyHull(mask);
            if (surveyHull)
            {
                Broadside(skin);
                Roof(fittings);
            }

            foreach (var item in hull.ExteriorAttachments)
            {
                if (item.Kind == BastionExteriorAttachmentKind.TrackedRunningGear)
                {
                    var track = new Press();
                    Track(track, item.ContactBounds[0]);
                    track.Mount(attachments, "Tread " + item.MountingFaces[0].Cell.X, metal);
                }
            }

            foreach (var module in hull.Modules)
            {
                bool beam = module.Definition.Id == ModuleDefinitionIds.BeamWeaponPlatform;
                if (!beam && module.Definition.Id != ModuleDefinitionIds.ProjectileWeaponPlatform)
                    continue;
                foreach (var mount in module.WeaponMounts)
                {
                    var link = BastionWeaponExteriorConnectionQuery.Assess(hull, module.Id, mount.MountKey);
                    if (link.Status != BastionWeaponExteriorConnectionStatus.Connected ||
                        link.Socket.Direction != GridDirection.Right || link.Socket.LaunchAnchor == null)
                        continue;

                    var origin = link.Socket.LaunchAnchor;
                    float root = (module.Position.X + link.Socket.LocalCell.X + 1) * Pitch;
                    float outlet = (module.Position.X + (float)origin.X) * Pitch;
                    float axis = (module.Position.Deck + (float)origin.Deck) * Deck;
                    if (surveyHull)
                        Mantlet(skin, root, axis, beam);
                    if (beam) Emitter(fittings, root, outlet, axis);
                    else Barrel(fittings, root, outlet, axis);
                }
            }
            var lights = new Lights();
            skin.Mount(facade, "Near armour", metal, lights);
            fittings.Mount(attachments, "Fittings", metal, lights);
            return lights;
        }

        private static bool IsSurveyHull(BastionHullMask mask)
        {
            if (mask.Width != 12 || mask.DeckCount != 3 || mask.CellCount != 28) return false;
            for (int x = 0; x < mask.Width; x++)
                if (!mask.Contains(new GridPosition(x, 0)) ||
                    mask.Contains(new GridPosition(x, 1)) != (x >= 2) ||
                    mask.Contains(new GridPosition(x, 2)) != (x >= 3 && x <= 8))
                    return false;
            return true;
        }

        private static void Skin(Press m, BastionHullMask mask)
        {
            // Continuous steel behind service covers. Collapse runs so compartment seams
            // do not create a visible square grid in the closed view.
            for (int y = 0; y < mask.DeckCount; y++)
            {
                int x = 0;
                while (x < mask.Width)
                {
                    if (!mask.Contains(new GridPosition(x, y)))
                    {
                        x++;
                        continue;
                    }
                    int start = x;
                    while (x < mask.Width && mask.Contains(new GridPosition(x, y))) x++;
                    float l = start * Pitch, r = x * Pitch, b = y * Deck, t = b + Deck;
                    m.Plate(1.63f, Shade, .4f, .026f, P(l, b), P(l, t), P(r, t), P(r, b));
                }
            }
        }

        private static void Perimeter(Press skin, Press fittings, BastionArmorContour contour)
        {
            foreach (var panel in contour.Panels)
            {
                var a = P((float)panel.X1 * Pitch, (float)panel.Y1 * Deck);
                var b = P((float)panel.X2 * Pitch, (float)panel.Y2 * Deck);
                var along = (b - a).normalized;
                var inward = -Left(along);
                var m = panel.IsSloped ? fittings : skin;
                if (panel.IsSloped)
                {
                    var vertex = panel.Corner.Value;
                    var c = P(vertex.X * Pitch, vertex.Deck * Deck);
                    // The hidden volume below a sloped cover remains outside the rooms.
                    m.Plate(1.65f, Coal, 1.7f, .025f, a, b, c);
                    m.Plate(1.73f, Olive, .12f, .04f, Vector2.Lerp(a, c, .055f),
                        Vector2.Lerp(b, c, .055f), Vector2.Lerp(c, (a + b) * .5f, .08f));
                    var center = (a + b + c) / 3;
                    // Inset seam and weathered reinforcing strap. Keep both pieces
                    // inside the wedge even on the compact, one-cell profile.
                    var raised = Vector2.Lerp(a, b, .26f);
                    var shoe = Vector2.Lerp(a, c, .29f);
                    var braceTop = Vector2.Lerp(raised, shoe, .25f);
                    m.Bar(braceTop, shoe, .112f, 1.785f, Shade, .021f);
                    m.Bar(braceTop, shoe, .051f, 1.79f, Bare);
                    var edgeA = Vector2.Lerp(a, b, .66f);
                    var edgeB = Vector2.Lerp(a, b, .87f);
                    m.Bar(Vector2.Lerp(edgeA, c, .146f), Vector2.Lerp(edgeB, c, .146f), .047f, 1.82f, Steel);
                    m.Stud(braceTop.x, braceTop.y, 1.84f, .046f);
                    m.Stud(shoe.x, shoe.y, 1.85f, .046f);
                    for (int i = 0; i < 3; i++)
                    {
                        var mid = center + along * (.23f * (i - 1));
                        m.Bar(mid - inward * .14f, mid + inward * .14f, .1f, 1.76f, Shade, .018f);
                    }
                    foreach (var tip in new[] { a, b })
                    {
                        var e = (tip - c).normalized;
                        var support = Vector2.Lerp(c, tip, .71f);
                        m.Bar(c, tip, .097f, 1.80f, Shade, .021f);
                        m.Bar(c, tip, .046f, 1.82f, Bare);
                        m.Studs(c + e * .21f, support, 3, 1.83f, .039f);
                    }
                    var foot = Vector2.Lerp(c, (a + b) * .5f, .146f);
                    m.Disk(foot.x, foot.y, .102f, 1.84f, Steel, 8, .025f, .2f);
                    m.Stud(foot.x, foot.y, 1.86f, .05f);
                }

                // Recessed rim and sacrificial edging, following the panel rather than its grid faces.
                var offset = inward * .09f;
                m.Bar(a + offset, b + offset, .18f, 1.88f, Coal, .035f);
                m.Bar(a + offset + along * .035f, b + offset - along * .035f, .14f,
                    1.91f, inward.y < -.2f ? Bare : Steel, .028f);
                m.Studs(a + offset + along * .18f, b + offset - along * .18f,
                    Mathf.Max(2, Mathf.RoundToInt((b - a).magnitude / .82f)), 1.92f, .033f);
            }
        }
    }
}
