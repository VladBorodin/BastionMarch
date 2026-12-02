using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Immutable rectangular envelope, not an armor or collision model.
    /// Dimensions and local points use battle-space units, not grid cells.
    /// The participant position is the center of the lower edge.
    /// Local X increases from rear to front; local Y increases upwards.
    /// </summary>
    public sealed class BattleGeometry
    {
        public decimal Width { get; }
        public decimal Height { get; }
        public BattleFacing Facing { get; }

        public BattleGeometry(decimal width, decimal height, BattleFacing facing)
        {
            if (width <= 0m)
                throw new ArgumentOutOfRangeException(nameof(width));

            if (height <= 0m)
                throw new ArgumentOutOfRangeException(nameof(height));

            if (facing != BattleFacing.Right && facing != BattleFacing.Left)
                throw new ArgumentOutOfRangeException(nameof(facing));

            Width = width;
            Height = height;
            Facing = facing;
        }

        public BattlePosition ToBattlePosition(BattlePosition origin, BattlePosition localPoint)
        {
            decimal offsetX = localPoint.X - Width / 2m;

            if (Facing == BattleFacing.Left)
                offsetX = -offsetX;

            return new BattlePosition(origin.X + offsetX, origin.Y + localPoint.Y);
        }

        public BattlePosition ToLocalPosition(BattlePosition origin, BattlePosition battlePoint)
        {
            decimal offsetX = battlePoint.X - origin.X;

            if (Facing == BattleFacing.Left)
                offsetX = -offsetX;

            return new BattlePosition(offsetX + Width / 2m, battlePoint.Y - origin.Y);
        }

        // The envelope includes its boundary. A point inside it need not
        // intersect solid structure; hull shape is a separate future model.
        public bool ContainsLocalPoint(BattlePosition localPoint)
        {
            return localPoint.X >= 0m && localPoint.X <= Width &&
                   localPoint.Y >= 0m && localPoint.Y <= Height;
        }
    }
}
