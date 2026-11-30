using System;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Turns.Orders;

namespace BastionMarch.Simulation.Turns.Planning
{
    public sealed class WeaponReloadPlanningResult
    {
        public ReloadWeaponMountOrder Order { get; }

        public WeaponReloadPlanningFailureReason FailureReason { get; }

        public WeaponMountReloadFailureReason DomainFailureReason { get; }

        public bool IsSuccess =>
            FailureReason == WeaponReloadPlanningFailureReason.None;

        private WeaponReloadPlanningResult(
            ReloadWeaponMountOrder order,
            WeaponReloadPlanningFailureReason failureReason,
            WeaponMountReloadFailureReason domainFailureReason)
        {
            Order = order;
            FailureReason = failureReason;
            DomainFailureReason = domainFailureReason;
        }

        public static WeaponReloadPlanningResult Success(
            ReloadWeaponMountOrder order)
        {
            if (order == null)
                throw new ArgumentNullException(nameof(order));

            return new WeaponReloadPlanningResult(
                order,
                WeaponReloadPlanningFailureReason.None,
                WeaponMountReloadFailureReason.None);
        }

        public static WeaponReloadPlanningResult Rejected(
            WeaponReloadPlanningFailureReason reason)
        {
            if (reason == WeaponReloadPlanningFailureReason.None ||
                reason == WeaponReloadPlanningFailureReason.WeaponReloadRejected)
            {
                throw new ArgumentException(
                    "Use a specific domain reason for reload rejection.",
                    nameof(reason));
            }

            return new WeaponReloadPlanningResult(
                null,
                reason,
                WeaponMountReloadFailureReason.None);
        }

        public static WeaponReloadPlanningResult RejectedDomain(
            WeaponMountReloadFailureReason reason)
        {
            if (reason == WeaponMountReloadFailureReason.None)
            {
                throw new ArgumentException(
                    "Domain rejection requires a reason.",
                    nameof(reason));
            }

            return new WeaponReloadPlanningResult(
                null,
                WeaponReloadPlanningFailureReason.WeaponReloadRejected,
                reason);
        }
    }
}
