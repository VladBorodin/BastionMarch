using System;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Immutable spatial presentation of an explicitly supplied own-side
    /// participant without a Bastion grid. Its dimensions are an envelope,
    /// not a hitbox, armor model or classification as infantry/vehicle.
    /// </summary>
    public sealed class OwnedExternalParticipantState
    {
        public Guid ParticipantId { get; }
        public Guid SideId { get; }
        public BattlePosition Position { get; }
        public decimal Width { get; }
        public decimal Height { get; }
        public BattleFacing Facing { get; }

        private OwnedExternalParticipantState(BattleParticipant participant)
        {
            ParticipantId = participant.Id;
            SideId = participant.SideId;
            Position = participant.Position;
            Width = participant.Geometry.Width;
            Height = participant.Geometry.Height;
            Facing = participant.Geometry.Facing;
        }

        // The caller supplies the scenario/roster's explicitly selected
        // external participant. Lack of a Bastion alone is not a unit type.
        // Enemy representations will have a separate intel-only contract.
        public static bool TryCapture(BattleParticipant participant, Guid viewingSideId,
            out OwnedExternalParticipantState state)
        {
            if (participant == null)
                throw new ArgumentNullException(nameof(participant));
            if (viewingSideId == Guid.Empty)
                throw new ArgumentException("Viewing side id cannot be empty.", nameof(viewingSideId));

            state = null;
            if (participant.SideId != viewingSideId || participant.Bastion != null || !participant.HasGeometry)
                return false;

            state = new OwnedExternalParticipantState(participant);
            return true;
        }
    }
}
