using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Power
{
    // Read-only calculations over the installed modules. The caller owns
    // both application of grants and the phase energy timeline.
    internal static class BastionPowerPlanner
    {
        internal static BastionOperationalPowerBalance
            CalculateOperationalPowerBalance(IEnumerable<ModuleInstance> modules)
        {
            long availablePowerGeneration = 0;
            long currentPowerDemand = 0;

            foreach (ModuleInstance module in modules)
            {
                if (!IsAvailableForPowerOperation(module))
                {
                    continue;
                }

                currentPowerDemand +=
                    module.CurrentContinuousPowerDemand;

                if (module.PowerMode != ModulePowerMode.Active)
                {
                    continue;
                }

                IReadOnlyList<PowerGenerationFeatureDefinition>
                    generationFeatures =
                        module.Definition.GetFeatures<
                            PowerGenerationFeatureDefinition>();

                foreach (
                    PowerGenerationFeatureDefinition generation
                    in generationFeatures)
                {
                    availablePowerGeneration +=
                        generation.MaximumPowerOutput;
                }
            }

            return new BastionOperationalPowerBalance(
                availablePowerGeneration:
                    availablePowerGeneration,
                currentPowerDemand:
                    currentPowerDemand);
        }

        internal static bool IsAvailableForPowerOperation(
            ModuleInstance module)
        {
            return module.TechnicalState !=
                    ModuleTechnicalState.Destroyed &&
                module.ControlState ==
                    ModuleControlState.Friendly;
        }

        internal static BastionPowerDistributionResult PreviewPowerDistribution(IEnumerable<ModuleInstance> modules)
        {
            var allocations = new List<ModulePowerAllocation>();
            ModuleInstance[] availableModules = modules.Where(IsAvailableForPowerOperation).ToArray();
            long grossPowerGeneration = 0;
            long totalRequestedDemand = 0;
            long totalGrantedDemand = 0;
            var activeGeneratorIds = new HashSet<Guid>();

            foreach (ModuleInstance module in availableModules)
            {
                totalRequestedDemand += module.RequestedContinuousPowerDemand;

                if (module.RequestedPowerMode == ModulePowerMode.Offline)
                {
                    allocations.Add(CreatePowerAllocation(module, ModulePowerMode.Offline));
                    continue;
                }

                IReadOnlyList<PowerGenerationFeatureDefinition> generationFeatures =
                    module.Definition.GetFeatures<PowerGenerationFeatureDefinition>();

                if (module.RequestedPowerMode != ModulePowerMode.Active || generationFeatures.Count == 0)
                    continue;

                activeGeneratorIds.Add(module.Id);

                foreach (PowerGenerationFeatureDefinition generation in generationFeatures)
                    grossPowerGeneration += generation.MaximumPowerOutput;

                ModulePowerAllocation allocation = CreatePowerAllocation(module, ModulePowerMode.Active);
                totalGrantedDemand += allocation.GrantedDemand;
                allocations.Add(allocation);
            }

            long remainingPower = grossPowerGeneration - totalGrantedDemand;
            IEnumerable<ModuleInstance> consumers = availableModules
                .Where(module => module.RequestedPowerMode != ModulePowerMode.Offline && !activeGeneratorIds.Contains(module.Id))
                .OrderBy(module => module.PowerPriority)
                .ThenBy(module => module.Id);

            foreach (ModuleInstance module in consumers)
            {
                ModulePowerMode grantedMode = ResolveGrantedPowerMode(module, remainingPower);
                ModulePowerAllocation allocation = CreatePowerAllocation(module, grantedMode);
                totalGrantedDemand += allocation.GrantedDemand;
                remainingPower -= allocation.GrantedDemand;
                allocations.Add(allocation);
            }

            return new BastionPowerDistributionResult(grossPowerGeneration, totalRequestedDemand, totalGrantedDemand, allocations);
        }

        // A frozen phase grant is an upper bound. A manual shutdown or an
        // unavailable module cannot be revived by the old allocation.
        internal static ModulePowerMode ResolveProjectedPowerMode(ModuleInstance module, ModulePowerAllocation allocation)
        {
            if (allocation == null || !IsAvailableForPowerOperation(module))
                return ModulePowerMode.Offline;

            return allocation.EffectiveMode > module.RequestedPowerMode ? module.RequestedPowerMode : allocation.EffectiveMode;
        }

        private static ModulePowerMode ResolveGrantedPowerMode(
            ModuleInstance module,
            long remainingPower)
        {
            int requestedDemand =
                module.RequestedContinuousPowerDemand;

            // Орудия и другие механические системы с нулевым
            // потреблением могут работать без электроснабжения.
            if (requestedDemand == 0)
            {
                return module.RequestedPowerMode;
            }

            if (remainingPower >= requestedDemand)
            {
                return module.RequestedPowerMode;
            }

            if (module.RequestedPowerMode ==
                ModulePowerMode.Active)
            {
                int standbyDemand =
                    module.Definition.IdlePowerConsumption;

                if (standbyDemand == 0 ||
                    remainingPower >= standbyDemand)
                {
                    return ModulePowerMode.Standby;
                }
            }

            return ModulePowerMode.Offline;
        }

        private static ModulePowerAllocation CreatePowerAllocation(ModuleInstance module, ModulePowerMode grantedMode)
        {
            int grantedDemand = grantedMode == ModulePowerMode.Active ? module.Definition.ActivePowerConsumption :
                grantedMode == ModulePowerMode.Standby ? module.Definition.IdlePowerConsumption : 0;

            return new ModulePowerAllocation(module.Id, module.RequestedPowerMode, grantedMode,
                module.PowerPriority, module.RequestedContinuousPowerDemand, grantedDemand);
        }
    }
}
