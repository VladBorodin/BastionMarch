using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        // A service panel hung on the dead space beside a generator,
        // not an extra simulated room. The centre is left clear for a ladder.
        internal Sprite IsolationPanel(bool live)
        {
            var key = ("operation.isolator", 1, live, false);
            if (_images.TryGetValue(key, out var saved)) return saved.sprite;
            var art = new Art(1, live);
            art.IsolationPanel();
            return CacheSprite(key, art, new Vector2(.5f, .5f));
        }

        private sealed partial class Art
        {
            internal void IsolationPanel()
            {
                Pool(51, 105, 68, 86, Ink, 188);
                Pool(192, 87, 44, 58, Ink, 186);
                // Lashed cable runs, slack in the return and brass glands.
                for (int j = 0; j < 3; j++)
                {
                    int x = 25 + j * 18;
                    Cable(x, 58, 164 + 11 * j, 29, 11 - 7 * j, j == 0 ? Copper : 0x413b32, 4);
                    Tube(x, 23, 7, 42, 0x7d6546, true);
                    Tube(x - 2, 41, 12, 9, Nickel, true);
                    Tube(x + 2, 114, 7, 29, 0x70553f, true);
                }

                Plate(15, 44, 73, 83, Ink, 4);
                Plate(17, 45, 70, 79, 0x59685e);
                Rect(18, 45, 66, 2, Nickel);
                Plate(20, 50, 64, 70, 0x364844);
                Rect(23, 52, 48, 2, 0x7b867a);
                Meter(37, 68, 12);
                Meter(64, 68, 12);
                Rect(23, 82, 56, 22, Ink);
                for (int i = 0; i < 4; i++)
                {
                    int u = 25 + i * 14;
                    Rect(u, 84, 10, 17, Iron);
                    Rect(u + 1, _powered ? 86 : 94, 8, 6, i == 0 ? 0xb15639 : 0xb49b6a);
                    Rect(u + 1, _powered ? 86 : 94, 8, 1, Cream);
                    Lamp(u + 2, 108, 6, i == 0 ? WorkLight : Mint);
                }
                Bolt(22, 56);
                Bolt(79, 56);
                Bolt(22, 115);
                Bolt(79, 115);
                Rect(14, 128, 77, 11, Ink);
                Chevrons(19, 129, 6);
                Light(40, 100, 40, 32, Mint, 25);
                // Lockout handle with a visible open/closed position.
                MotorCase(158, 33, 54, 54, 0x766957);
                Louvers(167, 39, 36, 2);
                Disc(184, 64, 14, Ink);
                Disc(184, 64, 12, Nickel);
                Disc(184, 64, 10, 0x40382e);
                int y = _powered ? 51 : 77;
                Line(184, 64, 197, y, Ink, 7);
                Line(184, 64, 197, y, 0xbd4731, 4);
                Rect(193, y - 2, 8, 2, 0xf49146);
                Bolt(184, 64);
                Lamp(170, 80, 8, WorkLight);
                // Bracket and hand extinguisher, at reachable height.
                Plate(191, 99, 22, 47, Ink);
                Tube(194, 104, 16, 37, 0xa6462d, true);
                Rect(196, 107, 12, 9, 0xe7d2a3);
                Rect(197, 110, 10, 2, 0x853323);
                Rect(199, 94, 6, 9, Copper);
                Line(199, 96, 188, 94, Nickel, 3);
                Cable(191, 107, 183, 125, 10, 0x342e2a, 3);
                Rect(191, 123, 22, 4, Iron);
                Rect(192, 123, 19, 1, Nickel);
                Bolt(196, 125);
                Bolt(209, 125);
                Rect(188, 142, 27, 4, Nickel);
            }
        }
    }
}
