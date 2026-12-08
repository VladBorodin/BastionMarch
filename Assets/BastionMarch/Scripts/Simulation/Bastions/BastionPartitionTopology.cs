using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// Constructive internal partitions in the current layout, independent of
    /// traversal and protection state. Empty hull cells are separate compartments.
    /// </summary>
    public static class BastionPartitionTopology
    {
        public static bool IsPartition(Bastion bastion, GridBoundarySegment boundary)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));

            var first = boundary.CellA;
            var second = boundary.CellB;
            // Reject default or malformed segments before reading occupancy.
            long separation = Math.Abs((long)first.X - second.X) +
                Math.Abs((long)first.Deck - second.Deck);
            if (separation != 1L || !bastion.IsHullCell(first) || !bastion.IsHullCell(second))
                return false;

            bool firstOccupied = bastion.TryGetModuleAt(first, out var firstModule);
            bool secondOccupied = bastion.TryGetModuleAt(second, out var secondModule);
            return !firstOccupied || !secondOccupied || firstModule.Id != secondModule.Id;
        }

        /// <summary>
        /// Frozen topology of the supplied current layout. A later placement or
        /// removal requires a new capture; the returned keys never mutate.
        /// </summary>
        public static IReadOnlyList<GridBoundarySegment> Capture(Bastion bastion)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));

            var partitions = new List<GridBoundarySegment>();
            foreach (var cell in bastion.HullMask.EnumerateCells())
            {
                // Only right and up: every shared edge is visited once.
                AddIfPartition(bastion, partitions, cell, new GridPosition(cell.X + 1, cell.Deck));
                AddIfPartition(bastion, partitions, cell, new GridPosition(cell.X, cell.Deck + 1));
            }
            return Array.AsReadOnly(partitions.ToArray());
        }

        private static void AddIfPartition(Bastion bastion, List<GridBoundarySegment> partitions,
            GridPosition cell, GridPosition neighbor)
        {
            if (!bastion.IsHullCell(neighbor))
                return;

            var boundary = new GridBoundarySegment(cell, neighbor);
            if (IsPartition(bastion, boundary))
                partitions.Add(boundary);
        }
    }
}
