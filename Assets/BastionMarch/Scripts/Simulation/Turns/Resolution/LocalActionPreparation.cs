using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns.Activities;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Orders;

namespace BastionMarch.Simulation.Turns.Resolution
{
    // Materializes phase-start selections without committing world actions or
    // advancing the clock. The resolver retains authority and commit ordering.
    internal static class LocalActionPreparation
    {
        internal static (HashSet<Guid> FiringBrigades, List<WeaponMountState> CoolingMounts)
            CaptureFireAndCooldown(Bastion bastion, IReadOnlyCollection<WeaponActionResourceRequest> fireRequests)
        {
            var firedMounts = new HashSet<(Guid ModuleId, string MountKey)>();
            var firingBrigades = new HashSet<Guid>();
            foreach (var request in fireRequests ?? Array.Empty<WeaponActionResourceRequest>())
            {
                if (request == null || !firedMounts.Add((request.WeaponModuleId, request.MountKey)))
                    throw new InvalidOperationException("Invalid or duplicate prepared fire request.");
                if (request.BrigadeId.HasValue && !firingBrigades.Add(request.BrigadeId.Value))
                    throw new InvalidOperationException("Duplicate prepared firing brigade.");
            }

            // Only previously cooling mounts receive a passive cooldown tick.
            List<WeaponMountState> coolingMounts =
                bastion == null
                    ? new List<WeaponMountState>()
                    : bastion.Modules
                        .SelectMany(module => module.WeaponMounts.Where(mount => mount.IsCoolingDown &&
                            !firedMounts.Contains((module.Id, mount.MountKey))))
                        .ToList();
            return (firingBrigades, coolingMounts);
        }

        internal static (IReadOnlyList<BrigadeActivityPhaseIntent> ActivityIntents,
            Dictionary<Guid, ModuleWorkDefaultAssessment> DefaultWorkSelections,
            List<ModuleWorkActivityTick> ModuleWorkTicks, List<BrigadeWorkStartRequest> WorkStarts)
            PrepareActivities(ConfirmedTurnPlan plan, int phase, Bastion bastion,
                BrigadeWorkProfileCatalog defaultWorkProfiles, Func<Guid, IBrigadeActivity> activityResolver,
                HashSet<Guid> firingBrigades)
        {
            var defaultWorkSelections = new Dictionary<Guid, ModuleWorkDefaultAssessment>();

            IReadOnlyList<BrigadeActivityPhaseIntent> activityIntents =
                BrigadeActivityPhaseIntentFactory.CreateForPhase(plan, phase, brigadeId =>
                    {
                        if (firingBrigades.Contains(brigadeId))
                            return null;

                        IBrigadeActivity activity = activityResolver(brigadeId);

                        if (activity != null || defaultWorkProfiles == null)
                        {
                            return activity;
                        }

                        ModuleWorkDefaultAssessment assessment = ModuleWorkDefaultPolicy.Assess(bastion, brigadeId, defaultWorkProfiles);

                        if (!assessment.IsAllowed)
                        {
                            return null;
                        }

                        defaultWorkSelections.Add(brigadeId, assessment);

                        return new ModuleWorkActivity(brigadeId, assessment.ModuleId);
                    });


            var moduleWorkTicks = new List<ModuleWorkActivityTick>();
            var workStarts = new List<BrigadeWorkStartRequest>();

            foreach (BrigadeActivityPhaseIntent intent in activityIntents)
            {
                if (!(intent.Activity is ModuleWorkActivity activity))
                {
                    continue;
                }

                if (bastion == null)
                {
                    throw new NotSupportedException(
                        "ModuleWorkActivity requires a Bastion context.");
                }

                if (defaultWorkSelections.TryGetValue(
                        intent.BrigadeId, out ModuleWorkDefaultAssessment selectedDefault))
                {
                    ModuleWorkDefaultAssessment current =
                        ModuleWorkDefaultPolicy.Assess(
                            bastion,
                            intent.BrigadeId,
                            defaultWorkProfiles);

                    if (!current.IsAllowed ||
                        current.ModuleId != selectedDefault.ModuleId ||
                        current.WorkType != selectedDefault.WorkType ||
                        activity.ModuleId != current.ModuleId)
                    {
                        throw new InvalidOperationException(
                            "Default work eligibility changed during preparation.");
                    }

                    if (!bastion.TryGetBrigade(
                            intent.BrigadeId, out Brigade brigade) ||
                        brigade.WorkCapablePersonnel == 0)
                    {
                        throw new InvalidOperationException(
                            "Default work brigade is unavailable.");
                    }

                    workStarts.Add(new BrigadeWorkStartRequest(
                        intent.BrigadeId, activity.ModuleId));

                    moduleWorkTicks.Add(new ModuleWorkActivityTick(
                        intent.BrigadeId,
                        activity.ModuleId,
                        intent.ActionPhase,
                        brigade.WorkCapablePersonnel));
                }
                else
                {
                    moduleWorkTicks.Add(
                        ModuleWorkActivityTickProcessor.Prepare(intent, bastion));
                }
            }

            return (activityIntents, defaultWorkSelections, moduleWorkTicks, workStarts);
        }

