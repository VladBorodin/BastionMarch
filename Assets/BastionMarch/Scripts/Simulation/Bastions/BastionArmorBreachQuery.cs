using System;

namespace BastionMarch.Simulation.Bastions
{
    public enum BastionArmorBreachStatus
    {
        BoundaryUnavailable,
        BaseLayerNotConfigured,
        Intact,
        Damaged,
        Breached
    }

    /// <summary>Frozen state of the protective stack, not a path or traversal
    /// assessment. A declared opening has independent protection semantics.</summary>
    public sealed class BastionArmorBreachSnapshot
    {
        public Guid BastionId { get; }
        public BastionHullFace? ExteriorFace { get; }
        public GridBoundarySegment? Partition { get; }
        public ArmorLayerState BaseLayer { get; }
        public ArmorLayerState AdditionalLayer { get; }
        public bool HasOpening { get; }
        public BastionEmergencySealState EmergencySeal { get; }
        public BastionArmorBreachStatus Status { get; }
        public bool IsBreached => Status == BastionArmorBreachStatus.Breached;
        // Local repair status only. Not a complete environmental flow assessment.
        public bool IsEmergencySealed => IsBreached && !HasOpening &&
            EmergencySeal != null && !EmergencySeal.IsDestroyed;

        internal BastionArmorBreachSnapshot(Guid bastionId, BastionHullFace? exteriorFace,
            GridBoundarySegment? partition, bool boundaryExists, ArmorLayerState baseLayer = null,
            ArmorLayerState additionalLayer = null, bool hasOpening = false,
            BastionEmergencySealState emergencySeal = null)
        {
            BastionId = bastionId;
            ExteriorFace = exteriorFace;
            Partition = partition;
            BaseLayer = baseLayer;
            AdditionalLayer = additionalLayer;
            HasOpening = hasOpening;
            EmergencySeal = emergencySeal;
            Status = !boundaryExists ? BastionArmorBreachStatus.BoundaryUnavailable
                : baseLayer == null ? BastionArmorBreachStatus.BaseLayerNotConfigured
                : baseLayer.IsDestroyed && (additionalLayer == null || additionalLayer.IsDestroyed)
                    ? BastionArmorBreachStatus.Breached
                : baseLayer.IsIntact && (additionalLayer == null || additionalLayer.IsIntact)
                    ? BastionArmorBreachStatus.Intact
                : BastionArmorBreachStatus.Damaged;
        }
    }

    /// <summary>Derives armor breaches from the current local integrity; no
    /// second registry or mutable breach flag. Even a breached stack does not
    /// establish an open passage, cover state, or successful impact delivery.</summary>
    public static class BastionArmorBreachQuery
    {
        public static BastionArmorBreachSnapshot AssessExterior(Bastion bastion, BastionHullFace face)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));
            if (!bastion.HullMask.IsExteriorFace(face))
                return new BastionArmorBreachSnapshot(bastion.Id, face, null, false);

            bastion.TryGetBaseArmor(face, out var armor);
            bastion.TryGetAdditionalArmorPlate(face, out var plate);
            bastion.TryGetEmergencySeal(face, out var seal);
            return new BastionArmorBreachSnapshot(bastion.Id, face, null, true, armor, plate,
                bastion.GetExteriorOpenings(face).Count != 0, seal);
        }

        public static BastionArmorBreachSnapshot AssessPartition(Bastion bastion, GridBoundarySegment boundary)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));
            if (!BastionPartitionTopology.IsPartition(bastion, boundary))
                return new BastionArmorBreachSnapshot(bastion.Id, null, boundary, false);

            bastion.TryGetPartitionArmor(boundary, out var armor);
            bastion.TryGetPartitionReinforcement(boundary, out var reinforcement);
            return new BastionArmorBreachSnapshot(bastion.Id, null, boundary, true, armor, reinforcement,
                BastionPartitionOpeningTopology.TryGet(bastion, boundary, out _));
        }
    }
}
