using System;
using System.Collections.Generic;
using System.Reflection;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Resolution;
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
        private const BindingFlags InternalInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        private static MethodInfo RequireMethod(Type owner, string name, Type returnType,
            params Type[] parameterTypes)
        {
            var method = owner.GetMethod(name, InternalInstance | BindingFlags.ExactBinding, null, parameterTypes, null);
            if (method == null || method.ReturnType != returnType || method.ContainsGenericParameters)
                throw new InvalidOperationException($"Test seam unavailable: {owner.FullName}.{name} (signature mismatch).");
            return method;
        }

        private static MethodInfo RequireSetter(Type owner, string name, Type valueType)
        {
            var property = owner.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, valueType, Type.EmptyTypes, null);
            var setter = property?.GetSetMethod(true);
            if (setter == null || property.PropertyType != valueType)
                throw new InvalidOperationException($"Test seam unavailable: {owner.FullName}.{name} setter.");
            return setter;
        }

        internal static void SetRouteCompletedStepCount(BrigadeRoutePlan route, int completedStepCount)
        {
            RequireSetter(typeof(BrigadeRoutePlan), nameof(BrigadeRoutePlan.CompletedStepCount), typeof(int))
                .Invoke(route, new object[] { completedStepCount });
        }

        // Reflection deliberately retains TargetInvocationException so the
        // scenarios can assert failures from the underlying staged operation.
        internal static (Action CommitWorld, Func<PhaseResolutionResult> Complete) PreparePhase(
            TurnPhaseResolver resolver, int expectedActionPhase)
        {
            var owner = typeof(TurnPhaseResolver);
            var preparedType = owner.GetNestedType("PreparedPhase", BindingFlags.NonPublic);
            if (preparedType == null)
                throw new InvalidOperationException($"Test seam unavailable: {owner.FullName}.PreparedPhase.");

            var prepare = RequireMethod(owner, "PreparePhase", preparedType,
                typeof(int), typeof(IReadOnlyCollection<WeaponActionResourceRequest>), typeof(object));
            var commitWorld = RequireMethod(preparedType, "CommitWorld", typeof(void));
            var complete = RequireMethod(preparedType, "Complete", typeof(PhaseResolutionResult));
            var prepared = prepare.Invoke(resolver, new object[] { expectedActionPhase, null, null });
            return (() => commitWorld.Invoke(prepared, null),
                () => (PhaseResolutionResult)complete.Invoke(prepared, null));
        }

        internal static void RecordExecutedWeaponAction(PhaseGridEnergyBudget budget,
            Guid requestId, Guid moduleId, string mountKey, Guid? brigadeId)
        {
            RequireMethod(typeof(PhaseGridEnergyBudget), "RecordExecutedWeaponAction", typeof(void),
                typeof(Guid), typeof(Guid), typeof(string), typeof(Guid?))
                .Invoke(budget, new object[] { requestId, moduleId, mountKey, brigadeId });
        }

        internal static void CommitBattleCrewInjuries(BastionTurnSession session,
            BattleParticipant participant, IEnumerable<CrewBrigadeInjuryAssessment> assessments)
        {
            RequireMethod(typeof(BastionTurnSession), "CommitBattleCrewInjuries", typeof(void),
                typeof(BattleParticipant), typeof(IEnumerable<CrewBrigadeInjuryAssessment>))
                .Invoke(session, new object[] { participant, assessments });
        }

        internal static void SetActiveDirectFlights(BattleTurnCoordinator battle,
            IReadOnlyList<BattleDirectProjectileFlight> flights)
        {
            // Replace the entire publication, retaining its journal and last result.
            // Deliberately inject invalid flights without adding a production setter.
            var owner = typeof(BattleTurnCoordinator);
            var field = owner.GetField("_publication", InternalInstance);
            var current = field?.GetValue(battle);
            if (current == null)
                throw new InvalidOperationException($"Test seam unavailable: {owner.FullName}._publication.");

            var type = field.FieldType;
            var resultProperty = type.GetProperty("Result", InternalInstance);
            var constructor = type.GetConstructor(InternalInstance | BindingFlags.ExactBinding, null,
                new[] { typeof(IReadOnlyList<BattleFireExecutionRecord>),
                    typeof(IReadOnlyList<BattleDirectProjectileFlight>), typeof(BattleSpatialPhaseResult) }, null);
            if (resultProperty == null || resultProperty.PropertyType != typeof(BattleSpatialPhaseResult) || constructor == null)
                throw new InvalidOperationException($"Test seam unavailable: {type.FullName} (publication signature mismatch).");

            field.SetValue(battle, constructor.Invoke(new object[] { battle.FireJournal, flights,
                resultProperty.GetValue(current) }));
        }

        // Simulate a forced external placement after confirmation for tests of
        // stale fire orders. This is not a public gameplay transition.
        internal static BrigadeOperationalResult ForceExternalPlacement(BastionTurnSession session,
            Guid brigadeId, Guid sourceModuleId, Guid externalParticipantId)
        {
            var method = RequireMethod(typeof(BastionTurnSession), "TrySendBattleBrigadeOutside",
                typeof(BrigadeOperationalResult), typeof(Guid), typeof(Guid), typeof(Guid));

            return (BrigadeOperationalResult)method.Invoke(session,
                new object[] { brigadeId, sourceModuleId, externalParticipantId });
        }

        // Deliberately change only the module-side occupancy index, not the
        // Bastion placement index. Normal public views must remain read-only.
        internal static bool SetModuleOccupancy(ModuleInstance module, Guid brigadeId, bool occupied)
        {
            var field = typeof(ModuleInstance).GetField("_occupyingBrigadeIds",
                InternalInstance);
            if (!(field?.GetValue(module) is HashSet<Guid> members))
                throw new InvalidOperationException($"Test seam unavailable: {typeof(ModuleInstance).FullName}._occupyingBrigadeIds.");

            return occupied ? members.Add(brigadeId) : members.Remove(brigadeId);
        }
    }
}
