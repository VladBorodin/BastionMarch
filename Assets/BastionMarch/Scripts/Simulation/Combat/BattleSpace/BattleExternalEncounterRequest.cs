using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Abstract scenario risk for an existing external brigade in one phase.
    /// The caller supplies both probability and a deterministic sample; this
    /// contract neither discovers enemies nor consumes a random stream.
    /// </summary>
    public sealed class BattleExternalEncounterRequest
    {
        public Guid OwnerParticipantId { get; }
        public Guid BrigadeId { get; }
        public Guid ExternalParticipantId { get; }
        public decimal Probability { get; }
        public decimal Sample { get; }
        public int CasualtiesOnEncounter { get; }

        public BattleExternalEncounterRequest(Guid ownerParticipantId, Guid brigadeId, Guid externalParticipantId,
            decimal probability, decimal sample, int casualtiesOnEncounter)
        {
            if (ownerParticipantId == Guid.Empty)
                throw new ArgumentException("Owner id cannot be empty.", nameof(ownerParticipantId));

            if (brigadeId == Guid.Empty)
                throw new ArgumentException("Brigade id cannot be empty.", nameof(brigadeId));

            if (externalParticipantId == Guid.Empty || externalParticipantId == ownerParticipantId)
                throw new ArgumentException("Invalid external participant id.", nameof(externalParticipantId));

            if (probability < 0m || probability > 1m)
                throw new ArgumentOutOfRangeException(nameof(probability));

            if (sample < 0m || sample >= 1m)
                throw new ArgumentOutOfRangeException(nameof(sample));

            if (casualtiesOnEncounter < 0)
                throw new ArgumentOutOfRangeException(nameof(casualtiesOnEncounter));

            OwnerParticipantId = ownerParticipantId;
            BrigadeId = brigadeId;
            ExternalParticipantId = externalParticipantId;
            Probability = probability;
            Sample = sample;
            CasualtiesOnEncounter = casualtiesOnEncounter;
        }
    }
}