        internal static void ValidateWorkTicks(Bastion bastion, BrigadeWorkProfileCatalog defaultWorkProfiles,
            IReadOnlyDictionary<Guid, ModuleWorkDefaultAssessment> defaultWorkSelections,
            IEnumerable<ModuleWorkActivityTick> moduleWorkTicks)
        {
            foreach (ModuleWorkActivityTick tick in moduleWorkTicks)
            {
                if (defaultWorkSelections.TryGetValue(tick.BrigadeId, out var selectedDefault))
                {
                    var current = ModuleWorkDefaultPolicy.Assess(bastion, tick.BrigadeId, defaultWorkProfiles);
                    if (!current.IsAllowed || current.ModuleId != selectedDefault.ModuleId ||
                        current.WorkType != selectedDefault.WorkType)
                        throw new InvalidOperationException("Default work eligibility changed before commit.");
                }
                else
                {
                    var current = ModuleWorkActivityResolver.Resolve(bastion, tick.BrigadeId);
                    if (current == null || current.ModuleId != tick.ModuleId)
                        throw new InvalidOperationException("Selected module work changed before commit.");
                }

                if (!bastion.TryGetBrigade(tick.BrigadeId, out var brigade) ||
                    brigade.WorkCapablePersonnel != tick.WorkingPersonnel)
                    throw new InvalidOperationException("Working personnel changed before commit.");
            }
        }

