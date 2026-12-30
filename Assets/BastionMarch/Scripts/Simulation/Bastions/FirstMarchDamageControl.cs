using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions
{
    public sealed partial class FirstMarchCrew
    {
        internal const int PanicThreshold = 25;
        private readonly BrigadeWorkProfileCatalog _profiles = InitialBrigadeWorkProfiles.CreateCatalog();
        private readonly int _concurrentJobs;
        // A workshop refit replaces module identity, but the same damaged
        // component returns to the same socket, along with any temporary patch.
        private readonly HashSet<GridPosition> _patches = new();
        private readonly HashSet<GridPosition> _stabilized = new();
        private readonly Dictionary<Guid, GridPosition> _shock = new();
        private GridPosition? _urgent;
        internal bool InBattle { get; private set; }

        // A range can allocate part of the workshop stock to a single combat
        // roster. The drill must not run a second repair or movement clock.
        internal FirstMarchAssignment BeginDamageControl(FirstMarchBattery battery, int kits)
        {
            Hull.EnsureTurnSessionAvailable();
            if (!ReferenceEquals(battery, _battery))
                throw new ArgumentException("The roster belongs to another battery.", nameof(battery));
            if (InBattle || _crew.Any(a => a.PlayerPriority || a.Repairing))
                throw new InvalidOperationException("The roster is already assigned.");
            if (kits < 0 || kits > RepairKits)
                throw new ArgumentOutOfRangeException(nameof(kits));
            InBattle = true;
            RepairKits = kits;
            return _relief;
        }

        internal ModuleRoute EmergencyRoute(ModuleInstance from, ModuleInstance to) =>
            from == null || to == null || !to.CanHostRoutineWork ? null : Route(from, to);

        internal bool LosePatch(ModuleInstance module) => _patches.Remove(module.Position);

        internal void ApplyCombatPatch(ModuleInstance module, int amount)
        {
            if (!InBattle || RepairKits == 0 || !Installed(module) || !module.CanHostRoutineWork ||
                amount <= 0 || amount > module.Definition.DamagedDurabilityThreshold - module.CurrentDurability ||
                !_patches.Add(module.Position))
                throw new InvalidOperationException("Invalid field repair.");
            module.RestoreDurability(amount);
            RepairKits--;
        }

        public int RepairKits { get; private set; }
        public bool Alert => Panicked || Hull.Modules.Any(IsFailed);
        public bool Panicked => _crew.Any(a => a.Panicked);
        public FirstMarchReadiness Assess() => new(_battery, SlowOnly);
        public bool CanRetreat => Assess().CanMarch;
        public bool SlowOnly
        {
            get
            {
                if (_patches.Count == 0) return false;
                var drives = _battery.Drives;
                if (Hull.Modules.Any(m => IsPatched(m) && Essential(m) && !drives.Contains(m))) return true;
                if (!drives.Any(IsPatched)) return false;
                var report = new FirstMarchReadiness(_battery, withdrawal: true);
                decimal healthy = drives.Where(m => !IsPatched(m)).Sum(report.DriveHorsePower);
                return healthy * FirstMarchBattery.KilogramsPerHorsePower < _battery.LoadedMassKg;
            }
        }

        private bool Essential(ModuleInstance module) =>
            module == _battery.Headquarters || module == _battery.Helm || module == _battery.Generator ||
            module == _battery.Vent || module == _battery.Fuel || module == _battery.Shaft ||
            _battery.Drives.Contains(module);

        public bool IsFailed(ModuleInstance module) => Installed(module) &&
            module.TechnicalState is ModuleTechnicalState.Critical or ModuleTechnicalState.Destroyed;

        public bool IsPatched(ModuleInstance module) => Installed(module) &&
            module.TechnicalState == ModuleTechnicalState.Damaged && _patches.Contains(module.Position);

        public bool IsRepairing(ModuleInstance module) =>
            Installed(module) && _crew.Any(a => a.RepairSite == module);

        private bool Repairable(ModuleInstance module) => Installed(module) &&
            module.TechnicalState == ModuleTechnicalState.Critical && module.CanHostRoutineWork;

        public bool CanDamage(ModuleInstance module) => !InBattle && Installed(module) && !IsFailed(module) &&
            module.CanHostRoutineWork && module.Definition.CriticalDurabilityThreshold > 0;

        /// <summary>A scripted breakdown. Destruction, wounds and armour are separate systems.</summary>
        public bool TryDamage(ModuleInstance module)
        {
            Hull.EnsureTurnSessionAvailable();
            if (!CanDamage(module))
                return false;
            module.ApplyDamage(module.CurrentDurability - module.Definition.CriticalDurabilityThreshold);
            _patches.Remove(module.Position);
            _stabilized.Remove(module.Position);
            foreach (var id in module.OccupyingBrigadeIds)
            {
                if (module.WorkingBrigadeIds.Contains(id))
                    Hull.TryStopBrigadeWork(id);
                if (Hull.TryGetBrigade(id, out var crew) && crew.Morale > PanicThreshold)
                {
                    crew.ChangeMorale(PanicThreshold - crew.Morale);
                    _shock[id] = module.Position;
                }
            }
            Hull.ResolvePowerDistribution();
            Refresh();
            return true;
        }

        // The player can move one emergency to the front of the queue. A click
        // only changes the plan. No work or supplies are granted by the UI.
        public bool TryPatch(ModuleInstance module)
        {
            Hull.EnsureTurnSessionAvailable();
            if (InBattle || RepairKits == 0 || !Repairable(module) || _urgent == module.Position ||
                Responder(module, ignorePlan: true, out _) == null)
                return false;
            _urgent = module.Position;
            Refresh();
            return true;
        }

        private void PlanRepairs()
        {
            // A shaken team secures its own compartment. Never displace a
            // player's order, send people into a wreck, or pick a random exit.
            foreach (var team in _crew)
            {
                if (!team.CanAct || team.PlayerPriority) continue;
                if (team.Panicked && Repairable(team.Current))
                    team.Target = team.Current;
                else if ((!team.Current.CanHostRoutineWork || team.Target?.CanHostRoutineWork == false) &&
                         _battery.Hospital is { } refuge && !IsFailed(refuge) && refuge.CanHostRoutineWork)
                {
                    // Retain the refuge as destination through intermediate
                    // rooms while the original post is a wreck or is occupied.
                    team.Target = refuge;
                    team.Sheltering = true;
                }
            }

            int slots = Math.Min(RepairKits, _concurrentJobs);
            if (slots == 0) return;
            foreach (var module in Hull.Modules.Where(Repairable)
                         .OrderByDescending(m => m.Position == _urgent)
                         .ThenByDescending(Essential)
                         .ThenBy(m => m.Position.Deck).ThenBy(m => m.Position.X))
            {
                var team = Responder(module, ignorePlan: false, out var post);
                if (team == null) continue;
                team.Target = post;
                team.RepairSite = module;
                if (--slots == 0) break;
            }
        }

        private FirstMarchAssignment Responder(ModuleInstance module, bool ignorePlan, out ModuleInstance post)
        {
            post = module;
            if (module == _battery.Shaft)
            {
                // Work on the lift drive from an adjacent service panel. Its
                // mechanism can fail while the separate pedestrian passage
                // remains intact. A multi-deck shaft cannot host a team by id.
                if (!_relief.CanAct || _relief.PlayerPriority || _relief.Sheltering ||
                    (!ignorePlan && _relief.Repairing)) return null;
                foreach (var station in new[] { _battery.Generator, _battery.Vent, _battery.Hospital })
                {
                    if (!FirstMarchReadiness.Intact(station) || Route(_relief.Current, station) == null) continue;
                    post = station;
                    return _relief;
                }
                return null;
            }
            // Use the watch already there, otherwise send the assigned watch
            // or relief detail. Access is reassessed at every phase boundary.
            return _crew.Where(a => a.CanAct && !a.Sheltering && (ignorePlan || !a.Repairing) &&
                                    (a.Target == module || (!a.PlayerPriority && (a.Current == module || a == _relief))))
                .OrderByDescending(a => a.Current == module)
                .ThenByDescending(a => a.PlayerPriority)
                .ThenByDescending(a => Trained(a.Brigade))
                .FirstOrDefault(a => Route(a.Current, module) != null);
        }

        private bool Trained(Brigade team)
        {
            var profile = _profiles.GetRequired(team.Type);
            return Math.Max(profile.GetEfficiencyPercent(WorkType.Mechanical),
                profile.GetEfficiencyPercent(WorkType.Engineering)) >= 65;
        }

        private void Repair(FirstMarchAssignment team)
        {
            var module = team.RepairSite;
            // Local nonspecialists spend one extra phase isolating the fault.
            // A second team can finish that work without consuming a second kit.
            if (!Trained(team.Brigade) && _stabilized.Add(module.Position)) return;
            _stabilized.Remove(module.Position);
            RepairKits--;
            module.RestoreDurability(module.Definition.CriticalDurabilityThreshold + 1 - module.CurrentDurability);
            _patches.Add(module.Position);
            if (_urgent == module.Position) _urgent = null;
            foreach (var a in _crew)
            {
                var crew = a.Brigade;
                if (!_shock.TryGetValue(crew.Id, out var site) || site != module.Position) continue;
                if (!crew.IsDisbanded && crew.Morale <= PanicThreshold) crew.ChangeMorale(15);
                _shock.Remove(crew.Id);
            }
            Hull.ResolvePowerDistribution();
        }
    }
}
