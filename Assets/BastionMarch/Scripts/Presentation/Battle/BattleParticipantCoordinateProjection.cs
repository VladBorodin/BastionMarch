using System;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Read-only envelope coordinates for one disclosed participant pose.
    /// A local point uses battle units, rear-to-front X and upward Y.
    /// The battle origin is the center of the lower edge. Mapping an observed
    /// pose does not establish visibility, authorization or a valid attack.
    /// </summary>
    public sealed class BattleParticipantCoordinateProjection
    {
        private readonly BattleGeometry _geometry;

        public Guid ParticipantId { get; }
        public BattlePosition Position { get; }
        public decimal Width => _geometry.Width;
        public decimal Height => _geometry.Height;
        public BattleFacing Facing => _geometry.Facing;
        public BattleContactFreshness? ObservationFreshness { get; }
        public int? ObservedTurnNumber { get; }
        public int? ObservedActionPhase { get; }

        private BattleParticipantCoordinateProjection(Guid participantId, BattlePosition position,
            decimal width, decimal height, BattleFacing facing, ObservedBattleContactState observation = null)
        {
            ParticipantId = participantId;
            Position = position;
            _geometry = new BattleGeometry(width, height, facing);
            ObservationFreshness = observation?.Freshness;
            ObservedTurnNumber = observation?.ObservedTurnNumber;
            ObservedActionPhase = observation?.ObservedActionPhase;
        }

        public static bool TryCreate(OwnedBattleBastionState state, out BattleParticipantCoordinateProjection projection)
        {
            projection = null;
            if (state == null || !state.HasGeometry)
                return false;

            projection = new BattleParticipantCoordinateProjection(state.ParticipantId, state.Position,
                state.Width.Value, state.Height.Value, state.Facing.Value);
            return true;
        }

        public static bool TryCreate(OwnedExternalParticipantState state, out BattleParticipantCoordinateProjection projection)
        {
            projection = null;
            if (state == null)
                return false;

            projection = new BattleParticipantCoordinateProjection(state.ParticipantId, state.Position,
                state.Width, state.Height, state.Facing);
            return true;
        }

        public static bool TryCreate(ObservedBattleContactState state, out BattleParticipantCoordinateProjection projection)
        {
            projection = null;
            if (state == null || !state.HasObservedGeometry)
                return false;

            projection = new BattleParticipantCoordinateProjection(state.ParticipantId, state.ObservedPosition,
                state.ObservedWidth.Value, state.ObservedHeight.Value, state.ObservedFacing.Value, state);
            return true;
        }

        public bool TryLocalToBattle(BattlePosition localPoint, out BattlePosition battlePoint)
        {
            battlePoint = default;
            if (!_geometry.ContainsLocalPoint(localPoint))
                return false;

            try
            {
                battlePoint = _geometry.ToBattlePosition(Position, localPoint);
                return true;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        public bool TryBattleToLocal(BattlePosition battlePoint, out BattlePosition localPoint)
        {
            localPoint = default;
            try
            {
                var point = _geometry.ToLocalPosition(Position, battlePoint);
                if (!_geometry.ContainsLocalPoint(point))
                    return false;

                localPoint = point;
                return true;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        public bool TryGetBattleBounds(out BattleBounds battleBounds) =>
            TryLocalBoundsToBattle(new BattleBounds(default, new BattlePosition(Width, Height)), out battleBounds);

        public bool TryLocalBoundsToBattle(BattleBounds localBounds, out BattleBounds battleBounds)
        {
            battleBounds = default;
            if (!HasPositiveDimensions(localBounds) ||
                !TryLocalToBattle(localBounds.Min, out var first) ||
                !TryLocalToBattle(localBounds.Max, out var second))
                return false;

            return TryOrderBounds(first, second, out battleBounds);
        }

        public bool TryBattleBoundsToLocal(BattleBounds battleBounds, out BattleBounds localBounds)
        {
            localBounds = default;
            if (!HasPositiveDimensions(battleBounds) ||
                !TryBattleToLocal(battleBounds.Min, out var first) ||
                !TryBattleToLocal(battleBounds.Max, out var second))
                return false;

            return TryOrderBounds(first, second, out localBounds);
        }

        private static bool HasPositiveDimensions(BattleBounds bounds) =>
            bounds.Max.X > bounds.Min.X && bounds.Max.Y > bounds.Min.Y;

        // Facing.Left reverses the order of the horizontal endpoints.
        private static bool TryOrderBounds(BattlePosition first, BattlePosition second, out BattleBounds bounds)
        {
            bounds = default;
            if (first.X == second.X || first.Y == second.Y)
                return false;

            bounds = new BattleBounds(
                new BattlePosition(Math.Min(first.X, second.X), Math.Min(first.Y, second.Y)),
                new BattlePosition(Math.Max(first.X, second.X), Math.Max(first.Y, second.Y)));
            return true;
        }
    }
}
