using System;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        private sealed partial class Art
        {
            // Moving needles live on a second layer over these engraved faces.
            private void DialFace(int x, int y, int radius)
            {
                Disc(x, y, radius + 4, Ink);
                Disc(x, y - 1, radius + 2, Nickel);
                Disc(x, y, radius, Ink);
                Disc(x, y, radius - 2, _powered ? Cream : 0x8c8065);
                for (int i = -10; i <= 10; i++)
                {
                    double a = i * .19;
                    int r = radius - 3, length = i % 2 == 0 ? 5 : 2;
                    Line(x + (int)(Math.Sin(a) * r), y - (int)(Math.Cos(a) * r),
                        x + (int)(Math.Sin(a) * (r - length)), y - (int)(Math.Cos(a) * (r - length)),
                        i > 7 ? Oxide : Ink);
                }
            }

            internal void TurretWell()
            {
                ConvoyBay();
                // Reserve pixels 74..166 for the actual roof hatch and ladder.
                // Left is a bearing repeater, right the crew locker and harness.
                Tube(26, 13, 9, 121, Copper, true);
                Tube(43, 13, 11, 124, Iron, true);
                MotorCase(17, 26, 56, 103, Slate);
                DialFace(TurretCard.x, TurretCard.y, 23);
                SwitchBank(25, 86, 3);
                Lamp(25, 111, 16, Mint);
                Lamp(49, 111, 13, WorkLight);
                Plate(15, 126, 58, 18, Enamel);
                Louvers(24, 130, 39, 3);
                Cable(191, 14, 215, 30, 11, Brass, 5);
                MotorCase(169, 31, 52, 112, Enamel);
                Plate(173, 41, 44, 66, Ink, 4);
                Ellipse(195, 59, 15, 12, 0x967140);
                Ellipse(194, 57, 14, 9, Brass);
                Rect(187, 51, 9, 2, Cream);
                Plate(176, 60, 38, 6, Nickel, 1);
                Line(181, 75, 208, 98, 0xbc8253, 5);
                Line(208, 75, 181, 98, 0xbc8253, 5);
                Plate(189, 82, 12, 11, Brass);
                Rect(192, 85, 6, 5, Iron);
                Louvers(178, 113, 35, 4);
                Lamp(174, 25, 40, WorkLight);
                Light(193, 37, 46, 61, WorkLight, 74);
                for (int i = 0; i < 2; i++)
                {
                    int x = i == 0 ? 56 : 168;
                    Plate(x, 12, 16, 11, Iron, 1);
                    Plate(x, 136, 16, 11, Iron, 1);
                    Bolt(x + 7, 17);
                    Bolt(x + 7, 141);
                }
            }

            // A mechanical fire director reads a profiled cam. Paired relay
            // stacks and an armoured conduit connect it to the remote mount.
            internal void Director()
            {
                ConvoyBay();
                Tube(108, 12, 24, 44, Iron, true);
                for (int i = 0; i < 4; i++) Plate(104, 13 + 6 * i, 32, 5, Nickel, 1);
                Cable(48, 14, 149, 24, 13, Copper, 5);
                Cable(193, 12, 210, 62, 33, Brass, 4);
                MotorCase(22, 38, 192, 101, Slate);
                Plate(15, 134, 209, 12, Iron);
                Plate(33, 45, 98, 70, Iron);
                Disc(DirectorCam.x, DirectorCam.y, 34, Ink);
                Tube(37, 51, 8, 63, Nickel, true);
                Tube(120, 55, 6, 56, Copper, true);
                for (int i = 0; i < 3; i++)
                {
                    int x = 138 + 21 * i;
                    Plate(x, 49, 19, 62, 0x393e3b);
                    Tube(x + 6, 57, 8, 44, Brass, true);
                    for (int j = 0; j < 2; j++)
                    {
                        int y = 55 + j * 27;
                        for (int k = 0; k < 5; k++) Tube(x + 3, y + k * 3, 14, 4, Copper);
                        Plate(x + 2, y + 15, 16, 5, Nickel, 1);
                        Lamp(x + 6, y + 21, 6, j == 0 ? WorkLight : Mint);
                    }
                }
                Plate(34, 116, 94, 14, Ink);
                for (int i = 0; i < 29; i++)
                    Rect(38 + i * 3, 119, 1, i % 4 == 0 ? 8 : 4, Cream);
                Rect(68, 118, 3, 11, Oxide);
                SwitchBank(135, 115, 6);
                Light(119, 41, 83, 72, WorkLight, 52);
            }

            // Two rows of ceramic cells. Red and copper bus bars terminate
            // above the double knife switch. The small fan cools the cabinet.
            internal void ReserveCells()
            {
                ConvoyBay();
                Tube(37, 14, 11, 94, Copper, true);
                Tube(62, 15, 9, 90, Iron, true);
                MotorCase(21, 25, 197, 118, Slate);
                MotorCase(35, 30, 104, 32, Iron);
                Meter(54, 46, 12);
                Meter(83, 46, 12);
                for (int i = 0; i < 2; i++)
                {
                    int x = 105 + i * 16;
                    Tube(x, 34, 7, 24, Cream, true);
                    Line(x + 3, 53, x + 7, 37, Brass, 4);
                    Disc(x + 7, 36, 4, Oxide);
                    Bolt(x + 3, 54);
                }
                Disc(Extractor.x, Extractor.y, 28, Nickel);
                Disc(Extractor.x, Extractor.y, 25, Ink);
                for (int row = 0; row < 2; row++)
                {
                    int top = 74 + row * 34;
                    Plate(27, top - 8, 183, 33, Iron);
                    for (int i = 0; i < 6; i++)
                    {
                        int x = 32 + 29 * i;
                        Plate(x, top, 26, 21, 0x9ca893, 3);
                        Rect(x + 4, top + 5, 17, 11, 0x485754);
                        Rect(x + 5, top + 6, 2, 9, 0x91aa91);
                        for (int k = 0; k < 2; k++)
                            Tube(x + 5 + k * 12, top - 5, 6, 7, k == 0 ? Oxide : Nickel, true);
                        Rect(x + 12, top + 8, 2, 6, Cream);
                        Rect(x + 10, top + 10, 6, 2, Cream);
                    }
                    Tube(31, top - 7, 177, 5, row == 0 ? Oxide : Copper);
                }
                Lamp(109, 135, 21, Mint);
                Light(122, 94, 106, 57, Mint, 46);
            }

            internal void FoamPump()
            {
                ConvoyBay();
                Tube(28, 17, 8, 120, Oxide, true);
                Tube(31, 19, 178, 9, Nickel);
                Tube(196, 16, 11, 122, Oxide, true);
                Tube(103, 27, 8, 53, Copper, true);
                Tube(74, 38, 112, 7, Oxide);
                Plate(22, 134, 195, 12, Iron);
                // Pressurised foam tank, paired bands and a sight glass.
                Ellipse(54, 70, 30, 22, Oxide);
                Tube(24, 66, 61, 65, Oxide, true);
                Plate(20, 82, 69, 10, Cream);
                Plate(20, 115, 69, 10, Cream);
                Plate(48, 80, 14, 47, Iron);
                Rect(52, 85, 6, 37, Ink);
                Rect(53, 95, 4, 25, 0xa2c8a9);
                DialFace(Pressure.x, Pressure.y, 19);
                Tube(80, 120, 97, 14, Nickel);
                // Coiled canvas hose on its cradle. The nozzle is clipped
                // vertically to the right, with a red shut-off lever.
                MotorCase(91, 61, 90, 75, Iron);
                Disc(139, 85, 46, Ink);
                Disc(139, 85, 44, Oxide);
                Disc(139, 85, 40, Ink);
                for (int r = 37; r >= 12; r -= 6)
                {
                    Disc(139, 85, r, 0xd7bc87);
                    Disc(139, 85, r - 2, 0x9b6b47);
                    Disc(139, 85, r - 4, Ink);
                }
                Bearing(139, 85, 10);
                Tube(185, 66, 15, 57, Brass, true);
                Tube(189, 46, 8, 24, Nickel, true);
                Plate(183, 60, 20, 10, Iron);
                Line(196, 91, 214, 75, Ink, 6);
                Line(196, 91, 214, 75, Oxide, 4);
                Bolt(196, 91);
                Plate(182, 111, 24, 10, Nickel);
                Lamp(119, 31, 43, WorkLight);
                Light(138, 50, 67, 45, WorkLight, 66);
            }
        }
    }
}
