using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns.Orders;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Read-only проверка допуска бригады
    /// к перезарядке оружейной установки.
    ///
    /// Не изменяет состояние игрового мира.
    /// </summary>
    public static class WeaponMountReloadAssessor
    {
        public static WeaponMountReloadFailureReason Assess(
            Bastion bastion,
            ReloadWeaponMountOrder order)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));

            if (order == null)
                throw new ArgumentNullException(nameof(order));

            if (!bastion.TryGetBrigade(
                    order.BrigadeId, out Brigade brigade))
            {
                return WeaponMountReloadFailureReason.BrigadeNotFound;
            }

            if (brigade.IsDisbanded)
                return WeaponMountReloadFailureReason.BrigadeDisbanded;

            if (brigade.WorkCapablePersonnel == 0)
                return WeaponMountReloadFailureReason.InsufficientPersonnel;

            if (!bastion.TryGetModule(
                    order.ModuleId, out ModuleInstance module))
            {
                return WeaponMountReloadFailureReason.ModuleNotFound;
            }

            if (!bastion.TryGetBrigadeLocation(
                    order.BrigadeId, out ModuleInstance location))
            {
                return WeaponMountReloadFailureReason.BrigadeNotDeployed;
            }

            if (location.Id != module.Id)
            {
                return WeaponMountReloadFailureReason
                    .BrigadeInOtherModule;
            }

            if (module.TechnicalState ==
                ModuleTechnicalState.Destroyed)
            {
                return WeaponMountReloadFailureReason.ModuleDestroyed;
            }

            if (brigade.IsSecuring(module))
                return WeaponMountReloadFailureReason.InsufficientPersonnel;

            if (module.ControlState != ModuleControlState.Friendly)
            {
                return WeaponMountReloadFailureReason
                    .ModuleNotFriendlyControlled;
            }

            if (!module.TryGetWeaponMount(
                    order.MountKey, out WeaponMountState mount))
            {
                return WeaponMountReloadFailureReason
                    .WeaponMountNotFound;
            }

            if (mount.Stage != WeaponMountStage.Recovering ||
                !mount.IsReloading)
            {
                return WeaponMountReloadFailureReason
                    .MountNotReloading;
            }

            return WeaponMountReloadFailureReason.None;
        }
    }
}
