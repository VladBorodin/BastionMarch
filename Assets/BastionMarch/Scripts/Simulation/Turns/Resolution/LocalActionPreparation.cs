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
    }
}
