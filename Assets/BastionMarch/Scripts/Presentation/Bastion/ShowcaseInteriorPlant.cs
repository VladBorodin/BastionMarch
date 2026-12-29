using System;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        private sealed partial class Art
        {
            internal const int WheelX = 106, WheelY = 87, FanX = 119, FanY = 80;

            private void Flywheel(int x, int y, int r, int color, int spokes, bool bearing = true)
            {
                Disc(x, y, r + 2, Ink);
                Disc(x, y - 1, r, Nickel);
                Disc(x, y + 1, r - 1, color);
                Disc(x, y, r - 4, Tint(color, -32));
                Disc(x, y + 1, r - 7, Ink);
                for (int i = 0; i < spokes; i++)
                {
                    double a = i * 2 * Math.PI / spokes;
                    int dx = (int)Math.Round((r - 5) * Math.Cos(a));
                    int dy = (int)Math.Round((r - 5) * Math.Sin(a));
                    Line(x, y, x + dx, y + dy, Tint(color, -34), r / 5 + 2);
                    Line(x, y - 1, x + dx, y + dy - 1, color, r / 5);
                    Line(x + dx / 3, y + dy / 3 - 1, x + dx, y + dy - 1, Tint(color, 47), 2);
                    Bolt(x + dx, y + dy);
                }
                if (bearing)
                    Bearing(x, y, r / 3);
            }

            private void Bearing(int x, int y, int inner)
            {
                Disc(x, y, inner + 2, Ink);
                Disc(x, y - 1, inner + 1, Nickel);
                Disc(x, y, inner, Enamel);
                Disc(x, y, inner / 2 + 1, Ink);
                Disc(x, y, inner / 2 - 1, Brass);
                Bolt(x, y);
            }

            internal void Generator()
            {
                // Pipework and service cabinets sit on either side of the
                // inter-deck ladder. The large ochre flywheel reads from afar.
                Light(112, 14, 131, 120, WorkLight, 120);
                Light(253, 14, 95, 116, WorkLight, 93);
                Light(421, 14, 68, 109, WorkLight, 88);
                Pool(170, 132, 180, 39, Ink, 236);
                Pool(427, 138, 64, 24, Ink, 216);
                Tube(21, 24, 275, 9, 0x786656);
                Tube(34, 24, 12, 118, Copper, true);
                Tube(57, 14, 14, 121, Nickel, true);
                Tube(87, 13, 9, 63, Copper, true);
                for (int y = 33; y < 130; y += 38)
                {
                    Plate(30, y, 20, 7, Iron);
                    Plate(53, y, 22, 7, Iron);
                }
                Cable(17, 15, 69, 97, 52, Iron, 6);
                Cable(125, 29, 292, 14, 24, 0x915c35, 4);
                Cable(254, 15, 321, 83, 35, Brass);
                Cable(272, 13, 308, 93, 3, 0x838876, 5);
                Cable(405, 21, 462, 13, 24, Iron, 6);

                // Cast motor bed, rubber dampers and twin exhaust pipes.
                Plate(34, 137, 281, 11, 0x5d6863, 3);
                Plate(44, 125, 259, 14, Iron);
                for (int x = 56; x < 298; x += 34)
                {
                    Plate(x, 129, 25, 16, 0x595950);
                    Rect(x + 2, 134, 20, 5, Ink);
                    Bolt(x + 5, 139);
                    Bolt(x + 18, 139);
                }
                Tube(176, 12, 16, 76, Iron, true);
                Tube(217, 12, 16, 76, Iron, true);
                Plate(172, 20, 24, 7, Nickel, 1);
                Plate(213, 20, 24, 7, Nickel, 1);
                Plate(158, 37, 96, 27, Enamel, 5);
                Tube(164, 40, 84, 11, Nickel);
                Bolt(168, 55);
                Bolt(244, 55);

                // Alternator with exposed copper windings and broad green ribs.
                Tube(99, 69, 205, 45, Iron);
                Tube(149, 49, 126, 78, 0x8e532e);
                for (int x = 164; x < 269; x += 5)
                    Tube(x, 51, 4, 74, Copper);
                for (int x = 158; x <= 264; x += 26)
                {
                    Tube(x, 45, 10, 87, Enamel);
                    Rect(x + 1, 50, 1, 50, Cream, 99);
                }
                Plate(171, 75, 96, 24, 0x707c6a, 4);
                Louvers(187, 80, 63, 3);
                Bolt(179, 87);
                Bolt(258, 87);
                Tube(272, 55, 17, 66, Enamel);
                Tube(283, 62, 18, 52, 0x69716b);
                Bolt(292, 79);
                Bolt(292, 101);
                Tube(138, 39, 21, 96, 0x7d867b);
                Plate(74, 44, 84, 92, Enamel, 9);
                Disc(WheelX, WheelY, 51, Ink);
                Meter(46, 75, 10);
                Chevrons(187, 136, 5);
                Light(132, 49, 113, 90, 0xffc777, 45);

                // Dedicated operator's desk, with analog needles and pilot lights.
                Tube(422, 13, 8, 77, Iron, true);
                Tube(435, 16, 9, 77, Copper, true);
                Cable(454, 19, 408, 85, 44, Copper, 5);
                MotorCase(402, 46, 55, 75, Enamel);
                Plate(398, 141, 61, 7, Iron, 1);
                Plate(414, 116, 28, 27, 0x575e59, 1);
                Louvers(418, 123, 19, 3);
                Plate(406, 55, 47, 42, Iron);
                Meter(419, 68, 10);
                Meter(440, 68, 10);
                Lamp(412, 84, 14, Mint);
                Lamp(433, 84, 13, WorkLight);
                Plate(395, 96, 66, 20, 0x948d77, 3);
                Rect(400, 100, 54, 10, Iron);
                for (int i = 0; i < 6; i++)
                {
                    int x = 404 + 9 * i;
                    Line(x, 107, x + (i % 3 == 0 ? 2 : -1), 102, Ink, 3);
                    Dot(x, 102, Cream);
                }
                Light(430, 80, 43, 42, Mint, 46);
            }

            internal void Transmission()
            {
                Light(127, 14, 119, 105, WorkLight, 95);
                Pool(122, 136, 121, 34, Ink, 217);
                Cable(20, 13, 115, 32, 21, Nickel, 6);
                Tube(47, 14, 15, 71, Iron, true);
                Tube(25, 18, 15, 112, Copper, true);
                Plate(22, 35, 44, 8, Iron);
                Tube(159, 16, 12, 58, Iron, true);
                Cable(176, 25, 227, 33, 54, Copper, 5);
                Cable(179, 19, 218, 29, 42, Iron, 5);
                Tube(105, 99, 30, 50, Nickel, true);
                Plate(29, 126, 177, 14, Enamel, 3);
                Plate(83, 130, 75, 18, Iron, 3);
                Tube(49, 79, 144, 43, Enamel);
                Tube(44, 74, 20, 55, Iron);
                MotorCase(56, 61, 131, 63, 0x6a7260);

                // Bank of cylinder heads above the final drive.
                for (int i = 0; i < 4; i++)
                {
                    int x = 69 + i * 28;
                    Tube(x, 42, 18, 41, 0x917156, true);
                    Plate(x - 2, 35, 22, 15, 0x737e6d, 3);
                    for (int n = 0; n < 6; n++)
                        Rect(x - 1, 54 + n * 4, 20, 2, Iron);
                    Bolt(x + 5, 41);
                }
                Tube(58, 26, 126, 9, Nickel);
                Tube(74, 79, 94, 8, Copper);
                Flywheel(120, 110, 30, 0x868474, 6);
                Flywheel(172, 103, 20, 0xb77b48, 5);
                Plate(36, 83, 51, 45, 0x616d5f);
                Meter(51, 97, 10);
                Lamp(65, 94, 14, WorkLight);
                Louvers(43, 110, 34, 3);
                Chevrons(99, 138, 4);
            }

            internal void Ventilation()
            {
                Light(127, 14, 112, 124, 0xf3d7a4, 105);
                Pool(122, 130, 120, 43, Ink, 194);
                Tube(16, 37, 208, 55, 0x737666);
                Tube(30, 28, 12, 74, Iron);
                Tube(192, 28, 12, 74, Iron);
                MotorCase(57, 20, 124, 120, Enamel);
                Plate(62, 137, 114, 11, Iron, 2);
                Disc(FanX, FanY, 55, Ink);
                Disc(FanX, FanY - 1, 53, Nickel);
                Disc(FanX, FanY, 50, Iron);
                Disc(FanX, FanY, 46, Ink);
                Cable(182, 38, 218, 105, 3, Copper, 4);
                Plate(186, 98, 36, 30, Enamel);
                Lamp(194, 104, 17, Mint);
                Louvers(193, 113, 20, 2);
            }

            internal void WheelRotor(int x, int y)
            {
                Flywheel(x, y, 48, 0xd7893d, 9, false);
                // A fixed mark on one spoke breaks the apparent ninefold symmetry.
                Rect(x + 24, y - 5, 5, 8, Cream);
                Rect(x + 31, y - 5, 2, 8, Cream);
            }

            internal void WheelGuard(int x, int y)
            {
                Bearing(x, y, 16);
                // The mounting saddle and reflected lamp light stay fixed in space.
                Line(x - 30, y + 46, x - 13, y + 11, Ink, 6);
                Line(x - 30, y + 46, x - 13, y + 11, Enamel, 3);
                Line(x + 30, y + 46, x + 13, y + 11, Ink, 6);
                Line(x + 30, y + 46, x + 13, y + 11, Enamel, 3);
                Bolt(x - 30, y + 46);
                Bolt(x + 30, y + 46);
                Pool(x - 8, y - 30, 43, 26, Cream, 33);
            }

            internal void FanRotor(int cx, int cy)
            {
                // Swept fan blades leave continuous negative space between tips.
                for (int i = 0; i < 6; i++)
                for (int r = 11; r < 43; r++)
                {
                    double angle = i * Math.PI / 3 + 0.012 * r;
                    int x = cx + (int)Math.Round(Math.Cos(angle) * r);
                    int y = cy + (int)Math.Round(Math.Sin(angle) * r);
                    int width = Math.Min(8, r / 4);
                    Line(x, y, x - (int)(Math.Sin(angle) * width * 2),
                        y + (int)(Math.Cos(angle) * width * 2), Tint(Nickel, r - 22), 2);
                    Dot(x, y, Cream);
                }
            }

            internal void FanGuard(int cx, int cy)
            {
                Disc(cx, cy, 15, Iron);
                Disc(cx, cy - 1, 11, Nickel);
                Disc(cx, cy, 9, 0x805a35);
                Bolt(cx, cy);
                for (int x = -30; x <= 30; x += 12)
                {
                    int h = (int)Math.Sqrt(46 * 46 - x * x);
                    Rect(cx - 1 + x, cy - h, 2, 2 * h, Ink, 175);
                    Rect(cx - 1 + x, cy - h, 1, 2 * h, Nickel, 140);
                }
            }
        }
    }
}
