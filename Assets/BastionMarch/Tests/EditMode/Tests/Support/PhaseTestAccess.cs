using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Turns;

namespace BastionMarch.Simulation.EditModeTests.Support
{
    // Test-only seams for verifying preflight and fault containment.
    // No production API is added for injecting invalid state.
    internal static class PhaseTestAccess
    {
        internal static void SetActiveDirectFlights(BattleTurnCoordinator battle,
            IReadOnlyList<BattleDirectProjectileFlight> flights)
        {
            var setter = typeof(BattleTurnCoordinator)
                .GetProperty(nameof(BattleTurnCoordinator.ActiveDirectFlights))?.GetSetMethod(true);
            if (setter == null)
                throw new InvalidOperationException("Test flight-state injection seam is unavailable.");

            setter.Invoke(battle, new object[] { flights });
        }

        // Simulate a forced external placement after confirmation for tests of
        // stale fire orders. This is not a public gameplay transition.
        internal static BrigadeOperationalResult ForceExternalPlacement(BastionTurnSession session,
            Guid brigadeId, Guid sourceModuleId, Guid externalParticipantId)
        {
            var method = typeof(BastionTurnSession).GetMethod("TrySendBattleBrigadeOutside",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (method == null)
                throw new InvalidOperationException("Test external-placement injection seam is unavailable.");

            return (BrigadeOperationalResult)method.Invoke(session,
                new object[] { brigadeId, sourceModuleId, externalParticipantId });
        }

        // Deliberately change only the module-side occupancy index, not the
        // Bastion placement index. Normal public views must remain read-only.
        internal static bool SetModuleOccupancy(ModuleInstance module, Guid brigadeId, bool occupied)
        {
            var field = typeof(ModuleInstance).GetField("_occupyingBrigadeIds",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (!(field?.GetValue(module) is HashSet<Guid> members))
                throw new InvalidOperationException("Test occupancy injection seam is unavailable.");

            return occupied ? members.Add(brigadeId) : members.Remove(brigadeId);
        }
    }
}
