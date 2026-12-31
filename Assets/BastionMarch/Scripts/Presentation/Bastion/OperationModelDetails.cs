using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        internal Sprite DeckHand(BrigadeType post, bool checking, int variant)
        {
            var key = ("operation.post", (int)post * 3 + variant, checking, false);
            if (_images.TryGetValue(key, out var saved)) return saved.sprite;
            var art = new Art(52, 96, true);
            art.OnStation(post, checking, variant);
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
            internal void OnStation(BrigadeType post, bool checking, int variant)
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
                    BrigadeType.Assault => (0x868f6f, 0xa2ad84),
                    _ => (0xc0ad76, 0xffce8e)
                };
                // Keep the trade colour, vary the jacket, headgear and tools
                // by service number so changing shifts never changes identity.
                if (variant == 1)
                {
                    coat = Tint(coat, -32);
                    cap = 0xffe6b3;
                }
                else if (variant == 2)
                {
                    coat = Tint(coat, 17);
                    cap = Tint(cap, -31);
                }
                // Leather boots, a double row of reflector tape and separate
                // knee guards stay readable against the light machine cases.
                int hide = 0x392c22, leather = 0x835337, sole = 0x141718;
                int cloth = Tint(coat, -36), seam = Tint(coat, -71);
                for (int j = 0; j < 2; j++)
                {
                    int hip = 20 + j * 9, foot = 13 + 19 * j, knee = 21 + j * 11;
                    int leg = j == 0 ? 0x625747 : 0x908168;
                    Line(hip, 50, knee, 68, Ink, 12);
                    Line(knee, 68, foot, 86, Ink, 11);
                    Line(hip, 49, knee, 67, leg, 8);
                    Line(knee, 68, foot, 86, leg, 7);
                    Line(knee + 2, 70, foot + 2, 84, 0xafa384, 1);
                    Rect(knee - 4, 64, 10, 7, hide);
                    Rect(knee - 1, 65, 6, 4, 0x918777);
                    Rect(foot - 5, 80, 11, 12, sole);
                    Rect(foot - 4, 81, 9, 7, hide);
                    Rect(foot - 4, 89, 15, 5, sole);
                    Rect(foot + 3, 88, 7, 3, hide);
                    Rect(foot + 5, 88, 4, 1, Nickel);
                    Rect(foot - 3, 77, 9, 2, 0xe7d59d);
                }
                // A folded jacket and radio pack carry the brigade colours.
                Plate(12, 21, 24, 34, Ink);
                Plate(14, 23, 20, 29, cloth);
                Rect(18, 24, 15, 21, coat);
                Rect(18, 26, 15, 2, Tint(coat, 31));
                Rect(17, 33, 17, 3, Cream);
                Rect(13, 45, 22, 6, hide);
                Rect(28, 46, 5, 3, Brass);
                Rect(9, 43, 8, 11, Ink);
                Rect(10, 44, 6, 9, leather);
                Rect(10, 45, 6, 1, Brass);
                Rect(11, 55, 10, 5, hide);
                Rect(12, 55, 8, 3, leather);
                Rect(5, 25, 10, 18, Ink);
                Rect(6, 26, 8, 15, variant == 1 ? 0x965333 : 0x46534c);
                Rect(6, 29, 8, 2, Nickel);
                Rect(8, 37, 4, 2, WorkLight);
                Rect(7, 20, 2, 6, Ink);
                if (variant == 2) Line(16, 23, 30, 43, hide, 3);
                // A handset, a hand instrument or a folded maintenance sheet.
                int hand = variant == 1 ? (checking ? 22 : 36) :
                    variant == 2 ? (checking ? 40 : 47) : (checking ? 30 : 46);
                int elbow = checking ? 39 : 42;
                Line(20, 29, 23, elbow, Ink, 11);
                Line(23, elbow, 37, hand, Ink, 10);
                Line(20, 29, 23, elbow, cloth, 7);
                Line(23, elbow, 37, hand, coat, 6);
                Line(20, 34, 22, elbow, seam, 2);
                Rect(17, 30, 7, 5, post == BrigadeType.Medical ? 0x248077 : Cream);
                Rect(18, 31, 5, 2, seam);
                Rect(34, hand - 3, 8, 7, hide);
                Rect(35, hand - 2, 6, 4, leather);
                if (variant == 1)
                {
                    Line(34, hand - 3, 37, hand - 12, Ink, 6);
                    Line(34, hand - 4, 36, hand - 10, 0x667369, 3);
                    Line(36, hand - 12, 38, hand - 18, Ink, 2);
                    Cable(39, hand + 2, 31, 47, 13, Ink, 1);
                }
                else if (variant == 2)
                {
                    Plate(37, hand - 7, 11, 12, hide);
                    Rect(38, hand - 6, 9, 8, 0xd3c59a);
                    Rect(39, hand - 4, 6, 1, Iron);
                    Rect(39, hand - 2, 4, 1, Iron);
                }
                else if (checking)
                {
                    Line(40, 30, 45, 21, Ink, 5);
                    Line(39, 28, 43, 21, Mint, 2);
                }
                // Earmuffs, goggles, lamp and chin strap. Reserve the whitest
                // pixels for the lamp edge and the forward edge of the helmet.
                int d = checking && variant != 1 ? 2 : variant == 1 ? -1 : 0;
                Rect(18, 14, 12, 11, hide);
                Plate(16 + d, 5, 18, 18, Ink);
                Rect(21 + d, 11, 11, 10, 0xbc7747);
                Rect(27 + d, 16, 7, 3, 0xe5ab70);
                Rect(24 + d, 19, 7, 2, 0x83452c);
                Rect(22 + d, 11, 13, 6, Ink);
                Rect(28 + d, 12, 6, 3, 0x347179);
                Rect(30 + d, 12, 4, 1, Mint);
                Disc(19 + d, 15, 5, Ink);
                Disc(19 + d, 15, 3, 0x8d896d);
                Rect(19 + d, 14, 2, 2, Cream);
                Line(20 + d, 19, 27 + d, 22, Ink, 2);
                Plate(13 + d, 2, 21, 10, Ink);
                Plate(15 + d, 3, 18, 8, cap);
                Rect(13 + d, 9, 24, 3, cap);
                Rect(17 + d, 8, 15, 1, Tint(cap, -80));
                if (variant == 1) Rect(18 + d, 5, 10, 2, 0xaa4528);
                if (variant == 2) Rect(20 + d, 4, 4, 6, 0xf0f0d7);
                Rect(20 + d, 3, 8, 2, 0xffffe0);
                Rect(30 + d, 5, 5, 5, Ink);
                Rect(33 + d, 6, 2, 3, 0xfff9d1);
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
