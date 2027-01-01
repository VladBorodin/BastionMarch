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

        // Coordinates in a 240 by 160 panel, measured on the loaded artwork.
        // The same layout chooses both the furniture and its service points.
        internal int Tile(int column) => Kind switch
        {
            HabitationKind.Bunks when Cabin => ((Style + column) & 1) == 0 ? 2 : 8,
            HabitationKind.Bunks => (Style + column) & 1,
            HabitationKind.Galley => column == 0 ? 6 : 3,
            HabitationKind.Washroom => 7,
            HabitationKind.Utility => 5,
            _ => 4
        };

        internal Vector2Int Anchor(int seat)
        {
            if (Kind == HabitationKind.Bunks)
            {
                int column = seat / (Cabin ? 2 : 4);
                int tile = Tile(column);
                bool right = Cabin ? tile == 8 : seat % 4 >= 2;
                int x = column * 240 + (right ? 181 : 57);
                int y = (seat & 1) == 0 ? 54 : 111;
                return new Vector2Int(x, y);
            }
            if (Kind == HabitationKind.Galley && Width > 1)
            {
                int x = 240 + 240 * (seat / 2) + ((seat & 1) == 0 ? 58 : 184);
                return new Vector2Int(x - 153, 147);
            }
            return new Vector2Int(Kind == HabitationKind.Washroom ? -29 : 0, 147);
        }
    }

    internal sealed partial class ShowcaseInterior
    {
        private Color32[] _furniture;
        private int _pageWidth, _pageHeight;

        internal Sprite Living(LivingFittings layout, bool powered, bool damaged)
        {
            var key = (layout.Recipe, layout.Width, powered, damaged);
            if (_images.TryGetValue(key, out var cached)) return cached.sprite;
            // Only the furniture sheet is CPU-readable. Compose the entire
            // room once, retaining one sprite per room and all seat offsets.
            if (_furniture == null)
            {
                var atlas = Resources.Load<Texture2D>("Cutaway/Habitat");
                _furniture = atlas.GetPixels32();
                _pageWidth = atlas.width;
                _pageHeight = atlas.height;
            }
            var art = new Art(layout.Width, powered);
            art.LivingRoom(layout, damaged, _furniture, _pageWidth, _pageHeight);
            return CacheSprite(key, art, new Vector2(.5f, .5f));
        }
    }
}