        internal static (IReadOnlyList<ResolvedOrderPhaseIntent> Resolutions,
            OrderExecutionRegistry PreparedRegistry, List<OrderPhaseCommitResult> Commits,
            List<BrigadeMoveAssessment> MovesToCommit, List<PrepareWeaponMountOrder> WeaponsToCommit,
            List<ReloadWeaponMountOrder> ReloadsToCommit) PrepareOrders(
                Bastion bastion, OrderExecutionRegistry registry, IReadOnlyList<OrderPhaseIntent> orderIntents)
        {
            var assessed = new List<AssessedOrderPhaseIntent>();

            var allowedMoves = new Dictionary<Guid, BrigadeMoveAssessment>();

            foreach (OrderPhaseIntent intent in orderIntents)
            {
                registry.TryGet(
                    intent.OrderId,
                    out OrderExecutionState state);

                OrderPhaseAssessment assessment =
                    OrderPhaseExecutionAssessor.Assess(intent, state);

                // Проверка перемещения бригады.
                if (assessment.IsAllowed &&
                    (intent.Order is MoveBrigadeOrder || intent.Order is MoveBrigadeOnLadderOrder ||
                        intent.Order is MoveBrigadeThroughCompartmentOrder))
                {
                    BrigadeMoveAssessment moveAssessment =
                        MoveBrigadeOrderAssessor.Assess(
                            intent,
                            bastion);

                    if (moveAssessment.IsAllowed)
                    {
                        allowedMoves.Add(
                            intent.OrderId,
                            moveAssessment);
                    }
                    else
                    {
                        assessment = OrderPhaseAssessment.RejectedMove(
                            intent.OrderId,
                            intent.ActionPhase,
                            moveAssessment);
                    }
                }

                // Проверка подготовки оружия.
                if (assessment.IsAllowed &&
                    intent.Order is PrepareWeaponMountOrder weapon)
                {
                    if (intent.ReservedBrigadeCount != 1 ||
                        intent.ReservedBrigadeIds[0] != weapon.BrigadeId)
                    {
                        throw new ArgumentException(
                            "Weapon preparation requires one reservation " +
                            "for its own brigade.");
                    }

                    WeaponMountPreparationFailureReason reason =
                        WeaponMountPreparationAssessor.Assess(
                            bastion,
                            weapon);

                    if (reason != WeaponMountPreparationFailureReason.None)
                    {
                        assessment = OrderPhaseAssessment.RejectedWeapon(
                            intent.OrderId,
                            intent.ActionPhase,
                            reason);
                    }
                }

                // Проверка перезарядки оружия.
                if (assessment.IsAllowed &&
                    intent.Order is ReloadWeaponMountOrder reload)
                {
                    if (intent.ReservedBrigadeCount != 1 ||
                        intent.ReservedBrigadeIds[0] != reload.BrigadeId)
                    {
                        throw new ArgumentException(
                            "Weapon reload requires one reservation " +
                            "for its own brigade.");
                    }

                    WeaponMountReloadFailureReason reason =
                        WeaponMountReloadAssessor.Assess(
                            bastion,
                            reload);

                    if (reason != WeaponMountReloadFailureReason.None)
                    {
                        assessment = OrderPhaseAssessment.RejectedReload(
                            intent.OrderId,
                            intent.ActionPhase,
                            reason);
                    }
                }

                // Только теперь фиксируем итоговый assessment.
                assessed.Add(
                    new AssessedOrderPhaseIntent(
                        intent,
                        assessment));
            }

            IReadOnlyList<ResolvedOrderPhaseIntent> resolutions =
                OrderPhaseConflictResolver.Resolve(assessed);

            // Only orders considered in this phase may mutate execution states.
            OrderExecutionRegistry preparedRegistry =
                registry.CreatePhaseCopy(resolutions.Select(resolution => resolution.OrderId));

            var commits = new List<OrderPhaseCommitResult>();
            var movesToCommit = new List<BrigadeMoveAssessment>();
            var weaponsToCommit = new List<PrepareWeaponMountOrder>();
            var reloadsToCommit = new List<ReloadWeaponMountOrder>();

            foreach (ResolvedOrderPhaseIntent resolution in resolutions)
            {
                if (!resolution.IsApproved)
                {
                    if (resolution.Assessment.FailureReason ==
                        OrderPhaseAssessmentFailureReason.MoveDomainRejected)
                    {
                        commits.Add(OrderPhaseCommitter.RecordMoveFailure(
                            resolution, preparedRegistry));
                    }

                    if (resolution.Assessment.FailureReason ==
                        OrderPhaseAssessmentFailureReason.WeaponPreparationRejected)
                    {
                        commits.Add(
                            OrderPhaseCommitter.RecordWeaponPreparationFailure(
                                resolution,
                                preparedRegistry));
                    }

                    if (resolution.Assessment.FailureReason ==
                        OrderPhaseAssessmentFailureReason.WeaponReloadRejected)
                    {
                        commits.Add(
                            OrderPhaseCommitter.RecordWeaponReloadFailure(
                                resolution,
                                preparedRegistry));
                    }

                    continue;
                }

                // Ниже обрабатываем только одобренные приказы.
                commits.Add(OrderPhaseCommitter.Commit(
                    resolution, preparedRegistry));

                if (resolution.Intent.Order is MoveBrigadeOrder ||
                    resolution.Intent.Order is MoveBrigadeOnLadderOrder ||
                    resolution.Intent.Order is MoveBrigadeThroughCompartmentOrder)
                {
                    movesToCommit.Add(allowedMoves[resolution.OrderId]);
                }

                if (resolution.Intent.Order is PrepareWeaponMountOrder weapon)
                {
                    weaponsToCommit.Add(weapon);
                }

                if (resolution.Intent.Order is ReloadWeaponMountOrder reload)
                {
                    reloadsToCommit.Add(reload);
                }
            }

            return (resolutions, preparedRegistry, commits, movesToCommit, weaponsToCommit, reloadsToCommit);
        }

