using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Immutable design of a dedicated ammunition feed line between a store
    /// and one mount. Waypoints describe a line through grid cells, NOT a crew
    /// route. A horizontal or vertical step counts as one unit of distance.
    /// </summary>
    public sealed class AmmoFeedLineDefinition
    {
        public string LineKey { get; }
        public Guid SourceModuleId { get; }
        public Guid DestinationModuleId { get; }
        public string DestinationMountKey { get; }
        public IReadOnlyList<GridPosition> RouteCells { get; }
        public int LengthCells => RouteCells.Count - 1;
        public int SpeedCellsPerActionPhase { get; }
        public int RepairWorkPhases { get; }

        public int DeliveryPhases =>
            1 + (LengthCells - 1) / SpeedCellsPerActionPhase;

        public AmmoFeedLineDefinition(
            string lineKey,
            Guid sourceModuleId,
            Guid destinationModuleId,
            string destinationMountKey,
            IEnumerable<GridPosition> routeCells,
            int speedCellsPerActionPhase,
            int repairWorkPhases)
        {
            if (string.IsNullOrWhiteSpace(lineKey))
                throw new ArgumentException("Line key is required.", nameof(lineKey));
            if (sourceModuleId == Guid.Empty)
                throw new ArgumentException("Source module id is required.", nameof(sourceModuleId));
            if (destinationModuleId == Guid.Empty)
                throw new ArgumentException("Destination module id is required.", nameof(destinationModuleId));
            if (sourceModuleId == destinationModuleId)
                throw new ArgumentException("A feed line must connect different modules.", nameof(destinationModuleId));
            if (string.IsNullOrWhiteSpace(destinationMountKey))
                throw new ArgumentException("Mount key is required.", nameof(destinationMountKey));
            if (routeCells == null)
                throw new ArgumentNullException(nameof(routeCells));
            if (speedCellsPerActionPhase <= 0)
                throw new ArgumentOutOfRangeException(nameof(speedCellsPerActionPhase));
            if (repairWorkPhases <= 0)
                throw new ArgumentOutOfRangeException(nameof(repairWorkPhases));

            GridPosition[] cells = routeCells.ToArray();
            if (cells.Length < 2)
                throw new ArgumentException("A line must contain at least two route cells.", nameof(routeCells));

            var visited = new HashSet<GridPosition>();
            foreach (GridPosition cell in cells)
            {
                if (!visited.Add(cell))
                    throw new ArgumentException("A feed line cannot visit a grid cell twice.", nameof(routeCells));
            }
            for (int i = 1; i < cells.Length; i++)
            {
                long dx = Math.Abs((long)cells[i].X - cells[i - 1].X);
                long dd = Math.Abs((long)cells[i].Deck - cells[i - 1].Deck);
                if (dx + dd != 1)
                    throw new ArgumentException("Feed line cells must be cardinally adjacent.", nameof(routeCells));
            }

            LineKey = lineKey;
            SourceModuleId = sourceModuleId;
            DestinationModuleId = destinationModuleId;
            DestinationMountKey = destinationMountKey;
            RouteCells = new ReadOnlyCollection<GridPosition>(cells);
            SpeedCellsPerActionPhase = speedCellsPerActionPhase;
            RepairWorkPhases = repairWorkPhases;
        }
    }
}
