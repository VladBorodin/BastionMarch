using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        internal const string HoistId = "yard.feed";
        internal const string ArmouryId = "yard.assault";
        internal const string ForgeId = "yard.engineers";
        internal const string ScoutId = "yard.scouts";
        internal const string MotorId = "yard.motor";
        internal const string RadarId = "yard.radar";
        internal const string CollectorId = "yard.collector";
        internal const string ResolverId = "yard.resolver";
        internal const string LockerId = "yard.magazine";
        internal const string ShieldId = "yard.shield";
        internal const string SiloHead = "yard.silo.head";
        internal const string SiloBody = "yard.silo.body";
        internal const string SiloTail = "yard.silo.tail";

        internal Sprite SpecialBay(string id, bool live, bool stocked = false)
        {
            var key = (id, 1, live, stocked);
            if (_images.TryGetValue(key, out var saved)) return saved.sprite;
            var art = new Art(1, live);
            switch (id)
            {
                case ArmouryId: art.ReadyRoom(); break;
                case ForgeId: art.BridgeKit(); break;
                case ScoutId: art.ObserverPost(); break;
                case MotorId: art.MotorPool(stocked); break;
                case RadarId: art.RangeDisplay(stocked); break;
                case CollectorId: art.SignalCoil(stocked); break;
                case ResolverId: art.Resolver(stocked); break;
                case LockerId: art.CartridgeRoom(stocked); break;
                case ShieldId: art.PulseCoils(stocked); break;
                case SiloHead or SiloBody or SiloTail: art.MissileBay(id, stocked); break;
                default: art.ChainLift(); break;
            }
            return CacheSprite(key, art, new Vector2(.5f, .5f));
        }

        // All artwork is generated once at the cutaway's 80 pixels per metre.
        // Cell-sized drawings avoid cropping doors or painting through a wall
        // when neighbouring rooms of a different width form one station.
        private sealed partial class Art
        {
            // Three independently damageable rooms share one launch tube.
            // The rails and casing cross both deck seams at the same pixels.
            internal void MissileBay(string segment, bool loaded)
            {
                bool head = segment == SiloHead, tail = segment == SiloTail;
                Rect(70, 0, 100, 160, Ink);
                for (int side = -1; side <= 1; side += 2)
                {
                    int x = 120 + 47 * side;
                    Tube(x - 6, 0, 12, 160, Nickel, true);
                    for (int y = 16; y < 160; y += 40)
                    {
                        Plate(x - 9, y, 18, 12, Iron);
                        Bolt(x, y + 6);
                    }
                    Tube(x + side * 16 - 4, 15, 8, 118, Copper, true);
                }
                if (loaded)
                {
                    int start = head ? 92 : 0;
                    int end = tail ? 94 : 160;
                    const int skin = 0xbeb9a3;
                    if (head)
                    {
                        for (int y = 24; y < start; y++)
                        {
                            int span = 2 + (y - 24) * 28 / 68;
                            Rect(120 - span, y, span * 2, 1, y < 51 ? Copper : skin);
                            Rect(120 + span / 2, y, span / 2, 1, Iron, 106);
                            Dot(120 - span / 2, y, Cream);
                        }
                    }
                    Tube(90, start, 60, end - start, skin, true);
                    if (!head)
                    {
                        Tube(89, 11, 62, 10, Brass);
                        Tube(89, 22, 62, 4, Iron);
                        Rect(111, 32, 7, 17, Ink);
                        Rect(122, 32, 4, 17, Ink);
                    }
                    if (tail)
                    {
                        Tube(94, 93, 52, 14, Nickel);
                        Tube(100, 107, 40, 17, Copper, true);
                        Tube(95, 121, 50, 7, Iron);
                        for (int i = 0; i < 2; i++)
                            Plate(82 + i * 64, 70, 12, 34, Enamel);
                    }
                    else
                    {
                        Tube(88, 116, 64, 6, Iron);
                        Tube(88, 124, 64, 9, Copper);
                    }
                }
                if (tail || head)
                {
                    Plate(70, tail ? 134 : 7, 100, 12, Nickel);
                    Chevrons(81, tail ? 136 : 9, 6);
                }
                MotorCase(15, 44, 44, 86, Enamel);
                Meter(37, 64, 12);
                Lamp(25, 87, 22, loaded ? Mint : WorkLight);
                SwitchBank(21, 100, 3);
                MotorCase(180, 39, 43, 74, Iron);
                Louvers(187, 49, 29, 5);
                Light(38, 42, 69, 70, WorkLight, 70);
            }

            internal void PulseCoils(bool stable)
            {
                const int ceramic = 0xcac9b9, blue = 0x7ae2fa;
                Pool(129, 128, 132, 60, Ink, 242);
                Cable(35, 18, 187, 14, 14, Copper, 6);
                Tube(45, 114, 178, 15, Nickel);
                MotorCase(15, 44, 49, 88, Enamel);
                Meter(39, 63, 13);
                SwitchBank(22, 87, 3);
                Lamp(25, 110, 27, stable ? blue : WorkLight);
                // Porcelain standoffs isolate two copper windings. The arc
                // crosses the gap only while this emitter actually projects.
                for (int i = 0; i < 2; i++)
                {
                    int x = 95 + 100 * i;
                    Tube(x - 9, 20, 18, 105, Nickel, true);
                    for (int j = 0; j < 5; j++) Tube(x - 16, 22 + 6 * j, 32, 5, ceramic);
                    Tube(x - 15, 50, 30, 66, Iron, true);
                    for (int j = 0; j < 8; j++) Tube(x - 19, 58 + 6 * j, 38, 6, Copper);
                    Plate(x - 22, 49, 44, 9, Nickel);
                    Plate(x - 22, 106, 44, 9, Nickel);
                    Tube(x + (i == 0 ? 17 : -29), 52, 12, 12, Brass);
                }
                if (_powered && stable)
                {
                    int[] points = {58, 55, 59, 52, 57, 55, 58};
                    for (int i = 0; i < points.Length - 1; i++)
                    {
                        int x = 124 + 7 * i;
                        Line(x, points[i], x + 7, points[i + 1], blue, 4);
                        Line(x, points[i], x + 7, points[i + 1], 0xffffef, 2);
                    }
                    Light(145, 57, 74, 49, blue, 142);
                }
                // Guarded viewport above the instrument desk.
                Plate(116, 37, 58, 7, Nickel);
                Plate(116, 68, 58, 8, Nickel);
                Rect(120, 44, 50, 24, 0x4ab7d4, 21);
                Line(142, 45, 136, 66, 0x72a6aa);
                MotorCase(120, 78, 50, 35, Enamel);
                SwitchBank(127, 97, 4);
                Lamp(130, 86, 21, stable ? blue : WorkLight);
                Plate(12, 129, 214, 11, Iron);
                Chevrons(116, 131, 7);
                Light(40, 35, 76, 68, WorkLight, 74);
            }

            internal void CartridgeRoom(bool stocked)
            {
                Pool(132, 112, 128, 77, Ink, 222);
                Tube(45, 16, 8, 118, Nickel, true);
                Tube(190, 16, 8, 118, Nickel, true);
                FeedRail(8, 224);
                MotorCase(15, 54, 210, 87, Iron);
                for (int j = 0; j < 8; j++)
                {
                    int x = 35 + j * 24;
                    Rect(x - 9, 60, 19, 71, Ink);
                    if (stocked) Round(x, 128, 8, 63);
                    else
                    {
                        Rect(x - 6, 65, 2, 60, 0x383c3e);
                        Rect(x + 6, 65, 2, 60, 0x4b514a);
                    }
                    Plate(x - 9, 103, 19, 7, Enamel, 2);
                }
                Plate(12, 118, 216, 18, Enamel, 2);
                Chevrons(81, 122, 8);
                Lamp(24, 126, 16, stocked ? Mint : Copper);
                Plate(33, 137, 175, 9, Iron);
                Light(119, 43, 107, 96, WorkLight, 74);
            }

            internal void ReadyRoom()
            {
                Pool(101, 114, 110, 53, Ink, 222);
                Cable(33, 24, 193, 16, 9, Copper, 3);
                Locker(171, 49, 0x697361);
                MotorCase(15, 29, 151, 108, 0x494e43);
                Rect(21, 37, 139, 86, Ink);
                for (int i = 0; i < 4; i++)
                {
                    int x = 40 + i * 33;
                    // Flak vest, high collar, helmet and colour-coded kit.
                    Plate(x - 12, 66, 25, 50, 0x737553);
                    Rect(x - 7, 63, 14, 8, Enamel);
                    Rect(x - 9, 74, 18, 19, Iron);
                    Rect(x - 10, 85, 20, 2, 0xb7af8e);
                    for (int j = -1; j <= 1; j++)
                        Plate(x - 3 + j * 7, 94, 6, 13, 0x9b865e, 1);
                    Disc(x, 53, 12, Ink);
                    Disc(x, 52, 10, 0x7d845e);
                    Rect(x - 7, 44, 13, 2, Nickel);
                    Plate(x - 12, 51, 25, 6, 0x929566, 2);
                    Rect(x - 4, 49, 9, 4, 0x483a2d);
                    Rect(x - 3, 49, 7, 1, WorkLight);
                }
                Plate(17, 114, 145, 8, 0x70543a);
                Plate(11, 132, 156, 12, Nickel);
                Lamp(65, 31, 47, WorkLight);
                Chevrons(180, 118, 3);
                Light(93, 26, 118, 93, WorkLight, 113);
            }

            internal void BridgeKit()
            {
                Pool(140, 136, 120, 45, Ink, 234);
                Cable(65, 16, 178, 21, 18, Copper, 5);
                MotorCase(15, 34, 57, 98, 0x5c655c);
                Meter(43, 55, 14);
                SwitchBank(20, 76, 4);
                Lamp(26, 105, 29, Mint);
                // Folded trusses, locking pins and a telescopic jack.
                for (int k = 0; k < 2; k++)
                {
                    int y = 47 + 36 * k;
                    for (int i = 0; i < 6; i++)
                    {
                        int x = 79 + 23 * i;
                        int dy = i % 2 == 0 ? 25 : 0;
                        Line(x, y + dy, x + 23, y + 25 - dy, Ink, 8);
                        Line(x, y + dy, x + 23, y + 25 - dy, 0xb47936, 5);
                    }
                    for (int j = 0; j < 2; j++)
                    {
                        int top = y + 25 * j;
                        Plate(78, top - 4, 146, 9, 0xab7844);
                        for (int i = 0; i < 3; i++) Bolt(88 + i * 57, top);
                    }
                }
                Tube(82, 119, 142, 14, Nickel);
                Tube(105, 116, 75, 20, Enamel);
                Tube(109, 112, 8, 27, Iron, true);
                Tube(169, 112, 8, 27, Iron, true);
                Plate(17, 138, 207, 10, Iron);
                Chevrons(20, 122, 4);
                Light(160, 36, 88, 123, WorkLight, 82);
            }

            internal void ObserverPost()
            {
                Pool(123, 108, 123, 69, Ink, 221);
                Cable(89, 15, 28, 91, 14, Copper, 3);
                // Hand-marked field chart on a sliding board.
                MotorCase(16, 30, 115, 64, Wood);
                Rect(23, 36, 101, 50, 0xd5c598);
                for (int j = 0; j < 4; j++)
                {
                    Line(34 + j * 24, 37, 34 + j * 24, 84, 0xbcaa86);
                    Line(27, 38 + j * 14, 122, 38 + j * 14, 0xb9a784);
                }
                Line(33, 41, 63, 73, 0x718680, 3);
                Line(63, 73, 92, 63, 0x718680, 3);
                Line(92, 63, 117, 81, 0x718680, 3);
                Line(40, 78, 99, 43, 0x923727, 2);
                Disc(70, 60, 4, Copper);
                Disc(70, 60, 2, Cream);
                Plate(11, 104, 123, 33, Enamel);
                SwitchBank(24, 110, 6);
                Lamp(96, 116, 26, WorkLight);
                Plate(15, 135, 120, 10, Iron);
                // Tripod-mounted field glasses with objective covers.
                for (int j = -1; j <= 1; j++)
                {
                    Line(178, 70, 178 + 38 * j, 144, Ink, 8);
                    Line(178, 70, 178 + 38 * j, 144, Nickel, 4);
                }
                Tube(142, 47, 74, 18, Enamel);
                Tube(192, 41, 26, 30, Iron);
                Tube(207, 39, 12, 34, Nickel);
                Tube(220, 43, 6, 26, 0x528584);
                Plate(168, 64, 21, 12, Copper);
                Bolt(178, 70);
                Light(68, 34, 74, 73, WorkLight, 133);
            }

            internal void ChainLift()
            {
                Pool(128, 82, 120, 76, Ink, 236);
                FeedRail(5, 230);
                Cable(87, 22, 185, 23, 12, Copper, 4);
                MotorCase(14, 55, 66, 82, Enamel);
                Meter(47, 79, 16);
                Louvers(26, 99, 38, 4);
                Lamp(26, 123, 9, Mint);
                Lamp(42, 123, 9, WorkLight);
                Lamp(58, 123, 9, Mint);
                for (int i = 0; i < 2; i++)
                {
                    int x = 100 + i * 98;
                    Tube(x, 22, 12, 115, Nickel, true);
                    Disc(x + 6, 42, 16, Ink);
                    Disc(x + 6, 42, 13, Iron);
                    for (int j = 0; j < 4; j++)
                        Bolt(x - 1 + j % 2 * 14, 35 + j / 2 * 14);
                    Disc(x + 6, 42, 6, Brass);
                    for (int j = 0; j < 11; j++) Rect(x + 2, 62 + 7 * j, 8, 4, 0x43332a);
                }
                Plate(88, 72, 131, 46, Iron, 4);
                Rect(95, 78, 116, 28, Ink);
                for (int j = 0; j < 8; j++)
                {
                    int x = 105 + j * 14;
                    Disc(x, 92, 7, Nickel);
                    Disc(x, 92, 4, 0x383328);
                    Bolt(x, 92);
                }
                Plate(90, 110, 126, 17, 0x94613a);
                Chevrons(101, 115, 10);
                Plate(19, 137, 209, 10, Iron);
                Light(154, 48, 96, 115, WorkLight, 87);
            }
        }
    }
}
