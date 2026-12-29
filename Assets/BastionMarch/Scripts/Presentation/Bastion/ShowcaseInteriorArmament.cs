namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        private sealed partial class Art
        {
            // Centreline at 1.48 above the deck. Both rooms use the same suspended
            // profile so the feed remains legible above the closed personnel door.
            private void FeedRail(int x, int length)
            {
                Rect(x, 37, length, 11, Ink);
                Rect(x, 38, length, 2, Nickel);
                Rect(x, 41, length, 4, Iron);
                Rect(x, 45, length, 1, Copper);
                for (int i = x + 7; i < x + length - 3; i += 14)
                {
                    Disc(i, 42, 3, Ink);
                    Disc(i, 42, 2, i % 3 == 0 ? Brass : Nickel);
                    Dot(i, 41, Cream);
                }
            }

            private void Round(int x, int baseY, int radius, int length)
            {
                int y = baseY - length;
                for (int i = 0; i < radius * 2; i++)
                {
                    int r = i / 2;
                    Rect(x - r, y + i, 2 * r + 1, 1, Ink);
                    if (r > 0)
                    {
                        Rect(x - r + 1, y + i, r * 2 - 1, 1, 0x98a290);
                        Dot(x - r + 1, y + i, Cream);
                    }
                }
                Tube(x - radius, y + radius * 2, 2 * radius + 1, length - 2 * radius, Brass, true);
                Rect(x - radius, y + radius * 2 + 1, 2 * radius + 1, 2, Copper);
                Rect(x - radius, baseY - 5, 2 * radius + 1, 2, 0x6b4c29);
                Rect(x - radius, baseY - 1, 2 * radius + 1, 1, Cream);
            }

            internal void OrdnanceRack(bool loaded)
            {
                // A reserve crate is visible in the rear bay. The yellow hoist
                // moves the front tray. The ladder column is kept clear at x=360.
                Light(112, 16, 105, 113, WorkLight, 94);
                Light(254, 15, 113, 127, 0xffab5c, 134);
                Light(423, 16, 74, 106, WorkLight, 82);
                Pool(187, 138, 190, 33, Ink, 222);
                Pool(429, 135, 60, 35, Ink, 187);
                Cable(19, 16, 114, 19, 28, Iron, 4);
                Cable(109, 20, 282, 20, 17, 0x9d6948);
                Tube(102, 14, 8, 41, Nickel, true);
                Tube(294, 14, 8, 42, Nickel, true);
                FeedRail(84, 396);

                // The smaller rear cassette sits behind the near hoist.
                Plate(20, 58, 103, 86, Iron, 4);
                Rect(26, 63, 91, 74, Ink);
                for (int i = 0; i < 8; i++)
                    Round(33 + 11 * i, 126, 5, 48);
                Rect(26, 63, 91, 74, 0x221f27, 86);
                Plate(24, 102, 95, 10, Enamel, 2);
                Plate(24, 127, 95, 12, Enamel, 2);
                for (int y = 65; y < 144; y += 24)
                {
                    Bolt(24, y);
                    Bolt(118, y);
                }
                Chevrons(43, 55, 5);

                // Eight-round cassette and lift points. Removing all eight
                // exposes the unlit, empty slots under the same clamps.
                Plate(128, 62, 188, 78, 0x31383a, 6);
                for (int i = 0; i < 8; i++)
                {
                    int x = 150 + 20 * i;
                    Rect(x - 9, 70, 18, 60, Ink);
                    if (!loaded)
                        Round(x, 127, 8, 56);
                    else
                    {
                        Rect(x - 7, 75, 2, 44, Iron);
                        Rect(x + 5, 75, 2, 44, Iron);
                    }
                    Plate(x - 9, 104, 18, 7, Enamel, 2);
                    Rect(x - 6, 105, 11, 1, Nickel);
                }
                Plate(128, 124, 188, 15, Enamel, 3);
                Plate(138, 136, 166, 12, Iron, 2);
                Chevrons(191, 127, 6);
                for (int x = 134; x <= 310; x += 176)
                {
                    Plate(x - 5, 57, 11, 75, 0xb68243, 3);
                    Bolt(x, 65);
                    Bolt(x, 122);
                    Bolt(x, 128);
                    Tube(x - 2, 46, 5, 15, Nickel, true);
                }

                Plate(121, 30, 200, 21, 0x94532d, 4);
                Plate(145, 34, 154, 12, Brass, 1);
                Rect(151, 39, 141, 2, 0x6e3d29);
                for (int x = 133; x <= 309; x += 176)
                {
                    Disc(x, 40, 9, Ink);
                    Disc(x, 40, 6, Nickel);
                    Bolt(x, 40);
                }
                Lamp(209, 34, 25, WorkLight);
                Light(214, 64, 106, 57, WorkLight, 65);

                // Feed receiver on the far side of the ladder.
                Tube(425, 13, 12, 129, Iron, true);
                MotorCase(402, 25, 55, 36, Enamel);
                Louvers(411, 34, 19, 4);
                Lamp(436, 40, 11, Mint);
                Cable(447, 60, 409, 94, 6, 0x8e674b, 5);
                Cable(416, 60, 435, 91, -4, Nickel, 4);
                Plate(397, 79, 56, 61, 0x606560, 5);
                Plate(401, 84, 48, 29, Iron, 2);
                Meter(414, 98, 9);
                Lamp(430, 92, 12, WorkLight);
                Lamp(430, 102, 7, Mint);
                Louvers(406, 119, 36, 3);
                Rect(402, 140, 45, 8, Ink);
            }

            internal void Gun(bool loaded)
            {
                Light(130, 12, 100, 91, 0xffb762, 131);
                Pool(150, 131, 109, 49, Ink, 236);
                Cable(12, 17, 84, 26, 10, Brass);
                Cable(143, 17, 229, 27, 16, 0xa1845a, 5);
                FeedRail(0, 105);
                Plate(66, 27, 50, 25, 0x9c5d34, 3);
                Chevrons(75, 30, 3);
                Lamp(78, 43, 23, WorkLight);
                Tube(74, 52, 33, 32, Iron, true);

                // Split carriage feet and diagonal recoil jack.
                Plate(67, 134, 154, 14, Iron);
                Plate(127, 129, 86, 11, Enamel);
                Line(142, 131, 175, 96, Ink, 14);
                Line(142, 131, 175, 96, Nickel, 9);
                Line(142, 127, 172, 95, Cream, 2);
                Line(170, 104, 201, 130, Ink, 17);
                Line(171, 104, 201, 130, Enamel, 13);
                Line(176, 103, 205, 127, Nickel, 2);
                Bolt(145, 132);
                Bolt(201, 130);

                // The bright band is the breech lock. The short steel stub on
                // the right is centred on the physical launch socket at y=1.
                Tube(181, 66, 59, 29, 0x777e7a);
                Tube(212, 60, 14, 41, Enamel);
                Tube(232, 63, 8, 35, Iron);
                Tube(125, 45, 92, 12, Iron);
                Tube(169, 46, 35, 10, Nickel);
                Tube(203, 42, 10, 23, Enamel);
                MotorCase(96, 51, 101, 57, Enamel);
                Tube(188, 51, 14, 56, 0x868878);
                Tube(122, 59, 70, 33, Iron);
                Plate(131, 58, 50, 13, Nickel, 3);
                Rect(138, 63, 30, 3, Iron);
                Tube(102, 49, 26, 58, Brass);
                for (int y = 59; y < 101; y += 8)
                    Rect(107, y, 16, 2, 0x5a402c);
                Plate(75, 62, 28, 33, Iron, 4);
                Plate(79, 68, 23, 19, Nickel, 3);
                Rect(71, 72, 15, 10, Ink);
                Rect(74, 73, 12, 3, Copper);

                Disc(163, 98, 23, Ink);
                Disc(163, 97, 21, Nickel);
                Disc(163, 99, 20, Enamel);
                Disc(163, 98, 14, Iron);
                Disc(163, 98, 10, Ink);
                Disc(163, 98, 7, Brass);
                Bolt(163, 98);
                Bolt(145, 98);
                Bolt(181, 98);
                Bolt(163, 80);
                Bolt(163, 115);
                Cable(193, 104, 220, 92, 22, Copper, 5);

                // The foreground service magazine is filled by the feed action.
                Plate(61, 98, 80, 46, 0x474e49, 6);
                Rect(68, 102, 65, 34, Ink);
                for (int i = 0; i < 8; i++)
                {
                    if (loaded)
                        Round(72 + i * 8, 135, 3, 29);
                    else
                        Rect(75 + i * 8, 106, 1, 25, Iron);
                }
                Plate(65, 120, 71, 7, Iron);
                Chevrons(82, 133, 3);
                Light(136, 51, 96, 72, WorkLight, 50);
            }

            internal void Emitter()
            {
                Light(143, 14, 115, 97, 0xf2dfa0, 93);
                Pool(146, 132, 107, 40, Ink, 202);
                Cable(15, 18, 89, 15, 15, Nickel, 4);
                Cable(88, 14, 189, 30, 22, 0x9e5633, 6);
                Cable(102, 22, 217, 14, 14, Iron, 6);
                Plate(67, 132, 155, 16, Iron);
                MotorCase(125, 97, 88, 38, Enamel);
                Louvers(136, 105, 63, 5);

                // Ceramic collars, heavy copper windings and two cooling lines.
                Tube(94, 66, 146, 29, Nickel);
                Tube(194, 59, 31, 43, Iron);
                Tube(205, 54, 11, 53, Nickel);
                Tube(222, 61, 11, 39, Enamel);
                Tube(98, 37, 102, 9, Copper);
                Tube(184, 37, 13, 38, Copper, true);
                Tube(115, 98, 90, 8, Copper);
                for (int x = 117; x <= 177; x += 20)
                {
                    Tube(x, 52, 18, 56, Copper);
                    Tube(x + 2, 54, 13, 50, 0xcd7950);
                    Tube(x - 2, 48, 5, 64, 0x9b9e8d);
                    Lamp(x + 5, 77, 9, Mint);
                }
                MotorCase(75, 53, 38, 51, 0x788783);
                Meter(94, 76, 11);
                Lamp(85, 91, 18, Mint);
                for (int x = 71; x < 111; x += 20)
                {
                    Cable(x + 2, 100, x + 10, 126, 6, Copper, 5);
                    Tube(x, 106, 13, 38, 0x9f9e89, true);
                    for (int i = 0; i < 4; i++)
                        Plate(x - 2, 110 + i * 7, 17, 5, Nickel, 1);
                }
                Light(154, 79, 72, 39, Mint, 46);
            }
        }
    }
}