        // Called only after callbacks and phase/work validation in the resolver.
        internal static Dictionary<Guid, decimal> PrepareWeaponWorkUnits(
            Bastion bastion, BrigadeWorkProfileCatalog defaultWorkProfiles,
            IReadOnlyList<PrepareWeaponMountOrder> weaponsToCommit,
            IReadOnlyList<ReloadWeaponMountOrder> reloadsToCommit)
        {
            var weaponWorkUnits = new Dictionary<Guid, decimal>();

            BrigadeWorkProfileCatalog weaponProfiles = defaultWorkProfiles;

            if (weaponsToCommit.Count > 0 || reloadsToCommit.Count > 0)
                weaponProfiles = weaponProfiles ?? InitialBrigadeWorkProfiles.CreateCatalog();

            var preparedMountKeys = new HashSet<(Guid ModuleId, string MountKey)>();

            foreach (PrepareWeaponMountOrder weapon in weaponsToCommit)
            {
                if (!preparedMountKeys.Add((weapon.ModuleId, weapon.MountKey)))
                    throw new InvalidOperationException("Duplicate weapon preparation in one phase.");

                var reason = WeaponMountPreparationAssessor.Assess(bastion, weapon);

                if (reason != WeaponMountPreparationFailureReason.None)
                    throw new InvalidOperationException("Weapon preparation preconditions changed before commit.");

                weaponWorkUnits.Add(
                    weapon.OrderId,
                    CalculateWeaponWorkUnits(bastion,
                        weapon.BrigadeId, weapon.ModuleId, weapon.MountKey, weaponProfiles));
            }

            var preparedReloadKeys = new HashSet<(Guid ModuleId, string MountKey)>();

            foreach (ReloadWeaponMountOrder reload in reloadsToCommit)
            {
                var key = (reload.ModuleId, reload.MountKey);

                if (!preparedReloadKeys.Add(key))
                    throw new InvalidOperationException("Duplicate weapon reload in one phase.");

                if (preparedMountKeys.Contains(key))
                    throw new InvalidOperationException("Weapon mount cannot be prepared and reloaded in the same phase.");

                var reason = WeaponMountReloadAssessor.Assess(bastion, reload);

                if (reason != WeaponMountReloadFailureReason.None)
                    throw new InvalidOperationException("Weapon reload preconditions changed before commit.");

                weaponWorkUnits.Add(
                    reload.OrderId,
                    CalculateWeaponWorkUnits(bastion,
                        reload.BrigadeId, reload.ModuleId, reload.MountKey, weaponProfiles));
            }

            return weaponWorkUnits;
        }

        private static decimal CalculateWeaponWorkUnits(
            Bastion bastion,
            Guid brigadeId,
            Guid moduleId,
            string mountKey,
            BrigadeWorkProfileCatalog profiles)
        {
            if (!bastion.TryGetBrigade(brigadeId, out Brigade brigade) ||
                !bastion.TryGetModule(moduleId, out ModuleInstance module) ||
                !module.TryGetWeaponMount(mountKey, out WeaponMountState mount))
            {
                throw new InvalidOperationException("Weapon work participants are unavailable.");
            }

            return WeaponCrewPerformanceCalculator.CalculateWorkUnits(
                bastion, module, mount, brigade, profiles);
        }
    }
}
