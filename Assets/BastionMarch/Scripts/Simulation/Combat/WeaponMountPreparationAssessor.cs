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

            if (brigade.CurrentPersonnel <
                mount.Definition.RequiredGunners)
            {
                return WeaponMountPreparationFailureReason
                    .InsufficientPersonnel;
            }

            if (mount.Stage != WeaponMountStage.Idle &&
                mount.Stage != WeaponMountStage.Preparing &&
                mount.Stage != WeaponMountStage.Aiming)
            {
                return WeaponMountPreparationFailureReason
                    .MountUnavailable;
            }

            return WeaponMountPreparationFailureReason.None;
        }
    }
}