using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Bastions.State
{
    /// <summary>
    /// Armor and isolation of an existing constructive partition.
    /// The installed passage and its independent cover are referenced by id,
    /// not duplicated here. A breached partition is not a traversable passage.
    /// </summary>
    public sealed class PartitionProtectionPresentationState
    {
        public Guid BastionId { get; }
        public GridBoundarySegment Boundary { get; }
        public BastionArmorBreachStatus ArmorStatus { get; }
        public ArmorLayerPresentationState BaseLayer { get; }
        public ArmorLayerPresentationState Reinforcement { get; }
        public bool IsBreached => ArmorStatus == BastionArmorBreachStatus.Breached;
        public Guid? PassageId { get; }
        public bool HasPassage => PassageId.HasValue;
        public BattleInteriorIsolationState DeclaredIsolation { get; }
        public BattleInteriorIsolationState EffectiveIsolation { get; }

        internal PartitionProtectionPresentationState(BastionArmorBreachSnapshot armor, Guid? passageId,
            BattleInteriorIsolationState declaredIsolation, BattleInteriorIsolationState effectiveIsolation)
        {
            if (armor == null)
                throw new ArgumentNullException(nameof(armor));
            if (!armor.Partition.HasValue || armor.Status == BastionArmorBreachStatus.BoundaryUnavailable)
                throw new ArgumentException("Protection requires an existing partition.", nameof(armor));
            if (armor.HasOpening != passageId.HasValue || passageId == Guid.Empty)
                throw new ArgumentException("Passage id must agree with the partition opening.", nameof(passageId));
            if (!Enum.IsDefined(typeof(BattleInteriorIsolationState), declaredIsolation))
                throw new ArgumentOutOfRangeException(nameof(declaredIsolation));
            if (!Enum.IsDefined(typeof(BattleInteriorIsolationState), effectiveIsolation))
                throw new ArgumentOutOfRangeException(nameof(effectiveIsolation));

            BastionId = armor.BastionId;
            Boundary = armor.Partition.Value;
            ArmorStatus = armor.Status;
            BaseLayer = ArmorLayerPresentationState.Capture(armor.BaseLayer);
            Reinforcement = ArmorLayerPresentationState.Capture(armor.AdditionalLayer);
            PassageId = passageId;
            DeclaredIsolation = declaredIsolation;
            EffectiveIsolation = effectiveIsolation;
        }
    }
}
