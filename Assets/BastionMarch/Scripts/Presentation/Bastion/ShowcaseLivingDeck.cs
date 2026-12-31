using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseRooms
    {
        internal static void BuildLiving(Transform parent, ShowcaseScenario s, ShowcaseInterior kit,
            Material plating, Material sprites, ShaftDisplay display) =>
            BuildLiving(parent, s.Hull, s.Habitation, s.Shaft, kit, plating, sprites,
                s.GeneratorOnline, s.Alarm, s.FeedCompleted, false, display);

        internal static void BuildLiving(Transform parent, Bastion hull, HabitationPlan plan, ModuleInstance shaft,
            ShowcaseInterior kit, Material plating, Material sprites, bool power, bool alarm, bool loaded, bool march,
            ShaftDisplay display)
        {
            var frame = new ShowcaseBatch();
            foreach (var room in plan.Rooms)
            {
                float x = 3 * room.Position.X, y = 2 * room.Position.Deck, width = 3 * room.Width;
                bool lit = power && !room.Damaged;
                Wall(frame, x, y, width, lit, false);
                var art = kit.Domestic(room.Kind, room.Width, lit, room.Damaged);
                Picture(parent, "Living " + room.Kind, x + width * .5f, y + 1, .02f, art, sprites,
                    power ? Color.white : new Color(.73f, .70f, .68f));
                if (room.Insulated)
                {
                    frame.Plate(x + .09f, y + 1.83f, width - .18f, .067f, -.7f, 0x527973);
                    for (float j = .2f; j < width - .12f; j += .29f)
                        frame.Rect(x + j, y + 1.834f, .022f, .056f, -.72f, 0x2d3e40);
                }
                // Independent red alarm repeater and amber damage tag.
                float end = x + width - .27f;
                frame.Plate(end - .135f, y + 1.49f, .25f, .28f, -.66f, 0x2b2c2a);
                frame.Disc(end, y + 1.63f, .076f, .076f, -.68f, alarm ? 0xff4c28 : lit ? 0x85e0c3 : 0x684d38);
                if (room.Damaged)
                {
                    frame.Rect(x + .12f, y + .09f, width - .24f, .12f, -.87f, 0x40241f);
                    for (float j = .16f; j < width - .24f; j += .26f)
                        frame.Line(x + j, y + .1f, x + j + .09f, y + .2f, .079f, -.9f, Orange);
                }
            }

            // Darken the actual machinery behind closed service grilles. A shaft
            // stays a single through volume. No extra cutaway floor or hidden bunk.
            foreach (var m in hull.Modules)
            {
                if (plan.RoomAt(m.Position) != null) continue;
                float x = 3 * m.Position.X, y = 2 * m.Position.Deck;
                if (m == shaft)
                {
                    display.Bind(parent, m, plating, power);
                    continue;
                }
                var equipment = march ? kit.MarchEquipment(m.Definition.Id, m.Definition.Size.Width, false) :
                    kit.Get(m.Definition.Id, m.Definition.Size.Width, false, loaded);
                if (equipment != null)
                    Picture(parent, "Behind grille " + m.Definition.Id, x + 1.5f * m.Definition.Size.Width,
                        y + 1, .02f, equipment, sprites, new Color(.42f, .46f, .48f));
            }

            foreach (var cell in hull.HullMask.EnumerateCells())
            {
                float x = 3 * cell.X, y = 2 * cell.Deck;
                var room = plan.RoomAt(cell);
                hull.TryGetModuleAt(cell, out var module);
                if (room == null && (shaft == null || module != shaft)) Grille(frame, x, y, module == null);
                if (cell.X == 0 || !hull.IsHullCell(new GridPosition(cell.X - 1, cell.Deck)))
                    EndCap(frame, x, y);
                var right = plan.RoomAt(new GridPosition(cell.X + 1, cell.Deck));
                if (room == null || room != right)
                {
                    if (room != null && right != null)
                    {
                        bool sanitary = room.Kind == HabitationKind.Washroom || right.Kind == HabitationKind.Washroom;
                        Partition(frame, x + 3, y, sanitary ? ModulePassageState.Closed : ModulePassageState.Open, power);
                    }
                    else EndCap(frame, x + 3, y);
                }
                if ((shaft == null || module != shaft) || cell.Deck == hull.DeckCount - 1) Rail(frame, x, y + 2, 3);
            }
            foreach (var face in hull.HullMask.EnumerateExteriorFaces())
                if (face.Direction == GridDirection.Down) Rail(frame, face.Cell.X * 3, face.Cell.Deck * 2, 3);
            frame.Finish(parent, "Living bulkheads", plating);
        }

        private static void Grille(ShowcaseBatch b, float x, float y, bool sealedBay)
        {
            b.Rect(x, y, 3, 2, 1.52f, 0x151c1e);
            if (sealedBay)
            {
                for (int i = 0; i < 6; i++)
                    b.Plate(x + .15f + i * .45f, y + .12f, .42f, 1.76f, .24f, 0x333632);
                for (int i = 0; i < 8; i++)
                    b.Line(x + .31f + i * .29f, y + .86f, x + .47f + i * .29f, y + 1.14f, .12f, -.71f, 0xb1874d);
            }
            else
            {
                for (int i = 0; i < 14; i++)
                    b.Rect(x + .1f, y + .18f + i * .12f, 2.8f, .023f, -.56f, 0x212728);
                b.Plate(x + 1.46f, y + .1f, .08f, 1.8f, -.6f, 0x343936);
            }
            for (int i = 0; i < 2; i++)
            {
                float u = x + .08f + i * 2.73f;
                b.Plate(u, y + .12f, .115f, 1.76f, -.63f, 0x383c39);
                b.Plate(x + .16f, y + .13f + i * 1.65f, 2.68f, .09f, -.66f, 0x43433b);
                for (int j = 0; j < 3; j++)
                    b.Disc(u + .055f, y + .28f + j * .72f, .03f, .03f, -.68f, Rim, 8);
            }
        }
    }
}
