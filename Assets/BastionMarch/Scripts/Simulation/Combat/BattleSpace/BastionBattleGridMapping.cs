using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Maps the existing Bastion grid into the participant's local envelope.
    /// Reads live domain placement; owns no modules, crew or damage state.
    /// Cell dimensions and local grid origin are explicit game-space values.
    /// </summary>
    public sealed class BastionBattleGridMapping
    {
        public BattleParticipant Participant { get; }
        public decimal CellWidth { get; }
        public decimal DeckHeight { get; }
        public BattlePosition LocalGridOrigin { get; }
        public BattleBounds LocalGridBounds { get; }

        // Configured exterior anchors use the full local envelope, unlike
        // legacy launch points which may use an offset or partial grid.
        public bool CoversEntireEnvelope => LocalGridBounds.Min == default(BattlePosition) &&
            LocalGridBounds.Max == new BattlePosition(Participant.Geometry.Width, Participant.Geometry.Height);

        public BastionBattleGridMapping(
            BattleParticipant participant, decimal cellWidth, decimal deckHeight,
            BattlePosition localGridOrigin)
        {
            if (participant == null)
                throw new ArgumentNullException(nameof(participant));

            if (participant.Bastion == null || !participant.HasGeometry)
                throw new ArgumentException("Mapping requires a bastion participant with geometry.", nameof(participant));

            if (cellWidth <= 0m)
                throw new ArgumentOutOfRangeException(nameof(cellWidth));

            if (deckHeight <= 0m)
                throw new ArgumentOutOfRangeException(nameof(deckHeight));

            var max = new BattlePosition(
                localGridOrigin.X + participant.Bastion.Width * cellWidth,
                localGridOrigin.Y + participant.Bastion.DeckCount * deckHeight);

            if (!participant.Geometry.ContainsLocalPoint(localGridOrigin) || !participant.Geometry.ContainsLocalPoint(max))
                throw new ArgumentException("Internal grid must fit inside the local envelope.", nameof(localGridOrigin));

            Participant = participant;
            CellWidth = cellWidth;
            DeckHeight = deckHeight;
            LocalGridOrigin = localGridOrigin;
            LocalGridBounds = new BattleBounds(localGridOrigin, max);
        }

        // Spatial participants are immutable. Rebind to the current roster
        // after movement while preserving the explicit local grid layout.
        public BastionBattleGridMapping Rebind(BattleSpace space)
        {
            if (space == null)
                throw new ArgumentNullException(nameof(space));

            if (!space.TryGetParticipant(Participant.Id, out BattleParticipant current) ||
                !ReferenceEquals(current.Bastion, Participant.Bastion) || current.SideId != Participant.SideId)
                throw new ArgumentException("The original bastion participant is not present.", nameof(space));

            return new BastionBattleGridMapping(current, CellWidth, DeckHeight, LocalGridOrigin);
        }

        public BattleBounds GetCellLocalBounds(GridPosition position)
        {
            if (!Participant.Bastion.IsInsideGrid(position))
                throw new ArgumentOutOfRangeException(nameof(position));

            return GetLocalBounds(position, new GridSize(1, 1));
        }

        public bool TryGetModuleLocalBounds(Guid moduleId, out BattleBounds bounds)
        {
            bounds = default;

            if (!Participant.Bastion.TryGetModule(moduleId, out ModuleInstance module))
                return false;

            bounds = GetLocalBounds(module.Position, module.Definition.Size);
            return true;
        }

        public bool TryGetModuleBattleBounds(Guid moduleId, out BattleBounds bounds)
        {
            bounds = default;

            if (!TryGetModuleLocalBounds(moduleId, out BattleBounds localBounds))
                return false;

            bounds = ToBattleBounds(localBounds);
            return true;
        }

        // The entire occupied compartment is the known region, not an exact
        // position of individual crew members. Undeployed is not "outside".
        public bool TryGetBrigadeBattleBounds(Guid brigadeId, out BattleBounds bounds)
        {
            bounds = default;
            Bastion bastion = Participant.Bastion;

            if (!bastion.TryGetBrigade(brigadeId, out var brigade) || brigade.IsDisbanded ||
                !bastion.TryGetBrigadeLocation(brigadeId, out ModuleInstance module))
                return false;

            return TryGetModuleBattleBounds(module.Id, out bounds);
        }

        private BattleBounds GetLocalBounds(GridPosition position, GridSize size)
        {
            var min = new BattlePosition(
                LocalGridOrigin.X + position.X * CellWidth,
                LocalGridOrigin.Y + position.Deck * DeckHeight);

            var max = new BattlePosition(
                LocalGridOrigin.X + ((decimal)position.X + size.Width) * CellWidth,
                LocalGridOrigin.Y + ((decimal)position.Deck + size.Height) * DeckHeight);

            return new BattleBounds(min, max);
        }

        private BattleBounds ToBattleBounds(BattleBounds localBounds)
        {
            BattlePosition first = Participant.ToBattlePosition(localBounds.Min);
            BattlePosition second = Participant.ToBattlePosition(localBounds.Max);

            return new BattleBounds(
                new BattlePosition(Math.Min(first.X, second.X), Math.Min(first.Y, second.Y)),
                new BattlePosition(Math.Max(first.X, second.X), Math.Max(first.Y, second.Y)));
        }
    }
}
