using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions.State;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Complement of the configured opening intervals in one canonical partition.
    /// Geometry only, independent of cover integrity, passage state and armor.
    /// Legacy snapshots can contain overlapping intervals; merge them here.
    /// </summary>
    internal static class PartitionBoundaryIntervals
    {
        internal static IEnumerable<(decimal Start, decimal End)> Solid(IEnumerable<PassagePresentationState> passages)
        {
            decimal cursor = 0m;
            foreach (var opening in passages.Where(item => item.HasConfiguredOpening)
                .OrderBy(item => item.StartOffset.Value))
            {
                if (cursor < opening.StartOffset.Value)
                    yield return (cursor, opening.StartOffset.Value);
                cursor = Math.Max(cursor, opening.EndOffset.Value);
            }
            if (cursor < 1m)
                yield return (cursor, 1m);
        }
    }
}
