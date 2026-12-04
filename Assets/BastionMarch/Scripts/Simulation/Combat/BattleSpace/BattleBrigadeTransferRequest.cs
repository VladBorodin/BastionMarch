using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Scenario-level request for one end-of-phase brigade placement transition.
    /// Arrival coordinates are explicit; access routes and reception range are not yet modeled.
    /// The brigade remains owned by its Bastion, not by the spatial participant.
    /// </summary>
    public sealed class BattleBrigadeTransferRequest
    {
        public BattleBrigadeTransferKind Kind { get; }
        public Guid OwnerParticipantId { get; }
        public Guid BrigadeId { get; }
        public Guid ExternalParticipantId { get; }
        public Guid? ModuleId { get; }
        public BattleParticipant Arrival { get; }

        private BattleBrigadeTransferRequest(BattleBrigadeTransferKind kind, Guid ownerParticipantId,
            Guid brigadeId, Guid externalParticipantId, Guid? moduleId, BattleParticipant arrival)
        {
            if (ownerParticipantId == Guid.Empty)
                throw new ArgumentException("Owner participant id cannot be empty.", nameof(ownerParticipantId));

            if (brigadeId == Guid.Empty)
                throw new ArgumentException("Brigade id cannot be empty.", nameof(brigadeId));

            if (externalParticipantId == Guid.Empty || externalParticipantId == ownerParticipantId)
                throw new ArgumentException("Invalid external participant id.", nameof(externalParticipantId));

            if (moduleId == Guid.Empty)
                throw new ArgumentException("Module id cannot be empty.", nameof(moduleId));

            Kind = kind;
            OwnerParticipantId = ownerParticipantId;
            BrigadeId = brigadeId;
            ExternalParticipantId = externalParticipantId;
            ModuleId = moduleId;
            Arrival = arrival;
        }

        public static BattleBrigadeTransferRequest Send(Guid ownerParticipantId, Guid brigadeId, Guid sourceModuleId, BattleParticipant arrival)
        {
            if (arrival == null)
                throw new ArgumentNullException(nameof(arrival));

            return new BattleBrigadeTransferRequest(BattleBrigadeTransferKind.Send, ownerParticipantId, brigadeId, arrival.Id, sourceModuleId, arrival);
        }

        public static BattleBrigadeTransferRequest Return(Guid ownerParticipantId, Guid brigadeId, Guid externalParticipantId, Guid targetModuleId)
        {
            return new BattleBrigadeTransferRequest(BattleBrigadeTransferKind.Return, ownerParticipantId, brigadeId, externalParticipantId, targetModuleId, null);
        }

        public static BattleBrigadeTransferRequest CompleteLoss(Guid ownerParticipantId, Guid brigadeId, Guid externalParticipantId)
        {
            return new BattleBrigadeTransferRequest(BattleBrigadeTransferKind.CompleteLoss, ownerParticipantId, brigadeId, externalParticipantId, null, null);
        }
    }
}
