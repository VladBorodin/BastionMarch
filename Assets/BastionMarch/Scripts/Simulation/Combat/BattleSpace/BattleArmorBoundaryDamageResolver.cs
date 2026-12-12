using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Resolves and applies one selected directed boundary contact in
    /// the supplied current pose. No cached assessment can be submitted for
    /// mutation. Each call is a new contact, not an idempotent phase command.
    /// The simulation owner must provide ordering, eligibility and exactly-once
    /// execution. Intended for synchronous, single-owner simulation use.</summary>
    public static class BattleArmorBoundaryDamageResolver
    {
        public static BattleArmorBoundaryContactAssessment ResolveExterior(BattleParticipant participant,
            BastionHullFace face, BattlePosition start, BattlePosition end, ArmorDirectedImpactKind kind,
            long incomingUnits, ArmorIncidenceProfile profile = null)
        {
            var assessment = BattleArmorBoundaryContactQuery.AssessExterior(participant, face,
                start, end, kind, incomingUnits, profile);
            Apply(participant.Bastion, assessment);
            return assessment;
        }

        public static BattleArmorBoundaryContactAssessment ResolvePartition(BattleParticipant participant,
            GridBoundarySegment partition, BattlePosition start, BattlePosition end, ArmorDirectedImpactKind kind,
            long incomingUnits, ArmorIncidenceProfile profile = null)
        {
            var assessment = BattleArmorBoundaryContactQuery.AssessPartition(participant, partition,
                start, end, kind, incomingUnits, profile);
            Apply(participant.Bastion, assessment);
            return assessment;
        }

        // Phase-owned area samples use the same local layer and opening policy,
        // but explicitly permit an interior-of-face terminal contact.
        internal static BattleArmorBoundaryContactAssessment ResolveAreaExterior(BattleParticipant participant,
            BastionHullFace face, BattlePosition start, BattlePosition end, long incomingUnits)
        {
            var assessment = BattleArmorBoundaryContactQuery.AssessExterior(participant, face, start, end,
                ArmorDirectedImpactKind.Kinetic, incomingUnits, null, true);
            Apply(participant.Bastion, assessment);
            return assessment;
        }

        internal static BattleArmorBoundaryContactAssessment ResolveAreaPartition(BattleParticipant participant,
            GridBoundarySegment partition, BattlePosition start, BattlePosition end, long incomingUnits)
        {
            var assessment = BattleArmorBoundaryContactQuery.AssessPartition(participant, partition, start, end,
                ArmorDirectedImpactKind.Kinetic, incomingUnits, null, true);
            Apply(participant.Bastion, assessment);
            return assessment;
        }

        private static void Apply(Bastion bastion, BattleArmorBoundaryContactAssessment assessment)
        {
            if (!assessment.IsResolved)
                return;

            foreach (var layer in assessment.Protection.Contacts)
            {
                long loss = layer.Contact.IntegrityLoss;
                if (loss == 0)
                    continue;
                bool applied;
                ArmorLayerState current;
                switch (layer.LayerKind)
                {
                    case ArmorBoundaryLayerKind.BaseHull:
                        applied = bastion.TryApplyBaseArmorDamage(assessment.ExteriorFace.Value, loss, out current);
                        break;
                    case ArmorBoundaryLayerKind.AdditionalPlate:
                        applied = bastion.TryApplyAdditionalArmorDamage(assessment.ExteriorFace.Value, loss, out current);
                        break;
                    case ArmorBoundaryLayerKind.Partition:
                        applied = bastion.TryApplyPartitionArmorDamage(assessment.Partition.Value, loss, out current);
                        break;
                    case ArmorBoundaryLayerKind.PartitionReinforcement:
                        applied = bastion.TryApplyPartitionReinforcementDamage(assessment.Partition.Value, loss, out current);
                        break;
                    case ArmorBoundaryLayerKind.ExteriorOpeningCover:
                        applied = bastion.TryApplyExteriorOpeningCoverDamage(
                            assessment.Protection.OpeningProtection.Opening.Id, loss, out var protection);
                        current = protection?.Cover;
                        break;
                    case ArmorBoundaryLayerKind.PartitionOpeningCover:
                        applied = bastion.TryApplyPassageCoverDamage(
                            assessment.Protection.PartitionOpening.PassageId, loss, out current);
                        break;
                    default:
                        throw new InvalidOperationException("Unknown armor layer kind.");
                }
                // Under the synchronous ownership contract each selected layer
                // still exists and matches the predicted state. A violation is
                // an invariant failure, not a successful or retryable hit.
                if (!applied || current == null ||
                    !ReferenceEquals(current.Definition, layer.Contact.After.Definition) ||
                    current.CurrentIntegrity != layer.Contact.After.CurrentIntegrity)
                    throw new InvalidOperationException("Armor changed during contact resolution.");
            }

            var sealContact = assessment.Protection.EmergencySealContact;
            if (sealContact == null)
                return;

            if (!assessment.ExteriorFace.HasValue ||
                !bastion.TryGetEmergencySeal(assessment.ExteriorFace.Value, out var before) ||
                !ReferenceEquals(before, sealContact.Before) ||
                !bastion.TryApplyEmergencySealDamage(assessment.ExteriorFace.Value,
                    sealContact.IntegrityLoss, out var after) || after == null ||
                after.MaxIntegrity != sealContact.After.MaxIntegrity ||
                after.CurrentIntegrity != sealContact.After.CurrentIntegrity)
                throw new InvalidOperationException("Emergency seal changed during contact resolution.");
        }
    }
}
