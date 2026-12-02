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

        public long EnergySpent { get; }

        public Guid? BrigadeId { get; }

        public int? GunneryEfficiencyPercent { get; }

        public WeaponEnergySupplyMode EnergySupplyMode { get; }

        public double? CrewPerformanceRatio { get; }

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
            double? crewPerformanceRatio = null)
        {
            RequestId = requestId;
            WeaponModuleId = weaponModuleId;
            MountKey = mountKey;
            TurnNumber = turnNumber;
            ActionPhase = actionPhase;
            ShotNumber = shotNumber;
            RoundsSpent = roundsSpent;
            EnergySpent = energySpent;
            EnergySupplyMode = energySupplyMode;
            BrigadeId = brigadeId;
            GunneryEfficiencyPercent = gunneryEfficiencyPercent;
            CrewPerformanceRatio = crewPerformanceRatio;
        }
    }
}