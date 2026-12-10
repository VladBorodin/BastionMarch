using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    public enum ArmorBoundaryContactStatus
    {
        Assessed,
        BoundaryNotFound,
        BaseLayerNotConfigured,
        OpeningRequiresResolution,
        EdgeContactRequiresResolution
    }

    public enum ArmorExteriorContactDirection
    {
        Inward,
        Outward
    }

    public enum ArmorBoundaryLayerKind
    {
        BaseHull,
        AdditionalPlate,
        Partition,
        PartitionReinforcement,
        ExteriorOpeningCover
    }

    public sealed class ArmorBoundaryLayerContact
    {
        public ArmorBoundaryLayerKind LayerKind { get; }
        public ArmorDirectedContactResult Contact { get; }

        internal ArmorBoundaryLayerContact(ArmorBoundaryLayerKind layerKind, ArmorDirectedContactResult contact)
        {
            LayerKind = layerKind;
            Contact = contact;
        }
    }

    /// <summary>A proposal for one boundary, not a committed damage event.</summary>
    public sealed class ArmorBoundaryContactResult
    {
        public ArmorBoundaryContactStatus Status { get; }
        public ArmorDirectedImpactKind Kind { get; }
        public ArmorIncidenceContext Incidence { get; }
        public long IncomingUnits { get; }
        // Null means unresolved protection, not an unobstructed path.
        public long? ResidualUnits { get; }
        public long? AbsorbedUnits => ResidualUnits.HasValue ? IncomingUnits - ResidualUnits.Value : (long?)null;
        public IReadOnlyList<ArmorBoundaryLayerContact> Contacts { get; }
        // Present only for a strictly interior contact with configured opening protection.
        public BastionExteriorOpeningProtection OpeningProtection { get; }

        internal ArmorBoundaryContactResult(ArmorBoundaryContactStatus status, ArmorDirectedImpactKind kind,
            long incomingUnits, long? residualUnits = null, IEnumerable<ArmorBoundaryLayerContact> contacts = null,
            ArmorIncidenceContext incidence = null, BastionExteriorOpeningProtection openingProtection = null)
        {
            Status = status;
            Kind = kind;
            Incidence = incidence;
            OpeningProtection = openingProtection;
            IncomingUnits = incomingUnits;
            ResidualUnits = residualUnits;
            Contacts = Array.AsReadOnly((contacts ?? Array.Empty<ArmorBoundaryLayerContact>()).ToArray());
        }
    }

    /// <summary>Read-only composition of already resolved directed game channels.
    /// Callers establish actual geometry, contact direction and eligibility.
    /// Does not apply damage, infer a breach, or resolve an opening.</summary>
    public static class ArmorBoundaryContactCalculator
    {
        public static ArmorBoundaryContactResult AssessExterior(Bastion bastion, BastionHullFace face,
            decimal faceOffset, ArmorExteriorContactDirection direction, ArmorDirectedImpactKind kind, long incomingUnits) =>
            AssessExterior(bastion, face, faceOffset, direction, kind, incomingUnits, null);

        public static ArmorBoundaryContactResult AssessExterior(Bastion bastion, BastionHullFace face,
            decimal faceOffset, ArmorExteriorContactDirection direction, ArmorDirectedImpactKind kind, long incomingUnits,
            ArmorIncidenceContext incidence)
        {
            Validate(bastion, kind, incomingUnits);
            incidence?.ValidateKind(kind);
            if (faceOffset < 0m || faceOffset > 1m)
                throw new ArgumentOutOfRangeException(nameof(faceOffset));
            if (direction != ArmorExteriorContactDirection.Inward && direction != ArmorExteriorContactDirection.Outward)
                throw new ArgumentOutOfRangeException(nameof(direction));
            if (!bastion.HullMask.IsExteriorFace(face))
                return Unresolved(ArmorBoundaryContactStatus.BoundaryNotFound, kind, incomingUnits, incidence);
            if (faceOffset == 0m || faceOffset == 1m)
                return Unresolved(ArmorBoundaryContactStatus.EdgeContactRequiresResolution, kind, incomingUnits, incidence);
            foreach (var opening in bastion.GetExteriorOpenings(face))
            {
                if (faceOffset < opening.StartOffset || faceOffset > opening.EndOffset)
                    continue;
                // The endpoints belong to unresolved edge geometry, even for an open cover.
                if (faceOffset == opening.StartOffset || faceOffset == opening.EndOffset ||
                    !bastion.TryGetExteriorOpeningProtection(opening.Id, out var protection))
                    return Unresolved(ArmorBoundaryContactStatus.OpeningRequiresResolution, kind, incomingUnits, incidence);
                return AssessOpening(protection, kind, incomingUnits, incidence);
            }
            if (!bastion.TryGetBaseArmor(face, out var armor))
                return Unresolved(ArmorBoundaryContactStatus.BaseLayerNotConfigured, kind, incomingUnits, incidence);

            bastion.TryGetAdditionalArmorPlate(face, out var plate);
            var contacts = new List<ArmorBoundaryLayerContact>();
            long remaining = incomingUnits;
            if (direction == ArmorExteriorContactDirection.Inward)
                AssessLayer(plate, ArmorBoundaryLayerKind.AdditionalPlate, kind, contacts, ref remaining, incidence);
            AssessLayer(armor, ArmorBoundaryLayerKind.BaseHull, kind, contacts, ref remaining, incidence);
            if (direction == ArmorExteriorContactDirection.Outward)
                AssessLayer(plate, ArmorBoundaryLayerKind.AdditionalPlate, kind, contacts, ref remaining, incidence);
            return new ArmorBoundaryContactResult(ArmorBoundaryContactStatus.Assessed, kind, incomingUnits, remaining, contacts, incidence);
        }

        public static ArmorBoundaryContactResult AssessPartition(Bastion bastion, GridBoundarySegment boundary,
            ArmorDirectedImpactKind kind, long incomingUnits) => AssessPartition(bastion, boundary, kind, incomingUnits, null);

        public static ArmorBoundaryContactResult AssessPartition(Bastion bastion, GridBoundarySegment boundary,
            ArmorDirectedImpactKind kind, long incomingUnits, ArmorIncidenceContext incidence)
        {
            Validate(bastion, kind, incomingUnits);
            incidence?.ValidateKind(kind);
            if (!BastionPartitionTopology.IsPartition(bastion, boundary))
                return Unresolved(ArmorBoundaryContactStatus.BoundaryNotFound, kind, incomingUnits, incidence);
            // Passage geometry and protective state are not yet modeled.
            if (BastionPartitionOpeningTopology.TryGet(bastion, boundary, out _))
                return Unresolved(ArmorBoundaryContactStatus.OpeningRequiresResolution, kind, incomingUnits, incidence);
            if (!bastion.TryGetPartitionArmor(boundary, out var armor))
                return Unresolved(ArmorBoundaryContactStatus.BaseLayerNotConfigured, kind, incomingUnits, incidence);

            bastion.TryGetPartitionReinforcement(boundary, out var reinforcement);
            var contacts = new List<ArmorBoundaryLayerContact>();
            long remaining = incomingUnits;
            // Prototype reinforcement is symmetric, with no configured side.
            AssessLayer(reinforcement, ArmorBoundaryLayerKind.PartitionReinforcement, kind, contacts, ref remaining, incidence);
            AssessLayer(armor, ArmorBoundaryLayerKind.Partition, kind, contacts, ref remaining, incidence);
            return new ArmorBoundaryContactResult(ArmorBoundaryContactStatus.Assessed, kind, incomingUnits, remaining, contacts, incidence);
        }

        private static ArmorBoundaryContactResult AssessOpening(BastionExteriorOpeningProtection protection,
            ArmorDirectedImpactKind kind, long incomingUnits, ArmorIncidenceContext incidence)
        {
            var contacts = new List<ArmorBoundaryLayerContact>();
            long remaining = incomingUnits;
            // A retracted, destroyed or absent cover is not a layer across the interval.
            if (protection.Status == BastionExteriorOpeningProtectionStatus.Closed)
                AssessLayer(protection.Cover, ArmorBoundaryLayerKind.ExteriorOpeningCover,
                    kind, contacts, ref remaining, incidence);
            return new ArmorBoundaryContactResult(ArmorBoundaryContactStatus.Assessed, kind,
                incomingUnits, remaining, contacts, incidence, protection);
        }

        private static void AssessLayer(ArmorLayerState layer, ArmorBoundaryLayerKind layerKind,
            ArmorDirectedImpactKind kind, List<ArmorBoundaryLayerContact> contacts, ref long remaining,
            ArmorIncidenceContext incidence)
        {
            if (layer == null || remaining == 0)
                return;
            var contact = ArmorDirectedContactCalculator.Assess(layer, kind, remaining, incidence);
            contacts.Add(new ArmorBoundaryLayerContact(layerKind, contact));
            remaining = contact.ResidualUnits;
        }

        private static ArmorBoundaryContactResult Unresolved(ArmorBoundaryContactStatus status,
            ArmorDirectedImpactKind kind, long incomingUnits, ArmorIncidenceContext incidence) =>
            new ArmorBoundaryContactResult(status, kind, incomingUnits, incidence: incidence);

        private static void Validate(Bastion bastion, ArmorDirectedImpactKind kind, long incomingUnits)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));
            if (kind != ArmorDirectedImpactKind.Kinetic && kind != ArmorDirectedImpactKind.Thermal)
                throw new ArgumentOutOfRangeException(nameof(kind));
            if (incomingUnits < 0)
                throw new ArgumentOutOfRangeException(nameof(incomingUnits));
        }
    }
}
