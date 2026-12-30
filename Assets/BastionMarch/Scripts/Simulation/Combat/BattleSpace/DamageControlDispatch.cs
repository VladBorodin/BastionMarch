using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class DamageControl
    {
        private bool NeedsPatch(ModuleInstance module) => module.CanHostRoutineWork &&
            module.CurrentDurability < module.Definition.DamagedDurabilityThreshold &&
            !_crew.IsPatched(module);

        private int Urgency(ModuleInstance post)
        {
            if (post == _battery.Generator || post == _battery.Vent || post == _battery.Headquarters) return 0;
            if (post == _battery.TurretPost || post == _battery.Gun || post == _battery.Store) return 1;
            if (post == _battery.Radio || post == _battery.Helm || post == _battery.Shaft) return 2;
            return 3;
        }

        // The shaft motor is serviced from an accessible panel. No arbitrary
        // deployment to an unspecified deck of a multi-deck shaft is allowed.
        private (ModuleInstance Station, ModuleRoute Route) Access(ModuleInstance target)
        {
            var from = _mechanics.Current;
            if (target != _battery.Shaft) return (target, _crew.EmergencyRoute(from, target));
            foreach (var station in new[] { _battery.Generator, _battery.Vent, _battery.Hospital })
            {
                if (!FirstMarchReadiness.Intact(station)) continue;
                var route = _crew.EmergencyRoute(from, station);
                if (route != null) return (station, route);
            }
            return (null, null);
        }

        private ModuleInstance PickTarget()
        {
            if (PriorityId is Guid id)
            {
                if (Hull.TryGetModule(id, out var ordered) && NeedsPatch(ordered)) return ordered;
                PriorityId = null;
            }
            ModuleInstance first = null;
            foreach (var candidate in _posts.Where(NeedsPatch)
                .OrderByDescending(_crew.IsFailed).ThenBy(Urgency)
                .ThenBy(m => m.CurrentDurability).ThenBy(m => m.Position.Deck).ThenBy(m => m.Position.X))
            {
                first ??= candidate;
                if (Access(candidate).Route != null) return candidate;
            }
            return first;
        }

        private DamageControlReport Dispatch(IReadOnlyList<DamageControlHit> hits, bool onWatch)
        {
            var team = _mechanics;
            SealWorkGranted = false;
            var target = SealStation ?? PickTarget();
            bool returning = target == null || SealStation == null && Kits == 0;
            (team.Target, team.Route) = Access(returning ? team.Home : target);
            team.RepairSite = returning ? null : target;
            team.Blocked = !onWatch || !team.CanAct || team.Route == null;
            int restored = 0;
            int work = target != null && _progress.TryGetValue(target.Id, out int saved) ? saved : 0;
            DamageControlReport Report(DamageControlState state) =>
                new DamageControlReport(this, state, team, target, Local(target), work, restored, hits);

            if (hits.Any(h => h.Destroyed && h.ModuleId == Last.TargetId))
                return Report(DamageControlState.Destroyed);
            if (team.Blocked) return Report(DamageControlState.Blocked);
            if (hits.Any(h => h.ModuleId == team.Current.Id || h.ModuleId == target?.Id))
                return Report(hits.Any(h => h.Destroyed) ? DamageControlState.Destroyed :
                    Kits == 0 && target != null && SealStation == null ? DamageControlState.OutOfKits : DamageControlState.Stabilizing);

            if (team.Route.StepCount > 0)
            {
                // Check the passage again at the actual crossing, not just
                // when the alarm sounded. Arrival uses the entire phase.
                var step = team.Route.Steps[0];
                if (!Hull.TryMoveBrigade(RepairTeamId, step.FromModuleId, step.ToModuleId, step.PassageId).IsSuccess)
                {
                    team.Blocked = true;
                    team.Route = null;
                    return Report(DamageControlState.Blocked);
                }
                ReadPosition(team);
                team.Route = _crew.EmergencyRoute(team.Current, team.Target);
                return Report(returning ? DamageControlState.Returning : DamageControlState.Moving);
            }

            if (returning)
            {
                if (!team.Working && FirstMarchReadiness.Intact(team.Current))
                {
                    Hull.TryStartBrigadeWork(RepairTeamId);
                    ReadPosition(team);
                }
                if (target != null) return Report(DamageControlState.OutOfKits);
                return Report(hits.Any(h => h.Destroyed) ? DamageControlState.Destroyed : DamageControlState.Idle);
            }

            if (SealStation != null)
            {
                SealWorkGranted = true;
                return Report(DamageControlState.Stabilizing);
            }

            // Work is attached to the damaged post. Changing the priority
            // neither transfers that work to another module nor spends a kit.
            _progress[target.Id] = ++work;
            if (work < PatchPhases)
                return Report(work == 1 ? DamageControlState.Stabilizing : DamageControlState.Repairing);

            int ceiling = target.Definition.DamagedDurabilityThreshold;
            int goal = Math.Min(ceiling, Math.Max(target.Definition.CriticalDurabilityThreshold + 1,
                target.CurrentDurability + 20));
            restored = goal - target.CurrentDurability;
            _crew.ApplyCombatPatch(target, restored);
            _durability[target.Id] = target.CurrentDurability;
            _progress.Remove(target.Id);
            if (PriorityId == target.Id) PriorityId = null;
            team.RepairSite = null;
            foreach (var local in _crew.Assignments.Where(a => a.Current == target))
            {
                if (local.CanAct && local.Panicked) local.Brigade.ChangeMorale(15);
                if (local.CanAct && local != team && !local.Working && local.Home == target)
                {
                    Hull.TryStartBrigadeWork(local.Brigade.Id);
                }
                ReadPosition(local);
            }
            return Report(DamageControlState.Patched);
        }
    }
}
