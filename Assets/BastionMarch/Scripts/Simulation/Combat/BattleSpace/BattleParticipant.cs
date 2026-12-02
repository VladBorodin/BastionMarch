using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Initial spatial state and identity of a battle participant.
    /// A participant can refer to an existing Bastion, but a module grid is optional.
    /// Position and side are fixed in the initial roster; movement is a later stage.
    /// </summary>
    public sealed class BattleParticipant
    {
        public Guid Id { get; }
        public Guid SideId { get; }
        public string Name { get; }
        public BattlePosition Position { get; }
        public Bastion Bastion { get; }

        public BattleParticipant(Guid id, Guid sideId, string name, BattlePosition position)
            : this(id, sideId, name, position, null)
        {
        }

        private BattleParticipant(Guid id, Guid sideId, string name, BattlePosition position, Bastion bastion)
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
        }

        public static BattleParticipant FromBastion(Bastion bastion, Guid sideId, BattlePosition position)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));

            return new BattleParticipant(bastion.Id, sideId, bastion.Name, position, bastion);
        }
    }
}
