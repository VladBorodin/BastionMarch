using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleInteriorAreaPlanStatus
    {
        Planned,
        RadiusMissing,
        GeometryUnavailable,
        OriginUnavailable
    }

    /// <summary>One geometric volume and its provisional game-unit share.
    /// A share is reserved in this plan, not an authorized hit or damage result.
    /// Only the origin is known to have been reached by the original delivery.</summary>
    public sealed class BattleInteriorAreaShare
    {
        public Guid ParticipantId { get; }
        public Guid? ModuleId { get; }
        public GridPosition Anchor { get; }
        public GridSize Size { get; }
        public BattleBounds Bounds { get; }
        public BattlePosition ClosestPoint { get; }
        public double Distance { get; }
        public bool IsOrigin { get; }
        public long AllocatedUnits { get; }

        internal BattleInteriorAreaShare(Guid participantId, Guid? moduleId, GridPosition anchor,
            GridSize size, BattleBounds bounds, BattlePosition closestPoint, double distance,
            bool isOrigin, long allocatedUnits)
        {
            ParticipantId = participantId;
            ModuleId = moduleId;
            Anchor = anchor;
            Size = size;
            Bounds = bounds;
            ClosestPoint = closestPoint;
            Distance = distance;
            IsOrigin = isOrigin;
            AllocatedUnits = allocatedUnits;
        }
    }

    /// <summary>Immutable allocation of abstract game units. No protection,
    /// module, crew, or environment state is changed by a plan.</summary>
    public sealed class BattleInteriorAreaPlan
    {
        public BattleInteriorPayloadRelease Effect { get; }
        public BattleInteriorAreaPlanStatus Status { get; }
        public IReadOnlyList<BattleInteriorAreaShare> Shares { get; }
        // The existing resolver may process only this portion of an explicitly
        // categorized game budget. Legacy profiles keep their original path.
        public long AllocationUnits => Effect.InteriorEffectBudget?.StructuralUnits ?? Effect.ExplosiveUnits;
        public long DeferredUnits => Effect.ExplosiveUnits - AllocationUnits;
        public long AssignedUnits { get; }
        public long UnassignedUnits { get; }

        internal BattleInteriorAreaPlan(BattleInteriorPayloadRelease effect, BattleInteriorAreaPlanStatus status,
            IEnumerable<BattleInteriorAreaShare> shares, long unassignedUnits)
        {
            Effect = effect;
            Status = status;
            Shares = Array.AsReadOnly(shares.ToArray());
            UnassignedUnits = unassignedUnits;
            AssignedUnits = effect.ExplosiveUnits - unassignedUnits;
        }
    }

    /// <summary>Provisional allocation within the participant named by the
    /// committed event. Equal integer shares per distinct layout volume are
    /// a game rule, not a physical model. Touching only the radius boundary
    /// does not include an additional volume. Partition accessibility and
    /// actual consequences are deliberately separate from this geometry plan.</summary>
    public static class BattleInteriorAreaPlanQuery
    {
        public static BattleInteriorAreaPlan Assess(BattleSpace space, BattleInteriorPayloadRelease effect)
        {
            if (space == null)
                throw new ArgumentNullException(nameof(space));
            if (effect == null)
                throw new ArgumentNullException(nameof(effect));

            long total = effect.ExplosiveUnits;
            BattleInteriorAreaPlan Empty(BattleInteriorAreaPlanStatus status) =>
                new BattleInteriorAreaPlan(effect, status, Array.Empty<BattleInteriorAreaShare>(), total);
            if (!effect.Radius.HasValue)
                return Empty(BattleInteriorAreaPlanStatus.RadiusMissing);
            var origin = effect.Entry.Volume;
            if (!space.TryGetParticipant(origin.ParticipantId, out var participant) ||
                participant.Bastion == null || !participant.HasGeometry)
                return Empty(BattleInteriorAreaPlanStatus.OriginUnavailable);

            try
            {
                var candidates = BattleInteriorVolumeQuery.EnumerateVolumes(participant).Select(volume =>
                {
                    var point = ClosestPoint(effect.Position, volume.Bounds);
                    bool isOrigin = volume.ModuleId == origin.ModuleId && volume.Anchor.Equals(origin.Anchor) &&
                        volume.Size.Width == origin.Size.Width && volume.Size.Height == origin.Size.Height &&
                        volume.Bounds.Min == origin.Bounds.Min && volume.Bounds.Max == origin.Bounds.Max;
                    return (Volume: volume, Point: point, Distance: effect.Position.DistanceTo(point), IsOrigin: isOrigin);
                }).Where(item => item.Distance < (double)effect.Radius.Value)
                    .OrderBy(item => item.Distance).ThenBy(item => item.Volume.Anchor.Deck)
                    .ThenBy(item => item.Volume.Anchor.X).ToArray();
                if (candidates.Count(item => item.IsOrigin && item.Point == effect.Position) != 1)
                    return Empty(BattleInteriorAreaPlanStatus.OriginUnavailable);

                long allocation = effect.InteriorEffectBudget?.StructuralUnits ?? total;
                long share = allocation / candidates.Length;
                return new BattleInteriorAreaPlan(effect, BattleInteriorAreaPlanStatus.Planned,
                    candidates.Select(item => new BattleInteriorAreaShare(participant.Id, item.Volume.ModuleId,
                        item.Volume.Anchor, item.Volume.Size, item.Volume.Bounds, item.Point,
                        item.Distance, item.IsOrigin, share)), total - share * candidates.Length);
            }
            catch (ArithmeticException)
            {
                return Empty(BattleInteriorAreaPlanStatus.GeometryUnavailable);
            }
            catch (ArgumentException)
            {
                return Empty(BattleInteriorAreaPlanStatus.GeometryUnavailable);
            }
        }

        private static BattlePosition ClosestPoint(BattlePosition point, BattleBounds bounds) =>
            new BattlePosition(Math.Max(bounds.Min.X, Math.Min(bounds.Max.X, point.X)),
                Math.Max(bounds.Min.Y, Math.Min(bounds.Max.Y, point.Y)));
    }
}
