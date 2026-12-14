using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Turns.Orders;

namespace BastionMarch.Simulation.Turns.Resolution
{
    /// <summary>
    /// Явная граница conflict resolution
    /// между read-only assessment и commit.
    ///
    /// Допущенные приказы подготовки одной установки конфликтуют
    /// только в одной Action Phase. Для перезарядки действует то же правило.
    /// Первичные отказы сохраняются; порядок обхода не задаёт инициативу.
    /// </summary>
    public static class OrderPhaseConflictResolver
    {
        public static IReadOnlyList<
            ResolvedOrderPhaseIntent>
                Resolve(
                    IEnumerable<
                        AssessedOrderPhaseIntent>
                            assessedIntents)
        {
            if (assessedIntents == null)
            {
                throw new ArgumentNullException(
                    nameof(assessedIntents));
            }

            AssessedOrderPhaseIntent[]
                candidateArray =
                    assessedIntents.ToArray();

            if (candidateArray.Any(
                    candidate =>
                        candidate == null))
            {
                throw new ArgumentException(
                    "Assessed intent collection " +
                    "cannot contain null.",
                    nameof(assessedIntents));
            }

            bool containsDuplicateOrderPhases =
                candidateArray
                    .GroupBy(candidate =>
                        new
                        {
                            candidate.OrderId,
                            candidate.ActionPhase
                        })
                    .Any(group =>
                        group.Count() > 1);

            if (containsDuplicateOrderPhases)
            {
                throw new ArgumentException(
                    "Assessed intent collection " +
                    "contains duplicate order-phase " +
                    "candidates.",
                    nameof(assessedIntents));
            }

            AssessedOrderPhaseIntent[]
                orderedCandidates =
                    candidateArray
                        .OrderBy(candidate =>
                            candidate.ActionPhase)
                        .ThenBy(candidate =>
                            candidate.OrderId)
                        .ToArray();

            HashSet<(int ActionPhase, Guid ModuleId, string MountKey)> contestedMounts =
                orderedCandidates
                    .Where(candidate => candidate.PassedAssessment)
                    .Select(candidate => candidate.Intent)
                    .Where(intent => intent.Order is PrepareWeaponMountOrder)
                    .Select(intent => (
                        intent.ActionPhase,
                        ((PrepareWeaponMountOrder)intent.Order).ModuleId,
                        ((PrepareWeaponMountOrder)intent.Order).MountKey))
                    .GroupBy(key => key)
                    .Where(group => group.Count() > 1)
                    .Select(group => group.Key)
                    .ToHashSet();

            // Конфликты перезарядки определяются для каждой
            // установки и Action Phase независимо от порядка приказов.
            HashSet<(int ActionPhase, Guid ModuleId, string MountKey)>
                contestedReloadMounts =
                    orderedCandidates
                        .Where(candidate => candidate.PassedAssessment)
                        .Select(candidate => candidate.Intent)
                        .Where(intent =>
                            intent.Order is ReloadWeaponMountOrder)
                        .Select(intent => (
                            intent.ActionPhase,
                            ((ReloadWeaponMountOrder)intent.Order).ModuleId,
                            ((ReloadWeaponMountOrder)intent.Order).MountKey))
                        .GroupBy(key => key)
                        .Where(group => group.Count() > 1)
                        .Select(group => group.Key)
                        .ToHashSet();

            var resolutions =
                new List<
                    ResolvedOrderPhaseIntent>(
                        orderedCandidates.Length);

            foreach (AssessedOrderPhaseIntent candidate in orderedCandidates)
            {
                if (candidate.PassedAssessment &&
                    candidate.Intent.Order is ReloadWeaponMountOrder reload &&
                    contestedReloadMounts.Contains((
                        candidate.ActionPhase,
                        reload.ModuleId,
                        reload.MountKey)))
                {
                    OrderPhaseAssessment rejection =
                        OrderPhaseAssessment.RejectedReload(
                            candidate.OrderId,
                            candidate.ActionPhase,
                            WeaponMountReloadFailureReason.MountContested);

                    var rejectedCandidate =
                        new AssessedOrderPhaseIntent(
                            candidate.Intent,
                            rejection);

                    resolutions.Add(
                        ResolvedOrderPhaseIntent.RejectedByAssessment(
                            rejectedCandidate));

                    continue;
                }

                if (candidate.PassedAssessment &&
                    candidate.Intent.Order is PrepareWeaponMountOrder weapon &&
                    contestedMounts.Contains((
                        candidate.ActionPhase,
                        weapon.ModuleId,
                        weapon.MountKey)))
                {
                    OrderPhaseAssessment rejection =
                        OrderPhaseAssessment.RejectedWeapon(
                            candidate.OrderId,
                            candidate.ActionPhase,
                            WeaponMountPreparationFailureReason.MountContested);

                    var rejectedCandidate =
                        new AssessedOrderPhaseIntent(
                            candidate.Intent,
                            rejection);

                    resolutions.Add(
                        ResolvedOrderPhaseIntent.RejectedByAssessment(
                            rejectedCandidate));

                    continue;
                }

                if (candidate.PassedAssessment)
                {
                    resolutions.Add(
                        ResolvedOrderPhaseIntent
                            .Approved(
                                candidate));
                }
                else
                {
                    resolutions.Add(
                        ResolvedOrderPhaseIntent
                            .RejectedByAssessment(
                                candidate));
                }
            }

            return new ReadOnlyCollection<
                ResolvedOrderPhaseIntent>(
                    resolutions);
        }
    }
}