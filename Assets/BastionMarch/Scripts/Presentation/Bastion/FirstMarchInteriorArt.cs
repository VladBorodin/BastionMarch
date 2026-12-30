using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules.Catalog;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        internal Sprite MarchEquipment(string id, int cells, bool powered)
        {
            if (id == FirstMarchCatalog.GeneratorId)
                return Get(ModuleDefinitionIds.StandardGeneratorRoom, cells, powered, true);
            if (!id.StartsWith("march.", StringComparison.Ordinal) &&
                !id.StartsWith("convoy.", StringComparison.Ordinal) &&
                id != ModuleDefinitionIds.WheeledMachineRoom && id != ModuleDefinitionIds.WalkingMachineRoom &&
                id != ModuleDefinitionIds.GravityMachineRoom && id != ModuleDefinitionIds.CrewedTurretStation)
                return Get(id, cells, powered, true);

            var key = (id, cells, powered, false);
            if (_images.TryGetValue(key, out var cached)) return cached.sprite;
            var art = new Art(cells, powered);
            switch (id)
            {
                case FirstMarchCatalog.HeadquartersId: art.ChartRoom(); break;
                case FirstMarchCatalog.HelmId: art.Wheelhouse(); break;
                case FirstMarchCatalog.RadioId: art.Wireless(); break;
                case FirstMarchCatalog.HospitalId: art.Infirmary(); break;
                case FirstMarchCatalog.AutomationId: art.Relays(); break;
                case FirstMarchCatalog.FuelId: art.FuelDepot(); break;
                case FirstMarchCatalog.AccessId: art.ServiceWalk(); break;
                case FirstMarchCatalog.VentId: art.AirPlant(); break;
                case ModuleDefinitionIds.WheeledMachineRoom: art.Differential(); break;
                case ModuleDefinitionIds.WalkingMachineRoom: art.Hydraulics(); break;
                case ModuleDefinitionIds.GravityMachineRoom: art.Induction(); break;
                case ModuleDefinitionIds.CrewedTurretStation: art.TurretWell(); break;
                case ConvoyEquipment.RelayId: art.Director(); break;
                case ConvoyEquipment.BankId: art.ReserveCells(); break;
                case ConvoyEquipment.PumpId: art.FoamPump(); break;
                default: return null;
            }
            return CacheSprite(key, art, new Vector2(.5f, .5f));
        }

        internal void AddMarchMotion(Transform parent, string id, Vector2 lowerLeft, Material sprites, bool powered)
        {
            if (id == FirstMarchCatalog.GeneratorId) id = ModuleDefinitionIds.StandardGeneratorRoom;
            if (id == FirstMarchCatalog.VentId) id = ModuleDefinitionIds.StandardVentilation;
            AddMotion(parent, id, lowerLeft, sprites, powered);
            AddConvoyMotion(parent, id, lowerLeft, sprites, powered);
        }

        private sealed partial class Art
        {
            private void Locker(int x, int w, int shade)
            {
                MotorCase(x, 30, w, 115, shade);
                Louvers(x + 9, 40, w - 18, 3);
                for (int j = 0; j < 3; j++)
                {
                    Plate(x + 6, 58 + 26 * j, w - 12, 24, shade);
                    Plate(x + w / 2 - 11, 64 + 26 * j, 22, 8, Brass);
                    Rect(x + w / 2 - 7, 66 + 26 * j, 14, 3, Cream);
                    Rect(x + w / 2 - 4, 76 + 26 * j, 8, 2, Iron);
                }
            }

            private void SwitchBank(int x, int y, int count)
            {
                Plate(x, y, 10 * count + 6, 18, Iron);
                for (int i = 0; i < count; i++)
                {
                    int cx = x + 7 + i * 10;
                    Disc(cx, y + 11, 4, Ink);
                    int tip = i % 4 == 2 ? 13 : 4;
                    Line(cx, y + 10, cx + 1, y + tip, Nickel, 2);
                    Disc(cx + 1, y + tip, 2, i % 4 == 2 ? Copper : Cream);
                }
            }

            internal void ChartRoom()
            {
                Pool(250, 133, 237, 36, Ink, 242);
                Cable(51, 15, 434, 16, 23, Copper, 4);
                Locker(20, 54, 0x5b6254);
                Locker(394, 62, 0x69644d);
                Books(400, 30, 7);
                Tube(102, 14, 9, 126, Iron, true);
                Tube(130, 14, 8, 126, Copper, true);
                MotorCase(148, 17, 234, 93, Wood);
                Rect(156, 23, 218, 80, 0xcdbb91);

                // Contours, a river and the planned advance under a gridded acetate sheet.
                for (int i = 0; i < 7; i++)
                {
                    int x = 186 + i * 26, y = 44 + (i * 41 % 38);
                    for (int r = 20; r > 3; r -= 4)
                        Ellipse(x, y, r + 5, r - 3, Tint(0x918e60, r * 2));
                }
                for (int i = 0; i < 80; i++)
                {
                    int x = 245 + i / 3 + (int)(13 * Math.Sin(i * .14));
                    Rect(x, 23 + i, 5, 1, 0x598785);
                }
                for (int x = 161; x < 372; x += 16) Rect(x, 23, 1, 80, Ink, 52);
                for (int y = 31; y < 102; y += 16) Rect(156, y, 218, 1, Ink, 52);
                int[] xs = { 175, 199, 224, 245, 286, 303, 339 };
                int[] ys = { 84, 74, 79, 63, 56, 38, 42 };
                for (int i = 1; i < xs.Length; i++)
                    Line(xs[i - 1], ys[i - 1], xs[i], ys[i], 0x982e1f, 3);
                Line(336, 35, 348, 43, 0x982e1f, 4);
                Line(348, 43, 334, 48, 0x982e1f, 4);
                for (int i = 0; i < xs.Length - 1; i++)
                {
                    Disc(xs[i], ys[i] + 1, 4, Ink);
                    Disc(xs[i], ys[i], 3, 0xd05d39);
                    Dot(xs[i] - 1, ys[i] - 1, Cream);
                }
                for (int i = 0; i < 3; i++)
                {
                    int x = 186 + 68 * i;
                    Plate(x, 15, 17, 13, Iron);
                    Bolt(x + 8, 20);
                }
                Plate(192, 13, 144, 9, Enamel);
                Lamp(204, 20, 120, WorkLight);
                Light(268, 29, 151, 81, Cream, 85);

                // Plotting table, folders, rolled orders and a field telephone.
                for (int x = 174; x < 378; x += 165)
                    Plate(x, 118, 18, 29, Iron);
                Plate(158, 109, 211, 13, Wood);
                Books(313, 109, 6);
                Mug(290, 98, 0xc57850);
                Tube(226, 103, 53, 6, Cream);
                Tube(230, 97, 46, 6, Canvas);
                Plate(171, 93, 36, 16, Ink);
                Meter(189, 100, 7);
                Tube(168, 87, 42, 6, Iron);
                Disc(171, 92, 5, Ink);
                Disc(207, 92, 5, Ink);
                Cable(171, 92, 166, 112, 16, Ink, 3);
            }

            internal void Wheelhouse()
            {
                Pool(244, 132, 243, 43, Ink, 245);
                MotorCase(22, 18, 436, 73, 0x535953);
                // The distant ochre ridge remains visible when power is lost.
                for (int i = 0; i < 6; i++)
                {
                    int x = 31 + 70 * i;
                    Plate(x, 23, 67, 60, Ink, 7);
                    for (int j = 0; j < 48; j++)
                        Rect(x + 5, 29 + j, 57, 1, Tint(0x738a89, j));
                    for (int j = 0; j < 57; j++)
                    {
                        int y = 49 + (int)(4 * Math.Sin(.07 * (x + j)) + 2 * Math.Sin(.24 * (x + j)));
                        Rect(x + 5 + j, y, 1, 77 - y, 0xb39271);
                        Rect(x + 5 + j, y + 11 + j / 14, 1, 62 - y, 0x795b43);
                    }
                    if (i == 4) Disc(x + 38, 39, 8, 0xf6d09b);
                    if (i == 1 || i == 5)
                    {
                        Rect(x + 38, 42, 5, 22, 0x514c43);
                        Rect(x + 24, 55, 24, 13, 0x56504a);
                        Rect(x + 20, 57, 3, 9, 0x564f42);
                    }
                    Line(x + 9, 72, x + 34, 30, 0xb8c2ad, 2);
                    Line(x + 19, 62, x + 37, 30, 0xabb9ab);
                    Bolt(x + 2, 46);
                }
                Plate(42, 79, 396, 12, 0x685649);
                for (int x = 55; x <= 370; x += 295)
                {
                    Plate(x, 88, 65, 55, 0x575e59, 5);
                    Meter(x + 18, 104, 13);
                    Meter(x + 46, 104, 13);
                    SwitchBank(x + 4, 119, 5);
                }
                // Helm with bronze spokes, weathered wooden rim and eight hand grips.
                const int cx = 221, cy = 91;
                Plate(cx - 19, cy, 38, 54, Enamel);
                Plate(cx - 34, 139, 68, 8, Iron);
                for (int i = 0; i < 8; i++)
                {
                    double a = Math.PI * i / 4;
                    int x = cx + (int)(Math.Cos(a) * 47), y = cy + (int)(Math.Sin(a) * 47);
                    Line(cx, cy, x, y, Ink, 8);
                    Line(cx, cy, x, y, Brass, 4);
                    Disc(x, y, 5, Ink);
                    Disc(x, y - 1, 4, Wood);
                    Dot(x - 1, y - 2, Cream);
                }
                for (int i = 0; i < 250; i++)
                {
                    double a = i * Math.PI / 125;
                    int x = cx + (int)Math.Round(Math.Cos(a) * 34);
                    int y = cy + (int)Math.Round(Math.Sin(a) * 34);
                    Disc(x, y, 5, Ink);
                }
                for (int i = 0; i < 250; i++)
                {
                    double a = i * Math.PI / 125;
                    int x = cx + (int)Math.Round(Math.Cos(a) * 34);
                    int y = cy + (int)Math.Round(Math.Sin(a) * 34);
                    Disc(x, y, 3, Tint(Wood, (cy - y) / 2));
                    Dot(x, y - 2, Brass);
                }
                Bearing(cx, cy, 11);
                Plate(298, 83, 13, 62, Brass);
                Plate(287, 139, 35, 8, Iron);
                Meter(304, 76, 22);
                Line(304, 76, 323, 51, Ink, 7);
                Line(304, 76, 323, 51, Brass, 3);
                Disc(323, 51, 6, 0x963c2b);
                Lamp(283, 108, 12, Mint);
                Lamp(314, 108, 12, WorkLight);
                Light(286, 85, 110, 67, 0xffc980, 51);
            }

            internal void Wireless()
            {
                Light(133, 16, 110, 125, WorkLight, 122);
                Pool(129, 128, 113, 42, Ink, 236);
                Tube(45, 13, 9, 127, Nickel, true);
                Tube(185, 16, 8, 118, Copper, true);
                Cable(51, 15, 194, 17, 15, Copper, 4);
                Cable(158, 16, 212, 88, 42, Iron, 5);
                // Suspended receiver and glowing valve bank.
                MotorCase(34, 30, 152, 74, 0x536152);
                Plate(43, 37, 45, 35, Iron);
                Meter(55, 53, 10);
                Meter(76, 53, 10);
                Plate(92, 37, 83, 35, Ink);
                for (int i = 0; i < 6; i++)
                {
                    int x = 97 + i * 13;
                    Tube(x, 44, 9, 19, 0x6a4838, true);
                    Lamp(x + 2, 54, 5, WorkLight);
                    Plate(x - 1, 62, 11, 6, Nickel, 1);
                }
                Rect(45, 78, 89, 15, Ink);
                Rect(47, 80, 85, 10, _powered ? 0xddd293 : 0x887758);
                for (int i = 0; i < 20; i++) Rect(49 + i * 4, 80, 1, i % 5 == 0 ? 8 : 4, Iron);
                Rect(99, 78, 2, 14, 0xab3829);
                Bearing(149, 85, 10);
                Bearing(171, 85, 7);
                Plate(22, 111, 200, 8, Wood);
                Plate(31, 119, 60, 27, Iron);
                Louvers(38, 125, 45, 4);
                Tube(190, 118, 11, 28, Enamel, true);
                Plate(106, 105, 46, 6, Brass);
                Line(117, 106, 149, 100, Nickel, 3);
                Rect(143, 97, 13, 5, Ink);
                // Headset and spiral cord hanging from the wall bracket.
                Cable(183, 70, 216, 70, -23, Nickel, 5);
                for (int i = 0; i < 10; i++)
                    Ellipse(200 + (i % 2), 80 + i * 3, 5, 2, Ink);
                for (int x = 183; x < 220; x += 31)
                {
                    Ellipse(x, 70, 7, 12, Ink);
                    Tube(x - 3, 61, 6, 18, 0x866649, true);
                }
            }

            internal void Infirmary()
            {
                const int linen = 0xc3cfbe;
                Light(230, 29, 258, 133, 0xd8fff0, 130);
                Pool(232, 136, 228, 21, Ink, 221);
                Tube(18, 15, 438, 7, Nickel);
                for (int x = 25; x < 448; x += 395)
                    for (int j = 0; j < 5; j++)
                        Tube(x + 8 * j, 22, 10, 102 - j % 3 * 6, 0x406d63, true);
                Locker(190, 88, 0x6d847a);
                Plate(206, 33, 56, 49, 0xd3dccb);
                Rect(226, 40, 15, 35, 0x287067);
                Rect(216, 50, 35, 15, 0x287067);
                for (int i = 0; i < 2; i++)
                {
                    int x = 52 + 239 * i;
                    Plate(x + 4, 27, 105, 10, Enamel);
                    Lamp(x + 10, 34, 95, 0xe9fff7);
                    Light(x + 58, 51, 83, 91, Mint, 82);
                    // Gas, pressure gauge, infusion bag and a suspended line.
                    Tube(x + 3, 61, 20, 72, 0x3e736a, true);
                    Tube(x + 9, 49, 7, 15, Brass, true);
                    Meter(x + 20, 57, 8);
                    Rect(x + 119, 42, 3, 99, Nickel);
                    Plate(x + 94, 41, 31, 4, Nickel);
                    Plate(x + 98, 47, 14, 19, linen);
                    Rect(x + 100, 54, 10, 9, 0x81b3aa);
                    Cable(x + 104, 66, x + 65, 103, 13, Nickel, 2);
                    // Folding iron cot on wheels and a raised pillow.
                    for (int foot = 13; foot <= 119; foot += 94)
                    {
                        Tube(x + foot, 108, 6, 34, Nickel, true);
                        Disc(x + foot + 2, 142, 6, Ink);
                        Disc(x + foot + 2, 142, 3, Nickel);
                    }
                    Line(x + 17, 112, x + 106, 137, Iron, 4);
                    Line(x + 19, 137, x + 105, 112, Iron, 4);
                    Tube(x, 106, 129, 9, Nickel);
                    Plate(x + 4, 94, 116, 14, linen, 5);
                    Ellipse(x + 28, 91, 19, 6, Cream);
                    Plate(x + 48, 91, 74, 18, 0x6a9288, 5);
                    Rect(x + 52, 94, 7, 13, linen);
                    Tube(x + 3, 79, 6, 36, Nickel, true);
                    Tube(x + 118, 89, 6, 26, Nickel, true);
                }
            }

            internal void Relays()
            {
                Pool(118, 126, 118, 38, Ink, 235);
                Light(96, 17, 101, 112, WorkLight, 81);
                for (int i = 0; i < 5; i++)
                    Cable(43 + i * 7, 14, 208, 34 + i * 6, 26 - i * 2, i % 2 == 0 ? Brass : Copper, 4);
                // Hard-wired contacts, double relay banks and a mechanical sequencer.
                MotorCase(18, 34, 131, 111, 0x5d6863);
                for (int row = 0; row < 3; row++)
                {
                    int y = 44 + 24 * row;
                    Plate(27, y, 112, 23, Ink);
                    for (int i = 0; i < 6; i++)
                    {
                        int x = 31 + 18 * i;
                        Tube(x, y + 4, 10, 15, Copper, true);
                        for (int j = 0; j < 5; j++) Rect(x + 1, y + 6 + j * 2, 8, 1, 0x713925);
                        Line(x + 13, y + 16, x + (i % 2 == row ? 11 : 14), y + 4, Nickel, 2);
                    }
                }
                SwitchBank(30, 119, 10);
                MotorCase(150, 43, 73, 101, 0x655f49);
                Disc(186, 78, 29, Ink);
                Flywheel(186, 78, 26, Brass, 6);
                Tube(162, 108, 46, 13, Nickel);
                Rect(168, 115, 34, 25, Canvas);
                for (int i = 0; i < 5; i++)
                    for (int j = 0; j < 6; j++)
                        if ((i + j * 3) % 4 < 2) Rect(172 + 5 * j, 117 + 4 * i, 3, 2, Ink);
                for (int i = 0; i < 8; i++) Lamp(27 + 14 * i, 30, 8, i % 3 == 2 ? Mint : WorkLight);
            }

            internal void FuelDepot()
            {
                const int redLead = 0xa45536;
                Light(221, 12, 208, 113, WorkLight, 87);
                Pool(238, 129, 238, 39, Ink, 241);
                Tube(32, 19, 412, 10, Copper);
                Tube(28, 19, 13, 123, Iron, true);
                Tube(428, 19, 13, 123, Iron, true);
                for (int i = 0; i < 2; i++)
                {
                    int x = 56 + 209 * i;
                    Tube(x + 66, 23, 16, 24, Iron, true);
                    Plate(x + 48, 34, 53, 13, Enamel);
                    for (int y = 0; y < 88; y++)
                    {
                        double u = (y - 43.5) / 44;
                        int extent = (int)(26 * Math.Sqrt(1 - u * u));
                        int shade = (int)(Math.Cos((y - 20) * .042) * 39) - 10;
                        Rect(x + 16 - extent, y + 43, 139 + extent * 2, 1, Ink);
                        Rect(x + 19 - extent, y + 43, 133 + extent * 2, 1, Tint(redLead, shade));
                    }
                    Rect(x + 9, 59, 153, 4, Cream, 85);
                    for (int dx = 22; dx < 150; dx += 114)
                    {
                        Tube(x + dx, 43, 14, 90, Iron, true);
                        Plate(x + dx - 7, 127, 28, 18, Enamel);
                        Bolt(x + dx + 5, 135);
                        Bolt(x + dx + 7, 48);
                    }
                    // Painted fuel-drop stencil and a numbered level scale.
                    Plate(x + 62, 66, 43, 44, 0x572d25, 8);
                    Disc(x + 83, 94, 10, Brass);
                    for (int y = 0; y < 19; y++)
                        Rect(x + 83 - y / 2, 74 + y, y + 1, 1, Brass);
                    Rect(x + 113, 64, 10, 48, Ink);
                    Rect(x + 115, 80 + i * 8, 6, 30 - i * 8, 0xeeaf52);
                    for (int j = 0; j < 8; j++) Rect(x + 124, 66 + 6 * j, j % 2 + 3, 1, Cream);
                    Plate(x + 11, 137, 151, 9, Iron);
                }
                Tube(232, 29, 14, 115, Copper, true);
                Meter(239, 54, 14);
                Flywheel(239, 105, 18, 0xc16948, 5);
                Chevrons(174, 136, 4);
            }

            internal void ServiceWalk()
            {
                // Physical ladders and doors belong to the passage overlay. Keep the centre clear.
                Tube(14, 18, 212, 10, Nickel);
                Tube(14, 28, 212, 7, Copper);
                for (int x = 24; x < 201; x += 161)
                {
                    Tube(x, 17, 12, 117, Iron, true);
                    Plate(x - 4, 59, 22, 17, Brass);
                    Tube(x + 13, 23, 7, 108, Copper, true);
                    Plate(x - 6, 125, 37, 19, Enamel);
                    Bolt(x + 6, 67);
                    Bolt(x + 3, 134);
                }
                Cable(38, 18, 182, 36, 16, Iron, 5);
                MotorCase(45, 73, 38, 51, Enamel);
                Meter(64, 89, 11);
                Louvers(53, 106, 21, 3);
                Lamp(76, 32, 80, WorkLight);
                Light(119, 38, 91, 90, WorkLight, 125);
                Plate(37, 138, 155, 9, Iron);
                Chevrons(49, 138, 5);
                Chevrons(140, 138, 5);
            }

            internal void AirPlant()
            {
                Ventilation();
                Tube(209, 46, 246, 40, 0x687372);
                Tube(217, 96, 181, 24, Enamel);
                MotorCase(239, 26, 76, 115, 0x687572);
                for (int i = 0; i < 4; i++)
                {
                    int x = 246 + 16 * i;
                    Tube(x, 40, 14, 84, Nickel, true);
                    Plate(x, 44, 13, 12, Iron);
                    Plate(x, 114, 13, 10, Iron);
                }
                MotorCase(386, 24, 72, 113, Enamel);
                Louvers(395, 35, 53, 8);
                Meter(410, 88, 14);
                Meter(435, 88, 9);
                Lamp(404, 112, 36, Mint);
                Cable(375, 14, 444, 22, 8, Copper);
                Light(398, 101, 77, 65, Mint, 44);
            }
        }
    }
}
