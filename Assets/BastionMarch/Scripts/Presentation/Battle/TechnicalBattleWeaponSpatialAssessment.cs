using System;
using System.Linq;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Battle
{
    public enum TechnicalBattleSpatialStatus
    {
        AimUnavailable,
        SourceMappingUnavailable,
        ConfiguredLaunchUnavailable,
        Estimated
    }

    /// <summary>Read-only nominal geometry of one own mount and one disclosed
    /// intention. Does not resolve targets against BattleSpace, predict hits,
    /// check obstructions or authorize a fire order.</summary>
    public sealed class TechnicalBattleWeaponSpatialAssessment
    {
        public TechnicalBattleSpatialStatus Status { get; }
        public BattlePosition? LaunchPosition { get; }
        // Only legacy mounts use a deliberate module-center local intention.
        public BattlePosition? LegacyLocalLaunchPoint { get; }
        public BattleNominalAimAssessment Nominal { get; }
        public bool RequiresExecutionValidation => true;

        private TechnicalBattleWeaponSpatialAssessment(TechnicalBattleSpatialStatus status,
            BattlePosition? launch = null, BattlePosition? legacyLocal = null, BattleNominalAimAssessment nominal = null)
        {
            Status = status;
            LaunchPosition = launch;
            LegacyLocalLaunchPoint = legacyLocal;
            Nominal = nominal;
        }

        public static TechnicalBattleWeaponSpatialAssessment Assess(TechnicalBattleScenarioSnapshot snapshot,
            Guid sourceParticipantId, OwnedWeaponPresentationState selected, TechnicalBattleAimDraft draft) =>
            snapshot == null ? null : Assess(snapshot.Owned, sourceParticipantId, snapshot.Intel,
                snapshot.OwnGridLayouts.FirstOrDefault(item => item.ParticipantId == sourceParticipantId), selected, draft);

        // Separate explicit layout and intel inputs also support other own-side
        // read models. Never substitute camera bounds for a missing mapping.
        public static TechnicalBattleWeaponSpatialAssessment Assess(OwnedBattlePresentationState owned,
            Guid sourceParticipantId, BattleIntelPresentationState intel, TechnicalBattleGridLayout layout,
            OwnedWeaponPresentationState selected, TechnicalBattleAimDraft draft)
        {
            var local = TechnicalBattleWeaponReadinessState.Assess(owned, sourceParticipantId, intel, selected, draft);
            if (local == null)
                return null;
            TechnicalBattleWeaponSpatialAssessment Unavailable(TechnicalBattleSpatialStatus status) =>
                new TechnicalBattleWeaponSpatialAssessment(status);

            if (local.Aim != TechnicalBattleAimCheck.Compatible && local.Aim != TechnicalBattleAimCheck.NeedsPreparation)
                return Unavailable(TechnicalBattleSpatialStatus.AimUnavailable);

            owned.TryGetBastion(sourceParticipantId, out var own);
            var weapon = local.Weapon;
            if (layout == null || layout.ParticipantId != own.ParticipantId ||
                !BattleParticipantCoordinateProjection.TryCreate(own, out var projection) ||
                !own.Bastion.TryGetModule(weapon.ModuleId, out var module))
                return Unavailable(TechnicalBattleSpatialStatus.SourceMappingUnavailable);

            BattlePosition launch;
            BattlePosition? legacyLocal = null;
            try
            {
                // A stale or inconsistent layout cannot supply a launch point.
                var expectedMax = new BattlePosition(layout.LocalGridOrigin.X + own.Bastion.Width * layout.CellWidth,
                    layout.LocalGridOrigin.Y + own.Bastion.DeckCount * layout.DeckHeight);
                if (layout.LocalGridBounds.Min != layout.LocalGridOrigin || layout.LocalGridBounds.Max != expectedMax ||
                    !projection.TryLocalToBattle(layout.LocalGridOrigin, out _) ||
                    !projection.TryLocalToBattle(expectedMax, out _))
                    return Unavailable(TechnicalBattleSpatialStatus.SourceMappingUnavailable);

                if (weapon.HasConfiguredExteriorSocket)
                {
                    if (layout.LocalGridBounds.Min != default(BattlePosition) ||
                        layout.LocalGridBounds.Max != new BattlePosition(projection.Width, projection.Height))
                        return Unavailable(TechnicalBattleSpatialStatus.SourceMappingUnavailable);
                    if (!weapon.ConfiguredLaunchPosition.HasValue)
                        return Unavailable(TechnicalBattleSpatialStatus.ConfiguredLaunchUnavailable);
                    launch = weapon.ConfiguredLaunchPosition.Value;
                }
                else
                {
                    // Same local coordinates as BastionBattleGridMapping.
                    var center = new BattlePosition(
                        layout.LocalGridOrigin.X + (module.Position.X + module.Size.Width / 2m) * layout.CellWidth,
                        layout.LocalGridOrigin.Y + (module.Position.Deck + module.Size.Height / 2m) * layout.DeckHeight);
                    if (!projection.TryLocalToBattle(center, out launch))
                        return Unavailable(TechnicalBattleSpatialStatus.SourceMappingUnavailable);
                    legacyLocal = center;
                }
            }
            catch (OverflowException)
            {
                return Unavailable(TechnicalBattleSpatialStatus.SourceMappingUnavailable);
            }

            // Estimate the exact intention anew from the disclosed snapshot,
            // not the draft's previously stored point or a hidden participant.
            var estimate = intel.EstimateAim(draft.Target);
            var nominal = BattleNominalAimAssessment.Assess(launch, estimate.BattlePoint, estimate.BattleArea,
                projection.Facing, weapon.NominalDelivery, weapon.NominalSector);
            return new TechnicalBattleWeaponSpatialAssessment(TechnicalBattleSpatialStatus.Estimated, launch,
                legacyLocal, nominal);
        }
    }
}
