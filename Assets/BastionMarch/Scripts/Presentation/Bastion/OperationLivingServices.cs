namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        private sealed partial class Art
        {
            private void MessHall(int cells, bool damaged)
            {
                Galley(damaged, cells > 1);
                if (cells == 1) return;
                // One serving hatch for the entire room. The tray return and
                // enamel dishes live beside the stove rather than on the tables.
                Plate(132, 87, 90, 57, Pine);
                Plate(138, 98, 76, 35, 0x333e38);
                for (int i = 0; i < 7; i++)
                {
                    Tube(142, 126 - i * 4, 33, 5, Porcelain);
                    Tube(181, 126 - i * 4, 27, 5, Canvas);
                }
                Tube(132, 45, 5, 47, Nickel, true);
                Tube(219, 44, 5, 47, Nickel, true);
                Plate(127, 86, 101, 9, Nickel);
                Plate(137, 71, 34, 15, Copper);
                Ellipse(154, 71, 16, 5, Cream);
                Ellipse(154, 71, 13, 3, 0xaf562c);
                for (int i = 0; i < 5; i++)
                    Ellipse(181 + i * 8, 82 - i % 2 * 4, 6, 5, 0xe7a35b);
                Tube(173, 82, 45, 5, Cream);
                Plate(128, 40, 100, 8, Wood);
                Lamp(147, 48, 62, WorkLight);
                Light(173, 68, 61, 43, WorkLight, 141);
                Cable(224, 18, Width - 20, 19, 13, Iron);
                for (int i = 0; i < cells - 1; i++)
                {
                    int x = LivingFittings.Table(i);
                    if (i == 0) MenuBoard(x + 27);
                    else
                    {
                        Plate(x + 14, 53, 65, 8, Pine);
                        Books(x + 19, 53, 6);
                    }
                    if (i == cells - 2)
                    {
                        Tube(x + 158, 66, 62, 7, Wood);
                        for (int j = 0; j < 4; j++)
                            Mug(x + 161 + j * 14, 56, j % 2 == 0 ? Porcelain : Teal);
                        Plate(x + 162, 36, 54, 7, Pine);
                        for (int j = 0; j < 3; j++) Tube(x + 166 + j * 17, 24, 13, 12, Copper, true);
                    }
                    MessBench(x, i);
                }
            }

            private void MenuBoard(int x)
            {
                Plate(x, 30, 65, 43, Wood);
                Rect(x + 4, 34, 57, 34, 0x283c36);
                Rect(x + 10, 40, 41, 2, Canvas);
                for (int j = 0; j < 4; j++)
                {
                    Rect(x + 11, 46 + j * 5, 22 + j % 3 * 4, 1, Nickel);
                    Rect(x + 49, 46 + j * 5, 6, 1, Porcelain);
                }
                Rect(x + 40, 68, 11, 2, Porcelain);
            }

            private void MessBench(int x, int index)
            {
                // Both stools line up with the seated figures at 42 and 198.
                Pool(x + 120, 139, 113, 15, Ink, 161);
                Tube(x + 117, 21, 6, 38, Brass, true);
                Ellipse(x + 120, 61, 23, 12, Pine);
                Plate(x + 94, 59, 52, 8, 0x567160);
                Lamp(x + 101, 66, 38, WorkLight);
                Light(x + 120, 98, 95, 62, WorkLight, 132);
                for (int i = 0; i < 2; i++)
                {
                    int stool = x + 42 + i * 156, plate = x + 75 + i * 90;
                    Tube(stool - 4, 128, 8, 16, Nickel, true);
                    Tube(stool - 16, 142, 32, 5, Iron);
                    Plate(stool - 20, 124, 40, 8, Wood);
                    Tube(plate - 4, 115, 8, 31, Nickel, true);
                    Tube(plate - 12, 142, 24, 5, Iron);
                    Plate(plate - 15, 103, 30, 8, Porcelain, 3);
                    Ellipse(plate, 103, 12, 3, i == 0 ? Copper : 0xe4b667);
                    Mug(plate + (i == 0 ? 17 : -28), 101, (index + i) % 2 == 0 ? Teal : Canvas);
                }
                Tube(x + 75, 135, 90, 6, Iron);
                Plate(x + 56, 111, 128, 9, Wood);
                Rect(x + 60, 113, 120, 1, Brass, 169);
                Tube(x + 113, 91, 13, 20, Nickel, true);
                Tube(x + 116, 87, 7, 5, Iron);
                Rect(x + 115, 99, 9, 4, Enamel);
            }

            private void Heads(bool damaged)
            {
                // A continuous tiled wet wall. Wash basins in front of one
                // service manifold, private heads behind full-height doors.
                Plate(15, 28, Width - 30, 109, Teal);
                for (int y = 33; y < 130; y += 12)
                for (int x = 20; x < Width - 26; x += 12)
                {
                    int colour = y == 81 ? Teal : y < 81 ? 0x8c9f95 : 0x5d7971;
                    Rect(x, y, 11, 11, Tint(colour, (x * y) % 15 - 8));
                    Rect(x, y, 11, 1, Porcelain, 97);
                }
                Tube(15, 21, Width - 31, 7, Copper);
                Tube(17, 23, 8, damaged ? 47 : 117, Copper, true);
                Light(84, 47, 105, 66, Mint, 54);
                Basin(damaged);
                Tube(103, 46, 52, 6, Nickel);
                Towel(107, 46, 21, 49, Canvas);
                Towel(131, 46, 18, 44, Teal);
                Plate(113, 111, 27, 35, 0x5d6960);
                Tube(110, 108, 34, 7, Nickel);
                if (Width == 240)
                {
                    Toilet(171);
                    return;
                }
                // A second foot tap and a dry mirror at the end of the trough.
                Plate(163, 40, 58, 49, Nickel, 6);
                Plate(167, 44, 50, 41, 0x7d9996, 4);
                Line(177, 69, 196, 50, Porcelain, 3);
                Line(178, 78, 207, 49, 0xb5c4ba, 2);
                Lamp(173, 34, 39, Mint);
                Tube(183, 118, 9, 27, Nickel, true);
                Tube(178, 95, 6, 16, Nickel, true);
                Tube(179, 94, 18, 6, Nickel);
                Plate(164, 111, 54, 12, Porcelain, 5);
                Tube(161, 109, 60, 7, Porcelain);
                int ends = Width - 17;
                int count = (ends - 236) / 75;
                int span = (ends - 236) / count;
                for (int i = 0; i < count; i++)
                {
                    int x = 236 + i * span;
                    if (i == count - 1) Toilet(x + (span - 52) / 2);
                    else
                    {
                        Plate(x + 3, 33, span - 5, 104, i % 2 == 0 ? 0x4c6b65 : 0x506969);
                        Louvers(x + span / 2 - 16, 43, 32, 4);
                        Rect(x + 10, 66, span - 18, 60, Ink, 54);
                        Tube(x + 11, 89, 15, 4, Nickel);
                        Plate(x + 12, 80, 11, 7, Ink);
                        Rect(x + 14, 82, 7, 3, i == 0 ? Mint : Copper);
                    }
                    Tube(x, 28, 6, 118, Iron, true);
                }
                Tube(234, 28, ends - 232, 7, Nickel);
                Tube(ends - 3, 28, 6, 118, Iron, true);
            }

            private void Toilet(int x)
            {
                Tube(x - 9, 28, 7, 116, Iron, true);
                Tube(x + 40, 28, 6, 76, Nickel, true);
                Plate(x + 27, 76, 23, 31, Porcelain);
                Rect(x + 30, 79, 10, 3, Nickel);
                Tube(x + 34, 102, 9, 18, Nickel, true);
                Plate(x + 10, 128, 23, 18, Porcelain, 4);
                Ellipse(x + 20, 123, 19, 11, Porcelain);
                Tube(x, 113, 42, 8, Pine);
                Tube(x + 3, 84, 15, 11, Cream);
                Rect(x + 3, 89, 3, 14, Porcelain);
                Plate(x + 3, 40, 26, 22, Teal);
                Louvers(x + 7, 44, 18, 3);
            }

            private void ReadingAlcove(int x, int index)
            {
                WritingDesk(x + 8, index);
                Plate(x + 102, 29, 119, 111, Wood);
                for (int j = 0; j < 3; j++)
                {
                    int bottom = 65 + 34 * j;
                    Rect(x + 108, bottom - 30, 107, 30, Ink);
                    Books(x + 112, bottom, 8 + (index + j) % 6);
                    Tube(x + 108, bottom, 108, 5, Wood);
                }
            }

            private void LinenStores(int x, int index)
            {
                Locker(x + 11, index);
                Locker(x + 48, index + 1);
                Plate(x + 89, 28, 127, 119, Iron);
                for (int i = 0; i < 3; i++)
                {
                    int y = 38 + i * 35;
                    Rect(x + 94, y, 117, 28, Ink);
                    for (int j = 0; j < 3; j++)
                    {
                        int colour = (i + j + index) % 2 == 0 ? Porcelain : Teal;
                        Plate(x + 96 + j, y + 20 - 8 * j, 49, 8, colour, 3);
                        Tube(x + 152 + j * 19, y + 7 - j, 17, 20 + j, Canvas, true);
                        Rect(x + 154 + j * 19, y + 14 - j, 13, 4, Copper);
                    }
                }
            }
        }
    }
}
