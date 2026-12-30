using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Bastions
{
    public enum HabitationKind { Bunks, Galley, Washroom, Lounge, Utility }

    public sealed class HabitationRoom
    {
        public HabitationKind Kind { get; }
        public GridPosition Position { get; }
        public int Width { get; }
        public int Height { get; }
        public bool Dedicated { get; }
        public bool Insulated { get; }
        public bool Damaged { get; internal set; }
        public int RepairCost => Damaged ? 1 : 0;
        public int InstalledBeds { get; }
        public int Beds => Damaged ? 0 : InstalledBeds;

        internal HabitationRoom(HabitationKind kind, GridPosition position, bool insulated,
            bool damaged, ModuleDefinition quarters = null)
        {
            Kind = kind;
            Position = position;
            Insulated = insulated;
            Damaged = damaged;
            Width = quarters?.Size.Width ?? 1;
            Height = quarters?.Size.Height ?? 1;
            Dedicated = quarters != null;
            // Each berth visible in the cutaway represents four in depth, including itself.
            if (kind == HabitationKind.Bunks)
            {
                int visible = 2;
                if (quarters != null && quarters.TryGetFeature<CrewAccommodationFeatureDefinition>(out var accommodation))
                    visible = accommodation.BerthCount;
                InstalledBeds = checked(visible * 4);
            }
        }
    }

    /// <summary>
    /// A separate use of depth behind the crew's front passage. Never installs a module,
    /// creates a door, claims a work post, advances time or relocates personnel.
    /// </summary>
    public sealed class HabitationPlan
    {
        private readonly Dictionary<GridPosition, HabitationRoom> _byCell = new();
        public IReadOnlyList<HabitationRoom> Rooms { get; }

        private HabitationPlan(List<HabitationRoom> rooms)
        {
            Rooms = rooms.AsReadOnly();
            foreach (var room in rooms)
                for (int deck = 0; deck < room.Height; deck++)
                    for (int x = 0; x < room.Width; x++)
                        _byCell.Add(new GridPosition(room.Position.X + x, room.Position.Deck + deck), room);
        }

        public HabitationRoom RoomAt(GridPosition cell) =>
            _byCell.TryGetValue(cell, out var room) ? room : null;

        public bool TryDamage(GridPosition cell)
        {
            var room = RoomAt(cell);
            if (room == null || room.Damaged)
                return false;
            room.Damaged = true;
            return true;
        }

        /// <summary>One unit of work completes the repair. No partial work is spent on failure.</summary>
        public bool TryRepair(GridPosition cell, int availableWork = 1)
        {
            var room = RoomAt(cell);
            if (room == null || !room.Damaged || availableWork < room.RepairCost)
                return false;
            room.Damaged = false;
            return true;
        }

        public HabitationReport Assess(int firstShift, int secondShift, int airCapacity) =>
            new HabitationReport(Rooms, firstShift, secondShift, airCapacity);

        public HabitationSnapshot Capture() => new HabitationSnapshot
        {
            Version = HabitationSnapshot.CurrentVersion,
            Rooms = Rooms.Select(room => new HabitationSnapshot.Entry
            {
                X = room.Position.X, Deck = room.Position.Deck,
                Width = room.Width, Height = room.Height,
                Dedicated = room.Dedicated, Kind = room.Kind, Damaged = room.Damaged
            }).ToArray()
        };

        /// <summary>
        /// Build once per design. Insulation is an explicit construction assumption, never
        /// inferred from armor or a closed door. It only clears a thermal/noise warning.
        /// </summary>
        public static HabitationPlan Create(Bastion hull, bool insulated = false, HabitationSnapshot previous = null)
        {
            if (hull == null)
                throw new ArgumentNullException(nameof(hull));

            var saved = HabitationSnapshot.Index(previous);
            var rooms = new List<HabitationRoom>();
            var shared = new List<(GridPosition cell, bool insulated)>();
            var ladders = new HashSet<GridPosition>();
            foreach (var passage in hull.Passages)
                if (passage.Boundary.IsVerticalPassage)
                {
                    ladders.Add(passage.Boundary.CellA);
                    ladders.Add(passage.Boundary.CellB);
                }

            // HullMask supplies stable (deck, x) order. An unsafe far end disqualifies
            // the entire dedicated room. Its other cells never return to the shared pool.
            foreach (var cell in hull.HullMask.EnumerateCells())
            {
                var preview = BastionHabitationPreview.Assess(hull, cell);
                if (preview.Space == HabitationSpace.SharedDepth && !ladders.Contains(cell) &&
                    Allowed(preview.Restrictions, insulated))
                {
                    shared.Add((cell, preview.Restrictions != HabitationRestriction.None));
                    continue;
                }

                if (preview.Space != HabitationSpace.ExistingQuarters ||
                    !hull.TryGetModuleAt(cell, out var module) || module.Position != cell ||
                    !EligibleQuarters(hull, module, ladders, insulated, out bool needsInsulation))
                    continue;

                bool damaged = saved.TryGetValue(cell, out var entry) && entry.Dedicated &&
                    entry.Width == module.Definition.Size.Width && entry.Height == module.Definition.Size.Height &&
                    entry.Kind == HabitationKind.Bunks && entry.Damaged;
                rooms.Add(new HabitationRoom(HabitationKind.Bunks, cell, needsInsulation, damaged, module.Definition));
            }

            // Keep each surviving service at its address. New or freed cells supply missing
            // services first. On a small hull without dedicated quarters, reserve sleep first.
            var services = new List<HabitationKind>
            {
                HabitationKind.Galley, HabitationKind.Washroom, HabitationKind.Lounge, HabitationKind.Utility
            };
            int serviceCount = Math.Min(services.Count, Math.Max(0, shared.Count - (rooms.Count == 0 ? 1 : 0)));
            services.RemoveRange(serviceCount, services.Count - serviceCount);
            int bunks = shared.Count - serviceCount;
            var assigned = new HabitationKind?[shared.Count];
            for (int i = 0; i < shared.Count; i++)
            {
                var cell = shared[i].cell;
                if (!saved.TryGetValue(cell, out var entry) || entry.Dedicated || entry.Width != 1 || entry.Height != 1)
                    continue;
                if (entry.Kind == HabitationKind.Bunks && bunks > 0)
                    bunks--;
                else if (!services.Remove(entry.Kind))
                    continue;
                assigned[i] = entry.Kind;
            }

            int next = 0;
            for (int i = 0; i < shared.Count; i++)
            {
                var slot = shared[i];
                var kind = assigned[i] ?? (next < services.Count ? services[next++] : HabitationKind.Bunks);
                bool damaged = assigned[i].HasValue && saved[slot.cell].Damaged;
                rooms.Add(new HabitationRoom(kind, slot.cell, slot.insulated, damaged));
            }
            return new HabitationPlan(rooms);
        }

        private static bool Allowed(HabitationRestriction restrictions, bool insulated) =>
            restrictions == HabitationRestriction.None ||
            (insulated && restrictions == HabitationRestriction.CheckInsulation);

        private static bool EligibleQuarters(Bastion hull, ModuleInstance module,
            HashSet<GridPosition> ladders, bool insulated, out bool needsInsulation)
        {
            needsInsulation = false;
            var size = module.Definition.Size;
            for (int deck = 0; deck < size.Height; deck++)
                for (int x = 0; x < size.Width; x++)
                {
                    var cell = new GridPosition(module.Position.X + x, module.Position.Deck + deck);
                    var preview = BastionHabitationPreview.Assess(hull, cell);
                    if (preview.Space != HabitationSpace.ExistingQuarters || ladders.Contains(cell) ||
                        !Allowed(preview.Restrictions, insulated))
                        return false;
                    needsInsulation |= preview.Restrictions == HabitationRestriction.CheckInsulation;
                }
            return true;
        }
    }

    /// <summary>Portable per-design save data. No runtime GUIDs, mutable module references,
    /// trusted capacities or derived safety flags cross the save boundary.</summary>
    [Serializable]
    public sealed class HabitationSnapshot
    {
        internal const int CurrentVersion = 1;
        public int Version;
        public Entry[] Rooms;

        [Serializable]
        public struct Entry
        {
            public int X, Deck, Width, Height;
            public bool Dedicated;
            public HabitationKind Kind;
            public bool Damaged;
        }

        internal static Dictionary<GridPosition, Entry> Index(HabitationSnapshot snapshot)
        {
            var index = new Dictionary<GridPosition, Entry>();
            if (snapshot?.Version != CurrentVersion || snapshot.Rooms == null)
                return index;

            foreach (var room in snapshot.Rooms)
            {
                var position = new GridPosition(room.X, room.Deck);
                if (index.ContainsKey(position))
                {
                    index.Clear();
                    break;
                }
                index.Add(position, room);
            }
            return index;
        }
    }
}
