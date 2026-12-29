using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Read-only facts and independent local condition/resource checks for
    /// an installed own weapon. Not a complete readiness result or permission
    /// to fire. No live domain state or package definition escapes.
    /// </summary>
    public sealed class OwnedWeaponPresentationState
    {
        public Guid ModuleId { get; }
        public string MountKey { get; }
        public string WeaponTypeId { get; }
        public GridPosition Position { get; }
        public ModuleTechnicalState ModuleCondition { get; }
        public ModuleControlState ModuleControl { get; }
        public WeaponDeliveryMode DeliveryMode { get; }
        public WeaponAimModes AimModes { get; }
        public WeaponMountStage Stage { get; }
        public int PreparationPhases { get; }
        public int AimingPhases { get; }
        public int RequiredGunners { get; }
        public int PreparationProgress { get; }
        public int AimingProgress { get; }
        public int RemainingReloadPhases { get; }
        // Work units retain the crew's fractional contribution. They are not an ETA.
        public decimal PreparationWork { get; }
        public decimal AimingWork { get; }
        public decimal RemainingReloadWork { get; }
        public int RemainingCooldownPhases { get; }
        public int RecordedShotCount { get; }
        public WeaponEnergySupplyMode EnergySupplyMode { get; }
        public int EnergyPerShot { get; }
        public bool HasMagazine { get; }
        public string InstalledPackageId { get; }
        public string LoadedAmmunitionId { get; }
        public int? RemainingRounds { get; }
        public int? CapacityRounds { get; }
        public int? DefaultRoundsPerAction { get; }
        // Narrow ammunition fact only. A compatible and supplied magazine
        // does not imply power, crew, aim, geometry or phase readiness.
        public bool HasAmmunitionForDefaultAction { get; }
        public WeaponResourceReadinessFailureReason ModuleFailure { get; }
        public WeaponResourceReadinessFailureReason AmmunitionFailure { get; }
        // Deliberately captured without a grid grant or a remote capacitor link.
        public WeaponEnergyReadinessFailureReason LocalEnergyFailure { get; }
        private readonly BattleAimTarget _boundAim;
        // The player can reuse exact world coordinates they supplied. Never return a contact id.
        internal BattleAimTarget BoundWorldAim =>
            _boundAim?.Kind is BattleAimKind.WorldPoint or BattleAimKind.WorldArea ? _boundAim : null;
        // Immutable definitions and copied own-side anchor facts only.
        internal WeaponDeliveryProfile NominalDelivery { get; }
        internal WeaponAimSector NominalSector { get; }
        internal bool HasConfiguredExteriorSocket { get; }
        internal BattlePosition? ConfiguredLaunchPosition { get; }

        // Snapshot equivalent of WeaponMountState.HasCompatibleAim. Only
        // compare the supplied intention; never publish an old target id.
        internal bool HasCompatibleAim(BattleAimTarget target) =>
            AimingPhases == 0 || (target != null && target.HasSameIntent(_boundAim));

        internal OwnedWeaponPresentationState(BattleParticipant participant, ModuleInstance module, WeaponMountState mount)
        {
            ModuleId = module.Id;
            MountKey = mount.MountKey;
            WeaponTypeId = mount.Definition.WeaponTypeId;
            Position = module.Position;
            NominalDelivery = BattleFireOrderAssessor.ResolveAvailableDelivery(mount);
            NominalSector = mount.Definition.AimSector;
            HasConfiguredExteriorSocket = BattleFireOrderAssessor.HasConfiguredExteriorSocket(module, mount.MountKey);
            if (HasConfiguredExteriorSocket && participant.HasGeometry)
            {
                var launch = BattleWeaponLaunchPositionQuery.Assess(participant, module.Id, mount.MountKey);
                if (launch.Status == BattleWeaponLaunchPositionStatus.Resolved)
                    ConfiguredLaunchPosition = launch.Position;
            }
            ModuleCondition = module.TechnicalState;
            ModuleControl = module.ControlState;
            DeliveryMode = mount.Definition.DeliveryMode;
            AimModes = mount.Definition.AimModes;
            Stage = mount.Stage;
            PreparationPhases = mount.Definition.PreparationPhases;
            AimingPhases = mount.Definition.AimingPhases;
            RequiredGunners = mount.Definition.RequiredGunners;
            _boundAim = mount.BoundAimTarget;
            PreparationProgress = mount.PreparationProgress;
            AimingProgress = mount.AimingProgress;
            RemainingReloadPhases = mount.RemainingReloadPhases;
            PreparationWork = mount.PreparationProgress + mount.PreparationWorkFraction;
            AimingWork = mount.AimingProgress + mount.AimingWorkFraction;
            RemainingReloadWork = mount.RemainingReloadPhases - mount.ReloadWorkFraction;
            RemainingCooldownPhases = mount.RemainingCooldownPhases;
            RecordedShotCount = mount.RecordedShotCount;
            EnergySupplyMode = mount.Definition.EnergySupplyMode;
            EnergyPerShot = mount.Definition.EnergyPerShot;
            var magazine = mount.Magazine;
            HasMagazine = magazine != null;
            InstalledPackageId = magazine?.InstalledPackage?.Id;
            LoadedAmmunitionId = magazine?.InstalledPackage?.Ammunition.Id;
            RemainingRounds = magazine?.RemainingRounds;
            CapacityRounds = magazine?.Definition.CapacityRounds;
            DefaultRoundsPerAction = magazine?.Definition.DefaultRoundsPerAction;
            ModuleFailure = WeaponActionResourceAssessor.AssessModuleAvailability(module);
            AmmunitionFailure = WeaponResourceReadinessAssessor.AssessAmmunition(mount);
            LocalEnergyFailure = WeaponEnergyReadinessAssessor.Assess(module, mount.MountKey);
            HasAmmunitionForDefaultAction = HasMagazine &&
                AmmunitionFailure == WeaponResourceReadinessFailureReason.None;
        }
    }

    /// <summary>Owned installed mounts; module identity plus mount key is the address.</summary>
    public sealed class OwnedWeaponRosterPresentationState
    {
        public Guid BastionId { get; }
        public IReadOnlyList<OwnedWeaponPresentationState> Weapons { get; }

        private OwnedWeaponRosterPresentationState(Guid id, OwnedWeaponPresentationState[] weapons)
        {
            BastionId = id;
            Weapons = Array.AsReadOnly(weapons);
        }

        internal static OwnedWeaponRosterPresentationState Capture(BattleParticipant participant)
        {
            var bastion = participant.Bastion;
            var weapons = bastion.Modules.OrderBy(module => module.Position.Deck)
                .ThenBy(module => module.Position.X).ThenBy(module => module.Id)
                .SelectMany(module => module.WeaponMounts.OrderBy(mount => mount.MountKey, StringComparer.Ordinal)
                    .Select(mount => new OwnedWeaponPresentationState(participant, module, mount)))
                .ToArray();
            return new OwnedWeaponRosterPresentationState(bastion.Id, weapons);
        }

        public bool TryGetWeapon(Guid moduleId, string mountKey, out OwnedWeaponPresentationState weapon)
        {
            weapon = Weapons.FirstOrDefault(item => item.ModuleId == moduleId &&
                string.Equals(item.MountKey, mountKey, StringComparison.Ordinal));
            return weapon != null;
        }
    }
}
