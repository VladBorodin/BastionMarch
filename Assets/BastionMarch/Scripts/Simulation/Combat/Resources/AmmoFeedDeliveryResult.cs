namespace BastionMarch.Simulation.Combat.Resources
{
    public sealed class AmmoFeedDeliveryResult
    {
        public AmmoFeedDeliveryStatus Status { get; }
        public AmmoFeedLineFailureReason LineFailure { get; }
        public CombatResourceBatchFailureReason BatchFailure { get; }

        public bool PhaseProgressed =>
            Status == AmmoFeedDeliveryStatus.Progressed ||
            Status == AmmoFeedDeliveryStatus.Delivered;

        internal AmmoFeedDeliveryResult(
            AmmoFeedDeliveryStatus status,
            AmmoFeedLineFailureReason lineFailure = AmmoFeedLineFailureReason.None,
            CombatResourceBatchFailureReason batchFailure = CombatResourceBatchFailureReason.None)
        {
            Status = status;
            LineFailure = lineFailure;
            BatchFailure = batchFailure;
        }
    }
}
