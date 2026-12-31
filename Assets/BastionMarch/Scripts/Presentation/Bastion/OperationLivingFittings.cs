using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    // One room-wide elevation, with the same pixel coordinates used by
    // furniture and by the resting watch. No stretch or one-tile repetition.
    internal readonly struct LivingFittings
    {
        internal const int MaxBeds = 4 * 4;
        internal readonly HabitationKind Kind;
        internal readonly bool Cabin;
        internal readonly int Width, Style;
        internal readonly string Recipe;
        internal int Seats => Kind switch
        {
            HabitationKind.Bunks => Width * (Cabin ? 2 : 4),
            HabitationKind.Galley => Math.Max(1, (Width - 1) * 2),
            _ => 1
        };

        internal LivingFittings(OpRoom room)
        {
            Kind = room.Habitat.Value;
            Cabin = room.IsCabin;
            Width = room.Width;
            Style = Kind == HabitationKind.Bunks ? (room.X + room.Y * 3 + room.Id) % 4 : 0;
            Recipe = "Living." + (Cabin ? "Cabin" : Kind.ToString()) + "." + Style;
        }

        internal int Pair(int index) => Cabin
            ? index * 240 + (((Style + index) & 1) == 0 ? 21 : 120)
            : 22 + index / 2 * 216 + index % 2 * 96;

        internal static int Table(int index) => 240 + index * 240;

        internal Vector2Int Anchor(int seat)
        {
            if (Kind == HabitationKind.Bunks)
                return new Vector2Int(Pair(seat / 2) + 51, 64 + 44 * (seat % 2));
            if (Kind == HabitationKind.Galley && Width > 1)
            {
                // The eating animation includes the 153 px offset of the
                // original compact table. Face alternate diners inwards.
                int column = Table(seat / 2) + ((seat & 1) == 0 ? 42 : 198);
                return new Vector2Int(column - 153, 147);
            }
            return new Vector2Int(0, 147);
        }
    }

    internal sealed partial class ShowcaseInterior
    {
        internal Sprite Living(LivingFittings layout, bool powered, bool damaged)
        {
            var key = (layout.Recipe, layout.Width, powered, damaged);
            if (_images.TryGetValue(key, out var cached)) return cached.sprite;
            var art = new Art(layout.Width, powered);
            art.LivingRoom(layout, damaged);
            return CacheSprite(key, art, new Vector2(.5f, .5f));
        }

        private sealed partial class Art
        {
            internal void LivingRoom(LivingFittings plan, bool damaged)
            {
                Pool(Width / 2, 139, Width / 2, 17, Ink, 210);
                for (int x = 120; x < Width; x += 240)
                    Light(x, 15, 139, 131, plan.Kind == HabitationKind.Washroom ? Mint : WorkLight, 109);
                switch (plan.Kind)
                {
                    case HabitationKind.Bunks: LivingBays(plan, damaged); break;
                    case HabitationKind.Galley: MessHall(plan.Width, damaged); break;
                    case HabitationKind.Washroom: Heads(damaged); break;
                    case HabitationKind.Lounge:
                        Lounge(damaged);
                        for (int i = 1; i < plan.Width; i++) ReadingAlcove(i * 240, i);
                        break;
                    case HabitationKind.Utility:
                        Laundry(damaged);
                        for (int i = 1; i < plan.Width; i++) LinenStores(i * 240, i);
                        break;
                }
            }

            private void LivingBays(LivingFittings plan, bool damaged)
            {
                Cable(19, 17, Width - 24, 16, 8, Copper);
                for (int pair = 0; pair < plan.Seats / 2; pair++)
                {
                    int x = plan.Pair(pair);
                    int style = (plan.Style + pair) % 4;
                    Rack(x, style);
                    if (plan.Cabin)
                    {
                        // One sleeping pair and its own locker, desk or coat
                        // rail. Alternate the berth side down a long passage.
                        int alcove = pair * 240 + (style % 2 == 0 ? 131 : 15);
                        if (style is 0 or 3) WritingDesk(alcove, style);
                        else PersonalLocker(alcove, style);
                    }
                }
                if (!plan.Cabin && plan.Width >= 2)
                {
                    int x = Width - (plan.Width == 4 ? 88 : 51);
                    Locker(x, plan.Style);
                    if (plan.Width == 4) Locker(x + 38, plan.Style + 1);
                }
                // The rungs straddle a common upright. Draw both handrails
                // in front of the adjacent frame, including on double racks.
                for (int pair = 0; pair < plan.Seats / 2; pair++)
                {
                    int x = plan.Pair(pair);
                    for (int y = 68; y < 120; y += 14) Tube(x + 88, y, 10, 5, Nickel);
                    Tube(x + 84, 64, 5, 60, Nickel, true);
                    Tube(x + 98, 64, 5, 60, Nickel, true);
                }
                if (!damaged) return;
                int hit = plan.Pair(plan.Seats / 4) + 37;
                Fracture(hit, 76);
                Line(hit - 35, 72, hit - 12, 89, Nickel, 4);
                Cable(hit + 5, 65, hit + 35, 80, 31, Copper);
            }

            private void Rack(int x, int style)
            {
                int rail = style < 2 ? 0x6e5a44 : 0x526962;
                Pool(x + 45, 93, 72, 72, Ink, 192);
                Plate(x, 29, 94, 98, rail, 4);
                Tube(x - 2, 26, 7, 120, Nickel, true);
                Tube(x + 90, 26, 6, 120, Iron, true);
                for (int i = 0; i < 2; i++)
                {
                    int y = 36 + i * 44;
                    int cloth = ((i + style) % 4) switch
                    {
                        0 => 0x57736d, 1 => 0x995d40, 2 => 0x87845d, _ => 0x50687b
                    };
                    Rect(x + 5, y, 85, 37, 0x262724);
                    Plate(x + 7, y + 28, 79, 10, Canvas);
                    Ellipse(x + 75, y + 26, 11, 5, Cream);
                    Plate(x + 8, y + 20, 54, 14, cloth, 3);
                    for (int f = 0; f < 3; f++)
                        Line(x + 21 + 10 * f, y + 23, x + 17 + 10 * f, y + 31, Tint(cloth, -24));
                    Rect(x + 10, y + 21, 48, 2, Cream, 87);
                    Lamp(x + 68, y + 4, 12, WorkLight);
                    Light(x + 73, y + 21, 27, 35, WorkLight, 119);
                    // Short gathered curtains leave the sleeper silhouette clear.
                    for (int j = 0; j < 12 + style; j++)
                        Rect(x + 4 + j, y, 1, 28 + j % 3, Tint(rail, 7 * (j % 4) - 13));
                    Rect(x + 3, y + 14, 14 + style, 3, Ink);
                    Plate(x, y + 35, 94, 7, Iron);
                }
                Plate(x + 8, 128, 48, 18, Enamel);
                Rect(x + 24, 131, 12, 3, Ink);
                Rect(x + 13, 135, 9, 6, style % 2 == 0 ? Copper : Teal);
                if (style < 2)
                {
                    Plate(x + 60, 130, 27, 15, Wood, 3);
                    for (int j = 0; j < 2; j++) Tube(x + 65 + 12 * j, 130, 4, 15, Nickel, true);
                }
                else for (int j = 0; j < 2; j++)
                {
                    Tube(x + 62 + 12 * j, 130, 8, 14, Wood, true);
                    Rect(x + 61 + 12 * j, 140, 16, 5, Ink);
                }
            }

            private void Locker(int x, int style)
            {
                Plate(x, 46, 37, 101, style % 2 == 0 ? 0x697269 : 0x706654, 3);
                Louvers(x + 6, 55, 24, 4);
                Rect(x + 26, 96, 5, 17, Ink);
                Rect(x + 27, 97, 2, 14, Nickel);
                Plate(x + 6, 75, 23, 8, Brass);
                Rect(x + 9, 78, 16, 2, Canvas);
                Plate(x - 2, 42, 40, 6, Iron);
                Ellipse(x + 15, 37, 15, 9, 0x887052);
                Tube(x, 38, 31, 5, Pine);
            }

            private void PersonalLocker(int x, int style)
            {
                Locker(x + 3, style);
                Tube(x + 39, 45, 51, 6, Brass);
                Line(x + 47, 57, x + 57, 48, Nickel, 2);
                Line(x + 69, 57, x + 57, 48, Nickel, 2);
                int coat = style == 1 ? 0x87593e : 0x486658;
                Line(x + 49, 61, x + 43, 95, Ink, 11);
                Line(x + 67, 61, x + 74, 95, Ink, 11);
                Line(x + 49, 61, x + 43, 95, coat, 9);
                Line(x + 67, 61, x + 74, 95, coat, 9);
                Plate(x + 46, 56, 25, 50, coat, 3);
                Line(x + 51, 57, x + 59, 70, Canvas, 3);
                Line(x + 65, 57, x + 59, 70, Canvas, 3);
                for (int y = 74; y < 100; y += 8) Disc(x + 59, y, 1, Brass);
                Tube(x + 39, 118, 49, 8, Wood);
                Plate(x + 47, 126, 40, 19, Pine);
                Rect(x + 60, 130, 14, 4, Ink);
            }

            private void WritingDesk(int x, int style)
            {
                Plate(x + 8, 34, 73, 48, 0x745640);
                Rect(x + 12, 38, 65, 40, 0x394b48);
                Rect(x + 16, 42, 24, 31, Canvas);
                for (int i = 0; i < 6; i++) Rect(x + 19, 49 + 3 * i, 16 - i % 4, 1, Iron);
                Rect(x + 45, 52, 18, 19, Cream);
                Rect(x + 47, 54, 14, 13, Teal);
                Disc(x + 55, 60, 4, Copper);
                Disc(x + 28, 43, 2, Copper);
                Tube(x + 70, 87, 5, 25, Brass, true);
                Line(x + 72, 87, x + 53, 78, Brass, 3);
                Ellipse(x + 51, 80, 10, 6, Pine);
                Lamp(x + 44, 82, 16, WorkLight);
                Light(x + 53, 102, 47, 39, WorkLight, 147);
                Tube(x + 12, 116, 7, 30, Nickel, true);
                Plate(x + 55, 114, 28, 32, Wood);
                for (int i = 0; i < 2; i++) Plate(x + 59, 119 + i * 12, 20, 8, 0x784733);
                Plate(x + 6, 108, 80, 9, Wood);
                Books(x + 8, 108, style == 0 ? 3 : 4);
                Mug(x + 58, 98, style == 0 ? Teal : Copper);
                Rect(x + 35, 105, 21, 3, Cream);
                Tube(x + 26, 123, 8, 22, Iron, true);
                Plate(x + 16, 119, 30, 7, Teal);
                Tube(x + 17, 142, 26, 5, Nickel);
            }
        }
    }
}
