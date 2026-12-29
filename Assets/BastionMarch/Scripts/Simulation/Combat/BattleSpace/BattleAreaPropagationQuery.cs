using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleAreaPropagationStatus
    {
        Planned,
        RadiusMissing,
        GeometryUnavailable,
        NoCandidates
    }

    /// <summary>A spatial sample, not a hit. Coincident candidates share one
    /// proposed budget. The order describes a possible path to this sample;
    /// its start/end contacts and ambiguous groups require area-specific policy.
    /// A sample at the release origin has no artificial zero-length path.</summary>
    public sealed class BattleAreaPropagationSample
    {
        public BattlePosition Position { get; }
        public long AllocatedUnits { get; }
        public IReadOnlyList<BattleAreaContactCandidate> Candidates { get; }
        public BattleDeliveryContactOrder PathOrder { get; }
        public bool IsAtOrigin => PathOrder == null;

        internal BattleAreaPropagationSample(BattlePosition position, long allocatedUnits,
            IEnumerable<BattleAreaContactCandidate> candidates, BattleDeliveryContactOrder pathOrder)
        {
            Position = position;
            AllocatedUnits = allocatedUnits;
            Candidates = Array.AsReadOnly(candidates.ToArray());
            PathOrder = pathOrder;
        }
    }

    /// <summary>Conserved proposed allocation of one area effect, not damage,
    /// absorption, or permission to apply a candidate. Unassigned units are
    /// retained explicitly and never silently rounded into extra effects.</summary>
    public sealed class BattleAreaPropagationPlan
    {
        public BattleAreaEffectGeometry Geometry { get; }
        public BattleAreaPropagationStatus Status { get; }
        public IReadOnlyList<BattleAreaPropagationSample> Samples { get; }
        public long AssignedUnits { get; }
        public long UnassignedUnits { get; }

        internal BattleAreaPropagationPlan(BattleAreaEffectGeometry geometry,
            BattleAreaPropagationStatus status, IEnumerable<BattleAreaPropagationSample> samples,
            long unassignedUnits)
        {
            Geometry = geometry;
            Status = status;
            Samples = Array.AsReadOnly(samples.ToArray());
            UnassignedUnits = unassignedUnits;
            AssignedUnits = geometry.Effect.ExplosiveUnits - unassignedUnits;
        }
    }

    /// <summary>Prototype game-space sampling, independent of protection state.
    /// Equal shares by distinct nearest point are a provisional allocation rule,
    /// not a physical propagation model. Retain the integer remainder instead
    /// of awarding it by participant identity or arbitrary enumeration order.
    /// Paths use unknown-source geometry, never the launching weapon's exceptions.
    /// No state is mutated, including at the release origin.</summary>
    public static class BattleAreaPropagationQuery
    {
        /// <summary>Reassess the recorded effect in the supplied current space.
        /// The incoming candidates are historical and may no longer match the
        /// live layout, even when the space instance has not changed.</summary>
        public static BattleAreaPropagationPlan Assess(BattleSpace space, BattleAreaEffectGeometry geometry)
        {
            if (space == null)
                throw new ArgumentNullException(nameof(space));
            if (geometry == null)
                throw new ArgumentNullException(nameof(geometry));

            return AssessEffect(space, geometry.Effect);
        }

        /// <summary>Capture candidates and paths together. This diagnostic
        /// query never applies protection damage or releases another effect.</summary>
        public static BattleAreaPropagationPlan AssessEffect(BattleSpace space, BattleReleasedAreaEffect effect)
        {
            return AssessCaptured(space, BattleAreaGeometryQuery.Assess(space, effect));
        }

        // The phase owner has just captured every area in this same pose,
        // with no intervening geometry mutation. Do not query candidates twice.
        internal static BattleAreaPropagationPlan AssessCaptured(BattleSpace space, BattleAreaEffectGeometry geometry)
        {
            long total = geometry.Effect.ExplosiveUnits;
            BattleAreaPropagationPlan Empty(BattleAreaPropagationStatus status) =>
                new BattleAreaPropagationPlan(geometry, status, Array.Empty<BattleAreaPropagationSample>(), total);
            if (geometry.Status == BattleAreaGeometryStatus.RadiusMissing)
                return Empty(BattleAreaPropagationStatus.RadiusMissing);
            if (!geometry.IsComplete)
                return Empty(BattleAreaPropagationStatus.GeometryUnavailable);
            if (geometry.Candidates.Count == 0)
                return Empty(BattleAreaPropagationStatus.NoCandidates);

            var groups = geometry.Candidates.GroupBy(item => item.ClosestPoint)
                .OrderBy(group => group.Key.X).ThenBy(group => group.Key.Y).ToArray();
            long share = total / groups.Length;
            var center = geometry.Effect.Position;
            var samples = groups.Select(group =>
            {
                var point = group.Key;
                var path = point == center ? null : BattleDeliveryContactOrderQuery.Assess(
                    BattleDeliveryPathQuery.Assess(space, center, point, geometry.Effect.Plane));
                return new BattleAreaPropagationSample(point, share, group, path);
            }).ToArray();
            return new BattleAreaPropagationPlan(geometry, BattleAreaPropagationStatus.Planned,
                samples, total % groups.Length);
        }
    }
}
