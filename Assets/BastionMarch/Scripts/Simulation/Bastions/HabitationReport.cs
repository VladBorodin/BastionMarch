using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// Inter-battle design estimate in people, independent of the legacy crew capacity.
    /// Two equal watches can share beds. Comfort requires a personal berth, food and
    /// hygiene. Ventilation always serves both watches at once.
    /// </summary>
    public sealed class HabitationReport
    {
        public int Personnel { get; }
        public int Beds { get; }
        public int SleepCapacity => checked(Beds * 2);
        public int BedShortage { get; }
        public bool HasGalley { get; }
        public bool HasWashroom { get; }
        public bool HasLounge { get; }
        public bool HasUtility { get; }
        public int ComfortCapacity => HasGalley && HasWashroom ? Beds : 0;
        public int AirCapacity { get; }
        public int SupportedCapacity => Math.Min(ComfortCapacity, AirCapacity);
        public int ComfortMargin => ComfortCapacity - Personnel;
        public int AirMargin => AirCapacity - Personnel;
        public bool IsComfortable => Personnel <= SupportedCapacity;

        // A preview of extra amenities only. The report never applies a morale modifier.
        public int RestBonus => IsComfortable && Personnel > 0 ? (HasLounge ? 1 : 0) + (HasUtility ? 1 : 0) : 0;

        internal HabitationReport(IReadOnlyList<HabitationRoom> rooms, int firstShift, int secondShift, int airCapacity)
        {
            if (firstShift < 0)
                throw new ArgumentOutOfRangeException(nameof(firstShift));
            if (secondShift < 0)
                throw new ArgumentOutOfRangeException(nameof(secondShift));
            if (airCapacity < 0)
                throw new ArgumentOutOfRangeException(nameof(airCapacity));

            Personnel = checked(firstShift + secondShift);
            AirCapacity = airCapacity;
            foreach (var room in rooms)
            {
                if (room.Damaged)
                    continue;
                switch (room.Kind)
                {
                    case HabitationKind.Bunks: Beds = checked(Beds + room.Beds); break;
                    case HabitationKind.Galley: HasGalley = true; break;
                    case HabitationKind.Washroom: HasWashroom = true; break;
                    case HabitationKind.Lounge: HasLounge = true; break;
                    case HabitationKind.Utility: HasUtility = true; break;
                }
            }
            BedShortage = Math.Max(0, Math.Max(firstShift, secondShift) - Beds);
        }
    }
}
