using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Simulation.EditModeTests.Support
{
    // Test-only seam for verifying fault containment after world mutation.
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
    }
}
