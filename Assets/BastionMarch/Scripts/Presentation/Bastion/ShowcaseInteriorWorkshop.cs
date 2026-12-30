namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        private sealed partial class Art
        {
            internal void MachineShop()
            {
                Light(99, 14, 111, 121, WorkLight, 98);
                Light(220, 14, 125, 114, WorkLight, 92);
                Light(388, 14, 108, 108, WorkLight, 83);
                Pool(234, 138, 243, 33, Ink, 232);
                Cable(11, 15, 105, 23, 38, Iron, 4);
                Cable(18, 19, 151, 38, 17, Brass);
                Cable(248, 18, 441, 14, 56, Iron, 4);
                Cable(262, 19, 452, 14, 46, 0x84624a);

                // Travelling chain block, hook, bench drill and suspended handle.
                Plate(111, 17, 311, 12, 0x60615c, 2);
                Plate(147, 12, 58, 21, 0xb47c40, 4);
                Chevrons(155, 20, 4);
                for (int i = 0; i < 10; i++)
                {
                    if (i % 2 == 0)
                    {
                        Disc(169, 34 + i * 4, 3, Nickel);
                        Disc(169, 34 + i * 4, 1, Ink);
                    }
                    else
                        Rect(168, 30 + i * 4, 2, 8, Nickel);
                    Rect(182, 33 + i * 4, 2, 5, Iron);
                }
                Plate(161, 67, 16, 11, Brass, 3);
                Line(169, 78, 162, 85, Nickel, 4);
                Line(162, 86, 172, 91, Nickel, 4);
                Line(172, 91, 178, 84, Nickel, 4);
                Plate(31, 135, 80, 13, Iron);
                Tube(45, 54, 18, 86, Nickel, true);
                Plate(32, 96, 92, 12, Enamel, 3);
                Plate(71, 82, 44, 13, Iron);
                Tube(88, 52, 16, 22, Nickel, true);
                Rect(94, 72, 4, 12, Iron);
                MotorCase(34, 39, 82, 28, Enamel);
                Louvers(46, 46, 28, 4);
                Disc(96, 54, 7, Ink);
                Line(97, 54, 120, 71, Nickel, 4);
                Disc(121, 71, 6, 0x90412e);
                Bolt(96, 54);
                Tube(63, 117, 18, 9, Copper);

                // Recessed tool board, suspended spanners, task lamp and vice.
                Plate(218, 37, 127, 51, 0x424d49, 3);
                Rect(224, 41, 115, 42, Ink);
                for (int i = 0; i < 7; i++)
                {
                    int x = 234 + i * 15;
                    int y = 50 + i;
                    int height = 25 - i;
                    Rect(x - 1, y + 3, 3, height - 4, Nickel);
                    Disc(x, y, 5, Nickel);
                    Rect(x - 2, y - 5, 5, 6, Ink);
                    Disc(x, y + height, 3, Nickel);
                    Dot(x, y + height, Ink);
                }
                Plate(208, 89, 154, 12, 0x93633d);
                Plate(215, 101, 48, 47, Enamel);
                for (int i = 0; i < 3; i++)
                {
                    Plate(217, 103 + i * 14, 44, 13, 0x59645b, 1);
                    Plate(230, 107 + i * 14, 17, 5, Nickel, 1);
                }
                Plate(342, 100, 11, 48, Iron);
                Plate(295, 114, 38, 31, 0x8e643d);
                Chevrons(302, 119, 2);
                Line(217, 87, 190, 62, Nickel, 4);
                Line(190, 62, 208, 47, Nickel, 4);
                Disc(191, 62, 4, Iron);
                Plate(199, 43, 26, 13, Enamel, 4);
                Lamp(204, 55, 16, WorkLight);
                Light(211, 76, 52, 37, WorkLight, 99);
                Plate(288, 78, 35, 11, 0x744838);
                Tube(276, 79, 19, 7, Nickel);
                Line(276, 73, 276, 93, Copper, 3);

                // Parts trolley and coiled double hose.
                MotorCase(372, 71, 75, 68, 0x626963);
                for (int i = 0; i < 3; i++)
                {
                    Plate(380, 81 + i * 16, 58, 14, Iron);
                    Rect(392, 85 + i * 16, 26, 2, Nickel);
                }
                Tube(383, 46, 19, 27, Nickel, true);
                Tube(408, 55, 12, 18, Copper, true);
                for (int i = 0; i < 3; i++)
                    Cable(424 + i * 4, 69, 455 - i * 2, 73, 51 - i * 7, 0xb77241, 4);
                Disc(384, 141, 6, Ink);
                Disc(437, 141, 6, Ink);
                Bolt(384, 141);
                Bolt(437, 141);
            }

            internal void Bunks(bool domestic = false)
            {
                // Each bay is a pair of beds sharing a ladder.
                int bays = Width == 3 * PixelsPerUnit ? 1 : 4;
                Light(92, 14, 108, 128, WorkLight, 119);
                if (bays > 1)
                {
                    Light(258, 14, 123, 123, WorkLight, 113);
                    Light(395, 14, 104, 119, WorkLight, 108);
                    Cable(148, 14, 305, 22, 7, Copper);
                    Cable(345, 13, 449, 20, 11, Iron);
                }
                Pool(Width / 2 - 1, 140, Width / 2 + 2, 19, Ink, 202);
                Cable(23, 13, 126, 20, 11, Iron);
                for (int bay = 0; bay < bays; bay++)
                {
                    int x = 31 + bay * 96;
                    Plate(x, 29, 94, 98, 0x564f42, 4);
                    for (int level = 0; level < 2; level++)
                    {
                        int y = 36 + level * 44;
                        Rect(x + 5, y, 84, 37, 0x282826);
                        int cloth = (bay + level) % 3 == 0 ? 0x516962 :
                            (bay + level) % 3 == 1 ? 0x956147 : 0x787454;
                        Lamp(x + 71, y + 4, 11, WorkLight);
                        Light(x + 73, y + 21, 29, 31, 0xffac55, 102);
                        Plate(x + 7, y + 28, 78, 9, 0xc3ac86, 2);
                        Ellipse(x + 75, y + 26, 11, 5, Cream);
                        Plate(x + 8, y + 19, 55, 14, cloth, 3);
                        Rect(x + 12, y + 22, 46, 2, 0xf3d7ab, 72);
                        for (int fold = 0; fold < 3; fold++)
                        {
                            int offset = 19 + 10 * fold + 2 * level;
                            Line(x + offset, y + 25, x + offset - 6, y + 31, Tint(cloth, -22));
                        }
                        Plate(x + 1, y + 35, 92, 7, Iron);
                        int curtain = (bay * 3 + level) % 7 == 1 ? 35 : 12;
                        for (int i = 0; i < curtain; i++)
                        {
                            int h = 28 + (i % 3);
                            Rect(x + 4 + i, y, 1, h, Tint(0x73684e, 6 * (i % 7) - 17));
                        }
                        Rect(x + 3, y + 15, curtain + 3, 3, 0x3e392e);
                    }
                    Tube(x - 2, 25, 7, 121, Nickel, true);
                    Tube(x + 90, 25, 6, 121, Iron, true);
                    Plate(x + 9, 128, 49, 17, 0x646353);
                    Rect(x + 27, 131, 12, 3, Ink);
                    Rect(x + 23, 135, 8, 8, Brass);
                    if (bay % 2 == 0)
                    {
                        Tube(x + 61, 130, 7, 13, Iron, true);
                        Rect(x + 60, 140, 16, 5, Ink);
                        Tube(x + 71, 130, 7, 13, Iron, true);
                        Rect(x + 71, 140, 15, 5, Ink);
                    }
                }
                // In the sleeping row the ladder straddles the upright between
                // bays, clearing the heads and pillows in both berths.
                for (int i = 0; i < bays; i++)
                {
                    int x = (domestic ? 115 : 103) + i * 96;
                    for (int y = 68; y < 120; y += 14)
                        Tube(x + 4, y, domestic ? 10 : 14, 5, Nickel);
                    Tube(x, 64, 5, 61, Nickel, true);
                    if (domestic)
                        Tube(x + 14, 64, 5, 61, Nickel, true);
                }

                int locker = Width - 60;
                Plate(locker, 50, 39, 97, 0x626d65, 4);
                Louvers(locker + 7, 62, 24, 4);
                Rect(locker + 28, 97, 5, 18, Ink);
                Rect(locker + 29, 98, 2, 14, Nickel);
                Plate(locker - 3, 45, 44, 8, Enamel, 2);
                Ellipse(locker + 17, 39, 15, 9, 0x7d6851);
                Rect(locker + 3, 39, 27, 4, 0x443d33);
                Light(114, 43, 126, 72, WorkLight, 29);
                if (bays > 1)
                    Light(319, 42, 119, 62, WorkLight, 28);
            }
        }
    }
}
