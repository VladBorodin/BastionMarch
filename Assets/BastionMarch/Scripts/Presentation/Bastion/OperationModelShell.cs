using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseRooms
    {
        internal static void OperationShell(Transform root, OperationHull hull, Material steel)
        {
            var b = new ShowcaseBatch();
            foreach (var room in hull.Rooms)
            {
                float x = (float)room.Min.X, y = (float)room.Min.Y, w = room.Width * 3;
                if (room.Role == OpRole.Hull)
                {
                    for (int j = 0; j < room.Width; j++) Wall(b, x + 3 * j, y, 3, true, true);
                }
                else
                {
                    Wall(b, x, y, w, true, false);
                    if (room.Role == OpRole.Hangar) Hangar(b, x, y, w);
                    if (room.Role == OpRole.Shaft) Winders(b, x, y, w);
                }
                // Floors are cut only at real hatches, never between two
                // compartments where the plan has no crossing.
                float last = x;
                bool first = true, end = true;
                foreach (var wall in hull.Walls)
                {
                    if (wall.B != room.Id && wall.A != room.Id) continue;
                    if (wall.Start.X == wall.End.X)
                    {
                        if (wall.A == room.Id) end = false;
                        else first = false;
                    }
                    else if (wall.Passage && wall.B == room.Id)
                    {
                        float mid = (float)(wall.Start.X + wall.End.X) * .5f;
                        Rail(b, last, y, mid - last - .28f);
                        last = mid + .28f;
                        Ladder(b, mid, y - 1.89f, 2.19f, -.21f);
                        for (int s = -1; s <= 1; s += 2)
                            b.Rect(mid + s * .296f - .04f, y - .12f, .08f, .237f, -.93f, Orange);
                    }
                }
                if (first) EndCap(b, x, y);
                if (end) EndCap(b, x + w, y);
                Rail(b, last, y, x + w - last);
                if (room.Y == hull.Decks - 1) Rail(b, x, y + 2, w);
            }
            foreach (var wall in hull.Walls)
                if (wall.Start.X == wall.End.X)
                    Partition(b, (float)wall.Start.X, (float)wall.Start.Y,
                        wall.Passage ? ModulePassageState.Open : (ModulePassageState?)null, true);
            b.Finish(root, "Operation structure", steel);
        }

        // Two winch drums, the travelling steel cables and the service cage.
        private static void Winders(ShowcaseBatch b, float x, float y, float w)
        {
            for (int side = 0; side < 2; side++)
            {
                float axis = x + .93f + (w - 1.86f) * side;
                for (int k = -1; k <= 1; k += 2)
                {
                    float a = axis + k * .414f;
                    b.Rect(a - .092f, y + .09f, .166f, 1.66f, .9f, Ink);
                    b.Rect(a + .003f, y + .09f, .049f, 1.66f, .86f, Rim);
                    b.Line(a, y + 1.2f, axis, y + .16f, .082f, .77f, 0x585f58);
                }
                b.Disc(axis, y + 1.2f, .421f, .421f, .6f, Ink, 24);
                b.Disc(axis, y + 1.2f, .378f, .378f, .57f, 0x96673b, 24);
                b.Disc(axis, y + 1.2f, .303f, .303f, .53f, 0x443e36, 24);
                for (int k = 0; k < 8; k++)
                    b.Line(axis, y + 1.2f, axis + Mathf.Sin(.7854f * k) * .33f, y + 1.2f +
                        Mathf.Cos(.7854f * k) * .33f, .048f, .48f, 0xaa8253);
                b.Disc(axis, y + 1.2f, .124f, .124f, .39f, 0xcdb591);
                b.Plate(axis - .47f, y + .19f, .94f, .51f, .32f, 0x656457);
                for (int k = 0; k < 9; k++)
                    b.Rect(axis - .407f + k * .095f, y + .246f, .055f, .369f, .28f, Ink);
            }
            b.Plate(x + 1.59f, y + .21f, w - 3.18f, 1.45f, .63f, 0x595449);
            b.Rect(x + 1.72f, y + .37f, w - 3.44f, 1.2f, .55f, Ink);
            for (float a = 1.76f; a < w - 1.72f; a += .167f)
                b.Rect(x + a, y + .35f, .043f, 1.244f, .42f, Rim);
            for (float a = 1.74f; a < w - 1.78f; a += .182f)
                b.Line(x + a, y + .27f, x + a + .1f, y + .37f, .074f, .4f, Orange);
        }

        // Vacant launch bay. No parked vehicle is invented when a scout departs.
        private static void Hangar(ShowcaseBatch b, float x, float y, float w)
        {
            b.Rect(x + .37f, y + .21f, w - .74f, 1.46f, .94f, Ink);
            for (int j = 0; j < 11; j++)
            {
                float a = y + .26f + .12f * j;
                b.Rect(x + .5f, a, w - 1, .104f, .84f, j == 6 ? 0x855937 : 0x464d49);
                b.Rect(x + .5f, a + .083f, w - 1, .02f, .82f, 0x686b61);
            }
            for (int i = 0; i < 2; i++)
            {
                float u = x + .27f + i * (w - .74f);
                b.Plate(u, y + .14f, .2f, 1.49f, .71f, Rim);
                for (int j = 0; j < 7; j++)
                    b.Line(u, y + .21f + .194f * j, u + .184f, y + .28f + .194f * j, .094f, .64f, Ink);
                float left = x + .61f + i * (w - 2.82f);
                b.Plate(left, y + .186f, 1.57f, .618f, .524f, 0x645b48);
                b.Plate(left + .06f, y + .29f, 1.45f, .408f, .469f, 0x3f433c);
                b.Rect(left + .25f, y + .41f, .51f, .138f, .392f, 0xb7aa86);
                for (int j = 0; j < 2; j++)
                    b.Plate(left + .11f + 1.3f * j, y + .186f, .085f, .624f, .373f, Rim);
            }
            b.Plate(x + .31f, y + 1.5f, w - .62f, .179f, .33f, 0xa67234);
            b.Rect(x + .31f, y + 1.54f, w - .62f, .044f, .29f, 0x513922);
            for (int k = 0; k < 2; k++)
            {
                float anchor = x + w * (.339f + .306f * k), low = y + .885f + k * .142f;
                b.Plate(anchor - .305f, y + 1.42f, .61f, .276f, .21f, 0x6a4830);
                for (int i = -1; i <= 1; i += 2)
                {
                    b.Disc(anchor + .17f * i, y + 1.57f, .095f, .095f, .16f, Ink);
                    b.Line(anchor + .17f * i, y + 1.54f, anchor + .072f * i, low, .038f, .14f, Ink);
                }
                b.Plate(anchor - .132f, low, .264f, .206f, .09f, Orange);
                b.Line(anchor, low, anchor, low - .173f, .052f, .078f, 0xad9d80);
                b.Line(anchor, low - .173f, anchor + .107f, low - .137f, .06f, .075f, 0xad9d80);
                b.Line(anchor + .107f, low - .137f, anchor + .126f, low - .065f, .054f, .073f, 0xad9d80);
            }
            for (float a = 2.34f; a < w - 2.42f; a += .222f)
                b.Line(x + a, y + .159f, x + a + .088f, y + .254f, .065f, .08f, 0xe7be77);
        }
    }

    internal sealed partial class OperationModel
    {
        private sealed partial class Interior
        {
            private sealed class Door
            {
                internal readonly OpWall Wall;
                private bool _shut, _broken;
                private Transform _screen, _fracture;

                internal Door(OpWall wall) => Wall = wall;

                internal void Observe()
                {
                    _shut = Wall.Closed && Wall.Hp > 0;
                    _broken = Wall.Hp <= 0;
                }

                internal void Sample(Interior view)
                {
                    if (_shut && !_screen) _screen = Overlay(view, false);
                    if (_broken && !_fracture) _fracture = Overlay(view, true);
                    if (_screen) Visible(_screen, _shut);
                    if (_fracture) Visible(_fracture, _broken);
                }

                private Transform Overlay(Interior view, bool broken)
                {
                    var b = new ShowcaseBatch();
                    if (broken)
                    {
                        b.Rect(-.124f, -.37f, .248f, .75f, -1.11f, 0x151514);
                        for (int j = 0; j < 6; j++)
                        {
                            int s = j % 2 == 0 ? 1 : -1;
                            b.Triangle(-.126f, .37f * s, .041f, (.21f + .06f * j) * s,
                                .162f, (.05f + .041f * j) * s, -1.13f - .01f * j,
                                j < 3 ? 0x704734 : 0x383531);
                        }
                    }
                    else
                    {
                        b.Plate(-.097f, -.9f, .194f, 1.8f, -1.06f, 0x743c2e);
                        for (int i = 0; i < 7; i++)
                            b.Line(-.081f, -.737f + i * .215f, .081f, -.647f + i * .215f,
                                .082f, -1.128f, 0xe39c4f);
                        b.Rect(-.126f, .269f, .252f, .084f, -1.17f, 0xff6131);
                    }
                    var tr = b.Finish(view._inside, broken ? "Rupture" : "Shut", view._flat).transform;
                    tr.gameObject.layer = view._inside.gameObject.layer;
                    tr.localPosition = (Local(Wall.Start) + Local(Wall.End)) * .5f;
                    if (Wall.Start.Y == Wall.End.Y)
                    {
                        tr.localRotation = Angle(90);
                        if (!broken) tr.localScale = new Vector3(1, .36f, 1);
                    }
                    return tr;
                }
            }
        }
    }
}
