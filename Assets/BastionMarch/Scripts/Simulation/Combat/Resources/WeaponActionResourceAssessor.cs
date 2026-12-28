using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Unified resource assessment for one installed weapon.
    ///
    /// Checks mount readiness, ammunition and the configured
    /// pulse energy source.
    ///
    /// Does not consume resources, reserve energy, record shots,
    /// validate crew or resolve targets.
    /// </summary>
    public static class WeaponActionResourceAssessor
    {
        public static WeaponActionResourceAssessment Assess(
            Bastion bastion,
            Guid requestId,
            Guid weaponModuleId,
            string mountKey,
            int? requestedRounds = null,
            PhaseGridEnergyBudget gridBudget = null,
            WeaponCapacitorLink capacitorLink = null)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));

            if (requestId == Guid.Empty)
                throw new ArgumentException(
                    "Request id is required.", nameof(requestId));

            if (weaponModuleId == Guid.Empty)
                throw new ArgumentException(
                    "Weapon module id is required.",
                    nameof(weaponModuleId));

            if (string.IsNullOrWhiteSpace(mountKey))
                throw new ArgumentException(
                    "Mount key is required.", nameof(mountKey));

            if (requestedRounds.HasValue &&
                requestedRounds.Value <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(requestedRounds));
            }

            if (!bastion.TryGetModule(
                    weaponModuleId,
                    out ModuleInstance module))
            {
                return Reject(
                    WeaponResourceReadinessFailureReason
                        .WeaponModuleMissing);
            }

            var moduleFailure = AssessModuleAvailability(module);
            if (moduleFailure != WeaponResourceReadinessFailureReason.None)
                return Reject(moduleFailure);

            if (!module.TryGetWeaponMount(
                    mountKey,
                    out WeaponMountState mount))
            {
                return Reject(
                    WeaponResourceReadinessFailureReason
                        .MountMissing);
            }

            var resourceReason =
                WeaponResourceReadinessAssessor
                    .AssessMountAndAmmunition(
                        mount,
                        requestedRounds);

            if (resourceReason !=
                WeaponResourceReadinessFailureReason.None)
            {
                return Reject(resourceReason);
            }

            if (capacitorLink != null &&
                mount.Definition.EnergySupplyMode !=
                    WeaponEnergySupplyMode.SharedAccumulator)
            {
                return Reject(
                    WeaponResourceReadinessFailureReason
                        .UnexpectedCapacitorLink);
            }

            switch (mount.Definition.EnergySupplyMode)
            {
                case WeaponEnergySupplyMode.None:
                    return new WeaponActionResourceAssessment();

                case WeaponEnergySupplyMode.DirectGrid:
                {
                    if (gridBudget == null)
                    {
                        return Reject(
                            WeaponResourceReadinessFailureReason
                                .GridBudgetMissing);
                    }

                    var request =
                        new WeaponDirectGridPulseRequest(
                            requestId,
                            weaponModuleId,
                            mountKey);

                    var allocation =
                        WeaponDirectGridPulseAllocation.Prepare(
                            bastion,
                            gridBudget,
                            new[] { request });

                    return new WeaponActionResourceAssessment(
                        directGridFailureReason:
                            allocation.FailureReason);
                }

                case WeaponEnergySupplyMode.LocalAccumulator:
                case WeaponEnergySupplyMode.SharedAccumulator:
                {
                    var request =
                        new WeaponCapacitorPulseRequest(
                            requestId,
                            weaponModuleId,
                            mountKey,
                            capacitorLink);

                    var allocation =
                        WeaponCapacitorPulseAllocation.Prepare(
                            bastion,
                            new[] { request });

                    return new WeaponActionResourceAssessment(
                        capacitorFailureReason:
                            allocation.FailureReason);
                }

                default:
                    throw new InvalidOperationException(
                        "Unsupported weapon energy supply mode.");
            }
        }

        /// <summary>Local module condition/control check only, no action identity or phase budget.</summary>
        public static WeaponResourceReadinessFailureReason AssessModuleAvailability(ModuleInstance module)
        {
            if (module == null)
                return WeaponResourceReadinessFailureReason.WeaponModuleMissing;
            if (module.TechnicalState == ModuleTechnicalState.Destroyed ||
                module.ControlState != ModuleControlState.Friendly)
                return WeaponResourceReadinessFailureReason.WeaponModuleUnavailable;
            if (module.TechnicalState == ModuleTechnicalState.Critical)
                return WeaponResourceReadinessFailureReason.WeaponModuleCriticalDamage;
            return WeaponResourceReadinessFailureReason.None;
        }

        private static WeaponActionResourceAssessment Reject(
            WeaponResourceReadinessFailureReason reason)
        {
            return new WeaponActionResourceAssessment(
                resourceFailureReason: reason);
        }
    }
}