using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Prepares end-of-phase membership changes for standalone participants.
    /// Bastion membership is fixed until dynamic local-session ownership exists.
    /// This does not create, transfer, destroy or restore underlying domain entities.
    /// </summary>
    internal static class BattleRosterBatch
    {
        internal static BattleRosterChangeResult Prepare(BattleSpace space, BattleParticipant[] arrivals, Guid[] departures)
        {
            if (arrivals.Length == 0 && departures.Length == 0)
                return BattleRosterChangeResult.Approved(space);

            var arrivalIds = new HashSet<Guid>();
            var departureIds = new HashSet<Guid>();

            foreach (BattleParticipant participant in arrivals.OrderBy(item => item.Id))
            {
                if (!arrivalIds.Add(participant.Id))
                    return BattleRosterChangeResult.Rejected(space, BattleRosterFailureReason.DuplicateArrival, participant.Id);
            }

            foreach (Guid id in departures.OrderBy(item => item))
            {
                if (!departureIds.Add(id))
                    return BattleRosterChangeResult.Rejected(space, BattleRosterFailureReason.DuplicateDeparture, id);

                if (arrivalIds.Contains(id))
                    return BattleRosterChangeResult.Rejected(space, BattleRosterFailureReason.ConflictingChange, id);
            }

            foreach (BattleParticipant participant in arrivals.OrderBy(item => item.Id))
            {
                if (participant.Bastion != null)
                    return BattleRosterChangeResult.Rejected(space, BattleRosterFailureReason.BastionMembershipFixed, participant.Id);

                if (space.TryGetParticipant(participant.Id, out _))
                    return BattleRosterChangeResult.Rejected(space, BattleRosterFailureReason.ParticipantAlreadyPresent, participant.Id);
            }

            foreach (Guid id in departures.OrderBy(item => item))
            {
                if (!space.TryGetParticipant(id, out BattleParticipant participant))
                    return BattleRosterChangeResult.Rejected(space, BattleRosterFailureReason.ParticipantNotFound, id);

                if (participant.Bastion != null)
                    return BattleRosterChangeResult.Rejected(space, BattleRosterFailureReason.BastionMembershipFixed, id);
            }

            if (space.ParticipantCount == departures.Length && arrivals.Length == 0)
                return BattleRosterChangeResult.Rejected(space, BattleRosterFailureReason.EmptyRoster);

            var nextSpace = new BattleSpace(space.Participants.Where(item => !departureIds.Contains(item.Id)).Concat(arrivals));
            return BattleRosterChangeResult.Approved(nextSpace);
        }
    }
}
