using System;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Immutable record of a successfully executed weapon action.
    /// Describes consumed resources and mount state progression.
    /// Does not describe a projectile, target or impact.
    /// </summary>
    public sealed class WeaponActionExecutionRecord
    {
        public Guid RequestId { get; }

        public Guid WeaponModuleId { get; }

        public string MountKey { get; }

        public int TurnNumber { get; }

        public int ActionPhase { get; }

        public int ShotNumber { get; }

        public int RoundsSpent { get; }

        /// <summary>
        /// Immutable definition of the package used at launch, not its mutable
        /// magazine state. Null for actions that spend no ammunition.
        /// </summary>
        public AmmoPackageDefinition ConsumedAmmoPackage { get; }

        public AmmunitionDefinition Ammunition => ConsumedAmmoPackage?.Ammunition;

        public string AmmunitionId => Ammunition?.Id;

        // Immutable delivery data captured when the action is executed.
        public WeaponDeliveryProfile DeliveryProfile { get; }

        // Per consumed round, or per action for ammunition-free weapons.
        public WeaponImpactProfile ImpactProfile { get; }

        // Base spread at launch, before situational modifiers or random samples.
        public WeaponAccuracyProfile AccuracyProfile { get; }

        public long EnergySpent { get; }

        public Guid? BrigadeId { get; }

        public int? GunneryEfficiencyPercent { get; }

        public WeaponEnergySupplyMode EnergySupplyMode { get; }

        public double? CrewPerformanceRatio { get; }

        // Experience of the firing crew at execution; null for automated mounts.
        public int? CrewExperience { get; }

        public int? CrewPerformancePercent =>
            CrewPerformanceRatio.HasValue
                ? (int)Math.Round(CrewPerformanceRatio.Value * 100)
                : (int?)null;

        internal WeaponActionExecutionRecord(
            Guid requestId,
            Guid weaponModuleId,
            string mountKey,
            int turnNumber,
            int actionPhase,
            int shotNumber,
            int roundsSpent,
            long energySpent,
            WeaponEnergySupplyMode energySupplyMode,
            Guid? brigadeId = null,
            int? gunneryEfficiencyPercent = null,
            double? crewPerformanceRatio = null,
            AmmoPackageDefinition consumedAmmoPackage = null,
            WeaponDeliveryProfile deliveryProfile = null,
            WeaponImpactProfile impactProfile = null,
            WeaponAccuracyProfile accuracyProfile = null,
            int? crewExperience = null)
        {
            RequestId = requestId;
            WeaponModuleId = weaponModuleId;
            MountKey = mountKey;
            TurnNumber = turnNumber;
            ActionPhase = actionPhase;
            ShotNumber = shotNumber;
            RoundsSpent = roundsSpent;
            ConsumedAmmoPackage = consumedAmmoPackage;
            DeliveryProfile = deliveryProfile;
            ImpactProfile = impactProfile;
            AccuracyProfile = accuracyProfile;
            EnergySpent = energySpent;
            EnergySupplyMode = energySupplyMode;
            BrigadeId = brigadeId;
            GunneryEfficiencyPercent = gunneryEfficiencyPercent;
            CrewPerformanceRatio = crewPerformanceRatio;
            CrewExperience = crewExperience;
        }
    }
}