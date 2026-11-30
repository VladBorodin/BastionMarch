namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Read-only delivery estimate. Does NOT authorize immediate commit of an
    /// AmmoSupplyRequest: transit, phase scheduling and throughput are future work.
    /// </summary>
    public sealed class AmmoFeedLineAssessment
    {
        public AmmoFeedLineFailureReason FailureReason { get; }
        public bool IsAllowed => FailureReason == AmmoFeedLineFailureReason.None;
        public int DeliveryPhases { get; }

        internal AmmoFeedLineAssessment(AmmoFeedLineFailureReason reason, int deliveryPhases)
        {
            FailureReason = reason;
            DeliveryPhases = deliveryPhases;
        }
    }
}
