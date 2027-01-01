using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        private sealed partial class Art
        {
            internal void LivingRoom(LivingFittings plan, bool damaged, Color32[] sheet, int w, int h)
            {
                for (int j = 0; j < plan.Width; j++)
                {
                    int origin = j * 240;
                    int tile = plan.Tile(j);
                    StampFurniture(origin, tile, sheet, w, h);
                    if (j > 0) Joint(origin, plan.Kind == HabitationKind.Washroom);
                    switch (plan.Kind)
                    {
                        case HabitationKind.Washroom:
                            Towel(origin + 98, 56, 13, 35, j % 2 == 0 ? Canvas : Teal);
                            break;
                        case HabitationKind.Galley when j > 0:
                            // Vary the crockery without moving either diner.
                            if ((j & 1) == 0) Mug(origin + 136, 97, Teal);
                            Light(origin + 91, 67, 87, 67, WorkLight, 35);
                            break;
                        case HabitationKind.Bunks:
                            if (plan.Cabin)
                            {
                                int desk = origin + (tile == 2 ? 144 : 83);
                                Light(desk, 82, 45, 37, WorkLight, 60);
                            }
                            else
                            {
                                // Individual cards on the foot lockers.
                                for (int side = 0; side < 2; side++)
                                {
                                    int x = origin + 24 + 128 * side;
                                    Rect(x, 135, 14, 5, (j + side + plan.Style) % 3 == 0 ? Teal : Brass, 177);
                                    Rect(x + 2, 137, 8, 1, Ink, 185);
                                }
                            }
                            break;
                    }
                }
                if (plan.Width > 1)
                {
                    Tube(9, 8, Width - 18, 5, plan.Kind == HabitationKind.Washroom ? Nickel : Iron);
                    for (int x = 39; x < Width - 12; x += 96)
                        Plate(x, 6, 6, 9, Nickel, 1);
                }
                if (damaged)
                {
                    int hit = Width / 2 + 23;
                    Fracture(hit, 76);
                    Line(hit - 35, 72, hit - 12, 89, Nickel, 4);
                    Cable(hit + 5, 65, hit + 35, 80, 31, Copper);
                    Pool(hit, 52, 69, 61, Ink, 133);
                }
            }

            private void Joint(int x, bool wet)
            {
                Rect(x - 7, 12, 14, 139, Ink, 192);
                Tube(x - 3, 10, 6, 141, wet ? Nickel : Iron, true);
                for (int y = 17; y < 150; y += 59)
                {
                    Plate(x - 5, y, 10, 7, wet ? Nickel : Enamel, 1);
                    Bolt(x, y + 3);
                }
            }

            private void StampFurniture(int x, int tile, Color32[] sheet, int w, int h)
            {
                int col = tile % 3, row = tile / 3;
                for (int y = 0; y < 160; y++)
                {
                    int sy = (h - 1) - (row*160 + y)*h/480;
                    int target = (159 - y)*Width + x;
                    for (int k = 0; k < 240; k++)
                    {
                        int sx = (col*240 + k)*w/720;
                        var p = sheet[sy*w + sx];
                        if (!_powered)
                        {
                            p.r = (byte)(p.r*.45f);
                            p.g = (byte)(p.g*.56f);
                            p.b = (byte)(p.b*.67f);
                        }
                        p.a = 255;
                        _pixels[target + k] = p;
                    }
                }
            }
        }
    }
}
