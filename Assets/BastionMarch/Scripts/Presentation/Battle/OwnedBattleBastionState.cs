using System;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// One own-side bastion and its battle-space pose. The envelope is optional:
    /// dimensions of the internal grid are not a substitute for battle geometry.
    /// No live Bastion, participant or local turn session is retained.
    /// </summary>
    public sealed class OwnedBattleBastionState
    {
        public Guid ParticipantId { get; }
        public Guid SideId { get; }
        public BattlePosition Position { get; }
        public decimal? Width { get; }
        public decimal? Height { get; }
        public BattleFacing? Facing { get; }
        public bool HasGeometry => Width.HasValue;

        public BastionPresentationState Bastion { get; }

        internal OwnedBattleBastionState(BattleParticipant participant)
        {
            if (participant == null || participant.Bastion == null)
                throw new ArgumentException("A bastion participant is required.", nameof(participant));

            ParticipantId = participant.Id;
            SideId = participant.SideId;
            Position = participant.Position;
            Width = participant.Geometry?.Width;
            Height = participant.Geometry?.Height;
            Facing = participant.Geometry?.Facing;
            Bastion = BastionPresentationStateFactory.Capture(participant.Bastion);
        }
    }
}
