using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Structural role in the battle space, not terrain, unit class,
    /// operational readiness or information disclosed to the enemy.
    /// </summary>
    public enum BattleParticipantKind
    {
        ExternalObject,
        MobileBastion,
        StationaryBase
    }

    /// <summary>
    /// Immutable spatial state and identity of a battle participant.
    /// A participant can refer to an existing Bastion, but a module grid is optional.
    /// Movement publishes a new spatial instance with the same identity and domain reference.
    /// </summary>
    public sealed class BattleParticipant
    {
        public Guid Id { get; }
        public BattleParticipantKind Kind { get; }
        public Guid SideId { get; }
        public string Name { get; }
        public BattlePosition Position { get; }
        // Scenario-assigned collision plane. Independent of deck height, sides and camera order.
        public int Plane { get; }
        public Bastion Bastion { get; }
        public BattleGeometry Geometry { get; }
        public bool HasGeometry => Geometry != null;
        public BattleMovementLimits MovementLimits { get; }

        public BattleParticipant(Guid id, Guid sideId, string name, BattlePosition position)
            : this(id, sideId, name, position, BattleParticipantKind.ExternalObject, null, null)
        {
        }

        public BattleParticipant(Guid id, Guid sideId, string name, BattlePosition position, BattleGeometry geometry)
            : this(id, sideId, name, position, BattleParticipantKind.ExternalObject, null, geometry ?? throw new ArgumentNullException(nameof(geometry)))
        {
        }

        private BattleParticipant(Guid id, Guid sideId, string name, BattlePosition position,
            BattleParticipantKind kind, Bastion bastion, BattleGeometry geometry, BattleMovementLimits movementLimits = null,
            int plane = 0)
        {
            if (id == Guid.Empty)
                throw new ArgumentException("Participant id cannot be empty.", nameof(id));

            if (sideId == Guid.Empty)
                throw new ArgumentException("Side id cannot be empty.", nameof(sideId));

            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Participant name cannot be empty.", nameof(name));

            Id = id;
            Kind = kind;
            SideId = sideId;
            Name = name;
            Position = position;
            Plane = plane;
            Bastion = bastion;
            Geometry = geometry;
            MovementLimits = movementLimits;
        }

        public static BattleParticipant FromBastion(Bastion bastion, Guid sideId, BattlePosition position)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));

            return new BattleParticipant(bastion.Id, sideId, bastion.Name, position, BattleParticipantKind.MobileBastion, bastion, null);
        }

        public static BattleParticipant FromBastion(Bastion bastion, Guid sideId, BattlePosition position, BattleGeometry geometry)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));

            if (geometry == null)
                throw new ArgumentNullException(nameof(geometry));

            return new BattleParticipant(bastion.Id, sideId, bastion.Name, position, BattleParticipantKind.MobileBastion, bastion, geometry);
        }

        /// <summary>
        /// A stationary grid structure uses the same module, power, crew,
        /// protection and local-session model as a bastion. No movement
        /// capability can be enabled by replacing its scenario limits.
        /// Its construction/module catalog is a separate rule set.
        /// </summary>
        public static BattleParticipant FromStationaryBase(Bastion structure, Guid sideId,
            BattlePosition position, BattleGeometry geometry)
        {
            if (structure == null)
                throw new ArgumentNullException(nameof(structure));
            if (geometry == null)
                throw new ArgumentNullException(nameof(geometry));

            return new BattleParticipant(structure.Id, sideId, structure.Name, position,
                BattleParticipantKind.StationaryBase, structure, geometry, new BattleMovementLimits(0m, 0m, 0m));
        }

        /// <summary>Assign a plane when preparing a scenario or arrival. Movement preserves it.</summary>
        public BattleParticipant WithPlane(int plane)
        {
            if (plane < 0)
                throw new ArgumentOutOfRangeException(nameof(plane));

            return new BattleParticipant(Id, SideId, Name, Position, Kind, Bastion, Geometry, MovementLimits, plane);
        }

        public BattleParticipant WithMovementLimits(BattleMovementLimits limits)
        {
            if (limits == null)
                throw new ArgumentNullException(nameof(limits));

            RequireGeometry();
            if (Kind == BattleParticipantKind.StationaryBase &&
                (limits.MaxForward != 0m || limits.MaxReverse != 0m || limits.MaxVertical != 0m))
                throw new InvalidOperationException("A stationary base cannot acquire movement limits.");

            return new BattleParticipant(Id, SideId, Name, Position, Kind, Bastion, Geometry, limits, Plane);
        }

        internal BattleParticipant WithPosition(BattlePosition position)
        {
            if (Kind == BattleParticipantKind.StationaryBase && position != Position)
                throw new InvalidOperationException("A stationary base cannot change its battle position.");

            return new BattleParticipant(Id, SideId, Name, position, Kind, Bastion, Geometry, MovementLimits, Plane);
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
