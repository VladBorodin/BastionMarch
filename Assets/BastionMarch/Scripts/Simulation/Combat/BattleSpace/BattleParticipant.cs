using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Immutable spatial state and identity of a battle participant.
    /// A participant can refer to an existing Bastion, but a module grid is optional.
    /// Movement publishes a new spatial instance with the same identity and domain reference.
    /// </summary>
    public sealed class BattleParticipant
    {
        public Guid Id { get; }
        public Guid SideId { get; }
        public string Name { get; }
        public BattlePosition Position { get; }
        public Bastion Bastion { get; }
        public BattleGeometry Geometry { get; }
        public bool HasGeometry => Geometry != null;
        public BattleMovementLimits MovementLimits { get; }

        public BattleParticipant(Guid id, Guid sideId, string name, BattlePosition position)
            : this(id, sideId, name, position, null, null)
        {
        }

        public BattleParticipant(Guid id, Guid sideId, string name, BattlePosition position, BattleGeometry geometry)
            : this(id, sideId, name, position, null, geometry ?? throw new ArgumentNullException(nameof(geometry)))
        {
        }

        private BattleParticipant(Guid id, Guid sideId, string name, BattlePosition position, Bastion bastion, BattleGeometry geometry, BattleMovementLimits movementLimits = null)
        {
            if (id == Guid.Empty)
                throw new ArgumentException("Participant id cannot be empty.", nameof(id));

            if (sideId == Guid.Empty)
                throw new ArgumentException("Side id cannot be empty.", nameof(sideId));

            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Participant name cannot be empty.", nameof(name));

            Id = id;
            SideId = sideId;
            Name = name;
            Position = position;
            Bastion = bastion;
            Geometry = geometry;
            MovementLimits = movementLimits;
        }

        public static BattleParticipant FromBastion(Bastion bastion, Guid sideId, BattlePosition position)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));

            return new BattleParticipant(bastion.Id, sideId, bastion.Name, position, bastion, null);
        }

        public static BattleParticipant FromBastion(Bastion bastion, Guid sideId, BattlePosition position, BattleGeometry geometry)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));

            if (geometry == null)
                throw new ArgumentNullException(nameof(geometry));

            return new BattleParticipant(bastion.Id, sideId, bastion.Name, position, bastion, geometry);
        }

        public BattleParticipant WithMovementLimits(BattleMovementLimits limits)
        {
            if (limits == null)
                throw new ArgumentNullException(nameof(limits));

            RequireGeometry();
            return new BattleParticipant(Id, SideId, Name, Position, Bastion, Geometry, limits);
        }

        internal BattleParticipant WithPosition(BattlePosition position)
        {
            return new BattleParticipant(Id, SideId, Name, position, Bastion, Geometry, MovementLimits);
        }

        public BattlePosition ToBattlePosition(BattlePosition localPoint)
        {
            return RequireGeometry().ToBattlePosition(Position, localPoint);
        }

        public BattlePosition ToLocalPosition(BattlePosition battlePoint)
        {
            return RequireGeometry().ToLocalPosition(Position, battlePoint);
        }

        public bool ContainsBattlePoint(BattlePosition battlePoint)
        {
            BattleGeometry geometry = RequireGeometry();
            return geometry.ContainsLocalPoint(geometry.ToLocalPosition(Position, battlePoint));
        }

        private BattleGeometry RequireGeometry()
        {
            return Geometry ?? throw new InvalidOperationException("Participant geometry is not configured.");
        }
    }
}
