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
    /// Read-only facts about an installed own weapon, not readiness assessment
    /// or permission to fire. No domain state or package definition escapes.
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
        public int PreparationProgress { get; }
        public int AimingProgress { get; }
        public int RemainingReloadPhases { get; }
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

        internal OwnedWeaponPresentationState(ModuleInstance module, WeaponMountState mount)
        {
            ModuleId = module.Id;
            MountKey = mount.MountKey;
            WeaponTypeId = mount.Definition.WeaponTypeId;
            Position = module.Position;
            ModuleCondition = module.TechnicalState;
            ModuleControl = module.ControlState;
            DeliveryMode = mount.Definition.DeliveryMode;
            AimModes = mount.Definition.AimModes;
            Stage = mount.Stage;
            PreparationProgress = mount.PreparationProgress;
            AimingProgress = mount.AimingProgress;
            RemainingReloadPhases = mount.RemainingReloadPhases;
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
            var delivery = magazine?.InstalledPackage?.Ammunition.DeliveryProfile;
            HasAmmunitionForDefaultAction = magazine != null &&
                magazine.CanSupplyRounds(magazine.Definition.DefaultRoundsPerAction) &&
                (delivery == null || delivery.Mode == DeliveryMode);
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

        internal static OwnedWeaponRosterPresentationState Capture(Bastion bastion)
        {
            var weapons = bastion.Modules.OrderBy(module => module.Position.Deck)
                .ThenBy(module => module.Position.X).ThenBy(module => module.Id)
                .SelectMany(module => module.WeaponMounts.OrderBy(mount => mount.MountKey, StringComparer.Ordinal)
                    .Select(mount => new OwnedWeaponPresentationState(module, mount)))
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
