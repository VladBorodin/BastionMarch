using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Modules.Features
{
    public enum ExteriorSocketFunction
    {
        WeaponMount,
        WeaponPort,
        InfantryHatch,
        GarageGate
    }

    /// <summary>
    /// A named functional connection on a module-relative cell face.
    /// This describes constructive capability, not a reserved slot or readiness.
    /// </summary>
    public sealed class ExteriorSocketFeatureDefinition : IModuleFeatureDefinition
    {
        public string SocketKey { get; }
        // Optional explicit association with an independent weapon in this module.
        public string WeaponMountKey { get; }
        public ExteriorSocketFunction Function { get; }
        public GridPosition LocalCell { get; }
        public GridDirection Direction { get; }

        public ExteriorSocketFeatureDefinition(string socketKey, ExteriorSocketFunction function,
            GridPosition localCell, GridDirection direction, string weaponMountKey = null)
        {
            if (string.IsNullOrWhiteSpace(socketKey))
                throw new ArgumentException("Socket key is required.", nameof(socketKey));
            if (!Enum.IsDefined(typeof(ExteriorSocketFunction), function))
                throw new ArgumentOutOfRangeException(nameof(function));
            if (localCell.X < 0 || localCell.Deck < 0)
                throw new ArgumentOutOfRangeException(nameof(localCell));
            if (direction != GridDirection.Left && direction != GridDirection.Right &&
                direction != GridDirection.Down && direction != GridDirection.Up)
                throw new ArgumentOutOfRangeException(nameof(direction));

            if (weaponMountKey != null && (string.IsNullOrWhiteSpace(weaponMountKey) ||
                (function != ExteriorSocketFunction.WeaponMount && function != ExteriorSocketFunction.WeaponPort)))
                throw new ArgumentException("Only weapon sockets can reference a nonblank weapon mount key.", nameof(weaponMountKey));

            SocketKey = socketKey;
            WeaponMountKey = weaponMountKey;
            Function = function;
            LocalCell = localCell;
            Direction = direction;
        }

        internal bool IsOnPerimeter(GridSize size)
        {
            if (LocalCell.X >= size.Width || LocalCell.Deck >= size.Height)
                return false;
            switch (Direction)
            {
                case GridDirection.Left: return LocalCell.X == 0;
                case GridDirection.Right: return LocalCell.X == size.Width - 1;
                case GridDirection.Down: return LocalCell.Deck == 0;
                case GridDirection.Up: return LocalCell.Deck == size.Height - 1;
                default: return false;
            }
        }
    }
}
