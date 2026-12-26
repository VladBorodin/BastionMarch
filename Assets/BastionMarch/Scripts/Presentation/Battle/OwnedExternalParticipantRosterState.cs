using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// A complete, immutable roster for one viewing side. The caller supplies
    /// the explicitly designated external participants, not a classification
    /// inferred from absence of a module grid. No enemy truth is retained.
    /// </summary>
    public sealed class OwnedExternalParticipantRosterState
    {
        public Guid ViewingSideId { get; }
        public IReadOnlyList<OwnedExternalParticipantState> Participants { get; }

        private OwnedExternalParticipantRosterState(Guid viewingSideId,
            List<OwnedExternalParticipantState> participants)
        {
            ViewingSideId = viewingSideId;
            Participants = participants.AsReadOnly();
        }

        public static OwnedExternalParticipantRosterState Capture(Guid viewingSideId,
            IEnumerable<BattleParticipant> externalParticipants)
        {
            if (viewingSideId == Guid.Empty)
                throw new ArgumentException("Viewing side id cannot be empty.", nameof(viewingSideId));
            if (externalParticipants == null)
                throw new ArgumentNullException(nameof(externalParticipants));

            var states = new List<OwnedExternalParticipantState>();
            var ids = new HashSet<Guid>();

            foreach (var participant in externalParticipants)
            {
                if (participant == null)
                    throw new ArgumentException("External roster contains null.", nameof(externalParticipants));

                if (!OwnedExternalParticipantState.TryCapture(participant, viewingSideId, out var state))
                    continue;

                // Only disclosed own-side IDs participate in validation.
                if (!ids.Add(state.ParticipantId))
                    throw new ArgumentException("Duplicate owned external participant.", nameof(externalParticipants));

                states.Add(state);
            }

            states.Sort((left, right) => left.ParticipantId.CompareTo(right.ParticipantId));
            return new OwnedExternalParticipantRosterState(viewingSideId, states);
        }
    }
}
