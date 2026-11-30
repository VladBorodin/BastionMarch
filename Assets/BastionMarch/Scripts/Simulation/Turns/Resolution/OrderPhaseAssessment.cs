using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Simulation.Turns.Resolution
{
    /// <summary>
    /// Read-only результат проверки возможности
    /// выполнить scheduled Order tick.
    /// </summary>
    public sealed class OrderPhaseAssessment
    {
        public Guid OrderId
        {
            get;
        }

        public int ActionPhase
        {
            get;
        }

        public bool RequiresExecutionStart
        {
            get;
        }

        public OrderPhaseAssessmentFailureReason FailureReason
        {
            get;
        }

        public BrigadeMoveAssessment MoveAssessment { 
            get; 
        }


        public WeaponMountPreparationFailureReason? WeaponPreparationFailureReason 
        { 
            get; 
        }

        public WeaponMountReloadFailureReason? WeaponReloadFailureReason
        {
            get;
        }

        public bool IsAllowed =>
            FailureReason ==
            OrderPhaseAssessmentFailureReason.None;

        private OrderPhaseAssessment(
            Guid orderId,
            int actionPhase,
            bool requiresExecutionStart,
            OrderPhaseAssessmentFailureReason failureReason,
            BrigadeMoveAssessment moveAssessment = null,
            WeaponMountPreparationFailureReason? weaponPreparationFailureReason = null,
            WeaponMountReloadFailureReason? weaponReloadFailureReason = null)
        {
            WeaponPreparationFailureReason = weaponPreparationFailureReason;
            WeaponReloadFailureReason = weaponReloadFailureReason;
            MoveAssessment = moveAssessment;
            if (orderId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Order id cannot be empty.",
                    nameof(orderId));
            }

            if (actionPhase < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(actionPhase));
            }

            OrderId =
                orderId;

            ActionPhase =
                actionPhase;

            RequiresExecutionStart =
                requiresExecutionStart;

            FailureReason =
                failureReason;
        }

        public static OrderPhaseAssessment Allowed(
            Guid orderId,
            int actionPhase,
            bool requiresExecutionStart)
        {
            return new OrderPhaseAssessment(
                orderId,
                actionPhase,
                requiresExecutionStart,
                OrderPhaseAssessmentFailureReason.None);
        }

        public static OrderPhaseAssessment Rejected(
            Guid orderId,
            int actionPhase,
            OrderPhaseAssessmentFailureReason
                failureReason)
        {
            if (failureReason ==
                OrderPhaseAssessmentFailureReason.None)
            {
                throw new ArgumentException(
                    "Rejected assessment requires " +
                    "a failure reason.",
                    nameof(failureReason));
            }

            return new OrderPhaseAssessment(
                orderId,
                actionPhase,
                requiresExecutionStart: false,
                failureReason);
        }

        public static OrderPhaseAssessment RejectedMove(
            Guid orderId,
            int actionPhase,
            BrigadeMoveAssessment moveAssessment)
        {
            if (moveAssessment == null)
            {
                throw new ArgumentNullException(nameof(moveAssessment));
            }

            if (moveAssessment.IsAllowed)
            {
                throw new ArgumentException(
                    "Rejected move requires a failed domain assessment.",
                    nameof(moveAssessment));
            }

            return new OrderPhaseAssessment(
                orderId,
                actionPhase,
                requiresExecutionStart: false,
                OrderPhaseAssessmentFailureReason.MoveDomainRejected,
                moveAssessment);
        }

        public static OrderPhaseAssessment RejectedWeapon(
            Guid orderId,
            int actionPhase,
            WeaponMountPreparationFailureReason reason)
        {
            if (reason == WeaponMountPreparationFailureReason.None)
            {
                throw new ArgumentException(
                    "Rejected weapon preparation requires a failure reason.",
                    nameof(reason));
            }

            return new OrderPhaseAssessment(
                orderId,
                actionPhase,
                requiresExecutionStart: false,
                OrderPhaseAssessmentFailureReason.WeaponPreparationRejected,
                moveAssessment: null,
                weaponPreparationFailureReason: reason);
        }
    
        public static OrderPhaseAssessment RejectedReload(
            Guid orderId,
            int actionPhase,
            WeaponMountReloadFailureReason reason)
        {
            if (reason == WeaponMountReloadFailureReason.None)
            {
                throw new ArgumentException(
                    "Rejected weapon reload requires a failure reason.",
                    nameof(reason));
            }

            return new OrderPhaseAssessment(
                orderId,
                actionPhase,
                requiresExecutionStart: false,
                OrderPhaseAssessmentFailureReason.WeaponReloadRejected,
                moveAssessment: null,
                weaponPreparationFailureReason: null,
                weaponReloadFailureReason: reason);
        }
    }
}