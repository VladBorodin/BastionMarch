using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class RangeImpactResolver
    {
        private sealed class Incident
        {
            internal GridPosition? From, SmokeFrom;
            internal bool Blast;
            internal int Damage, Fire;
            internal readonly List<int> Wounded = new();
            internal FirstMarchAssignment Team;
        }

        private readonly Dictionary<ModuleInstance,Incident> _incidents = new();
        private readonly Dictionary<ModuleInstance,int> _smoke = new();
        private readonly Dictionary<Guid,int> _exposure = new();
        private readonly HashSet<ModuleInstance> _spall = new();

        private Incident At(ModuleInstance post)
        {
            if (!_incidents.TryGetValue(post,out var site))
                _incidents.Add(post,site = new Incident());
            return site;
        }

        private IEnumerable<ModuleInstance> Neighbors(ModuleInstance origin)
        {
            var considered = new HashSet<Guid>();
            foreach (var cell in Hull.HullMask.EnumerateCells())
            {
                if (!Hull.TryGetModuleAt(cell,out var source) || source != origin) continue;
                foreach (var destination in new[] {
                    new GridPosition(cell.X-1,cell.Deck), new GridPosition(cell.X+1,cell.Deck),
                    new GridPosition(cell.X,cell.Deck-1), new GridPosition(cell.X,cell.Deck+1) })
                {
                    if (!Hull.HullMask.Contains(destination) || !Hull.TryGetModuleAt(destination,out var next) ||
                        next == origin || considered.Contains(next.Id)) continue;
                    var edge = new GridBoundarySegment(cell,destination);
                    if (!Hull.TryGetPartitionIsolation(edge,out var isolation) ||
                        isolation != BattleInteriorIsolationState.NotIsolated) continue;
                    bool door = Hull.TryGetPassageAtBoundary(edge,out var passage) &&
                        passage.State == ModulePassageState.Open;
                    if (!door && !BastionArmorBreachQuery.AssessPartition(Hull,edge).IsBreached) continue;
                    considered.Add(next.Id);
                    yield return next;
                }
            }
        }

        private void BeginHazards()
        {
            _frame = new RangeHazardFrame { Countdown = Hazards.MagazineCountdown };
            _incidents.Clear();
            FindBreaches();
            if (_drillQueued)
            {
                _drillQueued = false;
                _drillUsed = true;
                var store = _battery.Store;
                if (store.CurrentDurability > 0 && store.AmmoStorage.StoredPackageIds.Count != 0)
                {
                    _frame.Drill = true;
                    Strike(store,18);
                    if (store.CurrentDurability > 0) Ignite(store,6);
                }
            }
        }

        private void SpreadFires(int tick, bool foam)
        {
            if (_fires.Count == 0) return;
            var supported = foam ? SuppressionOrder().FirstOrDefault(f =>
                f.Started < tick && f.Module.CurrentDurability > 0 &&
                (f.Module != _battery.Store || _frame.Countdown == 0 && !_frame.Saved)) : null;
            // One generation per phase. A developed fire can seed only one
            // new compartment over its lifetime, never a self-recursing chain.
            int budget = 2;
            foreach (var source in _fires.Values.Where(f => f.Started < tick && !f.Spread &&
                         f.Intensity >= 5 && f.Module != _battery.Store && f.Module.CurrentDurability > 0)
                     .OrderBy(f => f.Module.Position.Deck).ThenBy(f => f.Module.Position.X).ToArray())
            {
                if (source == supported && LocalTeam(source.Module) != null) continue;
                var next = Neighbors(source.Module).FirstOrDefault(n =>
                    n.CurrentDurability > 0 && !_fires.ContainsKey(n.Id));
                if (next == null) continue;
                source.Spread = true;
                Ignite(next,3);
                At(next).From = source.Module.Position;
                if (--budget == 0) break;
            }
        }

        private void Strike(ModuleInstance post, int damage)
        {
            int before = post.CurrentDurability;
            post.ApplyDamage(damage);
            At(post).Damage += before-post.CurrentDurability;
        }

        private void ResolveMagazine(ref bool foam)
        {
            var store = _battery.Store;
            var stock = store.AmmoStorage;
            if (stock.StoredPackageIds.Count == 0)
            {
                _frame.Countdown = 0;
                return;
            }
            if (_frame.Countdown == 0)
            {
                if (_fires.ContainsKey(store.Id)) _frame.Countdown = 4;
                return;
            }
            if (Emergency == RangeEmergency.SaveMagazine && foam && store.CurrentDurability > 0)
            {
                _frame.Pump = true;
                foam = false;
                _frame.Cooling = Hazards.MagazineProgress+1;
                if (_frame.Cooling >= 2)
                {
                    _frame.Saved = true;
                    _frame.Countdown = 0;
                    return;
                }
            }
            if (--_frame.Countdown != 0) return;

            // Pay from actual, still-stocked full packages. A crate already
            // transferred to a weapon cannot detonate here a second time.
            foreach (var id in stock.StoredPackageIds)
            {
                int count = stock.GetFullPackageCount(id);
                if (count <= 0 || !stock.TryWithdrawFullPackages(id,count))
                    throw new InvalidOperationException("The magazine changed during cook-off.");
                _frame.Lost += count;
            }
            if (_frame.Lost == 0) return;
            var neighbors = Neighbors(store).ToArray();
            EvacuateStore(neighbors);
            At(store).Blast = true;
            Strike(store,store.CurrentDurability);
            foreach (var post in neighbors)
            {
                var site = At(post);
                site.Blast = true;
                site.From = store.Position;
                Strike(post,Math.Min(60,20+10*_frame.Lost));
                if (post.CurrentDurability > 0) Ignite(post,4);
            }
        }

        private void EvacuateStore(ModuleInstance[] neighbors)
        {
            var store = _battery.Store;
            var team = _crew.Assignments.FirstOrDefault(t => t.Home == store && t.Current == store);
            if (team == null || !team.CanAct || team.Panicked) return;
            foreach (var destination in neighbors)
            {
                var route = _crew.EmergencyRoute(store,destination);
                if (route?.StepCount != 1 || Hazardous(destination)) continue;
                var step = route.Steps[0];
                if (Hull.TryMoveBrigade(team.Brigade.Id,step.FromModuleId,step.ToModuleId,step.PassageId).IsSuccess)
                {
                    team.Target = destination;
                    team.Route = null;
                    team.Sheltering = true;
                    return;
                }
            }
        }

        private void ResolveSmoke()
        {
            var vent = _battery.Vent;
            bool ventilated = FirstMarchReadiness.Intact(vent) && !_fires.ContainsKey(vent.Id) &&
                Hull.PreviewPowerDistribution().Allocations.Any(a =>
                    a.ModuleId == vent.Id && a.EffectiveMode == ModulePowerMode.Active);
            var prior = _smoke.ToArray();
            _smoke.Clear();
            void Emit(ModuleInstance post, int strength, GridPosition? source = null)
            {
                if (strength <= 0) return;
                _smoke.TryGetValue(post,out int present);
                if (present > strength || present == strength && source.HasValue) return;
                _smoke[post] = strength;
                At(post).SmokeFrom = source;
            }
            // Only last phase's smoke crosses a boundary. Density is a
            // bounded concentration, not a count that can double at junctions.
            foreach (var pair in prior)
                Emit(pair.Key,pair.Value-(ventilated ? 2 : 1));
            foreach (var pair in prior.OrderBy(p => p.Key.Position.Deck).ThenBy(p => p.Key.Position.X))
            {
                if (pair.Value >= 4)
                    foreach (var next in Neighbors(pair.Key))
                        Emit(next,pair.Value-(ventilated ? 4 : 3),pair.Key.Position);
            }
            foreach (var post in _spall) At(post);
            foreach (var (fire,team,damage,pump) in _pending)
            {
                var site = At(fire.Module);
                site.Fire = fire.Intensity;
                site.Damage += damage;
                site.Team = team;
                if (fire.Intensity > 0)
                    Emit(fire.Module,Math.Min(8,fire.Intensity+(_exposed.Contains(fire.Module.Id) ? 3 : 1)));
            }
            foreach (var pair in _incidents)
                if (pair.Value.Blast) Emit(pair.Key,8);
        }

        private void ExposeCrews()
        {
            foreach (var team in _crew.Assignments)
            {
                var group = team.Brigade;
                if (group.IsDisbanded) continue;
                var post = team.Current;
                // Evacuation can change the occupied module before the
                // normal damage-control roster refresh later this phase.
                if (post == null || !post.OccupyingBrigadeIds.Contains(group.Id))
                    post = Hull.Modules.FirstOrDefault(m => m.OccupyingBrigadeIds.Contains(group.Id));
                if (post == null || !_incidents.TryGetValue(post,out var site))
                {
                    _exposure.Remove(group.Id);
                    continue;
                }
                site.Team ??= team;
                _smoke.TryGetValue(post,out int smoke);
                _exposure.TryGetValue(group.Id,out int dose);
                dose += smoke;
                bool severe = site.Blast;
                if (group.HealthyPersonnel > 0 && (severe || dose >= 14 || _spall.Contains(post)))
                {
                    group.ApplyWounds(severe ? 0 : 1,severe ? 1 : 0);
                    if (group.Morale > FirstMarchCrew.PanicThreshold+1)
                        group.ChangeMorale(-Math.Min(5,group.Morale-FirstMarchCrew.PanicThreshold-1));
                    if (group.WorkCapablePersonnel < 2 && post.WorkingBrigadeIds.Contains(group.Id))
                        Hull.TryStopBrigadeWork(group.Id);
                    if (site.Wounded.Count == 0) site.Team = team;
                    site.Wounded.Add(group.Number);
                    dose = 0;
                }
                _exposure[group.Id] = dose;
            }
            _spall.Clear();
        }

        private void FinishHazards()
        {
            ResolveSmoke();
            ExposeCrews();
            FirstAid();
        }

        private void PublishHazards()
        {
            var sites = _incidents.OrderBy(x => x.Key.Position.Deck).ThenBy(x => x.Key.Position.X)
                .Select(pair =>
                {
                    var site = pair.Value;
                    _smoke.TryGetValue(pair.Key,out int smoke);
                    return new RangeHazardSite(pair.Key,smoke,site.Fire,site.Damage,
                        site.Team,site.Wounded.ToArray(),site.From,site.SmokeFrom,site.Blast);
                }).ToArray();
            Hazards = new RangeHazardReport(_control.Phase,Emergency,sites,SealBreaches(),_frame,_crew);
        }
    }
}
