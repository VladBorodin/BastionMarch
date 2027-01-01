using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        internal const string FoamId = "yard.foam";

        internal Sprite FoamStation(int charges, bool powered)
        {
            var key = (FoamId + charges, 1, powered, false);
            if (_images.TryGetValue(key, out var saved)) return saved.sprite;
            var art = new Art(1, powered);
            art.DelugeBank(charges);
            return CacheSprite(key, art, new Vector2(.5f, .5f));
        }

        private sealed partial class Art
        {
            // One horizontal manifold serves six disposable bottles. Pale
            // collars become dark when a cartridge has been discharged.
            internal void DelugeBank(int charges)
            {
                const int vermilion = 0xad492f, cold = 0x7fd1ce;
                Pool(129, 128, 132, 60, Ink, 226);
                Tube(13, 16, 215, 9, Nickel);
                for (int i = 0; i < 3; i++)
                {
                    int x = 25 + i * 95;
                    Tube(x - 4, 8, 8, 25, Brass, true);
                    Tube(x - 8, 29, 16, 4, Copper);
                    Line(x - 8, 34, x - 10, 39, Cream, 2);
                    Line(x + 7, 34, x + 9, 39, Cream, 2);
                }
                Plate(15, 54, 152, 86, Iron);
                Tube(39, 39, 153, 10, Copper);
                Tube(182, 20, 10, 34, Brass, true);
                for (int i = 0; i < OperationHull.FoamCapacity; i++)
                {
                    int x = 28 + 25 * i;
                    bool full = i < charges;
                    int finish = full ? vermilion : Iron;
                    Tube(x - 3, 44, 6, 18, Nickel, true);
                    Disc(x, 65, 10, finish);
                    Tube(x - 10, 65, 20, 61, finish, true);
                    Tube(x - 10, 73, 20, 8, full ? Cream : Ink);
                    Tube(x - 7, 54, 14, 5, Brass);
                    if (full) Rect(x - 5, 86, 2, 27, Cream, 78);
                }
                for (int i = 0; i < 2; i++)
                {
                    int y = 93 + 29 * i;
                    Plate(13, y, 156, 7, Nickel, 2);
                    for (int j = 0; j < 4; j++) Bolt(17 + 49 * j, y + 3);
                }
                MotorCase(170, 52, 52, 88, Enamel);
                Meter(196, 74, 15);
                Rect(179, 94, 34, 10, Ink);
                for (int i = 0; i < charges; i++) Rect(181 + 5 * i, 96, 3, 6, _powered ? cold : Iron);
                SwitchBank(182, 115, 3);
                Lamp(189, 134, 14, charges == 0 ? vermilion : Mint);
                Plate(9, 139, 218, 9, Iron);
                Chevrons(64, 140, 7);
                Light(193, 91, 47, 43, cold, 40);
            }
        }
    }
}
