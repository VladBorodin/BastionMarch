using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>A post is an intention. Only the hull owns location, working state and people.</summary>
    public sealed class FirstMarchAssignment
    {
        public Brigade Brigade { get; }
        public ModuleInstance Current { get; internal set; }
        public ModuleInstance Target { get; internal set; }
        public bool Working { get; internal set; }
        public bool PlayerPriority => Order != null;
        public bool Panicked => !Brigade.IsDisbanded && Brigade.Morale <= FirstMarchCrew.PanicThreshold;
        public ModuleInstance RepairSite { get; internal set; }
        public bool Repairing => RepairSite != null;
        public bool Sheltering { get; internal set; }
        public bool Blocked { get; internal set; }
        public int RemainingSteps => Route?.StepCount ?? (Blocked ? -1 : 0);

        internal ModuleInstance Home { get; }
        internal ModuleInstance Order { get; set; }
        internal ModuleInstance DisplacedFrom { get; set; }
        internal bool ResumeAfterRefit { get; set; }
        internal ModuleRoute Route { get; set; }
        internal bool CanAct => Current != null && Brigade.WorkCapablePersonnel >= 2;

        internal FirstMarchAssignment(Brigade brigade, ModuleInstance home)
        {
            Brigade = brigade;
            Home = home;
        }
    }

    /// <summary>Local drill only. Its owner admits each phase exactly once before calling AdvancePhase.</summary>
    public sealed partial class FirstMarchCrew
    {
        private readonly FirstMarchBattery _battery;
        private Bastion Hull => _battery.Hull;
        private readonly List<FirstMarchAssignment> _crew = new();
        private readonly FirstMarchAssignment _relief;
        private readonly SafePassages _passages = new();
        public IReadOnlyList<FirstMarchAssignment> Assignments { get; }

        public FirstMarchCrew(FirstMarchBattery battery)
        {
            _battery = battery ?? throw new ArgumentNullException(nameof(battery));
            Hull.EnsureTurnSessionAvailable();
            if (Hull.BrigadeCount != 0 || battery.Shops == null || battery.Drives.Count != 3 ||
                battery.Headquarters == null || battery.Helm == null || battery.Generator == null ||
                battery.Radio == null || battery.Store == null || battery.Gun == null || battery.Hospital == null ||
                !battery.Shops.Definition.TryGetFeature<RepairSupportFeatureDefinition>(out var shop))
                throw new InvalidOperationException("The drill requires a fresh battery with a repair bay.");

            Assignments = _crew.AsReadOnly();
            RepairKits = Math.Min(8, shop.SparePartsCapacityUnits);
            _concurrentJobs = shop.MaximumConcurrentJobs;
            // The two-person logistics detail uses two actual people within
            // a three-place roster. Four reserve mechanics can just cover a
            // single command or helm station at their cross-training level.
            Post(battery.Headquarters, BrigadeType.Officer);
            Post(battery.Helm, BrigadeType.Driver);
            Post(battery.Generator, BrigadeType.Engineer, 4);
            foreach (var drive in battery.Drives) Post(drive, BrigadeType.Mechanic);
            Post(battery.Radio, BrigadeType.Signal);
            Post(battery.Store, BrigadeType.Logistics, 2);
            Post(battery.Convoy && !battery.RemoteTurret ? battery.TurretPost : battery.Gun, BrigadeType.Gunner);
            Post(battery.Hospital, BrigadeType.Medical);
            _relief = Post(battery.Shops, BrigadeType.Mechanic, 4);
            Refresh();
        }

        // The independent bow station exists only on the two-mount range.
        // Leave the standard marching roster and relief detail numbering intact.
        internal void StaffBowGun()
        {
            Hull.EnsureTurnSessionAvailable();
            if (!_battery.Convoy || _battery.RemoteTurret || _crew.Exists(t=>t.Home==_battery.Gun))
                throw new InvalidOperationException("The secondary gun cannot be staffed twice.");
            Post(_battery.Gun, BrigadeType.Gunner);
            Refresh();
        }

        private FirstMarchAssignment Post(ModuleInstance post, BrigadeType type, int people = 3)
        {
            var team = new Brigade(_crew.Count + 1, type, people,
                Math.Max(people, Brigade.MinimumBrigadeCapacity), experience: 100);
            if (post == null || !Hull.TryAddBrigade(team) ||
                !Hull.TryDeployBrigadeToModule(team.Id, post.Id).IsSuccess ||
                !Hull.TryStartBrigadeWork(team.Id).IsSuccess)
                throw new InvalidOperationException($"Could not staff the {type} post.");
            var assignment = new FirstMarchAssignment(team, post);
            _crew.Add(assignment);
            return assignment;
        }

        public bool IsPost(ModuleInstance target) =>
            Installed(target) && target.CanHostRoutineWork && !target.Definition.RequiresDeckAwareTraversal;

        public bool TryAssign(Guid brigadeId, ModuleInstance target)
        {
            Hull.EnsureTurnSessionAvailable();
            if (InBattle) return false;
            var team = _crew.Find(a => a.Brigade.Id == brigadeId);
            if (team == null || !team.CanAct || !IsPost(target) ||
                Route(team.Current, target) == null)
                return false;
            team.Order = target;
            Refresh();
            return true;
        }

        public bool TryRelease(Guid brigadeId)
        {
            Hull.EnsureTurnSessionAvailable();
            if (InBattle) return false;
            var team = _crew.Find(a => a.Brigade.Id == brigadeId);
            if (team == null || !team.PlayerPriority) return false;
            team.Order = null;
            Refresh();
            return true;
        }

        private bool Installed(ModuleInstance module) => module != null &&
            Hull.TryGetModule(module.Id, out var current) && current == module;

        // A refit may replace a component with a fresh id. Only the same kind
        // of component reinstalled at the same origin can recover its post.
        private ModuleInstance ResolvePost(ModuleInstance previous) =>
            Hull.TryGetModuleAt(previous.Position, out var current) &&
            current.Position == previous.Position && current.Definition.Id == previous.Definition.Id
                ? current : null;

        private void ReadPlacement(FirstMarchAssignment team)
        {
            var id = team.Brigade.Id;
            if (Hull.TryGetBrigadeLocation(id, out _))
                team.DisplacedFrom = null;
            else if (team.Current != null && !Installed(team.Current))
            {
                team.DisplacedFrom = team.Current;
                team.ResumeAfterRefit = team.Working;
            }

            // Removing a module clears its occupancy in the aggregate. Wait for
            // that exact address to be restored. Never respawn at another post.
            if (team.DisplacedFrom != null && ResolvePost(team.DisplacedFrom) is { } restored &&
                Hull.TryDeployBrigadeToModule(id, restored.Id).IsSuccess)
            {
                if (team.ResumeAfterRefit && team.Brigade.WorkCapablePersonnel >= 2 && !IsFailed(restored))
                    Hull.TryStartBrigadeWork(id);
                team.DisplacedFrom = null;
            }

            Hull.TryGetBrigadeOperationalState(id, out var state);
            team.Current = state?.CurrentModuleId is Guid location && Hull.TryGetModule(location, out var room)
                ? room : null;
            team.Working = state?.IsWorking == true;
            team.Target = ResolvePost(team.Order ?? team.Home);
            team.RepairSite = null;
            team.Sheltering = false;
            team.Route = null;
        }

        public void Refresh()
        {
            Hull.EnsureTurnSessionAvailable();
            if (InBattle)
                throw new InvalidOperationException("The battle owns this duty roster.");
            foreach (var team in _crew) ReadPlacement(team);
            PlanRepairs();
            if (_relief.CanAct && !_relief.Sheltering &&
                !_relief.PlayerPriority && !_relief.Repairing)
            {
                // Relieve a vacated post without erasing any manual order.
                foreach (var team in _crew)
                {
                    if (team == _relief) continue;
                    var post = ResolvePost(team.Home);
                    if (post == null || IsFailed(post) || _crew.Any(a => a != _relief && a.CanAct && a.Target == post))
                        continue;
                    if (Route(_relief.Current, post) == null) continue;
                    _relief.Target = post;
                    break;
                }
            }

            foreach (var team in _crew)
            {
                if (team.CanAct && team.Target != null && team.Target.CanHostRoutineWork)
                    team.Route = Route(team.Current, team.Target);
                team.Blocked = team.Route == null || (IsFailed(team.Target) && !team.Repairing);
            }
        }

        private ModuleRoute Route(ModuleInstance from, ModuleInstance to) =>
            Hull.FindModuleRoute(from.Id, to.Id, _passages).Route;

        private sealed class SafePassages : IModulePassageTraversalPolicy
        {
            private readonly DefaultModulePassageTraversalPolicy _normal = new();

            public ModulePassageTraversalAssessment Evaluate(ModulePassageTraversalContext context) =>
                context.ToModule.CanHostRoutineWork
                    ? _normal.Evaluate(context)
                    : ModulePassageTraversalAssessment.Rejected(context, ModulePassageTraversalFailureReason.PassageBlocked);
        }

        public void AdvancePhase()
        {
            Refresh();
            var moves = new List<BrigadeMoveAssessment>();
            var starts = new List<BrigadeWorkStartRequest>();
            var repairs = new List<FirstMarchAssignment>();
            foreach (var team in _crew)
            {
                Guid id = team.Brigade.Id;
                if (team.Working && (!team.CanAct || !team.Current.CanHostRoutineWork || IsFailed(team.Current)))
                    Hull.TryStopBrigadeWork(id);
                if (team.Blocked) continue;
                if (team.RemainingSteps > 0)
                {
                    var step = team.Route.Steps[0];
                    var move = Hull.AssessBrigadeMove(id, step.FromModuleId, step.ToModuleId, step.PassageId);
                    if (move.IsAllowed) moves.Add(move);
                }
                else if (team.Repairing)
                    repairs.Add(team);
                else if (!team.Working && !team.Sheltering)
                    starts.Add(new BrigadeWorkStartRequest(id, team.Current.Id));
            }

            // An arriving team cannot also start work or contribute a repair
            // during that same phase. The hull revalidates the entire batch.
            Hull.CommitBrigadePhaseActions(moves, starts);
            foreach (var team in repairs) Repair(team);
            Refresh();
        }
    }
}
