using System;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Turns;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// One own-side grid structure (bastion or base) and its battle-space pose. The envelope is optional:
    /// dimensions of the internal grid are not a substitute for battle geometry.
    /// No live Bastion, participant or local turn session is retained.
    /// </summary>
    public sealed class OwnedBattleBastionState
    {
        public Guid ParticipantId { get; }
        public BattleParticipantKind Kind { get; }
        public Guid SideId { get; }
        public BattlePosition Position { get; }
        public decimal? Width { get; }
        public decimal? Height { get; }
        public BattleFacing? Facing { get; }
        public bool HasGeometry => Width.HasValue;

        public BastionPresentationState Bastion { get; }
        public BrigadeTaskRosterPresentationState BrigadeTasks { get; }
        public OwnedWeaponRosterPresentationState WeaponRoster { get; }

        internal OwnedBattleBastionState(BattleParticipant participant, BastionTurnSession session)
        {
            if (participant == null || participant.Bastion == null)
                throw new ArgumentException("A bastion participant is required.", nameof(participant));

            if (session == null || !ReferenceEquals(session.Bastion, participant.Bastion))
                throw new ArgumentException("Local session does not match the bastion.", nameof(session));

            ParticipantId = participant.Id;
            Kind = participant.Kind;
            SideId = participant.SideId;
            Position = participant.Position;
            Width = participant.Geometry?.Width;
            Height = participant.Geometry?.Height;
            Facing = participant.Geometry?.Facing;
            Bastion = BastionPresentationStateFactory.Capture(participant.Bastion);
            BrigadeTasks = BrigadeTaskRosterPresentationState.Capture(session, Bastion);
            WeaponRoster = OwnedWeaponRosterPresentationState.Capture(participant.Bastion);
        }
    }
}
