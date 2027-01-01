using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        private sealed partial class Art
        {
            // The elevation keeps the stowed mast and engine compartment of
            // the field truck. The launch package is fitted at departure.
            internal void MotorPool(bool damaged)
            {
                Pool(121, 127, 105, 25, Ink, 221);
                int paint = damaged ? 0x675447 : 0x67745d;
                Cable(51, 65, 123, 49, 7, Ink, 4);
                Tube(45, 50, 79, 6, Nickel);
                Plate(109, 43, 21, 12, Iron);
                Tube(114, 41, 12, 14, Enamel, true);
                Plate(51, 56, 111, 28, paint);
                for (int j = 0; j < 20; j++)
                {
                    int x = 151 + j;
                    Rect(x, 58 + j, 3, 25 - j, Ink);
                    Rect(x, 60 + j, 2, 22 - j, 0x2d4344);
                }
                Plate(111, 59, 39, 23, Ink);
                Rect(114, 62, 33, 14, 0x3d5c5b);
                Rect(114, 62, 32, 3, 0x78928a);
                Line(118, 74, 129, 63, 0x67807a, 2);
                Line(136, 74, 145, 63, 0x67807a);
                Line(105, 57, 105, 83, Ink, 4);
                for (int k = 0; k < 2; k++) Plate(55 + k * 23, 60, 20, 15, 0x555943);
                Plate(35, 75, 156, 42, paint);
                Plate(150, 78, 55, 33, paint, 5);
                Plate(109, 77, 41, 32, paint);
                Plate(117, 84, 15, 4, Nickel);
                for (int k = 0; k < 4; k++)
                {
                    int x = 39 + k * 14;
                    Plate(x, 78, 13, 27, 0x49513e);
                    Rect(x + 2, 82, 9, 3, Ink);
                }
                Louvers(160, 83, 29, 3);
                Plate(33, 102, 175, 11, Iron);
                for (int k = 0; k < 3; k++)
                {
                    int x = k == 2 ? 172 : 58 + k * 44;
                    Line(x - 25, 112, x - 15, 100, Nickel, 4);
                    Line(x - 15, 100, x + 17, 100, Nickel, 4);
                    Disc(x, 122, 22, Ink);
                    Disc(x, 122, 17, 0x393e3d);
                    for (int n = 0; n < 16; n++)
                    {
                        float a = n * Mathf.PI / 8;
                        Rect(x - 2 + Mathf.RoundToInt(Mathf.Cos(a) * 18),
                            120 + Mathf.RoundToInt(Mathf.Sin(a) * 18), 4, 4, 0x464747);
                    }
                    Disc(x, 122, 13, Ink);
                    Disc(x, 122, 10, paint);
                    Disc(x, 122, 6, Iron);
                    Bolt(x, 122);
                }
                Lamp(195, 87, 8, WorkLight);
                Lamp(36, 86, 5, damaged ? Copper : Mint);
                if (damaged)
                {
                    Pool(133, 87, 42, 30, Ink, 244);
                    Line(130, 77, 148, 97, 0xe7a050, 5);
                    Line(148, 77, 130, 97, 0xe7a050, 5);
                    Plate(86, 137, 82, 8, Iron);
                    Chevrons(92, 130, 4);
                }
                Light(137, 52, 94, 31, WorkLight, 74);
            }

            internal void RangeDisplay(bool sweep)
            {
                Pool(117, 96, 116, 74, Ink, 217);
                Cable(181, 9, 131, 46, 12, Copper, 4);
                MotorCase(19, 26, 132, 108, Iron);
                Disc(85, 76, 51, Ink);
                Disc(85, 76, 48, 0x807d6d);
                Disc(85, 76, 45, 0x222d2d);
                for (int r = 42; r > 0; r -= 14)
                {
                    Disc(85, 76, r, _powered ? 0x4e8971 : 0x35423e);
                    Disc(85, 76, r - 1, _powered ? 0x143d33 : 0x242d2a);
                }
                if (_powered)
                {
                    Line(43, 76, 127, 76, 0x558a61);
                    Line(85, 34, 85, 118, 0x558a61);
                    for (int j = 0; j < 16; j++)
                    {
                        float a = -.96f + j * .035f;
                        Line(85, 76, 85 + Mathf.RoundToInt(Mathf.Cos(a) * 41),
                            76 + Mathf.RoundToInt(Mathf.Sin(a) * 41), Tint(0x346244, j * 4));
                    }
                    Line(85, 76, 122, 59, Mint, 2);
                    Light(85, 76, 80, 68, Mint, sweep ? 111 : 45);
                }
                MotorCase(154, 37, 67, 94, Enamel);
                Meter(187, 59, 16);
                Louvers(163, 83, 48, 4);
                Lamp(166, 112, 16, Mint);
                Lamp(192, 112, 16, sweep ? WorkLight : Iron);
                Plate(17, 128, 207, 18, Nickel);
                SwitchBank(27, 129, 9);
            }

            internal void SignalCoil(bool sweep)
            {
                Pool(119, 89, 119, 79, Ink, 228);
                for (int k = 0; k < 2; k++)
                {
                    Tube(135, 47 + 54 * k, 105, 16, Nickel);
                    Tube(199, 44 + 54 * k, 18, 22, Copper, true);
                    Tube(39, 33 + 85 * k, 118, 17, Iron);
                }
                for (int i = 0; i < 3; i++)
                {
                    int x = 41 + i * 43;
                    Tube(x, 25, 31, 106, Nickel, true);
                    for (int j = 0; j < 9; j++)
                    {
                        Tube(x - 3, 42 + j * 8, 37, 8, Copper);
                        if (_powered && sweep)
                            Rect(x + 7, 44 + j * 8, 9, 3, Cream);
                    }
                    Plate(x - 3, 25, 37, 12, Iron);
                    Bolt(x + 15, 30);
                    Light(x + 12, 79, 42, 65, WorkLight, sweep ? 109 : 34);
                }
                MotorCase(164, 64, 59, 37, Enamel);
                Meter(193, 81, 13);
                Plate(20, 131, 206, 14, Iron);
                Lamp(27, 133, 56, sweep ? WorkLight : Mint);
                Chevrons(146, 132, 4);
            }

            internal void Resolver(bool sweep)
            {
                Pool(116, 85, 119, 76, Ink, 219);
                for (int k = 0; k < 2; k++)
                    Tube(0, 47 + 54 * k, 63, 16, Nickel);
                MotorCase(26, 34, 121, 102, 0x5d685f);
                Plate(30, 42, 111, 61, Ink);
                Rect(36, 47, 98, 49, 0x1d3430);
                if (_powered)
                {
                    for (int x = 39; x < 133; x += 8)
                        Line(x, 49, x, 94, 0x3d544c);
                    for (int y = 52; y < 94; y += 8)
                        Line(36, y, 132, y, 0x385e52);
                    int last = 72;
                    for (int i = 1; i < 96; i++)
                    {
                        int next = 72 + Mathf.RoundToInt(Mathf.Sin(.24f * i) *
                            (sweep ? 3 + 15 * Mathf.Pow(Mathf.Sin(.13f * i), 8) : 2));
                        Line(i + 36, last, i + 37, next, Mint, 2);
                        last = next;
                    }
                    Light(87, 72, 81, 65, Mint, sweep ? 80 : 39);
                }
                SwitchBank(36, 107, 6);
                MotorCase(152, 24, 68, 110, Iron);
                for (int i = 0; i < 3; i++)
                {
                    Plate(157, 31 + 32 * i, 57, 26, Enamel);
                    Lamp(164, 39 + 32 * i, 12, i == 1 && sweep ? WorkLight : Mint);
                    Bolt(202, 44 + 32 * i);
                }
                Plate(23, 134, 200, 11, Nickel);
            }
        }
    }
}
