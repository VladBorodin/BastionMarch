using System;
using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        // The last cache bit is local to the recipe. A domestic id never shares
        // a key with a functional module, even when both use the same beds.
        internal Sprite Domestic(HabitationKind kind, int width, bool powered, bool damaged)
        {
            if (width != 1 && !(kind == HabitationKind.Bunks && width == 2))
                throw new ArgumentOutOfRangeException(nameof(width));

            string id = kind switch
            {
                HabitationKind.Bunks => "Habitation.Bunks",
                HabitationKind.Galley => "Habitation.Galley",
                HabitationKind.Washroom => "Habitation.Washroom",
                HabitationKind.Lounge => "Habitation.Lounge",
                HabitationKind.Utility => "Habitation.Utility",
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            var key = (id, width, powered, damaged);
            if (_images.TryGetValue(key, out var cached))
                return cached.sprite;

            var art = new Art(width, powered);
            art.Habitation(kind, damaged);
            return CacheSprite(key, art, new Vector2(.5f, .5f));
        }

        private sealed partial class Art
        {
            private const int Wood = 0x996043;
            private const int Pine = 0x486658;
            private const int Canvas = 0xc3b38e;
            private const int Teal = 0x4b7375;

            internal void Habitation(HabitationKind kind, bool damaged)
            {
                Pool(Width / 2, 135, Width / 2, 22, Ink, 225);
                Light(119, 18, 102, 120, WorkLight, 92);
                switch (kind)
                {
                    case HabitationKind.Bunks: Dormitory(damaged); break;
                    case HabitationKind.Galley: Galley(damaged); break;
                    case HabitationKind.Washroom: Washroom(damaged); break;
                    case HabitationKind.Lounge: Lounge(damaged); break;
                    case HabitationKind.Utility: Laundry(damaged); break;
                }
            }

            // Shards and bent lips are visible without light or colour cues.
            private void Fracture(int x, int y)
            {
                Pool(x, y, 56, 49, 0x191313, 225);
                for (int i = 0; i < 9; i++)
                {
                    double angle = (i * 2 * Math.PI + x) / 9;
                    int dx = (int)(Math.Cos(angle) * 13);
                    int dy = (int)(Math.Sin(angle) * 13);
                    int ax = x + dx - dy / 4, ay = y + dy + dx / 4;
                    int bx = x + dx * 2 + i % 4, by = y + dy * 2 - i % 3;
                    Line(ax + 1, ay + 1, bx + 1, by + 1, Nickel);
                    Line(ax, ay, bx, by, Ink, 2);
                    Line(x, y + 2, ax, ay + 2, i % 2 == 0 ? Copper : Nickel, 6);
                    Line(x, y, ax, ay, 0x121314, 5);
                }
                Disc(x, y, 11, 0x101212);
                Line(x - 8, y + 6, x - 1, y + 12, 0x645040, 2);
                for (int i = 0; i < 10; i++)
                {
                    int left = x + i * 7 - 29;
                    int bottom = 145 - i % 3;
                    Line(left, bottom - i % 5, left + i % 7, bottom, Ink, 4);
                    Line(left, bottom - i % 5, left + i % 7, bottom, i % 2 == 0 ? Copper : Nickel);
                }
            }

            private void Mug(int x, int y, int c)
            {
                Disc(x + 9, y + 4, 3, Ink);
                Disc(x + 9, y + 4, 2, c);
                Dot(x + 9, y + 4, Ink);
                Tube(x, y, 9, 10, c, true);
                Rect(x, y, 9, 2, Cream);
                Rect(x, y + 8, 8, 2, Ink);
            }

            private void Books(int x, int y, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    int h = 16 + (i * 13 % 9);
                    int colour = (i % 4) switch { 0 => Copper, 1 => Teal, 2 => Canvas, _ => Wood };
                    Tube(x + i * 7, y - h, 8, h, colour, true);
                    Rect(x + i * 7 + 1, y - h + 4, 6, 2, Cream, 170);
                    Rect(x + i * 7 + 1, y - 4, 6, 1, Brass);
                }
            }

            private void Dormitory(bool damaged)
            {
                bool compact = Width == 3 * PixelsPerUnit;
                Bunks(domestic: true);

                // Personal effects, boots and a duty roster on the locker.
                int locker = Width - 60;
                Rect(locker + 6, 86, 17, 22, Canvas);
                for (int i = 0; i < 5; i++)
                    Rect(locker + 8, 92 + i * 3, 10 - (i % 3), 1, Iron);
                Disc(locker + 15, 87, 2, Copper);
                if (compact)
                {
                    Cable(147, 15, 218, 16, 8, Iron);
                    Plate(134, 33, 37, 45, Wood);
                    Rect(138, 37, 29, 37, Iron);
                    Disc(152, 55, 14, Brass);
                    Disc(152, 55, 13, Ink);
                    Disc(152, 55, 11, _powered ? Cream : Canvas);
                    for (int i = 0; i < 12; i++)
                    {
                        double angle = i * Math.PI / 6;
                        Dot(152 + (int)Math.Round(10 * Math.Cos(angle)),
                            55 + (int)Math.Round(10 * Math.Sin(angle)), Ink);
                    }
                    Line(152, 55, 146, 52, Ink, 2);
                    Line(152, 55, 156, 47, Ink);
                    Disc(152, 55, 1, Copper);
                    Tube(139, 113, 7, 33, Nickel, true);
                    Plate(133, 108, 46, 8, Wood);
                    Books(132, 108, 4);
                    Mug(163, 98, Canvas);
                    Lamp(143, 78, 20, WorkLight);
                    Light(152, 93, 36, 36, WorkLight, 109);
                }
                else
                {
                    // Watch markings on the foot lockers and stowed kit bags.
                    for (int i = 0; i < 4; i++)
                    {
                        int x = 45 + 96 * i;
                        Rect(x, 132, 9, 8, i % 2 == 0 ? Copper : Teal);
                        Rect(x, 134, 9, 2, Cream);
                        if (i % 2 == 0) continue;
                        Plate(x + 51, 128, 24, 17, i == 1 ? Pine : Wood, 4);
                        Tube(x + 55, 128, 5, 17, Nickel, true);
                        Tube(x + 66, 128, 5, 17, Nickel, true);
                    }
                }
                if (!damaged) return;

                int hit = compact ? 78 : 270;
                Fracture(hit, 71);
                Line(hit - 36, 73, hit - 10, 87, Ink, 8);
                Line(hit - 37, 72, hit - 10, 86, Nickel, 4);
                Cable(hit + 5, 65, hit + 34, 73, 28, Copper);
                Cable(hit + 8, 64, hit + 25, 100, 8, Iron);
            }

            private void Galley(bool damaged, bool counter = false)
            {
                // Stove, service hatch and suspended enamel pans.
                Pool(68, 109, 72, 65, Ink, 176);
                Pool(157, 56, 83, 44, Ink, 117);
                Tube(45, 13, 37, 26, 0x757368, true);
                Tube(42, 22, 43, 6, Copper);
                for (int j = 0; j < 17; j++)
                    Rect(42 - j, 29 + j, 47 + j * 2, 1, Tint(0x7f6854, 17 - j * 2));
                Line(43, 29, 27, 45, Canvas, 2);
                Line(82, 29, 98, 45, 0x4d4338, 2);
                Louvers(52, 33, 25, 2);
                Plate(20, 43, 92, 10, Wood);
                Bolt(26, 48);
                Bolt(105, 48);
                Lamp(32, 52, 68, WorkLight);
                Light(66, 75, 58, 46, WorkLight, 120);
                Plate(116, 31, 98, 9, Enamel);
                for (int i = 0; i < 3; i++)
                {
                    int x = 129 + i * 22, y = 55 + i % 2 * 6;
                    Tube(x - 2, 34, 5, y - 34, Nickel, true);
                    Disc(x, y, 10, Ink);
                    Disc(x, y, 9, i == 1 || i == 2 ? Copper : Nickel);
                    Disc(x, y + 1, 7, i == 1 || i == 2 ? Wood : Iron);
                    Line(x - 5, y - 4, x - 2, y - 7, Cream);
                    Bolt(x, 35);
                }

                Plate(26, 97, 82, 49, Pine, 4);
                Plate(33, 111, 44, 31, Iron);
                Rect(38, 116, 34, 20, Ink);
                if (!damaged)
                {
                    Tube(39, 130, 32, 4, _powered ? Copper : Iron);
                    Light(54, 133, 22, 16, 0xf7973f, 130);
                }
                Tube(38, 114, 34, 5, Nickel);
                Louvers(82, 114, 18, 5);
                for (int i = 0; i < 5; i++)
                {
                    Disc(38 + i * 14, 105, 5, Ink);
                    Line(36 + i * 14, 107, 40 + i * 14, 103, Canvas, 2);
                }
                Plate(20, 89, 113, 10, Nickel);
                Tube(121, 97, 8, 49, Iron, true);
                Stockpot(34, 63, 36, Copper);
                Stockpot(81, 71, 24, Canvas);
                for (int i = 0; i < 6; i++)
                    Tube(111, 85 - i * 3, 21, 4, Cream);
                if (!counter) MessTable();
                if (damaged)
                {
                    Fracture(59, 97);
                    Cable(28, 54, 80, 68, 14, Copper);
                    Line(32, 89, 47, 105, Nickel, 4);
                    Line(69, 108, 88, 90, Canvas, 3);
                }
            }

            private void Stockpot(int x, int y, int w, int c)
            {
                Tube(x - 5, y + 6, w + 10, 5, Iron);
                Tube(x, y, w, 90 - y, c, true);
                Ellipse(x + w / 2, y + 2, w / 2, 4, Tint(c, 21));
                Tube(x - 1, y + 1, w + 2, 5, Nickel);
                Rect(x + w / 2 - 4, y - 5, 9, 4, Ink);
                Rect(x + w / 2 - 2, y - 5, 6, 1, Canvas);
                Rect(x + 2, 87, w - 4, 2, Iron);
            }

            private void MessTable()
            {
                // Warm pendant above a folding table. Keep the left stool free.
                Tube(190, 39, 5, 34, Iron, true);
                Ellipse(192, 78, 16, 9, Pine);
                Plate(174, 76, 36, 7, Enamel);
                Lamp(179, 82, 26, WorkLight);
                Light(192, 100, 44, 42, WorkLight, 147);
                for (int i = 0; i < 2; i++)
                {
                    Tube(171 + 43 * i, 119, 7, 27, Iron, true);
                    Line(150 + i * 6, 129, 145 + i * 16, 145, Wood, 4);
                }
                Plate(141, 125, 24, 7, Wood);
                Plate(168, 112, 55, 9, Wood);
                Rect(172, 115, 47, 1, Brass, 158);
                Ellipse(185, 106, 10, 6, Canvas);
                Tube(173, 103, 24, 5, Cream);
                Rect(176, 103, 18, 1, Copper);
                Mug(202, 102, Teal);
            }

            private void Lounge(bool damaged)
            {
                // A memento of home above the stitched bench.
                Pool(68, 109, 68, 56, Ink, 186);
                Pool(77, 65, 69, 58, Ink, 161);
                Plate(37, 30, 73, 51, Wood, 3);
                Rect(42, 35, 63, 41, Canvas);
                Rect(45, 38, 57, 35, 0x9d8165);
                Disc(79, 51, 10, 0xe7ac62);
                for (int i = 0; i < 14; i++)
                {
                    int h = 4 + (i * 13 % 11);
                    Rect(45 + i * 4, 73 - h, 5, h, 0x384248);
                    Rect(47 + i * 4, 76 - h, 2, 1, Brass);
                }
                for (int i = 0; i < 3; i++)
                {
                    Rect(54 + i * 7, 45 + 3 * i, 4, 22 - 3 * i, 0x403d37);
                    Rect(54 + i * 7, 48 + 3 * i, 4, 2, Copper);
                }

                Plate(26, 91, 91, 49, 0x334841, 8);
                for (int i = 0; i < 3; i++)
                {
                    int x = 34 + i * 26;
                    Plate(x, 95, 26, 30, Teal, 4);
                    Line(x + 5, 101, x + 20, 118, 0x49696b);
                    Disc(x + 12, 108, 2, 0x2d4648);
                    Dot(x + 12, 110, Nickel);
                    Plate(x - 1, 125, 28, 12, Teal, 4);
                }
                Plate(27, 135, 90, 8, Wood);
                for (int i = 0; i < 2; i++)
                {
                    Plate(32 + i * 72, 142, 9, 6, Iron, 1);
                    Plate(22 + i * 82, 113, 17, 24, Teal, 6);
                }
                Plate(39, 105, 21, 20, Copper, 6);
                Line(43, 116, 49, 110, Cream, 2);
                Line(49, 110, 56, 116, Cream, 2);

                RadioCabinet(damaged);
                // The reading light and tea stand sit just beyond the seat.
                Tube(126, 66, 6, 79, Brass, true);
                Plate(118, 139, 24, 8, Iron);
                for (int i = 0; i < 19; i++)
                    Rect(120 - i / 3, 55 + i, 18 + i * 2 / 3, 1, Tint(Copper, i - 12));
                Tube(113, 71, 33, 5, Wood);
                Lamp(119, 76, 20, WorkLight);
                Light(119, 98, 56, 58, WorkLight, 153);
                Plate(117, 117, 38, 9, Wood);
                Tube(143, 125, 7, 21, Iron, true);
                Mug(134, 107, Canvas);
            }

            private void RadioCabinet(bool damaged)
            {
                Pool(177, 80, 68, 73, Ink, 192);
                Plate(141, 27, 76, 38, Wood);
                Rect(145, 30, 68, 30, Ink);
                Books(146, 60, 7);
                Line(195, 40, 204, 56, Canvas, 6);
                Line(199, 39, 208, 55, Wood, 3);
                Cable(199, 65, 217, 96, 7, Iron);
                Plate(155, 110, 63, 37, Wood);
                for (int i = 0; i < 2; i++)
                {
                    Plate(158 + 29 * i, 113, 28, 31, 0x79462d);
                    Bolt(178 + 16 * i, 125);
                }

                Plate(152, 73, 66, 38, 0x9d6841, 6);
                Plate(161, 67, 45, 7, Iron);
                Rect(157, 78, 31, 28, Iron);
                for (int i = 0; i < 6; i++)
                    Tube(158 + 5 * i, 79, 5, 26, Wood, true);
                Lamp(193, 81, 18, WorkLight);
                Rect(200, 80, 1, 7, Copper);
                for (int i = 0; i < 2; i++)
                {
                    Disc(195 + i * 13, 97, 6, Ink);
                    Disc(195 + i * 13, 97, 4, Brass);
                    Line(195 + i * 13, 97, 197 + i * 13, 94, Cream);
                }
                if (!damaged) return;

                Fracture(179, 84);
                Line(145, 62, 177, 82, Ink, 8);
                Line(145, 61, 177, 81, Copper, 4);
                Cable(207, 63, 166, 93, 29, Nickel);
                Line(153, 143, 180, 125, Wood, 8);
                Line(153, 142, 179, 125, Canvas, 4);
            }
        }
    }
}
