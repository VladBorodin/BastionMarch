using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Initial battle roster, shared by every side.
    /// Membership and spatial state are read-only; Bastion references are live domain objects.
    /// This class neither advances time nor resolves movement or attacks.
    /// </summary>
    public sealed class BattleSpace
    {
        private readonly Dictionary<Guid, BattleParticipant> _participantsById = new();

        public IReadOnlyList<BattleParticipant> Participants { get; }
        public int ParticipantCount => Participants.Count;

        public BattleSpace(IEnumerable<BattleParticipant> participants)
        {
            if (participants == null)
                throw new ArgumentNullException(nameof(participants));

            foreach (BattleParticipant participant in participants)
            {
                if (participant == null)
                    throw new ArgumentException("Participants cannot contain null.", nameof(participants));

                if (_participantsById.ContainsKey(participant.Id))
                    throw new ArgumentException("Duplicate participant id.", nameof(participants));

                _participantsById.Add(participant.Id, participant);
            }

            if (_participantsById.Count == 0)
                throw new ArgumentException("Battle space requires at least one participant.", nameof(participants));

            Participants = Array.AsReadOnly(_participantsById.Values.OrderBy(item => item.Id).ToArray());
        }

        public bool TryGetParticipant(Guid participantId, out BattleParticipant participant)
        {
            return _participantsById.TryGetValue(participantId, out participant);
        }

        public double GetDistance(Guid sourceId, Guid targetId)
        {
            if (!TryGetParticipant(sourceId, out BattleParticipant source))
                throw new KeyNotFoundException("Source participant was not found.");

            if (!TryGetParticipant(targetId, out BattleParticipant target))
                throw new KeyNotFoundException("Target participant was not found.");

            return source.Position.DistanceTo(target.Position);
        }
    }
}
