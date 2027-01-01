using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        // A structural section, from the rear pan through the webs of the
        // main girders to their exposed flanges. +d points towards the viewer.
        // Static hardware shares two meshes; doors and people move separately.
        internal static void SectionFrames(Transform parent, OperationHull hull, Material finish)
        {
            var back = new Press();
            var load = new Press();
            bool terraces = hull.Design?.Modern == true;
            foreach (var room in hull.Rooms)
            {
                float l = (float)room.Min.X, r = (float)room.Max.X;
                float y = (float)room.Min.Y;
                bool first = true, last = true;
                bool shaft = hull.Design != null && room.Role == OpRole.Shaft;
                var mount = terraces ? OpWeapons.For(room.Key, hull.Design.BowWeapon) : null;
                bool silo = mount?.Height > 1 && room.Instance >= 0;
                bool join = silo && hull.Rooms[room.Instance].Y - room.Y < mount.Height - 1;
                float from = l;
                foreach (var wall in hull.Walls)
                {
                    if (room.Id != wall.A && room.Id != wall.B) continue;
                    if (wall.Start.X == wall.End.X)
                    {
                        if (room.Id == wall.A) last = false;
                        else first = false;
                    }
                    else if (!shaft && !join && wall.Passage && room.Id == wall.B)
                    {
                        float axis = (float)(wall.Start.X + wall.End.X) * .5f;
                        Girder(load, from, axis - .32f, y);
                        LadderWell(load, axis, y, hull.Rooms[wall.A].Role);
                        from = axis + .32f;
                    }
                }
                if (join) SiloDeck(load, l, r, y);
                else if (!shaft) Girder(load, from, r, y);
                else if (room.Y == 0) HatchSeat(load, l, r, y);
                if (room.Y == hull.Decks - 1 || terraces && mount is { Bow: false } && room.Instance == room.Id)
                {
                    if (shaft) HatchSeat(load, l, r, y + 2);
                    else if (silo) SiloDeck(load, l, r, y + 2);
                    else if (terraces ? mount is { Bow: false } && (mount.Turret || !mount.Energy)
                             : hull.Design != null && room.Role == OpRole.Turret)
                    {
                        float hatch = (l + r) * .5f;
                        Girder(load, l, hatch - .32f, y + 2);
                        if (!terraces || mount.Turret) LadderWell(load, hatch, y + 2, OpRole.Turret);
                        else
                        {
                            // Ammunition lift through the local roof. No access
                            // ladder leading into an unmanned tripod.
                            load.Panel(hatch - .34f, y + 1.67f, hatch + .34f, y + 2.03f, .29f, Steel);
                            load.Bar(P(hatch - .21f, y + 1.89f), P(hatch + .21f, y + 1.89f), .04f, .32f, Ochre);
                        }
                        Girder(load, hatch + .32f, r, y + 2);
                    }
                    else Girder(load, l, r, y + 2);
                }
                else if (terraces)
                {
                    // A lower deck can be only partially covered by the next.
                    // Its neighbour already supplies the floor on covered cells.
                    for (int x = room.X; x < room.X + room.Width; x++)
                    {
                        bool covered = false;
                        foreach (var above in hull.Rooms)
                            if (above.Y == room.Y + 1 && x >= above.X && x < above.X + above.Width)
                            {
                                covered = true;
                                break;
                            }
                        if (!covered) Girder(load, x * 3, x * 3 + 3, y + 2);
                    }
                }
                if (first) Pier(load, l, y, false);
                if (last) Pier(load, r, y, false);

                back.Box(l, y, r, y + 2, -1.65f, 0x101519);
                for (int j = 0; j < room.Width; j++)
                {
                    float x = l + 3 * j;
                    if (shaft) continue;
                    RearPanel(back, x, y, room.Role == OpRole.Hull);
                    LampGuard(load, x + SectionLamp(hull, room, j), y);
                }
            }
            // FreightHoist owns the single shaft shared by both layers.
            foreach (var wall in hull.Walls)
                if (wall.Start.X == wall.End.X)
                    Pier(load, (float)wall.Start.X, (float)wall.Start.Y, wall.Passage);
            back.Mount(parent, "Operation structure", finish);
            load.Mount(parent, "Deck girders and portals", finish);
        }

        private static void SiloDeck(Press load, float l, float r, float y)
        {
            for (float x = l; x < r; x += 3)
            {
                Girder(load, x, x + .93f, y);
                Girder(load, x + 2.07f, x + 3, y);
                // Narrow catwalk on the near side of the launch tube.
                load.Box(x + .89f, y - .047f, x + 2.11f, y + .021f, .904f, Shade);
                load.Box(x + .89f, y + .021f, x + 2.11f, y + .049f, .91f, Bare);
            }
        }

        private static void HatchSeat(Press load, float l, float r, float y)
        {
            Girder(load, l, l + .79f, y);
            Girder(load, r - .79f, r, y);
        }

        private static void BuildShaft(Transform root, Transform weight, float top, Material steel, Lights lamps)
        {
            // One shaft, two rear escape ladders and an open hoist lane.
            // Nodes for each deck do not create floors across the lift.
            var back = new Press();
            var load = new Press();
            const float x = 0;
            back.Panel(x - 1.418f, .036f, x + 1.418f, top - .041f, -1.395f, 0x142126);
            for (int i = -1; i <= 1; i += 2)
            {
                float c = x + i * Pitch * CargoShaftProjection.LadderAxis;
                for (int edge = -1; edge <= 1; edge += 2)
                {
                    float post = c + edge * .237f;
                    back.Panel(post - .036f, .105f, post + .036f, top - .113f, -.681f, 0x907451, .023f);
                    back.Box(post - .027f, .147f, post - .017f, top - .147f, -.655f, 0xe7d3a6);
                }
                for (float y = .199f; y < top - .163f; y += .179f)
                    back.Panel(c - .235f, y, c + .242f, y + .048f, -.579f, Bare, .014f, .008f);
                float rail = x + i * .514f;
                load.Panel(rail - .059f, .101f, rail + .059f, top - .072f, .427f, Steel, .044f, .018f);
                load.Box(rail - .021f, .121f, rail + .026f, top - .113f, .451f, Bare);
                for (float y = .2f; y < top; y += Deck)
                {
                    load.Panel(rail - .122f, y, rail + .126f, y + .162f, .496f, 0x856033, .027f);
                    load.Stud(rail, y + .079f, .533f);
                    load.Lamp(rail - .033f, y + 1.271f, rail + .033f, y + 1.423f, .521f, Amber);
                }
                float u = x + .296f * i;
                load.Disk(u, top - .339f, .261f, .617f, 0x9b6941, 18);
                load.Disk(u, top - .339f, .181f, .677f, Ink, 18);
                load.Stud(u, top - .339f, .718f, .093f);
                back.Box(u - .012f, .103f, u + .012f, top - .287f, -.227f, Bare);
            }
            const float guide = -1.32f;
            back.Box(guide - .041f, .095f, guide + .041f, top - .095f, -.454f, Steel);
            load.Box(guide - .013f, .095f, guide + .013f, top - .095f, -.416f, Rim);
            back.Mount(root, "Escape ladders", steel);
            load.Mount(root, "Hoist rails", steel, lamps);
            var ballast = new Press();
            ballast.Panel(guide - .092f, .237f, guide + .092f, 1.753f, .112f, Ink);
            for (int i = 0; i < 7; i++)
            {
                float y = .313f + i * .201f;
                ballast.Panel(guide - .094f, y, guide + .094f, y + .154f, .194f,
                    i == 0 || i == 6 ? Ochre : Bare, .031f, .019f);
            }
            ballast.Mount(weight, "Ballast plates", steel);
        }

        // A drop light must clear the opening of a ladder to the deck above.
        internal static float SectionLamp(OperationHull hull, OpRoom room, int cell)
        {
            if (hull.Design != null && room.Role == OpRole.Shaft) return Pitch * .5f;
            if (hull.Design?.Modern == true && OpWeapons.For(room.Key) is { Bow: false } mount)
            {
                if (mount.Height > 1) return .52f;
                if (room.Width == 1) return .65f;
            }
            float centre = (room.X + cell) * 3 + 1.5f;
            foreach (var wall in hull.Walls)
                if (room.Id == wall.A && wall.Passage && wall.Start.Y == wall.End.Y &&
                    Mathf.Abs((float)(wall.Start.X + wall.End.X) * .5f - centre) < .9f)
                    return .65f;
            return 1.5f;
        }

        private static void RearPanel(Press m, float x, float y, bool aisle)
        {
            m.Panel(x + .018f, y + .09f, x + 2.982f, y + 1.95f, -1.49f, 0x35403e, .078f, .039f);
            for (int j = 0; j < 3; j++)
            {
                float u = x + j;
                m.Panel(u + .061f, y + .19f, u + .939f, y + 1.74f, -1.388f, 0x222c30, .055f, .024f);
                m.Box(u + .131f, y + .25f, u + .869f, y + 1.61f, -1.38f, 0x2d3536);
                m.Bar(P(u + .26f, y + .31f), P(u + .74f, y + 1.54f), .076f, -1.342f, 0x374141, .012f);
                m.Box(u + .048f, y + .19f, u + .066f, y + 1.64f, -1.31f, 0x797764);
            }
            m.Panel(x, y + 1.65f, x + 3, y + 1.88f, -1.16f, 0x1a2325, .026f, .016f);
            m.Box(x, y + 1.68f, x + 3, y + 1.724f, -1.15f, 0x645541);
            if (!aisle) return;
            m.Tube(x + .064f, x + 2.936f, y + 1.465f, -.91f, .055f, 0x89563c);
            m.Tube(x + .064f, x + 2.936f, y + 1.31f, -.918f, .036f, 0x607a79);
            for (int j = 0; j < 3; j++)
            {
                float u = x + .24f + 1.26f * j;
                m.Panel(u - .056f, y + 1.23f, u + .056f, y + 1.56f, -.84f, 0x8b8b76, .02f, .014f);
                m.Box(u - .031f, y + 1.314f, u + .031f, y + 1.46f, -.833f, 0x282e2c);
            }
            m.Panel(x + .15f, y + .22f, x + 2.85f, y + .38f, -.95f, 0x4c4941, .02f);
            m.Box(x + .18f, y + .28f, x + 2.82f, y + .32f, -.91f, 0x161b1b);
        }

        private static void Girder(Press m, float start, float end, float y)
        {
            if (end - start < .04f) return;
            m.Panel(start, y - .098f, end, y + .098f, .812f, 0x2d3535, .019f, .013f, 2.35f);
            m.Panel(start, y + .043f, end, y + .106f, .899f, 0x798075, .011f, .006f);
            m.Box(start, y + .088f, end, y + .099f, .908f, 0xccbd96);
            m.Panel(start, y - .104f, end, y - .054f, .882f, 0x45473c, .013f, .008f);
            m.Box(start, y - .047f, end, y + .033f, .82f, 0x13181a);
            for (float x = start + .22f; x < end - .08f; x += .61f)
            {
                m.Box(x - .046f, y - .055f, x + .046f, y + .049f, .885f, 0x555c55);
                m.Stud(x, y, .889f, .026f);
            }
        }

        private static void Pier(Press m, float x, float y, bool door)
        {
            float bottom = door ? y + 1.572f : y;
            m.Panel(x - .094f, bottom, x + .094f, y + 2, .908f, 0x464e4a, .026f, .013f, 2.432f);
            m.Box(x - .041f, bottom, x + .041f, y + 2, .916f, 0x1b2223);
            // The two knees carry the load outside the clear passage.
            for (int side = -1; side <= 1; side += 2)
            {
                m.Plate(.936f, 0x585a4e, .27f, .018f, P(x, y + 1.938f),
                    P(x + side * .43f, y + 1.938f), P(x + side * .104f, y + 1.618f), P(x, y + 1.618f));
                m.Stud(x + side * .085f, y + 1.75f, .941f, .035f);
                m.Stud(x + side * .247f, y + 1.878f, .941f, .029f);
            }
            if (!door) return;
            // The rear jamb is visible through the doorway. Nothing spans
            // the walking line in front of a crew member until the door shuts.
            m.Panel(x - .083f, y + .111f, x + .083f, bottom, -.687f, 0x131a1c, .019f, .012f, .771f);
            m.Box(x - .052f, y + .154f, x - .034f, bottom, -.653f, 0x837868);
            m.Panel(x - .203f, bottom - .052f, x + .203f, bottom + .102f, .969f, 0x706856, .026f, .015f, 2.15f);
            m.Box(x - .163f, bottom - .017f, x + .163f, bottom + .071f, .978f, 0x25231d);
            for (int i = 0; i < 3; i++)
            {
                float u = x - .131f + .101f * i;
                m.Bar(P(u, bottom - .014f), P(u + .054f, bottom + .067f), .043f, .983f, Ochre);
            }
            m.Panel(x - .14f, y + .076f, x + .14f, y + .136f, .94f, 0x8c785a, .014f, .008f);
        }

        private static void LadderWell(Press m, float x, float y, OpRole below)
        {
            // In machine bays the access trunk runs along the rear bulkhead,
            // behind the flywheel and transmission. The hatch axis is fixed.
            float rail = below is OpRole.Engine or OpRole.Generator ? -.214f : .197f;
            for (int side = -1; side <= 1; side += 2)
            {
                float u = x + side * .372f;
                m.Panel(u - .058f, y - .13f, u + .058f, y + .133f, .946f, 0xab7844, .024f, .013f, 2.32f);
                m.Stud(u, y, .952f, .033f);
                float post = x + side * .224f;
                m.Panel(post - .023f, y - 1.893f, post + .023f, y + .243f, rail, 0xa1845b, .013f, .008f);
                m.Box(post - .012f, y - 1.876f, post, y + .226f, rail + .007f, 0xdec597);
            }
            for (float h = y - 1.72f; h <= y + .15f; h += .169f)
                m.Panel(x - .207f, h, x + .207f, h + .037f, rail + .02f, 0xb99d6f, .011f, .006f, .043f);
        }

        private static void LampGuard(Press m, float centre, float y)
        {
            float c = centre;
            m.Panel(c - .432f, y + 1.706f, c + .432f, y + 1.901f, .572f, 0x302d28, .042f, .022f, .635f);
            m.Panel(c - .366f, y + 1.735f, c + .366f, y + 1.865f, .602f, 0x908164, .02f, .013f);
            m.Box(c - .326f, y + 1.744f, c + .326f, y + 1.842f, .608f, 0x120f0c);
            for (int side = -1; side <= 1; side += 2)
                m.Stud(c + side * .387f, y + 1.787f, .625f, .027f);
        }
    }
}
