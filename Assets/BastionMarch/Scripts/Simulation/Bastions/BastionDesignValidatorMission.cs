using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using static BastionMarch.Simulation.Bastions.BastionDesignSeverity;

namespace BastionMarch.Simulation.Bastions
{
    public static partial class BastionDesignValidator
    {
        private sealed class MissionCheck
        {
            private readonly Bastion _hull;
            private readonly BastionMission _mission;
            private readonly BrigadeWorkProfileCatalog _profiles;
            private readonly List<BastionDesignIssue> _issues;
            private readonly HashSet<Guid> _powered;
            private readonly HashSet<Guid> _assigned = new();
            private readonly HashSet<Guid> _checkedAccess = new();
            private readonly ModuleInstance _muster;

            internal MissionCheck(Bastion hull, BastionMission mission, BastionPowerDistributionResult power,
                BrigadeWorkProfileCatalog profiles, List<BastionDesignIssue> issues)
            {
                _hull = hull;
                _mission = mission;
                _profiles = profiles;
                _issues = issues;
                _powered = new HashSet<Guid>(power.Allocations.Where(a => a.EffectiveMode == ModulePowerMode.Active)
                    .Select(a => a.ModuleId));
                if (hull.TryGetModule(mission.MusterModuleId, out var muster) &&
                    !muster.Definition.RequiresDeckAwareTraversal && muster.CanHostRoutineWork)
                    _muster = muster;
                else
                    issues.Add(new BastionDesignIssue(Mission, BastionDesignIssueCode.InvalidMuster,
                        muster?.Position, mission.MusterModuleId));
            }

            internal void CheckPosts()
            {
                if (_mission.Posts.Count == 0 && _mission.Fire.Count == 0 && !_mission.RequireMovement)
                    _issues.Add(new BastionDesignIssue(Mission, BastionDesignIssueCode.EmptyMission));
                foreach (var post in _mission.Posts.GroupBy(p => (p.ModuleId, p.Work)))
                {
                    var workers = new List<Brigade>();
                    foreach (var assignment in post)
                    {
                        var crew = CheckPost(assignment, firing: false);
                        if (crew != null)
                            workers.Add(crew);
                    }
                    if (workers.Count == 0 || !_hull.TryGetModule(post.Key.ModuleId, out var station))
                        continue;

                    // This is the minimum for one duty, not overall output.
                    // Occupants and people assigned to other duties do not supply this work.
                    var efficiency = ModuleWorkEfficiencyCalculator.Calculate(station, workers,
                        workers.Sum(crew => crew.CurrentPersonnel), _profiles);
                    if (!efficiency.Get(post.Key.Work).IsMinimumMet)
                        _issues.Add(new BastionDesignIssue(Mission, BastionDesignIssueCode.InsufficientPersonnel,
                            station.Position, station.Id, workers.Count == 1 ? workers[0].Id : (Guid?)null));
                }
                foreach (var request in _mission.Fire)
                {
                    // The resource validator owns invalid weapon references.
                    if (!_hull.TryGetModule(request.ModuleId, out var module) ||
                        !module.TryGetWeaponMount(request.MountKey, out var weapon))
                        continue;
                    // TDD-22: an incomplete crew can operate more slowly. Fully
                    // automated mounts don't consume a brigade or a route.
                    if (weapon.Definition.RequiredGunners > 0)
                        CheckPost(new BastionPostRequirement(request.ModuleId, request.BrigadeId, WorkType.Gunnery),
                            firing: true);
                    else if (!module.CanHostRoutineWork || !_powered.Contains(module.Id))
                        _issues.Add(new BastionDesignIssue(Mission, BastionDesignIssueCode.PostUnavailable,
                            module.Position, module.Id));
                }
            }

            private Brigade CheckPost(BastionPostRequirement post, bool firing)
            {
                if (!_hull.TryGetModule(post.ModuleId, out var module) ||
                    module.Definition.RequiresDeckAwareTraversal ||
                    (!firing && (!module.Definition.CrewRequirement.TryGetRequirement(post.Work, out var job) ||
                        job.MaximumUsefulPersonnel == 0)))
                {
                    _issues.Add(new BastionDesignIssue(Mission, BastionDesignIssueCode.InvalidPost,
                        module?.Position, post.ModuleId, post.BrigadeId));
                    return null;
                }

                void Reject(BastionDesignIssueCode code) =>
                    _issues.Add(new BastionDesignIssue(Mission, code, module.Position, post.ModuleId, post.BrigadeId));

                if (!module.CanHostRoutineWork || !_powered.Contains(module.Id))
                {
                    Reject(BastionDesignIssueCode.PostUnavailable);
                    return null;
                }

                bool hasCrew = _hull.TryGetBrigade(post.BrigadeId, out var crew);
                _hull.TryGetBrigadeOperationalState(post.BrigadeId, out var state);
                CheckAccess(module, state?.CurrentModuleId, post.BrigadeId);
                if (!hasCrew)
                    Reject(BastionDesignIssueCode.MissingBrigade);
                else if (!_assigned.Add(crew.Id) || (state.IsWorking && state.CurrentModuleId != module.Id))
                    Reject(BastionDesignIssueCode.BrigadeConflict);
                else if (!state.CurrentModuleId.HasValue ||
                    _profiles.GetRequired(crew.Type).GetEfficiencyPercent(post.Work) == 0)
                    Reject(BastionDesignIssueCode.BrigadeUnavailable);
                else if (crew.WorkCapablePersonnel == 0)
                    Reject(BastionDesignIssueCode.InsufficientPersonnel);
                else
                    return crew;
                return null;
            }

