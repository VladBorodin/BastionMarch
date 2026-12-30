using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns.Orders;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Read-only проверка допуска бригады
    /// к подготовке оружейной установки.
    ///
    /// Не изменяет Bastion, Brigade или WeaponMountState.
    /// </summary>
    public static class WeaponMountPreparationAssessor
    {
        public static WeaponMountPreparationFailureReason Assess(
            Bastion bastion,
            PrepareWeaponMountOrder order)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));

            if (order == null)
                throw new ArgumentNullException(nameof(order));

            if (!bastion.TryGetBrigade(
                    order.BrigadeId, out Brigade brigade))
            {
                return WeaponMountPreparationFailureReason.BrigadeNotFound;
            }

            if (brigade.IsDisbanded)
                return WeaponMountPreparationFailureReason.BrigadeDisbanded;

            if (brigade.WorkCapablePersonnel == 0)
                return WeaponMountPreparationFailureReason.InsufficientPersonnel;

            if (!bastion.TryGetModule(
                    order.ModuleId, out ModuleInstance module))
            {
                return WeaponMountPreparationFailureReason.ModuleNotFound;
            }

            if (!bastion.TryGetBrigadeLocation(
                    order.BrigadeId, out ModuleInstance location))
            {
                return WeaponMountPreparationFailureReason.BrigadeNotDeployed;
            }

            if (location.Id != module.Id)
            {
                return WeaponMountPreparationFailureReason
                    .BrigadeInOtherModule;
            }

            if (module.TechnicalState == ModuleTechnicalState.Destroyed)
                return WeaponMountPreparationFailureReason.ModuleDestroyed;

            if (brigade.IsSecuring(module))
                return WeaponMountPreparationFailureReason.InsufficientPersonnel;

            if (module.ControlState != ModuleControlState.Friendly)
            {
                return WeaponMountPreparationFailureReason
                    .ModuleNotFriendlyControlled;
            }

            if (!module.TryGetWeaponMount(
                    order.MountKey, out WeaponMountState mount))
            {
                return WeaponMountPreparationFailureReason
                    .WeaponMountNotFound;
            }

            if (order.Target != null && !mount.Definition.SupportsAimKind(order.Target.Kind))
                return WeaponMountPreparationFailureReason.UnsupportedAimKind;

            if (!mount.CanApplyPreparationPhase(order.Target))
            {
                return WeaponMountPreparationFailureReason
                    .MountUnavailable;
            }

            return WeaponMountPreparationFailureReason.None;
        }
    }
}
