using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Read-only preparation of simultaneous translations from one spatial snapshot.
    /// Optional read-only bastion propulsion assessment; no collision or terrain resolution.
    /// </summary>
    internal static class BattleMovementBatch
    {
        internal static BattleMovementResult Prepare(BattleSpace space, IEnumerable<BattleMoveRequest> requests,
            BrigadeWorkProfileCatalog propulsionProfiles = null,
            IReadOnlyDictionary<Guid, BastionPowerDistributionResult> powerDistributions = null)
        {
            BattleMoveRequest[] items = requests.ToArray();

            if (items.Any(item => item == null))
                throw new ArgumentException("Movement requests cannot contain null.", nameof(requests));

            if (items.Length == 0)
                return BattleMovementResult.Approved(space);

            var replacements = new Dictionary<Guid, BattleParticipant>();
            BattleMoveRequest[] ordered = items.OrderBy(item => item.ParticipantId).ToArray();

            // Validate duplicate claims before attempting any translation.
            for (int i = 1; i < ordered.Length; i++)
            {
                if (ordered[i - 1].ParticipantId == ordered[i].ParticipantId)
                    return BattleMovementResult.Rejected(space, BattleMovementFailureReason.DuplicateParticipant, ordered[i].ParticipantId);
            }

            foreach (BattleMoveRequest request in ordered)
            {
                Guid id = request.ParticipantId;

                if (!space.TryGetParticipant(id, out BattleParticipant participant))
                    return BattleMovementResult.Rejected(space, BattleMovementFailureReason.ParticipantNotFound, id);

                if (!participant.HasGeometry || participant.MovementLimits == null)
                    return BattleMovementResult.Rejected(space, BattleMovementFailureReason.MovementNotConfigured, id);

                if (!participant.MovementLimits.Allows(request))
                    return BattleMovementResult.Rejected(space, BattleMovementFailureReason.MovementLimitExceeded, id);

                if (propulsionProfiles != null && participant.Bastion != null)
                {
                    var distribution = powerDistributions == null ? null : powerDistributions[id];
                    var propulsion = BastionPropulsionAssessment.Calculate(participant.Bastion, propulsionProfiles, distribution);

                    if (!propulsion.CanMove)
                        return BattleMovementResult.Rejected(space, BattleMovementFailureReason.PropulsionUnavailable, id);

                    if (!participant.MovementLimits.Scale(propulsion.MovementRatio).Allows(request))
                        return BattleMovementResult.Rejected(space, BattleMovementFailureReason.PropulsionLimitExceeded, id);
                }

                decimal deltaX = participant.Geometry.Facing == BattleFacing.Right
                    ? request.LongitudinalDelta : -request.LongitudinalDelta;

                BattlePosition destination;

                try
                {
                    destination = new BattlePosition(participant.Position.X + deltaX,
                        participant.Position.Y + request.VerticalDelta);

                    // Ensure the translated geometry remains representable.
                    participant.Geometry.ToBattlePosition(destination, default);
                    participant.Geometry.ToBattlePosition(destination,
                        new BattlePosition(participant.Geometry.Width, participant.Geometry.Height));
                }
                catch (OverflowException)
                {
                    return BattleMovementResult.Rejected(space, BattleMovementFailureReason.CoordinateOverflow, id);
                }

                replacements.Add(id, participant.WithPosition(destination));
            }

            var nextSpace = new BattleSpace(space.Participants.Select(participant =>
                replacements.TryGetValue(participant.Id, out BattleParticipant replacement) ? replacement : participant));

            return BattleMovementResult.Approved(nextSpace);
        }
    }
}
