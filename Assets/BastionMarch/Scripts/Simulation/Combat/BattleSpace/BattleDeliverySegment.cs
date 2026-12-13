using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Immutable remaining game-effect components for one represented
    /// round (or one ammunition-free action). A grouped launch retains its
    /// count and per-round profile but cannot be reduced as a single impact.
    /// Null at the carrier denotes a missing profile, not zero impact.</summary>
    public sealed class BattleDeliveryImpactState
    {
        // The pair of frozen launch and zero-based index identifies one game
        // impact within a firing action. Null denotes an unresolved aggregate.
        public BattleFireExecutionRecord Launch { get; }
        public int? IndividualIndex { get; }
        public int RepresentedImpactCount { get; }
        public bool CanResolveIndividually => RepresentedImpactCount == 1;
        public WeaponAimDirection AimDirection => Launch.AimDirectionFor(IndividualIndex);
        public long KineticUnits { get; }
        public long ExplosiveUnits { get; }
        public long ThermalUnits { get; }
        public bool IsDepleted => KineticUnits == 0 && ExplosiveUnits == 0 && ThermalUnits == 0;

        private BattleDeliveryImpactState(BattleFireExecutionRecord launch, int? individualIndex,
            int count, long kineticUnits, long explosiveUnits, long thermalUnits)
        {
            Launch = launch;
            IndividualIndex = individualIndex;
            RepresentedImpactCount = count;
            KineticUnits = kineticUnits;
            ExplosiveUnits = explosiveUnits;
            ThermalUnits = thermalUnits;
        }

        internal static BattleDeliveryImpactState FromLaunch(BattleFireExecutionRecord launch, int? individualIndex = null)
        {
            int count = Math.Max(1, launch.Action.RoundsSpent);
            if (individualIndex.HasValue && (individualIndex.Value < 0 || individualIndex.Value >= count))
                throw new ArgumentOutOfRangeException(nameof(individualIndex));
            var profile = launch.Action.ImpactProfile;
            if (profile == null)
                return null;
            return new BattleDeliveryImpactState(launch, individualIndex ?? (count == 1 ? (int?)0 : null),
                individualIndex.HasValue ? 1 : count, profile.KineticUnits, profile.ExplosiveUnits, profile.ThermalUnits);
        }

        // Bound the provisional explicit per-impact expansion. A larger or
        // unsupported group remains an aggregate with an explicit unsupported
        // result; do not resolve a partial group or silently drop its rounds.
        public const int MaximumExpandedImpactCount = 256;

        internal static IEnumerable<int?> PhaseImpactIndices(BattleFireExecutionRecord launch)
        {
            int count = launch.Action.RoundsSpent;
            var profile = launch.Action.ImpactProfile;
            var delivery = launch.Action.DeliveryProfile;
            // Same supported profile boundary as actual single-impact resolution.
            // A release belongs to one individual, never the whole firing action.
            bool supported = profile != null && delivery != null && !delivery.ReleasesPayloadOnInteriorEntry &&
                (profile.KineticUnits > 0L || profile.ThermalUnits > 0L) &&
                (delivery.ReleasesPayloadOnShieldContact
                    ? delivery.Mode == WeaponDeliveryMode.DirectProjectile && profile.ExplosiveUnits > 0L
                    : profile.ExplosiveUnits == 0L);
            if (count < 2 || count > MaximumExpandedImpactCount || !supported || launch.AimDirection == null)
            {
                yield return null;
                yield break;
            }
            for (int index = 0; index < count; index++)
                yield return index;
        }

        internal BattleDeliveryImpactState WithRemainingUnits(long kineticUnits, long explosiveUnits, long thermalUnits)
        {
            if (!CanResolveIndividually)
                throw new InvalidOperationException("Grouped impacts require individual resolution.");
            if (kineticUnits < 0 || kineticUnits > KineticUnits)
                throw new ArgumentOutOfRangeException(nameof(kineticUnits));
            if (explosiveUnits < 0 || explosiveUnits > ExplosiveUnits)
                throw new ArgumentOutOfRangeException(nameof(explosiveUnits));
            if (thermalUnits < 0 || thermalUnits > ThermalUnits)
                throw new ArgumentOutOfRangeException(nameof(thermalUnits));
            return kineticUnits == KineticUnits && explosiveUnits == ExplosiveUnits && thermalUnits == ThermalUnits
                ? this : new BattleDeliveryImpactState(Launch, IndividualIndex, RepresentedImpactCount,
                    kineticUnits, explosiveUnits, thermalUnits);
        }
    }

    /// <summary>A proposed unobstructed path segment, not a contact or damage result.</summary>
    public sealed class BattleDeliverySegment
    {
        public BattleFireExecutionRecord Launch { get; }
        public BattlePosition Start { get; }
        public BattlePosition End { get; }
        public bool IsLaunchSegment { get; }
        public BattleSourcePortExitHistory PortExitHistory { get; }
        // State at the start of this proposed segment; never a damage result.
        public BattleDeliveryImpactState ImpactBefore { get; }

        internal BattleDeliverySegment(BattleFireExecutionRecord launch, BattlePosition start, BattlePosition end, bool isLaunchSegment,
            BattleSourcePortExitHistory portExitHistory = null, BattleDeliveryImpactState impactBefore = null)
        {
            Launch = launch ?? throw new ArgumentNullException(nameof(launch));
            Start = start;
            End = end;
            IsLaunchSegment = isLaunchSegment;
            PortExitHistory = portExitHistory;
            if (impactBefore != null && !ReferenceEquals(impactBefore.Launch, launch))
                throw new ArgumentException("Impact state must belong to this launch.", nameof(impactBefore));
            ImpactBefore = impactBefore ?? (isLaunchSegment ? BattleDeliveryImpactState.FromLaunch(launch) : null);
        }

        internal static void GetDirectionComponents(double angle, out decimal x, out decimal y)
        {
            // Exact cardinal directions avoid tiny perpendicular drift.
            if (angle == 0d) { x = 1m; y = 0m; }
            else if (angle == 90d) { x = 0m; y = 1m; }
            else if (angle == -90d) { x = 0m; y = -1m; }
            else if (angle == -180d) { x = -1m; y = 0m; }
            else
            {
                double radians = angle * (Math.PI / 180d);
                x = (decimal)Math.Cos(radians);
                y = (decimal)Math.Sin(radians);
            }
        }

        internal static BattlePosition PositionAt(BattlePosition origin, decimal x, decimal y, decimal distance)
        {
            return new BattlePosition(origin.X + x * distance, origin.Y + y * distance);
        }
    }
}
