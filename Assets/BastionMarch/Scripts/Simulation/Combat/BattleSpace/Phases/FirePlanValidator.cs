using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns.Planning;

namespace BastionMarch.Simulation.Combat
{
    // Validates the ordered fire intentions only. The coordinator retains all
    // confirmation authority; no budget is opened and no action is executed here.
    internal static class FirePlanValidator
    {
        internal static BattleFirePlanningFailureReason Assess(BattleTimeSnapshot time,
            IReadOnlyList<BattleFirePlanEntry> entries, BattleSpace space,
            IReadOnlyDictionary<Guid, (Bastion Bastion, TurnPlanDraft Draft)> localPlans,
            BrigadeWorkProfileCatalog profiles, IEnumerable<Guid> journaledOrderIds, out Guid? failedId)
        {
            var ids = new HashSet<Guid>(journaledOrderIds);
            var mappings = new Dictionary<Guid, BastionBattleGridMapping>();
            var mounts = new HashSet<(Guid SourceId, int Phase, Guid ModuleId, string MountKey)>();
            var brigades = new HashSet<(Guid SourceId, int Phase, Guid BrigadeId)>();
            foreach (var entry in entries)
            {
                var order = entry.Order;
                var request = order.Resources;
                failedId = order.OrderId;
                if (order.TurnNumber != time.TurnNumber || order.ActionPhase > time.ActionPhaseCount)
                    return BattleFirePlanningFailureReason.WrongTurnOrPhase;
                if (!localPlans.TryGetValue(order.SourceParticipantId, out var localPlan) ||
                    !space.TryGetParticipant(order.SourceParticipantId, out var source) ||
                    entry.Mapping.Participant.Id != source.Id || !ReferenceEquals(entry.Mapping.Participant.Bastion, source.Bastion) ||
                    entry.Mapping.Participant.SideId != source.SideId)
                    return BattleFirePlanningFailureReason.SourceMismatch;
                if (mappings.TryGetValue(source.Id, out var mapping) && !ReferenceEquals(mapping, entry.Mapping))
                    return BattleFirePlanningFailureReason.SourceMappingConflict;
                mappings[source.Id] = entry.Mapping;
                if (!ids.Add(order.OrderId))
                    return BattleFirePlanningFailureReason.DuplicateOrder;
                if (!mounts.Add((source.Id, order.ActionPhase, request.WeaponModuleId, request.MountKey)))
                    return BattleFirePlanningFailureReason.DuplicateMount;
                if (request.BrigadeId.HasValue && !brigades.Add((source.Id, order.ActionPhase, request.BrigadeId.Value)))
                    return BattleFirePlanningFailureReason.DuplicateBrigade;
                if (!localPlan.Bastion.TryGetModule(request.WeaponModuleId, out var module) ||
                    !module.TryGetWeaponMount(request.MountKey, out var mount))
                    return BattleFirePlanningFailureReason.MountNotFound;
                if ((mount.Definition.RequiredGunners > 0) != request.BrigadeId.HasValue)
                    return BattleFirePlanningFailureReason.CrewAssignmentMismatch;
                // Validate only the static geometry contract here. Availability
                // of the authoritative exterior anchor and path is dynamic.
                if (BattleFireOrderAssessor.HasConfiguredExteriorSocket(module, request.MountKey))
                {
                    try
                    {
                        if (!entry.Mapping.Rebind(space).CoversEntireEnvelope)
                            return BattleFirePlanningFailureReason.SourceMappingConflict;
                    }
                    catch (ArgumentException)
                    {
                        return BattleFirePlanningFailureReason.SourceMappingConflict;
                    }
                    catch (OverflowException)
                    {
                        return BattleFirePlanningFailureReason.SourceMappingConflict;
                    }
                }
                else if (!entry.Mapping.TryGetModuleLocalBounds(module.Id, out var bounds) ||
                    !bounds.Contains(order.LocalLaunchPoint))
                    return BattleFirePlanningFailureReason.LaunchPointOutsideModule;

                if (!mount.Definition.SupportsAimKind(order.Target.Kind))
                    return BattleFirePlanningFailureReason.UnsupportedAimKind;

                // Validate the intention, not the current readiness of a future shot.
                // Resource amounts and the mount's stage may change before execution.
                if (!order.Target.Resolve(space).IsSuccess)
                    return BattleFirePlanningFailureReason.TargetUnresolved;
                if (!HasCompatibleFireResources(localPlan.Bastion, module, mount, request))
                    return BattleFirePlanningFailureReason.InvalidResourceConfiguration;

                var draft = localPlan.Draft;
                if (draft.Orders.Any(item => item.OrderId == order.OrderId))
                    return BattleFirePlanningFailureReason.LocalOrderConflict;
                if (request.BrigadeId.HasValue && !draft.Participants.Any(item => item.BrigadeId == request.BrigadeId.Value))
                    return BattleFirePlanningFailureReason.BrigadeNotInPlan;
                // The catalog and brigade type cannot change during execution.
                // Do not require current deployment, staffing or a particular affinity.
                if (request.BrigadeId.HasValue &&
                    localPlan.Bastion.TryGetBrigade(request.BrigadeId.Value, out var brigade) &&
                    !profiles.All.Any(profile => profile.BrigadeType == brigade.Type))
                    return BattleFirePlanningFailureReason.WorkProfileMissing;
                var reservations = draft.PhaseReservations.Where(item => item.ActionPhase == order.ActionPhase).ToArray();
                if (request.BrigadeId.HasValue && reservations.Any(item => item.BrigadeId == request.BrigadeId.Value))
                    return BattleFirePlanningFailureReason.BrigadeReserved;
                var reservedIds = new HashSet<Guid>(reservations.Select(item => item.OrderId));
                if (draft.Orders.Any(item => reservedIds.Contains(item.OrderId) && BattleFireReadinessAssessor.ReservesMount(item, request)))
                    return BattleFirePlanningFailureReason.MountReserved;
            }

            failedId = null;
            return BattleFirePlanningFailureReason.None;
        }

        private static bool HasCompatibleFireResources(Bastion bastion, ModuleInstance module,
            WeaponMountState mount, WeaponActionResourceRequest request)
        {
            var magazine = mount.Magazine;
            if (magazine == null && (request.RequestedRounds.HasValue || mount.Definition.EnergyPerShot == 0))
                return false;
            if (magazine != null && request.RequestedRounds.HasValue &&
                request.RequestedRounds.Value > magazine.Definition.CapacityRounds)
                return false;

            var mode = mount.Definition.EnergySupplyMode;
            if (mode != WeaponEnergySupplyMode.LocalAccumulator && mode != WeaponEnergySupplyMode.SharedAccumulator)
                return request.CapacitorLink == null;

            // The source identity, key and discharge limit must already be valid.
            // Connection, readiness and stored charge remain execution-time checks.
            var pulse = new WeaponCapacitorPulseRequest(request.RequestId, request.WeaponModuleId,
                request.MountKey, request.CapacitorLink);
            return WeaponCapacitorPulseAllocation.ResolveSource(bastion, pulse, module, mount,
                false, out _, out _) == WeaponCapacitorAllocationFailureReason.None;
        }
    }
}
