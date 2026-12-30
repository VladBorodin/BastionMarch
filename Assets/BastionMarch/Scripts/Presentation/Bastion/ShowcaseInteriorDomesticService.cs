namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        private sealed partial class Art
        {
            private const int Porcelain = 0xc3d1bf;

            private void Washroom(bool damaged)
            {
                // Sealed tiles and exposed hot and cold pipes.
                Plate(20, 33, 200, 104, Teal);
                for (int j = 0; j < 8; j++)
                for (int i = 0; i < 16; i++)
                {
                    int x = 24 + i * 12, y = 37 + j * 12;
                    int colour = j == 4 ? Teal : j < 4 ? 0x889c90 : 0x647e74;
                    Rect(x, y, 11, 11, Tint(colour, i * j % 13 - 6));
                    Rect(x, y, 11, 1, Cream, 85);
                }
                Tube(16, 20, 8, damaged ? 53 : 118, Copper, true);
                Tube(17, 19, 186, 8, Copper);
                Tube(213, 20, 8, 102, Nickel, true);
                Tube(182, 18, 38, 9, Nickel);
                Light(108, 38, 129, 115, Mint, 46);
                Basin(damaged);
                Shower();
                // Covered head and a pair of dry towels.
                Tube(205, 87, 8, 35, Nickel, true);
                Plate(200, 93, 19, 24, Porcelain);
                Rect(201, 97, 8, 3, Nickel);
                Plate(180, 129, 23, 17, Porcelain, 4);
                Ellipse(191, 122, 18, 12, Porcelain);
                Tube(171, 114, 38, 7, Pine);
                Tube(167, 47, 49, 6, Nickel);
                Towel(174, 47, 15, 51, Canvas);
                Towel(190, 47, 18, 44, Teal);
            }

            private void Basin(bool damaged)
            {
                // Rolled mirror rim, diagonal reflections and foot-operated sink.
                Plate(31, 40, 56, 49, Nickel, 6);
                Plate(35, 44, 48, 41, 0x75918e, 5);
                Line(43, 74, 66, 51, 0xb5c4ba, 4);
                Line(46, 79, 74, 51, Porcelain, 2);
                Line(63, 76, 77, 62, 0xa5bcaf, 2);
                Lamp(40, 34, 39, Mint);
                Light(59, 52, 48, 49, Mint, 74);
                Tube(47, 116, 10, 23, Nickel, true);
                Tube(50, 133, 22, 7, Nickel);
                Tube(66, 134, 7, 11, Nickel, true);
                Plate(62, 142, 17, 5, Iron, 1);
                Tube(52, 95, 6, 18, Nickel, true);
                Tube(53, 94, 21, 6, Nickel);
                Tube(70, 96, 5, 6, Nickel, true);
                for (int i = 0; i < 2; i++)
                {
                    Disc(38 + i * 20, 105, 5, Ink);
                    Disc(38 + i * 20, 105, 4, i == 0 ? Copper : Teal);
                    Dot(38 + i * 20, 103, Cream);
                }
                Plate(33, 111, 48, 12, Porcelain, 5);
                Tube(29, 109, 57, 7, Porcelain);
                if (!damaged) return;

                Fracture(55, 62);
                Line(18, 69, 22, 91, Ink, 9);
                Line(17, 69, 21, 91, Copper, 5);
                Tube(16, 97, 8, 42, Copper, true);
                Line(20, 98, 36, 112, Ink, 9);
                Line(20, 98, 36, 112, Copper, 5);
                Pool(51, 144, 43, 6, 0x597c81, 226);
                Rect(43, 142, 18, 1, Porcelain);
                Rect(66, 145, 12, 1, Nickel);
            }

            private void Shower()
            {
                Pool(129, 95, 49, 80, Ink, 155);
                Tube(98, 45, 7, 86, Copper, true);
                Tube(99, 43, 28, 6, Copper);
                Tube(121, 44, 7, 14, Nickel, true);
                Ellipse(124, 58, 12, 7, Nickel);
                Tube(109, 58, 30, 6, Iron);
                for (int i = 0; i < 8; i++)
                    Dot(112 + 3 * i, 62, Porcelain);
                Disc(102, 102, 8, Ink);
                Disc(102, 102, 6, Copper);
                Bolt(102, 102);
                Plate(88, 132, 82, 13, Porcelain, 4);
                Plate(94, 135, 70, 7, Teal);

                // Drawn-back canvas on brass curtain rings.
                Tube(88, 32, 83, 6, Nickel);
                for (int i = 0; i < 5; i++)
                {
                    int x = 135 + i * 6;
                    Tube(x + 1, 33, 5, 12, Brass, true);
                    Tube(x, 41, 8, 81 + i % 3 * 2, Teal, true);
                    Rect(x + 1, 110, 6, 4, Porcelain, 173);
                }
                Tube(161, 31, 7, 111, Nickel, true);
            }

            private void Towel(int x, int y, int w, int h, int c)
            {
                Plate(x, y, w, h, c);
                Rect(x + 2, y + h - 9, w - 4, 3, Cream, 170);
                Rect(x + 2, y + h - 5, w - 4, 1, Cream);
                Rect(x + w / 3, y + 2, 2, h - 5, Ink, 51);
                Rect(x + w - 6, y + 1, 2, h - 3, Cream, 67);
            }

            private void Laundry(bool damaged)
            {
                // Boiler and pressure gauge behind a belt-driven drum.
                Tube(24, 27, 38, 70, Copper, true);
                Ellipse(43, 30, 18, 8, Copper);
                Tube(21, 33, 44, 7, Iron);
                Tube(23, 55, 40, 6, Nickel);
                Tube(42, 16, 8, 15, Nickel, true);
                Tube(44, 16, 45, 7, Nickel);
                Tube(83, 17, 7, 61, Nickel, true);
                Tube(61, 43, 27, 8, Copper);
                Meter(77, 45, 13);
                MotorCase(15, 70, 91, 77, Enamel);
                Plate(75, 79, 24, 58, 0x4d564c);
                Lamp(82, 85, 10, damaged ? 0xf17445 : Mint);
                Disc(87, 100, 8, Ink);
                Disc(87, 100, 6, Canvas);
                Line(87, 100, 91, 96, Ink, 2);
                Louvers(80, 112, 14, 5);
                Drum(damaged);

                Clothesline();
                // Folding counter. The clear gap to its left fits a standing figure.
                Pool(188, 130, 48, 25, Ink, 188);
                for (int i = 0; i < 2; i++)
                    Tube(154 + 52 * i, 115, 8, 31, Iron, true);
                Plate(150, 107, 67, 10, Wood);
                Plate(165, 121, 37, 23, 0x97744f);
                for (int i = 0; i < 5; i++)
                    Rect(169, 124 + i * 4, 29, 1, Iron);
                Rect(178, 124, 11, 5, Ink);
                for (int i = 0; i < 3; i++)
                {
                    int y = 100 - i * 7;
                    Plate(154 + i, y, 35, 8, i % 2 == 0 ? Porcelain : Teal, 3);
                    Rect(178, y + 1, 3, 5, Copper);
                }
                Tube(194, 89, 15, 18, Canvas, true);
                Plate(193, 86, 17, 6, Wood);
                Rect(195, 97, 13, 4, Teal);
            }

            private void Drum(bool damaged)
            {
                Disc(45, 110, 30, Ink);
                Disc(45, 109, 28, Nickel);
                Disc(45, 110, 25, Iron);
                Disc(45, 110, 22, Ink);
                Disc(45, 110, 20, 0x284344);
                Ellipse(45, 119, 15, 8, Teal);
                Ellipse(36, 115, 9, 6, 0x727866);
                Ellipse(51, 114, 11, 7, 0x82755a);
                Line(30, 106, 40, 96, Porcelain, 3);
                Line(32, 111, 47, 96, 0x8db6b4, 2);
                Plate(68, 98, 8, 24, Brass);
                Tube(14, 101, 9, 17, Iron, true);
                Light(48, 96, 43, 45, Mint, 25);
                if (!damaged) return;

                Fracture(47, 106);
                Line(63, 117, 78, 134, Ink, 7);
                Line(64, 117, 79, 134, Brass, 4);
                Cable(25, 106, 57, 110, 26, Copper);
            }

            private void Clothesline()
            {
                Pool(164, 52, 89, 49, Ink, 157);
                Cable(99, 22, 224, 22, 12, Nickel);
                Bolt(99, 22);
                Bolt(224, 22);
                Towel(105, 26, 19, 40, Teal);
                Towel(181, 32, 20, 40, Canvas);
                // Open-collared fatigue shirt, cuff patches and wooden pegs.
                Line(141, 38, 130, 59, Ink, 11);
                Line(141, 38, 130, 58, 0x785337, 9);
                Line(166, 38, 176, 59, Ink, 11);
                Line(166, 38, 176, 58, 0x785337, 9);
                Plate(138, 32, 32, 38, Wood, 3);
                Line(146, 33, 154, 43, Canvas, 3);
                Line(161, 33, 154, 43, Canvas, 3);
                Rect(153, 43, 2, 25, Ink, 118);
                Rect(159, 47, 8, 7, 0x724329);
                Rect(159, 46, 8, 2, Brass);
                for (int i = 0; i < 6; i++)
                {
                    int x = 107 + 36 * (i / 2) + 15 * (i % 2);
                    Plate(x, i < 2 ? 23 : 29, 5, 10, Brass, 1);
                }
                Plate(168, 71, 48, 7, Pine);
                Lamp(174, 78, 35, WorkLight);
                Light(188, 91, 42, 37, WorkLight, 91);
            }
        }
    }
}
