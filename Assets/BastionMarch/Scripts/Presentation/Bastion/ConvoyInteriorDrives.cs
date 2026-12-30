using System;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        private sealed partial class Art
        {
            private const int Slate = 0x536866;
            private const int Oxide = 0xa14a32;

            private void ConvoyBay()
            {
                Pool(Width / 2, 134, Width / 2, 32, Ink, 218);
                for (int x = 120; x < Width; x += 240)
                    Light(x, 14, 122, 103, WorkLight, 109);
            }

            // Input coupling, a cut-away differential and two articulated
            // half-shafts. The three top reservoirs feed the air brakes.
            internal void Differential()
            {
                ConvoyBay();
                Tube(54, 18, 8, 118, Copper, true);
                Tube(103, 14, 14, 116, Iron, true);
                Cable(17, 15, 140, 21, 21, Brass, 4);
                Cable(196, 16, 222, 119, 41, Nickel, 6);
                for (int i = 0; i < 3; i++)
                {
                    int x = 28 + i * 62;
                    Ellipse(x + 5, 33, 11, 12, Iron);
                    Ellipse(x + 43, 33, 11, 12, Iron);
                    Tube(x + 2, 21, 44, 25, i == 2 ? Oxide : Slate);
                    for (int j = 0; j < 2; j++) Plate(x + 7 + j * 25, 19, 7, 29, Nickel, 1);
                    Tube(x + 18, 45, 10, 11, Brass, true);
                }
                Tube(21, 51, 194, 8, Copper);
                Plate(15, 134, 207, 11, Enamel);
                for (int side = -1; side <= 1; side += 2)
                {
                    int x = Axle.x + side * 48;
                    Line(Axle.x, 100, x, 136, Ink, 18);
                    Line(Axle.x, 100, x, 136, Nickel, 13);
                    Line(Axle.x, 97, x, 133, Cream, 2);
                    Disc(x, 136, 12, Ink);
                    Bearing(x, 136, 10);
                    Plate(x - 15, 142, 31, 6, Iron, 1);
                }
                Tube(19, 73, 179, 30, Nickel);
                for (int x = 22; x < 42; x += 4) Tube(x, 68, 5, 40, Iron, true);
                for (int x = 134; x < 154; x += 4) Tube(x, 68, 5, 40, Iron, true);
                Disc(Axle.x, Axle.y, 47, Ink);
                Disc(Axle.x, Axle.y, 45, Enamel);
                Disc(Axle.x, Axle.y, 38, Ink);
                for (int i = 0; i < 12; i++)
                {
                    double a = i * Math.PI / 6;
                    Bolt(Axle.x + (int)(42 * Math.Cos(a)), Axle.y + (int)(42 * Math.Sin(a)));
                }
                MotorCase(158, 62, 54, 74, Slate);
                Meter(185, 82, 14);
                Lamp(175, 101, 19, Mint);
                Louvers(167, 112, 36, 4);
                Light(89, 46, 83, 52, WorkLight, 47);
            }

            // Two opposed banks of hydraulic rams with cross-fed pressure lines,
            // flexible hoses, a distributor and graduated travel indicators.
            internal void Hydraulics()
            {
                ConvoyBay();
                Tube(21, 19, 436, 11, Copper);
                Tube(36, 31, 409, 8, Nickel);
                Plate(17, 134, 445, 13, Slate);
                foreach (int x in RamCentres)
                {
                    Cable(x - 28, 17, x + 17, 44, 13, Copper, 5);
                    Cable(x + 18, 37, x + 14, 124, 61, Iron, 6);
                    Plate(x - 31, 29, 62, 111, Iron, 7);
                    Rect(x - 22, 38, 44, 95, Ink);
                    Tube(x - 7, 46, 15, 80, Nickel, true);
                    Rect(x - 4, 53, 2, 63, Cream, 226);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Tube(x - 2 + side * 32, 58, 5, 69, Copper, true);
                        Tube(x - 16, side < 0 ? 32 : 109, 33, 27, Enamel, true);
                        int y = side < 0 ? 48 : 109;
                        Plate(x - 22, y, 44, 10, Brass);
                        Bolt(x - 15, y + 5);
                        Bolt(x + 15, y + 5);
                        for (int j = -4; j <= 4; j++)
                            Rect(x + side * 26 - (j % 2 == 0 ? 3 : 1), RamY + j * 6,
                                j % 2 == 0 ? 7 : 3, 1, Cream, 158);
                    }
                    Plate(x - 36, 132, 72, 12, Nickel);
                    Plate(x - 29, 136, 58, 12, Slate);
                    Chevrons(x - 21, 138, 4);
                    Tube(x - 9, 14, 18, 24, Iron, true);
                    Lamp(x - 7, 39, 14, WorkLight);
                }
                MotorCase(210, 26, 60, 106, 0x856448);
                Meter(240, 52, 18);
                for (int i = 0; i < 4; i++)
                {
                    int y = 76 + 12 * i;
                    Plate(217, y, 46, 11, Iron, 1);
                    Tube(222, y + 3, 19, 5, Copper);
                    Lamp(247, y + 4, 10, i % 2 == 0 ? Mint : WorkLight);
                }
                Light(240, 48, 57, 57, WorkLight, 50);
            }

            // Copper-wound induction stator with two vacuum vessels. Everything
            // is bolted into the frame, including the return pipes and sensors.
            internal void Induction()
            {
                ConvoyBay();
                Tube(42, 17, 390, 9, Nickel);
                Tube(37, 29, 407, 8, Copper);
                Plate(21, 132, 438, 15, Slate);
                for (int side = -1; side <= 1; side += 2)
                {
                    int x = Ring.x + side * 153;
                    Cable(x, 15, Ring.x + side * 48, 68, 21, Iron, 8);
                    Cable(x, 25, Ring.x + side * 42, 78, 20, Copper, 5);
                    Tube(Math.Min(x, Ring.x), 97, 153, 16, Nickel);
                    Tube(Math.Min(x, Ring.x), 118, 153, 8, Copper);
                    Tube(x - 8, 18, 17, 43, Iron, true);
                    Ellipse(x, 55, 39, 18, Slate);
                    Ellipse(x, 118, 39, 18, Slate);
                    Tube(x - 39, 53, 79, 68, Slate, true);
                    for (int i = 0; i < 10; i++) Tube(x - 37, 60 + i * 6, 75, 6, Copper);
                    for (int i = -1; i <= 1; i++) Plate(x + 28 * i - 4, 47, 9, 77, Iron);
                    Plate(x - 45, 49, 90, 11, Nickel);
                    Plate(x - 45, 116, 90, 10, Nickel);
                    Meter(x, 85, 16);
                    Lamp(x - 11, 105, 22, Mint);
                    Light(x, 94, 40, 35, Mint, 54);
                    Tube(x + side * 50, 37, 8, 92, Brass, true);
                    Plate(x - 34, 128, 69, 13, Iron);
                    Louvers(x - 25, 131, 50, 2);
                }

                Disc(Ring.x, Ring.y, 67, Ink);
                Disc(Ring.x, Ring.y, 64, Slate);
                Disc(Ring.x, Ring.y, 59, Ink);
                for (int i = 0; i < 18; i++)
                {
                    double angle = i * Math.PI / 9;
                    int X(int r) => Ring.x + (int)(Math.Cos(angle) * r);
                    int Y(int r) => Ring.y + (int)(Math.Sin(angle) * r);
                    Line(X(42), Y(42), X(55), Y(55), Copper, 10);
                    Line(X(44), Y(44), X(54), Y(54), Brass, 5);
                    Line(X(42), Y(42), X(46), Y(46), Nickel, 8);
                    Bolt(X(61), Y(61));
                    if (i % 3 == 0)
                    {
                        Disc(X(52), Y(52), 3, _powered ? Mint : Iron);
                        Light(X(52), Y(52), 19, 19, Mint, 94);
                    }
                }
                Disc(Ring.x, Ring.y, 37, Nickel);
                Disc(Ring.x, Ring.y, 36, Ink);
            }
        }
    }
}
