using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        internal Sprite DeckHand(BrigadeType post, bool checking)
        {
            var key = ("operation.post", (int)post, checking, false);
            if (_images.TryGetValue(key, out var saved)) return saved.sprite;
            var art = new Art(48, 80, true);
            art.OnStation(post, checking);
            return CacheSprite(key, art, new Vector2(.5f, .5f));
        }

        // Field care silhouettes with the same pixel scale as the watch crew.
        // Feet, canvas or cot legs all sit on the same baseline.
        internal Sprite Casualty(OpHealth health, bool onLitter)
        {
            var key = ("operation.rescue", (int)health, onLitter, false);
            if (_images.TryGetValue(key, out var saved)) return saved.sprite;
            var art = new Art(104, 80, true);
            art.FieldCare(health, onLitter);
            return CacheSprite(key, art, new Vector2(.5f, .5f));
        }

        internal Sprite Specialist(bool medical, bool spray, bool active)
        {
            var key = ("operation.work", medical ? 1 : 0, spray, active);
            if (_images.TryGetValue(key, out var saved)) return saved.sprite;
            var art = new Art(96, 80, true);
            art.Bracing(medical, spray, active);
            return CacheSprite(key, art, new Vector2(.5f, .5f));
        }

        private sealed partial class Art
        {
            // Bright hard hats and reflective yokes survive reduction to
            // a dozen screen pixels against the machinery behind the watch.
            internal void OnStation(BrigadeType post, bool checking)
            {
                var (coat, cap) = post switch
                {
                    BrigadeType.Medical => (0xc2ece4, 0xf6fff2),
                    BrigadeType.Officer => (0x8db6cd, 0xffefb5),
                    BrigadeType.Mechanic => (0x63c6c7, 0xffdb63),
                    BrigadeType.Engineer => (0xee8844, 0xffd762),
                    BrigadeType.Signal => (0x89b3cd, 0xffe6a8),
                    BrigadeType.Driver => (0xc2b275, 0xffbe55),
                    BrigadeType.Gunner => (0xc8916e, 0xff9852),
                    _ => (0xc0ad76, 0xffce8e)
                };
                // Boots at y=77, sleeve moves between belt and instrument.
                Line(20, 45, 14, 71, Ink, 11);
                Line(29, 45, 32, 71, Ink, 11);
                Line(19, 46, 15, 69, 0x695a40, 6);
                Line(29, 46, 32, 69, 0x8d8158, 6);
                Rect(10, 70, 14, 8, Ink);
                Rect(28, 70, 14, 8, Ink);
                Rect(11, 72, 10, 2, Nickel);
                Rect(29, 72, 10, 2, Nickel);
                Rect(11, 59, 9, 3, Cream);
                Rect(27, 59, 10, 3, Cream);
                Rect(12, 19, 24, 28, Ink);
                Rect(15, 22, 18, 19, coat);
                Rect(17, 25, 16, 4, Cream);
                Rect(14, 42, 19, 4, 0x483a2b);
                Rect(28, 42, 5, 3, Brass);
                Rect(7, 23, 10, 19, Ink);
                Rect(9, 25, 6, 14, 0x9a6d39);
                Rect(10, 28, 4, 3, WorkLight);
                int hand = checking ? 28 : 39;
                Line(21, 27, 24, 38, Ink, 10);
                Line(24, 38, 38, hand, Ink, 9);
                Line(21, 27, 24, 37, coat, 6);
                Line(24, 37, 38, hand, coat, 5);
                Rect(36, hand - 2, 6, 5, 0x9e713d);
                Rect(18, 26, 8, 4, post == BrigadeType.Medical ? 0x248077 : Cream);
                int dip = checking ? 2 : 0;
                Rect(15 + dip, 5, 21, 18, Ink);
                Rect(21 + dip, 12, 13, 9, 0xebae72);
                Rect(28 + dip, 13, 8, 5, Ink);
                Rect(29 + dip, 13, 6, 2, Mint);
                Rect(17 + dip, 13, 6, 6, 0x7d8177);
                Rect(13 + dip, 4, 23, 10, Ink);
                Rect(16 + dip, 4, 18, 8, cap);
                Rect(19 + dip, 3, 12, 3, 0xffffe0);
                Rect(12 + dip, 9, 27, 4, cap);
                Rect(24 + dip, 8, 12, 2, Cream);
            }

            internal void FieldCare(OpHealth health, bool carried)
            {
                bool hospital = health == OpHealth.Patient;
                bool lost = health == OpHealth.Dead;
                bool bound = health == OpHealth.Stable || hospital;
                int y = carried ? 46 : hospital ? 45 : 73;
                if (carried || hospital)
                {
                    if (hospital)
                    {
                        Rect(12, y - 23, 3, 54, Nickel);
                        Rect(87, y - 11, 3, 43, Nickel);
                        Rect(8, 74, 12, 4, Ink);
                        Rect(82, 74, 12, 4, Ink);
                    }
                    Rect(8, y - 3, 84, 7, Ink);
                    Rect(10, y - 2, 80, 4, hospital ? Cream : 0x7d855f);
                    Rect(2, y + 3, 100, 4, Ink);
                    Rect(2, y + 3, 100, 2, Brass);
                    for (int j = 0; j < 5; j++) Rect(13 + j * 18, y + 3, 3, 2, Nickel);
                    y -= 3;
                }
                Rect(14, y - 7, 74, 9, Ink);
                Ellipse(25, y - 12, 10, 9, Ink);
                Rect(20, y - 17, 12, 11, lost ? 0x857663 : 0xc98e60);
                Rect(27, y - 18, 3, 3, 0x382f24);
                Rect(17, y - 20, 7, 14, bound ? Cream : 0x665034);
                Line(36, y - 10, 56, y - 6, Ink, 16);
                Line(37, y - 10, 56, y - 6, lost ? Iron : Enamel, 12);
                Line(51, y - 6, 67, y - 13, Ink, 9);
                Line(67, y - 13, 81, y - 4, Ink, 9);
                Line(53, y - 6, 67, y - 13, 0x67684a, 6);
                Line(67, y - 13, 81, y - 4, 0x71694b, 6);
                Rect(80, y - 13, 6, 12, Ink);
                Rect(80, y - 12, 2, 8, 0x675744);
                Line(37, y - 8, 53, y - 5, Ink, 6);
                Line(37, y - 9, 53, y - 7, 0xb08561, 4);
                if (bound)
                {
                    Line(42, y - 15, 40, y - 5, Cream, 5);
                    Line(46, y - 14, 44, y - 6, 0xcac59e, 3);
                }
                if (hospital || lost)
                {
                    Line(37, y - 15, 67, y - 16, hospital ? 0xb1b598 : 0x635e51, 5);
                    Rect(36, y - 15, 43, 13, hospital ? 0x959c89 : 0x545447);
                    Line(34, y - 16, 75, y - 16, hospital ? Cream : 0x7b7662, 2);
                    Line(61, y - 13, 54, y - 4, 0x555d50, 2);
                }
            }

            internal void Bracing(bool medic, bool hose, bool working)
            {
                int jacket = medic ? 0xacc4b1 : hose ? 0x8c7041 : 0xab6739;
                int lean = working ? 3 : 0;
                Line(26, 73, 43, 72, Ink, 9);
                Line(43, 72, 39, 61, Ink, 10);
                Line(39, 61, 57, 57, Ink, 11);
                Line(58, 57, 58, 71, Ink, 9);
                Line(29, 72, 42, 71, Enamel, 4);
                Line(39, 61, 56, 57, 0x838155, 6);
                Line(58, 57, 58, 71, 0x6a6246, 5);
                Rect(54, 72, 15, 6, Ink);
                Line(40, 58, 46 + lean, 42, Ink, 17);
                Line(40, 57, 46 + lean, 42, jacket, 13);
                Rect(28, 38, 11, 18, Ink);
                Rect(29, 39, 8, 15, hose ? 0xb14b2a : 0x6f5842);
                Rect(30, 42, 6, 3, Cream);
                Rect(44 + lean, 27 + lean, 14, 15, Ink);
                Rect(51 + lean, 32 + lean, 6, 6, 0xd09763);
                Rect(43 + lean, 26 + lean, 14, 5, medic ? Cream : Brass);
                Rect(41 + lean, 30 + lean, 19, 2, medic ? 0xa2d6c1 : WorkLight);
                Rect(47 + lean, 25 + lean, 9, 1, Cream);
                int y = medic ? 66 - lean : hose ? 43 + lean : 53 + lean;
                Line(47 + lean, 44, 53, 52, Ink, 8);
                Line(53, 52, 65, y, Ink, 7);
                Line(47 + lean, 44, 52, 51, jacket, 5);
                Line(52, 51, 65, y, jacket, 4);
                Rect(44 + lean, 42, 6, 3, Cream);
                Rect(62, y - 2, 6, 5, 0x704e32);
                if (medic)
                {
                    Rect(68, 71, 14, 6, Cream);
                    Rect(72, 71, 4, 6, 0x508781);
                }
                else if (hose)
                {
                    Line(40, 73, 64, 58, Ink, 5);
                    Line(64, 58, 67, y - 2, Ink, 5);
                    Line(40, 73, 64, 58, 0xbd893a, 2);
                    Line(64, 58, 67, y - 2, 0xbd893a, 2);
                    Rect(61, y - 5, 18, 5, Ink);
                    Rect(63, y - 5, 14, 2, Nickel);
                    Rect(76, y - 6, 3, 7, Brass);
                }
                else
                {
                    Line(67, y + 4, 74, y - 9, Nickel, 4);
                    Line(69, y - 10, 80, y - 6, Ink, 5);
                    Line(69, y - 11, 80, y - 7, Nickel, 3);
                }
            }
        }
    }
}
