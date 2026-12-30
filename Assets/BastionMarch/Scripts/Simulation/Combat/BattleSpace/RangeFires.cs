using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Combat
{
    public readonly struct RangeFireSite
    {
        public Guid ModuleId { get; }
        public GridPosition Position { get; }
        public int Intensity { get; }
        public int Damage { get; }
        public int TeamNumber { get; }
        public int Morale { get; }
        public bool Fighting => TeamNumber > 0;
        public bool Pump { get; }
        public bool Destroyed { get; }

        internal RangeFireSite(ModuleInstance module, int intensity, int damage,
            FirstMarchAssignment team, bool pump)
        {
            ModuleId = module.Id;
            Position = module.Position;
            Intensity = intensity;
            Damage = damage;
            TeamNumber = team?.Brigade.Number ?? 0;
            Morale = team?.Brigade.Morale ?? -1;
            Pump = pump;
            Destroyed = module.CurrentDurability == 0;
        }
    }

    /// <summary>Owner-side snapshot after morale and repairs. A final entry
    /// with intensity zero reports the last phase of each incident.</summary>
    public sealed class RangeFireReport
    {
        internal static readonly RangeFireReport Empty = new(0,Array.Empty<RangeFireSite>());
        public int Phase { get; }
        public int Count { get; }
        public int Extinguished { get; }
        public int Damage { get; }
        public IReadOnlyList<RangeFireSite> Sites { get; }

        internal RangeFireReport(int phase, RangeFireSite[] sites)
        {
            Phase = phase;
            Sites = Array.AsReadOnly(sites);
            foreach (var site in sites)
            {
                if (site.Intensity > 0) Count++;
                else if (!site.Destroyed) Extinguished++;
                Damage += site.Damage;
            }
        }
    }

    public sealed partial class RangeImpactResolver
    {
        private sealed class Fire
        {
            internal readonly ModuleInstance Module;
            internal readonly int Started;
            internal int Intensity;
            internal bool Spread;
            internal Guid? Resume;

            internal Fire(ModuleInstance module, int started)
            {
                Module = module;
                Started = started;
            }
        }

        private readonly Dictionary<Guid,Fire> _fires = new();
        private List<(Fire Fire, FirstMarchAssignment Team, int Damage, bool Pump)> _pending;
        public RangeFireReport Fires { get; private set; } = RangeFireReport.Empty;

        // Isolated exercises own their roster and use the exact same order as
        // GunneryBattery.Recover. The range does not expose a second clock.
        public bool TryAdvance(int tick)
        {
            if (tick <= 0 || tick-1 != _control.Phase) return false;
            AdvanceFires(tick);
            if (!_control.TryAdvance(tick)) throw new InvalidOperationException("Invalid damage control phase.");
            PublishFires();
            return true;
        }

        private void Ignite(ModuleInstance module, int intensity)
        {
            if (!_fires.TryGetValue(module.Id,out var fire))
                _fires.Add(module.Id,fire = new Fire(module,_control.Phase+1));
            // Repeated strikes can feed an existing fire but cannot defer
            // the next damage tick or create a second job at the same post.
            fire.Intensity = Math.Max(fire.Intensity,intensity);
        }

        private bool PumpOnline()
        {
            var pump = _battery.FirePump;
            return FirstMarchReadiness.Intact(pump) && !_fires.ContainsKey(pump.Id) &&
                _crew.Assess().HasPower && Hull.PreviewPowerDistribution().Allocations.Any(a =>
                    a.ModuleId == pump.Id && a.EffectiveMode == ModulePowerMode.Active);
        }

        private FirstMarchAssignment LocalTeam(ModuleInstance post) =>
            _crew.Assignments.FirstOrDefault(a => a.Brigade.Id != _control.RepairTeamId &&
                a.Brigade.WorkCapablePersonnel >= 2 && post.OccupyingBrigadeIds.Contains(a.Brigade.Id));

        internal void AdvanceFires(int tick)
        {
            Hull.EnsureTurnSessionAvailable();
            if (_pending != null || tick <= 0 || tick-1 != _control.Phase || Fires.Phase != _control.Phase)
                throw new InvalidOperationException("Fire watch is out of sequence.");
            Cool();
            if (HazardsEnabled) BeginHazards();
            _pending = new(_fires.Count);
            if (_fires.Count == 0 && !HazardsEnabled) return;
            bool foam = false;
            if (HazardsEnabled)
            {
                foam = (_fires.Count > 0 || Hazards.MagazineCountdown > 0) && PumpOnline();
                ResolveMagazine(ref foam);
                SpreadFires(tick,foam);
            }

            // Only teams already inside the affected compartment can stand
            // down for suppression. The mobile maintenance team has its own job.
            foreach (var fire in _fires.Values)
            {
                var team = LocalTeam(fire.Module);
                if (team == null || !fire.Module.WorkingBrigadeIds.Contains(team.Brigade.Id)) continue;
                if (!Hull.TryStopBrigadeWork(team.Brigade.Id).IsSuccess)
                    throw new InvalidOperationException("A fire watch could not leave routine duty.");
                fire.Resume = team.Brigade.Id;
            }

            if (!HazardsEnabled) foam = PumpOnline();
            foreach (var fire in SuppressionOrder())
            {
                var post = fire.Module;
                int before = post.CurrentDurability;
                var team = before > 0 ? LocalTeam(post) : null;
                bool magazine = HazardsEnabled && post == _battery.Store;
                bool active = before > 0 && tick > fire.Started && !(magazine && _frame.Saved);
                bool pump = active && foam && !(magazine && _frame.Countdown > 0);
                if (HazardsEnabled && pump) _frame.Pump = true;
                if (active)
                {
                    // Burn once, then reduce intensity. One powered foam
                    // supply can support one compartment per phase.
                    post.ApplyDamage(fire.Intensity);
                    int suppression = 1 + (team != null ? 1 : 0) + (pump ? 1 : 0);
                    fire.Intensity = Math.Max(0,fire.Intensity-suppression);
                    if (pump) foam = false;
                }
                if (magazine && _frame.Countdown > 0) fire.Intensity = Math.Max(3,fire.Intensity);
                if (magazine && _frame.Saved) fire.Intensity = 0;
                if (post.CurrentDurability == 0) fire.Intensity = 0;
                if (fire.Intensity == 0 && team != null && fire.Resume == team.Brigade.Id &&
                    FirstMarchReadiness.Intact(post) && !team.Panicked)
                    Hull.TryStartBrigadeWork(team.Brigade.Id);
                _pending.Add((fire,team,before-post.CurrentDurability,pump || magazine && _frame.Cooling > 0));
            }
            if (HazardsEnabled) FinishHazards();
        }

        private IOrderedEnumerable<Fire> SuppressionOrder() =>
            _fires.Values.OrderByDescending(f => f.Intensity)
                .ThenBy(f => f.Module.Position.Deck).ThenBy(f => f.Module.Position.X);

        internal void PublishFires()
        {
            if (_pending == null || _control.Phase != Fires.Phase+1)
                throw new InvalidOperationException("A fire report requires a completed damage control phase.");
            var sites = new RangeFireSite[_pending.Count];
            for (int i=0; i<_pending.Count; i++)
            {
                var (fire,team,damage,pump) = _pending[i];
                sites[i] = new RangeFireSite(fire.Module,fire.Intensity,damage,team,pump);
                if (fire.Intensity == 0) _fires.Remove(fire.Module.Id);
            }
            Fires = new RangeFireReport(_control.Phase,sites);
            if (HazardsEnabled) PublishHazards();
            _pending = null;
        }
    }
}