            // The muster must reach each post even if a particular crew is already
            // there. Travel deadlines apply to actual movement, not to the muster drill.
            private void CheckAccess(ModuleInstance post, Guid? actualOrigin, Guid? brigadeId)
            {
                if (_muster == null)
                    return;
                bool startsAtMuster = actualOrigin == _muster.Id;
                if (_checkedAccess.Add(post.Id) || startsAtMuster)
                    CheckRoute(_muster.Id, post, startsAtMuster ? brigadeId : null);
                if (actualOrigin.HasValue && !startsAtMuster && actualOrigin != post.Id)
                    CheckRoute(actualOrigin.Value, post, brigadeId);
            }

            private void CheckRoute(Guid origin, ModuleInstance target, Guid? brigadeId)
            {
                if (origin == target.Id)
                    return;
                var route = _hull.FindModuleRoute(origin, target.Id);
                if (route.IsSuccess)
                {
                    if (brigadeId.HasValue && route.Route.StepCount > _mission.MaxTravelPhases)
                        _issues.Add(new BastionDesignIssue(Mission, BastionDesignIssueCode.TravelTooLong,
                            target.Position, target.Id, brigadeId, requiredTravelPhases: route.Route.StepCount));
                    return;
                }

                // A standalone route is evidence of a planning limitation, not
                // permission to issue an unsupported battle movement order.
                if (BrigadeTraversalRouteFinder.TryFindWithCompartments(_hull,
                        BrigadeTraversalPosition.InModule(origin), BrigadeTraversalPosition.InModule(target.Id),
                        out var full))
                {
                    var gap = full.Steps.Select(step => step.To.EmptyCompartment).FirstOrDefault(cell => cell.HasValue);
                    var code = gap.HasValue ? BastionDesignIssueCode.RequiresCompartmentRoute :
                        BastionDesignIssueCode.RequiresLadderRoute;
                    _issues.Add(new BastionDesignIssue(Mission, code, gap ?? target.Position, target.Id,
                        brigadeId, requiredTravelPhases: full.PhaseCount));
                    return;
                }

                var blocker = route.BlockingAssessments.FirstOrDefault();
                var address = blocker != null && _hull.TryGetPassage(blocker.PassageId, out var passage)
                    ? passage.Boundary.CellA : target.Position;
                _issues.Add(new BastionDesignIssue(Mission, BastionDesignIssueCode.NoRoute, address,
                    target.Id, brigadeId, blocker?.PassageId));
            }

            internal BastionLoadAssessment CheckMovement(BastionPropulsionAssessment propulsion, ModuleInstance[] modules)
            {
                if (propulsion.ConnectedHorsePower == 0)
                {
                    _issues.Add(new BastionDesignIssue(Mission, BastionDesignIssueCode.MissingRunningGear));
                    return null;
                }

                foreach (var module in modules)
                {
                    if (!module.Definition.TryGetFeature<PropulsionFeatureDefinition>(out var drive) ||
                        drive.RunningGear == null || !_hull.HasRunningGear(module.Id, drive.RunningGear.Kind))
                        continue;
                    CheckAccess(module, null, null);
                    if (module.WorkingBrigadeIds.Count == 0 || !_powered.Contains(module.Id))
                        _issues.Add(new BastionDesignIssue(Warning, BastionDesignIssueCode.ReducedPropulsion,
                            module.Position, module.Id));
                }

                if (_mission.GrossMassKg <= 0 || _mission.KilogramsPerHorsePower <= 0)
                {
                    _issues.Add(new BastionDesignIssue(Mission, BastionDesignIssueCode.MissingLoadData));
                    return null;
                }
                var load = new BastionLoadAssessment(propulsion, _mission.GrossMassKg, _mission.KilogramsPerHorsePower);
                if (load.GrossMassKg < _hull.CalculateDesignStatistics().TotalMassKg)
                    _issues.Add(new BastionDesignIssue(Mission, BastionDesignIssueCode.InvalidGrossMass));
                if (!load.WithinDesignLimit)
                    _issues.Add(new BastionDesignIssue(Mission, BastionDesignIssueCode.ExceedsDesignLoad));
                else if (!load.CanCarryNow)
                    _issues.Add(new BastionDesignIssue(Mission, BastionDesignIssueCode.InsufficientTraction));
                return load;
            }
        }
    }
}
