using System;
using System.Linq;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Turns;

namespace BastionMarch.Presentation.Battle
{
    public enum TechnicalBattleAimCheck
    {
        Missing,
        WrongMount,
        UnsupportedKind,
        UnavailableIntel,
        NeedsPreparation,
        Compatible
    }

    public enum TechnicalBattleEnergyCheck
    {
        LocalCheckPassed,
        BlockedAtSnapshot,
        AwaitingGridBudget,
        AwaitingCapacitorLink
    }

    public enum TechnicalBattleCrewCheck
    {
        NotRequired,
        NoCapableBrigadeInModule,
        AssignmentRequired
    }

    /// <summary>
    /// Planning-side report from own and disclosed snapshots only. Local
    /// blockers are facts at capture, not a refusal of a future order.
    /// Even with no local blockers, spatial resolution, explicit crew/plan
    /// reservations, the real phase budget and execution preflight are pending.
    /// </summary>
    public sealed class TechnicalBattleWeaponReadinessState
    {
        public OwnedWeaponPresentationState Weapon { get; }
        public TechnicalBattleAimCheck Aim { get; }
        public TechnicalBattleEnergyCheck Energy { get; }
        public TechnicalBattleCrewCheck Crew { get; }
        public bool IsActionPhase { get; }
        public bool HasKnownBlockers =>
            Weapon.ModuleFailure != WeaponResourceReadinessFailureReason.None ||
            Weapon.Stage != WeaponMountStage.ReadyToFire ||
            Weapon.RecordedShotCount == int.MaxValue ||
            Weapon.AmmunitionFailure != WeaponResourceReadinessFailureReason.None ||
            Energy == TechnicalBattleEnergyCheck.BlockedAtSnapshot ||
            Crew == TechnicalBattleCrewCheck.NoCapableBrigadeInModule ||
            Aim != TechnicalBattleAimCheck.Compatible;

        // This type cannot authorize a shot, including when all displayed
        // checks pass. No request id, launch position or authority is minted.
        public bool RequiresExecutionValidation => true;

        private TechnicalBattleWeaponReadinessState(OwnedWeaponPresentationState weapon,
            TechnicalBattleAimCheck aim, TechnicalBattleCrewCheck crew, bool isActionPhase)
        {
            Weapon = weapon;
            Aim = aim;
            Crew = crew;
            IsActionPhase = isActionPhase;
            Energy = weapon.LocalEnergyFailure switch
            {
                WeaponEnergyReadinessFailureReason.None => TechnicalBattleEnergyCheck.LocalCheckPassed,
                WeaponEnergyReadinessFailureReason.InsufficientGridPulseGrant =>
                    TechnicalBattleEnergyCheck.AwaitingGridBudget,
                WeaponEnergyReadinessFailureReason.SharedAccumulatorConnectionRequired =>
                    TechnicalBattleEnergyCheck.AwaitingCapacitorLink,
                _ => TechnicalBattleEnergyCheck.BlockedAtSnapshot
            };
        }

        public static TechnicalBattleWeaponReadinessState Assess(OwnedBattlePresentationState owned,
            Guid sourceParticipantId, BattleIntelPresentationState intel, OwnedWeaponPresentationState selected,
            TechnicalBattleAimDraft draft)
        {
            // Canonicalize to the supplied own snapshot, not an old selected row.
            if (owned == null || intel == null || selected == null || owned.ViewingSideId != intel.ViewingSideId ||
                !owned.TryGetBastion(sourceParticipantId, out var own) ||
                own.SideId != owned.ViewingSideId ||
                !own.WeaponRoster.TryGetWeapon(selected.ModuleId, selected.MountKey, out var weapon))
                return null;

            // This is presence, not a crew allocation or effectiveness
            // calculation. A small but work-capable brigade is not rejected.
            var crew = weapon.RequiredGunners == 0 ? TechnicalBattleCrewCheck.NotRequired :
                own.Bastion.Brigades.Any(item => item.CurrentModuleId == weapon.ModuleId &&
                    !item.IsDisbanded && item.WorkCapablePersonnel > 0) ?
                    TechnicalBattleCrewCheck.AssignmentRequired : TechnicalBattleCrewCheck.NoCapableBrigadeInModule;

            return new TechnicalBattleWeaponReadinessState(weapon, AssessAim(own, weapon, intel, draft), crew,
                owned.Phase.Stage == TurnStage.ActionResolution && owned.Phase.CurrentActionPhase.HasValue);
        }

        private static TechnicalBattleAimCheck AssessAim(OwnedBattleBastionState own,
            OwnedWeaponPresentationState weapon, BattleIntelPresentationState intel, TechnicalBattleAimDraft draft)
        {
            if (draft == null)
                return TechnicalBattleAimCheck.Missing;
            if (draft.SourceParticipantId != own.ParticipantId || draft.WeaponModuleId != weapon.ModuleId ||
                !string.Equals(draft.MountKey, weapon.MountKey, StringComparison.Ordinal))
                return TechnicalBattleAimCheck.WrongMount;

            var target = draft.Target;
            bool supports = target.Kind switch
            {
                BattleAimKind.WorldPoint or BattleAimKind.ParticipantLocalPoint =>
                    (weapon.AimModes & WeaponAimModes.Point) != 0,
                BattleAimKind.WorldArea => (weapon.AimModes & WeaponAimModes.Area) != 0,
                _ => false
            };
            if (!supports)
                return TechnicalBattleAimCheck.UnsupportedKind;

            // Re-evaluate the exact intention from the supplied disclosed
            // snapshot, not its stored estimate or authoritative BattleSpace.
            var estimate = intel.EstimateAim(target);
            bool available = target.Kind == BattleAimKind.ParticipantLocalPoint
                ? estimate.Status == BattleIntelAimStatus.CurrentObservation && estimate.BattlePoint.HasValue
                : estimate.Status == BattleIntelAimStatus.WorldIntent &&
                    (target.Kind == BattleAimKind.WorldArea ? estimate.BattleArea.HasValue : estimate.BattlePoint.HasValue);
            if (!available)
                return TechnicalBattleAimCheck.UnavailableIntel;
            return weapon.HasCompatibleAim(target)
                ? TechnicalBattleAimCheck.Compatible : TechnicalBattleAimCheck.NeedsPreparation;
        }
    }
}
