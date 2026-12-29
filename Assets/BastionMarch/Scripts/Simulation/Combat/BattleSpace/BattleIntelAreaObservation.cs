using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Disclosed provenance, not a sensor simulation or a confidence score.
    /// </summary>
    public enum BattleIntelAreaSource
    {
        Unspecified,
        Acoustic,
        Reconnaissance,
        Visual,
        Combined
    }

    /// <summary>
    /// A side's suspected region in shared battle coordinates. The area may
    /// contain no target or multiple targets; its bounds are not a hitbox.
    /// AreaId identifies a disclosed intel track, not a hidden participant.
    /// The producer owns its identity, extent, age and disclosed provenance.
    /// </summary>
    public sealed class BattleIntelAreaObservation
    {
        public Guid AreaId { get; }
        public int Plane { get; }
        public BattleBounds Bounds { get; }
        public int ObservedTurnNumber { get; }
        public int ObservedActionPhase { get; }
        public BattleIntelAreaSource Source { get; }

        public BattleIntelAreaObservation(Guid areaId, BattleBounds bounds,
            int observedTurnNumber, int observedActionPhase,
            BattleIntelAreaSource source = BattleIntelAreaSource.Unspecified, int plane = 0)
        {
            if (areaId == Guid.Empty)
                throw new ArgumentException("Intel area id cannot be empty.", nameof(areaId));

            // A default BattleBounds value bypasses the struct constructor.
            if (bounds.Max.X <= bounds.Min.X || bounds.Max.Y <= bounds.Min.Y)
                throw new ArgumentException("Intel area must have positive dimensions.", nameof(bounds));

            if (observedTurnNumber < 1)
                throw new ArgumentOutOfRangeException(nameof(observedTurnNumber));
            if (observedActionPhase < 1)
                throw new ArgumentOutOfRangeException(nameof(observedActionPhase));
            if (!Enum.IsDefined(typeof(BattleIntelAreaSource), source))
                throw new ArgumentOutOfRangeException(nameof(source));

            if (plane < 0)
                throw new ArgumentOutOfRangeException(nameof(plane));

            Plane = plane;
            AreaId = areaId;
            Bounds = bounds;
            ObservedTurnNumber = observedTurnNumber;
            ObservedActionPhase = observedActionPhase;
            Source = source;
        }
    }
}
