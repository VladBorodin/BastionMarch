
using System;

namespace BastionMarch.Simulation.Turns.Planning
{
    public sealed class RoutePlanningResult
    {
        // On success exactly one of the three route views is populated.
        public BrigadeRoutePlan RoutePlan { get; }
        public BrigadeLadderRoutePlan LadderRoutePlan { get; }
        public BrigadeTraversalRoutePlan TraversalRoutePlan { get; }

        public MovePlanningFailureReason FailureReason { get; }

        public bool IsSuccess =>
            FailureReason == MovePlanningFailureReason.None;

        private RoutePlanningResult(
            BrigadeRoutePlan routePlan,
            MovePlanningFailureReason failureReason,
            BrigadeLadderRoutePlan ladderRoutePlan = null,
            BrigadeTraversalRoutePlan traversalRoutePlan = null)
        {
            RoutePlan = routePlan;
            LadderRoutePlan = ladderRoutePlan;
            TraversalRoutePlan = traversalRoutePlan;
            FailureReason = failureReason;
        }

        public static RoutePlanningResult Success(
            BrigadeRoutePlan routePlan)
        {
            if (routePlan == null)
                throw new ArgumentNullException(nameof(routePlan));

            return new RoutePlanningResult(
                routePlan,
                MovePlanningFailureReason.None);
        }

        internal static RoutePlanningResult SuccessForLadder(BrigadeLadderRoutePlan plan)
        {
            if (plan == null)
                throw new ArgumentNullException(nameof(plan));
            return new RoutePlanningResult(null, MovePlanningFailureReason.None, plan);
        }

        internal static RoutePlanningResult SuccessForTraversal(BrigadeTraversalRoutePlan plan)
        {
            if (plan == null)
                throw new ArgumentNullException(nameof(plan));
            return new RoutePlanningResult(null, MovePlanningFailureReason.None, null, plan);
        }

        public static RoutePlanningResult Rejected(
            MovePlanningFailureReason reason)
        {
            if (reason == MovePlanningFailureReason.None)
                throw new ArgumentOutOfRangeException(nameof(reason));

            return new RoutePlanningResult(null, reason);
        }
    }
}
