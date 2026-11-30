using System;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Turns.Orders;

namespace BastionMarch.Simulation.Turns.Planning
{
    public sealed class WeaponPreparationPlanningResult
    {
        public PrepareWeaponMountOrder Order { get; }

        public WeaponPreparationPlanningFailureReason FailureReason { get; }

        public WeaponMountPreparationFailureReason DomainFailureReason { get; }

        public bool IsSuccess =>
            FailureReason == WeaponPreparationPlanningFailureReason.None;

        private WeaponPreparationPlanningResult(
            PrepareWeaponMountOrder order,
            WeaponPreparationPlanningFailureReason failureReason,
            WeaponMountPreparationFailureReason domainFailureReason)
        {
            Order = order;
            FailureReason = failureReason;
            DomainFailureReason = domainFailureReason;
        }

        public static WeaponPreparationPlanningResult Success(
            PrepareWeaponMountOrder order)
        {
            if (order == null)
                throw new ArgumentNullException(nameof(order));

            return new WeaponPreparationPlanningResult(
                order,
                WeaponPreparationPlanningFailureReason.None,
                WeaponMountPreparationFailureReason.None);
        }

        public static WeaponPreparationPlanningResult Rejected(
            WeaponPreparationPlanningFailureReason reason)
        {
            if (reason == WeaponPreparationPlanningFailureReason.None ||
                reason == WeaponPreparationPlanningFailureReason.WeaponPreparationRejected)
            {
                throw new ArgumentException(
                    "Use a specific domain reason for weapon rejection.",
                    nameof(reason));
            }

            return new WeaponPreparationPlanningResult(
                null,
                reason,
                WeaponMountPreparationFailureReason.None);
        }

        public static WeaponPreparationPlanningResult RejectedDomain(
            WeaponMountPreparationFailureReason reason)
        {
            if (reason == WeaponMountPreparationFailureReason.None)
            {
                throw new ArgumentException(
                    "Domain rejection requires a reason.",
                    nameof(reason));
            }

            return new WeaponPreparationPlanningResult(
                null,
                WeaponPreparationPlanningFailureReason.WeaponPreparationRejected,
                reason);
        }
    }
}
