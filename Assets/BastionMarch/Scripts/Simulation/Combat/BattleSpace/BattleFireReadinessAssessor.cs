using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Read-only preflight of one bastion's firing intentions against an existing
    /// owned phase budget and confirmed local plan. Does not open a budget,
    /// reserve a brigade, authorize execution or advance either clock.
    /// </summary>
    public static class BattleFireReadinessAssessor
    {
        public static BattleFireReadinessResult Assess(BattleSpace space, BattleTimeSnapshot time,
            BastionTurnSession session, BastionBattleGridMapping mapping, IEnumerable<BattleFireOrder> orders,
            PhaseGridEnergyBudget budget, BrigadeWorkProfileCatalog profiles)
        {
            if (space == null) throw new ArgumentNullException(nameof(space));
            if (time == null) throw new ArgumentNullException(nameof(time));
            if (session == null) throw new ArgumentNullException(nameof(session));
            if (mapping == null) throw new ArgumentNullException(nameof(mapping));
            if (orders == null) throw new ArgumentNullException(nameof(orders));
            if (profiles == null) throw new ArgumentNullException(nameof(profiles));

            BattleFireOrder[] items = orders.ToArray();
            if (items.Any(item => item == null))
                throw new ArgumentException("Orders cannot contain null.", nameof(orders));

            return AssessPrepared(space, time, new BattleTimeSnapshot(session.Cycle), session.Bastion,
                session.ConfirmedPlan, mapping, items, budget, profiles);
        }

        // Internal input is materialized and validated by the caller. The local
        // time snapshot carries no authority to advance either clock.
        internal static BattleFireReadinessResult AssessPrepared(BattleSpace space, BattleTimeSnapshot time,
            BattleTimeSnapshot cycle, Bastion bastion, ConfirmedTurnPlan plan,
            BastionBattleGridMapping mapping, BattleFireOrder[] items,
            PhaseGridEnergyBudget budget, BrigadeWorkProfileCatalog profiles)
        {
            BattleFireReadinessResult Reject(BattleFireReadinessFailureReason reason, BattleFireOrder order = null)
                => new BattleFireReadinessResult(reason, order?.OrderId);

            if (time.Stage != TurnStage.ActionResolution || cycle.Stage != time.Stage ||
                cycle.TurnNumber != time.TurnNumber || cycle.CurrentActionPhase != time.CurrentActionPhase ||
                cycle.ActionPhaseCount != time.ActionPhaseCount || plan == null)
                return Reject(BattleFireReadinessFailureReason.WrongPhase);

            if (items.Length == 0)
                return Reject(BattleFireReadinessFailureReason.EmptyBatch);

            if (budget == null)
                return Reject(BattleFireReadinessFailureReason.BudgetMissing);

            if (!bastion.OwnsPhaseGridEnergyBudget(budget) || budget.TurnNumber != time.TurnNumber ||
                budget.ActionPhase != time.CurrentActionPhase ||
                budget.EnergyUnitsPerPowerUnitPerPhase != BastionTurnSession.DefaultEnergyUnitsPerPowerUnitPerPhase)
                return Reject(BattleFireReadinessFailureReason.BudgetMismatch);

            if (budget.IsClosed)
                return Reject(BattleFireReadinessFailureReason.BudgetClosed);

            if (!space.TryGetParticipant(bastion.Id, out BattleParticipant source) ||
                !ReferenceEquals(source.Bastion, bastion))
                return Reject(BattleFireReadinessFailureReason.SourceMismatch);

            items = items.OrderBy(item => item.Resources.WeaponModuleId)
                .ThenBy(item => item.Resources.MountKey, StringComparer.Ordinal).ThenBy(item => item.OrderId).ToArray();

            var ids = new HashSet<Guid>();
            var mounts = new HashSet<(Guid ModuleId, string MountKey)>();
            var brigades = new HashSet<Guid>();
            var spatial = new List<BattleFireOrderAssessment>();
            var phaseReservations = plan.PhaseReservations.Where(item => item.ActionPhase == time.CurrentActionPhase).ToArray();
            var reservedOrders = new HashSet<Guid>(phaseReservations.Select(item => item.OrderId));
            var localOrders = plan.Orders.Where(item => reservedOrders.Contains(item.OrderId)).ToArray();

            foreach (BattleFireOrder order in items)
            {
                var request = order.Resources;
                if (order.SourceParticipantId != source.Id)
                    return Reject(BattleFireReadinessFailureReason.SourceMismatch, order);
                if (!ids.Add(order.OrderId))
                    return Reject(BattleFireReadinessFailureReason.DuplicateOrder, order);
                if (!mounts.Add((request.WeaponModuleId, request.MountKey)))
                    return Reject(BattleFireReadinessFailureReason.DuplicateMount, order);
                if (request.BrigadeId.HasValue && !brigades.Add(request.BrigadeId.Value))
                    return Reject(BattleFireReadinessFailureReason.DuplicateBrigade, order);
            }

            foreach (BattleFireOrder order in items)
            {
                var request = order.Resources;
                var assessment = BattleFireOrderAssessor.Assess(space, time, order, mapping);
                if (!assessment.IsSuccess)
                    return new BattleFireReadinessResult(BattleFireReadinessFailureReason.SpatialRejected, order.OrderId, assessment);

                if (plan.Orders.Any(item => item.OrderId == order.OrderId))
                    return Reject(BattleFireReadinessFailureReason.LocalOrderConflict, order);
                if (request.BrigadeId.HasValue && !plan.Participants.Any(item => item.BrigadeId == request.BrigadeId.Value))
                    return Reject(BattleFireReadinessFailureReason.BrigadeNotInPlan, order);
                if (request.BrigadeId.HasValue && phaseReservations.Any(item => item.BrigadeId == request.BrigadeId.Value))
                    return Reject(BattleFireReadinessFailureReason.BrigadeReserved, order);
                if (localOrders.Any(item => ReservesMount(item, request)))
                    return Reject(BattleFireReadinessFailureReason.MountReserved, order);
                if (budget.HasExecutedWeaponAction(request.RequestId, request.WeaponModuleId, request.MountKey))
                    return Reject(BattleFireReadinessFailureReason.ActionAlreadyExecuted, order);
                if (request.BrigadeId.HasValue && budget.HasExecutedWeaponBrigade(request.BrigadeId.Value))
                    return Reject(BattleFireReadinessFailureReason.BrigadeAlreadyExecuted, order);

                if (!bastion.TryGetModule(request.WeaponModuleId, out var module) ||
                    !module.TryGetWeaponMount(request.MountKey, out WeaponMountState mount))
                    throw new InvalidOperationException("Spatially assessed mount is unavailable.");
                if (mount.RecordedShotCount == int.MaxValue)
                    return Reject(BattleFireReadinessFailureReason.ShotCountLimitReached, order);

                if (mount.IsReadyToFire && !mount.HasCompatibleAim(order.Target))
                    return Reject(BattleFireReadinessFailureReason.AimTargetMismatch, order);

                var crewReason = WeaponActionCrewAssessor.Assess(bastion, request, mount, profiles, out _, out _);
                if (crewReason != WeaponActionCrewFailureReason.None)
                    return new BattleFireReadinessResult(BattleFireReadinessFailureReason.CrewNotReady, order.OrderId, crewFailure: crewReason);

                spatial.Add(assessment);
            }

            var resources = WeaponActionResourceBatch.Prepare(bastion, items.Select(item => item.Resources), budget);
            if (!resources.IsApproved)
                return new BattleFireReadinessResult(BattleFireReadinessFailureReason.ResourcesNotReady, resources: resources);

            return new BattleFireReadinessResult(BattleFireReadinessFailureReason.None, orders: spatial.ToArray());
        }

        internal static bool ReservesMount(ITurnOrder order, WeaponActionResourceRequest request)
        {
            if (order is PrepareWeaponMountOrder preparation)
                return preparation.ModuleId == request.WeaponModuleId && preparation.MountKey == request.MountKey;
            if (order is ReloadWeaponMountOrder reload)
                return reload.ModuleId == request.WeaponModuleId && reload.MountKey == request.MountKey;
            return false;
        }
    }
}
