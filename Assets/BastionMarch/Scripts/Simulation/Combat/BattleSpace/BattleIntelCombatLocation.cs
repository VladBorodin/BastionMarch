using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Disclosed spatial knowledge of a threat or event in battle coordinates.
    /// No coordinates (default), a point, or an uncertain area; never a
    /// synthetic center, resolved path, impact geometry or participant link.
    /// </summary>
    public readonly struct BattleIntelCombatLocation
    {
        public BattlePosition? Point { get; }
        public BattleBounds? Area { get; }

        private BattleIntelCombatLocation(BattlePosition? point, BattleBounds? area)
        {
            Point = point;
            Area = area;
        }

        public static BattleIntelCombatLocation Unknown => default;

        public static BattleIntelCombatLocation AtPoint(BattlePosition point) =>
            new BattleIntelCombatLocation(point, null);

        public static BattleIntelCombatLocation InArea(BattleBounds area)
        {
            if (area.Max.X <= area.Min.X || area.Max.Y <= area.Min.Y)
                throw new ArgumentException("Observed area must have positive dimensions.", nameof(area));

            return new BattleIntelCombatLocation(null, area);
        }
    }

    /// <summary>Disclosed provenance, not proof of detection or a confidence score.</summary>
    public enum BattleIntelCombatSource
    {
        Unspecified,
        Visual,
        Acoustic,
        Reconnaissance,
        OwnTelemetry,
        Combined
    }
}
