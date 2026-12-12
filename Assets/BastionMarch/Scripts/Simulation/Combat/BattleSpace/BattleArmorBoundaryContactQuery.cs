using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>A read-only assessment of one selected boundary. Neither a
    /// successful assessment nor positive residual confirms a later hit.</summary>
    public sealed class BattleArmorBoundaryContactAssessment
    {
        public Guid ParticipantId { get; }
        public BastionHullFace? ExteriorFace { get; }
        public GridBoundarySegment? Partition { get; }
        public ArmorDirectedImpactKind Kind { get; }
        public long IncomingUnits { get; }
        public BattleArmorContactGeometryResult Geometry { get; }
        // Null if geometry did not resolve; protection may itself be unresolved.
        public ArmorBoundaryContactResult Protection { get; }
        public bool IsResolved => Protection != null && Protection.Status == ArmorBoundaryContactStatus.Assessed;
        public long? ResidualUnits => Protection?.ResidualUnits;

        internal BattleArmorBoundaryContactAssessment(Guid participantId, BastionHullFace? exteriorFace,
            GridBoundarySegment? partition, ArmorDirectedImpactKind kind, long incomingUnits,
            BattleArmorContactGeometryResult geometry, ArmorBoundaryContactResult protection)
        {
            ParticipantId = participantId;
            ExteriorFace = exteriorFace;
            Partition = partition;
            Kind = kind;
            IncomingUnits = incomingUnits;
            Geometry = geometry;
            Protection = protection;
        }
    }

    /// <summary>Connect geometry and directed gameplay protection for a selected
    /// boundary in the supplied pose. Not a trajectory traversal or hit resolver.
    /// The caller still establishes effect eligibility and contact ordering.</summary>
    public static class BattleArmorBoundaryContactQuery
    {
        public static BattleArmorBoundaryContactAssessment AssessExterior(BattleParticipant participant,
            BastionHullFace face, BattlePosition start, BattlePosition end, ArmorDirectedImpactKind kind,
            long incomingUnits, ArmorIncidenceProfile profile = null) =>
            AssessExterior(participant, face, start, end, kind, incomingUnits, profile, false);

        internal static BattleArmorBoundaryContactAssessment AssessExterior(BattleParticipant participant,
            BastionHullFace face, BattlePosition start, BattlePosition end, ArmorDirectedImpactKind kind,
            long incomingUnits, ArmorIncidenceProfile profile, bool areaSample)
        {
            ValidateImpact(kind, incomingUnits, profile);
            var geometry = BattleArmorContactGeometryQuery.AssessExterior(participant, face, start, end, areaSample);
            ArmorBoundaryContactResult protection = null;
            if (geometry.Status == BattleArmorContactGeometryStatus.Resolved)
                protection = ArmorBoundaryContactCalculator.AssessExterior(participant.Bastion, face,
                    geometry.LocalOffset.Value, geometry.ExteriorDirection.Value, kind, incomingUnits,
                    CreateContext(profile, geometry));
            return new BattleArmorBoundaryContactAssessment(participant.Id, face, null,
                kind, incomingUnits, geometry, protection);
        }

        public static BattleArmorBoundaryContactAssessment AssessPartition(BattleParticipant participant,
            GridBoundarySegment partition, BattlePosition start, BattlePosition end, ArmorDirectedImpactKind kind,
            long incomingUnits, ArmorIncidenceProfile profile = null) =>
            AssessPartition(participant, partition, start, end, kind, incomingUnits, profile, false);

        internal static BattleArmorBoundaryContactAssessment AssessPartition(BattleParticipant participant,
            GridBoundarySegment partition, BattlePosition start, BattlePosition end, ArmorDirectedImpactKind kind,
            long incomingUnits, ArmorIncidenceProfile profile, bool areaSample)
        {
            ValidateImpact(kind, incomingUnits, profile);
            var geometry = BattleArmorContactGeometryQuery.AssessPartition(participant, partition, start, end, areaSample);
            ArmorBoundaryContactResult protection = null;
            if (geometry.Status == BattleArmorContactGeometryStatus.Resolved)
                protection = ArmorBoundaryContactCalculator.AssessPartition(participant.Bastion, partition,
                    geometry.LocalOffset.Value, kind, incomingUnits, CreateContext(profile, geometry));
            return new BattleArmorBoundaryContactAssessment(participant.Id, null, partition,
                kind, incomingUnits, geometry, protection);
        }

        private static ArmorIncidenceContext CreateContext(ArmorIncidenceProfile profile,
            BattleArmorContactGeometryResult geometry) => profile == null ? null :
            new ArmorIncidenceContext(profile, geometry.AngleFromNormalDegrees.Value);

        private static void ValidateImpact(ArmorDirectedImpactKind kind, long incomingUnits, ArmorIncidenceProfile profile)
        {
            if (kind != ArmorDirectedImpactKind.Kinetic && kind != ArmorDirectedImpactKind.Thermal)
                throw new ArgumentOutOfRangeException(nameof(kind));
            if (incomingUnits < 0)
                throw new ArgumentOutOfRangeException(nameof(incomingUnits));
            if (profile != null && profile.Kind != kind)
                throw new ArgumentException("Incidence profile must match the directed impact channel.", nameof(profile));
        }
    }
}
