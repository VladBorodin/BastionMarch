using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Combat
{
    // Phase-local assessment. No session, clock authority or resource commit is retained.
    internal static class FirePhaseAssessment
    {
        internal static BattleFireSourceRequest[] CreateSources(BattleTimeSnapshot time,
            IReadOnlyList<BattleFirePlanEntry> confirmedFirePlan,
            IReadOnlyDictionary<Guid, PhaseGridEnergyBudget> budgets)
        {
            return confirmedFirePlan.Where(item => item.Order.ActionPhase == time.CurrentActionPhase)
                .GroupBy(item => item.Order.SourceParticipantId).OrderBy(group => group.Key)
                .Select(group => new BattleFireSourceRequest(group.First().Mapping,
                    budgets.TryGetValue(group.Key, out var budget) ? budget : null, group.Select(item => item.Order)))
                .ToArray();
        }

        internal static Dictionary<Guid, WeaponActionResourceRequest[]> GroupApprovedRequests(BattleFirePhaseResult fire)
        {
            return fire.Orders.GroupBy(item => item.Order.SourceParticipantId)
                .ToDictionary(group => group.Key, group => group.Select(item => item.Order.Resources).ToArray());
        }

        internal static BattleFirePhaseResult Assess(BattleTimeSnapshot time, BattleMovementResult movement,
            BattleFireSourceRequest[] sources, BattleBrigadeTransferRequest[] transfers,
            BattleSpace space, IReadOnlyDictionary<Guid, BattleRosterPlan.Owner> owners,
            IReadOnlyDictionary<Guid, BattleTimeSnapshot> localTimes,
            IReadOnlyList<BattleFirePlanEntry> confirmedFirePlan, BrigadeWorkProfileCatalog profiles)
        {
            if (confirmedFirePlan != null)
            {
                var expected = confirmedFirePlan.Where(item => item.Order.ActionPhase == time.CurrentActionPhase)
                    .ToDictionary(item => item.Order.OrderId);
                foreach (var source in sources.OrderBy(item => item.SourceParticipantId))
                {
                    foreach (var order in source.Orders.OrderBy(item => item.OrderId))
                    {
                        if (!expected.TryGetValue(order.OrderId, out var entry) || !ReferenceEquals(entry.Order, order) ||
                            !ReferenceEquals(entry.Mapping, source.Mapping))
                            return new BattleFirePhaseResult(movement, BattleFirePhaseFailureReason.ConfirmedPlanMismatch, source.SourceParticipantId, order.OrderId);
                        expected.Remove(order.OrderId);
                    }
                }
                if (expected.Count != 0)
                {
                    var missing = expected.Values.OrderBy(item => item.Order.SourceParticipantId).ThenBy(item => item.Order.OrderId).First().Order;
                    return new BattleFirePhaseResult(movement, BattleFirePhaseFailureReason.ConfirmedPlanMismatch, missing.SourceParticipantId, missing.OrderId);
                }
            }

            var ordered = sources.OrderBy(item => item.SourceParticipantId).ToArray();
            var sourceIds = new HashSet<Guid>();
            var orderIds = new HashSet<Guid>();

            foreach (var source in ordered)
            {
                if (!sourceIds.Add(source.SourceParticipantId))
                    return new BattleFirePhaseResult(movement, BattleFirePhaseFailureReason.DuplicateSource, source.SourceParticipantId);

                foreach (var order in source.Orders.OrderBy(item => item.OrderId))
                {
                    if (!orderIds.Add(order.OrderId))
                        return new BattleFirePhaseResult(movement, BattleFirePhaseFailureReason.DuplicateOrder, source.SourceParticipantId, order.OrderId);
                }
            }

            var (transferKeys, transferRejection) = BattleRosterPlan.AssessFireTransferConflicts(
                time, movement, transfers, space, owners, confirmedFirePlan);
            if (transferRejection != null)
                return transferRejection;

            var approved = new List<BattleFireOrderAssessment>();
            var failed = new List<BattleFireReadinessResult>();

            foreach (var source in ordered)
            {
                if (!owners.TryGetValue(
                    source.SourceParticipantId,
                    out var owner))
                {
                    return new BattleFirePhaseResult(
                        movement,
                        BattleFirePhaseFailureReason.SourceNotManaged,
                        source.SourceParticipantId);
                }

                foreach (var order in source.Orders.OrderBy(item => item.OrderId))
                {
                    if (order.Resources.BrigadeId.HasValue &&
                        transferKeys.Contains((
                            source.SourceParticipantId,
                            order.Resources.BrigadeId.Value)))
                    {
                        return new BattleFirePhaseResult(
                            movement,
                            BattleFirePhaseFailureReason.TransferConflict,
                            source.SourceParticipantId,
                            order.OrderId);
                    }
                }

                var pending = source.Orders.ToList();

                while (true)
                {
                    var readiness = BattleFireReadinessAssessor.AssessPrepared(
                        movement.Space,
                        time,
                        localTimes[source.SourceParticipantId], owner.Bastion, owner.ConfirmedPlan,
                        source.Mapping,
                        pending.ToArray(),
                        source.Budget,
                        profiles);

                    if (readiness.IsReady)
                    {
                        approved.AddRange(readiness.Orders);
                        break;
                    }

                    // A collective shortage has no failed order ID. All individual
                    // requests have passed preflight, so choose an affordable subset.
                    if (confirmedFirePlan != null && !readiness.FailedOrderId.HasValue &&
                        IsCollectiveFireEnergyShortage(readiness.ResourceBatchFailureReason,
                            readiness.ResourceSpendFailureReason, readiness.DirectGridFailureReason))
                    {
                        var affordable = SelectAffordableFireOrders(owner.Bastion, source, pending, failed);
                        if (affordable.Length != 0)
                        {
                            var remaining = BattleFireReadinessAssessor.AssessPrepared(movement.Space, time,
                                localTimes[source.SourceParticipantId], owner.Bastion, owner.ConfirmedPlan,
                                source.Mapping, affordable, source.Budget, profiles);
                            if (!remaining.IsReady)
                                throw new InvalidOperationException("Affordable fire orders failed readiness preflight.");
                            approved.AddRange(remaining.Orders);
                        }
                        break;
                    }

                    bool canSkip = confirmedFirePlan != null &&
                        readiness.FailedOrderId.HasValue &&
                        IsUnavailableConfirmedFireOrder(readiness);

                    if (!canSkip)
                    {
                        return new BattleFirePhaseResult(
                            movement,
                            BattleFirePhaseFailureReason.ReadinessRejected,
                            source.SourceParticipantId,
                            readinessFailure: readiness);
                    }

                    int removed = pending.RemoveAll(
                        item => item.OrderId == readiness.FailedOrderId.Value);

                    if (removed != 1)
                    {
                        throw new InvalidOperationException(
                            "Failed fire order could not be uniquely identified.");
                    }

                    failed.Add(readiness);

                    if (pending.Count == 0)
                        break;
                }
            }

            return new BattleFirePhaseResult(
                movement,
                BattleFirePhaseFailureReason.None,
                orders: approved.ToArray(),
                failedOrders: failed.ToArray());
        }

        // Greedy pulse allocation uses module power priority, then physical
        // grid position and mount key. These are stable across scenario rebuilds.
        // Candidate batches are read-only and always include the accepted prefix,
        // so shared energy cannot be promised twice. No actual spend occurs here.
        private static BattleFireOrder[] SelectAffordableFireOrders(Bastion bastion,
            BattleFireSourceRequest source, IEnumerable<BattleFireOrder> pending,
            List<BattleFireReadinessResult> failed)
        {
            var modules = bastion.Modules.ToDictionary(module => module.Id);
            var ordered = pending.OrderBy(order => modules[order.Resources.WeaponModuleId].PowerPriority)
                .ThenBy(order => modules[order.Resources.WeaponModuleId].Position.Deck)
                .ThenBy(order => modules[order.Resources.WeaponModuleId].Position.X)
                .ThenBy(order => order.Resources.MountKey, StringComparer.Ordinal);
            var accepted = new List<BattleFireOrder>();
            foreach (var order in ordered)
            {
                var batch = WeaponActionResourceBatch.Prepare(bastion,
                    accepted.Select(item => item.Resources).Concat(new[] { order.Resources }), source.Budget);
                if (batch.IsApproved)
                {
                    accepted.Add(order);
                    continue;
                }

                if (!IsCollectiveFireEnergyShortage(batch.FailureReason,
                    batch.ResourceBatchFailureReason, batch.DirectGridFailureReason))
                    throw new InvalidOperationException("Unexpected failure during fire energy allocation: " + batch.FailureReason);

                failed.Add(new BattleFireReadinessResult(BattleFireReadinessFailureReason.ResourcesNotReady,
                    order.OrderId, resources: batch));
            }
            return accepted.ToArray();
        }

        private static bool IsCollectiveFireEnergyShortage(WeaponActionResourceBatchFailureReason reason,
            CombatResourceBatchFailureReason spendReason, WeaponDirectGridAllocationFailureReason gridReason)
        {
            return (reason == WeaponActionResourceBatchFailureReason.ResourceBatchRejected &&
                    spendReason == CombatResourceBatchFailureReason.InsufficientEnergy) ||
                (reason == WeaponActionResourceBatchFailureReason.DirectGridBatchRejected &&
                    gridReason == WeaponDirectGridAllocationFailureReason.InsufficientEnergy);
        }

        // Only ordinary changes in the world may invalidate a confirmed shot.
        // Invalid input and broken configuration remain phase-level failures.
        private static bool IsUnavailableConfirmedFireOrder(BattleFireReadinessResult readiness)
        {
            switch (readiness.FailureReason)
            {
                case BattleFireReadinessFailureReason.SpatialRejected:
                    var spatial = readiness.SpatialFailure;
                    if (spatial == null)
                        return false;

                    return spatial.FailureReason == BattleFireOrderFailureReason.SourceModuleNotFound ||
                        spatial.FailureReason == BattleFireOrderFailureReason.MountNotFound ||
                        spatial.FailureReason == BattleFireOrderFailureReason.TargetOutOfRange ||
                        spatial.FailureReason == BattleFireOrderFailureReason.TargetOutsideAimSector ||
                        spatial.FailureReason == BattleFireOrderFailureReason.UnsupportedAimKind ||
                        spatial.FailureReason == BattleFireOrderFailureReason.WeaponExteriorConnectionUnavailable ||
                        spatial.FailureReason == BattleFireOrderFailureReason.WeaponLaunchAnchorUnavailable ||
                        spatial.FailureReason == BattleFireOrderFailureReason.WeaponPathObstructed ||
                        spatial.FailureReason == BattleFireOrderFailureReason.WeaponPathUnsupported ||
                        spatial.FailureReason == BattleFireOrderFailureReason.WeaponPathGeometryInvalid ||
                        (spatial.FailureReason == BattleFireOrderFailureReason.TargetUnresolved &&
                            (spatial.ResolvedAim?.FailureReason == BattleAimFailureReason.ParticipantNotFound ||
                             spatial.ResolvedAim?.FailureReason == BattleAimFailureReason.GeometryNotConfigured ||
                             spatial.ResolvedAim?.FailureReason == BattleAimFailureReason.PointOutsideEnvelope));

                case BattleFireReadinessFailureReason.AimTargetMismatch:
                    return true;

                case BattleFireReadinessFailureReason.CrewNotReady:
                    return readiness.CrewFailureReason == WeaponActionCrewFailureReason.BrigadeNotFound ||
                        readiness.CrewFailureReason == WeaponActionCrewFailureReason.BrigadeDisbanded ||
                        readiness.CrewFailureReason == WeaponActionCrewFailureReason.InsufficientPersonnel ||
                        readiness.CrewFailureReason == WeaponActionCrewFailureReason.BrigadeNotDeployed ||
                        readiness.CrewFailureReason == WeaponActionCrewFailureReason.BrigadeInOtherModule;

                case BattleFireReadinessFailureReason.ResourcesNotReady:
                    if (readiness.ResourceBatchFailureReason != WeaponActionResourceBatchFailureReason.ActionNotReady)
                        return false;

                    var resource = readiness.ResourceFailure;
                    return resource != null &&
                        (resource.ResourceFailureReason == WeaponResourceReadinessFailureReason.WeaponNotReady ||
                            resource.ResourceFailureReason == WeaponResourceReadinessFailureReason.WeaponModuleUnavailable ||
                            resource.ResourceFailureReason == WeaponResourceReadinessFailureReason.WeaponModuleCriticalDamage ||
                            resource.ResourceFailureReason == WeaponResourceReadinessFailureReason.WeaponModuleMissing ||
                            resource.ResourceFailureReason == WeaponResourceReadinessFailureReason.MountMissing ||
                            resource.ResourceFailureReason == WeaponResourceReadinessFailureReason.MagazineNotLoaded ||
                            resource.ResourceFailureReason == WeaponResourceReadinessFailureReason.AmmunitionDeliveryModeMismatch ||
                            resource.ResourceFailureReason == WeaponResourceReadinessFailureReason.InsufficientRounds ||
                            resource.DirectGridFailureReason == WeaponDirectGridAllocationFailureReason.GridNotActive ||
                            resource.DirectGridFailureReason == WeaponDirectGridAllocationFailureReason.InsufficientEnergy ||
                            resource.CapacitorFailureReason == WeaponCapacitorAllocationFailureReason.InsufficientEnergy ||
                            resource.CapacitorFailureReason == WeaponCapacitorAllocationFailureReason.SharedConnectionBroken ||
                            resource.CapacitorFailureReason == WeaponCapacitorAllocationFailureReason.SourceModuleMissing ||
                            resource.CapacitorFailureReason == WeaponCapacitorAllocationFailureReason.SourceModuleUnavailable);

                default:
                    return false;
            }
        }
    }
}
